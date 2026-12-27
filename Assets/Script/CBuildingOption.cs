using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public abstract class CBuildingOption
{
    [SerializeField] private string _label;
    [SerializeField] private GameObject _prefab;
    [SerializeField, Min(0), Tooltip("주택 건설비와 상한은 RecruitHouse 설정을 사용합니다.")] private int _cost;
    [SerializeField] private SOBuildingProgression _progression;

    public string Label => _label;
    public GameObject Prefab => _progression != null ? _progression.Level1 : _prefab;
    public int Cost => _progression != null && _progression.Settings is SOBuildingProgression.CHouse house
        ? house.BuildCost : _cost;
    internal SOBuildingProgression Progression => _progression;
    internal abstract int TeamId { get; }
    internal virtual bool IsConfigured => Prefab != null && Progression != null &&
        (int)Progression.Facility == CCarrotShrine.TypeOf(this) && Progression.Settings != null;
    internal abstract void Configure(CRecruitmentBuilding building);
}

[Serializable]
public sealed class CBossHallOption : CBuildingOption
{
    [Serializable]
    public struct SBossCandidate
    {
        public string Label;
        public string Subtitle;
        public SOUnitDefinition Definition;
        public string DisplayName => string.IsNullOrWhiteSpace(Label) ? Definition.DisplayName : Label;
    }

    [SerializeField] private int _teamId;
    [SerializeField] private List<SBossCandidate> _bossCandidates = new List<SBossCandidate>();
    private SOBuildingProgression.CHall Stats => (SOBuildingProgression.CHall)Progression.Settings;
    internal float TownBonusPerLevel => Stats.TownBonusPerLevel;
    internal float ExchangeCooldown => Stats.ExchangeCooldown;
    internal override int TeamId => _teamId;
    internal IReadOnlyList<SBossCandidate> BossCandidates => _bossCandidates;

    internal bool Allows(SOUnitDefinition definition) => definition != null && definition.Prefab != null &&
        definition.Role == EUnitNavigationRole.Leader && definition.TeamId == _teamId;

    internal override void Configure(CRecruitmentBuilding building)
    {
        building.ConfigureBossHall(Stats.SupportCapacity, Stats.RespawnDelay);
        building.HallSettings = this;
    }
}

[Serializable]
public sealed class CRecruitHouseOption : CBuildingOption
{
    [SerializeField] private SOUnitDefinition _support;
    internal SOUnitDefinition Support => _support;
    private SOBuildingProgression.CHouse Stats => (SOBuildingProgression.CHouse)Progression.Settings;

    internal override int TeamId => _support.TeamId;
    internal override bool IsConfigured => base.IsConfigured && _support != null && _support.Prefab != null &&
        _support.Role == EUnitNavigationRole.Support;

    internal override void Configure(CRecruitmentBuilding building) => building.ConfigureHouse(_support, Stats.RefillDelay, Stats.RefillCost);
}

[Serializable]
public sealed class COutpostOption : CBuildingOption
{
    [SerializeField] private int _teamId;
    private SOBuildingProgression.CWatchPost Stats => (SOBuildingProgression.CWatchPost)Progression.Settings;
    [Header("탑 위 경비 토끼")]
    public CUnitShotEffects LookoutPrefab;
    public SOUnitDefinition LookoutDefinition;
    public const int MgLevel = 3;
    public float[] AttackPower => Stats.AttackPower;
    public float[] AttackRange => Stats.AttackRange;
    public float AttackInterval => Stats.AttackInterval;
    public Vector4[] LookoutPose => Stats.LookoutPose;

    internal float FireRate(int level) => level < MgLevel ? 1f / Mathf.Max(0.1f, AttackInterval) :
        Mathf.Max(1f, CServiceOption.At(Stats.MgShotsPerSecond, level - MgLevel + 1));

    internal override int TeamId => _teamId;

    internal override void Configure(CRecruitmentBuilding building)
    {
        building.ConfigureOutpost(_teamId, Stats.Capacity, Stats.DefenseRadius, Stats.DetectionRadius);
        building.LookoutSettings = this;
    }
}

[Serializable]
public abstract class CServiceOption : CBuildingOption
{
    [SerializeField] private int _teamId;
    public float[] Radius => ((SOBuildingProgression.CService)Progression.Settings).Radius;
    internal override int TeamId => _teamId;
    internal override void Configure(CRecruitmentBuilding building) => building.ConfigureService(this);

    internal static float At(float[] values, int level) => values == null || values.Length == 0 ? 0 :
        Mathf.Max(0, values[Mathf.Clamp(level - 1, 0, values.Length - 1)]);
}

[Serializable]
public sealed class CGreenhouseOption : CServiceOption
{
    private SOBuildingProgression.CGreenhouse Stats => (SOBuildingProgression.CGreenhouse)Progression.Settings;
    public float[] IncomePerSecond => Stats.IncomePerSecond;
    public float[] HealthPercent => Stats.HealthPercent;
}

[Serializable]
public sealed class CClinicOption : CServiceOption
{
    internal SOBuildingProgression.CClinic Stats => (SOBuildingProgression.CClinic)Progression.Settings;
    public float[] HealPerSecond => Stats.HealPerSecond;
    public float[] RegenPercent => Stats.RegenPercent;
}

[Serializable]
public sealed class CArmoryOption : CServiceOption
{
    public SOUnitDefinition Rifle, Shotgun, Automatic;
    public SOUnitDefinition DiscountLeader;
    private SOBuildingProgression.CArmory Stats => (SOBuildingProgression.CArmory)Progression.Settings;
    internal float BaseAttackPercent(int level)
    {
        float percent = Stats.AttackPercent;
        float[] increases = Stats.AttackIncrease;

        for (int i = 0; i < level - 1 && i < increases.Length; i++)
        {
            percent += Mathf.Max(0, increases[i]);
        }

        return percent;
    }

    public float AttackPerResearch => Stats.AttackPerResearch;
    public float PenetrationPerResearch => Stats.PenetrationPerResearch;
    public float DiscountRadius => Stats.DiscountRadius;
    public int MagazinePerResearch => Stats.MagazinePerResearch;
    public int ResearchCost(int completed)
    {
        int[] costs = Stats.ResearchCosts;
        if (costs == null || costs.Length == 0)
        {
            return 100;
        }
        return Mathf.Max(1, costs[Mathf.Clamp(completed, 0, costs.Length - 1)]);
    }
    public int ResearchLevelsPerLevel => Stats.ResearchLevelsPerLevel;
    public int DiscountPercent => Stats.DiscountPercent;

    internal SOUnitDefinition Recruit(int choice) => choice == 1 ? Shotgun : choice == 2 ? Automatic : Rifle;
}
