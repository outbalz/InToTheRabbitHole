using UnityEngine;
using System.Collections.Generic;

public sealed partial class CUnitStats
{
    private struct SStudyState
    {
        internal float Hit, RestUntil, FirstAid, Bandage, TimedHeal, Exposure, Shelter, Critical, Revival;
        internal float Mobility, NextShot, Weak, Burst, Cross, Volunteer, CoverEnd, BattleStart, NextTeam;
        internal float Overload, RallyStart, NextBandage, LastStep, NextGuard, NextHit, NextCombo;
        internal int Counter, Extra, Survivors, Guards, Group, Salvo, Pending, Hits, Warm, Chain, ShieldHits;
        internal bool FirstLesson, HoldingLine, Engaged, Refilled, Prone, Grouped, Ready, Rest, Alone, Holding;
        internal CUnitManager Protector, Partner, Newcomer;
        internal int Version, PartnerVersion;
    }

    private SStudyState _team;
    private readonly List<CUnitManager> _studyAllies = new();
    private bool Shotgun => _owner.Definition.Weapon.AreaRadius > 0;
    private bool Engaged => Time.time - _lastAttack < 3 || _team.Hit > 0 && Time.time - _team.Hit < 3;
    private CRecruitmentBuilding Commander => _owner.Leader != null ? _owner.Leader.Stats._hall : null;
    private bool GuardedBy(CUnitManager leader) => leader != null && leader.Definition.BossSkill?.Kind == EBossSkill.Escort &&
        Find(leader.Definition.BossSkill.Effect, _owner) != null;

    private CRecruitmentBuilding Aura(EBossSkill kind)
    {
        foreach (CEffect e in _effects)
        {
            if (e.Active && e.Data.Target == EEffectTarget.AlliedAura && e.Source != null &&
                e.Source.Stats._hall is CRecruitmentBuilding hall && hall.BossDefinition?.BossSkill?.Kind == kind)
            {
                return hall;
            }
        }

        return null;
    }

    private bool HoldingLine()
    {
        CUnitManager leader = _owner.Leader;
        if (leader == null || leader.Definition.BossSkill?.Kind != EBossSkill.Suppression ||
            !leader.Navigation.HoldingGround || leader.Movement.IsMoving || !leader.IsAlive)
        {
            return false;
        }

        CUnitStats chief = leader.Stats;
        return chief._front != null && chief._hall != null && chief._hall.Rank(35) > 0 &&
            Time.time - Mathf.Max(leader.Navigation.HoldStarted, chief._front.Moving) >= 4 &&
            chief.InPassiveRange(_owner);
    }

