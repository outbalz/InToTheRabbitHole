using System.Collections.Generic;
using UnityEngine;
using F = EFacilityReward;

public sealed partial class CRecruitmentBuilding
{
    private static readonly HashSet<CRecruitmentBuilding> Clinics = new();
    private readonly List<CUnitManager> _patients = new();
    private CUnitManager _urgent;
    private float _urgentRatio, _stored, _waveCharge, _nextBox, _nextWave, _nextRescue;
    private float Rate => CServiceOption.At(((CClinicOption)Service).HealPerSecond, Level) * (1 + (Settlement?.Policy[4] ?? 0) * 0.01f);

    private bool Covers(CUnitManager unit) => isActiveAndEnabled && unit.TeamId == DefenseTeam &&
        unit.gameObject.scene == gameObject.scene && DistanceTo(unit) <= Radius * Radius;

    internal static bool InClinic(CUnitManager unit)
    {
        foreach (CRecruitmentBuilding clinic in Clinics)
        {
            if (clinic != null && clinic.Covers(unit))
            {
                return true;
            }
        }

        return false;
    }

    private float DistanceTo(CUnitManager unit) =>
        CNavigationScheduler.PlanarDistanceSquared(transform.position, unit.transform.position);

    private float ReplacementDelay()
    {
        if (BossDefinition != null && Granted(F.Medic))
        {
            foreach (CRecruitmentBuilding clinic in Clinics)
            {
                if (clinic != null && clinic.Settlement == Settlement && clinic.DefenseTeam == DefenseTeam)
                {
                    return Mathf.Max(Rules.MedicMinimum, _replacementDelay * (1 - Rules.MedicReduction * 0.01f));
                }
            }
        }

        return _replacementDelay;
    }

    internal static void TreatAll(CNavigationScheduler map, IReadOnlyList<CRecruitmentBuilding> buildings, float elapsed, SOSettlementRules.CFrontLine rules)
    {
        foreach (CRecruitmentBuilding clinic in Clinics)
        {
            clinic._patients.Clear();
            clinic._urgent = null;
            clinic._urgentRatio = 101;
        }

        foreach (CUnitManager unit in map.RegisteredUnits)
        {
            if (!unit.IsAlive || unit.Role == EUnitNavigationRole.Enemy)
            {
                continue;
            }

            CRecruitmentBuilding best = null;
            float ratio = 100 * unit.Health.CurrentHealth / unit.Health.MaximumHealth;

            foreach (CRecruitmentBuilding clinic in Clinics)
            {
                if (!clinic.Covers(unit))
                {
                    continue;
                }

                if (ratio < 100f && ratio < clinic._urgentRatio)
                {
                    clinic._urgentRatio = ratio;
                    clinic._urgent = unit;
                }

                if (best == null || clinic.Rate > best.Rate ||
                    (clinic.Rate == best.Rate && clinic.DistanceTo(unit) < best.DistanceTo(unit)))
                {
                    best = clinic;
                }
            }

            unit.Health.TickKit(rules, best != null, elapsed);

            if (best != null && unit.Health.CurrentHealth < unit.Health.MaximumHealth)
            {
                best._patients.Add(unit);
            }
        }

        foreach (CRecruitmentBuilding clinic in buildings)
        {
            if (clinic != null && clinic.isActiveAndEnabled && clinic.Service is CClinicOption)
            {
                clinic.Treat(map, elapsed);
            }
        }

        foreach (CUnitManager unit in map.RegisteredUnits)
        {
            if (unit.IsAlive && !unit.IsMedic && unit.Role != EUnitNavigationRole.Enemy &&
                unit.Health.CurrentHealth < unit.Health.MaximumHealth)
            {
                MedicOwner(unit)?.TreatSquad(unit, elapsed);
            }
        }
    }

    private void Treat(CNavigationScheduler map, float elapsed)
    {
        float rate = Rate;

        if (rate <= 0)
        {
            return;
        }

        foreach (CUnitManager patient in _patients)
        {
            CUnitHealth hp = patient.Health;
            float before = hp.CurrentHealth;
            float amount = rate * elapsed;
            hp.Heal(amount);
            CGameplayStats.Active?.Add("의료소 기본 실회복", Settlement.Name, hp.CurrentHealth - before);

            if (hp.CurrentHealth <= before)
            {
                continue;
            }

            if (Granted(F.Wave))
            {
                _waveCharge += (hp.CurrentHealth - before) / rate;
            }

            if (Granted(F.Stim))
            {
                patient.Stats.FacilityBuff(F.Stim, EStatType.AttackSpeed, Rules.StimSpeed, 0.55f);
            }

            float extra = 0;

            if (Granted(F.Focus) && patient == _urgent && _urgentRatio <= Rules.FocusThreshold)
            {
                extra += Rules.FocusExtra;
            }

            if (Granted(F.Precision) && patient.Role == EUnitNavigationRole.Leader)
            {
                extra += before * 100 <= hp.MaximumHealth * Rules.PrecisionThreshold ?
                    Rules.PrecisionCritical : Rules.PrecisionExtra;
            }

            hp.Heal(amount * extra * 0.01f);
        }

        if (Granted(F.Box))
        {
            if (_urgent == null)
            {
                _stored = Mathf.Min(_stored + elapsed * rate, rate * Rules.BoxStorage);
            }
            else if (_urgentRatio <= Rules.BoxThreshold && Time.time >= _nextBox && _stored > 0)
            {
                CUnitHealth hp = _urgent.Health;
                float before = hp.CurrentHealth;
                hp.Heal(Mathf.Min(_stored, rate * Rules.BoxUse));
                _stored = Mathf.Max(0, _stored - (hp.CurrentHealth - before));

                if (hp.CurrentHealth > before)
                {
                    _nextBox = Time.time + Rules.BoxCooldown;
                }
            }
        }

        if (Granted(F.Wave) && _waveCharge >= Rules.WaveCharge && Time.time >= _nextWave)
        {
            _waveCharge -= Rules.WaveCharge;
            _nextWave = Time.time + Rules.WaveCooldown;
            float radius = Radius * Rules.WaveRadius;

            foreach (CUnitManager unit in map.RegisteredUnits)
            {
                if (unit.IsAlive && unit.TeamId == DefenseTeam && DistanceTo(unit) <= radius * radius)
                {
                    unit.Health.Heal(Rules.WaveHeal);
                }
            }
        }
    }

    internal static CFacilityRewards Rescue(CUnitManager unit)
    {
        CRecruitmentBuilding best = null;

        foreach (CRecruitmentBuilding clinic in Clinics)
        {
            if (clinic != null && clinic.Granted(F.Rescue) && Time.time >= clinic._nextRescue && clinic.Covers(unit) &&
                (best == null || clinic.DistanceTo(unit) < best.DistanceTo(unit)))
            {
                best = clinic;
            }
        }

        if (best == null)
        {
            return null;
        }

        best._nextRescue = Time.time + best.Rules.RescueCooldown;
        return best.Rules;
    }
}
