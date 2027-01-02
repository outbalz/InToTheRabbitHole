using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-20)]
[DisallowMultipleComponent]
[RequireComponent(typeof(CUnitMovementCotroller), typeof(CUnitPathFindingHandler), typeof(CUnitHealth))]
public class CUnitManager : MonoBehaviour
{
    [SerializeField] private CUnitMovementCotroller _movement;
    [SerializeField] private CUnitPathFindingHandler _navigation;
    [SerializeField] private CUnitAnimationController _animation;
    [SerializeField] private CUnitCombatController _combat;
    [SerializeField] private CUnitHealth _health;
    [SerializeField, Tooltip("Optional definition for units placed directly in a scene.")]
    private SOUnitDefinition _sceneDefinition;
    [SerializeField] private EUnitNavigationRole _role = EUnitNavigationRole.Leader;
    [SerializeField] private CUnitManager _leader;
    [SerializeField] private int _pushPriority;
    [SerializeField] private int _teamId;

    internal CRecruitmentBuilding MedicHall { get; set; }
    internal bool IsMedic => MedicHall != null;
    internal float SquadResearch => _squadResearch;
    private int _spawnVersion;
    private int _leaderSpawnVersion;
    private HashSet<CUnitManager> _assignedSupports;
    private CRecruitmentBuilding _outpost;
    private readonly List<Collider> _suspendedColliders = new List<Collider>();
    private CUnitShotEffects _suspendedShotEffects;
    private CUnitFirearmGrip _suspendedGrip;
    private bool _suspendedAfterDeath;
    private MeshRenderer _bossAura;
    private static readonly int AuraTint = Shader.PropertyToID("_AuraTint");

    internal event System.Action<CUnitManager> Deactivated;

    public CUnitMovementCotroller Movement => _movement;
    public CUnitPathFindingHandler Navigation => _navigation;
    public CUnitAnimationController Animation => _animation;
    public CUnitCombatController Combat => _combat;
    public CUnitHealth Health => _health;
    public CUnitStats Stats { get; } = new();
    public bool IsAlive => _health != null && _health.IsAlive;
    public SOUnitDefinition Definition { get; private set; }
    public EUnitNavigationRole Role => _role;
    public int PushPriority => _pushPriority;
    public int TeamId => _teamId;
    public CUnitManager Leader => _leader != null && _leader.isActiveAndEnabled &&
        _leader._spawnVersion == _leaderSpawnVersion ? _leader : null;
    public bool CanBeSelected => IsAlive && isActiveAndEnabled && _navigation != null && _navigation.isActiveAndEnabled &&
        _role == EUnitNavigationRole.Leader;
    internal bool IsRegistered => _navigation != null && _navigation.OccupiedCell >= 0;
    internal int OffensiveId;
    internal int SpawnShrineLevel;
    internal string OffensiveRoute;
    internal bool AttackLogged;
    internal int SpawnVersion => _spawnVersion;
    internal Vector3 SpawnPoint { get; private set; }
    internal Vector3 EntryPoint { get; set; }
    internal CCarrotShrine ShrineTarget { get; set; }
    internal bool Retreating { get; set; }
    internal bool BattleEnded { get; private set; }

    internal void EndBattle()
    {
        BattleEnded = true;

        if (_role == EUnitNavigationRole.Enemy)
        {
            return;
        }

        if (_combat != null)
        {
            _combat.enabled = false;
        }

        // OnDisable releases routes, reservations and formation callbacks, not the shot effects.
        _movement.StopMoving();
        _navigation.enabled = false;
        _animation?.PlayWeaponState(EUnitCombatState.Hold, immediate: true);
    }

    internal bool Rallying { get; set; }
    internal int SupportCapacity { get; set; } = 8;
    internal CRecruitmentBuilding AssignedOutpost => _outpost != null && _outpost.isActiveAndEnabled ? _outpost : null;

    private void Awake()
    {
        CacheComponents();

        if (Definition != null)
        {
            return;
        }

        if (_sceneDefinition != null)
        {
            InitializeSpawn(_sceneDefinition, _leader);
        }

        else
        {
            _health.Initialize(this, null);
        }

    }

