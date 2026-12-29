using System.Collections;
using UnityEngine;

[DisallowMultipleComponent]
public class CUnitHealth : MonoBehaviour
{
    internal static event System.Action<CUnitManager> EnemyDefeated;
    internal static event System.Action AllyDown;
    internal static event System.Action<CUnitManager> SupportFell;
    [SerializeField, Min(0f)] private float _corpseDuration = 3f;
    [SerializeField, Min(0.01f)] private float _sinkDuration = 0.8f;
    [SerializeField, Min(0.01f)] private float _sinkDepth = 2.5f;

    private CUnitManager _unit;
    private float _nextHealingVisual;
    private Coroutine _corpseRoutine;
    private Coroutine _regeneration;
    private float _lastHitTime;
    private float _rescueReady;
    private float _restRegen;
    private SOUnitDefinition.CLeaderDefense _defense;
    private float _protectionEnd;
    private float _fadeStart;
    private CUnitCorpseRegistry _registry;
    private Vector2Int _corpseCell;

    public float MaximumHealth { get; private set; } = 100f;
    public float CurrentHealth { get; private set; } = 100f;
    public float Armor { get; private set; }
    public bool IsAlive => CurrentHealth > 0f;

    private double _born;
    private double _firstLoss;
    internal bool PaidSlotReplacement;
    private float _charge, _kitTime, _kitRate;
    private bool _packed;

    internal void TickKit(SOSettlementRules.CFrontLine rules, bool covered, float elapsed)
    {
        if (rules == null || rules.Kit <= 0)
        {
            _charge = _kitTime = 0;
            _packed = false;
            return;
        }

        if (covered)
        {
            _charge += elapsed;

            if (_charge >= rules.Charge)
            {
                _packed = true;
            }
        }
        else
        {
            _charge = 0;

            if (_packed && _kitTime <= 0 && CurrentHealth < MaximumHealth &&
                CurrentHealth <= MaximumHealth * rules.Trigger * .01f)
            {
                _packed = false;
                _kitTime = Mathf.Max(.1f, rules.HealTime);
                _kitRate = rules.Kit / _kitTime;
                CGameplayStats.Active?.Add("구급품 사용", _unit.Definition.DisplayName, 1);
            }
        }

        if (_kitTime > 0)
        {
            float step = Mathf.Min(elapsed, _kitTime);
            _kitTime -= step;
            float before = CurrentHealth;
            Heal(_kitRate * step);
            CGameplayStats.Active?.Add("구급품 실회복", _unit.Definition.DisplayName, CurrentHealth - before);
        }
    }


    internal void Initialize(CUnitManager unit, SOUnitDefinition definition)
    {
        StopRegeneration();
        _defense = definition != null && definition.Role == EUnitNavigationRole.Leader ? definition.LeaderDefense : null;
        _unit = unit;
        PaidSlotReplacement = false;
        _packed = false;
        _charge = _kitTime = _kitRate = 0;
        _born = Time.timeAsDouble;
        _firstLoss = -1;
        MaximumHealth = definition != null ? definition.MaximumHealth : 100f;
        CurrentHealth = MaximumHealth;
        Armor = definition != null ? definition.Armor : 0f;
        _lastHitTime = float.NegativeInfinity;
        _rescueReady = 0;
        _protectionEnd = 0f;
        _nextHealingVisual = 0;
        _fadeStart = float.PositiveInfinity;
        _restRegen = _defense?.RestRegenPercentPerSecond ?? 0;
    }

    internal void ProtectOnRespawn()
    {
        if (_defense != null)
        {
            _protectionEnd = Time.time + _defense.RespawnSeconds;
        }
    }

    internal void OnFirstShot(float now)
    {
        if (now < _protectionEnd && float.IsPositiveInfinity(_fadeStart))
        {
            _fadeStart = now;
            _protectionEnd = Mathf.Min(_protectionEnd, now + _defense.RespawnFade);
        }
    }

    private float RespawnReduction(float now)
    {
        if (now >= _protectionEnd)
        {
            return 0f;
        }

        float strength = now < _fadeStart ? 1f : Mathf.InverseLerp(_protectionEnd, _fadeStart, now);
        return strength * Mathf.Clamp01(_defense.RespawnReduction * 0.01f);
    }

    internal void RefreshStats(uint changed)
    {
        if ((changed & (1u << (int)EStatType.MaximumHealth)) != 0)
        {
            float maximum = _unit.Stats.Get(EStatType.MaximumHealth);
            CurrentHealth = CurrentHealth / MaximumHealth * maximum;
            MaximumHealth = maximum;
        }

        if ((changed & (1u << (int)EStatType.Armor)) != 0)
        {
            Armor = _unit.Stats.Get(EStatType.Armor);
        }

        if ((changed & (1u << (int)EStatType.HealthRegen)) != 0)
        {
            _restRegen = _unit.Stats.Calculate(EStatType.HealthRegen, _defense?.RestRegenPercentPerSecond ?? 0);
            TryRegenerate();
        }
    }

