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
    private static readonly int[] RewardStudies =
    {
        42, 53, 24, 44, 42, 44, 43, 45, 40, 41, 39, 53,
        40, 41, 42, 43, 42, 53, 44, 47, 40, 41, 42, 43,
        43, 44, 42, 48, 42, 28, 48, 53, 44, 42, 24, 25
    };

    internal bool Has(R id) => _hall != null && _shrine != null && CLeaderRewards.OwnerOf(id) == _hall.Kind &&
        _hall.Rank(RewardStudies[(int)id]) > 0;

    internal void BindHall(CRecruitmentBuilding hall, CCarrotShrine shrine, CVillageConstruction village)
    {
        bool changed = _hall != hall;
        _front ??= new CFront { Moving = Time.time, Last = -100 };
        _hall = hall;
        _shrine = shrine;
        _village = village;
        if (changed && hall != null && hall.Completed > 0 && _owner.IsAlive)
        {
            RefreshStudies(false);
        }
    }

    private class CBonus
    {
        internal R? Id;
        internal EFacilityReward? Facility;
        internal EStatType Stat;
        internal float Value, End;
    }

    private List<CBonus> _bonuses;
    private SStudyTag _preventTag, _barrierTag, _lastTag;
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
        _front = null;
        _studyShields = _studyExpiry = null;
        _shieldTags = null;
        _preventTag = _barrierTag = _lastTag = default;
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

    private void Modify(EStatType stat, ref float flat, ref float percent, float slow, ref float armorReduction)
    {
        if (_bonuses != null)
        {
            foreach (CBonus entry in _bonuses)
            {
                if (entry.Stat != stat)
                {
                    continue;
                }

                // P12 and P18 previously refreshed the same speed buff. Preserve that non-stacking rule.
                if (_team.HoldingLine && entry.Id == R.Rest && stat == EStatType.AttackSpeed)
                {
                    continue;
                }

                if (stat == EStatType.MoveSpeed)
                {
                    if (entry.Value > 0)
                    {
                        percent += entry.Value;
                    }
                    else
                    {
                        slow = Mathf.Min(slow, entry.Value);
                    }
                }
                else if (stat == EStatType.Armor && entry.Value < 0)
                {
                    armorReduction -= entry.Value;
                }
                else if (stat is EStatType.Armor or EStatType.DamageReduction or EStatType.ArmorPenetration or EStatType.Stun or EStatType.AttackRange or EStatType.MaximumHealth)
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
        void Use(ref float shield, float until, string source, SStudyTag study)
        {
            if (until > Time.time)
            {
                float absorbed = Mathf.Min(shield, damage);
                shield -= absorbed;
                damage -= absorbed;

                if (absorbed > 0 && source != null)
                {
                    CGameplayStats.Active?.StudyShield(study, absorbed, true);
                    CGameplayStats.Active?.Add("보호막 흡수량", source, absorbed);
                }
            }
        }

        bool covered = _barrier > 0;
        bool prevented = _prevent > 0;
        if (_barrierEnd < _preventEnd)
        {
            Use(ref _barrier, _barrierEnd, _barrierSource, _barrierTag);
            Use(ref _prevent, _preventEnd, _preventSource, _preventTag);
        }
        else
        {
            Use(ref _prevent, _preventEnd, _preventSource, _preventTag);
            Use(ref _barrier, _barrierEnd, _barrierSource, _barrierTag);
        }

        if (covered && _barrier <= 0 && _protector != null && _protector.SpawnVersion == _protectorVersion && _protector.Stats._hall?.Rank(45) > 0)
        {
            ResearchBarrier(8,25,4, Tag(_protector.Stats._hall, 45));
        }
        if (prevented && _prevent <= 0 && _training.Aid)
        {
            Bonus(R.Prevent,EStatType.DamageReduction,20,2);
        }
        Use(ref _last, _lastEnd, _owner.Definition?.DisplayName, _lastTag);
        return damage;
    }

    internal float DirectHit(float damage, CUnitManager source)
    {
        if (_training.Triage > Time.time && _team.Protector != null && _team.Version == _team.Protector.SpawnVersion)
        {
            _team.Protector.Stats._readyAt -= 2;
            _training.Triage = 0;
        }
        if (_markEnd > Time.time || _training.Combo > Time.time)
        {
            damage *= 1 + Mathf.Max(_markEnd > Time.time ? _markPercent : 0,_training.Combo > Time.time ? 12 : 0) * 0.01f;
        }

        if (_rallyEnd > Time.time && _protector != null && _protector.IsAlive &&
            _protector.SpawnVersion == _protectorVersion)
        {
            CUnitStats leader = _protector.Stats;

            if (_snack)
            {
                _snack = false;
                if (leader._hall?.Rank(48) > 0)
                {
                    int left = 2;
                    foreach (CUnitManager ally in Nearby(3))
                    {
                        ally.Health.Heal(20, Tag(leader._hall, 48));
                        if (--left == 0)
                        {
                            break;
                        }
                    }
                }
                _owner.StartCoroutine(Snack(_owner.SpawnVersion, leader.Settings));
            }

            if (leader.Has(R.Rage) && Time.time >= leader._nextRage)
            {
                CLeaderRewards rules = leader.Settings;
                leader._nextRage = Time.time + rules.RageInterval;
                leader._rageStacks = Mathf.Min(leader._rageStacks + 1, rules.RageCount);
                if (leader._rageStacks >= 5)
                {
                    leader.RallyHeal();
                }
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

            _owner.Health.Heal(rules.SnackHeal, Tag(RewardStudies[(int)R.Snack]));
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
            if (Guard(unit) && ++guards >= 6)
            {
                break;
            }
        }

        return 1 + guards * _hall.Value(28,5,6,7) * 0.01f;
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
        ResearchBarrier(9,_team.Guards * (20 + 2*_hall.Rank(52))*_hall.Rank(50),6, Tag(50));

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
                if (_training.Marks < 3)
                {
                    _training.Marks++;
                    active.Until += 1;
                }
                if (_hall.Rank(47)>0 && Time.time >= _training.Last)
                {
                    _training.Last = Time.time + 1;
                    _owner.Health.Heal(20, Tag(47));
                }
            }
        }
    }

    private void EndSurvival(CEffect effect)
    {
        if (effect.Source == _owner && Has(R.Last) && _owner.Definition.BossSkill.Kind == EBossSkill.Survival &&
            effect.Data == _owner.Definition.BossSkill.Effect)
        {
            _last = (HealthPercent(_owner) <= 40 ? 80 : 40) + 8*_hall.Rank(51);
            _training.Recast = Time.time + 5;
            CGameplayStats.Active?.Add("보상 발동", nameof(R.Last), 1);
            CGameplayStats.Active?.Add("보호막 생성량", _owner.Definition.DisplayName, _last);
            _lastTag = Tag(RewardStudies[(int)R.Last]);
            CGameplayStats.Active?.StudyShield(_lastTag, _last, false);
            _lastEnd = Time.time + 6;
            CCombatParticles.Barrier(_owner);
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

        if (!StudyCombat())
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
            _hall.Study(2 + (active?.Stacks ?? 0));
        }
    }
}
