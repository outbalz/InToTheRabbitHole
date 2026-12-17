using System.Collections;
using UnityEngine;
using R = ELeaderReward;

public sealed partial class CUnitStats
{
    internal float RewardAngle(float angle) => Has(R.Wide) ?
        Mathf.Clamp(angle + Settings.WideAngle, 1, Mathf.Min(180, Settings.WideLimit)) : angle;

    private void Suppress(CUnitManager enemy, SOBossSkill skill)
    {
        CUnitStats target = enemy.Stats;

        if (Has(R.Mark))
        {
            target._marker = _owner;
            target._markEnd = Time.time + Settings.MarkSeconds;
            target._markPercent = Settings.MarkDamage;
        }

        if (_lastPulse && _rested && Has(R.Rest) && target.Find(skill.Effect, _owner) is CEffect stun)
        {
            stun.Until += Settings.RestExtra;
        }
    }

    private void EndSuppression(CEffect effect)
    {
        CUnitStats source = effect.Source.Stats;

        if (source.Has(R.Slow) && effect.Data == effect.Source.Definition.BossSkill.Effect)
        {
            Bonus(R.Slow, EStatType.MoveSpeed, -source.Settings.SlowRate, source.Settings.SlowSeconds);
        }
    }

    private void Refill(CNavigationScheduler map)
    {
        _owner.Combat?.Refill(Settings.RefillLeader);

        foreach (CUnitManager ally in map.RegisteredUnits)
        {
            if (Valid(ally) && ally.Leader == _owner && ally.Definition.Weapon.AreaRadius > 0)
            {
                ally.Combat?.Refill(Settings.RefillSquad);
            }
        }
    }

    private void BlastRewards(CNavigationScheduler map, SOBossSkill skill, Vector3 point, float radius, float damage)
    {
        if (Has(R.Chain))
        {
            float farthest = -1;
            Vector3 center = point;

            foreach (CUnitManager enemy in _targets)
            {
                float distance = Distance(point, enemy);

                if (!enemy.IsAlive && distance > farthest)
                {
                    farthest = distance;
                    center = enemy.transform.position;
                }
            }

            if (farthest >= 0)
            {
                _owner.StartCoroutine(Blast(map, skill, center, Settings.ChainRadius, damage * Settings.ChainPower * 0.01f,
                    Settings.ChainDelay, false, _owner.SpawnVersion));
            }
        }

        if (Has(R.Inspire) && _targets.Count > 0)
        {
            foreach (CUnitManager unit in map.RegisteredUnits)
            {
                if (Valid(unit) && (unit == _owner || unit.Leader == _owner))
                {
                    unit.Stats.Bonus(R.Inspire, EStatType.AttackSpeed, Settings.InspireSpeed, Settings.InspireSeconds);
                }
            }
        }

        if (!Has(R.Extra))
        {
            return;
        }

        Collect(map, _owner.transform.position, skill.Range, false);
        int best = Settings.ExtraCount - 1;
        CUnitManager focus = null;

        foreach (CUnitManager candidate in _targets)
        {
            if (Distance(point, candidate) < Settings.ExtraDistance * Settings.ExtraDistance)
            {
                continue;
            }

            int count = 0;

            foreach (CUnitManager neighbor in _targets)
            {
                if (Distance(candidate.transform.position, neighbor) <= radius * radius)
                {
                    count++;
                }
            }

            if (count > best)
            {
                focus = candidate;
                best = count;
            }
        }

        if (focus != null)
        {
            _owner.StartCoroutine(Blast(map, skill, focus.transform.position, radius, damage * Settings.ExtraPower * 0.01f,
                Settings.ExtraDelay, true, _owner.SpawnVersion));
        }
    }

    private IEnumerator Blast(CNavigationScheduler map, SOBossSkill skill, Vector3 point, float radius,
        float damage, float delay, bool launch, int version)
    {
        yield return new WaitForSeconds(delay);

        if (!_owner.IsAlive || _owner.SpawnVersion != version)
        {
            yield break;
        }

        if (launch)
        {
            LaunchTrails(skill, map, _owner.transform.position, point, Vector3.forward, 0, 1);
            yield return new WaitForSeconds(skill.FlightSeconds);

            if (!_owner.IsAlive || _owner.SpawnVersion != version)
            {
                yield break;
            }
        }

        if (!PlayCast(skill, point, radius / skill.Radius))
        {
            Spark(point, radius, 24);
        }

        Collect(map, point, radius, false);

        foreach (CUnitManager enemy in _targets)
        {
            Deal(enemy, damage);
        }
    }

    private void Deal(CUnitManager enemy, float attack)
    {
        float armor = Mathf.Max(0, enemy.Health.Armor - Get(EStatType.ArmorPenetration));
        enemy.Health.ApplyDamage(Mathf.Max(1, attack - armor) * enemy.Stats.StatusMultiplier(Get(EStatType.StatusDamage)) *
            enemy.Stats.FocusMultiplier(Home, _owner), _owner);
    }
}
