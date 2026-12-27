using UnityEngine;
using System.Collections.Generic;
using R = ELeaderReward;

public sealed partial class CUnitStats
{
    private struct STraining
    {
        internal bool Free, Relief, Shield, Ready, Reported, Warmup, Rage, Aid;
        internal float Next, Until, Save, Recast, Last, Triage, Post, Spore, Symbiosis, Started, First, Combo, Slow;
        internal int Hits, Count, Opening, Dose, Marks, LastVersion;
        internal CUnitManager Teacher;
    }

    private STraining _training;

    // Defeats unregister units synchronously. Keep nested splash damage off the live dictionary.
    private static IEnumerable<CUnitManager> DamageCandidates()
    {
        using (UnityEngine.Pool.ListPool<CUnitManager>.Get(out List<CUnitManager> snapshot))
        {
            snapshot.AddRange(CPathableGridHandler.Instance.Navigation.RegisteredUnits);
            foreach (CUnitManager candidate in snapshot)
            {
                yield return candidate;
            }
        }
    }

    private IEnumerable<CUnitManager> Nearby(float radius, bool allies = true)
    {
        foreach (CUnitManager u in DamageCandidates())
        {
            if (u != _owner && Valid(u) && (u.TeamId == _owner.TeamId) == allies &&
                Distance(_owner.transform.position,u) <= radius * radius)
            {
                yield return u;
            }
        }
    }

    private void Teach()
    {
        if (_hall.Rank(32) == 0 || _training.Next > Time.time)
        {
            return;
        }

        _training.Next = Time.time + 5;
        int left = 3;
        foreach (CUnitManager u in Nearby(5))
        {
            u.Health.Heal(40 + 4 * _hall.Rank(34), Tag(32));
            if (--left == 0)
            {
                break;
            }
        }
    }

    internal void AssignLesson(CUnitManager leader)
    {
        _team.FirstLesson = leader != null && leader.Definition.BossSkill?.Kind == EBossSkill.Adaptation;
    }

    private void OnStudyArrival(CUnitManager ally)
    {
        float now = Time.time;
        CUnitStats u = ally.Stats;
        switch (_hall.Kind)
        {
            case EBossSkill.Adaptation:
                Teach();
                break;
            case EBossSkill.Escort:
                if (_hall.Rank(43) > 0)
                {
                    _team.Newcomer = ally;
                    _training.LastVersion = ally.SpawnVersion;
                }

                if (_hall.Rank(46) > 0)
                {
                    u.Bonus(R.Protect,EStatType.DamageReduction,30,8);
                    u._training.Until = now + 8;
                }
                break;
            case EBossSkill.Suppression:
                if (_hall.Rank(25) > 0)
                {
                    foreach (CUnitManager member in _studyAllies)
                    {
                        if (Valid(member) && now >= member.Stats._team.NextShot)
                        {
                            member.Stats._team.Refilled = true;
                            member.Stats._team.NextShot = now + 12;
                        }
                    }
                }
                if (_hall.Rank(26) > 0)
                {
                    u.ResearchBarrier(5,45 * _hall.Rank(30),float.PositiveInfinity, Tag(30));
                    u._team.Extra = 3 * _hall.Rank(32);
                    u._team.Refilled = true;
                }
                break;
            case EBossSkill.Treatment:
                if (_hall.Rank(28) > 0 && now >= _training.Next)
                {
                    _readyAt -= 2;
                    _training.Next = now + 4;
                }

                if (_hall.Rank(25) > 0)
                {
                    u._arrivalTag = Tag(25);
                    u._team.Mobility = now + 4;
                }

                if (_hall.Rank(35) > 0 && u._training.Relief)
                {
                    u.ResearchBarrier(11,70,8, Tag(35));
                    ResearchBarrier(11,70,8, Tag(35));
                }
                break;
            case EBossSkill.Rally:
                int left = 2 * _hall.Rank(25);
                foreach (CUnitManager member in _studyAllies)
                {
                    if (left == 0)
                    {
                        break;
                    }
                    if (!Valid(member) || member == ally || member.Leader != _owner)
                    {
                        continue;
                    }

                    left--;
                    CUnitStats other = member.Stats;
                    other.ResearchBarrier(5,35,5, Tag(25));
                    other._arrivalTag = Tag(29);
                    other._team.Mobility = _hall.Rank(29) > 0 ? now + 5 : 0;
                    other._training.Relief = true;
                    if (_hall.Rank(28) > 0 && other._team.Grouped && Valid(other._team.Partner) &&
                        other._team.Partner.SpawnVersion == other._team.PartnerVersion)
                    {
                        member.Health.Heal(25, Tag(28));
                        other._team.Partner.Health.Heal(25, Tag(28));
                    }
                }
                break;
        }
    }