    private bool InPassiveRange(CUnitManager target)
    {
        foreach (SOUnitEffect effect in _owner.Definition.PassiveEffects)
        {
            if (effect != null && effect.Target == EEffectTarget.AlliedAura)
            {
                float radius = effect.Radius + StudyRadius;
                if (Distance(_owner.transform.position, target) <= radius * radius)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void TeamModifiers(EStatType stat, ref float flat, ref float percent)
    {
        if (_owner.Role == EUnitNavigationRole.Enemy)
        {
            return;
        }

        if (_team.HoldingLine)
        {
            if (stat == EStatType.AttackSpeed)
            {
                percent += 20;
            }
            else if (stat == EStatType.ArmorPenetration)
            {
                flat += 6;
            }
        }

        CRecruitmentBuilding h = Commander;

        if (h != null)
        {
            switch (h.Kind, stat)
            {
                case (EBossSkill.Treatment, EStatType.MaximumHealth): flat += h.Value(19,15,25,35); break;
                case (EBossSkill.Burst, EStatType.ReloadSpeed): percent += h.Rank(22) * (Shotgun ? 17.647f : 8.696f); break;
                case (EBossSkill.Burst, EStatType.MagazineSize):
                    flat += Shotgun ? h.Rank(28)*2 : 0;
                    percent += Shotgun ? 0 : h.Rank(28)*20;
                    break;
                case (EBossSkill.Survival, EStatType.Armor):
                    flat += h.Rank(26) * (_owner.Leader.Stats._team.Survivors * 2 <= _owner.Leader.SupportCapacity ? 5 : 2);
                    break;
                case (EBossSkill.Survival, EStatType.AttackPower):
                    percent += h.Rank(26) * 40 * Mathf.Clamp01(1 - _owner.Leader.Stats._team.Survivors / (float)Mathf.Max(1,_owner.Leader.SupportCapacity));
                    break;
            }
        }

        if (_hall != null)
        {
            if (_hall.Kind == EBossSkill.Adaptation)
            {
                if (stat == EStatType.MaximumHealth)
                {
                    flat += _hall.Completed * _hall.Rank(22);
                }

                if (stat == EStatType.AttackSpeed)
                {
                    percent += Mathf.Min(8, _team.Group) * 3 * _hall.Rank(28);
                }
            }

            if (_hall.Kind == EBossSkill.Survival && _team.Alone)
            {
                switch (stat)
                {
                    case EStatType.AttackRange: flat += _hall.Value(19,.8f,1.2f,1.6f) + 1.2f * _hall.Rank(29); break;
                    case EStatType.AttackPower:
                        flat += 2 * _hall.Rank(33);
                        percent += (_team.Holding ? _hall.Value(21,30,40,50) : _hall.Value(21,50,65,80)) -
                            (_hall.Rank(21) > 0 || _team.Holding ? 35 : 0);
                        break;
                    case EStatType.Armor: flat += 5 * _hall.Rank(28); break;
                    case EStatType.AttackSpeed: percent += 25 * _hall.Rank(31); break;
                    case EStatType.ReloadSpeed: percent += 33.333f * _hall.Rank(31); break;
                }
            }
        }

        if (_team.Grouped && Aura(EBossSkill.Rally) is CRecruitmentBuilding rally)
        {
            if (stat == EStatType.Armor)
            {
                flat += 3;
            }

            if (stat == EStatType.MaximumHealth)
            {
                flat += 5 * rally.Rank(33);
            }
        }

        if (_team.Prone && Aura(EBossSkill.Suppression) is CRecruitmentBuilding lazy)
        {
            if (stat == EStatType.AttackSpeed)
            {
                percent += 15;
            }

            if (stat == EStatType.AttackRange)
            {
                flat += 1.2f * lazy.Rank(27);
            }
        }
    }

    private void TeamPulse(float now)
    {
        if (_hall.Completed == 0 || now < _team.NextTeam)
        {
            return;
        }

        _team.NextTeam = now + .25f;
        _studyAllies.Clear();
        int count = 0, guards = 0, shotguns = 0;
        bool engaged = Engaged;

        foreach (CUnitManager unit in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
        {
            if (!Valid(unit) || unit.TeamId != _owner.TeamId)
            {
                continue;
            }

            if (unit.Leader == _owner)
            {
                count++;
                engaged |= unit.Stats.Engaged;
                guards += unit.Stats.GuardedBy(_owner) ? 1 : 0;
            }

            if (unit != _owner && unit.Stats.Aura(_hall.Kind) == _hall)
            {
                _studyAllies.Add(unit);
                shotguns += unit.Stats.Shotgun && unit.Role == EUnitNavigationRole.Support ? 1 : 0;
            }
        }

        bool start = engaged && !_team.Engaged;
        bool sizeChanged = count != _team.Survivors;
        _team.Engaged = engaged;
        _team.Survivors = count;
        _team.Guards = guards;
        bool pulse = now >= _team.TimedHeal;
        bool join = start && now >= _team.BattleStart;

        if (pulse)
        {
            _team.TimedHeal = now + 1;
        }

        if (join)
        {
            _team.BattleStart = now + (_hall.Kind == EBossSkill.Treatment ? 20 : 12);
        }

        if (start)
        {
            _team.NextShot = 0;
        }

        int group = 0;

        foreach (CUnitManager ally in _studyAllies)
        {
            CUnitStats u = ally.Stats;
            float age = now - u._team.Hit;

            switch (_hall.Kind)
            {
                case EBossSkill.Treatment:
                    if (_hall.Rank(24) > 0 && (_hall.Rank(31) > 0 || now - _front.Moving >= 3))
                    {
                        u.Bonus(ELeaderReward.Clinic, EStatType.Armor, 3, .55f);
                    }

                    if (join && _hall.Rank(27) > 0)
                    {
                        u.ResearchBarrier(9, 35, 8, Tag(27));
                    }

                    u._team.Rest = _hall.Rank(23) > 0 && (age >= 4 - _hall.Rank(26) || u._team.RestUntil > now);

                    if (pulse)
                    {
                        float regen = _hall.Value(18,2,3,4) + _hall.Value(23,2,3,4) + (u._team.Rest ? 3 * _hall.Rank(26) : 0) +
                            (_owner.Movement.IsMoving ? _hall.Value(20,2,4,6) : 0);
                        ally.Health.Heal(regen / u.HealingFactor, Combined("패시브 지속 회복"));
                    }

                    break;
                case EBossSkill.Suppression:
                    if (ally.Movement.IsMoving)
                    {
                        u._team.LastStep = now;
                    }

                    bool prone = _hall.Rank(24) > 0 && now - u._team.LastStep >= 2;

                    if (prone != u._team.Prone)
                    {
                        u._team.Prone = prone;
                        u.RefreshStudies(false);
                    }

                    group += prone ? 1 : 0;

                    if (start && _hall.Rank(25) > 0 && now >= u._team.NextShot)
                    {
                        u._team.NextShot = now + 12;
                        u._team.Refilled = true;
                    }

                    break;
                case EBossSkill.Burst:
                    if (shotguns >= 3 && _hall.Rank(35) > 0 && u.Shotgun)
                    {
                        u.Bonus(ELeaderReward.Refill,EStatType.AttackSpeed,25,.5f);
                        u.Bonus(ELeaderReward.Refill,EStatType.ReloadSpeed,33.333f,.5f);
                    }

                    break;
                case EBossSkill.Rally:
                    bool paired = false;

                    if (_hall.Rank(24) > 0)
                    {
                        foreach (CUnitManager other in _studyAllies)
                        {
                            if (other != ally && Distance(ally.transform.position,other) <= 4)
                            {
                                paired = true;
                                u._team.Partner = other;
                                u._team.PartnerVersion = other.SpawnVersion;
                                break;
                            }
                        }
                    }

                    if (paired != u._team.Grouped)
                    {
                        u._team.Grouped = paired;
                        u.RefreshStudies(false);
                    }

                    group += paired ? 1 : 0;

                    if (pulse && _hall.Rank(23) > 0)
                    {
                        ally.Health.Heal(_hall.Value(23,2,3,4) / u.HealingFactor, Tag(23));
                    }

                    break;
                case EBossSkill.Grenade:
                    if (_hall.Rank(29) > 0 && HealthPercent(ally) <= 50)
                    {
                        u.Bonus(ELeaderReward.Inspire,EStatType.Armor,4,.5f);
                    }

                    break;
                case EBossSkill.Adaptation:
                    group++;

                    if (engaged && _hall.Rank(23) > 0 && (start || now - u._team.NextCombo > .6f))
                    {
                        u.ResearchBarrier(9, _hall.Value(23,25,40,55,5), 8, Tag(23));
                        u._training.Shield = true;
                        u._training.Post = now + 8;
                    }

                    u._team.NextCombo = now;
                    break;
            }
        }

        if (pulse && _hall.Kind == EBossSkill.Adaptation && Find(_owner.Definition.BossSkill.Effect,_owner)?.Stacks >= 5)
        {
            Teach();
        }
        if (_hall.Kind == EBossSkill.Spores && _hall.Rank(22)>0)
        {
            foreach (CUnitManager enemy in DamageCandidates())
            {
                if (!Valid(enemy) || enemy.TeamId == _owner.TeamId)
                {
                    continue;
                }
                CUnitStats target = enemy.Stats;
                if (target.ActiveStatuses() == EStatus.None)
                {
                    if (target._team.Exposure>0)
                    {
                        target._team.Exposure = 0;
                        target._team.Weak = now + 3;
                    }
                }
                else if (target._team.Exposure == 0 && Distance(_owner.transform.position,enemy)<=225)
                {
                    target._team.Exposure = now;
                    target._training.Aid = false;
                    enemy.Health.ApplyStudyDamage(25,_owner, Tag(22));
                }
            }
        }

        if (_team.Group != group)
        {
            _team.Group = group;

            if (_hall.Kind == EBossSkill.Adaptation)
            {
                RefreshStudies(false);
            }
        }

        if (_hall.Kind == EBossSkill.Rally && group >= 3 && _hall.Rank(31) > 0)
        {
            Bonus(ELeaderReward.Barrier,EStatType.Armor,4,.5f);
            Bonus(ELeaderReward.Barrier,EStatType.DamageReduction,20,.5f);
        }

        bool trained = _hall.Kind == EBossSkill.Escort && _hall.Rank(19)>0 && _village.ArmoryCap>0;
        for (int i=0; trained && i<3; i++)
        {
            trained = _village.ArmoryResearch[i]>=_village.ResearchLimit(i);
        }

        if (_hall.Kind == EBossSkill.Escort && start)
        {
            EscortCall();
        }

        if (_hall.Kind == EBossSkill.Survival && _team.Alone && _hall.Rank(28) > 0)
        {
            CRecruitmentBuilding best = null;
            float dist = 64;

            foreach (CRecruitmentBuilding b in _village.Buildings)
            {
                if (b != null && b.CanBeAttacked && b.IsOutpost && !b.IsRuined && DistanceTo(b) <= dist)
                {
                    dist = DistanceTo(b);
                    best = b;
                }
            }

            if (best != null && best.ProtectionEnd < now + .55f)
            {
                best.CoverFireUntil = _hall.Rank(35)>0 ? now + .55f : 0;
                best.ProtectionPercent = _hall.Rank(35) > 0 ? 25 : 15;
                best.ProtectionEnd = now + .55f;

                if (_hall.Rank(35) > 0)
                {
                    Bonus(ELeaderReward.Solo,EStatType.AttackSpeed,25,.55f);
                }
            }
        }

        foreach (CUnitManager ally in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
        {
            if (!Valid(ally) || ally.TeamId != _owner.TeamId)
            {
                continue;
            }

            CUnitStats u = ally.Stats;
            float d = Distance(_owner.transform.position, ally);

            if (_hall.Kind == EBossSkill.Treatment && pulse && d <= 16 && _hall.Rank(31) > 0)
            {
                u.Bonus(ELeaderReward.Clinic,EStatType.MaximumHealth,5*_hall.Rank(33),1.1f);
                ally.Health.Heal((_owner.Movement.IsMoving ? 10 : 6) + _hall.Rank(33), Tag(31));
            }

            if (_hall.Kind == EBossSkill.Survival && d <= 36 && ally.Role == EUnitNavigationRole.Support &&
                (ally.Leader == _owner || ally.Leader == null && ally.AssignedOutpost == null))
            {
                u.Bonus(ELeaderReward.Solo,EStatType.Armor,_hall.Value(20,2,3,4),.55f);

                if (_team.Alone)
                {
                    u.Bonus(ELeaderReward.Solo,EStatType.AttackRange,1.5f*_hall.Rank(29),.55f);
                    u.Bonus(ELeaderReward.Solo,EStatType.DamageReduction,10 * _hall.Rank(25),.55f);
                }
            }

            if (ally.Leader != _owner)
            {
                continue;
            }

            if (_hall.Kind == EBossSkill.Survival && sizeChanged)
            {
                u.RefreshStudies(false);
            }

            if (_hall.Kind == EBossSkill.Burst && join)
            {
                u.Bonus(ELeaderReward.Fourth,EStatType.AttackSpeed,_hall.Value(20,15,25,35),5);
            }

            if (_hall.Kind == EBossSkill.Suppression && d >= 36 && ally.Navigation.Joining)
            {
                ally.Movement.MarchMultiplier = 1 + _hall.Value(23,15,25,35)*.01f;
            }

            if (_hall.Kind == EBossSkill.Escort)
            {
                if (now - _lastAttack >= 3 && now - _team.Hit >= 3 && !engaged && _hall.Rank(22) > 0)
                {
                    u.Bonus(ELeaderReward.Honor,EStatType.MoveSpeed,20,.55f);
                    Bonus(ELeaderReward.Honor,EStatType.MoveSpeed,20,.55f);
                }

                if (trained && u.GuardedBy(_owner))
                {
                    u.Bonus(ELeaderReward.Honor,EStatType.AttackSpeed,_hall.Value(19,8,12,16),.55f);
                }
                if (u.GuardedBy(_owner) && (_hall.Rank(32) > 0 || _hall.Rank(45) > 0))
                {
                    foreach (CUnitManager other in u.Nearby(4))
                    {
                        if (d <= 36 && _hall.Rank(32) > 0 && Distance(ally.transform.position,other) <= 9)
                        {
                            other.Stats.Bonus(ELeaderReward.Honor,EStatType.Armor,3,.55f);
                        }
                        if (_hall.Rank(45) > 0 && Guard(other))
                        {
                            u.Bonus(ELeaderReward.Protect,EStatType.AttackSpeed,15,.55f);
                        }
                    }
                }
                if (u.GuardedBy(_owner) && d <= 36)
                {
                    u.Bonus(ELeaderReward.Honor,EStatType.Armor,3 * _hall.Rank(25),.55f);
                }
            }
        }
    }

    private float DistanceTo(CRecruitmentBuilding b) => CNavigationScheduler.PlanarDistanceSquared(_owner.transform.position,b.transform.position);

    private void EscortCall()
    {
        if (_hall.Rank(30) > 0)
        {
            ResearchBarrier(9,50+4*_hall.Rank(34),15, Tag(30));
        }

        foreach (CUnitManager ally in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
        {
            if (!Valid(ally) || ally != _owner && ally.Leader != _owner)
            {
                continue;
            }

            if (_hall.Rank(24) > 0)
            {
                ally.Stats.Bonus(ELeaderReward.Mobilize,EStatType.AttackPower,15,10);
                ally.Stats._team.Volunteer = Time.time + 10;
            }

            if (ally.Stats.GuardedBy(_owner) && _hall.Rank(26) > 0)
            {
                ally.Stats.ResearchBarrier(9,35+4*_hall.Rank(34),15, Tag(26));
            }
        }
    }
}
