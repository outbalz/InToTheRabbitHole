using UnityEngine;
using R = ELeaderReward;

public sealed partial class CUnitStats
{
    internal void StudyReload()
    {
        _team.Refilled = true;
    }

    internal float StudyShot(CUnitManager target, bool primary, ref float penetration, ref float extra)
    {
        if (_owner.Role == EUnitNavigationRole.Enemy)
        {
            return 1;
        }

        float now = Time.time;
        float boost = _flow > now ? 1.3f : 1;
        if (primary && _team.CoverEnd > now && _team.Pending > 0)
        {
            _team.Pending--;
            _owner.Health.Heal(6, _coverTag);
        }
        CRecruitmentBuilding h = Commander;
        CUnitStats victim = target.Stats;
        if (primary && _shots > 0 && --_shots == 0)
        {
            Bonus(R.Fourth,EStatType.AttackSpeed,30,.01f);
        }
        if (primary && _training.Opening > 0)
        {
            _training.Opening--;
            extra += 30;
        }

        if (victim.Milestone)
        {
            if (++_training.Hits % 4 == 0)
            {
                victim.MarkReward(_owner);
            }

            if (_training.Hits % 10 == 0)
            {
                ExtendInspire();
            }
        }

        if (h != null && h.Kind == EBossSkill.Burst)
        {
            boost += .01f * (Shotgun ? h.Value(18,8,12,16) : h.Value(18,5,8,11));

            if (now - victim._lastAttack <= 2 && h.Rank(25) > 0)
            {
                boost += Shotgun ? .2f : .1f;
            }

            if (h.Rank(29) > 0)
            {
                penetration += 5;
                boost += victim.ActiveStatuses() != EStatus.None ? .1f : 0;
            }

            if (h.Rank(31) > 0 && Aura(EBossSkill.Burst) == h)
            {
                CUnitManager other = victim._team.Partner;

                if (other != null && other != _owner && other.SpawnVersion == victim._team.PartnerVersion &&
                    other.Leader == _owner.Leader && victim._team.Cross >= now)
                {
                    _team.Burst = other.Stats._team.Burst = now + 3;
                }

                victim._team.Partner = _owner;
                victim._team.PartnerVersion = _owner.SpawnVersion;
                victim._team.Cross = now + 1;
                boost += _team.Burst > now ? .15f + .02f * h.Rank(33) : 0;
            }
        }

        if (Aura(EBossSkill.Suppression) is CRecruitmentBuilding lazy)
        {
            penetration += lazy.Rank(21);
            extra += lazy.Value(21,2,3,4);

            if (primary && _team.Refilled)
            {
                extra += lazy.Value(18,5,8,12);
                boost += .3f * lazy.Rank(22);
            }

            if (primary && _team.Prone && lazy.Rank(28) > 0 && ++_team.Counter % 4 == 0)
            {
                bool mass = lazy.Rank(31) > 0 && lazy.LiveBoss != null && lazy.LiveBoss.Stats._team.Group >= 3;
                extra += (mass ? 45 : 25) + 3 * lazy.Rank(33);
                penetration += mass ? 8 : 0;
                if (lazy.Rank(29) > 0)
                {
                    float closest = 17;
                    CUnitManager friend = null;
                    foreach (CUnitManager other in Nearby(4))
                    {
                        float d = Distance(_owner.transform.position,other);
                        if (d < closest)
                        {
                            closest = d;
                            friend = other;
                        }
                    }
                    friend?.Stats.Bonus(R.Rest,EStatType.AttackSpeed,20,3);
                }
            }

            if (primary && _team.Extra > 0)
            {
                _team.Extra--;
                extra += 18 + lazy.Rank(34)*2;
            }
        }

        if (primary)
        {
            _team.Refilled = false;
        }

        if (Aura(EBossSkill.Adaptation) is CRecruitmentBuilding teacher)
        {
            extra += teacher.Value(21,2,3,4,.5f);
            penetration += teacher.Value(21,1,2,3,.5f);

            if (teacher.Rank(27) > 0 && Find(teacher.BossDefinition.BossSkill.Effect,teacher.LiveBoss)?.Stacks >= 3)
            {
                extra += 12 + teacher.Rank(33)*2;
            }
        }

        if (primary && _team.Warm > 0)
        {
            extra += _team.Warm;
            _team.Warm = 0;
        }

        if (now - victim._contact < .45f && Valid(victim._training.Teacher) &&
            victim._training.Teacher.SpawnVersion == victim._training.LastVersion && victim._training.Teacher.Stats._hall is CRecruitmentBuilding host)
        {
            Symbiosis(host);
        }

        if (Aura(EBossSkill.Spores) is CRecruitmentBuilding scientist)
        {
            ulong statuses = (ulong)victim.ActiveStatuses();

            if (statuses != 0 && scientist.Rank(25)>0)
            {
                int remaining = 3;
                foreach (CUnitManager adjacent in victim.Nearby(3))
                {
                    adjacent.Stats._team.Weak = now + 3;
                    if (--remaining==0)
                    {
                        break;
                    }
                }
            }
            if (statuses != 0 || victim._team.Weak > now)
            {
                if (statuses == 0)
                {
                    boost += Get(EStatType.StatusDamage)*.01f;
                }

                if (victim._team.Weak > now)
                {
                    penetration += scientist.Rank(21);
                    extra += scientist.Value(21,2,3,4);
                }

                if ((statuses & (statuses - 1)) != 0 && scientist.Rank(35) > 0)
                {
                    boost += .12f;
                    extra += 4*scientist.Rank(33);
                    if (scientist.Rank(31)>0)
                    {
                        victim._training.Combo = now+3;
                    }
                }

                if (statuses != 0 && scientist.Rank(24)>0 && victim._team.Exposure>0 && now - victim._team.Exposure >= 1)
                {
                    boost += .06f;
                    if (!victim._training.Aid)
                    {
                        extra += 35*scientist.Rank(27);
                        victim._training.Aid = true;
                    }
                }
                if (HealthPercent(target)<=50 && scientist.Rank(28)>0)
                {
                    boost += victim.Milestone ? .075f : .15f;
                }
                if (primary && ++_team.Hits % 3 == 0 && scientist.Rank(23) > 0)
                {
                    float healing = scientist.Value(23,14,22,30);
                    if (scientist.Rank(29)>0)
                    {
                        HealWithOverflow(healing,5, Tag(scientist, 23));
                    }
                    else
                    {
                        _owner.Health.Heal(healing, Tag(scientist, 23));
                    }
                    LabHeal(scientist);
                }
            }
        }

        if (h != null && h.Kind == EBossSkill.Escort && GuardedBy(_owner.Leader))
        {
            extra += h.Value(39,2,3,4);
        }

        CRecruitmentBuilding source = _hall ?? h;

        if (source != null && _team.Volunteer > now)
        {
            if (source.Kind == EBossSkill.Escort && source.Rank(27) > 0)
            {
                penetration += 4;
                extra += 4;
            }

            if (source.Kind == EBossSkill.Grenade && source.Rank(27) > 0)
            {
                penetration += 3;
                extra += 3;
            }

            if (primary && _team.Ready && source.Kind == EBossSkill.Grenade)
            {
                _team.Ready = false;
                boost += .45f;
                extra += 3 * source.Rank(33);
            }
        }

        if (_hall == null)
        {
            return boost;
        }

        switch (_hall.Kind)
        {
            case EBossSkill.Escort:
                if (_team.Guards >= 4 && _hall.Rank(31) > 0)
                {
                    extra += 20 + 2 * _hall.Rank(33);
                }

                break;
            case EBossSkill.Survival:
                boost += _training.Until > now ? .4f : 0;
                if (primary && _team.Alone && _hall.Rank(24) > 0 && ++_team.Salvo % 8 is 6 or 7 or 0)
                {
                    boost += .4f;
                    penetration += 5 * _hall.Rank(27);
                    extra += 10 * _hall.Rank(27);
                }

                if (_hall.Rank(46) > 0 && Find(_hall.BossDefinition.BossSkill.Effect,_owner) != null)
                {
                    penetration += 5;
                    extra += 7;
                }

                break;
            case EBossSkill.Burst:
                if (primary && now >= _team.NextShot && _hall.Rank(23) > 0)
                {
                    _team.NextShot = now + 8;
                    boost += .01f * (_hall.Value(23,30,45,60) + _hall.Rank(34)*5);

                    if (_hall.Rank(32)>0)
                    {
                        int left = 2;
                        foreach (CUnitManager enemy in victim.Nearby(3))
                        {
                            Deal(enemy,Get(EStatType.AttackPower)*(.6f+.05f*_hall.Rank(34)),1, Tag(32));
                            if (--left==0)
                            {
                                break;
                            }
                        }
                    }
                    if (!victim.Milestone)
                    {
                        victim.Bonus(R.Fourth,EStatType.MoveSpeed,-35 * _hall.Rank(27),2);
                        victim.Bonus(R.Finish,EStatType.Armor,-5 * _hall.Rank(30),4);
                        victim.Bonus(R.Push,EStatType.Stun,_hall.Rank(26),.8f);
                    }
                }

                break;
            case EBossSkill.Spores:
                if (_hall.Rank(20) > 0)
                {
                    victim._team.Weak = now + _hall.Value(20,2,3,4);
                }

                break;
        }

        return boost;
    }

