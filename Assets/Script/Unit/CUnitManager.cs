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

    private int _spawnVersion;
    private int _leaderSpawnVersion;
    private CRecruitmentBuilding _outpost;
    private readonly List<Collider> _suspendedColliders = new List<Collider>();
    private CUnitShotEffects _suspendedShotEffects;
    private CUnitFirearmGrip _suspendedGrip;
    private bool _suspendedAfterDeath;

    internal event System.Action<CUnitManager> Deactivated;

    public CUnitMovementCotroller Movement => _movement;
    public CUnitPathFindingHandler Navigation => _navigation;
    public CUnitAnimationController Animation => _animation;
    public CUnitCombatController Combat => _combat;
    public CUnitHealth Health => _health;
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
    internal int SpawnVersion => _spawnVersion;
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

    private void Start()
    {
        // Scene units can run Awake before their assigned leader initializes its definition.
        if (_sceneDefinition != null && Definition == _sceneDefinition && _role == EUnitNavigationRole.Support &&
            _leader != null && _leaderSpawnVersion == 0)
        {
            SetLeader(_leader);
        }
    }

    private void OnDisable()
    {
        ReleaseOutpost();
        Deactivated?.Invoke(this);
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

        _spawnVersion++;
        SupportCapacity = 8;
        ReleaseOutpost();
        Definition = definition;
        _role = definition.Role;
        _teamId = definition.TeamId;
        _pushPriority = definition.PushPriority;
        _health.Initialize(this, definition);
        SetLeader(_role == EUnitNavigationRole.Support ? leader : null);
        _navigation.InitializeFormation(definition);
        _movement.InitializeSpawn(definition.MoveSpeed, definition.RotationSpeed);
        _animation?.ResetLocomotion();
        _combat?.Initialize(this, weapon);
        return true;
    }

    internal void DisableForDeath()
    {
        _suspendedAfterDeath = true;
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

    public void RequestMove(Vector3 destination)
    {

        if (CanBeSelected)
        {
            _navigation.RequestMove(destination);
        }

    }

    public void Follow(CUnitManager leader)
    {

        if (!IsAlive)
        {
            return;
        }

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
        }
    }

    internal void ReleaseOutpost()
    {
        if (_outpost == null)
        {
            return;
        }

        _outpost.ReleaseGuard(this);
        _outpost = null;
        _navigation.ResetFollowing();
    }

    private void SetLeader(CUnitManager leader)
    {
        _leader = leader;
        _leaderSpawnVersion = leader != null ? leader._spawnVersion : 0;
    }

    internal bool IsSupportOf(CUnitManager leader) =>
        _role == EUnitNavigationRole.Support && leader != null && Leader == leader && leader.CanBeSelected;
}
