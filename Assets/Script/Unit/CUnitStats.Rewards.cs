using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using R = ELeaderReward;

public sealed partial class CUnitStats
{
    private CCarrotShrine _shrine;
    private CRecruitmentBuilding _hall;
    private CVillageConstruction _village;
    private CLeaderRewards Settings => _shrine.Values;
    internal bool Milestone;
    private bool Has(R id) => _shrine != null && _shrine.Has(id) && CLeaderRewards.OwnerOf(id) == _owner.Definition.BossSkill?.Kind;

    internal void BindHall(CRecruitmentBuilding hall, CCarrotShrine shrine, CVillageConstruction village)
    {
        _hall = hall;
        _shrine = shrine;
        _village = village;
    }

    private class CBonus
    {
        internal R? Id;
        internal EFacilityReward? Facility;
        internal EStatType Stat;
        internal float Value, End;
    }

    private List<CBonus> _bonuses;
    private string _preventSource, _barrierSource;
    private float _prevent, _preventEnd, _barrier, _barrierEnd, _last, _lastEnd;
    private float _markEnd, _markPercent, _rallyEnd, _nextRage, _nextProtect, _nextStudy;
    private CUnitManager _marker, _protector;
    private int _protectorVersion, _rageStacks;
    private bool _snack, _below, _lastPulse, _rested;
    private float _sporeHealAt, _exposure, _contact;
    private readonly struct STravel
    {
        internal readonly float TimeStamp, Distance;
        internal STravel(float distance)
        {
            TimeStamp = Time.time;
            Distance = distance;
        }
    }
    private Queue<STravel> _travel;
    private float _travelled, _observedAt;
    private Vector3 _previous;

    private void ResetRewards()
    {
        ResetFacilities();
        _bonuses?.Clear();
        _travel?.Clear();
        _travelled = _observedAt = _nextRage = _nextProtect = _nextStudy = 0;
        _preventSource = _barrierSource = null;
        _preventEnd = _barrierEnd = _lastEnd = _markEnd = _rallyEnd = _sporeHealAt = 0;
        _contact = float.NegativeInfinity;
        _exposure = 0;
        _below = _snack = _lastPulse = _rested = Milestone = false;
        _rageStacks = 0;
        _marker = _protector = null;
        _hall = null;
        _village = null;
        _shrine = null;
        if (_clouds != null)
        {
            CUnitHealth.EnemyDefeated -= SpreadOnDeath;
            _clouds.Clear();
        }
        _dirty = uint.MaxValue;
    }

    private void Invalidate(EStatType stat)
    {
        uint mask = 1u << (int)stat;
        _dirty |= mask;
        _owner.RefreshStats(mask);
    }

    internal void FacilityBuff(EFacilityReward id, EStatType stat, float value, float seconds) =>
        Bonus(null, stat, value, seconds, id);

    private void Bonus(R? id, EStatType stat, float value, float seconds, EFacilityReward? facility = null)
    {
        if (seconds <= 0 || value == 0)
        {
            return;
        }

        _bonuses ??= new();
        CBonus bonus = null;

        foreach (CBonus entry in _bonuses)
        {
            if (entry.Id == id && entry.Facility == facility && entry.Stat == stat)
            {
                bonus = entry;
                break;
            }
        }

        if (bonus == null)
        {
            bonus = new CBonus { Id = id, Facility = facility, Stat = stat };
            _bonuses.Add(bonus);
        }

        if (CGameplayStats.Active != null && bonus.End <= Time.time)
        {
            CGameplayStats.Active.Add("시간제 보상 적용", $"{id}{facility} / {stat}", 1);
        }

        bool changed = bonus.Value != value;
        bonus.End = Time.time + seconds;
        bonus.Value = value;

        if (changed)
        {
            Invalidate(stat);
        }

        _expiry ??= _owner.StartCoroutine(Expire());
    }

    private bool ExpireBonuses()
    {
        if (_bonuses == null)
        {
            return false;
        }

        for (int i = _bonuses.Count - 1; i >= 0; i--)
        {
            CBonus entry = _bonuses[i];

            if (entry.End <= Time.time)
            {
                _bonuses.RemoveAt(i);
                Invalidate(entry.Stat);
            }
        }

        return _bonuses.Count > 0;
    }

    private void Modify(EStatType stat, ref float flat, ref float percent, float slow)
    {
        if (_bonuses != null)
        {
            foreach (CBonus entry in _bonuses)
            {
                if (entry.Stat != stat)
                {
                    continue;
                }

                if (stat == EStatType.MoveSpeed)
                {
                    slow = Mathf.Min(slow, entry.Value);
                }
                else if (stat is EStatType.Armor or EStatType.DamageReduction)
                {
                    flat += entry.Value;
                }
                else
                {
                    percent += entry.Value;
                }
            }
        }

        percent += slow;
    }

    internal float Absorb(float damage)
    {
        void Use(ref float shield, float until, string source)
        {
            if (until > Time.time)
            {
                float absorbed = Mathf.Min(shield, damage);
                shield -= absorbed;
                damage -= absorbed;

                if (absorbed > 0 && source != null)
                {
                    CGameplayStats.Active?.Add("보호막 흡수량", source, absorbed);
                }
            }
        }

        if (_barrierEnd < _preventEnd)
        {
            Use(ref _barrier, _barrierEnd, _barrierSource);
            Use(ref _prevent, _preventEnd, _preventSource);
        }
        else
        {
            Use(ref _prevent, _preventEnd, _preventSource);
            Use(ref _barrier, _barrierEnd, _barrierSource);
        }

        Use(ref _last, _lastEnd, _owner.Definition?.DisplayName);
        return damage;
    }

