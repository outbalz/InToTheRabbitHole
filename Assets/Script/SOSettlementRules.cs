using System;
using UnityEngine;

public enum EOfferingTrigger
{
    [InspectorName("적 보스 등장")] Boss,
    [InspectorName("부상자 비율 이상")] Wounded,
    [InspectorName("전초기지 체력 이하")] Tower,
    [InspectorName("대장이 쓰러졌을 때")] Death,
    [InspectorName("신단 피격")] Shrine,
    [InspectorName("부하 결원 비율 이상")] Vacancy
}

[CreateAssetMenu(menuName = "Village/Settlement Policies and Offerings")]
public sealed class SOSettlementRules : ScriptableObject
{
    [Header("정착지 예비대")]
    [InspectorName("지원 요청 최소 결원율 (%)"), Range(0, 100)]
    [Tooltip("대장 부대 또는 전초기지별 결원율입니다. 지역 예비대가 없고 빈 주택 자리가 있어야 요청합니다.")]
    public int ReinforcementVacancy = 50;
    [InspectorName("지원 후 남길 최소 예비대 (명)"), Min(0)]
    public int ReserveMinimum = 1;

    [Serializable]
    public sealed class CCrisis
    {
        [InspectorName("발동 체력 (%)"), Range(0, 100)] public float Threshold = 30;
        [InspectorName("피해 감소 (%)"), Range(0, 100)] public float Reduction = 35;
        [InspectorName("지속 시간 (초)"), Min(0)] public float Duration = 4;
        [InspectorName("발동 간격 (초)"), Min(0)] public float Cooldown = 50;
        [InspectorName("가용 예비대 또는 합류 중인 인원 필요")] public bool RequireReserve;
    }

    [Serializable]
    public sealed class CFrontLine
    {
        [Header("대장이 쓰러졌을 때 임시 방어")]
        [InspectorName("전초기지 임시 방어")] public bool Defend = true;
        [InspectorName("방어 배치 반경 (m)"), Min(1)] public float Radius = 5;
        [Header("위기 대응")]
        [InspectorName("대장")] public CCrisis Leader = new();
        [InspectorName("전초기지")] public CCrisis Post = new() { Duration = 5 };
        [Header("병력 합류")]
        [InspectorName("합류 이동속도 증가 (%)"), Min(0)] public float Speed = 25;
        [InspectorName("합류 판정 거리 (m)"), Min(0.5f)] public float Arrival = 5;
        [InspectorName("최대 가속 시간 (초)"), Min(0)] public float Sprint = 15;
        [Header("휴대용 구급품")]
        [InspectorName("의료소 체류 시간 (초)"), Min(0)] public float Charge = 5;
        [InspectorName("총 회복량 (HP)"), Min(0)] public float Kit = 50;
        [InspectorName("사용 체력 (%)"), Range(0, 100)] public float Trigger = 60;
        [InspectorName("회복 시간 (초)"), Min(.1f)] public float HealTime = 5;
    }

    public CFrontLine FrontLine = new();

    [Serializable]
    public sealed class CPolicy
    {
        public string Name;
        [Tooltip("배열의 첫 항목은 초당 1개 배급입니다. 배열 길이가 최대 배급량입니다. 0개는 항상 비활성화됩니다.")]
        [InspectorName("배급량별 효과 (%)")] public float[] Values;
        public int Max => Values?.Length ?? 0;
        public float At(int amount) => amount <= 0 || Max == 0 ? 0 : Mathf.Max(0, Values[Mathf.Min(amount, Max) - 1]);

        public CPolicy(string name, params float[] values)
        {
            Name = name;
            Values = values;
        }
    }

    [Serializable]
    public sealed class CTier
    {
        [Min(0), InspectorName("봉헌 비용")] public int Cost;
        [Min(0), InspectorName("효과 (%)")] public float Power;
        [InspectorName("자동 발동 조건")] public EOfferingTrigger Trigger;
        [Range(0,100), InspectorName("조건 기준 (%)"), Tooltip("부상자·전초기지 체력·부하 결원 비율에 사용합니다.")] public float Threshold;
        [Min(0), InspectorName("지속 시간 (초)"), Tooltip("귀환은 즉시 적용합니다.")] public float Duration;
        [Min(0), InspectorName("재사용 대기시간 (초)")] public float Cooldown;

        public CTier(int cost, float power, EOfferingTrigger trigger, float threshold, float duration, float cooldown)
        {
            Cost = cost;
            Power = power;
            Trigger = trigger;
            Threshold = threshold;
            Duration = duration;
            Cooldown = cooldown;
        }
    }

