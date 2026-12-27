using System.Collections.Generic;
using System.Collections;
using UnityEngine;
using R = ELeaderReward;

public sealed partial class CUnitStats
{
    internal float RewardAngle(float angle) => Has(R.Wide) ?
        Mathf.Clamp(angle + Settings.WideAngle, 1, Mathf.Min(180, Settings.WideLimit)) : angle;

    private HashSet<(CUnitManager Unit, int Version)> _suppressed;

    private void FinishSuppression(SOBossSkill skill)
    {
        if (_suppressed == null || _suppressed.Count < 6)
        {
            return;
        }

        foreach ((CUnitManager unit, int version) in _suppressed)
        {
            if (!Valid(unit) || unit.SpawnVersion != version)
            {
                continue;
            }

            CEffect stun = unit.Stats.Find(skill.Effect, _owner);
            if (stun != null && stun.Active && stun.Until > Time.time)
            {
                stun.Until += .8f;
            }
            unit.Health.ApplyStudyDamage(65, _owner, Tag(53));
        }
        _suppressed.Clear();
    }

    private void Suppress(CUnitManager enemy, SOBossSkill skill)
    {
        CUnitStats target = enemy.Stats;

        if (_hall != null && _hall.Rank(53) > 0 && !target.Milestone &&
            target.Find(skill.Effect, _owner) is CEffect applied && applied.Active && applied.Until > Time.time)
        {
            _suppressed ??= new();
            _suppressed.Add((enemy, enemy.SpawnVersion));
        }

        if (Has(R.Mark))
        {
            target._marker = _owner;
            target._markEnd = Time.time + (_targets.Count >= 4 && _hall.Rank(47)>0 ? 5 : 3);
            target._markPercent = 20;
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
            if (source._hall.Rank(49)>0)
            {
                _owner.StartCoroutine(ChasePenalty(effect.Source,effect.Source.SpawnVersion,_owner.SpawnVersion,source.Settings.SlowSeconds));
            }
            Bonus(R.Slow, EStatType.MoveSpeed, -source.Settings.SlowRate, source.Settings.SlowSeconds);
        }
    }

    private IEnumerator ChasePenalty(CUnitManager leader,int version,int own,float seconds)
    {
        yield return null;
        if (!Valid(leader) || leader.SpawnVersion!=version || !Valid(_owner) || _owner.SpawnVersion!=own)
        {
            yield break;
        }
        _owner.Health.ApplyStudyDamage(45+7*leader.Stats._hall.Rank(51),leader, Tag(leader.Stats._hall, 49));
        yield return new WaitForSeconds(seconds);
        if (Valid(leader) && leader.SpawnVersion==version && Valid(_owner) && _owner.SpawnVersion==own && Distance(leader.transform.position,_owner)<=25)
        {
            _owner.Health.ApplyStudyDamage(45,leader, Tag(leader.Stats._hall, 49));
        }
    }

    private void Refill(CNavigationScheduler map)
    {
        _owner.Combat?.Refill(100,true);

        foreach (CUnitManager ally in map.RegisteredUnits)
        {
            if (Valid(ally) && ally.Leader == _owner)
            {
                ally.Combat?.Refill(ally.Definition.Weapon.AreaRadius > 0 ? 50 : 25,true);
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

            if (farthest < 0 && _targets.Count >= 3)
            {
                farthest = 0;
            }

            if (farthest >= 0)
            {
                float expanded = Settings.ChainRadius + _hall.Rank(45);
                if (_hall.Rank(46)>0)
                {
                    _owner.StartCoroutine(Embers(center,expanded,_owner.SpawnVersion, 46));
                }
                _owner.StartCoroutine(Blast(map, skill, center, expanded, damage * Settings.ChainPower * 0.01f * (1+.25f*_hall.Rank(45)),
                    Settings.ChainDelay, false, _owner.SpawnVersion));
            }
        }

        if (!Has(R.Extra))
        {
            return;
        }

        using var lease = UnityEngine.Pool.HashSetPool<CUnitManager>.Get(out HashSet<CUnitManager> firstHit);
        firstHit.UnionWith(_targets);
        Collect(map, _owner.transform.position, skill.Range + StudyReach(skill.Kind), false);
        _targets.RemoveAll(firstHit.Contains);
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
                if (Distance(candidate.transform.position, neighbor) <= 4f)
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
            _owner.StartCoroutine(Blast(map, skill, focus.transform.position, radius, damage * .9f,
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

        CSoundManager.Play(CSoundManager.Bank?.Grenade, point, skillHit: true);

        if (!PlayCast(skill, point, radius / skill.Radius))
        {
            Spark(point, radius, 24);
        }

        Collect(map, point, radius, false);

        foreach (CUnitManager enemy in _targets)
        {
            Deal(enemy, damage, enemy.Stats.StatusMultiplier(Get(EStatType.StatusDamage)),
                Tag(RewardStudies[(int)(launch ? R.Extra : R.Chain)]));
        }
    }

    private void Deal(CUnitManager enemy, float attack, float statusMultiplier, SStudyTag study = default)
    {
        float damage = enemy.Health.ResolveArmor(attack, Get(EStatType.ArmorPenetration), true);
        enemy.Health.ApplyStudyDamage(damage * statusMultiplier *
            enemy.Stats.FocusMultiplier(Home, _owner), _owner, study);
    }
}
