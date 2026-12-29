using UnityEngine;
using System.Collections.Generic;
using F = EFacilityReward;
using B = SOShrineRewards.EBuilding;
using CRule = SOShrineRewards.CRule;

internal enum EFacilityReward
{
    Twin,
    Bell,
    Repair,
    Shift,
    Fort,
    Guard,
    Remote,
    Front,
    Box,
    Focus,
    Wave,
    Medic,
    Rescue,
    Precision,
    Stim,
    Lab,
    Volley,
    Special,
    Supply,
    Support,
    Reload,
    Captain,
    Training,
    Volunteer,
    Mobilize,
    Parenting,
    Drill,
    Hometown,
    Veteran,
    Lunch,
    Command,
    Local,
    Exchange,
    Acting,
    Joint,
    Watch
}

[System.Serializable]
public sealed class CFacilityRewards
{

    [Header("전초기지")]
    [InspectorName("이중 망루 · 최소레벨"), Min(1)] public int TwinLevel = 3;
    [InspectorName("이중 망루 · 위력%"), Min(0)] public float TwinPower = 45f;
    [InspectorName("이중 망루 · 좌우간격"), Min(0)] public float TwinOffset = 0.52f;
    [InspectorName("비상 종소리 · 교전반경"), Min(0)] public float BellContact = 12f;
    [InspectorName("비상 종소리 · 재준비초"), Min(0)] public float BellReset = 8f;
    [InspectorName("비상 종소리 · 효과반경"), Min(0)] public float BellRadius = 9f;
    [InspectorName("비상 종소리 · 지속초"), Min(0)] public float BellDuration = 6f;
    [InspectorName("비상 종소리 · 공속%"), Min(0)] public float BellSpeed = 25f;
    [InspectorName("긴급 보수 · 발동체력%"), Min(0)] public float RepairThreshold = 35f;
    [InspectorName("긴급 보수 · 회복횟수"), Min(1)] public int RepairTicks = 5;
    [InspectorName("긴급 보수 · 초당회복%"), Min(0)] public float RepairHeal = 4f;
    [InspectorName("긴급 보수 · 대기초"), Min(0)] public float RepairCooldown = 45f;
    [InspectorName("교대 근무 · 반경"), Min(0)] public float ShiftRadius = 8f;
    [InspectorName("교대 근무 · 인당공속%"), Min(0)] public float ShiftSpeed = 6f;
    [InspectorName("교대 근무 · 최대인원"), Min(1)] public int ShiftCount = 5;
    [InspectorName("방어 진지 · 반경"), Min(0)] public float FortRadius = 7f;
    [InspectorName("방어 진지 · 피해감소%"), Min(0)] public float FortReduction = 12f;
    [InspectorName("방어 진지 · 체력기준%"), Min(0)] public float FortThreshold = 50f;
    [InspectorName("방어 진지 · 손상시감소%"), Min(0)] public float FortWeak = 6f;
    [InspectorName("수비대 편성 · 반경"), Min(0)] public float GuardRadius = 10f;
    [InspectorName("수비대 편성 · 공격력%"), Min(0)] public float GuardAttack = 15f;
    [InspectorName("수비대 편성 · 방어력"), Min(0)] public float GuardArmor = 3f;
    [InspectorName("거점 수호 · 시작거리"), Min(0)] public float RemoteStart = 20f;
    [InspectorName("거점 수호 · 거리간격"), Min(0.01f)] public float RemoteStep = 5f;
    [InspectorName("거점 수호 · 체력%"), Min(0)] public float RemoteHealth = 5f;
    [InspectorName("거점 수호 · 최대%"), Min(0)] public float RemoteCap = 30f;
    [InspectorName("방어 전선 · 증설할인%"), Min(0)] public float FrontDiscount = 50f;

