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
    [Range(0, 100)] public float HealPercent;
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
    [Tooltip("궤적과 대상 표식에 사용하는 보조 입자")]
    public ParticleSystem Particles;
}