    private float TeamHit(float damage, CUnitManager attacker)
    {
        if (_owner.Role == EUnitNavigationRole.Enemy)
        {
            return damage;
        }

        float now = Time.time;
        CRecruitmentBuilding h = Commander;

        if (_team.Prone && _owner.Role == EUnitNavigationRole.Support && !_owner.IsMedic &&
            attacker != null && attacker.TeamId != _owner.TeamId && attacker.Definition.Weapon.UsesMagazine &&
            Aura(EBossSkill.Suppression) is CRecruitmentBuilding lazy && lazy.Rank(24) > 0)
        {
            float before = damage;
            damage *= .70f;
            CGameplayStats.Active?.StudyReduced(Tag(lazy, 24), before - damage);
        }

        if (h != null && h.Kind == EBossSkill.Survival)
        {
            float before = damage;
            damage *= 1 - h.Value(23,5,8,11)*.01f;
            CGameplayStats.Active?.StudyReduced(Tag(h, 23), before - damage);
        }

        if (h != null && h.Kind == EBossSkill.Escort && GuardedBy(_owner.Leader) && h.Rank(44) > 0)
        {
            float before = damage;
            damage *= Distance(_owner.transform.position,_owner.Leader) <= 25 ? .85f : .9f;
            CGameplayStats.Active?.StudyReduced(Tag(h, 44), before - damage);
        }

        if (_hall != null && _hall.Kind == EBossSkill.Survival && _team.Alone && _hall.Rank(22) > 0)
        {
            float before = damage;
            damage *= .9f;
            CGameplayStats.Active?.StudyReduced(Tag(22), before - damage);
        }

        if (Aura(EBossSkill.Rally) is CRecruitmentBuilding shield)
        {
            if (shield.Rank(35) > 0 && shield.LiveBoss != null && _owner.Leader == shield.LiveBoss &&
                now - shield.LiveBoss.Stats._front.Moving >= 3 && attacker != null && attacker.Definition.Weapon.UsesMagazine &&
                Distance(_owner.transform.position,shield.LiveBoss) <= 12.25f)
            {
                int near = 0;
                foreach (CUnitManager ally in shield.LiveBoss.Stats._studyAllies)
                {
                    if (Valid(ally) && ally.Leader == shield.LiveBoss && Distance(shield.LiveBoss.transform.position,ally)<=12.25f && ++near >= 6)
                    {
                        float before = damage;
                        damage *= .65f;
                        CGameplayStats.Active?.StudyReduced(Tag(shield, 35), before - damage);
                        break;
                    }
                }
            }
            if (_team.Grouped && shield.Rank(27) > 0 && attacker != null && attacker.Definition.Weapon.UsesMagazine)
            {
                float before = damage;
                damage *= .88f;
                CGameplayStats.Active?.StudyReduced(Tag(shield, 27), before - damage);
            }

            if (_team.Hit > 0 && now - _team.Hit <= 1 && now >= _team.NextHit && shield.Rank(21) > 0)
            {
                float before = damage;
                damage = Mathf.Max(0,damage - shield.Value(21,8,14,20));
                CGameplayStats.Active?.StudyReduced(Tag(shield, 21), before - damage);
                _team.NextHit = now + 3;
            }

            if (_team.Bandage > now && shield.Rank(30) > 0)
            {
                float before = damage;
                damage *= .8f;
                CGameplayStats.Active?.StudyReduced(Tag(shield, 30), before - damage);
            }

            if (_team.ShieldHits > 0 && _rallyEnd > now)
            {
                _team.ShieldHits--;
                float before = damage;
                damage = Mathf.Max(0,damage - shield.Value(41,8,14,20));
                CGameplayStats.Active?.StudyReduced(Tag(shield, 41), before - damage);
            }
        }

        if (_team.Rest && _team.RestUntil <= now && Aura(EBossSkill.Treatment) is CRecruitmentBuilding doctor && doctor.Rank(30) > 0)
        {
            _team.Rest = false;
            _team.RestUntil = now + 3;
            float before = damage;
            damage = Mathf.Max(0,damage - 25);
            CGameplayStats.Active?.StudyReduced(Tag(doctor, 30), before - damage);
        }

        return damage;
    }

