using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using R = ELeaderReward;

public sealed partial class CUnitStats
{
    private float _nextRecovery, _nextEvacuation, _nextRally, _nextProtection, _nextFire, _nextVolley;
    private float _packedAt, _flow, _hotUntil, _fieldEntry;
    private int _pulseIndex, _shots;
    private bool _opening, _assault, _overgrown;
    private Vector3 _impact;
    private float _castPower;

    private void ClearResearchTimers()
    {
        _nextRecovery = _nextEvacuation = _nextRally = _nextProtection = _nextFire = _nextVolley = 0;
        _packedAt = _flow = _hotUntil = _fieldEntry = 0;
        _pulseIndex = _shots = 0;
        _suppressed?.Clear();
        _opening = _assault = _overgrown = false;
        _training = default;
        _coverTag = _lessonTag = _arrivalTag = _bandageTag = _overloadTag = default;

    }

    internal void AttackOrder(bool assault)
    {
        _assault = assault && _hall != null && _hall.Kind == EBossSkill.Grenade && _hall.Rank(25) > 0;
    }

    private void InspireTeam(bool blast)
    {
        if (_hall == null || _hall.Kind != EBossSkill.Grenade)
        {
            return;
        }

        float now = Time.time;
        bool inspire = !blast || _hall.Rank(24) > 0;
        CUnitManager partner = null;
        float nearest = float.PositiveInfinity;
        if (inspire)
        {
            _training.Count = 0;
            _training.Until = now + 6;
        }

        if (blast && _hall.Rank(35) > 0)
        {
            foreach (CUnitManager ally in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
            {
                if (ally != _owner && Valid(ally) && ally.TeamId == _owner.TeamId &&
                    ally.Role == EUnitNavigationRole.Leader && InPassiveRange(ally))
                {
                    float distance = Distance(_owner.transform.position, ally);
                    if (distance < nearest)
                    {
                        partner = ally;
                        nearest = distance;
                    }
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

            if (blast && _hall.Rank(26) > 0 && u.Aura(EBossSkill.Grenade) == _hall)
            {
                u.ResearchBarrier(8,30 + _hall.Rank(34)*4,5, Tag(26));
                u._team.CoverEnd = now + 5;
                u._coverTag = Tag(30);
                u._team.Pending = 5 * _hall.Rank(30);
            }

            if (inspire && (ally == _owner || ally.Leader == _owner))
            {
                u.Bonus(R.Inspire,EStatType.AttackSpeed,Settings.InspireSpeed,6);
                u._team.Volunteer = now + 6;
                u._team.Ready = _hall.Rank(28) > 0;
            }

            if (partner != null &&
                (ally.Leader == _owner || ally.Leader == partner))
            {
                u._flow = now + 5;
            }
        }
    }

    private void TickStudyEffects(float now)
    {
        if (_training.Shield && (_studyShields[9] <= 0 || now >= _training.Post))
        {
            _training.Shield = false;
            if (Aura(EBossSkill.Adaptation) is CRecruitmentBuilding teacher)
            {
                if (_studyShields[9] <= 0 && teacher.Rank(26) > 0)
                {
                    _lessonTag = Tag(teacher, 26);
                    _nextFire = now + 1;
                    _hotUntil = now + 4.1f;
                }
                Bonus(R.Journal,EStatType.Armor,4*teacher.Rank(30),4);
            }
        }

        if (_hall != null && _hall.Kind == EBossSkill.Survival && now >= _training.Next &&
            Find(_owner.Definition.BossSkill.Effect,_owner) != null)
        {
            _training.Next = now + 1;
            _owner.Health.Heal(_hall.Value(37,6,9,12), Tag(37));
        }

        if (_team.NextBandage > 0 && now >= _team.NextBandage && _team.NextBandage <= _team.Bandage)
        {
            _team.NextBandage += 1;
            _owner.Health.Heal(10, _bandageTag);
        }

        if (_team.Shelter > now && now >= _nextProtection && _protector != null && _protector.SpawnVersion == _protectorVersion &&
            _protector.Stats._hall is CRecruitmentBuilding h && h.Rank(46) > 0)
        {
            _nextProtection = now + 1;
            _owner.Health.Heal(12 + 2*h.Rank(51), Tag(h, 46));
        }

        if (_team.Mobility > 0 && now >= _team.Mobility)
        {
            _team.Mobility = 0;
            _owner.Health.Heal((_training.Relief ? 30 : 20) + (_training.Relief ? 1 : .5f) * (_studyShields?[5] ?? 0), _arrivalTag);
        }

        if (_hotUntil >= now && now >= _nextFire && _hotUntil > 0)
        {
            _nextFire = now + 1;
            _owner.Health.Heal(10, _lessonTag);
        }
    }

    internal bool TryResearchSave(float current, out float heal, out SStudyTag rescue)
    {
        heal = 0;
        rescue = default;

        if (_owner.Role == EUnitNavigationRole.Enemy || current <= 0)
        {
            return false;
        }

        float now = Time.time;
        CRecruitmentBuilding red = Aura(EBossSkill.Grenade);

        if (red != null && red.Rank(32) > 0 && _team.NextGuard <= now)
        {
            rescue = Tag(red, 32);
            _team.NextGuard = now + 30;
            ResearchBarrier(10,35+red.Rank(34)*4,3, Tag(red, 32));
            return true;
        }

        CRecruitmentBuilding doctor = _hall != null && _hall.Kind == EBossSkill.Treatment ? _hall : Aura(EBossSkill.Treatment);

        if (_owner.Role == EUnitNavigationRole.Leader && _team.Revival > now && _team.Protector != null &&
            _team.Protector.SpawnVersion == _team.Version && _team.Protector.IsAlive)
        {
            doctor = _team.Protector.Stats._hall;
        }

        if (doctor == null || doctor.LiveBoss == null)
        {
            return false;
        }

        CUnitStats medic = doctor.LiveBoss.Stats;

        if (_owner.Role == EUnitNavigationRole.Leader && doctor.Rank(49)>0 && now >= medic._nextRecovery)
        {
            rescue = Tag(doctor, 49);
            medic._nextRecovery = now + 18;
            heal = 100 + doctor.Rank(51)*4;
            ResearchBarrier(10,6*doctor.Rank(51),8, Tag(doctor, 49));
            return true;
        }

        if (_owner.Role == EUnitNavigationRole.Support && doctor.Rank(32)>0 && now >= medic._nextEvacuation)
        {
            rescue = Tag(doctor, 32);
            medic._nextEvacuation = now + 8;
            heal = 65 + doctor.Rank(34)*5;
            ResearchBarrier(10,5*doctor.Rank(34) + Mathf.Max(0,1 + heal*HealingFactor - _owner.Health.MaximumHealth),6, Tag(doctor, 32));
            return true;
        }

        return false;
    }

    private void CoverLowest()
    {
        if (_hall == null || _hall.Rank(43) == 0)
        {
            return;
        }

        _targets.Sort((a,b) => HealthPercent(a).CompareTo(HealthPercent(b)));

        for (int i=0; i<Mathf.Min(_targets.Count,2 + _hall.Rank(49)); i++)
        {
            CUnitStats u = _targets[i].Stats;
            u._team.Shelter = u._rallyEnd;
            u._nextProtection = Time.time + 1;
            u.Bonus(R.Barrier,EStatType.DamageReduction,20 + 10*_hall.Rank(49),u._rallyEnd - Time.time);
        }
    }

    private void OpenVolley(SOBossSkill skill)
    {
        _castPower = 1;

        if (_hall == null)
        {
            return;
        }

        if (skill.Kind == EBossSkill.Burst)
        {
            if (_lastPulse)
            {
                Bonus(R.Fourth,EStatType.MoveSpeed,_hall.Value(38,20,28,35),5);
                _shots = (int)_hall.Value(38,2,3,4);
                if (_shots > 0)
                {
                    Bonus(R.Fourth,EStatType.AttackSpeed,30,5);
                }
                if (_hall.Rank(49)>0 || _hall.Rank(50)>0)
                {
                    Vector3 center = _targets[0].transform.position;
                    int best = 0;
                    foreach (CUnitManager unit in _targets)
                    {
                        int hits = 0;
                        foreach (CUnitManager other in _targets)
                        {
                            hits += Distance(unit.transform.position,other) <= 9 ? 1 : 0;
                        }
                        if (hits > best)
                        {
                            center = unit.transform.position;
                            best = hits;
                        }
                    }
                    _owner.StartCoroutine(Blockade(center,_owner.SpawnVersion));
                }
            }
            if (_pulseIndex == 0)
            {
                _opening = _targets.Count >= 3;
            }

            _castPower += (_opening ? _hall.Value(37,15,22,30) : _hall.Value(37,5,8,10)) * .01f;
        }

        if (skill.Kind == EBossSkill.Suppression)
        {
            if (_pulseIndex == 0)
            {
                _training.Count = 0;
            }
        }

        if (_lastPulse && skill.Kind == EBossSkill.Suppression)
        {
            Bonus(R.Rest,EStatType.AttackSpeed,20*_hall.Rank(40),4);
        }

        if (skill.Kind == EBossSkill.Grenade && _targets.Count > 0)
        {
            InspireTeam(true);

            if (_hall.Rank(43)>0)
            {
                _owner.StartCoroutine(Embers(_impact,skill.Radius + StudyArea(skill.Kind),_owner.SpawnVersion));
            }

            if (_hall.Rank(48)>0)
            {
                _owner.StartCoroutine(DelayedStudyBlast(_impact,skill,_owner.SpawnVersion));
            }
        }
    }

    private IEnumerator Blockade(Vector3 center, int version)
    {
        HashSet<(int,int)> entered = new();
        for (int i=0; i<16; i++)
        {
            if (!Valid(_owner) || _owner.SpawnVersion != version)
            {
                yield break;
            }

            CCombatParticles.Control(center, 3, i);
            foreach (CUnitManager unit in DamageCandidates())
            {
                if (!Valid(unit) || unit.TeamId == _owner.TeamId || Distance(center,unit)>9)
                {
                    continue;
                }
                float damage = i == 0 && _hall.Rank(49)>0 ? (unit.Stats.Milestone ? 30 : 60) : 0;
                SStudyTag control = Tag(49);
                if (!unit.Stats.Milestone && _hall.Rank(50)>0)
                {
                    unit.Stats.Bonus(R.Push,EStatType.MoveSpeed,-35,.28f);
                    if (_hall.Rank(52)>0 && entered.Add((unit.GetInstanceID(),unit.SpawnVersion)))
                    {
                        control = damage > 0 ? Combined("통제구역 · 첫 타격과 진입") : Tag(52);
                        damage += 25+8*_hall.Rank(52);
                    }
                }
                if (damage>0)
                {
                    unit.Health.ApplyStudyDamage(damage,_owner, control);
                }
            }
            if (_hall.Rank(50)==0)
            {
                yield break;
            }
            yield return new WaitForSeconds(.25f);
        }
    }

    private IEnumerator DelayedStudyBlast(Vector3 point,SOBossSkill skill,int version)
    {
        yield return new WaitForSeconds(.6f);

        if (!Valid(_owner) || _owner.SpawnVersion != version || _hall == null)
        {
            yield break;
        }

        float radius = skill.Radius + StudyArea(skill.Kind);
        CCombatParticles.Blast(point, radius);

        foreach (CUnitManager enemy in DamageCandidates())
        {
            if (Valid(enemy) && enemy.TeamId != _owner.TeamId && Distance(point,enemy)<=radius*radius)
            {
                enemy.Stats.Bonus(R.Extra,EStatType.MoveSpeed,-50*_hall.Rank(50),3);
                Deal(enemy,Get(EStatType.AttackPower)*StudyAttack(skill)*.01f*(.35f+.03f*_hall.Rank(52)),1, Tag(48));
            }
        }
    }

    private IEnumerator Embers(Vector3 point,float radius,int version, int origin = 43)
    {
        HashSet<(int,int)> hit = new();
        CCombatParticles.Scatter(point, radius, 0);

        for (int i=0;i<3;i++)
        {
            yield return new WaitForSeconds(1);

            if (!Valid(_owner) || _owner.SpawnVersion != version || _hall == null)
            {
                yield break;
            }

            CCombatParticles.Scatter(point, radius, i + 1);

            foreach (CUnitManager enemy in DamageCandidates())
            {
                if (!Valid(enemy) || enemy.TeamId==_owner.TeamId || Distance(point,enemy)>radius*radius)
                {
                    continue;
                }

                hit.Add((enemy.GetInstanceID(),enemy.SpawnVersion));
                enemy.Health.ApplyStudyDamage(9+2*_hall.Rank(51),_owner, Tag(origin));

                if (i==2 && _hall.Rank(49)>0 && enemy.IsAlive)
                {
                    Deal(enemy,Get(EStatType.AttackPower)*StudyAttack(_owner.Definition.BossSkill)*.008f,1, Tag(49));
                }
            }

            if (hit.Count>=3 && _hall.Rank(47)>0 && nowReady())
            {
                _readyAt -= 2;
                _nextVolley = Time.time + 4;
            }
        }

        bool nowReady() => Time.time >= _nextVolley;
    }

    private void VolleyHit(SOBossSkill skill,CUnitManager enemy,ref float attack)
    {
        if (_hall == null)
        {
            return;
        }

        CUnitStats victim=enemy.Stats;

        switch (skill.Kind)
        {
            case EBossSkill.Grenade:
                if (Distance(_impact,enemy)<=1)
                {
                    attack *= 1+_hall.Value(39,15,30,45)*.01f;
                }

                victim.Bonus(R.Chain,EStatType.Armor,-3*_hall.Rank(40),4);
                break;
            case EBossSkill.Suppression:
                if (_lastPulse && _rested && _hall.Rank(46)>0 && Vector3.Angle(_impact,enemy.transform.position-_owner.transform.position)<=10)
                {
                    attack += 55;
                }
                victim.Bonus(R.Rest,EStatType.AttackPower,-_hall.Value(41,8,14,20),3);

                break;
            case EBossSkill.Burst:
                attack *= _castPower;

                if (_pulseIndex==0 && _hall.Rank(39)>0)
                {
                    attack *= _hall.Value(39,125,135,150)/Mathf.Max(1,skill.AttackPercent);
                }

                if (_pulseIndex==1 && !victim.Milestone)
                {
                    victim.Bonus(R.Finish,EStatType.MoveSpeed,-40*_hall.Rank(47),2);
                }

                if (_hall.Rank(46)>0)
                {
                    victim._team.Chain = _pulseIndex==0 || victim._team.Salvo != _pulseIndex ? 0 : victim._team.Chain+1;
                    victim._team.Salvo = _pulseIndex+1;
                    attack *= 1+.15f*Mathf.Min(3,victim._team.Chain);
                }

                if (_lastPulse)
                {
                    if (!victim.Milestone && _hall.Rank(53)>0 && enemy.Navigation.PushBlocked(_owner.transform.position,_hall.Value(41,1,1.5f,2)))
                    {
                        attack += 80;
                        victim.Bonus(R.Push,EStatType.Stun,1,1);
                    }
                    victim.Bonus(R.Push,EStatType.Armor,-5*_hall.Rank(48),4);
                    attack += 30*_hall.Rank(45);
                }

                break;
        }
    }
}
