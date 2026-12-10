using UnityEngine;

[CreateAssetMenu(menuName = "Units/Unit Definition", fileName = "UnitDefinition")]
public class SOUnitDefinition : ScriptableObject, IPoolabeSO<CUnitManager>
{
    [SerializeField] private CUnitManager _prefab;
    [SerializeField, Min(0.01f)] private float _moveSpeed = 5f;
    [SerializeField, Min(0f)] private float _rotationSpeed = 360f;
    [SerializeField] private EUnitNavigationRole _role;
    [SerializeField] private int _pushPriority = 10;
    [SerializeField] private int _teamId;
    [SerializeField, Min(1f)] private float _maximumHealth = 100f;
    [SerializeField, Min(0f)] private float _armor;
    [SerializeField, Range(1, 8)] private int _formationPairsPerRow = 3;
    [SerializeField, Min(1)] private int _formationSideSpacing = 2;
    [SerializeField, Min(0f), Tooltip("Maximum distance for an autonomous pursuit. Supports ignore this value.")]
    private float _chaseRange;
    [SerializeField] private SUnitWeaponSettings _weapon = SUnitWeaponSettings.Default;

    public CUnitManager Prefab => _prefab;
    public float MoveSpeed => _moveSpeed;
    public float RotationSpeed => _rotationSpeed;
    public EUnitNavigationRole Role => _role;
    public int PushPriority => _pushPriority;
    public int TeamId => _teamId;
    public float MaximumHealth => Mathf.Max(1f, _maximumHealth);
    public float Armor => Mathf.Max(0f, _armor);
    public int FormationPairsPerRow => _formationPairsPerRow;
    public int FormationSideSpacing => _formationSideSpacing;
    public float ChaseRange => Mathf.Max(0f, _chaseRange);
    public SUnitWeaponSettings Weapon => _weapon;
}
