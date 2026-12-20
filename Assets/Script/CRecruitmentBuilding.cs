using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed partial class CRecruitmentBuilding : MonoBehaviour
{
    private CBuildingGridFootprint _footprint;
    private BoxCollider _clickVolume;
    private MeshCollider _selectionSurface;
    private CUnitFactory _factory;
    private CCarrotWallet _wallet;
    private SOUnitDefinition _definition;
    private sealed class CRecruit
    {
        internal CUnitManager Unit;
        internal int Version;
        internal bool Spawned;
        internal float ReadyAt = -1;
        internal float DelayScale = 1;
        internal float NextAttempt;
        internal bool Alive => Unit != null && Unit.SpawnVersion == Version && Unit.isActiveAndEnabled && Unit.IsAlive;
        internal bool Assigned => Alive && Unit.Leader != null && Unit.Leader.CanBeSelected;
    }

    private readonly List<CRecruit> _recruits = new();
    private int _leaderCapacity;
    private int _teamId;
    private int _refillCost;
    private int _readyFrame;
    private float _replacementDelay;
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
    internal int TypeIndex { get; private set; }
    private SOBuildingProgression _progression;
    private GameObject _model;
    internal GameObject ModelSource { get; private set; }
    private float _scale;
    private Vector3 _plotCenter, _plotSize;
    internal SOBuildingProgression.CStep NextStep => _progression != null ? _progression.Step(Level + 1) : null;
    internal int UpgradeCost => _village.DiscountedCost(NextStep?.Cost ?? 0, transform.position, this);
    internal int Refund { get; private set; }
    internal bool CanDemolish => isActiveAndEnabled && (IsHouse || Service != null) && !IsOutpost && TypeIndex != 0;

    internal void ShowWorkEffect(EBuildingEffect effect)
    {
        Bounds bounds = _selectionSurface != null ? _selectionSurface.bounds : _clickVolume.bounds;
        float delay = _village.CoverWithDust(_clickVolume, bounds, effect);

        if (delay <= 0f)
        {
            return;
        }

        if (effect == EBuildingEffect.Build)
        {
            StartCoroutine(RevealBuilding(delay));
            return;
        }

        // Only the visible shell survives removal of the gameplay object.
        Highlight(false);
        _model.transform.SetParent(null, true);

        foreach (Collider part in _model.GetComponentsInChildren<Collider>(true))
        {
            part.enabled = false;
        }

        _village.StartCoroutine(RemoveShell(_model, delay));
    }

    private int _revealVersion;
    private float _previewAfter;
    internal bool DustVisible => Time.unscaledTime < _previewAfter;

    private System.Collections.IEnumerator RevealBuilding(float delay, GameObject previous = null)
    {
        int version = ++_revealVersion;
        _previewAfter = Time.unscaledTime + _village.DustLifetime;
        _underDust = true;
        ApplyModelVisibility();
        yield return new WaitForSecondsRealtime(delay);
        bool upgrade = previous != null;

        if (upgrade)
        {
            previous.SetActive(false);
            Destroy(previous);
        }

        if (version != _revealVersion)
        {
            yield break;
        }

        _underDust = false;
        ApplyModelVisibility();

        if (upgrade)
        {
            _village.PlayBuildingEffect(_clickVolume, EBuildingEffect.Upgrade);
        }
    }

    private static System.Collections.IEnumerator RemoveShell(GameObject shell, float delay)
    {
        yield return new WaitForSecondsRealtime(delay);
        Destroy(shell);
    }

    internal void RecordConstruction(int paid) => Refund = paid;

    internal void DetachResidents()
    {
        foreach (CRecruit slot in _recruits)
        {
            if (slot.Alive)
            {
                slot.Unit.Stats.Home = null;
                slot.Unit.Stats.SetProduction(default);
                _village.Unhoused.Enqueue((slot.Unit, slot.Version));
            }
        }
    }

    internal void AssignUnhoused()
    {
        if (!IsHouse || _village.Unhoused.Count == 0)
        {
            return;
        }

        foreach (CRecruit slot in _recruits)
        {
            if (!slot.Alive && !TryRehouse(slot))
            {
                break;
            }
        }
    }

    private bool TryRehouse(CRecruit slot)
    {
        while (_village.Unhoused.TryDequeue(out (CUnitManager Unit, int Version) resident))
        {
            CUnitManager unit = resident.Unit;

            // A pooled unit may already have returned as a different recruit.
            if (unit == null || unit.SpawnVersion != resident.Version || !unit.isActiveAndEnabled || !unit.IsAlive)
            {
                continue;
            }

            slot.Unit = unit;
            slot.Version = resident.Version;
            slot.Spawned = true;
            slot.ReadyAt = -1;
            slot.NextAttempt = 0;
            ApplyProduction(unit);
            return true;
        }

        return false;
    }

    internal bool HitBy(Ray ray, out RaycastHit hit)
    {
        Collider surface = _selectionSurface != null ? _selectionSurface : _clickVolume;
        return surface.Raycast(ray, out hit, Mathf.Infinity);
    }

    private void SetSelectionSurface(GameObject source)
    {
        Mesh mesh = _village.SelectionMesh(source);

        if (mesh == null)
        {
            return;
        }

        // Keep picking active while the upgrade preview temporarily hides the model.
        if (_selectionSurface == null)
        {
            GameObject child = new GameObject("Building selection");
            child.transform.SetParent(transform, false);
            _selectionSurface = child.AddComponent<MeshCollider>();
            _selectionSurface.excludeLayers = ~0;
        }

        Transform target = _selectionSurface.transform;
        target.SetLocalPositionAndRotation(_model.transform.localPosition, _model.transform.localRotation);
        target.localScale = _model.transform.localScale;
        _selectionSurface.sharedMesh = mesh;
    }

    internal SSettlementPlot Plot => new(_clickVolume.transform, _plotCenter, _plotSize);

    internal bool OverlapsPlot(BoxCollider plot)
    {
        // Test the four planar axes. The preview collider is disabled and the click volume extends to the roof.
        Transform marker = _clickVolume.transform;
        Vector3 delta = plot.transform.TransformPoint(plot.center) - marker.TransformPoint(_plotCenter);
        Vector3 right = marker.TransformVector(Vector3.right * (_plotSize.x * 0.5f));
        Vector3 forward = marker.TransformVector(Vector3.forward * (_plotSize.z * 0.5f));
        Vector3 previewRight = plot.transform.TransformVector(Vector3.right * (plot.size.x * 0.5f));
        Vector3 previewForward = plot.transform.TransformVector(Vector3.forward * (plot.size.z * 0.5f));

        bool OverlapsAxis(Vector3 axis)
        {
            float reach = Mathf.Abs(Vector3.Dot(axis, right)) + Mathf.Abs(Vector3.Dot(axis, forward)) +
                Mathf.Abs(Vector3.Dot(axis, previewRight)) + Mathf.Abs(Vector3.Dot(axis, previewForward));
            return Mathf.Abs(Vector3.Dot(axis, delta)) < reach - 0.001f;
        }

        return OverlapsAxis(marker.right) && OverlapsAxis(marker.forward) &&
            OverlapsAxis(plot.transform.right) && OverlapsAxis(plot.transform.forward);
    }

    internal bool ContainsPlot(Vector3 position)
    {
        Vector3 local = _clickVolume.transform.InverseTransformPoint(position) - _plotCenter;
        return Mathf.Abs(local.x) <= _plotSize.x / 2 && Mathf.Abs(local.z) <= _plotSize.z / 2;
    }

    private bool _underDust;
    private bool _previewHidden;

    internal void ShowModel(bool visible)
    {
        _previewHidden = !visible;
        ApplyModelVisibility();
    }

    private void ApplyModelVisibility()
    {
        bool visible = !_underDust && !_previewHidden;
        _model.SetActive(visible);

        if (_partner != null)
        {
            foreach (Renderer part in _partner.GetComponentsInChildren<Renderer>(true))
            {
                part.forceRenderingOff = !visible;
            }
        }

        if (_lookout != null)
        {
            foreach (Renderer part in _lookout.GetComponentsInChildren<Renderer>(true))
            {
                part.forceRenderingOff = !visible;
            }
        }
    }

    internal string UnlockHint => $"신단 Lv. {_wallet.Shrine.RequiredShrineLevel(Level + 1)} 도달 시 해금";
    internal bool CanUpgrade => !ConstructionLocked && NextStep?.Model != null && _wallet.Shrine != null &&
        _wallet.Shrine.CanReachBuildingLevel(Level + 1);

    internal void Upgrade()
    {
        int paid = UpgradeCost;

        if (!isActiveAndEnabled || !CanUpgrade || !_wallet.TrySpend(paid))
        {
            return;
        }

        SOBuildingProgression.CStep step = NextStep;
        GameObject next = Instantiate(_village.RenderModel(step.Model), transform);
        _village.ConfigureBuildingLod(next);
        next.transform.localPosition = Vector3.zero;
        next.transform.localRotation = Quaternion.identity;
        next.transform.localScale = step.Model.transform.localScale * _scale;

        // The original placement marker owns the grid registration for the entire building lifetime.
        foreach (BoxCollider box in next.GetComponentsInChildren<BoxCollider>(true))
        {
            if (box.name == "PlacementFootprint")
            {
                box.gameObject.SetActive(false);
            }
        }

        GameObject previous = _model;
        previous.SetActive(false);
        _model = next;
        ModelSource = step.Model;
        SetSelectionSurface(step.Model);
        _clickVolume.center = _plotCenter;
        _clickVolume.size = _plotSize;
        CVillageConstruction.ExtendClickVolume(gameObject, _clickVolume);

        Bounds bounds = _selectionSurface != null ? _selectionSurface.bounds : _clickVolume.bounds;
        float delay = _village.CoverWithDust(_clickVolume, bounds, EBuildingEffect.Upgrade);

        if (delay > 0f)
        {
            if (!_underDust)
            {
                previous.SetActive(true);
            }

            StartCoroutine(RevealBuilding(delay, previous));
        }
        else
        {
            Destroy(previous);
            _village.PlayBuildingEffect(_clickVolume, EBuildingEffect.Upgrade);
        }

        Refund += paid;
        float previousMaximum = IsOutpost ? MaxDurability : 0;
        Level++;
        RefreshRoof();
        _village.InvalidateDecorations();

        if (Service != null)
        {
            _village.RefreshServices();
            return;
        }

        if (IsOutpost)
        {
            Durability *= MaxDurability / previousMaximum;
            Settlement.RefreshPosts();
            _village.RefreshSunpatches();
            RefreshFire();
            PositionLookout();
            System.Array.Resize(ref _guards, GuardCapacity + step.ExtraGuards);
            _defenseRadius += step.ExtraDefenseRadius;
            _detectionRadius = Mathf.Max(_defenseRadius, _detectionRadius + step.ExtraDetectionRadius);
        }
        else
        {
            _replacementDelay *= step.DelayMultiplier;

            foreach (CRecruit recruit in _recruits)
            {
                if (recruit.ReadyAt > Time.time)
                {
                    recruit.ReadyAt = Time.time + (recruit.ReadyAt - Time.time) * step.DelayMultiplier;
                    recruit.NextAttempt = recruit.ReadyAt;
                }
            }

            if (IsHouse)
            {
                SOBuildingProgression.SHouseStats stats = HouseStats(Level);
                _refillCost = stats.Cost;
                AddPlaces(stats.Residents - Capacity);
                RefreshProduction(_village.Buildings);
                AssignUnhoused();
            }
            else
            {
                _leaderCapacity += step.ExtraSupport;

                if (HasLiveUnit)
                {
                    LiveBoss.SupportCapacity = _leaderCapacity;
                }
            }
        }
    }

    public string BossName { get; private set; }
    public bool AwaitsBoss => TypeIndex == 0 && _definition == null;
    internal Vector3 InformationAnchor => _clickVolume.transform.TransformPoint(
        _clickVolume.center + Vector3.up * (_clickVolume.size.y * 0.5f));
    public bool IsHouse => _isHouse && !IsOutpost;
    public bool IsOutpost => _guards != null;
    public int GuardCapacity => _guards?.Length ?? 0;
    internal int LeaderCapacity => _leaderCapacity;
    public int AssignedGuards { get; private set; }
    internal int DefenseTeam => _teamId;
    internal CUnitManager DefenseTarget => IsDefenseTargetValid(_defenseTarget, _defenseTargetVersion) ? _defenseTarget : null;
    // Keep the previous reference until a new search confirms that the area is clear.
    internal bool IsRecheckingDefenseTarget => !ReferenceEquals(_defenseTarget, null) && DefenseTarget == null;
    public bool HasLiveUnit => _recruits.Exists(slot => slot.Alive);
    public bool HasSpawned => _recruits.Exists(slot => slot.Spawned);
    internal SOUnitDefinition BossDefinition => !IsHouse && !IsOutpost ? _definition : null;
    internal CUnitManager LiveBoss => BossDefinition != null && _recruits[0].Alive ? _recruits[0].Unit : null;
    public int Capacity => _recruits.Count;
    public int RefillCost => _refillCost;
    internal SOBuildingProgression.SHouseStats HouseStats(int level) => _progression.HouseAt(level);
    public bool NeedsCarrots => _wallet.Balance < _refillCost && _recruits.Exists(slot => slot.Spawned && !slot.Alive);
    public float ReplacementSeconds
    {
        get
        {
            float soonest = float.PositiveInfinity;

            foreach (CRecruit slot in _recruits)
            {
                if (!slot.Alive)
                {
                    float seconds = !slot.Spawned ? 0 : slot.ReadyAt < 0 ? _replacementDelay : Mathf.Max(0, slot.ReadyAt - Time.time);
                    soonest = Mathf.Min(soonest, seconds);
                }
            }

            return float.IsPositiveInfinity(soonest) ? 0 : soonest;
        }
    }

    internal void CountResidents(out int followers, out int guards, out int reserves)
    {
        followers = guards = reserves = 0;

        foreach (CRecruit slot in _recruits)
        {
            if (!slot.Alive)
            {
                continue;
            }

            if (slot.Assigned)
            {
                followers++;
            }
            else if (slot.Unit.AssignedOutpost != null)
            {
                guards++;
            }
            else
            {
                reserves++;
            }
        }
    }

    private void AddPlaces(int count)
    {
        for (int i = 0; i < count; i++)
        {
            _recruits.Add(new CRecruit());
        }
    }

    internal void Initialize(CBuildingGridFootprint footprint, CUnitFactory factory, CCarrotWallet wallet,
        CBuildingOption option, GameObject model, float scale)
    {
        _footprint = footprint;
        _clickVolume = footprint.GetComponent<BoxCollider>();
        _factory = factory;
        _wallet = wallet;
        _village = wallet.GetComponent<CVillageConstruction>();
        TypeIndex = CCarrotShrine.TypeOf(option);
        _teamId = option.TeamId;
        _model = model;
        ModelSource = option.Prefab;
        SetSelectionSurface(option.Prefab);
        _scale = scale;
        _progression = option.Progression;
        _plotCenter = _clickVolume.center;
        _plotSize = _clickVolume.size;
        DisplayName = option.Label;
        Level = 1;
        _readyFrame = Time.frameCount + 1;
    }

    internal void ConfigureBossHall(int supportCapacity, float respawnDelay)
    {
        AddPlaces(1);
        _leaderCapacity = supportCapacity;
        _replacementDelay = respawnDelay;
    }

    internal void ConfigureHouse(SOUnitDefinition support, float refillDelay, int refillCost)
    {
        _isHouse = true;
        AddPlaces(_progression != null ? Mathf.Max(1, _progression.StartingResidents) : 1);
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
        _village.RefreshCommandRoofs(Settlement);
    }

    internal void ConfigureOutpost(int teamId, int capacity, float radius, float detectionRadius)
    {
        _teamId = teamId;
        _guards = new CUnitManager[Mathf.Max(1, capacity)];
        _distanceFactor = DistanceFactor();
        Durability = MaxDurability;
        _postPlot = Plot;
        _defenseRadius = Mathf.Max(1f, radius);
        _detectionRadius = Mathf.Max(_defenseRadius, detectionRadius);
    }

    private void OnEnable()
    {
        if (Service is CClinicOption)
        {
            Clinics.Add(this);
        }

        if (IsOutpost)
        {
            ActiveOutposts.Add(this);
        }
    }

    private void OnDisable()
    {
        Clinics.Remove(this);

        if (!ActiveOutposts.Remove(this))
        {
            return;
        }

        _defenseTarget = null;
        HideStatus();

        foreach (CUnitManager guard in _guards)
        {
            if (guard != null)
            {
                guard.ReleaseOutpost();
            }
        }
    }

    private static int FreeSupportSlots(CNavigationScheduler navigation, CUnitManager leader)
    {
        int remaining = leader.SupportCapacity;

        foreach (CUnitManager unit in navigation.RegisteredUnits)
        {
            if (unit.IsAlive && unit.IsSupportOf(leader))
            {
                remaining--;
            }
        }

        return remaining;
    }

    internal (int ToSquad, int ToPost) TransferGuards(IReadOnlyList<CUnitManager> leaders,
        CNavigationScheduler navigation, bool apply)
    {
        if (!IsOutpost || !isActiveAndEnabled || ConstructionLocked || navigation == null)
        {
            return default;
        }

        // Advance through the same slots in preview and execution, even when several leaders are selected.
        int guardIndex = 0;
        int toSquad = 0;
        int vacancies = GuardCapacity - AssignedGuards;

        for (int i = 0; i < leaders.Count && AssignedGuards > 0 && guardIndex < GuardCapacity; i++)
        {
            CUnitManager leader = leaders[i];

            if (leader == null || !leader.CanBeSelected || !leader.IsRegistered || leader.TeamId != DefenseTeam)
            {
                continue;
            }

            int free = FreeSupportSlots(navigation, leader);

            while (free > 0 && guardIndex < GuardCapacity)
            {
                CUnitManager guard = _guards[guardIndex++];

                if (guard == null || !guard.IsAlive || guard.AssignedOutpost != this)
                {
                    continue;
                }

                if (apply)
                {
                    guard.Follow(leader);
                }

                toSquad++;
                free--;
            }

        }

        if (guardIndex > 0 || vacancies <= 0)
        {
            return (toSquad, 0);
        }

        int toPost = 0;

        foreach (CUnitManager unit in navigation.RegisteredUnits)
        {
            if (!unit.IsAlive || unit.TeamId != DefenseTeam || unit.Leader == null)
            {
                continue;
            }

            for (int i = 0; i < leaders.Count; i++)
            {
                CUnitManager leader = leaders[i];

                if (leader != null && leader.IsRegistered && leader.TeamId == DefenseTeam && unit.IsSupportOf(leader))
                {
                    if (apply)
                    {
                        unit.Guard(this);
                    }

                    toPost++;

                    if (toPost >= vacancies)
                    {
                        return (0, toPost);
                    }

                    break;
                }
            }

        }

        return (0, toPost);
    }

    internal bool TryReserveGuard(CUnitManager unit)
    {
        int slot = System.Array.IndexOf(_guards, null);

        if (slot < 0 || !isActiveAndEnabled || ConstructionLocked || unit.TeamId != _teamId)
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
            if (ConstructionLocked)
            {
                CheckAutoRestore();
                return;
            }

            TickPostRewards();
            RepairWithGuards();
            UpdateLookout();
            UpdateDefense();
            return;
        }

        if (_definition == null || Time.frameCount < _readyFrame || !CPathableGridHandler.HasInstance)
        {
            return;
        }

        CNavigationScheduler navigation = CPathableGridHandler.Instance.Navigation;

        if (navigation == null)
        {
            return;
        }

        foreach (CRecruit slot in _recruits)
        {
            if (!slot.Alive && slot.Spawned && slot.ReadyAt < 0)
            {
                slot.DelayScale = 1;
                slot.ReadyAt = Time.time + ReplacementDelay();
                slot.NextAttempt = slot.ReadyAt;

                if (BossDefinition != null)
                {
                    _village.RitualEvent(EOfferingTrigger.Death, this);
                }
            }

            if (IsHouse && slot.ReadyAt > Time.time)
            {
                float scale = Mathf.Clamp01(1 - Settlement.Policy[2] * 0.01f) * Mathf.Clamp01(1 - _village.Blessing(5) * 0.01f);

                if (slot.DelayScale != scale)
                {
                    slot.ReadyAt = Time.time + (slot.ReadyAt - Time.time) * scale / Mathf.Max(0.0001f, slot.DelayScale);
                    slot.NextAttempt = slot.ReadyAt;
                    slot.DelayScale = scale;
                }
            }

            if (Time.time < slot.NextAttempt)
            {
                continue;
            }

            slot.NextAttempt = Time.time + 0.5f;

            if (!slot.Alive)
            {
                TryRecruit(navigation, slot);
            }
            else if (IsHouse && !slot.Assigned && slot.Unit.AssignedOutpost == null)
            {
                AssignSupport(navigation, slot.Unit);
            }
        }
    }

    internal int Vacancies
    {
        get
        {
            int count = 0;

            foreach (CRecruit slot in _recruits)
            {
                if (!slot.Alive && slot.Spawned)
                {
                    count++;
                }
            }

            return count;
        }
    }

    internal bool WaitingBoss => BossDefinition != null && _recruits.Count > 0 &&
        !_recruits[0].Alive && _recruits[0].ReadyAt > Time.time;

    internal void HastenReturn(float reduction)
    {
        CRecruit slot = _recruits[0];
        slot.ReadyAt = Time.time + (slot.ReadyAt - Time.time) * Mathf.Clamp01(1 - reduction * 0.01f);
        slot.NextAttempt = slot.ReadyAt;
    }

    private void TryRecruit(CNavigationScheduler navigation, CRecruit slot)
    {
        if (IsHouse && TryRehouse(slot))
        {
            return;
        }

        int cost = slot.Spawned ? _refillCost : 0;

        if (_wallet.Balance < cost || !TryFindExit(navigation, out Vector3 exit))
        {
            return;
        }

        SOUnitDefinition recruit = NextRecruit();
        CUnitManager spawned = _factory.SpawnFromBuilding(recruit, exit, transform.rotation, null);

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

        slot.Unit = spawned;
        slot.Version = spawned.SpawnVersion;
        slot.Spawned = true;
        slot.ReadyAt = -1;
        ApplyProduction(spawned);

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
        if (Time.time < _nextDefenseScan || !NeedsDefenseScan || !CPathableGridHandler.HasInstance)
        {
            return;
        }

        _nextDefenseScan = Time.time + 0.25f;
        float range = AssignedGuards > 0 && DefenseTarget == null ? _detectionRadius : 0;
        CPathableGridHandler.Instance.Navigation?.EnqueueDefenseSearch(this, Mathf.Max(range, LookoutRange));
    }

    internal void AcceptDefenseTarget(CUnitManager target, int spawnVersion)
    {
        if (!isActiveAndEnabled || ConstructionLocked)
        {
            return;
        }

        AcceptLookoutTarget(target, spawnVersion);

        if (AssignedGuards == 0 || DefenseTarget != null)
        {
            return;
        }

        if (!ReferenceEquals(target, null) && !IsDefenseTargetValid(target, spawnVersion))
        {
            _defenseTarget = null;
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
        target != null && target.isActiveAndEnabled && target.IsAlive && !target.Retreating && target.IsRegistered &&
        target.SpawnVersion == spawnVersion && target.TeamId != DefenseTeam &&
        CNavigationScheduler.PlanarDistanceSquared(transform.position, target.transform.position) <= _detectionRadius * _detectionRadius;

    private void AssignSupport(CNavigationScheduler navigation, CUnitManager unit)
    {
        Dictionary<CUnitManager, int>.KeyCollection units = navigation.RegisteredUnits;
        CUnitManager nearest = null;
        float nearestDistance = float.PositiveInfinity;
        CUnitManager fallback = null;
        Vector3 exit = unit.transform.position;

        foreach (CUnitManager candidate in units)
        {
            float distance = CNavigationScheduler.PlanarDistanceSquared(transform.position, candidate.transform.position);

            if (!candidate.CanBeSelected || !candidate.IsRegistered || candidate.TeamId != _teamId ||
                distance >= nearestDistance || !navigation.CanReach(exit, candidate.transform.position))
            {
                continue;
            }

            if (FreeSupportSlots(navigation, candidate) > 0)
            {
                if (candidate.Definition.BossSkill != null && candidate.Definition.BossSkill.Kind == EBossSkill.Survival)
                {
                    fallback = candidate;
                    continue;
                }

                nearest = candidate;
                nearestDistance = distance;
            }
        }

        CRecruitmentBuilding nearestOutpost = null;
        int from = navigation.Cell(exit);

        foreach (CRecruitmentBuilding outpost in ActiveOutposts)
        {
            float distance = CNavigationScheduler.PlanarDistanceSquared(transform.position, outpost.transform.position);

            if (outpost.ConstructionLocked || outpost.DefenseTeam != _teamId || outpost.AssignedGuards >= outpost.GuardCapacity ||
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
        else if (fallback != null)
        {
            unit.Follow(fallback);
        }
    }

    internal static bool HasOutpost(CUnitManager leader, float radius)
    {
        foreach (CRecruitmentBuilding post in ActiveOutposts)
        {
            if (post != null && !post.ConstructionLocked && post.DefenseTeam == leader.TeamId &&
                CNavigationScheduler.PlanarDistanceSquared(post.transform.position, leader.transform.position) <= radius * radius)
            {
                return true;
            }
        }

        return false;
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
