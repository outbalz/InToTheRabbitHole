using System.Collections.Generic;
using UnityEngine;
using F = EFacilityReward;

public sealed partial class CVillageConstruction
{
    private bool NeedsTownRewards => Granted(F.Hometown) || Granted(F.Watch) || Granted(F.Mobilize);
    private readonly List<CUnitManager> _commanders = new();

    // Share the settlement scan with policies, even when no paid policy is active.
    private void TickTownRewards(CNavigationScheduler map, float elapsed)
    {
        bool mobilize = Granted(F.Mobilize);
        bool watch = Granted(F.Watch);
        bool joint = Granted(F.Joint);
        _commanders.Clear();

        foreach (CSettlement town in Towns)
        {
            town.VacantHouses = 0;
            town.Fighting = false;
        }

        foreach (CRecruitmentBuilding building in _built)
        {
            if (building == null || !building.isActiveAndEnabled || building.Settlement == null)
            {
                continue;
            }

            CSettlement town = building.Settlement;

            if (building.IsHouse && building.HasResidentVacancy)
            {
                town.VacantHouses++;
            }

            if (mobilize && building.IsOutpost && building.InCombat)
            {
                town.Fighting = true;
            }

            if (building.BossDefinition == null)
            {
                continue;
            }

            CUnitManager leader = building.LiveBoss;

            if (watch)
            {
                bool away = leader == null || TownAt(leader.transform.position) != town;
                town.AbsentSince = !away ? -1 : town.AbsentSince < 0 ? Time.time : town.AbsentSince;
                town.Unattended = away && Time.time - town.AbsentSince >= Rules.WatchSeconds;
            }

            if (joint && leader != null)
            {
                building.HasPartner = false;
                _commanders.Add(leader);
            }
        }

        if (mobilize)
        {
            foreach (CUnitManager unit in map.RegisteredUnits)
            {
                if (unit == null || !unit.IsAlive || unit.Combat == null ||
                    unit.Combat.State is not (EUnitCombatState.Aim or EUnitCombatState.Attack))
                {
                    continue;
                }

                MarkTownCombat(unit);

                if (unit.Combat.Target != null)
                {
                    MarkTownCombat(unit.Combat.Target);
                }
            }
        }

        for (int i = 0; i < _commanders.Count; i++)
        {
            CUnitManager first = _commanders[i];

            for (int j = i + 1; j < _commanders.Count; j++)
            {
                CUnitManager other = _commanders[j];

                if (CNavigationScheduler.PlanarDistanceSquared(first.transform.position, other.transform.position)
                    <= Rules.JointDistance * Rules.JointDistance)
                {
                    first.Stats.Home.HasPartner = other.Stats.Home.HasPartner = true;
                }
            }
        }

        foreach (CRecruitmentBuilding building in _built)
        {
            if (building != null && building.IsHouse && building.isActiveAndEnabled)
            {
                building.TickResidents(elapsed);
            }
        }
    }

    private void MarkTownCombat(CUnitManager unit)
    {
        if (TownAt(unit.transform.position) is CSettlement town)
        {
            town.Fighting = true;
        }
    }
}

public sealed partial class CRecruitmentBuilding
{
    internal float ActingUntil;
    internal bool HasPartner;
    internal bool HasResidentVacancy => _recruits.Exists(slot => !slot.Alive && slot.Transfer == null);
    private bool VolunteerDue => IsHouse && Settlement != null && Granted(F.Volunteer) &&
        Settlement.PaidRefills + 1 >= Rules.VolunteerEvery;

    private float HouseDelayScale()
    {
        float scale = Settlement.Fighting && Granted(F.Mobilize) ? 1 - Rules.MobilizeReduction * .01f : 1;

        if (Granted(F.Parenting) && Settlement.VacantHouses >= Rules.ParentingHouses)
        {
            scale *= 1 - Rules.ParentingReduction * .01f;
        }

        return Mathf.Clamp01(scale);
    }

