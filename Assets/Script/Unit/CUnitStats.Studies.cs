using UnityEngine;

public sealed partial class CVillageConstruction
{
    internal bool InShrine(Vector3 point) => TownAt(point) == _central;
}

public sealed partial class CUnitStats
{
    private sealed class CFront
    {
        internal float Last, Moving, Focus, NextFocus, Emergency, Cover, NextCover, Absorb, Counter, Rest, LastStand, StandReady, Battle;
        internal bool Resting, Fort;
        internal readonly float[] Hit = new float[3];
        internal readonly CUnitManager[] Sources = new CUnitManager[3];
    }

    private CFront _front;
    private float[] _studyShields, _studyExpiry;
    internal float StudyRadius => _hall == null ? 0 : _hall.Kind switch
    {
        EBossSkill.Burst => _hall.Rank(24) * 2,
        EBossSkill.Treatment => _hall.Value(20, 1, 1.5f, 2),
        EBossSkill.Grenade or EBossSkill.Suppression or EBossSkill.Spores or EBossSkill.Rally or EBossSkill.Adaptation =>
            _hall.Value(18, 1, 1.5f, 2, .2f),
        _ => 0
    };

    private void HealWithOverflow(float amount, float duration, SStudyTag study)
    {
        CUnitHealth hp = _owner.Health;
        ResearchBarrier(6, Mathf.Max(0, amount * HealingFactor - hp.MaximumHealth + hp.CurrentHealth), duration, study);
        hp.Heal(amount, study);
    }

    internal float HealingFactor
    {
        get
        {
            float bonus = _hall?.Value(2,12,18,24,2) ?? 0;
            CRecruitmentBuilding doctor = _hall != null && _hall.Kind == EBossSkill.Treatment ? _hall : Aura(EBossSkill.Treatment);

            if (doctor != null && doctor.Rank(29) > 0 && HealthPercent(_owner) < 50)
            {
                bonus += 20;
            }

            if (Commander is CRecruitmentBuilding escort && escort.Kind == EBossSkill.Escort && escort.Rank(29) > 0 &&
                GuardedBy(_owner.Leader) && Distance(_owner.transform.position,_owner.Leader) <= 36)
            {
                bonus += 20;
            }
            bonus += Aura(EBossSkill.Rally)?.Value(23,8,14,20) ?? 0;
            return 1 + bonus * .01f;
        }
    }

