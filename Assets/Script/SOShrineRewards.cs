using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Village/Shrine Rewards")]
public sealed class SOShrineRewards : ScriptableObject
{
    // 기존 에셋의 직렬화 값 유지. 0은 폐기한 건물 강화 해금 보상이다.
    public enum EReward { Capacity = 1, Carrots = 2, Income = 3, Greenhouse = 4 }
    public enum EBuilding { BossHall, House, Outpost, Greenhouse, Clinic, Armory }

    [Serializable]
    public sealed class CRule
    {
        public string Title;
        internal ELeaderReward? LeaderReward;
        internal EFacilityReward? FacilityReward;
        internal bool Unique => LeaderReward.HasValue || FacilityReward.HasValue;
        internal string Captain;
        internal SOUnitDefinition CaptainDefinition;
        [TextArea(1, 3)] public string Description;
        public EReward Effect = EReward.Carrots;
        public EBuilding Building;
        [Tooltip("건설 상한 증가량, 당근 수량, 초당 수입 또는 온실 효율 증가(%p)")]
        [Min(0.01f)] public float Amount = 1;
        [Min(0)] public float Weight = 1;
        [Min(2)] public int MinLevel = 2;
        [Min(2)] public int MaxLevel = 20;
        [Tooltip("0이면 횟수 제한 없음")]
        [Min(0)] public int MaxPicks;
    }

    public CFacilityRewards Facilities = new();
    public CLeaderRewards Leaders = new();
    [Min(1)] public int BuildingLevel2 = 3;
    [Min(1)] public int BuildingLevel3 = 7;
    [Min(1)] public int BuildingLevel4 = 11;
    [Min(1)] public int BuildingLevel5 = 15;

    private void OnValidate()
    {
        BuildingLevel2 = Mathf.Max(1, BuildingLevel2);
        BuildingLevel3 = Mathf.Max(BuildingLevel2, BuildingLevel3);
        BuildingLevel4 = Mathf.Max(BuildingLevel3, BuildingLevel4);
        BuildingLevel5 = Mathf.Max(BuildingLevel4, BuildingLevel5);
    }

    internal int RequiredShrineLevel(int buildingLevel) => buildingLevel switch
    {
        1 => 1,
        2 => BuildingLevel2,
        3 => BuildingLevel3,
        4 => BuildingLevel4,
        5 => BuildingLevel5,
        _ => int.MaxValue
    };

    [Header("최초 도달 보상 · 가중치 0은 제외")]
    public CRule[] Rules = Array.Empty<CRule>();
    [Header("유효한 선택지가 세 개 미만일 때만 사용")]
    [Min(1)] public int ReserveCarrots = 100;
    [Min(0.01f)] public float ReserveIncome = 0.5f;
    [Min(1)] public int ReserveGreenhousePercent = 10;
}