    internal float ResidentDamageScale(CUnitManager unit)
    {
        float scale = 1;

        if (Granted(F.Hometown) && Settlement != null && _village.TownAt(unit.transform.position) == Settlement)
        {
            scale *= 1 - Rules.HometownReduction * .01f;
        }

        if (Granted(F.Watch) && unit.AssignedOutpost?.Settlement?.Unattended == true)
        {
            scale *= 1 - Rules.WatchReduction * .01f;
        }

        if (Granted(F.Acting) && (unit.WaitingHall != null ||
            unit.Leader?.Stats.Home is CRecruitmentBuilding hall && Time.time < hall.ActingUntil))
        {
            scale *= 1 - Rules.ActingReduction * .01f;
        }

        return Mathf.Clamp01(scale);
    }

    internal void TickResidents(float elapsed)
    {
        foreach (CRecruit slot in _recruits)
        {
            if (slot.Alive)
            {
                slot.Unit.Stats.TickResident(this, slot.Transfer == null && slot.Idle, elapsed);
            }
        }
    }

    private readonly List<(CUnitManager Unit, int Version)> _mealSquad = new();

    internal void ShareMeal(CUnitManager leader, CUnitManager arriving)
    {
        CUnitHealth patient = leader.Health;

        void Consider(CUnitHealth health)
        {
            if (health.CurrentHealth * patient.MaximumHealth < patient.CurrentHealth * health.MaximumHealth)
            {
                patient = health;
            }
        }

        _mealSquad.Clear();
        leader.CollectSquad(_mealSquad);

        foreach ((CUnitManager unit, int version) in _mealSquad)
        {
            if (unit.SpawnVersion == version && (unit == arriving || !unit.Navigation.Joining))
            {
                Consider(unit.Health);
            }
        }

        _mealSquad.Clear();

        foreach (CRecruit medic in _medics)
        {
            if (medic.Alive)
            {
                Consider(medic.Unit.Health);
            }
        }

        patient.Heal(Rules.LunchHeal);
    }
}

public sealed partial class CUnitStats
{
    private float _residentBorn, _reserveTime, _veteranPower, _jointSpeed;
    private bool _trained, _firstArrival;

    internal void FirstSquadArrival(CUnitManager leader)
    {
        if (_firstArrival || Home == null || !Home.IsHouse || leader == null)
        {
            return;
        }

        _firstArrival = true;

        if (Home.Granted(F.Lunch) && leader.Stats.Home is CRecruitmentBuilding hall)
        {
            hall.ShareMeal(leader, _owner);
        }
    }

    internal void TickResident(CRecruitmentBuilding house, bool reserve, float elapsed)
    {
        CFacilityRewards rules = house.Rules;

        if (reserve && !_trained && house.Granted(F.Drill))
        {
            _reserveTime += elapsed;

            if (_reserveTime >= rules.DrillSeconds)
            {
                _trained = true;
                ResearchBarrier(12, rules.DrillShield, float.PositiveInfinity, default);
            }
        }

        if (house.Granted(F.Veteran) && _veteranPower < rules.VeteranStacks * rules.VeteranPower)
        {
            int stacks = Mathf.Min(rules.VeteranStacks, Mathf.FloorToInt((Time.time - _residentBorn) / rules.VeteranSeconds));
            float power = stacks * rules.VeteranPower;

            if (_veteranPower != power)
            {
                _veteranPower = power;
                Invalidate(EStatType.AttackPower);
            }
        }

        CUnitManager leader = _owner.Leader;
        float speed = 0;

        if (leader != null && (!_firstArrival || house.Granted(F.Joint)) && leader.Stats.Home is CRecruitmentBuilding hall)
        {
            float distance = CNavigationScheduler.PlanarDistanceSquared(_owner.transform.position, leader.transform.position);
            float arrival = house.FrontLine?.Arrival ?? 5;

            if (!_firstArrival && distance <= arrival * arrival)
            {
                FirstSquadArrival(leader);
            }

            if (hall.HasPartner && distance <= rules.JointRadius * rules.JointRadius)
            {
                speed = rules.JointSpeed;
            }
        }

        if (_jointSpeed != speed)
        {
            _jointSpeed = speed;
            Invalidate(EStatType.AttackSpeed);
        }
    }
}