    internal CSelectionFlagTheme Flag { get; private set; }

    private void AttachFlag()
    {
        bool leader = _role == EUnitNavigationRole.Leader && TeamId == 0 && Definition != null;

        if (Flag != null)
        {
            Flag.gameObject.SetActive(leader);
        }

        if (!leader || !CUnitSelectionManager.HasInstance)
        {
            return;
        }

        CUnitSelectionManager manager = CUnitSelectionManager.Instance;

        if (Flag == null && manager.FlagPrefab != null)
        {
            Flag = Instantiate(manager.FlagPrefab, transform, false);
        }

        if (Flag != null)
        {
            Flag.Bind(manager);
        }
    }

    private void Start()
    {
        if (_role == EUnitNavigationRole.Leader && Flag == null)
        {
            AttachFlag();
        }

        // Scene units can run Awake before their assigned leader initializes its definition.
        if (_sceneDefinition != null && Definition == _sceneDefinition && _role == EUnitNavigationRole.Support &&
            _leader != null && _leaderSpawnVersion == 0)
        {
            SetLeader(_leader);
        }
    }

    private void OnEnable()
    {
        RegisterSupport();
        RefreshFollowerSpeeds(true);

        if (Definition != null)
        {
            Stats.Activate();
        }
    }

    private void OnDisable()
    {
        _leader?._assignedSupports?.Remove(this);
        RefreshFollowerSpeeds(false);
        CGameplayStats.Active?.EnemyGone(this);
        Stats.Clear();
        ReleaseOutpost();
        Deactivated?.Invoke(this);
        MedicHall = null;
    }

    private void CacheComponents()
    {

        if (_movement == null)
        {
            _movement = GetComponent<CUnitMovementCotroller>();
        }

        if (_navigation == null)
        {
            _navigation = GetComponent<CUnitPathFindingHandler>();
        }

        if (_animation == null)
        {
            _animation = GetComponent<CUnitAnimationController>();
        }

        if (_combat == null)
        {
            _combat = GetComponent<CUnitCombatController>();
        }

        if (_health == null && !TryGetComponent(out _health))
        {
            _health = gameObject.AddComponent<CUnitHealth>();
        }

    }

    internal bool InitializeSpawn(SOUnitDefinition definition, CUnitManager leader)
    {
        CacheComponents();
        RestoreAfterDeath();

        if (!enabled || _navigation == null || !_navigation.enabled || _movement == null || !_movement.enabled)
        {
            Debug.LogWarning("The unit prefab requires enabled unit, navigation and movement components.", this);
            return false;
        }

        SUnitWeaponSettings weapon = definition.Weapon;

        if (weapon.Type != EUnitWeaponType.None && _combat == null)
        {
            Debug.LogWarning("An armed unit prefab requires a CUnitCombatController.", this);
            return false;
        }

        OffensiveId = 0;
        SpawnShrineLevel = 0;
        OffensiveRoute = null;
        AttackLogged = false;
        MedicHall = null;
        _spawnVersion++;
        SpawnPoint = EntryPoint = transform.position;
        ShrineTarget = null;
        WaitingHall = null;
        BattleEnded = false;
        Retreating = false;
        Rallying = false;
        SupportCapacity = 8;
        ReleaseOutpost();
        Definition = definition;

        if (definition.BossAura != null)
        {
            if (_bossAura == null)
            {
                _bossAura = Instantiate(definition.BossAura, transform, false);
            }

            MaterialPropertyBlock tint = new MaterialPropertyBlock();
            tint.SetColor(AuraTint, definition.PortraitTheme);
            _bossAura.SetPropertyBlock(tint);
            _bossAura.enabled = true;
        }
        else if (_bossAura != null)
        {
            _bossAura.enabled = false;
        }

        _role = definition.Role;

        if (_role == EUnitNavigationRole.Leader)
        {
            gameObject.name = definition.DisplayName;
        }

        _teamId = definition.TeamId;

        if (_role == EUnitNavigationRole.Leader || Flag != null)
        {
            AttachFlag();
        }

        _pushPriority = definition.PushPriority;
        Stats.Initialize(this, definition);
        _health.Initialize(this, definition);
        _navigation.InitializeFormation(definition);
        _squadResearch = 0f;
        _movement.InitializeSpawn(definition.MoveSpeed, definition.RotationSpeed);
        _animation?.ResetLocomotion();
        _combat?.Initialize(this, weapon);
        SetLeader(_role == EUnitNavigationRole.Support ? leader : null);
        return true;
    }

