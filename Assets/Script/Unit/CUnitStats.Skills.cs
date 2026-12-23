using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using R = ELeaderReward;

public sealed partial class CUnitStats
{
    private Coroutine _skill;
    private ParticleSystem _particles;
    private ParticleSystem _template;
    private ParticleSystem _castEffect;
    private List<CUnitManager> _targets;
    internal float PassivePower { get; private set; } = 1;
    internal float SkillPower { get; private set; } = 1;
    private float _readyAt;
    internal float CooldownLength { get; private set; }
    internal float CooldownLeft => Mathf.Max(0, _readyAt - Time.time);
    internal float CooldownFor(SOBossSkill skill) =>
        Mathf.Max(0.25f, skill.Cooldown * (1 - Get(EStatType.SkillCooldownReduction) * 0.01f));

    internal float StatusMultiplier(float bonus)
    {
        if (bonus > 0)
        {
            if (_markEnd > Time.time || (_bonuses != null && _bonuses.Exists(entry =>
                entry.End > Time.time && (entry.Id is R.Slow or R.Parasite || entry.Facility == EFacilityReward.Training))))
            {
                return 1 + bonus * 0.01f;
            }

            foreach (CEffect effect in _effects)
            {
                if (effect.Active && (effect.Data.IsDebuff || effect.Data.Target == EEffectTarget.EnemyAura))
                {
                    return 1 + bonus * 0.01f;
                }
            }
        }

        return 1;
    }

