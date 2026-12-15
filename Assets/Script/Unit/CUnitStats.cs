using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class CUnitStats
{
    private sealed class CEffect
    {
        internal SOUnitEffect Data;
        internal CUnitManager Source;
        internal int Version;
        internal int Stacks = 1;
        internal float Until;
        internal bool Active;
    }

    private readonly float[] _base = new float[(int)EStatType.Count];
    private readonly float[] _cache = new float[(int)EStatType.Count];
    private readonly List<CEffect> _effects = new();
    private uint _dirty;
    private CUnitManager _owner;
    private Coroutine _expiry;
    internal SProductionBonus Production { get; private set; }

    internal void SetProduction(SProductionBonus bonus)
    {
        if (Production.Matches(bonus))
        {
            return;
        }

        Production = bonus;
        const uint changed = (1u << (int)EStatType.Armor) | (1u << (int)EStatType.MoveSpeed) |
            (1u << (int)EStatType.MaximumHealth) | (1u << (int)EStatType.HealthRegen) |
            (1u << (int)EStatType.AttackPower) | (1u << (int)EStatType.ArmorPenetration) | (1u << (int)EStatType.MagazineSize);
        _dirty |= changed;
        _owner.RefreshStats(changed);
    }

    internal void Initialize(CUnitManager unit, SOUnitDefinition definition)
    {
        _owner = unit;
        PassivePower = SkillPower = 1;
        Production = default;
        SUnitWeaponSettings weapon = definition.Weapon;
        _base[(int)EStatType.MagazineSize] = weapon.MagazineSize;
        _base[(int)EStatType.MaximumHealth] = definition.MaximumHealth;
        _base[(int)EStatType.Armor] = definition.Armor;
        _base[(int)EStatType.MoveSpeed] = definition.MoveSpeed;
        _base[(int)EStatType.AttackPower] = weapon.AttackPower;
        _base[(int)EStatType.ArmorPenetration] = weapon.ArmorPenetration;
        _base[(int)EStatType.AttackRange] = weapon.MaximumRange;
        _base[(int)EStatType.AreaRadius] = weapon.AreaRadius;
        _base[(int)EStatType.AttackSpeed] = 1;
        _base[(int)EStatType.ReloadSpeed] = 1;
        _base[(int)EStatType.HealthRegen] = definition.Role == EUnitNavigationRole.Leader ?
            definition.LeaderDefense.CombatRegenPercentPerSecond : 0;
        _base[(int)EStatType.GuardRadius] = definition.Role == EUnitNavigationRole.Leader ?
            definition.LeaderDefense.GuardRadius : 0;
        _dirty = uint.MaxValue;
    }

    public float Base(EStatType stat) => _base[(int)stat];

    public int EffectCount => _effects.Count;

    public bool TryGetActiveEffect(int index, out SOUnitEffect data, out int stacks, out float seconds)
    {
        CEffect entry = _effects[index];
        data = entry.Data;
        stacks = entry.Stacks;
        seconds = Mathf.Max(0, entry.Until - Time.time);
        return entry.Active;
    }

    public float Get(EStatType stat)
    {
        int index = (int)stat;
        uint bit = 1u << index;

        if ((_dirty & bit) != 0)
        {
            _cache[index] = Calculate(stat, _base[index]);
            _dirty &= ~bit;
        }

        return _cache[index];
    }

    // Some values (rest regeneration and critical guard share) depend on the current health state.
    internal float Calculate(EStatType stat, float basis)
    {
        float flat = 0, percent = 0, factor = 1;

        switch (stat)
        {
            case EStatType.MaximumHealth: percent = Production.Health; break;
            case EStatType.MoveSpeed: percent = Production.MovePercent; break;
            case EStatType.Armor:
                flat = Production.FlatArmor;
                percent = Production.ArmorPercent;
                break;
            case EStatType.AttackPower: percent = Production.Attack; break;
            case EStatType.ArmorPenetration: flat = Production.Penetration; break;
            case EStatType.MagazineSize: flat = Production.Magazine; break;
            case EStatType.HealthRegen: flat = Production.Regen; break;
        }

        foreach (CEffect effect in _effects)
        {
            if (!effect.Active)
            {
                continue;
            }

            foreach (SStatModifier mod in effect.Data.Modifiers)
            {
                if (mod.Stat != stat)
                {
                    continue;
                }

                float power = effect.Source.Stats.EffectPower(effect.Data);

                switch (mod.Type)
                {
                    case EModifierType.Flat:
                        flat += mod.Value * effect.Stacks * power;
                        break;
                    case EModifierType.AddPercent:
                        percent += mod.Value * effect.Stacks * power;
                        break;
                    case EModifierType.Multiply:
                        factor *= Mathf.Pow(Mathf.Max(0, mod.Value), effect.Stacks * power);
                        break;
                }
            }
        }

        float result = (basis + flat) * (1 + percent * 0.01f) * factor;

        return stat switch
        {
            EStatType.MaximumHealth => Mathf.Max(1, result),
            EStatType.AttackSpeed or EStatType.ReloadSpeed => Mathf.Max(0.01f, result),
            EStatType.DamageReduction or EStatType.SkillCooldownReduction => Mathf.Clamp(result, -100, 100),
            EStatType.DamageTransfer => Mathf.Clamp(result, 0, 100),
            _ => Mathf.Max(0, result)
        };
    }

    private CEffect Find(SOUnitEffect data, CUnitManager source)
    {
        foreach (CEffect effect in _effects)
        {
            if (effect.Data == data && effect.Source == source && effect.Version == source.SpawnVersion)
            {
                return effect;
            }
        }

        return null;
    }

    public void ApplyEffect(SOUnitEffect data, CUnitManager source)
    {
        if (data == null || source == null || !source.isActiveAndEnabled || !source.IsAlive ||
            _owner == null || !_owner.isActiveAndEnabled || !_owner.IsAlive)
        {
            return;
        }

        CEffect effect = Find(data, source);
        bool timed = data.Target == EEffectTarget.Direct && data.Duration > 0;

        if (effect == null)
        {
            effect = new CEffect { Data = data, Source = source, Version = source.SpawnVersion };
            _effects.Add(effect);
            source.Deactivated += RemoveSource;
        }
        else if (data.Stacking == EStackPolicy.Stack && effect.Stacks < data.MaxStacks)
        {
            effect.Stacks++;
        }
        else if (!timed || (data.Stacking != EStackPolicy.RefreshDuration && data.Stacking != EStackPolicy.Stack))
        {
            return;
        }

        effect.Until = timed ? Time.time + data.Duration : float.PositiveInfinity;

        if (timed && _expiry == null)
        {
            _expiry = _owner.StartCoroutine(Expire());
        }

        Refresh(data);
    }

    public void RemoveEffect(SOUnitEffect data, CUnitManager source)
    {
        CEffect effect = Find(data, source);

        if (effect != null)
        {
            Remove(effect);
        }
    }

    private void RemoveSource(CUnitManager source)
    {
        for (int i = _effects.Count - 1; i >= 0; i--)
        {
            if (_effects[i].Source == source)
            {
                Remove(_effects[i]);
            }
        }
    }

    private void Remove(CEffect effect)
    {
        effect.Source.Deactivated -= RemoveSource;
        _effects.Remove(effect);
        Refresh(effect.Data);
    }

    private IEnumerator Expire()
    {
        bool pending = true;

        while (pending)
        {
            yield return null;
            pending = false;

            for (int i = _effects.Count - 1; i >= 0; i--)
            {
                CEffect effect = _effects[i];

                if (effect.Until <= Time.time)
                {
                    Remove(effect);
                }
                else if (!float.IsPositiveInfinity(effect.Until))
                {
                    pending = true;
                }
            }
        }

        _expiry = null;
    }

    private bool Wins(CEffect effect)
    {
        SOUnitEffect data = effect.Data;

        if (data.Stacking != EStackPolicy.HighestOnly && data.Stacking != EStackPolicy.Unique)
        {
            return true;
        }

        bool earlier = true;

        foreach (CEffect other in _effects)
        {
            if (other == effect)
            {
                earlier = false;
                continue;
            }

            if (other.Data == data && earlier)
            {
                return false;
            }

            if (data.Stacking == EStackPolicy.HighestOnly && !string.IsNullOrEmpty(data.Group) &&
                other.Data.Stacking == data.Stacking && other.Data.Group == data.Group &&
                (other.Data.Priority > data.Priority || (earlier && other.Data.Priority == data.Priority)))
            {
                return false;
            }
        }

        return true;
    }

    private static uint Mask(SOUnitEffect data)
    {
        uint bits = 0;

        foreach (SStatModifier mod in data.Modifiers)
        {
            bits |= 1u << (int)mod.Stat;
        }

        return bits;
    }

    private void Refresh(SOUnitEffect data)
    {
        uint changed = Mask(data);

        foreach (CEffect effect in _effects)
        {
            bool active = Wins(effect);

            if (effect.Active != active)
            {
                effect.Active = active;
                changed |= Mask(effect.Data);
            }
        }

        _dirty |= changed;
        _owner.RefreshStats(changed);
    }
}
