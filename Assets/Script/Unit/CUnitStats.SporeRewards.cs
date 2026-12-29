using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using R = ELeaderReward;

public sealed partial class CUnitStats
{
    private struct SCloud
    {
        internal Vector3 Center;
        internal float End;
    }

    private List<SCloud> _clouds;
    private Vector3 _fieldCenter;
    private float _fieldRadius, _fieldEnd;
    private int _spawned;

    private void SpreadOnDeath(CUnitManager enemy)
    {
        if (_owner == null || !_owner.IsAlive || Time.time >= _fieldEnd ||
            enemy.gameObject.scene != _owner.gameObject.scene || enemy.TeamId == _owner.TeamId ||
            _spawned >= Settings.SpreadCount || Distance(_fieldCenter, enemy) > _fieldRadius * _fieldRadius)
        {
            return;
        }

        _spawned++;
        Vector3 center = enemy.transform.position;
        _clouds.Add(new SCloud { Center = center, End = Time.time + Settings.SpreadSeconds + _hall.Rank(47) });
    }

    private IEnumerator SmallClouds(CNavigationScheduler map, SOBossSkill skill, int version)
    {
        WaitForSeconds tick = new(0.25f);

        while (_owner.IsAlive && version == _owner.SpawnVersion && (Time.time < _fieldEnd || _clouds.Count > 0))
        {
            for (int i = _clouds.Count - 1; i >= 0; i--)
            {
                SCloud cloud = _clouds[i];

                if (cloud.End <= Time.time)
                {
                    _clouds.RemoveAt(i);
                    continue;
                }

                float size = Settings.SpreadRadius + .8f*_hall.Rank(47);
                CCombatParticles.Spores(cloud.Center, size, Mathf.FloorToInt(Time.time * 4));
                SporePulse(map, skill, cloud.Center, size, true);
            }

            yield return tick;
        }
    }

    private void SporePulse(CNavigationScheduler map, SOBossSkill skill, Vector3 point, float radius, bool small)
    {
        if (_owner.BattleEnded)
        {
            return;
        }

        bool heal = Has(R.Symbiosis);
        bool weaken = Has(R.Parasite);

        if (_hall == null || _hall.Completed == 0)
        {
            return;
        }

        int inside = 0;
        float now = Time.time;
        foreach (CUnitManager unit in DamageCandidates())
        {
            if (!Valid(unit) || Distance(point, unit) > radius * radius)
            {
                continue;
            }

            CUnitStats stats = unit.Stats;

            if (unit.TeamId == _owner.TeamId)
            {
                if (heal && Time.time >= stats._sporeHealAt)
                {
                    stats.Symbiosis(_hall);
                }

                continue;
            }

            if (small)
            {
                stats.ApplyEffect(skill.Effect, _owner);
            }

            inside++;
            stats._training.Teacher = _owner;
            stats._training.LastVersion = _owner.SpawnVersion;
            bool entry = now - stats._contact > .45f;
            if (entry)
            {
                stats._exposure = now;
                stats._training.Reported = false;
                stats._training.Ready = false;
                stats._training.Dose = 0;
            }

            stats._contact = now;
            float elapsed = now - stats._exposure;
            float damage = entry && (!small || _hall.Rank(46)>0) ? _hall.Value(39,25,45,65) : 0;
            stats.Bonus(R.Spread,EStatType.MoveSpeed,-_hall.Value(37,8,12,16),.3f+2*_hall.Rank(40));
            if (elapsed >= 2 && !stats._training.Reported)
            {
                damage += 35*_hall.Rank(40);
                stats._training.Reported = true;
            }
            if (weaken && (elapsed >= 1 || _hall.Rank(46)>0))
            {
                if (stats._training.Dose == 0)
                {
                    stats._training.Dose++;
                    stats._training.Started = now;
                    damage += 40*_hall.Rank(45);
                }
                stats.Bonus(R.Parasite,EStatType.Armor,-4,2.25f);
                stats._training.Spore = now + 2.25f;
                if (now - stats._training.Started >= 3)
                {
                    stats.Decompose();
                }
            }
            if (damage>0 && unit.IsAlive)
            {
                unit.Health.ApplyStudyDamage(damage,_owner, Combined("포자 진입·노출·약화"));
            }
        }

        if (!small && _hall.Rank(53)>0 && !_overgrown)
        {
            if (inside < 5)
            {
                _packedAt = 0;
            }
            else if (_packedAt == 0)
            {
                _packedAt = now;
            }
            else if (now - _packedAt >= 1)
            {
                _overgrown = true;
                foreach (CUnitManager unit in DamageCandidates())
                {
                    if (Valid(unit) && unit.TeamId != _owner.TeamId && Distance(point,unit)<=radius*radius)
                    {
                        unit.Stats.Bonus(R.Grow,EStatType.AttackSpeed,-30,3);
                        unit.Health.ApplyStudyDamage(75,_owner, Tag(53));
                    }
                }
            }
        }
    }

    private void Decompose()
    {
        CUnitManager teacher = _training.Teacher;
        if (_training.Ready || _training.Spore < Time.time || !Valid(teacher) ||
            teacher.SpawnVersion != _training.LastVersion || teacher.Stats._hall is not CRecruitmentBuilding h || h.Rank(49)==0)
        {
            return;
        }

        _training.Ready = true;
        foreach (CUnitManager enemy in Nearby(2))
        {
            enemy.Health.ApplyStudyDamage(60 + 5*h.Rank(51),teacher, Tag(h, 49));
        }
    }

    private void Symbiosis(CRecruitmentBuilding h)
    {
        float now = Time.time;
        if (now < _sporeHealAt || h.Rank(44)==0)
        {
            return;
        }
        _sporeHealAt = now + 1;
        _owner.Health.Heal(6+.5f*h.Rank(52), Tag(h, 44));
        if (now > _training.Symbiosis)
        {
            _training.Symbiosis = now + 5;
            _training.Dose = 0;
        }
        if (++_training.Dose == 3 && h.Rank(50)>0)
        {
            _training.Dose = 0;
            HealWithOverflow(36+4*h.Rank(52),5, Tag(h, 50));
        }
    }

    private void LabHeal(CRecruitmentBuilding h)
    {
        int remaining = h.Rank(26)+h.Rank(30);
        if (remaining <= 0)
        {
            return;
        }
        foreach (CUnitManager ally in Nearby(4))
        {
            float heal = 20 + 3*h.Rank(34);
            if (h.Rank(29)>0)
            {
                ally.Stats.HealWithOverflow(heal,5, Tag(h, h.Rank(26) > 0 ? 26 : 30));
            }
            else
            {
                ally.Health.Heal(heal, Tag(h, h.Rank(26) > 0 ? 26 : 30));
            }
            ally.Stats.Bonus(R.Symbiosis,EStatType.AttackSpeed,20*h.Rank(32),4);
            if (--remaining==0)
            {
                break;
            }
        }
    }
}
