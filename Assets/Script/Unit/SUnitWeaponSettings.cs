using System;
using UnityEngine;

public enum EUnitWeaponType { None, Firearm, Melee }

[Serializable]
public struct SUnitWeaponSettings
{
    [SerializeField] private EUnitWeaponType _type;
    [SerializeField, Min(0f)] private float _attackPower;
    [SerializeField, Min(0f)] private float _areaRadius;
    [SerializeField, Min(0f)] private float _maximumRange;
    // Historical curve retained exclusively for comparing combat telemetry.
    [SerializeField, HideInInspector]
    private AnimationCurve _damageByDistance;
    [SerializeField, Min(1), Tooltip("Rounds per magazine. Melee weapons have unlimited attacks.")]
    private int _magazineSize;
    [SerializeField, Min(0f)] private float _aimDelay;
    [SerializeField, Min(0f)] private float _cooldown;
    [SerializeField, Tooltip("Repeat shots at the cooldown interval while continuously aiming at a target.")]
    private bool _automaticFire;
    [SerializeField, Min(0f), Tooltip("Seconds to reload an empty magazine. Melee weapons do not reload.")]
    private float _reloadTime;
    [SerializeField, Min(0f), Tooltip("관통력(%). 100을 넘긴 비율은 해당 공격 위력에 비례한 추가 피해로 전환됩니다.")] private float _armorPenetration;

    public EUnitWeaponType Type => _type;
    public bool UsesMagazine => _type == EUnitWeaponType.Firearm;
    public float AttackPower => Mathf.Max(0f, _attackPower);
    public float AreaRadius => Mathf.Max(0f, _areaRadius);
    public float MaximumRange => Mathf.Max(0f, _maximumRange);
    internal AnimationCurve LegacyFalloff => _damageByDistance;
    public int MagazineSize => UsesMagazine ? Mathf.Max(1, _magazineSize) : 0;
    public float AimDelay => Mathf.Max(0f, _aimDelay);
    public float Cooldown => Mathf.Max(0f, _cooldown);
    public bool AutomaticFire => UsesMagazine && _automaticFire;
    public float ReloadTime => UsesMagazine ? Mathf.Max(0f, _reloadTime) : 0f;
    public float ArmorPenetration => Mathf.Max(0f, _armorPenetration);

    internal SUnitWeaponSettings WithOutpostStats(float power, float range, SProductionBonus bonus)
    {
        SUnitWeaponSettings result = this;
        result._attackPower = power * (1f + bonus.Attack * 0.01f);
        result._armorPenetration += bonus.Penetration;
        result._maximumRange = range;
        return result;
    }

    internal SUnitWeaponSettings WithStats(CUnitStats stats)
    {
        SUnitWeaponSettings result = this;
        result._attackPower = stats.Get(EStatType.AttackPower);
        result._magazineSize = Mathf.RoundToInt(stats.Get(EStatType.MagazineSize));
        result._armorPenetration = stats.Get(EStatType.ArmorPenetration);
        result._maximumRange = stats.Get(EStatType.AttackRange);
        result._areaRadius = stats.Get(EStatType.AreaRadius);
        result._cooldown = Cooldown / stats.Get(EStatType.AttackSpeed);
        result._reloadTime = ReloadTime / stats.Get(EStatType.ReloadSpeed);
        return result;
    }

    internal static SUnitWeaponSettings Default => new SUnitWeaponSettings
    {
        _magazineSize = 1,
        _damageByDistance = AnimationCurve.Linear(0f, 1f, 1f, 1f)
    };
}
