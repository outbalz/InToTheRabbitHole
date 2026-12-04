using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

internal struct SNavigationRequest
{
    public CUnitManager Unit;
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
    private readonly CUnitManager[] _claims;
    // A leader may enter a cell still held by its own support. Keep both owners
    // until their respective steps finish, including diagonal side cells.
    private readonly Dictionary<int, CUnitManager> _sharedClaims = new Dictionary<int, CUnitManager>();
    private readonly Queue<int> _localFrontier = new Queue<int>();
    private readonly Dictionary<int, int> _localFirstSteps = new Dictionary<int, int>();

    public CNavigationScheduler(CGrid<bool> grid, int clusterSize, int maxJobs)
    {
        _grid = grid;
        _claims = new CUnitManager[grid.Width * grid.Height];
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
    public float CellSize => _grid.CellSize;

    public Vector2Int Coordinates(int cell) => new Vector2Int(cell % _grid.Width, cell / _grid.Width);

    public int WalkableCell(Vector2Int point)
    {

        if (point.x < 0 || point.x >= _grid.Width || point.y < 0 || point.y >= _grid.Height)
        {
            return -1;
        }

        int cell = point.x + point.y * _grid.Width;
        return _map.Regions[cell] >= 0 ? cell : -1;
    }

    public bool StepUsesCell(int from, int to, int cell)
    {

        if (from < 0 || to < 0 || cell < 0)
        {
            return false;
        }

        Vector2Int delta = Coordinates(to) - Coordinates(from);
        return cell == from || cell == to ||
            (delta.x != 0 && delta.y != 0 && (cell == from + delta.x || cell == to - delta.x));
    }

    public bool OverlapsStep(int from, int to, int otherFrom, int otherTo)
    {
        Vector2Int delta = Coordinates(to) - Coordinates(from);
        return StepUsesCell(otherFrom, otherTo, to) ||
            (delta.x != 0 && delta.y != 0 &&
            (StepUsesCell(otherFrom, otherTo, from + delta.x) || StepUsesCell(otherFrom, otherTo, to - delta.x)));
    }

    public int LocalStep(CUnitManager unit, int from, int goal)
    {
        _localFrontier.Clear();
        _localFirstSteps.Clear();
        _localFrontier.Enqueue(from);
        _localFirstSteps.Add(from, -1);
        Vector2Int origin = Coordinates(from);
        Vector2Int target = Coordinates(goal);
        Vector2Int delta = target - origin;
        int steps = Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.y));
        int previous = from;
        int directStep = -1;

        for (int i = 1; i <= Mathf.Min(steps, 5); i++)
        {
            Vector2Int point = origin + Vector2Int.RoundToInt((Vector2)delta * (i / (float)steps));
            int next = WalkableCell(point);

            if (next < 0 || !CanEnterStep(unit, previous, next) || unit.Navigation.BlocksLeaderStep(previous, next))
            {
                break;
            }

            if (i == 1)
            {
                directStep = next;
            }

            if (i == steps || i == 5)
            {
                return directStep;
            }

            previous = next;
        }

        int best = from;
        int bestDistance = (target - origin).sqrMagnitude;

        while (_localFrontier.Count > 0)
        {
            int cell = _localFrontier.Dequeue();

            if (cell == goal)
            {
                return _localFirstSteps[cell];
            }

            int distance = (target - Coordinates(cell)).sqrMagnitude;

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = cell;
            }

