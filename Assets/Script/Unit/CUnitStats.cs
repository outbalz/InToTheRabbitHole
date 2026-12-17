using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class CUnitStats
{
    private sealed class CEffect
    {
        internal SOUnitEffect Data;
        internal CUnitManager Source;
        internal CRecruitmentBuilding PromotionHall;
        internal float? PromotionPower;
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

    private float _localAttack, _localHealth, _localCooldown;

    internal void SetDistrict(float attack, float health, float cooldown)
    {
        if (_localAttack == attack && _localHealth == health && _localCooldown == cooldown)
        {
            return;
        }

        uint changed = 0;

        if (_localHealth != health)
        {
            changed |= 1u << (int)EStatType.MaximumHealth;
        }

        if (_localAttack != attack)
        {
            changed |= 1u << (int)EStatType.AttackPower;
        }

        if (_localCooldown != cooldown)
        {
            changed |= 1u << (int)EStatType.SkillCooldownReduction;
        }

        _localAttack = attack;
        _localHealth = health;
        _localCooldown = cooldown;
        _dirty |= changed;
        _owner.RefreshStats(changed);
    }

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
        _contact = float.NegativeInfinity;
        PassivePower = SkillPower = 1;
        Production = default;
        _localAttack = _localHealth = _localCooldown = 0;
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
        float flat = 0, percent = 0, factor = 1, slow = 0;

        switch (stat)
        {
            case EStatType.MaximumHealth: percent = Production.Health + _localHealth; break;
            case EStatType.SkillCooldownReduction: flat = _localCooldown; break;
            case EStatType.MoveSpeed: percent = Production.MovePercent; break;
            case EStatType.Armor:
                flat = Production.FlatArmor;
                percent = Production.ArmorPercent;
                break;
            case EStatType.AttackPower: percent = Production.Attack + _localAttack; break;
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

                float power = effect.PromotionPower ?? effect.Source.Stats.EffectPower(effect.Data);

                switch (mod.Type)
                {
                    case EModifierType.Flat:
                        flat += mod.Value * effect.Stacks * power;
                        break;
                    case EModifierType.AddPercent:
                        if (stat == EStatType.MoveSpeed && mod.Value < 0 && effect.Data.IsDebuff)
                        {
                            slow = Mathf.Min(slow, mod.Value * power);
                        }
                        else
                        {
                            percent += mod.Value * effect.Stacks * power;
                        }

                        break;
                    case EModifierType.Multiply:
                        factor *= Mathf.Pow(Mathf.Max(0, mod.Value), effect.Stacks * power);
                        break;
                }
            }
        }

        if (stat == EStatType.AttackPower)
        {
            percent += _guardAttack;
        }
        else if (stat == EStatType.Armor)
        {
            flat += _guardArmor;
        }

        Modify(stat, ref flat, ref percent, slow);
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

        CUnitStats leader = source.Stats;
        bool promotion = source.Definition?.BossSkill?.Kind == EBossSkill.Escort &&
            source.Definition.BossSkill.Effect == data;

        // 승급은 대장의 생존이나 풀 재사용과 무관하게 이 부하의 이번 생에 귀속된다.
        if (promotion)
        {
            source = _owner;
        }

        CEffect effect = Find(data, source);
        bool adaptation = source.Definition?.BossSkill?.Effect == data &&
            source.Definition.BossSkill.Kind == EBossSkill.Adaptation;
        int limit = data.MaxStacks;

        if (adaptation && leader.Has(ELeaderReward.Journal))
        {
            limit += Mathf.Min(leader.Settings.JournalCount, leader._hall.HallLevel(0) / leader.Settings.JournalStep);
        }

        bool timed = !promotion && data.Target == EEffectTarget.Direct && data.Duration > 0;

        if (effect == null)
        {
            effect = new CEffect { Data = data, Source = source, Version = source.SpawnVersion };

            if (promotion)
            {
                effect.PromotionHall = leader._hall;
                effect.PromotionPower = leader.SkillPower;
            }

            _effects.Add(effect);
            source.Deactivated += RemoveSource;
        }
        else if (data.Stacking == EStackPolicy.Stack && effect.Stacks < limit)
        {
            effect.Stacks++;
        }
        else if (!timed || (data.Stacking != EStackPolicy.RefreshDuration && data.Stacking != EStackPolicy.Stack))
        {
            return;
        }

        effect.Until = timed ? Time.time + data.Duration : float.PositiveInfinity;

        if (adaptation && leader.Has(ELeaderReward.Experience))
        {
            effect.Until += leader.Settings.ExperienceExtra;
        }

        if (timed && _expiry == null)
        {
            _expiry = _owner.StartCoroutine(Expire());
        }

        Refresh(data);
    }

    internal void RefreshPromotion(CRecruitmentBuilding hall)
    {
        foreach (CEffect effect in _effects)
        {
            if (effect.PromotionHall == hall)
            {
                effect.PromotionPower = hall.SkillPower;
                Refresh(effect.Data);
                return;
            }
        }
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
                    EndSuppression(effect);
                    EndSurvival(effect);
                    Remove(effect);
                }
                else if (!float.IsPositiveInfinity(effect.Until))
                {
                    pending = true;
                }
            }

            pending |= ExpireBonuses();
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
        LODGroup appearance = null;

        foreach (CEffect effect in _effects)
        {
            bool active = Wins(effect);

            if (effect.Active != active)
            {
                effect.Active = active;
                changed |= Mask(effect.Data);
            }

            if (active && effect.Data.Appearance != null)
            {
                appearance = effect.Data.Appearance;
            }
        }

        SetAppearance(appearance);
        _dirty |= changed;
        _owner.RefreshStats(changed);
    }

    private LODGroup _appearance;

    private void SetAppearance(LODGroup appearance)
    {
        if (_appearance == appearance || !_owner.TryGetComponent(out LODGroup target))
        {
            return;
        }

        // 장비와 애니메이션 상태는 유지하고, 해제 시 원래 유닛 프리팹의 외형으로 복귀한다.
        LODGroup source = appearance != null ? appearance : _owner.Definition.Prefab.GetComponent<LODGroup>();

        if (source == null || source.lodCount != target.lodCount)
        {
            return;
        }

        LOD[] levels = target.GetLODs();
        LOD[] skins = source.GetLODs();

        for (int i = 0; i < levels.Length; i++)
        {
            if (levels[i].renderers.Length != skins[i].renderers.Length)
            {
                return;
            }

            for (int j = 0; j < levels[i].renderers.Length; j++)
            {
                if (levels[i].renderers[j] is not SkinnedMeshRenderer part ||
                    skins[i].renderers[j] is not SkinnedMeshRenderer skin || part.name != skin.name ||
                    part.sharedMesh.bindposeCount != skin.sharedMesh.bindposeCount)
                {
                    return;
                }
            }
        }

        for (int i = 0; i < levels.Length; i++)
        {
            for (int j = 0; j < levels[i].renderers.Length; j++)
            {
                SkinnedMeshRenderer part = (SkinnedMeshRenderer)levels[i].renderers[j];
                SkinnedMeshRenderer skin = (SkinnedMeshRenderer)skins[i].renderers[j];
                part.sharedMesh = skin.sharedMesh;
                part.sharedMaterial = skin.sharedMaterial;
                part.localBounds = skin.localBounds;
            }
        }

        _appearance = appearance;
    }
}
