using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public abstract class CBuildingOption
{
    [SerializeField] private string _label;
    [SerializeField] private GameObject _prefab;
    [SerializeField, Min(0)] private int _cost;
    [SerializeField] private SOBuildingProgression _progression;

    public string Label => _label;
    public GameObject Prefab => _progression != null ? _progression.Level1 : _prefab;
    public int Cost => _cost;
    internal SOBuildingProgression Progression => _progression;
    internal abstract int TeamId { get; }
    internal virtual bool IsConfigured => Prefab != null;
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
    [SerializeField, Min(1)] private int _supportCapacity = 8;
    [SerializeField, Min(0f)] private float _respawnDelay = 8f;
    [SerializeField] private List<SBossCandidate> _bossCandidates = new List<SBossCandidate>();
    [Header("보스 홀 연구")]
    [Min(1)] public int BaseCost = 60, CostStep = 30, LevelsPerHallLevel = 1;
    [Min(0)] public float StatPercent = 5, PassivePercent = 15, SkillPercent = 15;

    internal override int TeamId => _teamId;
    internal IReadOnlyList<SBossCandidate> BossCandidates => _bossCandidates;

    internal bool Allows(SOUnitDefinition definition) => definition != null && definition.Prefab != null &&
        definition.Role == EUnitNavigationRole.Leader && definition.TeamId == _teamId;

    internal override void Configure(CRecruitmentBuilding building)
    {
        building.ConfigureBossHall(_supportCapacity, _respawnDelay);
        building.HallSettings = this;
    }
}

[Serializable]
public sealed class CRecruitHouseOption : CBuildingOption
{
    [SerializeField] private SOUnitDefinition _support;
    [SerializeField, Min(0f)] private float _refillDelay = 5f;
    [SerializeField, Min(0)] private int _refillCost = 10;

    internal override int TeamId => _support.TeamId;
    internal override bool IsConfigured => base.IsConfigured && _support != null && _support.Prefab != null &&
        _support.Role == EUnitNavigationRole.Support;

    internal override void Configure(CRecruitmentBuilding building) => building.ConfigureHouse(_support, _refillDelay, _refillCost);
}

[Serializable]
public sealed class COutpostOption : CBuildingOption
{
    [SerializeField] private int _teamId;
    [SerializeField, Min(1)] private int _capacity = 4;
    [SerializeField, Min(1f)] private float _defenseRadius = 6f;
    [SerializeField, Min(1f)] private float _detectionRadius = 26f;

    internal override int TeamId => _teamId;

    internal override void Configure(CRecruitmentBuilding building) =>
        building.ConfigureOutpost(_teamId, _capacity, _defenseRadius, _detectionRadius);
}

[Serializable]
public abstract class CServiceOption : CBuildingOption
{
    [SerializeField] private int _teamId;
    [Tooltip("레벨 1~5의 적용 반경 (m)")]
    public float[] Radius = { 8, 9, 10, 11, 12 };
    internal override int TeamId => _teamId;
    internal override void Configure(CRecruitmentBuilding building) => building.ConfigureService(this);

    internal static float At(float[] values, int level) => values == null || values.Length == 0 ? 0 :
        Mathf.Max(0, values[Mathf.Clamp(level - 1, 0, values.Length - 1)]);
}

[Serializable]
public sealed class CGreenhouseOption : CServiceOption
{
    public float[] IncomePerSecond = { 0.4f, 1.3f, 3.5f, 8, 17 };
    public float[] HealthPercent = { 5, 7, 9, 12, 15 };
}

[Serializable]
public sealed class CClinicOption : CServiceOption
{
    public float[] HealPerSecond = { 2, 3, 4, 6, 9 };
    [Tooltip("생산 유닛의 초당 최대 체력 재생률에 더하는 값 (%p)")]
    public float[] RegenPercent = { 0.25f, 0.4f, 0.6f, 0.8f, 1 };
}

[Serializable]
public sealed class CArmoryOption : CServiceOption
{
    public SOUnitDefinition Rifle, Shotgun, Automatic;
    [Min(0)] public float AttackPercent = 10;
    [Min(0)] public float AttackPerResearch = 5;
    [Min(0)] public int MagazinePerResearch = 2;
    [Min(0)] public float PenetrationPerResearch = 1;
    [Min(1)] public int BaseCost = 60;
    [Min(0)] public int CostIncrement = 50;
    [Min(1)] public int ResearchLevelsPerLevel = 1;
    public SOUnitDefinition DiscountLeader;
    [Min(0)] public float DiscountRadius = 8;
    [Range(0, 100)] public int DiscountPercent = 20;

    internal SOUnitDefinition Recruit(int choice) => choice == 1 ? Shotgun : choice == 2 ? Automatic : Rifle;
}