    [Header("의료소")]
    [InspectorName("구급 상자 · 저장초"), Min(0)] public float BoxStorage = 10f;
    [InspectorName("구급 상자 · 발동체력%"), Min(0)] public float BoxThreshold = 60f;
    [InspectorName("구급 상자 · 사용초"), Min(0)] public float BoxUse = 5f;
    [InspectorName("구급 상자 · 대기초"), Min(0)] public float BoxCooldown = 2f;
    [InspectorName("집중 치료 · 발동체력%"), Min(0)] public float FocusThreshold = 40f;
    [InspectorName("집중 치료 · 추가치료%"), Min(0)] public float FocusExtra = 150f;
    [InspectorName("회복의 물결 · 치료배수"), Min(0.01f)] public float WaveCharge = 20f;
    [InspectorName("회복의 물결 · 반경배수"), Min(0)] public float WaveRadius = 1.5f;
    [InspectorName("회복의 물결 · 회복 (HP)"), Min(0)] public float WaveHeal = 16f;
    [InspectorName("회복의 물결 · 대기초"), Min(0)] public float WaveCooldown = 8f;
    [InspectorName("응급 의료진 · 단축%"), Min(0)] public float MedicReduction = 20f;
    [InspectorName("응급 의료진 · 최소초"), Min(0)] public float MedicMinimum = 1f;
    [InspectorName("긴급 처치 · 잔여체력"), Min(0.01f)] public float RescueLife = 1f;
    [InspectorName("긴급 처치 · 회복횟수"), Min(1)] public int RescueTicks = 2;
    [InspectorName("긴급 처치 · 초당회복 (HP)"), Min(0)] public float RescueHeal = 30f;
    [InspectorName("긴급 처치 · 의료소대기초"), Min(0)] public float RescueCooldown = 60f;
    [InspectorName("긴급 처치 · 대상대기초"), Min(0)] public float RescueLock = 90f;
    [InspectorName("정밀 진료 · 추가치료%"), Min(0)] public float PrecisionExtra = 50f;
    [InspectorName("정밀 진료 · 체력기준%"), Min(0)] public float PrecisionThreshold = 25f;
    [InspectorName("정밀 진료 · 위급시추가%"), Min(0)] public float PrecisionCritical = 100f;
    [InspectorName("자극제 투여 · 공속%"), Min(0)] public float StimSpeed = 15f;

    [Header("무기고")]
    [InspectorName("통합 연구소 · 필요레벨"), Min(1)] public int LabLevel = 5;
    [InspectorName("통합 연구소 · 시작채수"), Min(1)] public int LabStart = 2;
    [InspectorName("통합 연구소 · 증폭%"), Min(0)] public float LabRate = 15f;
    [InspectorName("통합 연구소 · 최대채수"), Min(1)] public int LabCount = 3;
    [InspectorName("집중 공격 · 참여수"), Min(1)] public int VolleyCount = 3;
    [InspectorName("집중 공격 · 판정초"), Min(0)] public float VolleyWindow = 2f;
    [InspectorName("집중 공격 · 지속초"), Min(0)] public float VolleyDuration = 4f;
    [InspectorName("집중 공격 · 추가피해%"), Min(0)] public float VolleyDamage = 18f;
    [InspectorName("특별 연구 · 추가상한"), Min(1)] public int SpecialLevels = 2;
    [InspectorName("특수 보급 · 준비초"), Min(0)] public float SupplyWait = 8f;
    [InspectorName("특수 보급 · 지속초"), Min(0)] public float SupplyDuration = 3f;
    [InspectorName("특수 보급 · 공속%"), Min(0)] public float SupplySpeed = 30f;
    [InspectorName("전초기지 지원 · 추가비율%"), Min(0)] public float SupportRatio = 50f;
    [InspectorName("신속 보급 · 시작초"), Min(0)] public float ReloadWait = 4f;
    [InspectorName("신속 보급 · 초당충전%"), Min(0)] public float ReloadRate = 25f;
    [InspectorName("대장 전용 장비 · 지속초"), Min(0)] public float CaptainDuration = 5f;
    [InspectorName("대장 전용 장비 · 추가피해%"), Min(0)] public float CaptainDamage = 30f;
    [InspectorName("무기 특화 훈련 · 연타판정초"), Min(0)] public float TrainingWindow = 1.5f;
    [InspectorName("무기 특화 훈련 · 연타횟수"), Min(1)] public int TrainingCount = 3;
    [InspectorName("무기 특화 훈련 · 둔화초"), Min(0)] public float TrainingDuration = 2f;
    [InspectorName("무기 특화 훈련 · 둔화%"), Min(0)] public float TrainingSlow = 25f;
    [InspectorName("무기 특화 훈련 · 보스둔화%"), Min(0)] public float TrainingBoss = 10f;
    [InspectorName("무기 특화 훈련 · 대상대기초"), Min(0)] public float TrainingCooldown = 4f;
    [InspectorName("무기 특화 훈련 · 소총 최소 거리(m)"), Min(0)] public float TrainingRifleRange = 8f;
    [InspectorName("무기 특화 훈련 · 소총 추가 피해(%)"), Min(0)] public float TrainingRifleDamage = 20f;
    [InspectorName("무기 특화 훈련 · 근접거리"), Min(0)] public float TrainingRange = 3f;
    [InspectorName("무기 특화 훈련 · 밀침거리"), Min(0)] public float TrainingPush = 0.8f;
    [InspectorName("무기 특화 훈련 · 밀침대기초"), Min(0)] public float TrainingLock = 3f;