    internal void SetResearch(float passive, float skill)
    {
        if (PassivePower == passive && SkillPower == skill)
        {
            return;
        }

        PassivePower = passive;
        SkillPower = skill;

        foreach (CUnitManager unit in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
        {
            foreach (CEffect effect in unit.Stats._effects)
            {
                if (effect.Source == _owner)
                {
                    unit.Stats.Refresh(effect.Data);
                }
            }
        }
    }

    private float EffectPower(SOUnitEffect effect)
    {
        SOBossSkill skill = _owner.Definition.BossSkill;

        if (skill == null)
        {
            return 1;
        }

        if (effect == skill.Effect)
        {
            return SkillPower;
        }

        return effect == skill.Isolated || effect.Target == EEffectTarget.AlliedAura ? PassivePower : 1;
    }

    private static float Distance(Vector3 center, CUnitManager target) =>
        CNavigationScheduler.PlanarDistanceSquared(center, target.transform.position);

    private bool Valid(CUnitManager unit) => unit != null && unit.isActiveAndEnabled &&
        unit.IsAlive && unit.IsRegistered;

    private CUnitManager NearestEnemy(CNavigationScheduler map, float range)
    {
        CUnitManager best = null;
        float limit = range * range;

        foreach (CUnitManager unit in map.RegisteredUnits)
        {
            if (!Valid(unit) || unit.TeamId == _owner.TeamId)
            {
                continue;
            }

            float d = Distance(_owner.transform.position, unit);

            if (d <= limit)
            {
                limit = d;
                best = unit;
            }
        }

        return best;
    }

    private void Collect(CNavigationScheduler map, Vector3 center, float radius, bool allies)
    {
        _targets.Clear();

        foreach (CUnitManager unit in map.RegisteredUnits)
        {
            if (Valid(unit) && (unit.TeamId == _owner.TeamId) == allies && Distance(center, unit) <= radius * radius)
            {
                _targets.Add(unit);
            }
        }
    }

    private void YieldSquad(CNavigationScheduler map, SOBossSkill skill)
    {
        float radius = skill.IsolationRadius;
        bool alone = !CRecruitmentBuilding.HasOutpost(_owner, radius);
        CUnitManager recruit = null;

        foreach (CUnitManager unit in map.RegisteredUnits)
        {
            if (unit.Leader == _owner && Valid(unit))
            {
                recruit = unit;
                break;
            }
        }

        foreach (CUnitManager ally in map.RegisteredUnits)
        {
            if (ally == _owner || !ally.CanBeSelected || ally.TeamId != _owner.TeamId ||
                Distance(_owner.transform.position, ally) > radius * radius)
            {
                continue;
            }

            alone = false;

            if (recruit == null || ally.Definition.BossSkill?.Kind == EBossSkill.Survival ||
                !map.CanReach(recruit.transform.position, ally.transform.position))
            {
                continue;
            }

            int count = 0;

            foreach (CUnitManager unit in map.RegisteredUnits)
            {
                if (unit.Leader == ally && Valid(unit))
                {
                    count++;
                }
            }

            if (count < ally.SupportCapacity)
            {
                recruit.Follow(ally);
                break;
            }
        }

        if (alone)
        {
            ApplyEffect(skill.Isolated, _owner);
        }
        else
        {
            RemoveEffect(skill.Isolated, _owner);
        }
    }

    private bool Promote(CNavigationScheduler map, SOBossSkill skill, CCarrotWallet wallet)
    {
        if (wallet == null || skill.Effect == null)
        {
            return false;
        }

        foreach (CUnitManager unit in map.RegisteredUnits)
        {
            bool guest = Has(ELeaderReward.Everyone) && unit.TeamId == _owner.TeamId && unit.Role == EUnitNavigationRole.Support &&
                Distance(_owner.transform.position, unit) <= Settings.EveryoneRadius * Settings.EveryoneRadius;

            if ((!guest && unit.Leader != _owner) || !Valid(unit) || unit.Stats.Find(skill.Effect, unit) != null)
            {
                continue;
            }

            if (!wallet.TrySpend(skill.CarrotCost, "스킬"))
            {
                return false;
            }

            unit.Stats.ApplyEffect(skill.Effect, _owner);
            if (!PlayCast(skill, unit.transform.position))
            {
                Spark(unit.transform.position, 0.7f, 24);
            }

            Emblem(unit.transform.position, EBossSkill.Escort);
            return true;
        }

        return false;
    }

    private bool PlayCast(SOBossSkill skill, Vector3 point, float scale = 1)
    {
        if (skill.CastEffect == null)
        {
            return false;
        }

        Vector3 position = point + Vector3.up * skill.EffectHeight;

        if (_castEffect == null)
        {
            _castEffect = Object.Instantiate(skill.CastEffect, position, skill.CastEffect.transform.rotation);
        }

        Transform visual = _castEffect.transform;
        visual.SetParent(null, true);
        visual.SetPositionAndRotation(position, skill.CastEffect.transform.rotation);
        visual.localScale = skill.CastEffect.transform.localScale * (skill.EffectScale * scale);

        if (skill.FollowCaster)
        {
            visual.SetParent(_owner.transform, true);
        }

        _castEffect.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        _castEffect.Play(true);
        return true;
    }

    private void Spark(Vector3 point, float radius, int count)
    {
        if (_particles == null)
        {
            return;
        }

        for (int i = 0; i < count; i++)
        {
            float angle = 2 * Mathf.PI * i / count;
            Vector3 outward = new(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            ParticleSystem.EmitParams particle = new()
            {
                position = point + Vector3.up * 0.18f + outward * radius * 0.85f,
                velocity = outward * 0.35f + Vector3.up * (0.5f + i % 4 * 0.35f)
            };
            _particles.Emit(particle, 1);
        }
    }

    private void Emblem(Vector3 point, EBossSkill kind)
    {
        if (_particles == null)
        {
            return;
        }

        Vector3 top = point + Vector3.up * 1.8f;
        Vector3 right = Camera.main != null ? Camera.main.transform.right : Vector3.right;

        for (int i = -5; i <= 5; i++)
        {
            float x = i * 0.09f;
            Vector3 offset = right * x;
            ParticleSystem.EmitParams mark = new()
            {
                velocity = Vector3.up * 0.6f,
                startSize = 0.22f,
                startLifetime = 0.85f
            };

            if (kind == EBossSkill.Treatment || kind == EBossSkill.Survival)
            {
                mark.position = top + offset;
                _particles.Emit(mark, 1);
                mark.position = top + Vector3.up * x;
            }
            else
            {
                mark.position = top + offset + Vector3.up * (0.5f - Mathf.Abs(x));
                _particles.Emit(mark, 1);
                mark.position -= Vector3.up * 0.32f;
            }

            _particles.Emit(mark, 1);
        }
    }

    private bool Support(CNavigationScheduler map, SOBossSkill skill, float radius)
    {
        Vector3 center = _owner.transform.position;
        Collect(map, center, radius, true);
        bool used = false;
        CUnitManager patient = null;

        if (skill.Kind == EBossSkill.Treatment)
        {
            foreach (CUnitManager ally in _targets)
            {
                if (ally.Health.CurrentHealth < ally.Health.MaximumHealth &&
                    (patient == null || HealthPercent(ally) < HealthPercent(patient)))
                {
                    patient = ally;
                }
            }

            if (patient == null)
            {
                return false;
            }

            if (!Has(ELeaderReward.FirstAid) || HealthPercent(patient) > Settings.FirstAidThreshold)
            {
                patient = null;
            }
        }

        foreach (CUnitManager unit in _targets)
        {
            if (skill.Kind == EBossSkill.Survival && unit != _owner ||
                skill.Kind == EBossSkill.Treatment && !Has(ELeaderReward.Prevent) && unit.Health.CurrentHealth >= unit.Health.MaximumHealth)
            {
                continue;
            }

            if (skill.HealAmount > 0)
            {
                float amount = skill.HealAmount * SkillPower;

                if (Has(ELeaderReward.Prevent))
                {
                    Prevention(unit, amount);
                }

                float previousHealth = unit.Health.CurrentHealth;
                unit.Health.Heal(amount);
                CGameplayStats.Active?.Add("스킬로 준 회복", _owner.Definition.DisplayName, unit.Health.CurrentHealth - previousHealth);

                if (unit == patient)
                {
                    unit.Health.Heal(Settings.FirstAidHeal);
                }
            }

            unit.Stats.ApplyEffect(skill.Effect, _owner);

            if (skill.Kind == EBossSkill.Rally)
            {
                ProtectUnit(unit, skill.Effect.Duration);
            }

            if (skill.CastEffect == null)
            {
                Spark(unit.transform.position, 0.45f, 10);
            }

            Emblem(unit.transform.position, skill.Kind);
            used = true;
        }

        if (used && (Has(ELeaderReward.Clinic) || Has(ELeaderReward.Tower)))
        {
            Buildings(center, radius, skill);
        }

        if (used && Has(ELeaderReward.Medicine))
        {
            _owner.StartCoroutine(Medicine(center, _owner.SpawnVersion));
        }

        if (used && skill.Kind == EBossSkill.Survival && (Has(ELeaderReward.Solo) || Has(ELeaderReward.Comrade)))
        {
            Survival(map, skill);
        }

        if (skill.Kind == EBossSkill.Rally)
        {
            _rageStacks = 0;
            _nextRage = 0;
        }

        float scale = skill.Kind == EBossSkill.Treatment ? radius / skill.Radius : 1;

        if (used && !PlayCast(skill, center, scale))
        {
            Spark(center, radius, 36);
        }

        return used;
    }

    private void Strike(CNavigationScheduler map, SOBossSkill skill, Vector3 center, float radius, bool pulse = true)
    {
        Collect(map, center, radius, false);

        if (skill.CastEffect == null)
        {
            Spark(center, radius, 32);
        }
        else if (pulse)
        {
            PlayCast(skill, center, radius / skill.Radius);
        }

        if (skill.Kind == EBossSkill.Spores && skill.CastEffect == null)
        {
            Spark(center, radius, 16);
        }
        else if (skill.CastEffect == null && _particles != null)
        {
            for (int i = 0; i < 24; i++)
            {
                float angle = i * Mathf.PI / 12;
                Vector3 direction = new(Mathf.Cos(angle), 0.3f + i % 3 * 0.25f, Mathf.Sin(angle));
                _particles.Emit(new ParticleSystem.EmitParams
                {
                    position = center + Vector3.up * 0.3f,
                    velocity = direction * radius * 2,
                    startLifetime = 0.45f,
                    startSize = 0.4f
                }, 1);
            }
        }

        ApplyStrike(skill);

        if (skill.Kind == EBossSkill.Grenade)
        {
            BlastRewards(map, skill, center, radius, Get(EStatType.AttackPower) * skill.AttackPercent * SkillPower * 0.01f);
        }
    }

    private void ApplyStrike(SOBossSkill skill)
    {
        foreach (CUnitManager enemy in _targets)
        {
            enemy.Stats.ApplyEffect(skill.Effect, _owner);

            if (skill.AttackPercent > 0)
            {
                float attack = Get(EStatType.AttackPower) * skill.AttackPercent * SkillPower * 0.01f;
                if (skill.Kind == EBossSkill.Suppression)
                {
                    Suppress(enemy, skill);
                }

                if (_lastPulse && Has(R.Fourth))
                {
                    attack *= Settings.FourthPower * 0.01f;
                }

                if (_lastPulse && Has(R.Finish))
                {
                    attack *= 1 + (enemy.Stats.Milestone ? Settings.FinishBoss : Settings.FinishDamage) * 0.01f;
                }

                Deal(enemy, attack);

                if (_lastPulse && Has(R.Push) && !enemy.Stats.Milestone && enemy.IsAlive)
                {
                    enemy.Navigation.PushAway(_owner.transform.position, Settings.PushDistance);
                }
            }
        }
    }

    private IEnumerator RunSkill(SOBossSkill skill)
    {
        _targets ??= new List<CUnitManager>();
        WaitForSeconds tick = new(0.25f);
        yield return tick;

        if (_template != skill.Particles)
        {
            if (_particles != null)
            {
                Object.Destroy(_particles.gameObject);
            }

            _template = skill.Particles;
            _particles = _template != null ? Object.Instantiate(_template, _owner.transform) : null;
        }

        CCarrotWallet wallet = skill.Kind == EBossSkill.Escort ? Object.FindFirstObjectByType<CCarrotWallet>() : null;
        float engaged = -1;
        float lastContact = float.NegativeInfinity;
        bool fresh = true;

        while (_owner.IsAlive)
        {
            float previousTick = Time.time;
            yield return tick;
            CNavigationScheduler map = CPathableGridHandler.HasInstance ? CPathableGridHandler.Instance.Navigation : null;

            if (map == null || !_owner.IsRegistered)
            {
                continue;
            }

            if (skill.Kind == EBossSkill.Survival)
            {
                YieldSquad(map, skill);
            }

            float elapsed = Time.time - previousTick;

            if (Has(R.Rest))
            {
                TrackMovement();
            }

            if (Has(R.Improvise) && Time.time < _readyAt)
            {
                Collect(map, _owner.transform.position, skill.Range, false);

                if (_targets.Count >= Settings.ImproviseCount)
                {
                    _readyAt -= elapsed * _targets.Count * Settings.ImproviseRate * 0.01f;
                }
            }

            if (skill.Kind == EBossSkill.Adaptation)
            {
                if (Has(R.Study))
                {
                    Study(skill);
                }

                if (NearestEnemy(map, skill.Range) == null)
                {
                    if (!Has(R.Warmup) || Time.time - lastContact >= Settings.WarmupReset)
                    {
                        engaged = -1;
                        fresh = true;
                    }

                    continue;
                }

                lastContact = Time.time;
            }

            if (Time.time < _readyAt || Get(EStatType.Stun) > 0)
            {
                continue;
            }

            float radius = Calculate(EStatType.AreaRadius, skill.Radius);
            bool used = false;

            if (skill.Kind == EBossSkill.Escort)
            {
                int count = Has(ELeaderReward.Mobilize) ? Settings.MobilizeCount : 1;

                for (int i = 0; i < count && Promote(map, skill, wallet); i++)
                {
                    used = true;
                }
            }
            else if (skill.Kind == EBossSkill.Treatment || skill.Kind == EBossSkill.Survival)
            {
                if (skill.Kind == EBossSkill.Treatment ||
                    _owner.Health.CurrentHealth <= _owner.Health.MaximumHealth * skill.HealthThreshold * 0.01f)
                {
                    used = Support(map, skill, radius);
                }
            }
            else
            {
                CUnitManager target = NearestEnemy(map, skill.Range);

                if (target == null)
                {
                    engaged = -1;
                    continue;
                }

                Vector3 point = target.transform.position;

                if (skill.Kind == EBossSkill.Adaptation || skill.Kind == EBossSkill.Rally)
                {
                    if (skill.Kind == EBossSkill.Adaptation && engaged < 0)
                    {
                        engaged = Time.time;
                    }

                    if (skill.Kind == EBossSkill.Adaptation && fresh &&
                        Time.time - engaged < (Has(R.Warmup) ? Settings.WarmupWait : skill.Cooldown))
                    {
                        continue;
                    }

                    used = Support(map, skill, radius);
                    fresh = false;

                    if (Has(R.Study))
                    {
                        Study(skill);
                    }
                }
                else if (skill.Kind == EBossSkill.Spores)
                {
                    float started = Time.time;
                    float end = started + skill.FieldSeconds;
                    _fieldCenter = point;
                    _fieldRadius = radius;
                    _fieldEnd = end;
                    _spawned = 0;

                    if (Has(R.Spread))
                    {
                        _clouds ??= new();
                        CUnitHealth.EnemyDefeated += SpreadOnDeath;
                        _owner.StartCoroutine(SmallClouds(map, skill, _owner.SpawnVersion));
                    }
                    float nextCloud = 0;

                    while (Time.time < end)
                    {
                        bool pulse = Time.time >= nextCloud;
                        if (Has(R.Grow))
                        {
                            float growth = Mathf.Min(Settings.GrowSeconds, Time.time - started);
                            _fieldRadius = radius * Mathf.Min(Settings.GrowCap, 100 + growth * Settings.GrowRate) * 0.01f;
                        }

                        Strike(map, skill, point, _fieldRadius, pulse);
                        SporePulse(map, skill, point, _fieldRadius, false);

                        if (Has(R.Grow) && _castEffect != null)
                        {
                            _castEffect.transform.localScale = skill.CastEffect.transform.localScale *
                                (skill.EffectScale * _fieldRadius / skill.Radius);
                        }

                        if (pulse)
                        {
                            nextCloud = skill.FieldReplayInterval > 0 ? Time.time + skill.FieldReplayInterval : end;
                        }

                        yield return tick;
                    }

                    CUnitHealth.EnemyDefeated -= SpreadOnDeath;

                    if (_castEffect != null)
                    {
                        _castEffect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    }

                    used = true;
                }
                else
                {
                    int pulses = skill.IsFan ? (Has(R.Fourth) ? 4 : 3) : 1;
                    Vector3 aim = point - _owner.transform.position;
                    aim.y = 0;
                    aim = aim.sqrMagnitude > 0.0001f ? aim.normalized : Vector3.forward;

                    for (int i = 0; i < pulses; i++)
                    {
                        Vector3 origin = _owner.transform.position;
                        float angle = skill.Spread(this);
                        float start = Time.time;
                        float sweep = (skill.VisualCount - 1) * skill.TrailInterval;
                        LaunchTrails(skill, map, origin, point, aim, angle, i);

                        // One hit per pass, timed to the central tracer reaching the target.
                        float hitAt = start + sweep * 0.5f + skill.FlightSeconds;

                        while (Time.time < hitAt)
                        {
                            yield return null;
                        }

                        _lastPulse = i == pulses - 1;

                        if (skill.IsFan)
                        {
                            StrikeFan(map, skill, origin, aim, angle);

                            if (_lastPulse && Has(R.Refill))
                            {
                                Refill(map);
                            }
                        }
                        else
                        {
                            Strike(map, skill, point, radius);
                        }

                        float end = start + sweep + (i == pulses - 1 ? skill.FlightSeconds : skill.TrailInterval);

                        while (Time.time < end)
                        {
                            yield return null;
                        }
                    }

                    used = true;
                }
            }

            if (used)
            {
                AfterCast();
                CooldownLength = CooldownFor(skill);
                _readyAt = Time.time + CooldownLength;
            }
        }
    }
}
