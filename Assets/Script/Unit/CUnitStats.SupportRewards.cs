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
            stats._prevent = Mathf.Min(30, excess * .6f) + 15 * _hall.Rank(47);
            stats._training.Aid = _hall.Rank(43) > 0;
            stats._preventTag = Tag(RewardStudies[(int)R.Prevent]);
            CGameplayStats.Active?.StudyShield(stats._preventTag, stats._prevent, false);
            stats._preventSource = _owner.Definition.DisplayName;
            CGameplayStats.Active?.Add("보호막 생성량", stats._preventSource, stats._prevent);
            stats._preventEnd = Time.time + 6 + 3 * _hall.Rank(47);
            CCombatParticles.Barrier(unit);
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
            stats._barrier = 24 + 3 * _hall.Rank(51);
            stats._barrierTag = Tag(RewardStudies[(int)R.Barrier]);
            CGameplayStats.Active?.StudyShield(stats._barrierTag, stats._barrier, false);
            stats._barrierSource = _owner.Definition.DisplayName;
            CGameplayStats.Active?.Add("보호막 생성량", stats._barrierSource, stats._barrier);
            stats._barrierEnd = stats._rallyEnd;
            CCombatParticles.Barrier(unit);
        }
    }

    private void Buildings(Vector3 center, float radius, SOBossSkill skill)
    {
        CRecruitmentBuilding clinic = null, tower = null;
        float best = float.PositiveInfinity;

        foreach (CRecruitmentBuilding building in _village.Buildings)
        {
            if (building == null || !building.isActiveAndEnabled || building.DefenseTeam != _owner.TeamId)
            {
                continue;
            }

            float distance = CNavigationScheduler.PlanarDistanceSquared(center, building.transform.position);

            if (Has(R.Tower) && building.IsOutpost && building.CanBeAttacked && !building.IsRestoring && distance <= radius * radius && distance < best)
            {
                tower = building;
                best = distance;
            }

            if (Has(R.Clinic) && building.Service is CClinicOption && distance <= building.Radius * building.Radius && distance < best)
            {
                best = distance;
                clinic = building;
            }
        }

        if (tower != null)
        {
            tower.ProtectionEnd = tower.StudyRepairUntil = Time.time + skill.Effect.Duration + _hall.Value(39,1,1.5f,2);
            tower.ProtectionPercent = 35;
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
            HealingPulse(clinic.transform.position, clinic.Radius, 40, true);
        }
    }

    private void HealingPulse(Vector3 center, float radius, float heal, bool clinic = false)
    {
        CCombatParticles.Medicine(center, radius);

        foreach (CUnitManager ally in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
        {
            if (Valid(ally) && ally.TeamId == _owner.TeamId && Distance(center, ally) <= radius * radius)
            {
                ally.Health.Heal(heal, Tag(RewardStudies[(int)(clinic ? R.Clinic : R.Medicine)]));
                if (clinic)
                {
                    ally.Stats.Bonus(R.Clinic,EStatType.Armor,5,4);
                }
                else
                {
                    ally.Stats.Bonus(R.Medicine,EStatType.DamageReduction,20*_hall.Rank(50),1.05f);
                    if (_hall.Rank(52) > 0 && ally.Stats._fieldEntry <= Time.time)
                    {
                        ally.Stats.ResearchBarrier(8,15+5*_hall.Rank(52),5, Tag(52));
                        ally.Stats._fieldEntry = Time.time + 15;
                    }
                }
            }
        }
    }

    private IEnumerator Medicine(Vector3 center, int version)
    {
        for (int i = 1; i <= 5 + 2 * _hall.Rank(48); i++)
        {
            yield return new WaitForSeconds(1);

            if (!_owner.IsAlive || _owner.SpawnVersion != version)
            {
                yield break;
            }

            HealingPulse(center, 3 + 1.5f * _hall.Rank(48), _hall.Value(41, 6, 9, 12) + (i == 2 ? 30 * _hall.Rank(44) : 0));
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

            if (Has(R.Comrade) && ally.Leader == _owner && distance <= (_hall.Rank(48)>0 ? 64 : 36))
            {
                ally.Health.Heal(skill.HealAmount * SkillPower * _hall.Value(41,30,40,50) * 0.01f, Tag(41));
                ally.Stats.Bonus(R.Comrade, EStatType.DamageReduction, reduction * _hall.Value(41,30,40,50) * 0.01f, skill.Effect.Duration);
            }
        }

        if (solo && Find(skill.Effect, _owner) is CEffect effect)
        {
            effect.Until += Settings.SoloExtra;
        }
    }
}
