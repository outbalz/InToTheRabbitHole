using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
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
    // Stops and final goals are exclusive. Transit claims can be shared within one team.
    private readonly CUnitManager[] _stops;
    private readonly CCombatTargetSearch _combatSearch;
    private readonly CUnitManager[] _goals;
    private readonly CUnitManager[] _formationGoals;
    private readonly Dictionary<int, CUnitManager> _yieldingSupports = new Dictionary<int, CUnitManager>();
    private readonly int[] _transitTeams;
    private readonly int[] _transitCounts;
    private float _largestStopRadius;
    private readonly List<int> _probeCells = new List<int>();
    private readonly HashSet<int> _routeCells = new HashSet<int>();
    private readonly Queue<int> _localFrontier = new Queue<int>();
    private readonly Dictionary<int, int> _localLinks = new Dictionary<int, int>();
    private CEnemyMarchObjective _objective;
    private NativeArray<int> _objectiveFlow;
    private NativeArray<int> _objectiveHeap;
    private NativeArray<SSearchNode> _objectiveNodes;
    private JobHandle _objectiveJob;
    private bool _objectiveJobRunning;

    public CNavigationScheduler(CGrid<bool> grid, CNavigationMap map, int maxJobs)
    {
        _grid = grid;
        int cells = grid.Width * grid.Height;
        _stops = new CUnitManager[cells];
        _combatSearch = new CCombatTargetSearch(grid);
        _goals = new CUnitManager[cells];
        _formationGoals = new CUnitManager[cells];
        _transitTeams = new int[cells];
        _transitCounts = new int[cells];
        _map = map;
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

    public void SetObjective(CEnemyMarchObjective objective)
    {

        if (!ReferenceEquals(_objective, objective))
        {
            ReleaseObjectiveFlow();
            _objective = objective;
        }

    }

    internal CEnemyMarchObjective Objective => _objective;

    public int ObjectiveStep(int cell)
    {

        if (_objective == null || !_objective.isActiveAndEnabled)
        {
            return -1;
        }

        if (!_objectiveFlow.IsCreated)
        {
            Vector3 offset = (_objective.Position - _grid.OriginPosition) / _grid.CellSize;
            _objectiveFlow = new NativeArray<int>(_map.Regions.Length, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            _objectiveHeap = new NativeArray<int>(_map.Regions.Length, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            _objectiveNodes = new NativeArray<SSearchNode>(_map.Regions.Length, Allocator.Persistent);
            SObjectiveFlowJob job = new SObjectiveFlowJob
            {
                Regions = _map.Regions, Flow = _objectiveFlow, Nodes = _objectiveNodes, Heap = _objectiveHeap, Width = _map.Width,
                Height = _map.Height, Center = new float2(offset.x, offset.z), Radius = _objective.ArrivalRadius / _grid.CellSize
            };
            _objectiveJob = job.Schedule();
            _objectiveJobRunning = true;
            JobHandle.ScheduleBatchedJobs();
        }

        return _objectiveJobRunning ? -1 : _objectiveFlow[cell];
    }

    public Vector3 Position(int cell) => _grid.GetWorldPosition(cell % _map.Width, cell / _map.Width);
    public float SurfaceHeight(Vector3 position) => _grid.GetSurfaceHeight(position);
    public float CellSize => _grid.CellSize;
    internal Dictionary<CUnitManager, int>.KeyCollection RegisteredUnits => _combatSearch.RegisteredUnits;

    internal bool IsClearForBuilding(int cell) =>
        _map.Regions[cell] >= 0 && _stops[cell] == null && _transitCounts[cell] == 0;

    internal bool AllowsConstruction(int cell, int team) =>
        _map.Regions[cell] >= 0 && (_stops[cell] == null || _stops[cell].TeamId == team) &&
        (_transitCounts[cell] == 0 || _transitTeams[cell] == team);

    internal bool TryPlanConstructionClearance(HashSet<int> plot, int team,
        Dictionary<CUnitPathFindingHandler, Vector3> destinations)
    {
        destinations.Clear();

        foreach (CUnitManager unit in _combatSearch.RegisteredUnits)
        {
            if (unit == null || !unit.isActiveAndEnabled || !unit.IsAlive)
            {
                continue;
            }

            // Rebuilding the grid snaps units to cell centres. Both positions must clear the plot.
            Vector3 point = unit.transform.position;
            float radius = unit.Navigation.OccupancyRadius;
            int cell = Cell(point);

            if (!OverlapsConstruction(point, radius, plot) &&
                (cell < 0 || !OverlapsConstruction(Position(cell), radius, plot)))
            {
                continue;
            }

            if (unit.TeamId != team)
            {
                return false;
            }

            Vector3? current = unit.Navigation.ConstructionDestination;

            // A paused placement may interrupt a walk halfway through its reserved path.
            // Replan all landings together instead of teleporting into occupied old goals.
            if (Time.timeScale > 0f && current.HasValue && CanStop(unit, Cell(current.Value)))
            {
                destinations.Add(unit.Navigation, current.Value);
                continue;
            }

            if (!TryFindClearanceCell(unit, plot, destinations, out Vector3 position))
            {
                return false;
            }

            destinations.Add(unit.Navigation, position);
        }

        return true;
    }

    internal bool TryClaimConstructionGoal(CUnitManager unit, Vector3 position, int from, out int goal)
    {
        goal = Cell(position);

        if (goal == from || !CanReach(from, goal) || !CanStop(unit, goal))
        {
            return false;
        }

        _goals[goal] = unit;
        return true;
    }

    private bool TryFindClearanceCell(CUnitManager unit, HashSet<int> plot,
        Dictionary<CUnitPathFindingHandler, Vector3> destinations, out Vector3 position)
    {
        const float SearchDistance = 8f;
        Vector3 origin = unit.transform.position;
        float radius = unit.Navigation.OccupancyRadius;
        int from = unit.Navigation.PathStart;
        int reach = Mathf.CeilToInt(SearchDistance / _grid.CellSize);
        _grid.GetXY(origin, out int x, out int z);
        float best = SearchDistance * SearchDistance;
        position = default;
        bool found = false;

        for (int row = Mathf.Max(0, z - reach); row <= Mathf.Min(_grid.Height - 1, z + reach); row++)
        {
            for (int column = Mathf.Max(0, x - reach); column <= Mathf.Min(_grid.Width - 1, x + reach); column++)
            {
                int cell = column + row * _grid.Width;
                Vector3 candidate = Position(cell);
                float distance = PlanarDistanceSquared(origin, candidate);

                if (distance >= best || !CanReach(from, cell) || OverlapsConstruction(candidate, radius, plot) ||
                    !CanSpawnAt(unit, cell))
                {
                    continue;
                }

                bool overlaps = false;

                foreach (KeyValuePair<CUnitPathFindingHandler, Vector3> destination in destinations)
                {
                    float clearance = radius + destination.Key.OccupancyRadius;
                    overlaps |= PlanarDistanceSquared(destination.Value, candidate) < clearance * clearance;
                }

                if (!overlaps)
                {
                    best = distance;
                    position = candidate;
                    found = true;
                }
            }
        }

        return found;
    }

    private bool OverlapsConstruction(Vector3 position, float radius, HashSet<int> plot)
    {
        Vector3 span = new Vector3(radius, 0f, radius);
        _grid.GetXY(position - span, out int minX, out int minZ);
        _grid.GetXY(position + span, out int maxX, out int maxZ);

        for (int z = Mathf.Max(0, minZ); z <= Mathf.Min(_grid.Height - 1, maxZ); z++)
        {
            for (int x = Mathf.Max(0, minX); x <= Mathf.Min(_grid.Width - 1, maxX); x++)
            {
                if (plot.Contains(x + z * _grid.Width))
                {
                    return true;
                }
            }
        }

        return false;
    }

    internal bool CanReach(Vector3 start, Vector3 goal)
    {
        int from = Cell(start);
        int to = Cell(goal);
        return CanReach(from, to);
    }

    internal bool CanReach(int from, int to) => from >= 0 && to >= 0 && _map.AreConnected(from, to);

    public Vector2Int Coordinates(int cell) => new Vector2Int(cell % _grid.Width, cell / _grid.Width);

    // Stop reservations move ahead of the unit. Combat uses its current cell and allows shared cells.
    public int UpdateUnitPosition(CUnitManager unit, int previous)
    {
        _grid.GetXY(unit.transform.position, out int x, out int y);
        int cell = x >= 0 && x < _grid.Width && y >= 0 && y < _grid.Height ? x + y * _grid.Width : -1;

        if (cell == previous)
        {
            return cell;
        }

        _combatSearch.SetCell(unit, cell);
        return cell;
    }

    public void RemoveUnitPosition(CUnitManager unit) => _combatSearch.SetCell(unit, -1);
    public void EnqueueTargetSearch(CUnitManager unit, float range, int ticket) => _combatSearch.Enqueue(unit, range, ticket);
    internal void EnqueueDefenseSearch(CRecruitmentBuilding outpost, float range) => _combatSearch.Enqueue(outpost, range);
    internal CCombatTargetSearch CombatSearch => _combatSearch;

    internal static float PlanarDistanceSquared(Vector3 from, Vector3 to)
    {
        Vector3 delta = to - from;
        return delta.x * delta.x + delta.z * delta.z;
    }

    public int WalkableCell(Vector2Int point)
    {

        if (point.x < 0 || point.x >= _grid.Width || point.y < 0 || point.y >= _grid.Height)
        {
            return -1;
        }

        int cell = point.x + point.y * _grid.Width;
        return _map.Regions[cell] >= 0 ? cell : -1;
    }

    internal bool CanSpawnRecruit(int cell, float radius, bool support) =>
        IsClearForBuilding(cell) && CanStop(null, cell, false, radius, support);

    internal bool CanStop(CUnitManager unit, int cell, bool allowAlliedSupport = false) =>
        CanStop(unit, cell, allowAlliedSupport, unit.Navigation.OccupancyRadius, unit.Role == EUnitNavigationRole.Support);

    private bool CanStop(CUnitManager unit, int cell, bool allowAlliedSupport, float radius, bool checkFormation)
    {

        if (cell < 0 || BlocksStop(unit, _stops[cell], allowAlliedSupport) ||
            (_goals[cell] != null && _goals[cell] != unit) ||
            (checkFormation && _formationGoals[cell] != null && _formationGoals[cell] != unit) ||
            (_transitCounts[cell] > 0 && (unit == null || _transitTeams[cell] != unit.TeamId)))
        {
            return false;
        }

        if (unit != null && _goals[cell] == unit && _yieldingSupports.TryGetValue(cell, out CUnitManager support) &&
            support != null && support.isActiveAndEnabled)
        {
            Vector3 offset = support.transform.position - Position(cell);
            float distance = offset.x * offset.x + offset.z * offset.z;

            if (OverlapsStop(unit, support, radius, distance))
            {
                return false;
            }

        }

        int reach = Mathf.CeilToInt((radius + _largestStopRadius) / _grid.CellSize) - 1;
        Vector2Int center = Coordinates(cell);

        for (int y = Mathf.Max(0, center.y - reach); y <= Mathf.Min(_grid.Height - 1, center.y + reach); y++)
        {

            for (int x = Mathf.Max(0, center.x - reach); x <= Mathf.Min(_grid.Width - 1, center.x + reach); x++)
            {
                int nearby = x + y * _grid.Width;
                float distance = (new Vector2Int(x, y) - center).sqrMagnitude * _grid.CellSize * _grid.CellSize;

                if ((BlocksStop(unit, _stops[nearby], allowAlliedSupport) &&
                     OverlapsStop(unit, _stops[nearby], radius, distance)) ||
                    OverlapsStop(unit, _goals[nearby], radius, distance) ||
                    (checkFormation && OverlapsStop(unit, _formationGoals[nearby], radius, distance)))
                {
                    return false;
                }

            }

        }

        return true;
    }

    private static bool BlocksStop(CUnitManager unit, CUnitManager other, bool allowAlliedSupport) =>
        other != null && other != unit &&
        !(allowAlliedSupport && other.Role == EUnitNavigationRole.Support && other.TeamId == unit.TeamId);

    public bool MustYieldToLeaderGoal(CUnitManager support, int cell, bool includeSettledLeaders = false)
    {
        float radius = support.Navigation.OccupancyRadius;
        int reach = Mathf.CeilToInt((radius + _largestStopRadius) / _grid.CellSize) - 1;
        Vector2Int center = Coordinates(cell);

        for (int y = Mathf.Max(0, center.y - reach); y <= Mathf.Min(_grid.Height - 1, center.y + reach); y++)
        {

            for (int x = Mathf.Max(0, center.x - reach); x <= Mathf.Min(_grid.Width - 1, center.x + reach); x++)
            {
                int nearby = x + y * _grid.Width;
                CUnitManager leader = _goals[nearby];
                CUnitManager stop = _stops[nearby];
                float distance = (new Vector2Int(x, y) - center).sqrMagnitude * _grid.CellSize * _grid.CellSize;

                if ((leader != null && leader.Role == EUnitNavigationRole.Leader &&
                     leader.TeamId == support.TeamId && OverlapsStop(support, leader, radius, distance)) ||
                    (includeSettledLeaders && stop != null && stop.Role == EUnitNavigationRole.Leader &&
                     stop.Navigation.IsSettled && OverlapsStop(support, stop, radius, distance)))
                {
                    return true;
                }

            }

        }

        return false;
    }

    private static bool OverlapsStop(CUnitManager unit, CUnitManager other, float radius, float distance)
    {

        if (other == null || other == unit)
        {
            return false;
        }

        float clearance = radius + other.Navigation.OccupancyRadius;
        return distance + 0.00001f < clearance * clearance;
    }

    private bool CanTravel(CUnitManager unit, int cell)
    {
        CUnitManager stop = _stops[cell];
        return (stop == null || stop.TeamId == unit.TeamId) &&
            (_transitCounts[cell] == 0 || _transitTeams[cell] == unit.TeamId);
    }

    public CUnitManager FindPursuitBlocker(CUnitManager unit, int from, int to)
    {

        if (!CGridSteps.CanStep(from, to, _grid.Width, _map.Regions))
        {
            return null;
        }

        CUnitManager blocker = EnemyBlockingTravelCell(unit, to);
        Vector2Int delta = Coordinates(to) - Coordinates(from);

        if (blocker == null && delta.x != 0 && delta.y != 0)
        {
            blocker = EnemyBlockingTravelCell(unit, from + delta.x) ?? EnemyBlockingTravelCell(unit, to - delta.x);
        }

        if (blocker != null)
        {
            return blocker;
        }

        // A unit can also block the landing through its radius without standing in the landing cell.
        float radius = unit.Navigation.OccupancyRadius;
        int reach = Mathf.CeilToInt((radius + _largestStopRadius) / _grid.CellSize) - 1;
        Vector2Int center = Coordinates(to);
        Vector3 landing = Position(to);
        float best = float.PositiveInfinity;

        for (int y = Mathf.Max(0, center.y - reach); y <= Mathf.Min(_grid.Height - 1, center.y + reach); y++)
        {

            for (int x = Mathf.Max(0, center.x - reach); x <= Mathf.Min(_grid.Width - 1, center.x + reach); x++)
            {
                CUnitManager candidate = _stops[x + y * _grid.Width];

                if (candidate == null || candidate.TeamId == unit.TeamId || !candidate.isActiveAndEnabled)
                {
                    continue;
                }

                float distance = PlanarDistanceSquared(landing, candidate.transform.position);
                float stopDistance = PlanarDistanceSquared(landing, Position(x + y * _grid.Width));

                if (distance < best && OverlapsStop(unit, candidate, radius, distance) &&
                    OverlapsStop(unit, candidate, radius, stopDistance))
                {
                    blocker = candidate;
                    best = distance;
                }

            }

        }

        return blocker;
    }

    private CUnitManager EnemyBlockingTravelCell(CUnitManager unit, int cell)
    {
        CUnitManager stop = _stops[cell];

        if (stop != null && stop.isActiveAndEnabled && stop.TeamId != unit.TeamId && _combatSearch.OccupiesCell(stop, cell))
        {
            return stop;
        }

        return _transitCounts[cell] > 0 && _transitTeams[cell] != unit.TeamId
            ? _combatSearch.GetEnemyInCell(unit, cell)
            : null;
    }

    public int ClaimGoal(CUnitManager unit, int requested, int start, bool expand = false)
    {

        if (requested < 0)
        {
            return -1;
        }

        CUnitManager blocker = _stops[requested];

        if (unit.Role == EUnitNavigationRole.Leader && CanStop(unit, requested, allowAlliedSupport: true))
        {
            _goals[requested] = unit;

            if (!BlocksStop(unit, blocker, allowAlliedSupport: true) && blocker != null && blocker != unit)
            {
                _yieldingSupports[requested] = blocker;
            }

            return requested;
        }

        int goal = FindStopNear(unit, requested, start, 4);

        for (int radius = 8; expand && goal < 0 && radius <= 12; radius += 4)
        {
            goal = FindStopNear(unit, requested, start, radius);
        }

        if (goal >= 0)
        {
            _goals[goal] = unit;
        }

        return goal;
    }

    public void ReleaseGoal(CUnitManager unit, int cell)
    {

        if (cell >= 0 && _goals[cell] == unit)
        {
            _goals[cell] = null;
            _yieldingSupports.Remove(cell);
        }

    }

    internal int ClaimReturnGoal(CUnitManager unit, Vector3 destination, int start)
    {
        int exact = Cell(destination);

        if (CanReach(start, exact) && CanStop(unit, exact))
        {
            _goals[exact] = unit;
            return exact;
        }

        _grid.GetXY(destination, out int x, out int z);
        int best = -1;
        int bestDistance = int.MaxValue;

        for (int row = z - 4; row <= z + 4; row++)
        {
            for (int column = x - 4; column <= x + 4; column++)
            {
                int distance = (row - z) * (row - z) + (column - x) * (column - x);
                int cell = WalkableCell(new Vector2Int(column, row));

                if (distance >= bestDistance || !CanReach(start, cell) || !CanStop(unit, cell))
                {
                    continue;
                }

                best = cell;
                bestDistance = distance;
            }
        }

        if (best >= 0)
        {
            _goals[best] = unit;
        }

        return best;
    }

    public int ClaimPursuitGoal(CUnitManager unit, int start, Vector3 target, float range, int excluded)
    {
        Vector3 extent = new Vector3(range, 0f, range);
        _grid.GetXY(target - extent, out int minX, out int minY);
        _grid.GetXY(target + extent, out int maxX, out int maxY);
        float rangeSquared = range * range;
        float preferredRange = Mathf.Max(0f, range - _grid.CellSize * 0.4f);
        float preferredSquared = preferredRange * preferredRange;
        int best = -1;
        float bestCost = float.PositiveInfinity;
        int lastRow = Mathf.Min(maxY, _grid.Height - 1);
        int lastColumn = Mathf.Min(maxX, _grid.Width - 1);

        for (int y = Mathf.Max(0, minY); y <= lastRow; y++)
        {

            for (int x = Mathf.Max(0, minX); x <= lastColumn; x++)
            {
                int cell = x + y * _grid.Width;
                float targetDistance = PlanarDistanceSquared(Position(cell), target);

                if (cell == start || cell == excluded || targetDistance > rangeSquared || !_map.AreConnected(start, cell))
                {
                    continue;
                }

                float cost = CGridSteps.Distance(start, cell, _grid.Width) +
                    (targetDistance > preferredSquared ? 10f : 0f);

                if (cost >= bestCost || (unit.Role == EUnitNavigationRole.Leader && !unit.Combat.InPursuitArea(Position(cell))) ||
                    !CanStop(unit, cell))
                {
                    continue;
                }

                best = cell;
                bestCost = cost;
            }

        }

        if (best >= 0)
        {
            _goals[best] = unit;
        }

        return best;
    }

    public bool IsUsablePursuitGoal(CUnitManager unit, int goal, Vector3 target, float range) =>
        PlanarDistanceSquared(Position(goal), target) <= range * range && CanStop(unit, goal) &&
        (unit.Role != EUnitNavigationRole.Leader || unit.Combat.InPursuitArea(Position(goal)));

    internal bool HasClearLine(int from, int to)
    {
        Vector2Int origin = Coordinates(from);
        Vector2Int delta = Coordinates(to) - origin;
        int steps = Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.y));
        int previous = from;

        for (int i = 1; i <= steps; i++)
        {
            int next = WalkableCell(origin + Vector2Int.RoundToInt((Vector2)delta * (i / (float)steps)));

            if (next < 0 || !CGridSteps.CanStep(previous, next, _grid.Width, _map.Regions))
            {
                return false;
            }

            previous = next;
        }

        return true;
    }

    public int FindStopNear(CUnitManager unit, int requested, int start, int radius, int anchor = -1)
    {

        if (CanStop(unit, requested) && (anchor < 0 || HasClearLine(anchor, requested)))
        {
            return requested;
        }

        Vector2Int center = Coordinates(requested);
        Vector2Int origin = Coordinates(start);
        int best = -1;
        int bestDistance = int.MaxValue;
        int bestTravel = int.MaxValue;

        for (int y = -radius; y <= radius; y++)
        {

            for (int x = -radius; x <= radius; x++)
            {
                int distance = x * x + y * y;

                if (distance > radius * radius || distance > bestDistance)
                {
                    continue;
                }

                Vector2Int point = center + new Vector2Int(x, y);
                int candidate = WalkableCell(point);
                int travel = (point - origin).sqrMagnitude;

                if (!CanStop(unit, candidate) || (distance == bestDistance && travel >= bestTravel) ||
                    (anchor >= 0 && !HasClearLine(anchor, candidate)))
                {
                    continue;
                }

                best = candidate;
                bestDistance = distance;
                bestTravel = travel;
            }

        }

        return best;
    }

    public int ClaimFormationGoal(CUnitManager unit, int requested, int start, int radius, int anchor)
    {
        int goal = requested >= 0 ? FindStopNear(unit, requested, start, radius, anchor) : -1;

        if (goal < 0)
        {
            goal = FindStopNear(unit, anchor, start, 8, anchor);
        }


        if (goal >= 0)
        {
            _formationGoals[goal] = unit;
        }

        return goal;
    }

    public void ReleaseFormationGoal(CUnitManager unit, int cell)
    {

        if (cell >= 0 && _formationGoals[cell] == unit)
        {
            _formationGoals[cell] = null;
        }

    }

    // A stalled boss may traverse friendly ranks, never occupy them or skip a terrain step.
    internal int ReserveQueueExit(CUnitManager unit, int from, Vector3 target, List<int> waypoints, List<int> swept,
        bool passFriendlyRanks)
    {
        int maxSteps = passFriendlyRanks ? 10 : 5;
        float bestDistance = PlanarDistanceSquared(Position(from), target);
        int best = -1;
        _localFrontier.Clear();
        _localLinks.Clear();
        _localFrontier.Enqueue(from);
        _localLinks.Add(from, from);

        for (int depth = 0; depth < maxSteps && best < 0 && _localFrontier.Count > 0; depth++)
        {
            int count = _localFrontier.Count;

            for (int i = 0; i < count; i++)
            {
                int cell = _localFrontier.Dequeue();

                for (int j = 0; j < 8; j++)
                {
                    int next = CGridSteps.Neighbor(cell, j, _grid.Width, _grid.Height);

                    if (_localLinks.ContainsKey(next) ||
                        !(passFriendlyRanks ? CanTravelStep(unit, cell, next) : OpenQueueStep(unit, cell, next)))
                    {
                        continue;
                    }

                    _localLinks.Add(next, cell);
                    _localFrontier.Enqueue(next);
                    float distance = PlanarDistanceSquared(Position(next), target);

                    if (distance < bestDistance && (!passFriendlyRanks || CanStop(unit, next)))
                    {
                        bestDistance = distance;
                        best = next;
                    }
                }
            }
        }

        if (best < 0)
        {
            return -1;
        }

        _probeCells.Clear();

        for (int cell = best; cell != from; cell = _localLinks[cell])
        {
            _probeCells.Add(cell);
        }

        _probeCells.Reverse();
        return TryReserveRoute(unit, from, best, _probeCells, waypoints, swept) ? best : -1;
    }

    private bool OpenQueueStep(CUnitManager unit, int from, int next)
    {
        if (next < 0 || _transitCounts[next] != 0 || !CanTravelStep(unit, from, next) || !CanStop(unit, next))
        {
            return false;
        }

        Vector2Int delta = Coordinates(next) - Coordinates(from);
        return delta.x == 0 || delta.y == 0 ||
            (_stops[from + delta.x] == null && _stops[next - delta.x] == null);
    }

    public int LocalStep(CUnitManager unit, int from, int goal, float radius)
    {
        _localFrontier.Clear();
        _localLinks.Clear();
        _localFrontier.Enqueue(from);
        _localLinks.Add(from, from);
        Vector2Int origin = Coordinates(from);
        Vector2Int target = Coordinates(goal);
        Vector2Int delta = target - origin;
        int steps = Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.y));

        for (int i = Mathf.Min(steps, 5); i > 0; i--)
        {
            Vector2Int point = origin + Vector2Int.RoundToInt((Vector2)delta * (i / (float)steps));
            int candidate = WalkableCell(point);

            if (CanReachStop(unit, from, candidate, radius))
            {
                return candidate;
            }

        }

        int best = -1;
        int bestDistance = (target - origin).sqrMagnitude;

        while (_localFrontier.Count > 0)
        {
            int cell = _localFrontier.Dequeue();
            int first = _localLinks[cell];
            int distance = (target - Coordinates(cell)).sqrMagnitude;

            if (first != from && distance < bestDistance)
            {
                bestDistance = distance;
                best = first;
            }

            if (cell == goal && best >= 0)
            {
                return best;
            }

            for (int direction = 0; direction < 8; direction++)
            {
                int next = CGridSteps.Neighbor(cell, direction, _grid.Width, _grid.Height);

                if (next < 0 || _localLinks.ContainsKey(next))
                {
                    continue;
                }

                Vector2Int offset = Coordinates(next) - origin;

                if (Mathf.Max(Mathf.Abs(offset.x), Mathf.Abs(offset.y)) > 5 ||
                    !CanTravelStep(unit, cell, next))
                {
                    continue;
                }

                int landing = first == from && CanReachStop(unit, from, next, radius) ? next : first;
                _localLinks.Add(next, landing);
                _localFrontier.Enqueue(next);
            }

        }

        return best;
    }

    private bool CanReachStop(CUnitManager unit, int from, int to, float radius)
    {

        if (!CanStop(unit, to))
        {
            return false;
        }

        Vector2Int delta = Coordinates(to) - Coordinates(from);

        if (Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.y)) == 1)
        {
            return CanTravelStep(unit, from, to);
        }

        _probeCells.Clear();
        return CollectStraight(unit, from, to, radius, _probeCells) ||
            CollectRoute(unit, from, to, null, null);
    }

    internal bool TryHalt(CUnitManager unit, int reserved, int current)
    {
        if (current < 0 || reserved < 0 || _stops[reserved] != unit ||
            _map.Regions[current] < 0 || !CanStop(unit, current))
        {
            return false;
        }

        _stops[reserved] = null;
        _stops[current] = unit;
        return true;
    }

    internal int WithdrawalGoal(int from, Vector3 exit)
    {
        int exact = Cell(exit);

        if (CanReach(from, exact))
        {
            return exact;
        }

        _grid.GetXY(exit, out int x, out int z);
        int range = Mathf.CeilToInt(2.5f / CellSize);
        float best = 2.5f * 2.5f;
        int goal = -1;

        for (int row = z - range; row <= z + range; row++)
        {
            for (int column = x - range; column <= x + range; column++)
            {
                int cell = WalkableCell(new Vector2Int(column, row));

                if (!CanReach(from, cell))
                {
                    continue;
                }

                float distance = PlanarDistanceSquared(Position(cell), exit);

                if (distance <= best)
                {
                    best = distance;
                    goal = cell;
                }
            }
        }

        return goal;
    }

    public int Register(CUnitManager unit)
    {
        _largestStopRadius = Mathf.Max(_largestStopRadius, unit.Navigation.OccupancyRadius);
        Vector3 position = unit.transform.position;
        int cell = Cell(position);

        if (unit.Retreating && cell >= 0)
        {
            return cell;
        }

        if (CanSpawnAt(unit, cell))
        {
            _stops[cell] = unit;
            return cell;
        }

        int best = FindNearestSpawnCell(unit, position);

        if (best >= 0 && !unit.Retreating)
        {
            _stops[best] = unit;
        }

        return best;
    }

    private int FindNearestSpawnCell(CUnitManager unit, Vector3 position)
    {
        _grid.GetXY(position, out int x, out int y);
        int width = _map.Width;
        int height = _map.Height;
        x = Mathf.Clamp(x, 0, width - 1);
        y = Mathf.Clamp(y, 0, height - 1);
        float bestDistance = float.PositiveInfinity;
        int best = -1;

        void Consider(int column, int row)
        {
            int index = column + row * width;

            if (_map.Regions[index] < 0)
            {
                return;
            }

            float distance = (Position(index) - position).sqrMagnitude;

            // Preserve the original row-major tie break, including on uneven terrain.
            if ((distance < bestDistance || (distance == bestDistance && index < best)) &&
                CanSpawnAt(unit, index))
            {
                bestDistance = distance;
                best = index;
            }

        }

        for (int radius = 0; radius < Mathf.Max(width, height); radius++)
        {
            int left = x - radius;
            int right = x + radius;
            int bottom = y - radius;
            int top = y + radius;

            for (int col = Mathf.Max(0, left); col <= Mathf.Min(width - 1, right); col++)
            {

                if (bottom >= 0)
                {
                    Consider(col, bottom);
                }

                if (radius > 0 && top < height)
                {
                    Consider(col, top);
                }

            }

            for (int row = Mathf.Max(0, bottom + 1); row <= Mathf.Min(height - 1, top - 1); row++)
            {

                if (left >= 0)
                {
                    Consider(left, row);
                }

                if (right < width)
                {
                    Consider(right, row);
                }

            }

            // GetXY rounds to the nearest cell. Every unvisited cell is at least
            // (radius + 0.5) cells away on one axis, even for a clamped origin.
            float lowerBound = radius * _grid.CellSize;

            if (bestDistance < lowerBound * lowerBound)
            {
                break;
            }

        }

        return best;
    }

    private bool CanSpawnAt(CUnitManager unit, int cell) =>
        CanStop(unit, cell) && _transitCounts[cell] == 0;

    private bool CanTravelStep(CUnitManager unit, int from, int to)
    {
        if (!CGridSteps.CanStep(from, to, _grid.Width, _map.Regions) || !CanTravel(unit, to))
        {
            return false;
        }

        Vector2Int delta = Coordinates(to) - Coordinates(from);
        return delta.x == 0 || delta.y == 0 ||
            (CanTravel(unit, from + delta.x) && CanTravel(unit, to - delta.x));
    }

    public bool TryReserveStep(CUnitManager unit, int from, int to, List<int> swept)
    {

        if (_stops[from] != unit || !CanStop(unit, to) || !CanTravelStep(unit, from, to))
        {
            return false;
        }

        swept.Add(from);
        swept.Add(to);
        Vector2Int delta = Coordinates(to) - Coordinates(from);

        if (delta.x != 0 && delta.y != 0)
        {
            swept.Add(from + delta.x);
            swept.Add(to - delta.x);
        }

        ReserveTransit(unit, from, to, swept);
        return true;
    }

    public bool TryReserveStraight(CUnitManager unit, int from, int to, float radius, List<int> swept)
    {

        if (_stops[from] != unit || !CanStop(unit, to) || !CollectStraight(unit, from, to, radius, swept))
        {
            return false;
        }

        ReserveTransit(unit, from, to, swept);
        return true;
    }

    public bool TryReserveRoute(CUnitManager unit, int from, int to, IEnumerable<int> path,
        List<int> waypoints, List<int> swept)
    {

        if (_stops[from] != unit || !CanStop(unit, to) || !CollectRoute(unit, from, to, path, waypoints))
        {
            waypoints.Clear();
            return false;
        }

        swept.AddRange(_routeCells);
        ReserveTransit(unit, from, to, swept);
        return true;
    }

    private bool CollectRoute(CUnitManager unit, int from, int to, IEnumerable<int> path, List<int> waypoints)
    {
        _routeCells.Clear();
        _routeCells.Add(from);
        int previous = from;

        if (path != null)
        {

            foreach (int next in path)
            {

                if (!CollectRouteStep(unit, previous, next, waypoints))
                {
                    return false;
                }

                if (next == to)
                {
                    return true;
                }

                previous = next;
            }

            return false;
        }

        Vector2Int origin = Coordinates(from);
        Vector2Int delta = Coordinates(to) - origin;
        int steps = Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.y));

        for (int i = 1; i <= steps; i++)
        {
            int next = WalkableCell(origin + Vector2Int.RoundToInt((Vector2)delta * (i / (float)steps)));

            if (!CollectRouteStep(unit, previous, next, waypoints))
            {
                return false;
            }

            previous = next;
        }

        return steps > 0;
    }

    private bool CollectRouteStep(CUnitManager unit, int from, int to, List<int> waypoints)
    {

        if (to < 0 || from == to || !CanTravelStep(unit, from, to))
        {
            return false;
        }

        Vector2Int delta = Coordinates(to) - Coordinates(from);

        if (delta.x != 0 && delta.y != 0)
        {
            _routeCells.Add(from + delta.x);
            _routeCells.Add(to - delta.x);
        }

        _routeCells.Add(to);
        waypoints?.Add(to);
        return true;
    }

    private bool CollectStraight(CUnitManager unit, int from, int to, float radius, List<int> swept)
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

                if (cell < 0 || !CanTravel(unit, cell))
                {
                    swept.Clear();
                    return false;
                }

                swept.Add(cell);
            }

        }

        return true;
    }

    private void ReserveTransit(CUnitManager unit, int from, int to, List<int> swept)
    {

        foreach (int cell in swept)
        {
            _transitTeams[cell] = unit.TeamId;
            _transitCounts[cell]++;
        }

        _stops[from] = null;
        _stops[to] = unit;
    }

    public void AdvanceStraight(Vector3 position, int occupied, int end, float radius, List<int> swept)
    {
        Vector3 destination = Position(end);

        for (int i = swept.Count - 1; i >= 0; i--)
        {
            int cell = swept[i];

            if (cell == occupied || IntersectsCell(position, destination, Position(cell), radius))
            {
                continue;
            }

            _transitCounts[cell]--;
            swept[i] = swept[swept.Count - 1];
            swept.RemoveAt(swept.Count - 1);
        }

    }

    public void ReleaseTransit(List<int> swept)
    {

        foreach (int cell in swept)
        {
            _transitCounts[cell]--;
        }

        swept.Clear();
    }

    public void ReleaseStop(CUnitManager unit, int cell)
    {

        if (cell >= 0 && _stops[cell] == unit)
        {
            _stops[cell] = null;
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

    public void Enqueue(SNavigationRequest request) => _pending.Enqueue(request);

    public void Tick()
    {
        _combatSearch.Tick();

        if (_objectiveJobRunning && _objectiveJob.IsCompleted)
        {
            _objectiveJob.Complete();
            _objectiveJobRunning = false;
            _objectiveHeap.Dispose();
            _objectiveNodes.Dispose();
        }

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
            slot.Job.ExactPath = request.Unit.Role == EUnitNavigationRole.Support;
            slot.Job.Stamp++;
            slot.Handle = slot.Job.Schedule();
            slot.Running = true;
        }

    }

    private static bool Current(SNavigationRequest request) =>
        request.Unit != null && request.Unit.isActiveAndEnabled && request.Unit.Navigation.isActiveAndEnabled &&
        request.Unit.Navigation.IsCurrent(request);

    private void ReleaseObjectiveFlow()
    {

        if (_objectiveJobRunning)
        {
            _objectiveJob.Complete();
            _objectiveJobRunning = false;
            _objectiveHeap.Dispose();
            _objectiveNodes.Dispose();
        }

        if (_objectiveFlow.IsCreated)
        {
            _objectiveFlow.Dispose();
        }

    }

    public void Dispose()
    {
        _combatSearch.Dispose();
        ReleaseObjectiveFlow();

        foreach (CSlot slot in _slots)
        {
            slot.Dispose();
        }

        _map.Dispose();
    }
}