    internal float DirectHit(float damage, CUnitManager source)
    {
        if (_markEnd > Time.time && (_marker == null || source != _marker))
        {
            damage *= 1 + _markPercent * 0.01f;
        }

        if (_rallyEnd > Time.time && _protector != null && _protector.IsAlive &&
            _protector.SpawnVersion == _protectorVersion)
        {
            CUnitStats leader = _protector.Stats;

            if (_snack)
            {
                _snack = false;
                _owner.StartCoroutine(Snack(_owner.SpawnVersion, leader.Settings));
            }

            if (leader.Has(R.Rage) && Time.time >= leader._nextRage)
            {
                CLeaderRewards rules = leader.Settings;
                leader._nextRage = Time.time + rules.RageInterval;
                leader._rageStacks = Mathf.Min(leader._rageStacks + 1, rules.RageCount);
                leader.Bonus(R.Rage, EStatType.AttackPower, rules.RageAttack * leader._rageStacks,
                    _rallyEnd - Time.time + rules.RageExtra);
            }
        }

        return damage;
    }

    private IEnumerator Snack(int version, CLeaderRewards rules)
    {
        for (int i = 1; i <= rules.SnackSeconds; i++)
        {
            yield return new WaitForSeconds(1);

            if (!_owner.IsAlive || _owner.SpawnVersion != version)
            {
                yield break;
            }

            _owner.Health.Heal(rules.SnackHeal);
        }
    }

    private static float HealthPercent(CUnitManager unit) => unit.Health.CurrentHealth * 100 / unit.Health.MaximumHealth;


    private bool Guard(CUnitManager unit) => Valid(unit) && unit.Leader == _owner &&
        unit.Stats.Find(_owner.Definition.BossSkill.Effect, unit) != null;

    internal float Honor()
    {
        if (!Has(R.Honor) || _owner.Definition.BossSkill.Kind != EBossSkill.Escort)
        {
            return 1;
        }

        int guards = 0;

        foreach (CUnitManager unit in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
        {
            if (Guard(unit) && ++guards >= Settings.HonorCount)
            {
                break;
            }
        }

        return 1 + guards * Settings.HonorDamage * 0.01f;
    }

    internal void CheckEscort()
    {
        if (!Has(R.Protect) || !_owner.IsAlive || _owner.Definition.BossSkill.Kind != EBossSkill.Escort)
        {
            return;
        }

        bool crossed = !_below;
        _below = HealthPercent(_owner) <= Settings.ProtectThreshold;

        if (!_below || !crossed || Time.time < _nextProtect)
        {
            return;
        }

        _nextProtect = Time.time + Settings.ProtectCooldown;

        foreach (CUnitManager unit in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
        {
            if (Guard(unit))
            {
                unit.Stats.Bonus(R.Protect, EStatType.AttackSpeed, Settings.ProtectSpeed, Settings.ProtectSeconds);
                unit.Stats.Bonus(R.Protect, EStatType.DamageReduction, Settings.ProtectReduction, Settings.ProtectSeconds);
            }
        }
    }

    internal void OnDefeat()
    {
        if (Has(R.Fight) && _owner.Definition.BossSkill.Kind == EBossSkill.Survival)
        {
            CEffect active = Find(_owner.Definition.BossSkill.Effect, _owner);

            if (active != null && active.Until > Time.time)
            {
                CGameplayStats.Active?.Add("보상 발동", nameof(R.Fight), 1);
                active.Until += Settings.FightExtra;
            }
        }
    }

    private void EndSurvival(CEffect effect)
    {
        if (effect.Source == _owner && Has(R.Last) && _owner.Definition.BossSkill.Kind == EBossSkill.Survival &&
            effect.Data == _owner.Definition.BossSkill.Effect && HealthPercent(_owner) <= Settings.LastThreshold)
        {
            _last = Settings.LastShield;
            CGameplayStats.Active?.Add("보상 발동", nameof(R.Last), 1);
            CGameplayStats.Active?.Add("보호막 생성량", _owner.Definition.DisplayName, _last);
            _lastEnd = Time.time + Settings.LastSeconds;
        }
    }

    private void TrackMovement()
    {
        _travel ??= new();
        Vector3 current = _owner.transform.position;

        if (_observedAt == 0)
        {
            _observedAt = Time.time;
            _previous = current;
        }

        float delta = Vector3.Distance(_previous, current);
        _previous = current;
        _travel.Enqueue(new STravel(delta));
        _travelled += delta;

        while (_travel.Count > 0 && _travel.Peek().TimeStamp <= Time.time - Settings.RestWindow)
        {
            _travelled -= _travel.Dequeue().Distance;
        }

        _rested = Time.time - _observedAt >= Settings.RestWindow && _travelled <= Settings.RestTravel;
    }

    private void Study(SOBossSkill skill)
    {
        CEffect active = Find(skill.Effect, _owner);

        if (active == null)
        {
            _nextStudy = 0;
        }
        else if (_nextStudy == 0)
        {
            _nextStudy = Time.time + 1;
        }
        else if (Time.time >= _nextStudy)
        {
            _nextStudy += 1;
            _hall.Study(Settings.StudyAmount * active.Stacks);
        }
    }
}