    private void TeamWounded()
    {
        if (_owner.Role == EUnitNavigationRole.Enemy)
        {
            return;
        }

        float hp = HealthPercent(_owner);
        float now = Time.time;
        CRecruitmentBuilding h = Commander;

        if (h != null && h.Kind == EBossSkill.Survival && hp <= 30 && h.Rank(32) > 0 && _team.Critical <= now)
        {
            _team.Critical = now + 20;
            _owner.Health.Heal(50+5*h.Rank(34), Tag(h, 32));
            ResearchBarrier(10,40+6*h.Rank(34),6, Tag(h, 32));
        }

        if (h != null && h.Kind == EBossSkill.Escort && hp < 50 && h.Rank(23) > 0 && GuardedBy(_owner.Leader) && now >= _team.Critical)
        {
            _team.Critical = now + 8;
            ResearchBarrier(10,h.Value(23,25,40,55),8, Tag(h, 23));
        }

        if (hp <= 50 && _rallyEnd > now && Valid(_protector) && _protector.SpawnVersion == _protectorVersion &&
            _protector.Stats._hall?.Rank(40)>0 && !_protector.Stats._training.Reported)
        {
            _protector.Stats._training.Reported = true;
            _owner.Health.Heal(50, Tag(_protector.Stats._hall, 40));
        }
        if (hp <= 50 && _team.Overload > now)
        {
            _team.Overload = 0;
            _owner.Health.Heal(35, _overloadTag);
        }

        if (Aura(EBossSkill.Rally) is CRecruitmentBuilding rally)
        {
            if (hp <= 40 && rally.Rank(22) > 0 && now >= _team.FirstAid)
            {
                _team.FirstAid = now + 20;
                _owner.Health.Heal(30, Tag(rally, 22));

                if (rally.Rank(32) > 0)
                {
                    ResearchBarrier(11,55 + rally.Rank(34)*5,5, Tag(rally, 32));
                }
            }

            if (hp <= 50 && rally.Rank(26) > 0 && now >= _team.Bandage)
            {
                _team.Bandage = now + 4;
                _bandageTag = Tag(rally, 26);
                _team.NextBandage = now + 1;
            }
        }
    }