    // Armor already includes flat debuffs for display. Only the pre-debuff armor is penetrated.
    internal float ResolveArmor(float power, float penetration, bool skill)
    {
        float damage = ArmorDamage(power, penetration, out float extra);
        CGameplayStats.Active?.ArmorHit(_unit.Role == EUnitNavigationRole.Enemy, skill, penetration, damage,
            extra);
        return damage;
    }

    internal float ArmorDamage(float power, float penetration, out float extra)
    {
        float reduction = _unit.Stats.ArmorReduction;
        float remaining = (Armor + reduction) * Mathf.Max(0f, 100f - penetration) * 0.01f - reduction;
        float overflow = penetration > 100f ? power * (penetration - 100f) * 0.01f * CUnitFactory.OverflowFactor : 0f;
        float damage = Mathf.Max(1f, power - remaining + overflow);
        extra = overflow > 0f ? damage - Mathf.Max(1f, power - remaining) : 0f;
        return damage;
    }

    public void ApplyDamage(float damage, CUnitManager source = null) => ReceiveDamage(damage, false, source);

    internal void KeepHealth(float value) => CurrentHealth = Mathf.Min(value, MaximumHealth);

    internal void ApplyStudyDamage(float damage, CUnitManager source, SStudyTag study) =>
        ReceiveDamage(damage, false, source, study: study);

    internal void ApplyShot(float damage, CUnitManager source, float bonusShare) =>
        ReceiveDamage(damage, false, source, shotShare: bonusShare);

    internal void Heal(float amount, SStudyTag study = default)
    {
        if (IsAlive && amount > 0)
        {
            float previous = CurrentHealth;
            float offered = amount * _unit.Stats.HealingFactor;
            CurrentHealth = Mathf.Min(MaximumHealth, CurrentHealth + offered);
            CGameplayStats.Active?.StudyHealing(study, offered, CurrentHealth - previous);
            TrackHealing(previous);
            _unit.Stats.CheckEscort();
        }
    }

    private void TrackHealing(float previous)
    {
        if (CurrentHealth > previous && _unit.Definition != null)
        {
            if (Time.time >= _nextHealingVisual)
            {
                _nextHealingVisual = Time.time + 1.35f + (GetInstanceID() & 7) * .08f;
                CCombatParticles.Heal(_unit);
            }

            CGameplayStats.Active?.Add("받은 회복", _unit.Definition.DisplayName, CurrentHealth - previous);
        }
    }

    internal void ApplyPostDamage(float damage, CSettlement town) => ReceiveDamage(damage, false, null, true, town);

