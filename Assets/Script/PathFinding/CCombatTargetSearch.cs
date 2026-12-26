using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;

internal sealed partial class CCombatTargetSearch : IDisposable
{
    private const int CellsPerBucket = 4;
    private static readonly ProfilerMarker SnapshotMarker = new ProfilerMarker("CombatTargets.SnapshotAndSchedule");
    private static readonly ProfilerMarker PublishMarker = new ProfilerMarker("CombatTargets.Publish");

    private struct SRequest
    {
        public CUnitManager Unit;
        public CRecruitmentBuilding Outpost;
        public int Ticket, SpawnVersion;
        public float Range;
    }

    private struct SQuery
    {
        public float2 Position, Origin;
        public float AttackSquared;
        public bool LimitPursuit;
        public int Team, IgnoredId;
        public float Range;
    }

    private struct STarget
    {
        public float2 Position;
        public int Team, Index, Id;
    }

    [BurstCompile]
    private struct SFindNearestEnemyJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<SQuery> Queries;
        [ReadOnly] public NativeParallelMultiHashMap<int, STarget> Targets;
        [WriteOnly] public NativeArray<int> Results;
        public float2 BucketOrigin;
        public float InverseBucketSize;
        public int Columns, Rows;

        public void Execute(int index)
        {
            SQuery query = Queries[index];
            float2 offset = query.Position - BucketOrigin;
            int2 min = math.max(0, (int2)math.floor((offset - query.Range) * InverseBucketSize));
            int2 max = math.min(new int2(Columns - 1, Rows - 1),
                (int2)math.floor((offset + query.Range) * InverseBucketSize));
            float best = query.Range * query.Range;
            int nearest = -1;

            for (int y = min.y; y <= max.y; y++)
            {

                for (int x = min.x; x <= max.x; x++)
                {

                    if (!Targets.TryGetFirstValue(x + y * Columns, out STarget target,
                        out NativeParallelMultiHashMapIterator<int> iterator))
                    {
                        continue;
                    }

                    do
                    {
                        float distance = math.distancesq(query.Position, target.Position);

                        if (query.Team != target.Team && query.IgnoredId != target.Id && distance <= best &&
                        (!query.LimitPursuit || distance <= query.AttackSquared ||
                            math.distancesq(query.Origin, target.Position) <= query.Range * query.Range) &&
                            (distance < best || nearest < 0 || target.Index < nearest))
                        {
                            best = distance;
                            nearest = target.Index;
                        }

                    } while (Targets.TryGetNextValue(out target, ref iterator));

                }

            }

            Results[index] = nearest;
        }
    }

    private readonly CGrid<bool> _grid;
    private readonly int _columns, _rows;
    private readonly Dictionary<CUnitManager, int> _cells = new Dictionary<CUnitManager, int>();
    private readonly Dictionary<CUnitManager, SRequest> _waiting = new Dictionary<CUnitManager, SRequest>();
    private readonly Dictionary<CRecruitmentBuilding, float> _outpostWaiting = new Dictionary<CRecruitmentBuilding, float>();
    private readonly List<SRequest> _requests = new List<SRequest>();
    private readonly List<(CUnitManager Unit, int SpawnVersion)> _lookup = new List<(CUnitManager, int)>();
    private readonly List<float2> _positions = new List<float2>();
    private readonly Dictionary<CUnitManager, int> _attackers = new Dictionary<CUnitManager, int>();
    private NativeParallelMultiHashMap<int, STarget> _targets =
        new NativeParallelMultiHashMap<int, STarget>(128, Allocator.Persistent);
    private NativeList<SQuery> _queries = new NativeList<SQuery>(128, Allocator.Persistent);
    private NativeList<int> _results = new NativeList<int>(128, Allocator.Persistent);
    private JobHandle _handle;
    private bool _running;

    public CCombatTargetSearch(CGrid<bool> grid)
    {
        _grid = grid;
        _columns = (grid.Width + CellsPerBucket - 1) / CellsPerBucket;
        _rows = (grid.Height + CellsPerBucket - 1) / CellsPerBucket;
        _enemyBuckets = new List<CUnitManager>[_columns * _rows];
    }

    public void SetCell(CUnitManager unit, int cell)
    {
        UpdateEnemyBucket(unit, cell);

        if (cell < 0)
        {
            _cells.Remove(unit);
            _waiting.Remove(unit);
            return;
        }

        _cells[unit] = cell;
    }

    public void Enqueue(CUnitManager unit, float range, int ticket)
    {
        _waiting[unit] = new SRequest { Unit = unit, Range = range, Ticket = ticket, SpawnVersion = unit.SpawnVersion };
    }

    public void Enqueue(CRecruitmentBuilding outpost, float range)
    {
        _outpostWaiting[outpost] = range;
    }

    public bool OccupiesCell(CUnitManager unit, int cell) =>
        _cells.TryGetValue(unit, out int occupied) && cell == occupied;

    internal Dictionary<CUnitManager, int>.KeyCollection RegisteredUnits => _cells.Keys;

    public CUnitManager GetEnemyInCell(CUnitManager unit, int cell)
    {
        CUnitManager nearest = null;
        float best = float.PositiveInfinity;
        Vector3 origin = unit.transform.position;

        foreach (KeyValuePair<CUnitManager, int> entry in _cells)
        {
            CUnitManager candidate = entry.Key;

            if (entry.Value != cell || candidate == null || !candidate.isActiveAndEnabled || candidate.TeamId == unit.TeamId)
            {
                continue;
            }

            float distance = CNavigationScheduler.PlanarDistanceSquared(origin, candidate.transform.position);

            if (distance < best)
            {
                nearest = candidate;
                best = distance;
            }

        }

        return nearest;
    }

    public void Tick()
    {

        if (_running)
        {

            if (!_handle.IsCompleted)
            {
                return;
            }

            using (PublishMarker.Auto())
            {
                _handle.Complete();

                for (int i = 0; i < _requests.Count; i++)
                {
                    SRequest request = _requests[i];
                    int result = _results[i];
                    (CUnitManager Unit, int SpawnVersion) target = result >= 0 ? _lookup[result] : default;

                    if (request.Outpost != null)
                    {
                        request.Outpost.AcceptDefenseTarget(target.Unit, target.SpawnVersion);
                        continue;
                    }

                    if (request.Unit == null || !request.Unit.isActiveAndEnabled ||
                        request.Unit.SpawnVersion != request.SpawnVersion || !_cells.ContainsKey(request.Unit))
                    {
                        continue;
                    }

                if (result >= 0 && request.Unit.Role == EUnitNavigationRole.Enemy &&
                    !request.Unit.Stats.Milestone && request.Unit.Combat.Target == null)
                {
                    target = _lookup[SpreadTarget(_queries[i], result, request.Unit.transform.position)];
                }

                bool searching = request.Unit.Role == EUnitNavigationRole.Enemy && request.Unit.Combat.Target == null;
                request.Unit.Combat?.AcceptTarget(request.Ticket, target.Unit, target.SpawnVersion);

                if (searching && request.Unit.Combat.Target != null)
                {
                    CountAttacker(request.Unit.Combat.Target);
                }
                }

            }

            _running = false;
        }

        if (_waiting.Count == 0 && _outpostWaiting.Count == 0)
        {
            return;
        }

        using (SnapshotMarker.Auto())
        {
            Schedule();
        }

    }

    private void CountAttacker(CUnitManager target)
    {
        _attackers.TryGetValue(target, out int count);
        _attackers[target] = count + 1;
    }

    // Resolve contested first picks in publication order, including simultaneous arrivals.
    private int SpreadTarget(SQuery query, int nearest, Vector3 position)
    {
        if (!_attackers.ContainsKey(_lookup[nearest].Unit))
        {
            return nearest;
        }

        float distanceToFirst = math.distance(query.Position, _positions[nearest]);
        float range = math.min(query.Range, distanceToFirst + 1.5f);

        // Keep normal fire distribution outside outpost encounters.
        if (distanceToFirst * distanceToFirst <= query.AttackSquared && range * range > query.AttackSquared &&
            CRecruitmentBuilding.NearestEnemyPost(position, query.Team, query.Range) != null)
        {
            range = math.min(range, math.sqrt(query.AttackSquared));
        }
        float bucketSize = _grid.CellSize * CellsPerBucket;
        Vector3 origin = _grid.OriginPosition;
        float2 offset = query.Position - new float2(origin.x, origin.z) + _grid.CellSize * 0.5f;
        int2 min = math.max(0, (int2)math.floor((offset - range) / bucketSize));
        int2 max = math.min(new int2(_columns - 1, _rows - 1), (int2)math.floor((offset + range) / bucketSize));
        float best = float.PositiveInfinity;
        int choice = nearest;

        for (int y = min.y; y <= max.y; y++)
        {
            for (int x = min.x; x <= max.x; x++)
            {
                if (!_targets.TryGetFirstValue(x + y * _columns, out STarget item, out NativeParallelMultiHashMapIterator<int> iterator))
                {
                    continue;
                }

                do
                {
                    float distance = math.distancesq(query.Position, item.Position);

                    if (item.Team == query.Team || item.Id == query.IgnoredId || distance > range * range)
                    {
                        continue;
                    }

                    (CUnitManager unit, int version) = _lookup[item.Index];

                    if (unit == null || !unit.isActiveAndEnabled || unit.SpawnVersion != version || !unit.IsAlive)
                    {
                        continue;
                    }

                    _attackers.TryGetValue(unit, out int count);
                    float score = math.sqrt(distance) + 0.65f * count;

                    if (score < best || (score == best && item.Index < choice))
                    {
                        best = score;
                        choice = item.Index;
                    }
                }
                while (_targets.TryGetNextValue(out item, ref iterator));
            }
        }

        return choice;
    }

    private void Schedule()
    {
        _requests.Clear();
        _queries.Clear();

        foreach (SRequest request in _waiting.Values)
        {

            if (request.Unit == null || !request.Unit.isActiveAndEnabled || !_cells.ContainsKey(request.Unit) ||
                request.Unit.SpawnVersion != request.SpawnVersion)
            {
                continue;
            }

            Vector3 position = request.Unit.transform.position;
            _requests.Add(request);
            bool leader = request.Unit.Role == EUnitNavigationRole.Leader;
            Vector3 pursuitOrigin = leader ? request.Unit.Navigation.PursuitOrigin : position;
            float attack = request.Unit.Combat.AttackRadius;
            _queries.Add(new SQuery { Position = new float2(position.x, position.z), Team = request.Unit.TeamId,
                Origin = new float2(pursuitOrigin.x, pursuitOrigin.z), AttackSquared = attack * attack, LimitPursuit = leader,
                Range = request.Range, IgnoredId = request.Unit.Combat.IgnoredTargetId });
        }

        _waiting.Clear();

        foreach (KeyValuePair<CRecruitmentBuilding, float> entry in _outpostWaiting)
        {
            CRecruitmentBuilding outpost = entry.Key;

            if (outpost != null && outpost.isActiveAndEnabled && outpost.NeedsDefenseScan)
            {
                Vector3 position = outpost.transform.position;
                _requests.Add(new SRequest { Outpost = outpost });
                _queries.Add(new SQuery { Position = new float2(position.x, position.z), Team = outpost.DefenseTeam, Range = entry.Value });
            }
        }

        _outpostWaiting.Clear();

        if (_queries.Length == 0)
        {
            return;
        }

        _lookup.Clear();
        _positions.Clear();
        _attackers.Clear();
        _targets.Clear();
        _targets.Capacity = math.max(_targets.Capacity, _cells.Count);

        foreach (KeyValuePair<CUnitManager, int> pair in _cells)
        {
            CUnitManager unit = pair.Key;

            if (unit == null || !unit.isActiveAndEnabled)
            {
                continue;
            }

            Vector3 position = unit.transform.position;
            int bucket = pair.Value % _grid.Width / CellsPerBucket +
                pair.Value / _grid.Width / CellsPerBucket * _columns;
            _targets.Add(bucket, new STarget { Position = new float2(position.x, position.z), Team = unit.TeamId,
                Index = _lookup.Count, Id = unit.GetInstanceID() });
            _positions.Add(new float2(position.x, position.z));

            if (unit.Role == EUnitNavigationRole.Enemy && !unit.Retreating && unit.Combat?.Target != null)
            {
                CountAttacker(unit.Combat.Target);
            }

            _lookup.Add((unit, unit.SpawnVersion));
        }

        _results.ResizeUninitialized(_queries.Length);
        Vector3 origin = _grid.OriginPosition;
        SFindNearestEnemyJob job = new SFindNearestEnemyJob
        {
            Queries = _queries.AsArray(), Results = _results.AsArray(), Targets = _targets,
            BucketOrigin = new float2(origin.x, origin.z) - _grid.CellSize * 0.5f,
            InverseBucketSize = 1f / (_grid.CellSize * CellsPerBucket), Columns = _columns, Rows = _rows
        };
        _handle = job.Schedule(_queries.Length, 4);
        _running = true;
        JobHandle.ScheduleBatchedJobs();
    }

    public void Dispose()
    {
        _handle.Complete();
        _targets.Dispose();
        _queries.Dispose();
        _results.Dispose();
    }
}
