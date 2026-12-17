using System;
using UnityEngine;

public enum EStatType
{
    MaximumHealth, Armor, MoveSpeed, AttackPower, ArmorPenetration, AttackRange, AreaRadius,
    AttackSpeed, ReloadSpeed, HealthRegen, DamageReduction, GuardRadius, DamageTransfer,
    SkillCooldownReduction, MagazineSize, StatusDamage, Stun, Count
}

public enum EModifierType { Flat, AddPercent, Multiply }
public enum EEffectTarget { Self, Squad, AlliedAura, EnemyAura, Direct }
public enum EStackPolicy { UniquePerSource, Unique, HighestOnly, Stack, RefreshDuration }

[Serializable]
public struct SStatModifier
{
    public EStatType Stat;
    public EModifierType Type;
    [Tooltip("Flat은 고정값, AddPercent는 10 = +10%, Multiply는 1.2 = 1.2배. 속도 배율 기본값은 1입니다.")]
    public float Value;
}

[CreateAssetMenu(menuName = "Units/Unit Effect", fileName = "UnitEffect")]
public sealed class SOUnitEffect : ScriptableObject
{
    public string EffectName;
    [Tooltip("효과가 활성화된 동안 사용할 외형. 대상과 같은 뼈대 및 LOD 구성이 필요합니다.")]
    public LODGroup Appearance;
    public bool IsDebuff;
    public EEffectTarget Target;
    [Min(0)] public float Radius = 5f;
    [Min(0)] public float ExitMargin = 0.5f;
    public bool IncludeSelf;
    public bool IncludeLeaders = true;
    public bool IncludeSupports = true;

    [Tooltip("Direct 효과의 지속 시간(초). 0은 직접 해제할 때까지 유지. 패시브는 소속이나 범위에 따라 해제됩니다.")]
    [Min(0)] public float Duration;
    public EStackPolicy Stacking;
    [Min(1)] public int MaxStacks = 5;
    [Tooltip("HighestOnly 효과 중 같은 그룹에서는 우선순위가 가장 높은 효과만 적용합니다.")]
    public string Group;
    public int Priority;
    public SStatModifier[] Modifiers = Array.Empty<SStatModifier>();

    public string DisplayName => string.IsNullOrWhiteSpace(EffectName) ? name : EffectName;
}