    internal void RefreshStudies(bool bought)
    {
        float health = _owner.Health.CurrentHealth;
        _dirty = uint.MaxValue;
        _owner.RefreshStats((1u << (int)EStatType.Count) - 1);

        if (bought)
        {
            _owner.Health.KeepHealth(health);

            foreach (CUnitManager unit in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
            {
                if (unit == _owner || !unit.IsAlive)
                {
                    continue;
                }

                if (unit.Leader == _owner)
                {
                    unit.Stats.RefreshStudies(false);
                    continue;
                }

                foreach (CEffect effect in unit.Stats._effects)
                {
                    if (effect.Source == _owner)
                    {
                        unit.Stats.RefreshStudies(false);
                        break;
                    }
                }
            }
        }
    }

    private bool StudyCombat()
    {
        if (_owner.Combat.Target != null || Time.time - _front.Last < 3)
        {
            return true;
        }

        foreach (CUnitManager ally in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
        {
            if (ally.IsAlive && ally.TeamId == _owner.TeamId && ally.Combat.Target != null &&
                Distance(_owner.transform.position, ally) <= Mathf.Pow(5 + StudyRadius, 2))
            {
                return true;
            }
        }

        return false;
    }

    private void StudyModifiers(EStatType stat, ref float flat, ref float percent)
    {
        if (_hall != null && _front != null)
        {
            switch (stat)
            {
                case EStatType.MaximumHealth:
                    flat += _hall.Value(0, 35, 75, 120, 12) + 10 * _hall.Rank(15) + 5 * Mathf.Max(0, _hall.Rank(5) - 3);
                    break;
                case EStatType.Armor: flat += _hall.Value(3, 2, 4, 6, 1); break;
                case EStatType.MoveSpeed:
                    percent += _front.Focus > Time.time ? 25 : 0;
                    percent += _hall.Kind == EBossSkill.Grenade ? _hall.Value(21, 5, 8, 11) : 0;
                    break;
                case EStatType.AttackSpeed: percent += _front.Counter > Time.time ? 25 : 0; break;
                case EStatType.AttackPower: percent += _hall.Kind == EBossSkill.Survival ? _hall.Value(18, 8, 13, 18) : 0; break;
            }
        }

        foreach (CEffect effect in _effects)
        {
            if (!effect.Active || effect.Source == null || (effect.PromotionHall ?? effect.Source.Stats._hall) is not CRecruitmentBuilding h || h.BossDefinition == null)
            {
                continue;
            }

            if (effect.Data.Target == EEffectTarget.AlliedAura)
            {
                switch (h.Kind, stat)
                {
                    case (EBossSkill.Burst, EStatType.AttackRange): flat += Shotgun ? h.Value(19,.7f,1,1.3f) : h.Value(19,.4f,.6f,.8f); break;
                    case (EBossSkill.Burst, EStatType.AreaRadius): percent += h.Value(21,5,10,15); break;
                    case (EBossSkill.Spores, EStatType.StatusDamage): flat += h.Value(18,3,5,7) + h.Value(19,2,4,6); break;
                    case (EBossSkill.Adaptation, EStatType.AttackSpeed): percent += (h.Graduate ? 25 : 0) + h.Rank(31) * (8 + h.Completed / 6 * 2); break;
                    case (EBossSkill.Adaptation, EStatType.Armor): flat += h.Graduate ? 5 : 0; break;
                    case (EBossSkill.Grenade, EStatType.AttackSpeed): percent += h.Value(18, 5, 8, 11); break;
                    case (EBossSkill.Grenade or EBossSkill.Suppression, EStatType.AttackPower): percent += h.Value(19, 5, 8, 11); break;
                    case (EBossSkill.Grenade, EStatType.Armor): percent += h.Value(20, 4, 8, 12); flat += h.Rank(20); break;
                    case (EBossSkill.Grenade, EStatType.MoveSpeed): percent += h.Value(21, 5, 8, 11); break;
                    case (EBossSkill.Grenade, EStatType.ReloadSpeed): percent += h.Rank(22) * 25; break;
                    case (EBossSkill.Grenade, EStatType.MaximumHealth): percent += h.Value(23, 5, 9, 13); break;
                    case (EBossSkill.Rally or EBossSkill.Adaptation, EStatType.MaximumHealth):
                        flat += h.Value(18, 5, 10, 15, 2);

                        if (h.Kind == EBossSkill.Adaptation)
                        {
                            percent += h.Value(20, 5, 9, 13, 1);
                            flat += h.Rank(22) * h.Completed;
                        }

                        break;
                    case (EBossSkill.Rally, EStatType.Armor): flat += h.Value(19, 2, 3, 4); break;
                    case (EBossSkill.Suppression, EStatType.ReloadSpeed): percent += h.Value(20, 10, 20, 30); break;
                    
                    case (EBossSkill.Treatment, EStatType.MaximumHealth): percent += h.Value(21, 5, 10, 15); break;
                    case (EBossSkill.Adaptation, EStatType.AttackPower): flat += Mathf.Max(h.Rank(38)-3,0); percent += h.Value(19, 5, 8, 11, 1); break;
                }
            }
            else if (effect.Data == h.BossDefinition.BossSkill.Effect)
            {
                switch (h.Kind, stat)
                {
                    case (EBossSkill.Rally, EStatType.Armor): flat += h.Value(37, 2, 4, 6); break;
                    case (EBossSkill.Escort, EStatType.Armor): flat += h.Value(38, 2, 3, 4); break;
                    case (EBossSkill.Escort, EStatType.AttackPower): percent += h.Value(37, 8, 13, 18); flat += h.Value(21,2,4,6); break;
                    case (EBossSkill.Escort, EStatType.MaximumHealth): percent += h.Value(41,10,15,20); flat += h.Value(20,5,10,15) + 5*h.Rank(51); break;
                    case (EBossSkill.Escort, EStatType.ArmorPenetration): flat += h.Rank(39); break;
                    case (EBossSkill.Adaptation, EStatType.AttackSpeed):
                        if (effect.Source == _owner)
                        {
                            percent += 10 * h.Rank(24) + (effect.Stacks >= 3 ? 15 * h.Rank(40) : 0);
                        }

                        break;
                    case (EBossSkill.Adaptation, EStatType.Armor): flat += h.Rank(50) * (effect.Stacks >= 5 ? 6 : effect.Stacks >= 3 ? 3 : 0); break;
                    case (EBossSkill.Adaptation, EStatType.MaximumHealth): flat += effect.Stacks >= 3 ? h.Rank(52) * 5 : 0; break;
                    case (EBossSkill.Adaptation, EStatType.AttackPower): percent += h.Value(37, 1, 2, 3, .25f) * effect.Stacks; break;
                }
            }
        }
    }

    internal bool HasBarrier
    {
        get
        {
            float now = Time.time;

            if ((_prevent > 0 && _preventEnd > now) || (_barrier > 0 && _barrierEnd > now) ||
                (_last > 0 && _lastEnd > now))
            {
                return true;
            }

            if (_studyShields != null)
            {
                for (int i = 0; i < _studyShields.Length; i++)
                {
                    if (_studyShields[i] > 0 && _studyExpiry[i] > now)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }


    internal void ResearchBarrier(int slot, float amount, float seconds, SStudyTag study)
    {
        if (amount <= 0)
        {
            return;
        }

        _studyShields ??= new float[13];
        _studyExpiry ??= new float[13];
        _studyShields[slot] = amount;

        if (CGameplayStats.Active != null)
        {
            _shieldTags ??= new SStudyTag[_studyShields.Length];
            _shieldTags[slot] = study;
            CGameplayStats.Active.StudyShield(study, amount, false);
        }

        _studyExpiry[slot] = Time.time + seconds;
        CCombatParticles.Barrier(_owner);
    }

    internal void StudyJoined(CUnitManager ally)
    {
        if (_hall == null)
        {
            return;
        }

        OnStudyArrival(ally);
        if (_hall.Rank(6) > 0 && Time.time >= _front.NextCover)
        {
            _front.Cover = Time.time + 4;
            _front.NextCover = Time.time + 8;
        }

        if (_hall.Kind == EBossSkill.Adaptation && _hall.Rank(29) > 0)
        {
            ally.Stats.ResearchBarrier(5, 50 + _hall.Rank(34) * 5, 8, Tag(29));
        }

        if (_hall.Kind == EBossSkill.Escort && _hall.Rank(43) > 0)
        {
            _readyAt -= 3;
        }

        if (_hall.Kind == EBossSkill.Treatment && _hall.Rank(22) > 0)
        {
            ally.Stats.ResearchBarrier(5, 30 + _hall.Rank(25) * 20, 4, Tag(22));
        }

        if (_hall.Kind == EBossSkill.Rally)
        {
            ally.Stats.ResearchBarrier(5, _hall.Value(20, 25, 40, 55), 8, Tag(20));
        }
    }

    internal float StudyHit(float damage, CUnitManager source)
    {
        damage = TeamHit(damage, source);

        if (_hall == null || _front == null)
        {
            return damage;
        }

        CFront f = _front;
        float now = Time.time;
        bool ranged = source != null && source.Definition.Weapon.Type == EUnitWeaponType.Firearm;

        if (ranged)
        {
            float before = damage;
            damage *= (1 - _hall.Value(1, 8, 12, 16) * .01f) * Mathf.Pow(.98f, Mathf.Max(0, _hall.Rank(1) - 3));
            CGameplayStats.Active?.StudyReduced(Tag(1), before - damage);
        }

        if (_hall.Rank(9) > 0 && now - f.Moving >= 3 && source != null)
        {
            float before = damage;
            damage *= ranged ? .9f : .65f;
            CGameplayStats.Active?.StudyReduced(Tag(9), before - damage);
        }

        if (_hall.Rank(4) > 0 && source != null && now >= f.NextFocus)
        {
            int index = 0;

            for (int i = 0; i < 3; i++)
            {
                if (f.Sources[i] == source)
                {
                    index = i;
                    break;
                }

                if (f.Sources[i] == null || f.Hit[i] < f.Hit[index])
                {
                    index = i;
                }
            }

            f.Sources[index] = source;
            f.Hit[index] = now;

            if (f.Sources[0] != null && f.Sources[1] != null && f.Sources[2] != null &&
                now - Mathf.Min(f.Hit[0], Mathf.Min(f.Hit[1], f.Hit[2])) <= 3)
            {
                f.Focus = now + 4;
                f.NextFocus = now + 15;
                RefreshStudies(false);
            }
        }

        if (CGameplayStats.Active != null)
        {
            float remaining = damage;
            if (f.Focus > now)
            {
                CGameplayStats.Active.StudyReduced(Tag(4), remaining * .2f);
                remaining *= .8f;
            }
            if (f.Cover > now)
            {
                CGameplayStats.Active.StudyReduced(Tag(6), remaining * .25f);
                remaining *= .75f;
            }
            if (f.Fort)
            {
                CGameplayStats.Active.StudyReduced(Tag(17), remaining * .35f);
            }
        }

        damage *= (f.Focus > now ? .8f : 1) * (f.Cover > now ? .75f : 1) * (f.Fort ? .65f : 1);

        if (damage > 0 && _hall.Rank(7) > 0 && now >= f.Absorb)
        {
            f.Absorb = now + 8;
            ResearchBarrier(0, 35 - damage, 3, Tag(7));
            CGameplayStats.Active?.StudyReduced(Tag(7), Mathf.Min(35, damage));
            damage = Mathf.Max(0, damage - 35);

            if (_hall.Rank(10) > 0)
            {
                f.Counter = now + 4;
                RefreshStudies(false);
            }
        }

        return damage;
    }

    internal float StudyGuard(float damage, float hp)
    {
        if (_studyShields != null)
        {
            for (int i = 0; i < _studyShields.Length && damage > 0; i++)
            {
                if (_studyExpiry[i] > Time.time)
                {
                    float used = Mathf.Min(damage, _studyShields[i]);
                    _studyShields[i] -= used;
                    damage -= used;
                    CGameplayStats.Active?.StudyShield(_shieldTags?[i] ?? default, used, true);
                }
            }
        }

        if (_hall != null && _hall.Rank(13) > 0 && damage >= hp)
        {
            if (Time.time >= _front.StandReady)
            {
                _front.LastStand = Time.time + 3;
                _front.StandReady = Time.time + 60;
                CGameplayStats.Active?.StudySaved(Tag(13));
            }

            if (_front.LastStand > Time.time)
            {
                return Mathf.Max(0, hp - 1);
            }
        }

        return damage;
    }

    internal void StudyWounded()
    {
        _team.Hit = Time.time;
        TeamWounded();
        if (_hall == null)
        {
            return;
        }

        _front.Last = Time.time;
        _front.Resting = false;
        CUnitHealth hp = _owner.Health;
        bool expert = _hall.Rank(12) > 0;

        if (_hall.Rank(5) > 0 && Time.time >= _front.Emergency && hp.CurrentHealth <= hp.MaximumHealth * (expert ? .4f : .3f))
        {
            _front.Emergency = Time.time + (expert ? 18 : 25);
            hp.Heal(_hall.Value(5, 40, 65, 85, 5), Tag(5));
            ResearchBarrier(1, _hall.Rank(16) * 10, 8, Tag(16));

            if (_hall.Rank(11) > 0)
            {
                _front.Absorb = 0;
            }
        }
    }

    internal void StudyTick(float dt)
    {
        CFront f = _front;

        if (_hall == null || f == null || dt <= 0)
        {
            return;
        }

        float now = Time.time;
        TeamPulse(now);
        CUnitHealth hp = _owner.Health;

        if (_owner.Movement.IsMoving)
        {
            f.Moving = now;
        }

        if (f.Counter > 0 && f.Counter <= now || f.Focus > 0 && f.Focus <= now)
        {
            f.Counter = f.Counter <= now ? 0 : f.Counter;
            f.Focus = f.Focus <= now ? 0 : f.Focus;
            RefreshStudies(false);
        }

        if (f.LastStand > 0 && now >= f.LastStand)
        {
            f.LastStand = 0;
            ResearchBarrier(2, 80, 5, Tag(13));
            hp.Heal(_hall.Rank(15) * 10, Tag(15));
        }

        if (_hall.Rank(8) > 0 && !f.Resting && now - f.Last >= 3)
        {
            f.Resting = true;

            if (now >= f.Rest)
            {
                f.Rest = now + 15;
                ResearchBarrier(3, 50, 15, Tag(8));
            }
        }

        if (_hall.Rank(14) > 0 && (_owner.Combat.Target != null || now - f.Last < 3))
        {
            f.Battle += dt;
            hp.Heal((6 + _hall.Rank(16)) * dt / HealingFactor, Tag(14));

            if (f.Battle >= 5)
            {
                f.Battle -= 5;
                hp.Heal(30, Tag(14));
            }
        }
        else
        {
            f.Battle = 0;
        }

        if (_hall.Rank(17) > 0)
        {
            f.Fort = false;

            if (_village.InShrine(_owner.transform.position))
            {
                int count = 0;

                foreach (CUnitManager enemy in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
                {
                    if (enemy.IsAlive && enemy.TeamId != _owner.TeamId && Distance(_owner.transform.position, enemy) <= 36 &&
                        _village.InShrine(enemy.transform.position) && ++count >= 5)
                    {
                        f.Fort = true;
                        hp.Heal(12 * dt / HealingFactor, Tag(17));
                        break;
                    }
                }
            }
        }
    }

    internal bool RestStudy => _front?.Resting == true;
}