            for (int direction = 0; direction < 8; direction++)
            {
                int next = CGridSteps.Neighbor(cell, direction, _grid.Width, _grid.Height);

                if (next < 0 || _localFirstSteps.ContainsKey(next))
                {
                    continue;
                }

                Vector2Int offset = Coordinates(next) - origin;

                if (Mathf.Max(Mathf.Abs(offset.x), Mathf.Abs(offset.y)) > 5 ||
                    !CanEnterStep(unit, cell, next) || unit.Navigation.BlocksLeaderStep(cell, next))
                {
                    continue;
                }

                _localFirstSteps.Add(next, cell == from ? next : _localFirstSteps[cell]);
                _localFrontier.Enqueue(next);
            }

        }

        return _localFirstSteps[best];
    }

    public int Register(CUnitManager unit)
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

    private bool CanClaim(CUnitManager unit, int cell)
    {
        CUnitManager occupant = _claims[cell];
        return occupant == null || (occupant.IsSupportOf(unit) && !_sharedClaims.ContainsKey(cell));
    }

    private void Claim(CUnitManager unit, int cell)
    {

        if (_claims[cell] == null)
        {
            _claims[cell] = unit;
        }

        else
        {
            _sharedClaims.Add(cell, unit);
        }

    }

    private bool CanEnterStep(CUnitManager unit, int from, int to)
    {
        int dx = to % _grid.Width - from % _grid.Width;
        int dy = to / _grid.Width - from / _grid.Width;

        if (_map.Regions[to] < 0 || !CanClaim(unit, to) || Mathf.Abs(dx) > 1 || Mathf.Abs(dy) > 1)
        {
            return false;
        }

        return dx == 0 || dy == 0 || (CanClaim(unit, from + dx) && CanClaim(unit, to - dx));
    }

    public bool TryReserveStep(CUnitManager unit, int from, int to)
    {

        bool ownsSource = _claims[from] == unit || (_sharedClaims.TryGetValue(from, out CUnitManager other) && other == unit);

        if (!ownsSource || !CanEnterStep(unit, from, to) || unit.Navigation.BlocksLeaderStep(from, to))
        {
            return false;
        }

        Vector2Int delta = Coordinates(to) - Coordinates(from);

        if (delta.x != 0 && delta.y != 0)
        {
            Claim(unit, from + delta.x);
            Claim(unit, to - delta.x);
        }

        Claim(unit, to);
        return true;
    }

    public bool TryReserveStraight(CUnitManager unit, int from, int to, float radius,
        List<int> swept)
    {
        Vector3 start = Position(from);
        Vector3 end = Position(to);
        float padding = radius + _grid.CellSize * 0.0001f;
        _grid.GetXY(Vector3.Min(start, end) - Vector3.one * padding, out int minX, out int minY);
        _grid.GetXY(Vector3.Max(start, end) + Vector3.one * padding, out int maxX, out int maxY);

        for (int y = minY; y <= maxY; y++)
        {

            for (int x = minX; x <= maxX; x++)
            {
                Vector3 center = _grid.GetWorldPosition(x, y);

                if (!IntersectsCell(start, end, center, radius))
                {
                    continue;
                }

                int cell = WalkableCell(new Vector2Int(x, y));

                if (cell < 0 || (cell != from && !CanClaim(unit, cell)))
                {
                    swept.Clear();
                    return false;
                }

                swept.Add(cell);
            }

        }

        foreach (int cell in swept)
        {

            if (cell != from)
            {
                Claim(unit, cell);
            }

        }

        return true;
    }

    public void AdvanceStraight(CUnitManager unit, Vector3 position, int occupied, int end,
        float radius, List<int> swept)
    {
        Vector3 destination = Position(end);

        for (int i = swept.Count - 1; i >= 0; i--)
        {
            int cell = swept[i];

            if (cell == occupied || IntersectsCell(position, destination, Position(cell), radius))
            {
                continue;
            }

            Release(unit, cell);
            swept[i] = swept[swept.Count - 1];
            swept.RemoveAt(swept.Count - 1);
        }

    }

    private bool IntersectsCell(Vector3 start, Vector3 end, Vector3 center, float radius)
    {
        float extent = _grid.CellSize * 0.5f + radius;
        float enter = 0f;
        float exit = 1f;
        return ClipAxis(start.x - center.x, end.x - start.x, extent, ref enter, ref exit) &&
            ClipAxis(start.z - center.z, end.z - start.z, extent, ref enter, ref exit);
    }

    private static bool ClipAxis(float start, float delta, float extent, ref float enter, ref float exit)
    {

        if (Mathf.Approximately(delta, 0f))
        {
            return Mathf.Abs(start) <= extent;
        }

        float near = (-extent - start) / delta;
        float far = (extent - start) / delta;
        enter = Mathf.Max(enter, Mathf.Min(near, far));
        exit = Mathf.Min(exit, Mathf.Max(near, far));
        return enter <= exit;
    }

    public void TryClearDestination(CUnitManager requester, int from, int to)
    {
        Vector2Int delta = Coordinates(to) - Coordinates(from);

        if (Mathf.Abs(delta.x) > 1 || Mathf.Abs(delta.y) > 1 || TryYield(requester, to, from, to))
        {
            return;
        }

        if (delta.x != 0 && delta.y != 0 && !TryYield(requester, from + delta.x, from, to))
        {
            TryYield(requester, to - delta.x, from, to);
        }

    }

    private bool TryYield(CUnitManager requester, int blockedCell, int from, int to)
    {
        CUnitManager blocker = _claims[blockedCell];

        if (blocker == null || !blocker.Navigation.CanYieldTo(requester, blockedCell))
        {
            return false;
        }

        Vector2Int delta = Coordinates(to) - Coordinates(from);
        int best = -1;
        int bestScore = int.MaxValue;

        for (int direction = 0; direction < 8; direction++)
        {
            int candidate = CGridSteps.Neighbor(blockedCell, direction, _grid.Width, _grid.Height);

            if (candidate < 0 || _claims[candidate] != null || _map.Regions[candidate] < 0)
            {
                continue;
            }

            Vector2Int step = Coordinates(candidate) - Coordinates(blockedCell);

            if (Mathf.Abs(step.x) + Mathf.Abs(step.y) != 1 ||
                StepUsesCell(from, to, candidate) || blocker.Navigation.BlocksLeaderStep(blockedCell, candidate))
            {
                continue;
            }

            int score = Mathf.Abs(step.x * delta.x + step.y * delta.y);

            if (score < bestScore)
            {
                bestScore = score;
                best = candidate;
            }

        }

        if (best >= 0 && TryReserveStep(blocker, blockedCell, best))
        {
            blocker.Navigation.BeginYield(best);
            return true;
        }

        return false;
    }

    // The destination stays claimed on arrival. On removal the caller releases it too.
    public void LeaveSource(CUnitManager unit, int from, int to)
    {
        Release(unit, from);

        if (from >= 0 && to >= 0 && from % _grid.Width != to % _grid.Width && from / _grid.Width != to / _grid.Width)
        {
            int dx = to % _grid.Width - from % _grid.Width;
            Release(unit, from + dx);
            Release(unit, to - dx);
        }

    }

    public void Release(CUnitManager unit, int cell)
    {

        if (cell >= 0 && _claims[cell] == unit)
        {
            _sharedClaims.TryGetValue(cell, out CUnitManager remaining);
            _claims[cell] = remaining;
            _sharedClaims.Remove(cell);
        }

        else if (_sharedClaims.TryGetValue(cell, out CUnitManager other) && other == unit)
        {
            _sharedClaims.Remove(cell);
        }

    }

    public void Enqueue(SNavigationRequest request) => _pending.Enqueue(request);

    public void Tick()
    {

        foreach (CSlot slot in _slots)
        {

            if (!slot.Running || !slot.Handle.IsCompleted)
            {
                continue;
            }

            slot.Handle.Complete();
            slot.Running = false;

            if (Current(slot.Request))
            {
                slot.Request.Unit.Navigation.Accept(slot.Request, slot.Job);
            }

        }

        for (int i = 0; i < _maxJobs && _pending.Count > 0; i++)
        {

            if (i < _slots.Count && _slots[i].Running)
            {
                continue;
            }

            SNavigationRequest request = _pending.Dequeue();

            if (!Current(request))
            {
                i--;
                continue;
            }

            int start = request.Mode == ENavigationSearch.LeaderPath
                ? request.Unit.Navigation.PathStart : request.Unit.Navigation.OccupiedCell;

            if (start < 0)
            {
                request.Unit.Navigation.Reject(request);
                i--;
                continue;
            }

            if (i == _slots.Count)
            {
                _slots.Add(new CSlot(_map));
            }

            CSlot slot = _slots[i];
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
        request.Unit != null && request.Unit.isActiveAndEnabled && request.Unit.Navigation.isActiveAndEnabled &&
        request.Unit.Navigation.IsCurrent(request);

    public void Dispose()
    {

        foreach (CSlot slot in _slots)
        {
            slot.Dispose();
        }

        _map.Dispose();
    }
}
