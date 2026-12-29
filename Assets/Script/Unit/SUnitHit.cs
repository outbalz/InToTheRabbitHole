using UnityEngine;

internal readonly struct SUnitHit
{
    private readonly SUnitWeaponSettings _settings;
    private readonly float _distance;
    private readonly int _team;
    private readonly CUnitManager _source;
    private readonly int _version;
    private readonly float _honor;
    private readonly CRecruitmentBuilding _post;
    private readonly float _power;
    private readonly float _statusDamage;
    internal float AreaRadius => _settings.AreaRadius;

    public SUnitHit(SUnitWeaponSettings settings, float distance, int team, float statusDamage = 0, CUnitManager source = null,
        CRecruitmentBuilding post = null, float power = 1)
    {
        _settings = settings;
        _distance = distance;
        _team = team;
        _statusDamage = statusDamage;
        _source = source;
        _post = post;
        _power = power * (source != null ? source.Stats.CaptainPower : 1);
        _version = source != null ? source.SpawnVersion : 0;
        _honor = source != null && settings.AreaRadius > 0 ? source.Stats.Honor() : 1;
    }

    private void Damage(CUnitManager target, bool primary)
    {
        if (target.BattleEnded)
        {
            return;
        }

        float multiplier = target.Stats.StatusMultiplier(_statusDamage);
        CUnitManager source = _source != null && _source.SpawnVersion == _version ? _source : null;
        CRecruitmentBuilding home = source != null ? source.Stats.Home : _post;
        float trainingBonus = source != null ? target.Stats.Training(source, _distance) : 0;
        float focus = target.Stats.FocusMultiplier(home, source);
        float penetration = _settings.ArmorPenetration;
        float extra = 0;
        float boost = source == null ? 1 : source.Stats.StudyShot(target, primary, ref penetration, ref extra);
        float baseDamage = target.Health.ResolveArmor(_settings.AttackPower, penetration, false) * boost + extra;
        CGameplayStats.Active?.RangeHit(target, _settings, _distance, baseDamage, trainingBonus);
        float damage = baseDamage * (1f + trainingBonus) * multiplier * _honor * _power * focus;

        if (_post != null && source == null)
        {
            target.Health.ApplyPostDamage(damage, _post.Settlement);
        }
        else
        {
            // Share of post-armor shot power from StudyShot only. Excludes attack speed and other buffs.
            float share = 0;

            if (CGameplayStats.Active != null && source != null && baseDamage > 0 &&
                (boost != 1 || extra != 0 || penetration != _settings.ArmorPenetration))
            {
                float ordinary = target.Health.ArmorDamage(_settings.AttackPower, _settings.ArmorPenetration, out _);
                share = Mathf.Clamp01(1 - ordinary / baseDamage);
            }

            target.Health.ApplyShot(damage, source, share);
            if (!target.IsAlive && source != null && source.IsAlive)
            {
                source.Stats.StudySplash(target);
            }
        }
    }

    public void Apply(CUnitManager target)
    {
        float radius = AreaRadius;
        Vector3 center = target.transform.position;
        Damage(target, true);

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
                    Damage(unit, false);
                }

            }

        }
    }
}
