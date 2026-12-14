using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class CRecruitmentBuilding : MonoBehaviour
{
    private CBuildingGridFootprint _footprint;
    private BoxCollider _clickVolume;
    private CUnitFactory _factory;
    private CCarrotWallet _wallet;
    private SOUnitDefinition _definition;
    private CUnitManager _unit;
    private int _unitVersion;
    private int _leaderCapacity;
    private int _teamId;
    private int _refillCost;
    private int _readyFrame;
    private float _replacementDelay;
    private float _replacementReadyAt;
    private float _nextAttempt;
    private bool _hasSpawned;
    private bool _waitingForReplacement;
    private bool _isHouse;
    private static readonly HashSet<CRecruitmentBuilding> ActiveOutposts = new HashSet<CRecruitmentBuilding>();
    private CUnitManager[] _guards;
    private float _defenseRadius;
    private float _detectionRadius;
    private float _nextDefenseScan;
    private CUnitManager _defenseTarget;
    private int _defenseTargetVersion;

    public string DisplayName { get; private set; }
    public int Level { get; private set; }
    public string BossName { get; private set; }
    public bool AwaitsBoss => !_isHouse && !IsOutpost && _definition == null;
    internal Vector3 InformationAnchor => _clickVolume.transform.TransformPoint(
        _clickVolume.center + Vector3.up * (_clickVolume.size.y * 0.5f));
    public bool IsHouse => _isHouse && !IsOutpost;
    public bool IsOutpost => _guards != null;
    public int GuardCapacity => _guards?.Length ?? 0;
    public int AssignedGuards { get; private set; }
    internal int DefenseTeam => _teamId;
    internal CUnitManager DefenseTarget => IsDefenseTargetValid(_defenseTarget, _defenseTargetVersion) ? _defenseTarget : null;
    // Keep the previous reference until a new search confirms that the area is clear.
    internal bool IsRecheckingDefenseTarget => !ReferenceEquals(_defenseTarget, null) && DefenseTarget == null;
    public bool HasAssignedOutpost => HasLiveUnit && _unit.AssignedOutpost != null;
    public bool HasLiveUnit => _unit != null && _unit.SpawnVersion == _unitVersion && _unit.isActiveAndEnabled && _unit.IsAlive;
    public bool HasAssignedLeader => HasLiveUnit && _unit.Leader != null && _unit.Leader.CanBeSelected;
    public bool HasSpawned => _hasSpawned;
    public int RefillCost => _refillCost;
    public bool NeedsCarrots => _hasSpawned && !HasLiveUnit && _wallet.Balance < _refillCost;
    public float ReplacementSeconds => !_hasSpawned || HasLiveUnit ? 0f :
        _waitingForReplacement ? Mathf.Max(0f, _replacementReadyAt - Time.time) : _replacementDelay;

    internal void Initialize(CBuildingGridFootprint footprint, CUnitFactory factory, CCarrotWallet wallet, string displayName, int level)
    {
        _footprint = footprint;
        _clickVolume = footprint.GetComponent<BoxCollider>();
        _factory = factory;
        _wallet = wallet;
        DisplayName = displayName;
        Level = level;
        _readyFrame = Time.frameCount + 1;
    }

    internal void ConfigureBossHall(int supportCapacity, float respawnDelay)
    {
        _leaderCapacity = supportCapacity;
        _replacementDelay = respawnDelay;
    }

    internal void ConfigureHouse(SOUnitDefinition support, float refillDelay, int refillCost)
    {
        _isHouse = true;
        _definition = support;
        _teamId = support.TeamId;
        _replacementDelay = refillDelay;
        _refillCost = refillCost;
    }

    internal void AssignBoss(CBossHallOption.SBossCandidate boss)
    {
        _definition = boss.Definition;
        _teamId = _definition.TeamId;
        BossName = boss.DisplayName;
    }

    internal void ConfigureOutpost(int teamId, int capacity, float radius, float detectionRadius)
    {
        _teamId = teamId;
        _guards = new CUnitManager[Mathf.Max(1, capacity)];
        _defenseRadius = Mathf.Max(1f, radius);
        _detectionRadius = Mathf.Max(_defenseRadius, detectionRadius);
    }

    private void OnEnable()
    {
        if (IsOutpost)
        {
            ActiveOutposts.Add(this);
        }
    }

    private void OnDisable()
    {
        if (!ActiveOutposts.Remove(this))
        {
            return;
        }

        _defenseTarget = null;

        foreach (CUnitManager guard in _guards)
        {
            if (guard != null)
            {
                guard.ReleaseOutpost();
            }
        }
    }

    internal bool TryReserveGuard(CUnitManager unit)
    {
        int slot = System.Array.IndexOf(_guards, null);

        if (slot < 0 || !isActiveAndEnabled || unit.TeamId != _teamId)
        {
            return false;
        }

        _guards[slot] = unit;
        AssignedGuards++;
        return true;
    }

    internal void ReleaseGuard(CUnitManager unit)
    {
        int slot = System.Array.IndexOf(_guards, unit);

        if (slot >= 0)
        {
            _guards[slot] = null;
            AssignedGuards--;
        }
    }

    internal int GuardCell(CNavigationScheduler navigation, CUnitManager unit, int from)
    {
        int slot = System.Array.IndexOf(_guards, unit);
        return slot >= 0 ? FindGuardCell(navigation, from, slot, unit) : -1;
    }

    private int FindGuardCell(CNavigationScheduler navigation, int from, int slot, CUnitManager unit)
    {
        CGrid<bool> grid = CPathableGridHandler.Grid;
        Vector3 center = transform.position;
        Vector3 direction = Quaternion.AngleAxis(360f * slot / GuardCapacity, Vector3.up) * transform.forward;
        Vector3 preferred = center + direction * (_defenseRadius * 0.72f);
        grid.GetXY(center, out int x, out int z);
        int radius = Mathf.CeilToInt(_defenseRadius / grid.CellSize);
        float radiusSquared = _defenseRadius * _defenseRadius;
        float bestDistance = float.PositiveInfinity;
        int best = -1;

        for (int row = Mathf.Max(0, z - radius); row <= Mathf.Min(grid.Height - 1, z + radius); row++)
        {
            for (int column = Mathf.Max(0, x - radius); column <= Mathf.Min(grid.Width - 1, x + radius); column++)
            {
                int cell = column + row * grid.Width;
                Vector3 position = navigation.Position(cell);
                float distance = CNavigationScheduler.PlanarDistanceSquared(preferred, position);

                if (!grid[column, row] || distance >= bestDistance ||
                    CNavigationScheduler.PlanarDistanceSquared(center, position) > radiusSquared ||
                    !navigation.CanReach(from, cell) || (unit != null && !navigation.CanStop(unit, cell)))
                {
                    continue;
                }

                best = cell;
                bestDistance = distance;
            }
        }

        return best;
    }

    private void Update()
    {
        if (IsOutpost)
        {
            UpdateDefense();
            return;
        }

        if (_definition == null || Time.frameCount < _readyFrame || Time.time < _nextAttempt || !CPathableGridHandler.HasInstance)
        {
            return;
        }

        CNavigationScheduler navigation = CPathableGridHandler.Instance.Navigation;
        if (HasLiveUnit)
        {

            if (IsHouse && !HasAssignedLeader && !HasAssignedOutpost)
            {
                _nextAttempt = Time.time + 0.5f;
                AssignSupport(navigation, _unit);
            }

            return;
        }

        if (_hasSpawned && !_waitingForReplacement)
        {
            _waitingForReplacement = true;
            _replacementReadyAt = Time.time + _replacementDelay;
            _nextAttempt = _replacementReadyAt;
            return;
        }

        _nextAttempt = Time.time + 0.5f;
        int cost = _hasSpawned ? _refillCost : 0;

        if (_wallet.Balance < cost || !TryFindExit(navigation, out Vector3 exit))
        {
            return;
        }

        CUnitManager spawned = _factory.SpawnFromBuilding(_definition, exit, transform.rotation, null);

        if (spawned == null)
        {
            return;
        }

        float maxDisplacement = navigation.CellSize * 2f;

        if (CNavigationScheduler.PlanarDistanceSquared(spawned.transform.position, exit) > maxDisplacement * maxDisplacement ||
            !_wallet.TrySpend(cost))
        {
            _factory.Despawn(spawned);
            return;
        }

        _unit = spawned;
        _unitVersion = spawned.SpawnVersion;
        _hasSpawned = true;
        _waitingForReplacement = false;

        if (IsHouse)
        {
            AssignSupport(navigation, spawned);
        }
        else
        {
            spawned.SupportCapacity = _leaderCapacity;
        }
    }

    private void UpdateDefense()
    {
        if (AssignedGuards == 0 || DefenseTarget != null || Time.time < _nextDefenseScan || !CPathableGridHandler.HasInstance)
        {
            return;
        }

        _nextDefenseScan = Time.time + 0.25f;
        CPathableGridHandler.Instance.Navigation?.EnqueueDefenseSearch(this, _detectionRadius);
    }

    internal void AcceptDefenseTarget(CUnitManager target, int spawnVersion)
    {
        if (!isActiveAndEnabled || AssignedGuards == 0 || DefenseTarget != null)
        {
            return;
        }

        if (!ReferenceEquals(target, null) && !IsDefenseTargetValid(target, spawnVersion))
        {
            _nextDefenseScan = 0f;
            return;
        }

        _defenseTarget = target;
        _defenseTargetVersion = spawnVersion;

        if (target != null)
        {
            _nextDefenseScan = 0f;
        }
    }

    private bool IsDefenseTargetValid(CUnitManager target, int spawnVersion) =>
        target != null && target.isActiveAndEnabled && target.IsAlive && target.IsRegistered &&
        target.SpawnVersion == spawnVersion && target.TeamId != DefenseTeam &&
        CNavigationScheduler.PlanarDistanceSquared(transform.position, target.transform.position) <= _detectionRadius * _detectionRadius;

    private void AssignSupport(CNavigationScheduler navigation, CUnitManager unit)
    {
        CUnitManager[] units = FindObjectsByType<CUnitManager>(FindObjectsSortMode.None);
        CUnitManager nearest = null;
        float nearestDistance = float.PositiveInfinity;
        Vector3 exit = unit.transform.position;

        foreach (CUnitManager candidate in units)
        {
            float distance = CNavigationScheduler.PlanarDistanceSquared(transform.position, candidate.transform.position);

            if (!candidate.CanBeSelected || !candidate.IsRegistered || candidate.TeamId != _teamId ||
                distance >= nearestDistance || !navigation.CanReach(exit, candidate.transform.position))
            {
                continue;
            }

            int assigned = 0;

            foreach (CUnitManager support in units)
            {
                if (support.Role == EUnitNavigationRole.Support && support.Leader == candidate && support.IsAlive)
                {
                    assigned++;
                }
            }

            if (assigned < candidate.SupportCapacity)
            {
                nearest = candidate;
                nearestDistance = distance;
            }
        }

        CRecruitmentBuilding nearestOutpost = null;
        int from = navigation.Cell(exit);

        foreach (CRecruitmentBuilding outpost in ActiveOutposts)
        {
            float distance = CNavigationScheduler.PlanarDistanceSquared(transform.position, outpost.transform.position);

            if (outpost.DefenseTeam != _teamId || outpost.AssignedGuards >= outpost.GuardCapacity ||
                distance >= nearestDistance || outpost.FindGuardCell(navigation, from, 0, unit) < 0)
            {
                continue;
            }

            nearestOutpost = outpost;
            nearestDistance = distance;
        }

        if (nearestOutpost != null)
        {
            unit.Guard(nearestOutpost);
        }
        else if (nearest != null)
        {
            unit.Follow(nearest);
        }
    }

    private bool TryFindExit(CNavigationScheduler navigation, out Vector3 position)
    {
        Bounds plot = _footprint.LocalBounds();
        Transform marker = _footprint.transform;
        Vector3 front = marker.TransformPoint(new Vector3(plot.center.x, 0f, plot.max.z)) + marker.forward;
        CGrid<bool> grid = CPathableGridHandler.Grid;
        grid.GetXY(front, out int x, out int z);
        float best = float.PositiveInfinity;
        position = default;
        int radius = Mathf.CeilToInt(8f / grid.CellSize);

        for (int row = Mathf.Max(0, z - radius); row <= Mathf.Min(grid.Height - 1, z + radius); row++)
        {
            for (int column = Mathf.Max(0, x - radius); column <= Mathf.Min(grid.Width - 1, x + radius); column++)
            {
                int cell = column + row * grid.Width;

                if (!grid[column, row] || !navigation.IsClearForBuilding(cell))
                {
                    continue;
                }

                Vector3 candidate = navigation.Position(cell);
                float distance = CNavigationScheduler.PlanarDistanceSquared(front, candidate);

                if (distance < best)
                {
                    best = distance;
                    position = candidate;
                }
            }
        }

        return !float.IsPositiveInfinity(best);
    }
}
