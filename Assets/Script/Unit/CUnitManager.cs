using UnityEngine;

[DefaultExecutionOrder(-20)]
[DisallowMultipleComponent]
[RequireComponent(typeof(CUnitMovementCotroller), typeof(CUnitPathFindingHandler))]
public class CUnitManager : MonoBehaviour
{
    [SerializeField] private CUnitMovementCotroller _movement;
    [SerializeField] private CUnitPathFindingHandler _navigation;
    [SerializeField] private CUnitAnimationController _animation;
    [SerializeField] private CUnitCombatController _combat;
    [SerializeField, Tooltip("Optional definition for units placed directly in a scene.")]
    private SOUnitDefinition _sceneDefinition;
    [SerializeField] private EUnitNavigationRole _role = EUnitNavigationRole.Leader;
    [SerializeField] private CUnitManager _leader;
    [SerializeField] private int _pushPriority;
    [SerializeField] private int _teamId;

    private int _spawnVersion;
    private int _leaderSpawnVersion;

    internal event System.Action<CUnitManager> Deactivated;

    public CUnitMovementCotroller Movement => _movement;
    public CUnitPathFindingHandler Navigation => _navigation;
    public CUnitAnimationController Animation => _animation;
    public CUnitCombatController Combat => _combat;
    public SOUnitDefinition Definition { get; private set; }
    public EUnitNavigationRole Role => _role;
    public int PushPriority => _pushPriority;
    public int TeamId => _teamId;
    public CUnitManager Leader => _leader != null && _leader._spawnVersion == _leaderSpawnVersion ? _leader : null;
    public bool CanBeSelected => isActiveAndEnabled && _navigation != null && _navigation.isActiveAndEnabled &&
        _role == EUnitNavigationRole.Leader;
    internal bool IsRegistered => _navigation != null && _navigation.OccupiedCell >= 0;
    internal int SpawnVersion => _spawnVersion;

    private void Awake()
    {
        CacheComponents();

        if (Definition == null && _sceneDefinition != null)
        {
            InitializeSpawn(_sceneDefinition, _leader);
        }

    }

    private void OnDisable() => Deactivated?.Invoke(this);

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

    }

    internal bool InitializeSpawn(SOUnitDefinition definition, CUnitManager leader)
    {
        CacheComponents();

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
        Definition = definition;
        _role = definition.Role;
        _teamId = definition.TeamId;
        _pushPriority = definition.PushPriority;
        SetLeader(_role == EUnitNavigationRole.Support ? leader : null);
        _navigation.InitializeFormation(definition);
        _movement.InitializeSpawn(definition.MoveSpeed, definition.RotationSpeed);
        _animation?.ResetLocomotion();
        _combat?.Initialize(this, weapon);
        return true;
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
        _navigation.ResetFollowing();
        _role = EUnitNavigationRole.Support;
        SetLeader(leader);
    }

    private void SetLeader(CUnitManager leader)
    {
        _leader = leader;
        _leaderSpawnVersion = leader != null ? leader._spawnVersion : 0;
    }

    internal bool IsSupportOf(CUnitManager leader) =>
        _role == EUnitNavigationRole.Support && leader != null && Leader == leader && leader.CanBeSelected;
}