    internal void RefreshStats(uint changed)
    {
        if ((changed & (1u << (int)EStatType.MoveSpeed)) != 0)
        {
            _movement.SetMoveSpeed(Stats.Get(EStatType.MoveSpeed));
        }

        _health.RefreshStats(changed);

        const uint combatMask = ((1u << (int)EStatType.HealthRegen) - (1u << (int)EStatType.AttackPower)) |
            (1u << (int)EStatType.MagazineSize);

        if (_combat != null && (changed & combatMask) != 0)
        {
            _combat.RefreshStats(Definition.Weapon.WithStats(Stats));
        }
    }

    internal void DisableForDeath()
    {
        if (_role == EUnitNavigationRole.Leader && Stats.Home != null)
        {
            CSoundManager.Bank?.LeaderDown.Play();
            Stats.Home.RememberDeath(this);
        }

        _suspendedAfterDeath = true;

        if (_bossAura != null)
        {
            _bossAura.enabled = false;
        }

        _navigation.enabled = false;
        _movement.enabled = false;

        if (_combat != null)
        {
            _combat.enabled = false;
        }

        if (TryGetComponent(out CUnitShotEffects shots) && shots.enabled)
        {
            shots.FlushPendingShots();
            shots.enabled = false;
            _suspendedShotEffects = shots;
        }

        CUnitFirearmGrip grip = GetComponentInChildren<CUnitFirearmGrip>(true);

        if (grip != null && grip.enabled)
        {
            grip.enabled = false;
            _suspendedGrip = grip;
        }

        foreach (Collider collider in GetComponentsInChildren<Collider>(true))
        {

            if (collider.enabled)
            {
                collider.enabled = false;
                _suspendedColliders.Add(collider);
            }

        }

        enabled = false;
    }

    private void RestoreAfterDeath()
    {

        if (!_suspendedAfterDeath)
        {
            return;
        }

        _suspendedAfterDeath = false;
        enabled = true;
        _movement.enabled = true;
        _navigation.enabled = true;
        _animation?.RestoreAfterDeath();

        if (_suspendedShotEffects != null)
        {
            _suspendedShotEffects.enabled = true;
            _suspendedShotEffects = null;
        }

        if (_suspendedGrip != null)
        {
            _suspendedGrip.enabled = true;
            _suspendedGrip = null;
        }

        foreach (Collider collider in _suspendedColliders)
        {

            if (collider != null)
            {
                collider.enabled = true;
            }

        }

        _suspendedColliders.Clear();
    }

    public void RequestMove(Vector3 destination, bool attackMove = false)
    {

        if (CanBeSelected)
        {
            _navigation.RequestMove(destination, attackMove);
        }

    }

    internal CRecruitmentBuilding WaitingHall { get; private set; }

    internal int LivingSquad()
    {
        int count = 0;

        if (_assignedSupports != null)
        {
            foreach (CUnitManager support in _assignedSupports)
            {
                if (support != null && support.Leader == this && support.IsAlive && support.isActiveAndEnabled)
                {
                    count++;
                }
            }
        }

        return count;
    }

    internal void CollectSquad(List<(CUnitManager Unit, int Version)> squad)
    {

        if (_assignedSupports == null)
        {
            return;
        }

        foreach (CUnitManager support in _assignedSupports)
        {

            if (support != null && support.Leader == this && support.IsAlive && support.isActiveAndEnabled)
            {
                squad.Add((support, support.SpawnVersion));
            }

        }

    }

    internal void WaitForLeader(CRecruitmentBuilding hall)
    {
        Follow(null);
        WaitingHall = hall;
        _navigation.AssembleAt(hall.AssemblyPoint);
    }

