using UnityEngine;

public sealed partial class CVillageConstruction
{
    [Header("정착지 건설 반경 (m)")]
    [SerializeField, Min(1)] private float _shrineBuildRadius = 24;
    [Tooltip("온실의 신단 중심 건설 반경입니다. 0이면 중앙 전체를 사용하고 신단 반경은 넘을 수 없습니다.")]
    [SerializeField, Min(0)] private float _greenhouseBuildRadius = 0;
    private float GreenhouseRange => _greenhouseBuildRadius > 0
        ? Mathf.Min(_greenhouseBuildRadius, _shrineBuildRadius) : _shrineBuildRadius;

    [SerializeField, Min(1)] private float _outpostBuildRadius = 9;
    [Tooltip("살아 있는 아군으로부터 전초기지를 세울 수 있는 거리")]
    [SerializeField, Min(1)] private float _allyBuildRadius = 20;
    [Tooltip("다른 전초기지 중심에서 이 거리보다 멀리 지을 수 있습니다. 0이면 이격 제한을 해제합니다.")]
    [SerializeField, Min(0)] private float _outpostSpacing = 12;
    [SerializeField, Min(1)] private int _hallsPerSettlement = 1;
    [Header("외곽에서 각 건물이 제공하는 확장 거리 (m)")]
    [SerializeField, Min(0)] private float _hallBuildRadius = 3;
    [SerializeField, Min(0)] private float _houseBuildRadius = 3;
    [SerializeField, Min(0)] private float _clinicBuildRadius = 3;
    [SerializeField, Min(0)] private float _armoryBuildRadius = 3;
    private float _lastServiceTick;
    private bool _outside;
    [Header("범위 표시")]
    [SerializeField] private Transform _buildBoundaryPrefab, _serviceBoundaryPrefab;

    internal CArmoryOption ResearchSettings => _options.Find(option => option is CArmoryOption) as CArmoryOption;

    internal readonly int[] ArmoryResearch = new int[3];

    internal int ArmoryCap
    {
        get
        {
            int cap = 0;

            foreach (CRecruitmentBuilding building in _built)
            {
                if (building != null && building.isActiveAndEnabled && building.Armory != null)
                {
                    cap = Mathf.Max(cap, building.Level * building.Armory.ResearchLevelsPerLevel);
                }
            }

            return cap;
        }
    }

    internal int DiscountedCost(int cost, Vector3? position, CRecruitmentBuilding exclude = null)
    {
        int discount = 0;

        foreach (CRecruitmentBuilding hall in _built)
        {
            if (hall == null || hall == exclude || !hall.isActiveAndEnabled || hall.Hall == null ||
                hall.Hall.CostDiscount <= discount)
            {
                continue;
            }

            if (!position.HasValue || hall.Settlement == (exclude != null ? exclude.Settlement : _placement))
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
            else if (building.TypeIndex <= 1 || building.IsOutpost)
            {
                building.RefreshProduction(_built);
            }
        }

        _wallet.SetGreenhouseIncome(income);
        RefreshSunpatches();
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