    [Header("주택")]
    [InspectorName("자원병 · 충원주기"), Min(1)] public int VolunteerEvery = 5;
    [InspectorName("신속한소집 · 대기감소%"), Range(0, 100)] public float MobilizeReduction = 25;
    [InspectorName("공동육아 · 빈자리있는주택수"), Min(1)] public int ParentingHouses = 2;
    [InspectorName("공동육아 · 대기감소%"), Range(0, 100)] public float ParentingReduction = 20;
    [InspectorName("예비군훈련 · 누적복무초"), Min(0)] public float DrillSeconds = 20;
    [InspectorName("예비군훈련 · 보호막"), Min(0)] public float DrillShield = 40;
    [InspectorName("고향을지켜라 · 피해감소%"), Range(0, 100)] public float HometownReduction = 12;
    [InspectorName("숙련병대우 · 중첩간격초"), Min(.1f)] public float VeteranSeconds = 30;
    [InspectorName("숙련병대우 · 공격력%"), Min(0)] public float VeteranPower = 5;
    [InspectorName("숙련병대우 · 최대중첩"), Min(1)] public int VeteranStacks = 3;
    [InspectorName("따끈한도시락 · 체력회복"), Min(0)] public float LunchHeal = 35;

    [Header("대장 관저")]
    [InspectorName("지휘체계 · 부하추가정원"), Min(1)] public int CommandSlots = 1;
    [InspectorName("지역유지 · 정착지효과증가%"), Min(0)] public float LocalBonus = 25;
    [InspectorName("연구교류 · 유료연구주기"), Min(1)] public int ExchangeEvery = 4;
    [InspectorName("연구교류 · 비용감소%"), Range(0, 100)] public float ExchangeDiscount = 50;
    [InspectorName("긴급지휘권 · 피해감소%"), Range(0, 100)] public float ActingReduction = 20;
    [InspectorName("긴급지휘권 · 부활후유지초"), Min(0)] public float ActingSeconds = 5;
    [InspectorName("합동작전 · 대장간거리m"), Min(0)] public float JointDistance = 8;
    [InspectorName("합동작전 · 부하반경m"), Min(0)] public float JointRadius = 8;
    [InspectorName("합동작전 · 공격속도%"), Min(0)] public float JointSpeed = 10;
    [InspectorName("빈자리지키기 · 부재시간초"), Min(0)] public float WatchSeconds = 5;
    [InspectorName("빈자리지키기 · 피해감소%"), Range(0, 100)] public float WatchReduction = 15;