    public void Follow(CUnitManager leader)
    {

        if (!IsAlive)
        {
            return;
        }

        WaitingHall = null;
        ReleaseOutpost();
        _navigation.ResetFollowing();
        _role = EUnitNavigationRole.Support;
        SetLeader(leader);
    }

    internal void Guard(CRecruitmentBuilding outpost)
    {
        Follow(null);

        if (outpost.TryReserveGuard(this))
        {
            _outpost = outpost;
            CGameplayStats.Active?.BeginGuardDuty(this, outpost);
            Stats.RefreshGuard();
        }
    }

    internal void ReleaseOutpost()
    {
        if (_outpost == null)
        {
            return;
        }

        CGameplayStats.Active?.EndGuardDuty(this, !IsAlive ? "쓰러짐" : _outpost.IsRuined ? "전초기지 파손" : "주둔 해제");
        _outpost.ReleaseGuard(this);
        _outpost = null;
        Stats.RefreshGuard();
        _navigation.ResetFollowing();
    }

    // Only the definition and hall research are shared. Each follower resolves its own auras.
    private float _squadResearch;

    internal void SetSquadResearch(float percent)
    {
        if (_squadResearch == percent)
        {
            return;
        }

        _squadResearch = percent;
        RefreshFollowerSpeeds(true);
    }

    private void RefreshFollowerSpeeds(bool active)
    {
        if (_assignedSupports == null)
        {
            return;
        }

        foreach (CUnitManager support in _assignedSupports)
        {
            if (support != null && support._leader == this && support._leaderSpawnVersion == _spawnVersion)
            {
                support.Stats.SetSquadSpeed(active ? Definition.MoveSpeed : support.Definition.MoveSpeed,
                    active ? _squadResearch : 0f);
            }
        }
    }

    private void SetLeader(CUnitManager leader)
    {
        if (_leader == leader && (leader == null || _leaderSpawnVersion == leader._spawnVersion))
        {
            return;
        }

        Stats.SetSquad(_leader, false);
        _leader?._assignedSupports?.Remove(this);
        _leader = leader;
        Stats.AssignLesson(leader);
        _leaderSpawnVersion = leader != null ? leader._spawnVersion : 0;

        if (leader == null && Definition != null)
        {
            Stats.SetSquadSpeed(Definition.MoveSpeed);
        }

        RegisterSupport();

        if (Definition != null && IsAlive && _role == EUnitNavigationRole.Support)
        {
            Stats.RefreshStudies(false);
        }
    }

    private void RegisterSupport()
    {
        if (isActiveAndEnabled && _role == EUnitNavigationRole.Support && _leader != null &&
            _leaderSpawnVersion == _leader._spawnVersion)
        {
            _leader._assignedSupports ??= new HashSet<CUnitManager>();
            _leader._assignedSupports.Add(this);
            if (_leader.Definition != null && _leader.Role == EUnitNavigationRole.Leader)
            {
                Stats.SetSquadSpeed(_leader.Definition.MoveSpeed, _leader._squadResearch);
            }

            Stats.SetSquad(_leader, true);
        }
    }

    internal CUnitHealth NearestGuard(float radius, CUnitHealth first, CUnitHealth second)
    {
        if (_assignedSupports == null || radius <= 0f)
        {
            return null;
        }

        CUnitHealth nearest = null;
        float best = radius * radius;
        Vector3 origin = transform.position;

        foreach (CUnitManager support in _assignedSupports)
        {
            if (support == null || !support.isActiveAndEnabled || !support.IsAlive || support.Retreating ||
                support.TeamId != TeamId || !support.IsSupportOf(this) || support.Health == first || support.Health == second)
            {
                continue;
            }

            float distance = CNavigationScheduler.PlanarDistanceSquared(origin, support.transform.position);

            if (distance <= best)
            {
                best = distance;
                nearest = support.Health;
            }
        }

        return nearest;
    }

    internal bool IsSupportOf(CUnitManager leader) =>
        _role == EUnitNavigationRole.Support && leader != null && Leader == leader && leader.CanBeSelected;
}
