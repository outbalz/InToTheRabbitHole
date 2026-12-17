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
        _clouds.Add(new SCloud { Center = center, End = Time.time + Settings.SpreadSeconds });
        Spark(center, Settings.SpreadRadius, 16);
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

                Spark(cloud.Center, Settings.SpreadRadius, 4);
                SporePulse(map, skill, cloud.Center, Settings.SpreadRadius, true);
            }

            yield return tick;
        }
    }

    private void SporePulse(CNavigationScheduler map, SOBossSkill skill, Vector3 point, float radius, bool small)
    {
        bool heal = Has(R.Symbiosis);
        bool weaken = Has(R.Parasite);

        if (!small && !heal && !weaken)
        {
            return;
        }

        foreach (CUnitManager unit in map.RegisteredUnits)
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
                    stats._sporeHealAt = Time.time + 1;
                    HealPercent(unit, Settings.SymbiosisHeal);
                }

                continue;
            }

            if (small)
            {
                stats.ApplyEffect(skill.Effect, _owner);
            }

            if (weaken)
            {
                if (Time.time - stats._contact > 0.45f)
                {
                    stats._exposure = Time.time;
                }

                stats._contact = Time.time;

                if (Time.time - stats._exposure >= Settings.ParasiteWait)
                {
                    stats.Bonus(R.Parasite, EStatType.Armor, -Settings.ParasiteArmor, Settings.ParasiteSeconds + 0.25f);
                }
            }
        }
    }
}