    internal void Collect(B building, int level, HashSet<F> owned, List<CRule> pool, int leaders, bool garrison)
    {
        void Add(F id, string title, string description)
        {
            if (!owned.Contains(id) && (id != F.Twin || level >= TwinLevel))
            {
                pool.Add(new CRule { Building = building, FacilityReward = id, Title = title, Description = description });
            }
        }

        switch (building)
        {
            case B.House:
                Add(F.Volunteer, "자원병", $"정착지별 {VolunteerEvery}번째 충원마다 무료\n첫 입주와 다른 무료 충원 제외");
                Add(F.Mobilize, "신속한 소집", $"소속 정착지 교전 중\n충원 대기시간 −{MobilizeReduction:0.##}%");
                Add(F.Parenting, "공동 육아", $"같은 정착지에 빈자리가 있는 주택 {ParentingHouses}채 이상\n해당 주택 충원 대기시간 −{ParentingReduction:0.##}%");
                Add(F.Drill, "예비군 훈련", $"예비대 누적 복무 {DrillSeconds:0.##}초 달성 시\n보호막 {DrillShield:0.##} 획득 (부하당 1회)");
                Add(F.Hometown, "고향을 지켜라", $"소속 정착지 안에서\n주택 부하가 받는 피해 −{HometownReduction:0.##}%");
                Add(F.Veteran, "숙련병 대우", $"주택 부하 생존 {VeteranSeconds:0.##}초마다\n공격력 +{VeteranPower:0.##}% (최대 {VeteranStacks}중첩)");
                Add(F.Lunch, "따끈한 도시락", $"부하가 부대에 처음 합류하면\n체력 비율이 가장 낮은 부대원 체력 {LunchHeal:0.##} 회복");
                break;
            case B.BossHall:
                Add(F.Command, "지휘 체계", $"모든 대장의 부하 정원 +{CommandSlots}명\n주택과 의무병 정원은 유지");
                Add(F.Local, "지역 유지", $"대장 관저의 정착지 효과 +{LocalBonus:0.##}%");
                Add(F.Exchange, "연구 교류", $"대장별 {ExchangeEvery}번째 유료 연구마다\n연구 비용 −{ExchangeDiscount:0.##}%");
                Add(F.Acting, "긴급 지휘권", $"대장이 쓰러진 뒤 부활 후 {ActingSeconds:0.##}초까지\n소속 부하가 받는 피해 −{ActingReduction:0.##}%");

                if (leaders >= 2)
                {
                    Add(F.Joint, "합동 작전", $"대장 간 거리 {JointDistance:0.##}m 이내일 때\n각 대장 {JointRadius:0.##}m 내 소속 부하 공격 속도 +{JointSpeed:0.##}%");
                }

                if (garrison)
                {
                    Add(F.Watch, "빈자리 지키기", $"소속 대장이 {WatchSeconds:0.##}초 이상 자리를 비우면\n주둔 부하가 받는 피해 −{WatchReduction:0.##}%");
                }

                break;
            case B.Outpost:
                Add(F.Twin, "이중 망루", $"Lv.{TwinLevel:0.##}부터 두 번째 파수꾼 배치\n별도 표적 우선·위력 {TwinPower:0.##}%");
                Add(F.Bell, "비상 종소리", $"첫 피격 시 {BellRadius:0.##}m 안 아군\n{BellDuration:0.##}초간 공격 속도 +{BellSpeed:0.##}%");
                Add(F.Repair, "긴급 보수", $"주둔병이 있고 내구도 {RepairThreshold:0.##}% 이하에서\n{RepairTicks:0.##}초간 매초 최대 내구도의 {RepairHeal:0.##}% 수리");
                Add(F.Shift, "교대 근무", $"{ShiftRadius:0.##}m 내 주둔병 1명당 공격 속도\n+{ShiftSpeed:0.##}% 최대 {ShiftCount:0.##}명");
                Add(F.Fort, "방어 진지", $"{FortRadius:0.##}m 내 아군이 받는 피해 −{FortReduction:0.##}%\n전초기지 내구도 {FortThreshold:0.##}% 미만이면 −{FortWeak:0.##}%");
                Add(F.Guard, "수비대 편성", $"탑 {GuardRadius:0.##}m 내 주둔병\n공격력 +{GuardAttack:0.##}%·방어력 +{GuardArmor:0.##}");
                Add(F.Remote, "거점 수호", $"신단에서 {RemoteStart:0.##}m 이후 {RemoteStep:0.##}m마다\n전초기지 내구도 +{RemoteHealth:0.##}% (최대 {RemoteCap:0.##}%)");
                Add(F.Front, "방어 전선", $"외곽 정착지에 전초기지 증설\n증설 비용 {FrontDiscount:0.##}% 할인");
                break;
            case B.Clinic:
                Add(F.Box, "구급 상자", $"미사용 체력 회복량 {BoxStorage:0.##}초분 저장\n체력 {BoxThreshold:0.##}% 이하에 {BoxUse:0.##}초분 사용");
                Add(F.Focus, "집중 치료", $"체력 {FocusThreshold:0.##}% 이하 최저 체력\n1명에게 체력 회복량 +{FocusExtra:0.##}%");
                Add(F.Wave, "회복의 물결", $"기본 체력 회복 {WaveCharge:0.##}초분 누적마다\n{WaveRadius:0.##}배 범위에 체력 회복 +{WaveHeal:0.##}");
                Add(F.Medic, "응급 의료진", $"같은 정착지 대장 부활\n대기시간 {MedicReduction:0.##}% 단축");
                Add(F.Rescue, "긴급 처치", $"치명상에 체력 {RescueLife:0.##}로 생존\n{RescueTicks:0.##}초간 매초 체력 회복 +{RescueHeal:0.##}");
                Add(F.Precision, "정밀 진료", $"대장 체력 회복량 +{PrecisionExtra:0.##}%\n체력 {PrecisionThreshold:0.##}% 이하면 +{PrecisionCritical:0.##}%");
                Add(F.Stim, "자극제 투여", $"의료소에서 체력을 회복하는 동안\n공격 속도 +{StimSpeed:0.##}%");
                break;
            case B.Armory:
                Add(F.Lab, "통합 연구소", $"Lv.{LabLevel:0.##} 무기고 {LabStart:0.##}채째부터\n공격력 연구 효과 +{LabRate:0.##}%씩");
                Add(F.Volley, "집중 공격", $"같은 정착지 {VolleyCount:0.##}명이 {VolleyWindow:0.##}초 내 같은 적 공격\n{VolleyDuration:0.##}초간 해당 적에게 주는 피해 +{VolleyDamage:0.##}%");
                Add(F.Special, "특별 연구", $"먼저 상한에 도달한 공유 연구\n상한 +{SpecialLevels:0.##}단계");
                Add(F.Supply, "특수 보급", $"{SupplyWait:0.##}초간 공격을 멈춘 부하가 공격 시\n{SupplyDuration:0.##}초간 공격 속도 +{SupplySpeed:0.##}%");
                Add(F.Support, "전초기지 지원", $"무기고 기본 공격력 보너스의\n{SupportRatio:0.##}%를 전초기지에 추가 적용");
                Add(F.Reload, "신속 보급", $"{ReloadWait:0.##}초 비공격 후 매초\n탄창 {ReloadRate:0.##}% 자동 충전");
                Add(F.Captain, "대장 전용 장비", $"[K34] 후 {CaptainDuration:0.##}초간\n대장의 [K01]이 주는 피해 +{CaptainDamage:0.##}%");
                Add(F.Training, "무기 특화 훈련", $"소총 {TrainingRifleRange:0.##}m 이상 주는 피해 +{TrainingRifleDamage:0.##}%\n자동소총 {TrainingCount}연타 시 둔화\n산탄총 {TrainingRange:0.##}m 내 일반 적 밀어내기");
                break;
        }
    }
}
