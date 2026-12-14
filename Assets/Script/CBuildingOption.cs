using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public abstract class CBuildingOption
{
    [SerializeField] private string _label;
    [SerializeField] private GameObject _prefab;
    [SerializeField, Min(0)] private int _cost;
    [SerializeField, Min(1)] private int _level = 1;

    public string Label => _label;
    public GameObject Prefab => _prefab;
    public int Cost => _cost;
    public int Level => _level;
    internal abstract int TeamId { get; }
    internal virtual bool IsConfigured => _prefab != null;
    internal abstract void Configure(CRecruitmentBuilding building);
}

[Serializable]
public sealed class CBossHallOption : CBuildingOption
{
    [Serializable]
    public struct SBossCandidate
    {
        public string Label;
        public SOUnitDefinition Definition;
        public string DisplayName => string.IsNullOrWhiteSpace(Label) ? Definition.name : Label;
    }

    [SerializeField] private int _teamId;
    [SerializeField, Min(1)] private int _supportCapacity = 8;
    [SerializeField, Min(0f)] private float _respawnDelay = 8f;
    [SerializeField] private List<SBossCandidate> _bossCandidates = new List<SBossCandidate>();

    internal override int TeamId => _teamId;
    internal IReadOnlyList<SBossCandidate> BossCandidates => _bossCandidates;

    internal bool Allows(SOUnitDefinition definition) => definition != null && definition.Prefab != null &&
        definition.Role == EUnitNavigationRole.Leader && definition.TeamId == _teamId;

    internal override void Configure(CRecruitmentBuilding building) => building.ConfigureBossHall(_supportCapacity, _respawnDelay);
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