    internal void ExternalTransfer() => _training.Relief = true;

    internal void StudyLoss(CUnitManager killer)
    {
        if (_training.Spore > Time.time && _owner.Role == EUnitNavigationRole.Enemy)
        {
            Decompose();
        }
        if (Commander is CRecruitmentBuilding h && Valid(_owner.Leader))
        {
            CUnitStats chief = _owner.Leader.Stats;
            if (h.Kind == EBossSkill.Survival && h.Rank(30) > 0)
            {
                chief.ResearchBarrier(5 + chief._training.Count++ % 4,30,8, Tag(h, 30));
            }

            if (h.Kind == EBossSkill.Escort && h.Rank(47) > 0 && GuardedBy(_owner.Leader) && Time.time >= chief._training.Save)
            {
                chief._training.Save = Time.time + 10;
                chief._training.Free = true;
                chief._readyAt = 0;
            }
        }

        if (killer != null && killer.IsAlive)
        {
            MarkReward(killer);
            killer.Stats.ExtendInspire();
        }
    }

    private void GuardRoll()
    {
        if (_hall == null || _hall.Rank(49) == 0)
        {
            return;
        }
        _training.Next = Time.time + 12;
        foreach (CUnitManager member in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
        {
            if (Guard(member))
            {
                member.Health.Heal(35 + 4 * _hall.Rank(51), Tag(49));
            }
        }
    }

    private void RallyHeal()
    {
        if (_hall.Rank(50) == 0 || _training.Rage)
        {
            return;
        }

        _training.Rage = true;
        foreach (CUnitManager member in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
        {
            if (Valid(member) && member.Stats._protector == _owner && member.Stats._rallyEnd > Time.time)
            {
                if (_hall.Rank(52) > 0)
                {
                    member.Stats.HealWithOverflow(45 + 4 * _hall.Rank(52),6, Tag(50));
                }
                else
                {
                    member.Health.Heal(45, Tag(50));
                }
            }
        }
    }

    internal void StudySplash(CUnitManager victim)
    {
        if (_owner.Role == EUnitNavigationRole.Enemy || Aura(EBossSkill.Burst) is not CRecruitmentBuilding gun || gun.Rank(24) != 1)
        {
            return;
        }
        foreach (CUnitManager other in victim.Stats.Nearby(3))
        {
            Deal(other,Get(EStatType.AttackPower)*.4f,1, Tag(gun, 24));
            break;
        }
    }

    internal void SponsorBarrier(SStudyTag _sponsorTag)
    {
        foreach (CUnitManager other in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
        {
            if (Valid(other) && (other == _owner || other.Leader == _owner))
            {
                other.Stats.ResearchBarrier(11,55,12, _sponsorTag);
            }
        }
    }

    private void MarkReward(CUnitManager shooter)
    {
        if (_marker == null || !_marker.IsAlive || shooter == _marker || _markEnd <= Time.time ||
            _marker.Stats._hall is not CRecruitmentBuilding lazy || lazy.Kind != EBossSkill.Suppression)
        {
            return;
        }

        shooter.Health.Heal(30 * lazy.Rank(48), Tag(lazy, 48));
        if (lazy.Rank(50) > 0 && _marker.Stats._training.Count < 3)
        {
            _marker.Stats._training.Count++;
            _marker.Stats._readyAt -= 1;
        }
    }

    private void ExtendInspire()
    {
        CRecruitmentBuilding h = _hall ?? Commander;
        if (h == null || h.Kind != EBossSkill.Grenade || h.Rank(31) == 0 || h.LiveBoss == null)
        {
            return;
        }

        CUnitStats chief = h.LiveBoss.Stats;
        if (chief._training.Until > Time.time && chief._training.Count < 6)
        {
            chief._training.Count++;
            chief._training.Until += .5f;
            foreach (CUnitManager member in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
            {
                if (Valid(member) && (member == h.LiveBoss || member.Leader == h.LiveBoss))
                {
                    member.Stats.Bonus(R.Inspire,EStatType.AttackSpeed,chief.Settings.InspireSpeed,chief._training.Until-Time.time);
                }
            }
        }
    }
}
