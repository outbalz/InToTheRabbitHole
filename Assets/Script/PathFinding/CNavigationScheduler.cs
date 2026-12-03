using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

internal struct SNavigationRequest
{
    public CUnitPathFindingHandler Unit;
    public ENavigationSearch Mode;
    public int Version, Goal;
}

// Owned and ticked by the scene grid. Each running job owns one scratch slot.
internal sealed class CNavigationScheduler : IDisposable
{
    private sealed class CSlot : IDisposable
    {
        public SNavigationRequest Request;
        public SNavigationJob Job;
        public JobHandle Handle;
        public bool Running;

        public CSlot(CNavigationMap map)
        {
            int cells = map.Regions.Length;
            Job = new SNavigationJob
            {
                Width = map.Width, Height = map.Height, ClusterSize = map.ClusterSize,
                Regions = map.Regions, EdgeStarts = map.EdgeStarts,
                RegionCells = map.RegionCells, Neighbors = map.Neighbors,
                Nodes = new NativeArray<SSearchNode>(cells, Allocator.Persistent),
                Heap = new NativeArray<int>(cells, Allocator.Persistent),
                Flow = new NativeArray<int>(cells, Allocator.Persistent),
                Corridor = new NativeArray<long>(map.RegionCells.Length, Allocator.Persistent)
            };
        }

        public void Dispose()
        {

            if (Running)
            {
                Handle.Complete();
            }

            Job.Nodes.Dispose();
            Job.Heap.Dispose();
            Job.Flow.Dispose();
            Job.Corridor.Dispose();
        }
    }

    private readonly Queue<SNavigationRequest> _pending = new Queue<SNavigationRequest>();
    private readonly List<CSlot> _slots = new List<CSlot>();
    private readonly CNavigationMap _map;
    private readonly CGrid<bool> _grid;
    private readonly int _maxJobs;
    // Main-thread claims cover standing units and the cells swept by active steps.
    private readonly CUnitPathFindingHandler[] _claims;

    public CNavigationScheduler(CGrid<bool> grid, int clusterSize, int maxJobs)
    {
        _grid = grid;
        _claims = new CUnitPathFindingHandler[grid.Width * grid.Height];
        _map = new CNavigationMap(grid, clusterSize);
        _maxJobs = maxJobs;
    }

    public int Cell(Vector3 position)
    {
        _grid.GetXY(position, out int x, out int y);

        if (x < 0 || x >= _map.Width || y < 0 || y >= _map.Height)
        {
            return -1;
        }

        int cell = x + y * _map.Width;
        return _map.Regions[cell] < 0 ? -1 : cell;
    }

    public Vector3 Position(int cell) => _grid.GetWorldPosition(cell % _map.Width, cell / _map.Width);

    public int Register(CUnitPathFindingHandler unit)
    {
        Vector3 position = unit.transform.position;
        int cell = Cell(position);

        if (cell >= 0 && _claims[cell] == null)
        {
            _claims[cell] = unit;
            return cell;
        }

        // Only overlapping or invalid spawns need a search.
        float bestDistance = float.PositiveInfinity;
        int best = -1;

        for (int i = 0; i < _claims.Length; i++)
        {

            if (_claims[i] != null || _map.Regions[i] < 0)
            {
                continue;
            }

            float distance = (Position(i) - position).sqrMagnitude;

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = i;
            }

        }

        if (best >= 0)
        {
            _claims[best] = unit;
        }