    private void ReceiveDamage(float damage, bool transferred, CUnitManager source = null, bool post = false, CSettlement town = null, CUnitManager sharedSource = null,
        SStudyTag study = default, float shotShare = 0)
    {

        if (!IsAlive || _unit == null || _unit.BattleEnded || !_unit.isActiveAndEnabled || !(damage > 0f))
        {
            return;
        }

        if (!transferred && _unit.Definition != null)
        {
            damage = _unit.Stats.StudyHit(damage, source);
            damage = _unit.Stats.DirectHit(damage, source);
            damage *= 1 - _unit.Stats.Get(EStatType.DamageReduction) * 0.01f;

            if (_unit.Role != EUnitNavigationRole.Enemy)
            {
                damage *= 1 - CRecruitmentBuilding.FortReduction(_unit);

                if (_unit.Stats.Home is CRecruitmentBuilding house && house.IsHouse)
                {
                    damage *= house.ResidentDamageScale(_unit);
                }

                if (_unit.Stats.Production.UnattendedReduction > 0)
                {
                    float prevented = damage * _unit.Stats.UnattendedProtection();
                    damage -= prevented;

                    if (prevented > 0)
                    {
                        CGameplayStats.Active?.Add("내가 없더라도 경감량", _unit.IsMedic ? "의무병" : "주택 부하", prevented);
                    }
                }
            }

            if (_defense != null && _unit.Role == EUnitNavigationRole.Leader)
            {
                string leader = _unit.Definition.DisplayName;
                float incoming = Mathf.Max(0f, damage);
                float prevented = incoming * RespawnReduction(Time.time);
                float afterProtection = incoming - prevented;
                damage = ShareDamage(afterProtection, source);
                CGameplayStats stats = CGameplayStats.Active;
                stats?.Add("대장 직접 피격 횟수", leader, 1);
                stats?.Add("대장 직접 피격량", leader, incoming);
                stats?.Add("부활 보호 경감량", leader, prevented);
                stats?.Add("대장 피해 분담량", leader, afterProtection - damage);
                stats?.Add("대장 분담 후 피해", leader, damage);
            }
        }

        float beforeHit = CurrentHealth;
        _lastHitTime = Time.time;
        damage = _unit.Stats.Absorb(damage);

        if (_unit.Role == EUnitNavigationRole.Leader && _unit.Stats.Home is CRecruitmentBuilding hall)
        {
            damage = hall.CrisisDamage(damage, CurrentHealth, MaximumHealth);
        }

        damage = _unit.Stats.StudyGuard(damage, CurrentHealth);
        if (damage >= CurrentHealth && _unit.Stats.TryResearchSave(CurrentHealth, out float restore, out SStudyTag rescue))
        {
            CurrentHealth = 1;
            CGameplayStats.Active?.StudySaved(rescue);
            Heal(restore, rescue);
            damage = 0;
        }

        if (!transferred && damage >= CurrentHealth && _unit.Role != EUnitNavigationRole.Enemy &&
            Time.time >= _rescueReady && CRecruitmentBuilding.Rescue(_unit) is CFacilityRewards rules)
        {
            CurrentHealth = Mathf.Min(MaximumHealth, rules.RescueLife);
            _rescueReady = Time.time + rules.RescueLock;
            StartCoroutine(EmergencyCare(_unit.SpawnVersion, rules));
        }
        else
        {
            CurrentHealth = Mathf.Max(0f, CurrentHealth - damage);
        }
        float loss = Mathf.Max(0, beforeHit - CurrentHealth);

        if (loss > 0)
        {
            CGameplayStats.Active?.SquadHit(_unit, source, loss, study, shotShare);
        }

        if (loss > 0 && CurrentHealth > 0)
        {
            _unit.Stats.StudyWounded();
        }
        if (loss > 0 && _firstLoss < 0)
        {
            _firstLoss = Time.timeAsDouble;
        }

        CGameplayStats.Active?.Hit(_unit, source, loss, post, town, sharedSource);

        if (loss > 0 && !IsAlive)
        {
            CGameplayStats.Active?.LifeEnded(_unit, Time.timeAsDouble - _born, Time.timeAsDouble - _firstLoss);
        }

        if (!_unit.IsMedic && _unit.Role == EUnitNavigationRole.Support && _unit.Definition != null)
        {
            CGameplayStats.Active?.Add(transferred ? "부하 분담 체력 손실" : "부하 직접 체력 손실",
                _unit.Definition.DisplayName, loss);
        }

        _unit.Stats.CheckEscort();

        if (IsAlive)
        {
            TryRegenerate();
            return;
        }

        if (!_unit.IsMedic && _unit.Role == EUnitNavigationRole.Support && _unit.Definition != null)
        {
            SupportFell?.Invoke(_unit);
            CGameplayStats.Active?.SupportDeath(_unit, Time.timeAsDouble - _born, PaidSlotReplacement);
            CGameplayStats.Active?.Add("전사 부하 생존초 합계", _unit.Definition.DisplayName, Time.timeAsDouble - _born);
        }

        _unit.Stats.StudyLoss(source);
        StopRegeneration();

        if (_unit.Role == EUnitNavigationRole.Enemy)
        {
            if (source != null && source.IsAlive)
            {
                source.Stats.OnDefeat();
            }

            EnemyDefeated?.Invoke(_unit);
        }
        else
        {
            AllyDown?.Invoke();
        }

        // Release occupancy and combat immediately. Only the visible fall waits for the impact.
        CUnitMovementCotroller movement = _unit.Movement;
        bool pushed = movement != null && movement.Pushing;
        Vector3 end = pushed ? movement.PushDestination : transform.position;
        float delay = pushed ? movement.PushRemaining : _unit.Animation != null ? _unit.Animation.RecoilRemaining : 0;
        _unit.DisableForDeath();
        _corpseRoutine = StartCoroutine(WaitThenSink(end, delay));

        if (CPathableGridHandler.HasInstance)
        {
            CPathableGridHandler.Instance.TrackCorpse(this);
        }

    }

    private IEnumerator EmergencyCare(int version, CFacilityRewards rules)
    {
        for (int i = 0; i < rules.RescueTicks; i++)
        {
            yield return new WaitForSeconds(1);

            if (!IsAlive || version != _unit.SpawnVersion)
            {
                yield break;
            }

            Heal(rules.RescueHeal);
        }
    }

