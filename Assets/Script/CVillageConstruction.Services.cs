using UnityEngine;

public sealed partial class CVillageConstruction
{
    [Header("건설 허용 반경 (m)")]
    [SerializeField, Min(1)] private float _shrineBuildRadius = 32;
    [SerializeField, Min(1)] private float _hallBuildRadius = 24;
    [SerializeField, Min(1)] private float _outpostBuildRadius = 24;
    [SerializeField, Min(1)] private float _allyBuildRadius = 20;
    private float _lastServiceTick;
    private bool _outside;
    [SerializeField] private Transform _buildBoundaryPrefab, _serviceBoundaryPrefab;

    internal CArmoryOption ResearchSettings => _options.Find(option => option is CArmoryOption) as CArmoryOption;

    internal int DiscountedCost(int cost, Vector3? position, CRecruitmentBuilding exclude = null)
    {
        int discount = 0;

        foreach (CRecruitmentBuilding hall in _built)
        {
            if (hall == null || hall == exclude || !hall.isActiveAndEnabled || hall.Hall == null ||
                hall.Hall.CostDiscount <= discount || hall.BonusRadius <= 0)
            {
                continue;
            }

            if (!position.HasValue || CNavigationScheduler.PlanarDistanceSquared(position.Value, hall.transform.position)
                <= hall.BonusRadius * hall.BonusRadius)
            {
                discount = hall.Hall.CostDiscount;
            }
        }

        return Mathf.CeilToInt(cost * (100 - discount) / 100f);
    }

    internal void RefreshServices()
    {
        float income = 0;

        foreach (CRecruitmentBuilding building in _built)
        {
            if (building == null || !building.isActiveAndEnabled)
            {
                continue;
            }

            if (building.Service is CGreenhouseOption farm)
            {
                income += CServiceOption.At(farm.IncomePerSecond, building.Level);
            }
            else if (building.TypeIndex <= 1)
            {
                building.RefreshProduction(_built);
            }
        }

        _wallet.SetGreenhouseIncome(income);
    }

    private void TickServices()
    {
        float elapsed = Time.time - _lastServiceTick;

        if (elapsed < 0.5f)
        {
            return;
        }

        _lastServiceTick = Time.time;
        RefreshServices();

        if (!CPathableGridHandler.HasInstance || CPathableGridHandler.Instance.Navigation == null ||
            !_built.Exists(b => b != null && b.isActiveAndEnabled && b.Service is CClinicOption))
        {
            return;
        }

        foreach (CUnitManager unit in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
        {
            if (!unit.IsAlive || unit.Role == EUnitNavigationRole.Enemy || unit.Health.CurrentHealth >= unit.Health.MaximumHealth)
            {
                continue;
            }

            float rate = 0;

            foreach (CRecruitmentBuilding building in _built)
            {
                if (building != null && building.isActiveAndEnabled && building.Service is CClinicOption clinic &&
                    building.DefenseTeam == unit.TeamId && CNavigationScheduler.PlanarDistanceSquared(
                        building.transform.position, unit.transform.position) <= building.Radius * building.Radius)
                {
                    rate = Mathf.Max(rate, CServiceOption.At(clinic.HealPerSecond, building.Level));
                }
            }

            unit.Health.Heal(rate * elapsed);
        }
    }
}
