using System.Collections;
using UnityEngine;

[DisallowMultipleComponent]
public class CUnitHealth : MonoBehaviour
{
    [SerializeField, Min(0f)] private float _corpseDuration = 3f;
    [SerializeField, Min(0.01f)] private float _sinkDuration = 0.8f;
    [SerializeField, Min(0.01f)] private float _sinkDepth = 2.5f;

    private CUnitManager _unit;
    private Coroutine _corpseRoutine;
    private CUnitCorpseRegistry _registry;
    private Vector2Int _corpseCell;

    public float MaximumHealth { get; private set; } = 100f;
    public float CurrentHealth { get; private set; } = 100f;
    public float Armor { get; private set; }
    public bool IsAlive => CurrentHealth > 0f;

    internal void Initialize(CUnitManager unit, SOUnitDefinition definition)
    {
        _unit = unit;
        MaximumHealth = definition != null ? definition.MaximumHealth : 100f;
        CurrentHealth = MaximumHealth;
        Armor = definition != null ? definition.Armor : 0f;
    }

    internal float CalculateDamage(SUnitWeaponSettings weapon, float distance)
    {
        float penetration = weapon.ArmorPenetration;
        float effectiveArmor = Mathf.Max(0f, Armor - penetration);
        float damage = Mathf.Max(penetration, weapon.AttackPower - effectiveArmor);
        float normalizedDistance = weapon.MaximumRange > 0f ? Mathf.Clamp01(distance / weapon.MaximumRange) : 0f;
        float multiplier = weapon.DamageByDistance?.Evaluate(normalizedDistance) ?? 1f;
        return damage * Mathf.Max(0f, multiplier);
    }

    public void ApplyDamage(float damage)
    {

        if (!IsAlive || _unit == null || !_unit.isActiveAndEnabled || !(damage > 0f))
        {
            return;
        }

        CurrentHealth = Mathf.Max(0f, CurrentHealth - damage);

        if (IsAlive)
        {
            return;
        }

        _unit.DisableForDeath();
        int deathState = _unit.Animation != null ? _unit.Animation.PlayDeath() : 0;
        _corpseRoutine = StartCoroutine(WaitThenSink(deathState));

        if (CPathableGridHandler.HasInstance)
        {
            CPathableGridHandler.Instance.TrackCorpse(this);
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
        UntrackCorpse();

        if (_corpseRoutine != null)
        {
            StopCoroutine(_corpseRoutine);
            _corpseRoutine = null;
        }

    }
}
