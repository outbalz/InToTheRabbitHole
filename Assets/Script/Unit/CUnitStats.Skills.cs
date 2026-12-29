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
        Mathf.Max(0.25f, (skill.Cooldown - StudyCooldown(skill.Kind)) * (1 - Get(EStatType.SkillCooldownReduction) * 0.01f));

    [System.Flags]
    internal enum EStatus : ulong
    {
        None = 0,
        Slow = 1UL << (int)EStatType.MoveSpeed,
        ArmorDown = 1UL << (int)EStatType.Armor,
        Stun = 1UL << (int)EStatType.Stun,
        Vulnerable = 1UL << (int)EStatType.DamageReduction,
        Knockback = 1UL << (int)EStatType.Count,
        Other = 1UL << ((int)EStatType.Count + 1)
    }

    // One bit per affected stat, regardless of how many sources applied it.
    private static EStatus HarmfulStat(EStatType stat, float value, EModifierType type)
    {
        float neutral = type == EModifierType.Multiply ? 1f : 0f;

        if (stat == EStatType.Stun)
        {
            return value > neutral ? EStatus.Stun : EStatus.None;
        }

        return value < neutral ? (EStatus)(1UL << (int)stat) : EStatus.None;
    }

    private static EStatus Classify(SOUnitEffect data, bool hostile)
    {
        bool debuff = data.IsDebuff || data.Target == EEffectTarget.EnemyAura;

        if (!hostile && !debuff)
        {
            return EStatus.None;
        }

        EStatus result = EStatus.None;

        foreach (SStatModifier mod in data.Modifiers)
        {
            result |= HarmfulStat(mod.Stat, mod.Value, mod.Type);
        }

        // Suppressed sets movement to zero as part of the stun itself.
        if ((result & EStatus.Stun) != 0)
        {
            result &= ~EStatus.Slow;
        }

        return result == EStatus.None && debuff ? EStatus.Other : result;
    }

    internal EStatus ActiveStatuses()
    {
        float now = Time.time;
        EStatus result = EStatus.None;

        if (_owner != null && _owner.Navigation != null && _owner.Navigation.IsBeingPushed)
        {
            result |= EStatus.Knockback;
        }

        if ((_markEnd > now && _markPercent > 0) || _volleyEnd > now)
        {
            result |= EStatus.Vulnerable;
        }

        if (_bonuses != null)
        {
            foreach (CBonus bonus in _bonuses)
            {
                if (bonus.End > now)
                {
                    result |= HarmfulStat(bonus.Stat, bonus.Value, EModifierType.Flat);
                }
            }
        }

        foreach (CEffect effect in _effects)
        {
            if (effect.Active && effect.Until > now)
            {
                result |= Classify(effect.Data, effect.Source != null && effect.Source.TeamId != _owner.TeamId);
            }
        }

        return result;
    }

    internal float StatusMultiplier(float bonus) =>
        bonus > 0 && ActiveStatuses() != EStatus.None ? 1 + bonus * 0.01f : 1;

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

    private bool HasNearbyLeader(CNavigationScheduler map, float radius)
    {
        foreach (CUnitManager ally in map.RegisteredUnits)
        {
            if (ally == _owner || !ally.CanBeSelected || ally.TeamId != _owner.TeamId ||
                Distance(_owner.transform.position, ally) > radius * radius)
            {
                continue;
            }

            return true;
        }

        return false;
    }

    internal float UnattendedProtection()
    {
        if (Production.UnattendedReduction <= 0 || !CPathableGridHandler.HasInstance ||
            CPathableGridHandler.Instance.Navigation is not CNavigationScheduler map || HasNearbyLeader(map, 10f))
        {
            return 0;
        }

        return Production.UnattendedReduction * .01f;
    }

    private void YieldSquad(CNavigationScheduler map, SOBossSkill skill)
    {
        float radius = skill.IsolationRadius;
        bool alone = !HasNearbyLeader(map, radius);
        bool post = CRecruitmentBuilding.HasOutpost(_owner, radius);

        if (_team.Alone != alone || _team.Holding != post)
        {
            _team.Alone = alone;
            _team.Holding = post;
            RefreshStudies(false);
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

    private IEnumerable<CUnitManager> PromotionOrder(CNavigationScheduler map)
    {
        CUnitManager first = _team.Newcomer;
        if (Valid(first) && first.SpawnVersion == _training.LastVersion && first.Leader == _owner)
        {
            yield return first;
        }

        foreach (CUnitManager member in map.RegisteredUnits)
        {
            if (member != null && member.Leader == _owner)
            {
                yield return member;
            }
        }

        if (Has(R.Everyone))
        {
            foreach (CUnitManager member in map.RegisteredUnits)
            {
                if (member != null && member.Leader != _owner)
                {
                    yield return member;
                }
            }
        }
    }

    private bool Promote(CNavigationScheduler map, SOBossSkill skill, CCarrotWallet wallet)
    {
        if (wallet == null || skill.Effect == null)
        {
            return false;
        }

        foreach (CUnitManager unit in PromotionOrder(map))
        {
            bool guest = !unit.IsMedic && Has(ELeaderReward.Everyone) && unit.TeamId == _owner.TeamId && unit.Role == EUnitNavigationRole.Support &&
                Distance(_owner.transform.position, unit) <= Settings.EveryoneRadius * Settings.EveryoneRadius;

            if ((!guest && unit.Leader != _owner) || !Valid(unit) || unit.Stats.Find(skill.Effect, unit) != null)
            {
                continue;
            }

            int price = _training.Free ? 0 : Mathf.Max(0, skill.CarrotCost - (_hall?.Rank(21) ?? 0));
            if (price > 0 && !wallet.TrySpend(price, "스킬"))
            {
                return false;
            }

            if (_hall != null && _hall.Rank(40) > 0)
            {
                unit.Stats.HealWithOverflow(40, 8, Tag(40));
            }

            if (guest && unit.Leader != _owner)
            {
                unit.Stats.ResearchBarrier(8, 50, 6, Tag(RewardStudies[(int)ELeaderReward.Everyone]));
            }

            unit.Stats.ApplyEffect(skill.Effect, _owner);
            CEffect promotion = unit.Stats.Find(skill.Effect, unit);

            if (promotion != null)
            {
                promotion.PromotionCost = price;
            }

            if (_hall != null)
            {
                _training.Free = false;
                if (unit.Stats._training.Until > Time.time)
                {
                    unit.Stats.ResearchBarrier(7,35,6, Tag(46));
                }
                EscortCall();
                GuardRoll();
            }

            if (!PlayCast(skill, unit.transform.position))
            {
                Spark(unit.transform.position, 0.7f, 24);
            }

            Emblem(unit.transform.position);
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

    private void Emblem(Vector3 point)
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

            mark.position = top + offset + Vector3.up * (0.5f - Mathf.Abs(x));
            _particles.Emit(mark, 1);
            mark.position -= Vector3.up * 0.32f;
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

            if (!Has(ELeaderReward.FirstAid))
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
                float baseHeal = amount;

                if (skill.Kind == EBossSkill.Treatment && _hall != null)
                {
                    amount += _hall.Value(37, 5, 10, 15);
                }

                if (Has(ELeaderReward.Prevent))
                {
                    Prevention(unit, amount);
                }

                if (skill.Kind == EBossSkill.Survival && _hall != null && _hall.Rank(39) > 0)
                {
                    amount = _hall.Value(39, 70, 85, 100) + _hall.Rank(51) * 8;
                    unit.Stats.ResearchBarrier(7, Mathf.Max(0, amount * unit.Stats.HealingFactor - unit.Health.MaximumHealth + unit.Health.CurrentHealth), 5, Tag(39));
                }

                float previousHealth = unit.Health.CurrentHealth;
                if (CGameplayStats.Active != null && amount > baseHeal)
                {
                    float factor = unit.Stats.HealingFactor;
                    float bonus = (amount - baseHeal) * factor;
                    float room = Mathf.Max(0, unit.Health.MaximumHealth - previousHealth - baseHeal * factor);
                    CGameplayStats.Active.StudyHealing(Tag(skill.Kind == EBossSkill.Treatment ? 37 : 39),
                        bonus, Mathf.Min(room, bonus));
                }
                unit.Health.Heal(amount);
                CGameplayStats.Active?.Add("스킬로 준 회복", _owner.Definition.DisplayName, unit.Health.CurrentHealth - previousHealth);

                if (unit == patient)
                {
                    unit.Stats._training.Triage = _hall.Rank(45)>0 ? Time.time+3 : 0;
                    unit.Stats.HealWithOverflow(_hall.Value(39, 30, 45, 60), 6, Tag(39));
                }
            }

            if (skill.Kind == EBossSkill.Adaptation && _hall != null)
            {
                unit.Health.Heal(_hall.Value(36, 3, 5, 7, 1) + _hall.Value(41, 10, 16, 22, 2), Combined("현장 적용 회복"));
            }

            unit.Stats.ApplyEffect(skill.Effect, _owner);
            SupportStudy(unit, skill);

            if (skill.Kind == EBossSkill.Rally)
            {
                ProtectUnit(unit, skill.Effect.Duration + (_hall?.Value(39,1,1.5f,2) ?? 0));
            }

            if (skill.Kind is not (EBossSkill.Treatment or EBossSkill.Survival))
            {
                if (skill.CastEffect == null)
                {
                    Spark(unit.transform.position, 0.45f, 10);
                }

                Emblem(unit.transform.position);
            }

            used = true;
        }

        if (used && _hall != null && skill.Kind is EBossSkill.Treatment or EBossSkill.Survival)
        {
            ResearchBarrier(4, skill.Kind == EBossSkill.Treatment ? _hall.Value(36, 25, 40, 55) : _hall.Value(36, 30, 45, 60) + 8*_hall.Rank(51),
                skill.Kind == EBossSkill.Treatment ? 6 : 5, Tag(36));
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
            _training.Rage = false;
            CoverLowest();
            _rageStacks = 0;
            _nextRage = 0;
        }

        float scale = skill.Kind == EBossSkill.Treatment ? radius / skill.Radius : 1;

        if (used)
        {
            CSoundManager.Play(CSoundManager.Bank?.CastSound(skill.Kind), center, skillHit: true);
        }

        if (used && !PlayCast(skill, center, scale))
        {
            Spark(center, radius, 36);
        }

        return used;
    }

    private void Strike(CNavigationScheduler map, SOBossSkill skill, Vector3 center, float radius, bool pulse = true)
    {
        PlayImpact(skill, center, radius, pulse);
        Collect(map, center, radius, false);
        _impact = center;
        ApplyStrike(skill);

        if (skill.Kind == EBossSkill.Grenade && !_owner.BattleEnded)
        {
            BlastRewards(map, skill, center, radius, Get(EStatType.AttackPower) * StudyAttack(skill) * SkillPower * 0.01f);
        }
    }

    private void PlayImpact(SOBossSkill skill, Vector3 center, float radius, bool pulse)
    {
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
    }

    private void ApplyStrike(SOBossSkill skill)
    {
        OpenVolley(skill);
        foreach (CUnitManager enemy in _targets)
        {
            if (_owner.BattleEnded)
            {
                break;
            }

            // A hit cannot exploit the debuff it is about to apply.
            float statusMultiplier = skill.AttackPercent > 0 ? enemy.Stats.StatusMultiplier(Get(EStatType.StatusDamage)) : 1f;
            enemy.Stats.ApplyEffect(skill.Effect, _owner);

            if (skill.AttackPercent > 0)
            {
                float attack = Get(EStatType.AttackPower) * StudyAttack(skill) * SkillPower * 0.01f;
                VolleyHit(skill, enemy, ref attack);
                if (!enemy.IsAlive)
                {
                    continue;
                }

                if (skill.Kind == EBossSkill.Suppression)
                {
                    Suppress(enemy, skill);
                }

                if (_lastPulse && Has(R.Fourth))
                {
                    attack *= 1.1f;
                }

                if (_lastPulse && Has(R.Finish))
                {
                    attack *= 1 + (enemy.Stats.Milestone ? Settings.FinishBoss : Settings.FinishDamage) * 0.01f + .03f * _hall.Rank(51);
                }

                if (_lastPulse && Has(R.Push) && !enemy.Stats.Milestone && enemy.IsAlive)
                {
                    enemy.Navigation.PushAway(_owner.transform.position, _hall.Value(41, 1, 1.5f, 2), true);
                }

                Deal(enemy, attack, statusMultiplier);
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

            if (_owner.BattleEnded)
            {
                yield break;
            }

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
                Collect(map, _owner.transform.position, skill.Range + StudyReach(skill.Kind), false);

                if (_targets.Count >= Settings.ImproviseCount)
                {
                    _readyAt -= elapsed * _targets.Count * Settings.ImproviseRate * 0.01f;
                }
            }

            if (skill.Kind == EBossSkill.Adaptation)
            {
                if (_hall != null && _hall.FieldStudy)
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

            if (skill.Kind == EBossSkill.Survival && _hall?.Rank(49)>0 && _training.Recast > Time.time &&
                Time.time >= _training.Save && HealthPercent(_owner) <= 30)
            {
                _training.Save = Time.time + 45;
                _training.Recast = 0;
                _readyAt = 0;
            }
            if (Time.time < _readyAt || Get(EStatType.Stun) > 0)
            {
                continue;
            }

            float radius = Calculate(EStatType.AreaRadius, skill.Radius + StudyArea(skill.Kind));
            bool used = false;

            if (skill.Kind == EBossSkill.Escort)
            {
                if (_hall?.Rank(49)>0 && Engaged && Time.time >= _training.Next && _team.Guards == _team.Survivors)
                {
                    GuardRoll();
                }

                int count = Has(ELeaderReward.Mobilize) ? Settings.MobilizeCount : 1;

                for (int i = 0; i < count && Promote(map, skill, wallet); i++)
                {
                    used = true;
                }

                if (used)
                {
                    CSoundManager.Play(CSoundManager.Bank?.CastSound(skill.Kind), _owner.transform.position, skillHit: true);
                }
            }
            else if (skill.Kind == EBossSkill.Treatment || skill.Kind == EBossSkill.Survival)
            {
                if (skill.Kind == EBossSkill.Treatment ||
                    _owner.Health.CurrentHealth <= _owner.Health.MaximumHealth * (_hall != null && _hall.Rank(39) > 0 ? _hall.Value(39, 40, 45, 55) : skill.HealthThreshold) * 0.01f)
                {
                    used = Support(map, skill, radius);
                }
            }
            else
            {
                CUnitManager target = NearestEnemy(map, skill.Range + StudyReach(skill.Kind));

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

                    _training.Warmup = fresh && Has(R.Warmup);
                    if (_training.Warmup)
                    {
                        _training.Opening = 3 * _hall.Rank(45);
                    }
                    used = Support(map, skill, radius);
                    _training.Warmup = false;
                    fresh = false;

                    if (_hall != null && _hall.FieldStudy)
                    {
                        Study(skill);
                    }
                }
                else if (skill.Kind == EBossSkill.Spores)
                {
                    CSoundManager.Play(CSoundManager.Bank?.CastSound(skill.Kind), point, skillHit: true);
                    float started = Time.time;
                    float end = started + skill.FieldSeconds + (_hall?.Value(36, 1, 1.5f, 2) ?? 0);
                    _fieldCenter = point;
                    _fieldRadius = radius;
                    _fieldEnd = end;
                    _spawned = 0;
                    _overgrown = false;
                    _packedAt = 0;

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

                        if (!_owner.BattleEnded)
                        {
                            Strike(map, skill, point, _fieldRadius, pulse);
                            SporePulse(map, skill, point, _fieldRadius, false);
                        }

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
                        _castEffect.Stop(true, _owner.BattleEnded
                            ? ParticleSystemStopBehavior.StopEmitting
                            : ParticleSystemStopBehavior.StopEmittingAndClear);
                    }

                    used = true;
                }
                else
                {
                    int pulses = skill.IsFan ? (Has(R.Fourth) ? 4 : 3) : 1;
                    Vector3 aim = point - _owner.transform.position;
                    aim.y = 0;
                    aim = aim.sqrMagnitude > 0.0001f ? aim.normalized : Vector3.forward;

                    _suppressed?.Clear();
                    for (int i = 0; i < pulses && !_owner.BattleEnded; i++)
                    {
                        Vector3 origin = _owner.transform.position;
                        float angle = skill.Spread(this);
                        float start = Time.time;
                        float sweep = (skill.VisualCount - 1) * skill.TrailInterval;
                        LaunchTrails(skill, map, origin, point, aim, angle, i);
                        float nextShot = start;

                        // Sound every third tracer, skipping missed beats on slow frames.
                        void PlaySweep()
                        {
                            float now = Time.time;

                            if (skill.Kind == EBossSkill.Suppression && now >= nextShot && (now < start + sweep || nextShot == start))
                            {
                                CSoundManager.Play(CSoundManager.Bank?.CastSound(skill.Kind), origin, skillHit: true);
                                float beat = Mathf.Max(.075f, skill.TrailInterval * 3);
                                nextShot = start + (Mathf.Floor((now - start + .001f) / beat) + 1) * beat;
                            }
                        }

                        // One hit per pass, timed to the central tracer reaching the target.
                        float hitAt = start + sweep * 0.5f + skill.FlightSeconds;

                        while (Time.time < hitAt)
                        {
                            PlaySweep();
                            yield return null;
                        }

                        if (_owner.BattleEnded)
                        {
                            // A grenade already in flight still lands, without a new hit or attack sound.
                            if (skill.Kind == EBossSkill.Grenade)
                            {
                                PlayImpact(skill, point, radius, true);
                            }

                            yield break;
                        }

                        _pulseIndex = i;
                        _lastPulse = i == pulses - 1;

                        if (skill.IsFan)
                        {
                            if (skill.Kind == EBossSkill.Burst)
                            {
                                CSoundManager.Play(CSoundManager.Bank?.CastSound(skill.Kind), origin, skillHit: true);
                            }

                            StrikeFan(map, skill, origin, aim, angle);

                            if (_lastPulse && Has(R.Refill))
                            {
                                Refill(map);
                            }
                        }
                        else
                        {
                            CSoundManager.Play(CSoundManager.Bank?.Grenade, point, skillHit: true);
                            Strike(map, skill, point, radius);
                        }

                        if (_lastPulse && skill.Kind == EBossSkill.Suppression)
                        {
                            FinishSuppression(skill);
                        }

                        float end = start + sweep + (i == pulses - 1 ? skill.FlightSeconds : skill.TrailInterval);

                        while (Time.time < end)
                        {
                            PlaySweep();
                            yield return null;
                        }
                    }

                    used = true;
                }
            }

            if (used && !_owner.BattleEnded)
            {
                AfterCast();
                CooldownLength = CooldownFor(skill);
                _readyAt = Time.time + CooldownLength;
            }
        }
    }
}