    [Serializable]
    public sealed class CGift
    {
        public string Name;
        [InspectorName("소박한 봉헌")] public CTier Small;
        [InspectorName("정성스러운 봉헌")] public CTier Normal;
        [InspectorName("성대한 봉헌")] public CTier Grand;
        [InspectorName("대제례")] public CTier Feast;

        public CTier At(int level) => level switch { 1 => Small, 2 => Normal, 3 => Grand, 4 => Feast, _ => null };

        public CGift(string name, EOfferingTrigger trigger, float threshold, float duration, float cooldown, int[] cost, float[] power)
        {
            Name = name;
            CTier Tier(int i) => new CTier(cost[i], power[i], trigger, threshold, duration, cooldown);
            Small = Tier(0);
            Normal = Tier(1);
            Grand = Tier(2);
            Feast = Tier(3);
        }
    }

    [Header("운영 정책 · 배열 원소 0은 초당 1개, 원소 1은 2개")]
    [InspectorName("전시 체제 · 공격력")] public CPolicy War = new("전시 체제",6,10,13,16,18,20,22,23,24,25);
    [InspectorName("특별 배급 · 최대 체력")] public CPolicy Food = new("특별 배급",6,9,13,16,18,21,23,26,28,30);
    [InspectorName("특별 배급 · 초당 고정 회복량")] public float[] Regeneration = { .4f,.6f,.9f,1.1f,1.2f,1.4f,1.5f,1.7f,1.9f,2 };
    [InspectorName("긴급 충원 · 대기시간 감소")] public CPolicy Recruit = new("긴급 충원",16,26,35,43,50);
    [InspectorName("강화 경계 · 탑 공격력")] public CPolicy Watch = new("강화 경계",9,14,19,23,27,31,35,38,42,45);
    [InspectorName("의료 지원 · 치료량")] public CPolicy Clinic = new("의료 지원",16,26,35,43,50);
    [InspectorName("시설 보강 · 탑 피해 감소")] public CPolicy Fort = new("시설 보강",6,10,14,17,20);
    [InspectorName("대장 지원 · 스킬 대기시간 감소")] public CPolicy Leader = new("대장 지원",4,6,8,10,12,14,15,17,19,20);

    [Header("봉헌 · 귀환은 남은 부활 시간 감소, 건강은 초당 최대 체력 비율")]
    [Min(0), InspectorName("자동 봉헌 최소 보유량 초기값")] public int Reserve = 2000;
    [Min(1), InspectorName("보유량 조정 단위")] public int ReserveStep = 500;
    [InspectorName("무운 · 아군 공격력")] public CGift WarGift = new("무운",EOfferingTrigger.Boss,0,60,80,new[]{200,400,800,1600},new float[]{10,15,25,35});
    [InspectorName("건강 · 아군 회복")] public CGift HealGift = new("건강",EOfferingTrigger.Wounded,30,30,50,new[]{100,200,400,900},new float[]{2,4,6,10});
    [InspectorName("수호 · 해당 탑 피해 감소")] public CGift TowerGift = new("수호",EOfferingTrigger.Tower,30,30,50,new[]{80,160,300,700},new float[]{10,20,35,50});
    [InspectorName("귀환 · 대장 부활 단축")] public CGift ReturnGift = new("귀환",EOfferingTrigger.Death,0,0,45,new[]{100,250,600,1500},new float[]{20,40,60,100});
    [InspectorName("안녕 · 진척도 피해 감소")] public CGift ShrineGift = new("안녕",EOfferingTrigger.Shrine,0,10,45,new[]{100,250,500,1200},new float[]{20,35,50,75});
    [InspectorName("번영 · 재충원 대기 감소")] public CGift SupplyGift = new("번영",EOfferingTrigger.Vacancy,25,30,50,new[]{100,200,400,800},new float[]{15,25,40,60});

    public CPolicy Policy(int i) => i switch { 0 => War, 1 => Food, 2 => Recruit, 3 => Watch, 4 => Clinic, 5 => Fort, _ => Leader };
    public CGift Gift(int i) => i switch { 0 => WarGift, 1 => HealGift, 2 => TowerGift, 3 => ReturnGift, 4 => ShrineGift, _ => SupplyGift };
    public float Regen(int amount) => amount <= 0 || Regeneration == null || Regeneration.Length == 0 ? 0 :
        Mathf.Max(0, Regeneration[Mathf.Min(amount, Regeneration.Length) - 1]);
}
