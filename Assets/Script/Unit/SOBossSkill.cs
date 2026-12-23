using UnityEngine;

public enum EBossSkill { Grenade, Suppression, Treatment, Burst, Rally, Survival, Spores, Escort, Adaptation }

[CreateAssetMenu(menuName = "Units/Boss Skill")]
public sealed class SOBossSkill : ScriptableObject
{
    public EBossSkill Kind;
    [Min(0.2f)] public float Cooldown = 10;
    [Min(0.1f)] public float Radius = 5;
    [Min(0)] public float Range = 10;
    [Min(0)] public float AttackPercent;
    [UnityEngine.Serialization.FormerlySerializedAs("HealPercent")]
    [InspectorName("기본 회복량 (HP)"), Min(0)] public float HealAmount;
    [Range(0, 100)] public float HealthThreshold = 35;
    [Min(0)] public int CarrotCost = 10;
    [Min(0)] public float FieldSeconds = 5;
    [Min(0)] public float IsolationRadius = 10;
    public SOUnitEffect Effect;
    public SOUnitEffect Isolated;
    [Header("시전 연출")]
    [Tooltip("시전 위치에서 재생할 파티클 프리팹. 비우면 기본 연출을 사용합니다.")]
    public ParticleSystem CastEffect;
    [Min(0.01f)] public float EffectScale = 1;
    public float EffectHeight = 0.7f;
    [Tooltip("시전자의 이동을 따라가는 보호막과 강화 효과")]
    public bool FollowCaster;
    [Min(0), Tooltip("장판 이펙트의 반복 간격. 0이면 시작할 때 한 번만 재생합니다.")]
    public float FieldReplayInterval = 1.5f;
    [Tooltip("궤적과 대상 표식에 사용하는 보조 입자")]
    public ParticleSystem Particles;
    [Header("투척과 부채꼴 궤적")]
    public LineRenderer TrailPrefab;
    [Range(1, 180)] public float FanAngle = 50;
    [Range(3, 40)] public int TrailCount = 13;
    [Range(0, 0.1f), Tooltip("제압 사격의 궤적 간격(초). 0이면 동시에 발사합니다.")]
    public float SuppressionInterval = 0.025f;
    [Min(0.05f)] public float FlightSeconds = 0.12f;
    [Min(0)] public float ArcHeight = 2;
    [Range(0.1f, 1)] public float TailFraction = 0.68f;

    public bool IsFan => Kind is EBossSkill.Suppression or EBossSkill.Burst;
    internal float TrailInterval => Kind == EBossSkill.Suppression ? SuppressionInterval : 0;
    internal int VisualCount => IsFan ? Mathf.Clamp(TrailCount, 3, 40) : 1;

    internal float Spread(CUnitStats stats)
    {
        float multiplier = stats == null ? 1 : stats.Calculate(EStatType.AreaRadius, 1);
        float angle = Mathf.Clamp(FanAngle * multiplier, 1, 180);
        return stats == null ? angle : stats.RewardAngle(angle);
    }
}