    private void SupportStudy(CUnitManager unit, SOBossSkill skill)
    {
        if (_hall == null)
        {
            return;
        }

        CUnitStats ally = unit.Stats;

        switch (skill.Kind)
        {
            case EBossSkill.Treatment:
                ally._team.Revival = Time.time + 9;
                ally._team.Protector = _owner;
                ally._team.Version = _owner.SpawnVersion;
                ally.Bonus(R.FirstAid,EStatType.Armor,_hall.Value(38,2,3,4),4);
                ally._overloadTag = Tag(46);
                ally._team.Overload = _hall.Rank(46) > 0 ? Time.time + 6 : 0;
                break;
            case EBossSkill.Survival:
                if (_hall.Rank(53)>0 && _team.Alone)
                {
                    bool solo = true;
                    foreach (CUnitManager other in Nearby(8))
                    {
                        if (other.Leader == _owner)
                        {
                            solo = false;
                            break;
                        }
                    }
                    if (solo)
                    {
                        ResearchBarrier(11,100,6, Tag(53));
                        _training.Until = Time.time + 6;
                    }
                }
                _training.Marks = 0;
                _team.RallyStart = Time.time;
                _team.Chain = 0;
                ally.Bonus(R.Solo,EStatType.DamageReduction,35*_hall.Rank(45),2);

                foreach (CUnitManager member in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
                {
                    if (Valid(member) && member.Leader == _owner && Distance(_owner.transform.position,member) <= (_hall.Rank(48)>0 ? 64 : 36))
                    {
                        member.Stats.Bonus(R.Last,EStatType.Armor,_hall.Value(38,3,4,5),5);
                        member.Stats.ResearchBarrier(10,25*_hall.Rank(48) + _hall.Rank(50)*(40 + _hall.Rank(52)*5),8, Combined("생존본능 부대 보호"));
                    }
                }

                break;
            case EBossSkill.Rally:
                _training.Reported = false;
                ally._team.ShieldHits = _hall.Rank(41)>0 ? 2 : 0;
                break;
            case EBossSkill.Adaptation:
                CEffect active = ally.Find(skill.Effect,_owner);

                if (_training.Warmup)
                {
                    ally._team.Warm = (40 + 4*_hall.Rank(51)) * _hall.Rank(49);
                }
                if (active != null && active.Stacks >= 3)
                {
                    if (!active.CatchUp)
                    {
                        ally.ResearchBarrier(8,45*_hall.Rank(47),6, Tag(47));
                    }

                    if (_hall.Rank(48)>0)
                    {
                        unit.Health.Heal((active.Stacks>=5 ? 20 : 10)+3*_hall.Rank(52), Tag(48));
                    }
                }

                break;
        }
    }
}
