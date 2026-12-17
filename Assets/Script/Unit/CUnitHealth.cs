using System.Collections;
using UnityEngine;

[DisallowMultipleComponent]
public class CUnitHealth : MonoBehaviour
{
    internal static event System.Action<CUnitManager> EnemyDefeated;
    [SerializeField, Min(0f)] private float _corpseDuration = 3f;
    [SerializeField, Min(0.01f)] private float _sinkDuration = 0.8f;
    [SerializeField, Min(0.01f)] private float _sinkDepth = 2.5f;

    private CUnitManager _unit;
    private Coroutine _corpseRoutine;
    private Coroutine _regeneration;
    private float _lastHitTime;
    private float _rescueReady;
    private float _restRegen;
    private SOUnitDefinition.CLeaderDefense _defense;
    private CUnitCorpseRegistry _registry;
    private Vector2Int _corpseCell;

    public float MaximumHealth { get; private set; } = 100f;
    public float CurrentHealth { get; private set; } = 100f;
    public float Armor { get; private set; }
    public bool IsAlive => CurrentHealth > 0f;

    internal void Initialize(CUnitManager unit, SOUnitDefinition definition)
    {
        StopRegeneration();
        _defense = definition != null && definition.Role == EUnitNavigationRole.Leader ? definition.LeaderDefense : null;
        _unit = unit;
        MaximumHealth = definition != null ? definition.MaximumHealth : 100f;
        CurrentHealth = MaximumHealth;
        Armor = definition != null ? definition.Armor : 0f;
        _lastHitTime = float.NegativeInfinity;
        _rescueReady = 0;
        _restRegen = _defense?.RestRegenPercentPerSecond ?? 0;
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

    internal float CalculateDamage(SUnitWeaponSettings weapon, float distance, float falloffRelief = 0)
    {
        float penetration = weapon.ArmorPenetration;
        float effectiveArmor = Mathf.Max(0f, Armor - penetration);
        float damage = Mathf.Max(penetration, weapon.AttackPower - effectiveArmor);
        float normalizedDistance = weapon.MaximumRange > 0f ? Mathf.Clamp01(distance / weapon.MaximumRange) : 0f;
        float multiplier = weapon.DamageByDistance?.Evaluate(normalizedDistance) ?? 1f;
        if (multiplier < 1)
        {
            multiplier = Mathf.Lerp(multiplier, 1, falloffRelief);
        }

        return damage * Mathf.Max(0f, multiplier);
    }

    public void ApplyDamage(float damage, CUnitManager source = null) => ReceiveDamage(damage, false, source);

    internal void Heal(float amount)
    {
        if (IsAlive && amount > 0)
        {
            CurrentHealth = Mathf.Min(MaximumHealth, CurrentHealth + amount);
            _unit.Stats.CheckEscort();
        }
    }

    private void ReceiveDamage(float damage, bool transferred, CUnitManager source = null)
    {

        if (!IsAlive || _unit == null || _unit.Retreating || !_unit.isActiveAndEnabled || !(damage > 0f))
        {
            return;
        }

        if (!transferred && _unit.Definition != null)
        {
            damage = _unit.Stats.DirectHit(damage, source);
            damage *= 1 - _unit.Stats.Get(EStatType.DamageReduction) * 0.01f;

            if (_unit.Role != EUnitNavigationRole.Enemy)
            {
                damage *= 1 - CRecruitmentBuilding.FortReduction(_unit);
            }

            if (_defense != null && _unit.Role == EUnitNavigationRole.Leader)
            {
                damage = ShareDamage(damage);
            }
        }

        _lastHitTime = Time.time;
        damage = _unit.Stats.Absorb(damage);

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
        _unit.Stats.CheckEscort();

        if (IsAlive)
        {
            TryRegenerate();
            return;
        }

        StopRegeneration();

        if (_unit.Role == EUnitNavigationRole.Enemy)
        {
            if (source != null && source.IsAlive)
            {
                source.Stats.OnDefeat();
            }

            EnemyDefeated?.Invoke(_unit);
        }

        _unit.DisableForDeath();
        int deathState = _unit.Animation != null ? _unit.Animation.PlayDeath() : 0;
        _corpseRoutine = StartCoroutine(WaitThenSink(deathState));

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

            Heal(MaximumHealth * rules.RescueHeal * 0.01f);
        }
    }

    private float ShareDamage(float damage)
    {
        // The incoming damage already includes the leader's armor. Use the pre-hit health tier.
        float health = CurrentHealth * 100f / MaximumHealth;
        int share = health <= _defense.CriticalHealthPercent ? _defense.CriticalSharePercent :
            health <= _defense.GuardHealthPercent ? _defense.GuardSharePercent : 0;

        if (share <= 0)
        {
            return damage;
        }

        CUnitHealth guard = _unit.NearestGuard(_unit.Stats.Get(EStatType.GuardRadius));

        if (guard == null)
        {
            return damage;
        }

        float percent = _unit.Stats.Calculate(EStatType.DamageTransfer, share);
        float absorbed = Mathf.Min(guard.CurrentHealth, damage * percent / 100f);
        guard.ReceiveDamage(absorbed, true);
        return damage - absorbed;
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
            float rate = _defense != null && Time.time - _lastHitTime >= _defense.RestDelaySeconds
                ? _restRegen : _unit.Stats.Get(EStatType.HealthRegen);
            CurrentHealth = Mathf.Min(MaximumHealth, CurrentHealth + MaximumHealth * rate * 0.01f * Time.deltaTime);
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

    private IEnumerator WaitThenSink(int deathState)
    {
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
