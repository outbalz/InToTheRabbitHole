using System.Collections;
using UnityEngine;
using R = ELeaderReward;

public sealed partial class CUnitStats
{
    private void Prevention(CUnitManager unit, float amount)
    {
        CUnitStats stats = unit.Stats;
        float maximum = unit.Health.MaximumHealth;
        float excess = Mathf.Max(0, amount - (maximum - unit.Health.CurrentHealth));

        if (excess > 0)
        {
            float existing = stats._barrierEnd > Time.time ? stats._barrier : 0;
            float available = Mathf.Max(0, Settings.BarrierCap - existing);
            stats._prevent = Mathf.Min(available, Mathf.Min(Settings.PreventCap, excess * Settings.PreventRatio * 0.01f));
            stats._preventSource = _owner.Definition.DisplayName;
            CGameplayStats.Active?.Add("보호막 생성량", stats._preventSource, stats._prevent);
            stats._preventEnd = Time.time + Settings.PreventSeconds;
        }
    }

    private void ProtectUnit(CUnitManager unit, float duration)
    {
        CUnitStats stats = unit.Stats;
        stats._rallyEnd = Time.time + duration;
        stats._protector = _owner;
        stats._protectorVersion = _owner.SpawnVersion;
        stats._snack = Has(R.Snack);

        if (Has(R.Barrier))
        {

            float existing = stats._preventEnd > Time.time ? stats._prevent : 0;
            stats._barrier = Mathf.Max(0, Mathf.Min(Settings.BarrierShield,
                Settings.BarrierCap - existing));
            stats._barrierSource = _owner.Definition.DisplayName;
            CGameplayStats.Active?.Add("보호막 생성량", stats._barrierSource, stats._barrier);
            stats._barrierEnd = stats._rallyEnd;
        }
    }

    private void Buildings(Vector3 center, float radius, SOBossSkill skill)
    {
        CRecruitmentBuilding clinic = null;
        float best = float.PositiveInfinity;

        foreach (CRecruitmentBuilding building in _village.Buildings)
        {
            if (building == null || !building.isActiveAndEnabled || building.DefenseTeam != _owner.TeamId)
            {
                continue;
            }

            float distance = CNavigationScheduler.PlanarDistanceSquared(center, building.transform.position);

            if (Has(R.Tower) && building.CanBeAttacked && !building.IsRestoring && distance <= radius * radius)
            {
                building.ProtectionEnd = Time.time + skill.Effect.Duration;
                building.ProtectionPercent = Settings.TowerReduction;
            }

            if (Has(R.Clinic) && building.Service is CClinicOption && distance <= building.Radius * building.Radius && distance < best)
            {
                best = distance;
                clinic = building;
            }
        }

        if (clinic != null)
        {
            _owner.StartCoroutine(ClinicWave(clinic, _owner.SpawnVersion));
        }
    }

    private IEnumerator ClinicWave(CRecruitmentBuilding clinic, int version)
    {
        yield return new WaitForSeconds(Settings.ClinicDelay);

        if (_owner.IsAlive && _owner.SpawnVersion == version && clinic != null && clinic.isActiveAndEnabled)
        {
            HealingPulse(clinic.transform.position, clinic.Radius, Settings.ClinicHeal);
        }
    }

    private void HealingPulse(Vector3 center, float radius, float heal)
    {
        Spark(center, radius, 16);

        foreach (CUnitManager ally in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
        {
            if (Valid(ally) && ally.TeamId == _owner.TeamId && Distance(center, ally) <= radius * radius)
            {
                ally.Health.Heal(heal);
            }
        }
    }

    private IEnumerator Medicine(Vector3 center, int version)
    {
        for (int i = 1; i <= Settings.MedicineSeconds; i++)
        {
            yield return new WaitForSeconds(1);

            if (!_owner.IsAlive || _owner.SpawnVersion != version)
            {
                yield break;
            }

            HealingPulse(center, Settings.MedicineRadius, Settings.MedicineHeal);
        }
    }

    private void Survival(CNavigationScheduler map, SOBossSkill skill)
    {
        bool solo = Has(R.Solo);
        float reduction = 0;

        foreach (SStatModifier mod in skill.Effect.Modifiers)
        {
            if (mod.Stat == EStatType.DamageReduction)
            {
                reduction = mod.Value * SkillPower;
            }
        }

        foreach (CUnitManager ally in map.RegisteredUnits)
        {
            if (ally == _owner || !Valid(ally) || ally.TeamId != _owner.TeamId)
            {
                continue;
            }

            float distance = Distance(_owner.transform.position, ally);

            if (solo && ally.Role == EUnitNavigationRole.Leader && distance <= Settings.SoloRadius * Settings.SoloRadius)
            {
                solo = false;
            }

            if (Has(R.Comrade) && ally.Leader == _owner && distance <= Settings.ComradeRadius * Settings.ComradeRadius)
            {
                ally.Health.Heal(skill.HealAmount * SkillPower * Settings.ComradeRatio * 0.01f);
                ally.Stats.Bonus(R.Comrade, EStatType.DamageReduction, reduction * Settings.ComradeRatio * 0.01f, skill.Effect.Duration);
            }
        }

        if (solo && Find(skill.Effect, _owner) is CEffect effect)
        {
            effect.Until += Settings.SoloExtra;
        }
    }
}