    private float ShareDamage(float damage, CUnitManager attacker)
    {
        // The incoming damage already includes the leader's armor. Use the pre-hit health tier.
        float health = CurrentHealth * 100f / MaximumHealth;
        int share = health <= _defense.CriticalHealthPercent ? _defense.CriticalSharePercent :
            health <= _defense.GuardHealthPercent ? _defense.GuardSharePercent :
            health <= _defense.EarlyGuardHealthPercent ? _defense.EarlyGuardSharePercent : 0;

        if (share <= 0)
        {
            return damage;
        }

        float radius = _unit.Stats.Get(EStatType.GuardRadius);
        float remaining = damage * Mathf.Clamp01(_unit.Stats.Calculate(EStatType.DamageTransfer, share) * 0.01f);
        CUnitHealth first = null;
        CUnitHealth second = null;

        for (int i = 0; i < 3 && remaining > 0f; i++)
        {
            CUnitHealth guard = _unit.NearestGuard(radius, first, second);

            if (guard == null)
            {
                break;
            }

            float absorbed = Mathf.Min(guard.CurrentHealth, remaining);
            remaining -= absorbed;
            damage -= absorbed;
            second = first;
            first = guard;
            guard.ReceiveDamage(absorbed, true, sharedSource: attacker);
        }

        return Mathf.Max(0f, damage);
    }

    private void TryRegenerate()
    {
        if (_regeneration == null && IsAlive && _unit.isActiveAndEnabled && CurrentHealth < MaximumHealth &&
            (_restRegen > 0 || _unit.Stats.Get(EStatType.HealthRegen) > 0))
        {
            _regeneration = StartCoroutine(Regenerate());
        }
    }

    private IEnumerator Regenerate()
    {
        while (IsAlive && CurrentHealth < MaximumHealth && _unit.isActiveAndEnabled &&
            (_restRegen > 0 || _unit.Stats.Get(EStatType.HealthRegen) > 0))
        {
            yield return null;
            float rate = _defense != null && (_unit.Stats.RestStudy || Time.time - _lastHitTime >= _defense.RestDelaySeconds)
                ? _restRegen : _unit.Stats.Get(EStatType.HealthRegen);
            float previous = CurrentHealth;
            CurrentHealth = Mathf.Min(MaximumHealth, CurrentHealth + MaximumHealth * rate * 0.01f * Time.deltaTime);
            TrackHealing(previous);
        }

        _regeneration = null;
    }

    private void StopRegeneration()
    {
        if (_regeneration != null)
        {
            StopCoroutine(_regeneration);
            _regeneration = null;
        }
    }

    internal void TrackCorpse(CUnitCorpseRegistry registry, Vector2Int cell)
    {
        _registry = registry;
        _corpseCell = cell;
    }

    internal void BeginSinking()
    {
        UntrackCorpse();

        if (_corpseRoutine != null)
        {
            StopCoroutine(_corpseRoutine);
        }

        _corpseRoutine = StartCoroutine(Sink(Mathf.Min(_sinkDuration, 0.25f)));
    }

    private IEnumerator WaitThenSink(Vector3 end, float delay)
    {
        if (delay > 0)
        {
            Vector3 start = transform.position;
            float until = Time.time + delay;

            while (Time.time < until)
            {
                float t = Mathf.Clamp01((until - Time.time) / delay);
                transform.position = Vector3.Lerp(end, start, t * t);
                yield return null;
            }

            transform.position = end;
        }

        int deathState = _unit.Animation != null ? _unit.Animation.PlayDeath() : 0;
        yield return null;

        while (deathState != 0 && _unit.Animation.IsDeathAnimationPlaying(deathState))
        {
            yield return null;
        }

        yield return new WaitForSeconds(_corpseDuration);
        UntrackCorpse();
        yield return Sink(_sinkDuration);
    }

    private IEnumerator Sink(float duration)
    {
        Vector3 origin = transform.position;
        float startedAt = Time.time;
        float progress = 0f;

        while (progress < 1f)
        {
            yield return null;
            progress = Mathf.Clamp01((Time.time - startedAt) / duration);
            transform.position = origin + Vector3.down * (_sinkDepth * Mathf.SmoothStep(0f, 1f, progress));
        }

        _corpseRoutine = null;

        if (!CUnitObjectPool.HasInstance || !CUnitObjectPool.Instance.TryReturnToPool(_unit))
        {
            Destroy(gameObject);
        }

    }

    private void UntrackCorpse()
    {
        _registry?.Remove(_corpseCell);
        _registry = null;
    }

    private void OnDisable()
    {
        StopRegeneration();
        UntrackCorpse();

        if (_corpseRoutine != null)
        {
            StopCoroutine(_corpseRoutine);
            _corpseRoutine = null;
        }

    }
}
