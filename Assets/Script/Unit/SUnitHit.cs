using UnityEngine;

internal readonly struct SUnitHit
{
    private readonly SUnitWeaponSettings _settings;
    private readonly float _distance;
    private readonly int _team;
    private readonly float _statusDamage;
    internal float AreaRadius => _settings.AreaRadius;

    public SUnitHit(SUnitWeaponSettings settings, float distance, int team, float statusDamage = 0)
    {
        _settings = settings;
        _distance = distance;
        _team = team;
        _statusDamage = statusDamage;
    }

    private void Damage(CUnitManager target)
    {
        float multiplier = target.Stats.StatusMultiplier(_statusDamage);
        target.Health.ApplyDamage(target.Health.CalculateDamage(_settings, _distance) * multiplier);
    }

    public void Apply(CUnitManager target)
    {
        float radius = AreaRadius;
        Vector3 center = target.transform.position;
        Damage(target);

        if (radius <= 0f)
        {
            return;
        }

        using (UnityEngine.Pool.HashSetPool<CUnitManager>.Get(out System.Collections.Generic.HashSet<CUnitManager> seen))
        {
            foreach (Collider body in Physics.OverlapSphere(center, radius, Physics.AllLayers, QueryTriggerInteraction.Collide))
            {

                if (body.TryGetComponent(out CUnitManager unit) && unit != target && unit.TeamId != _team &&
                    unit.isActiveAndEnabled && unit.IsAlive && seen.Add(unit) &&
                    CNavigationScheduler.PlanarDistanceSquared(center, unit.transform.position) <= radius * radius)
                {
                    Damage(unit);
                }

            }

        }
    }
}
