using UnityEngine;

[CreateAssetMenu(menuName = "Units/Unit Definition", fileName = "UnitDefinition")]
public class SOUnitDefinition : ScriptableObject, IPoolabeSO<CUnitManager>
{
    [SerializeField] private CUnitManager _prefab;
    [SerializeField] private string _displayName;
    [SerializeField] private Texture2D _portrait;
    [SerializeField, ColorUsage(false), Tooltip("대장·적 보스 초상화 및 오라 테마색")]
    private Color _portraitTheme = Color.white;
    [SerializeField, InspectorName("대장·적 보스 테마색 오라")] private MeshRenderer _bossAura;
    internal MeshRenderer BossAura => _bossAura;
    [SerializeField] private Rect _portraitUV = new Rect(0f, 0f, 1f, 1f);
    [SerializeField, Min(0.01f)] private float _moveSpeed = 5f;
    [SerializeField, Min(0f), InspectorName("공세 등장 시차 (초)")]
    [Tooltip("각 증원 시작 기준의 등장 지연입니다. 보스와 집결한 병력은 집결 종료 시점에도 같은 시차로 출발합니다.")]
    private float _waveDelay;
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

    [System.Serializable]
    public sealed class CLeaderDefense
    {
        [Min(0f)] public float GuardRadius = 6.5f;
        [Range(0, 100)] public int EarlyGuardHealthPercent = 70;
        [Range(0, 100)] public int EarlyGuardSharePercent = 35;
        [Range(0, 100)] public int GuardHealthPercent = 50;
        [Range(0, 100)] public int GuardSharePercent = 65;
        [Range(0, 100)] public int CriticalHealthPercent = 25;
        [Range(0, 100)] public int CriticalSharePercent = 88;
        [InspectorName("부활 피해 감소 (%)"), Range(0, 100)] public float RespawnReduction = 60f;
        [InspectorName("부활 보호 최대 시간 (초)"), Min(0)] public float RespawnSeconds = 6f;
        [InspectorName("첫 발사 후 보호 감소 시간 (초)"), Min(0)] public float RespawnFade = 2f;
        [Min(0f)] public float CombatRegenPercentPerSecond = 0.5f;
        [Min(0f)] public float RestRegenPercentPerSecond = 2f;
        [Min(0f)] public float RestDelaySeconds = 5f;
    }

    [Tooltip("대장 전용 호위와 재생 설정. 비율은 백분율, 거리는 m, 시간은 초 단위입니다.")]
    public CLeaderDefense LeaderDefense = new();
    [Header("상시 효과 · 자신 / 소속 부대 / 주변 오라")]
    public SOUnitEffect[] PassiveEffects = System.Array.Empty<SOUnitEffect>();
    public SOBossSkill BossSkill;

    [System.Serializable]
    public sealed class CHallBonus
    {
        [Min(0)] public float Radius = 8;
        [Min(0)] public float HealthPercent, AttackPercent, ArmorPercent, MovePercent, FlatArmor;
        [Range(0, 100), Tooltip("10m 안에 아군 대장이 없을 때 주택 부하·의무병이 받는 피해 감소율(%)")]
        public float UnattendedReduction;
        public SOUnitDefinition Shotgun;
        [Min(0)] public float ShotgunAttackPercent;
        [Range(0, 100)] public int CostDiscount;
        internal bool AffectsMedics => HealthPercent > 0 || AttackPercent > 0 || ArmorPercent > 0 ||
            MovePercent > 0 || FlatArmor > 0 || UnattendedReduction > 0;
        internal bool AffectsHouse => AffectsMedics || Shotgun != null;
    }

    [Header("대장 관저 소속 정착지 · 주택과 의료소")]
    public CHallBonus HallBonus = new();

    [Header("대장 선택창 · 툴팁")]
    [Tooltip("비워 두면 실제 능력치를 표시합니다."), TextArea(2, 5)]
    public string StatDescription;
    [TextArea(2, 6)] public string PassiveDescription;
    public string AutoSkillName;
    [TextArea(2, 6)] public string AutoSkillDescription;

    public CUnitManager Prefab => _prefab;
    public string DisplayName => string.IsNullOrWhiteSpace(_displayName) ? name : _displayName;
    public Texture2D Portrait => _portrait;
    public Color PortraitTheme => _portraitTheme;
    public Rect PortraitUV => _portraitUV;
    public float MoveSpeed => _moveSpeed;
    public float WaveDelay => Mathf.Max(0f, _waveDelay);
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