        return best;
    }

    public bool TryReserveStep(CUnitPathFindingHandler unit, int from, int to)
    {
        int dx = to % _grid.Width - from % _grid.Width;
        int dy = to / _grid.Width - from / _grid.Width;

        if (_claims[from] != unit || _claims[to] != null || Mathf.Abs(dx) > 1 || Mathf.Abs(dy) > 1)
        {
            return false;
        }

        if (dx != 0 && dy != 0)
        {
            int sideX = from + dx;
            int sideY = to - dx;

            if (_claims[sideX] != null || _claims[sideY] != null)
            {
                return false;
            }

            _claims[sideX] = unit;
            _claims[sideY] = unit;
        }

        _claims[to] = unit;
        return true;
    }

    public void TryClearDestination(CUnitPathFindingHandler requester, int from, int to)
    {
        var blocker = _claims[to];

        if (blocker == null || !blocker.CanYieldTo(requester, to))
        {
            return;
        }

        int width = _grid.Width;
        int dx = to % width - from % width;
        int dy = to / width - from / width;

        if (Mathf.Abs(dx) > 1 || Mathf.Abs(dy) > 1)
        {
            return;
        }

        int best = -1;
        int bestScore = int.MaxValue;

        for (int direction = 0; direction < 8; direction++)
        {
            int candidate = CGridSteps.Neighbor(to, direction, width, _grid.Height);

            if (candidate < 0 || _claims[candidate] != null || _map.Regions[candidate] < 0)
            {
                continue;
            }

            int stepX = candidate % width - to % width;
            int stepY = candidate / width - to / width;

            if (Mathf.Abs(stepX) + Mathf.Abs(stepY) != 1)
            {
                continue;
            }

            // Keep the two cells swept by the requester's diagonal step free.
            if (dx != 0 && dy != 0 && (candidate == from + dx || candidate == to - dx))
            {
                continue;
            }

            int score = Mathf.Abs(stepX * dx + stepY * dy);

            if (score < bestScore)
            {
                bestScore = score;
                best = candidate;
            }

        }

        if (best >= 0 && TryReserveStep(blocker, to, best))
        {
            blocker.BeginYield(best);
        }

    }

    // The destination stays claimed on arrival. On removal the caller releases it too.
    public void LeaveSource(CUnitPathFindingHandler unit, int from, int to)
    {
        Release(unit, from);

        if (from >= 0 && to >= 0 && from % _grid.Width != to % _grid.Width && from / _grid.Width != to / _grid.Width)
        {
            int dx = to % _grid.Width - from % _grid.Width;
            Release(unit, from + dx);
            Release(unit, to - dx);
        }

    }

    public void Release(CUnitPathFindingHandler unit, int cell)
    {

        if (cell >= 0 && _claims[cell] == unit)
        {
            _claims[cell] = null;
        }

    }

    public void Enqueue(SNavigationRequest request) => _pending.Enqueue(request);

    public void Tick()
    {

        foreach (var slot in _slots)
        {

            if (!slot.Running || !slot.Handle.IsCompleted)
            {
                continue;
            }

            slot.Handle.Complete();
            slot.Running = false;

            if (Current(slot.Request))
            {
                slot.Request.Unit.Accept(slot.Request, slot.Job);
            }

        }

        for (int i = 0; i < _maxJobs && _pending.Count > 0; i++)
        {

            if (i < _slots.Count && _slots[i].Running)
            {
                continue;
            }

            var request = _pending.Dequeue();

            if (!Current(request))
            {
                i--;
                continue;
            }

            int start = request.Mode == ENavigationSearch.LeaderPath
                ? request.Unit.PathStart : Cell(request.Unit.transform.position);

            if (start < 0)
            {
                request.Unit.Reject(request);
                i--;
                continue;
            }

            if (i == _slots.Count)
            {
                _slots.Add(new CSlot(_map));
            }

            var slot = _slots[i];
            slot.Request = request;
            slot.Job.Start = start;
            slot.Job.Goal = request.Mode == ENavigationSearch.FlowField ? start : request.Goal;
            slot.Job.Mode = request.Mode;
            slot.Job.Stamp++;
            slot.Handle = slot.Job.Schedule();
            slot.Running = true;
        }

    }

    private static bool Current(SNavigationRequest request) =>
        request.Unit != null && request.Unit.isActiveAndEnabled && request.Unit.IsCurrent(request);

    public void Dispose()
    {

        foreach (var slot in _slots)
        {
            slot.Dispose();
        }

        _map.Dispose();
    }
}
