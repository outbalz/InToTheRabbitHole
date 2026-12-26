using System.Collections.Generic;
using UnityEngine;
using CRule = SOShrineRewards.CRule;

internal enum ELeaderReward
{
    Chain,
    Extra,
    Inspire,
    Improvise,
    Rest,
    Mark,
    Wide,
    Slow,
    Prevent,
    Medicine,
    FirstAid,
    Clinic,
    Fourth,
    Push,
    Finish,
    Refill,
    Barrier,
    Tower,
    Snack,
    Rage,
    Solo,
    Comrade,
    Last,
    Fight,
    Spread,
    Symbiosis,
    Parasite,
    Grow,
    Mobilize,
    Honor,
    Protect,
    Everyone,
    Experience,
    Warmup,
    Journal,
    Study
}

[System.Serializable]
public sealed class CLeaderRewards
{

    [Header("열정적인 토끼")]
    [InspectorName("연쇄 반응 · 지연(초)"), Min(0)] public float ChainDelay = 0.3f;
    [InspectorName("연쇄 반응 · 반경"), Min(0)] public float ChainRadius = 2f;
    [InspectorName("연쇄 반응 · 위력%"), Min(0)] public float ChainPower = 60f;
    [InspectorName("하나 더! · 최소거리"), Min(0)] public float ExtraDistance = 4f;
    [InspectorName("하나 더! · 최소 적 수"), Min(1)] public int ExtraCount = 2;
    [InspectorName("하나 더! · 지연(초)"), Min(0)] public float ExtraDelay = 0.6f;
    [InspectorName("하나 더! · 위력%"), Min(0)] public float ExtraPower = 65f;
    [InspectorName("열정 전파 · 지속초"), Min(0)] public float InspireSeconds = 4f;
    [InspectorName("열정 전파 · 공격속도%"), Min(0)] public float InspireSpeed = 20f;
    [InspectorName("임기응변 · 최소 적 수"), Min(1)] public int ImproviseCount = 4;
    [InspectorName("임기응변 · 가속%"), Min(0)] public float ImproviseRate = 10f;

    [Header("게으른 토끼")]
    [InspectorName("눕고 싶어 · 측정초"), Min(0)] public float RestWindow = 4f;
    [InspectorName("눕고 싶어 · 이동한도"), Min(0)] public float RestTravel = 0.5f;
    [InspectorName("눕고 싶어 · 추가초"), Min(0)] public float RestExtra = 0.8f;
    [InspectorName("남이 해주겠지 · 지속초"), Min(0)] public float MarkSeconds = 3f;
    [InspectorName("남이 해주겠지 · 추가피해%"), Min(0)] public float MarkDamage = 20f;
    [InspectorName("귀찮으니까 한 번에 · 추가각도"), Min(0)] public float WideAngle = 30f;
    [InspectorName("귀찮으니까 한 번에 · 최대각도"), Min(0)] public float WideLimit = 120f;
    [InspectorName("여기 오지 마 · 지속초"), Min(0)] public float SlowSeconds = 3f;
    [InspectorName("여기 오지 마 · 둔화%"), Min(0)] public float SlowRate = 35f;

    [Header("세심한 토끼")]
    [InspectorName("예방 치료 · 전환%"), Min(0)] public float PreventRatio = 60f;
    [InspectorName("예방 치료 · 지속초"), Min(0)] public float PreventSeconds = 6f;
    [InspectorName("예방 치료 · 보호막 상한 (HP)"), Min(0)] public float PreventCap = 30f;
    [InspectorName("남은 약 · 반경"), Min(0)] public float MedicineRadius = 3f;
    [InspectorName("남은 약 · 지속초"), Min(0)] public float MedicineSeconds = 5f;
    [InspectorName("남은 약 · 초당회복 (HP)"), Min(0)] public float MedicineHeal = 6f;
    [InspectorName("응급 처치 · 발동체력%"), Min(0)] public float FirstAidThreshold = 40f;
    [InspectorName("응급 처치 · 회복 (HP)"), Min(0)] public float FirstAidHeal = 40f;
    [InspectorName("의료 협력 · 지연(초)"), Min(0)] public float ClinicDelay = 1f;
    [InspectorName("의료 협력 · 회복 (HP)"), Min(0)] public float ClinicHeal = 16f;

    [Header("능숙한 토끼")]
    [InspectorName("팡! 팡! 팡! 팡! · 위력%"), Min(0)] public float FourthPower = 100f;
    [InspectorName("밀어내기 · 거리"), Min(0)] public float PushDistance = 1.5f;
    [InspectorName("완벽한 마무리 · 일반피해%"), Min(0)] public float FinishDamage = 50f;
    [InspectorName("완벽한 마무리 · 보스피해%"), Min(0)] public float FinishBoss = 25f;
    [InspectorName("손에 익은 동작 · 대장충전%"), Min(0)] public float RefillLeader = 100f;
    [InspectorName("손에 익은 동작 · 산탄총부하충전%"), Min(0)] public float RefillSquad = 50f;

    [Header("그 토끼... 애는 착해")]
    [InspectorName("버,버텨요...! · 보호막 (HP)"), Min(0)] public float BarrierShield = 24f;
    [InspectorName("버,버텨요...! · 합산상한 (HP)"), Min(0)] public float BarrierCap = 50f;
    [InspectorName("거, 거기는 안돼...! · 피해감소%"), Min(0)] public float TowerReduction = 35f;
    [InspectorName("이..이거, 드실래요...? · 지속초"), Min(0)] public float SnackSeconds = 3f;
    [InspectorName("이..이거, 드실래요...? · 초당회복 (HP)"), Min(0)] public float SnackHeal = 8f;
    [InspectorName("으그으으윽!! · 공격력%"), Min(0)] public float RageAttack = 5f;
    [InspectorName("으그으으윽!! · 간격초"), Min(0)] public float RageInterval = 0.5f;
    [InspectorName("으그으으윽!! · 최대중첩"), Min(1)] public int RageCount = 5;
    [InspectorName("으그으으윽!! · 연장초"), Min(0)] public float RageExtra = 3f;

    [Header("과묵한 토끼")]
    [InspectorName("혼자면 충분해 · 반경"), Min(0)] public float SoloRadius = 10f;
    [InspectorName("혼자면 충분해 · 추가초"), Min(0)] public float SoloExtra = 3f;
    [InspectorName("조용한 전우 · 반경"), Min(0)] public float ComradeRadius = 6f;
    [InspectorName("조용한 전우 · 공유%"), Min(0)] public float ComradeRatio = 50f;
    [InspectorName("아직 안 끝났어 · 발동체력%"), Min(0)] public float LastThreshold = 40f;
    [InspectorName("아직 안 끝났어 · 지속초"), Min(0)] public float LastSeconds = 5f;
    [InspectorName("아직 안 끝났어 · 보호막 (HP)"), Min(0)] public float LastShield = 40f;
    [InspectorName("투쟁심 · 추가초"), Min(0)] public float FightExtra = 1f;

    [Header("똑똑한 토끼")]
    [InspectorName("포자 증식 · 반경"), Min(0)] public float SpreadRadius = 2f;
    [InspectorName("포자 증식 · 지속초"), Min(0)] public float SpreadSeconds = 3f;
    [InspectorName("포자 증식 · 최대개수"), Min(1)] public int SpreadCount = 2;
    [InspectorName("공생 관계 · 초당회복 (HP)"), Min(0)] public float SymbiosisHeal = 6f;
    [InspectorName("기생 포자 · 체류초"), Min(0)] public float ParasiteWait = 1f;
    [InspectorName("기생 포자 · 방어감소"), Min(0)] public float ParasiteArmor = 4f;
    [InspectorName("기생 포자 · 이탈후초"), Min(0)] public float ParasiteSeconds = 2f;
    [InspectorName("균사 확장 · 성장초"), Min(0)] public float GrowSeconds = 4f;
    [InspectorName("균사 확장 · 초당증가%"), Min(0)] public float GrowRate = 15f;
    [InspectorName("균사 확장 · 최대반경%"), Min(0)] public float GrowCap = 160f;

    [Header("오만한 토끼")]
    [InspectorName("총동원령 · 최대인원"), Min(1)] public int MobilizeCount = 2;
    [InspectorName("가문의 명예 · 인당피해%"), Min(0)] public float HonorDamage = 5f;
    [InspectorName("가문의 명예 · 최대인원"), Min(1)] public int HonorCount = 6;
    [InspectorName("아가씨를 지켜라! · 발동체력%"), Min(0)] public float ProtectThreshold = 40f;
    [InspectorName("아가씨를 지켜라! · 지속초"), Min(0)] public float ProtectSeconds = 6f;
    [InspectorName("아가씨를 지켜라! · 공격속도%"), Min(0)] public float ProtectSpeed = 35f;
    [InspectorName("아가씨를 지켜라! · 피해감소%"), Min(0)] public float ProtectReduction = 20f;
    [InspectorName("아가씨를 지켜라! · 대기초"), Min(0)] public float ProtectCooldown = 20f;
    [InspectorName("모두의 호위대 · 승급반경"), Min(0)] public float EveryoneRadius = 7f;

    [Header("성실한 토끼")]
    [InspectorName("경험의 축적 · 추가초"), Min(0)] public float ExperienceExtra = 10f;
    [InspectorName("준비 운동 · 준비초"), Min(0)] public float WarmupWait = 1f;
    [InspectorName("준비 운동 · 비전투초"), Min(0)] public float WarmupReset = 5f;
    [InspectorName("연구 일지 · 연구간격"), Min(1)] public int JournalStep = 3;
    [InspectorName("연구 일지 · 최대추가"), Min(1)] public int JournalCount = 3;
    [InspectorName("현장 학습 · 중첩당할인"), Min(1)] public int StudyAmount = 1;

    internal static EBossSkill OwnerOf(ELeaderReward id) => id switch
    {
        ELeaderReward.Chain or ELeaderReward.Extra or ELeaderReward.Inspire or ELeaderReward.Improvise => EBossSkill.Grenade,
        ELeaderReward.Rest or ELeaderReward.Mark or ELeaderReward.Wide or ELeaderReward.Slow => EBossSkill.Suppression,
        ELeaderReward.Prevent or ELeaderReward.Medicine or ELeaderReward.FirstAid or ELeaderReward.Clinic => EBossSkill.Treatment,
        ELeaderReward.Fourth or ELeaderReward.Push or ELeaderReward.Finish or ELeaderReward.Refill => EBossSkill.Burst,
        ELeaderReward.Barrier or ELeaderReward.Tower or ELeaderReward.Snack or ELeaderReward.Rage => EBossSkill.Rally,
        ELeaderReward.Solo or ELeaderReward.Comrade or ELeaderReward.Last or ELeaderReward.Fight => EBossSkill.Survival,
        ELeaderReward.Spread or ELeaderReward.Symbiosis or ELeaderReward.Parasite or ELeaderReward.Grow => EBossSkill.Spores,
        ELeaderReward.Mobilize or ELeaderReward.Honor or ELeaderReward.Protect or ELeaderReward.Everyone => EBossSkill.Escort,
        ELeaderReward.Experience or ELeaderReward.Warmup or ELeaderReward.Journal or ELeaderReward.Study => EBossSkill.Adaptation,
        _ => throw new System.ArgumentOutOfRangeException(nameof(id))
    };

    internal void Collect(CRecruitmentBuilding hall, HashSet<ELeaderReward> owned, List<CRule> pool)
    {
        void Add(ELeaderReward id, string title, string text)
        {
            if (!owned.Contains(id) && !pool.Exists(rule => rule.LeaderReward == id))
            {
                pool.Add(new CRule { LeaderReward = id, Title = title, Description = text,
                    CaptainDefinition = hall.BossDefinition, Captain = hall.BossName ?? hall.BossDefinition.DisplayName });
            }
        }

        switch (hall.BossDefinition.BossSkill.Kind)
        {
            case EBossSkill.Grenade:
                Add(ELeaderReward.Chain, "연쇄 반응", $"[B23]으로 처치한 가장 바깥 적 위치에 {ChainDelay:0.##}초 뒤 반경 {ChainRadius:0.##}m에 {ChainPower:0.##}% 추가 폭발");
                Add(ELeaderReward.Extra, "하나 더!", $"{ExtraDistance:0.##}m 떨어진 {ExtraCount:0.##}명 이상 무리에 [B23] {ExtraPower:0.##}% 추가 투척");
                Add(ELeaderReward.Inspire, "열정 전파", $"[B23] 명중 시 {InspireSeconds:0.##}초간 부대 공격 속도 +{InspireSpeed:0.##}%");
                Add(ELeaderReward.Improvise, "임기응변", $"사거리 내 적 {ImproviseCount:0.##}명 이상이면 매초 적 1명당 [B23] 남은 대기시간 −{ImproviseRate * 0.01f:0.##}초");
                break;
            case EBossSkill.Suppression:
                Add(ELeaderReward.Rest, "눕고 싶어", $"{RestWindow:0.##}초간 {RestTravel:0.##}m 이하 이동 시 [B02] 마지막 경직 +{RestExtra:0.##}초");
                Add(ELeaderReward.Mark, "남이 해주겠지", $"[B02]에 맞은 적에게 다른 아군이 {MarkSeconds:0.##}초간 주는 피해 +{MarkDamage:0.##}%");
                Add(ELeaderReward.Wide, "귀찮으니까 한 번에", $"[B02] 각도 +{WideAngle:0.##}° (최대 {WideLimit:0.##}°)");
                Add(ELeaderReward.Slow, "여기 오지 마", $"[B02] 경직 종료 후 {SlowSeconds:0.##}초간 둔화 (이동 속도 −{SlowRate:0.##}%)");
                break;
            case EBossSkill.Treatment:
                Add(ELeaderReward.Prevent, "예방 치료", $"[B17] 초과 회복량의 {PreventRatio:0.##}%를 {PreventSeconds:0.##}초간 보호막으로 전환 (최대 {PreventCap:0.##})");
                Add(ELeaderReward.Medicine, "남은 약", $"[B17] 후 반경 {MedicineRadius:0.##}m에 {MedicineSeconds:0.##}초간 매초 체력 회복 +{MedicineHeal:0.##}");
                Add(ELeaderReward.FirstAid, "응급 처치", $"체력 {FirstAidThreshold:0.##}% 이하 아군 중 1명에게 [B17] 체력 회복 +{FirstAidHeal:0.##}");
                Add(ELeaderReward.Clinic, "의료 협력", $"[B17] 시 근처 의료소가 {ClinicDelay:0.##}초 뒤 범위 내 아군 체력 회복 +{ClinicHeal:0.##}");
                break;
            case EBossSkill.Burst:
                Add(ELeaderReward.Fourth, "팡! 팡! 팡! 팡!", $"[B08] 마지막에 {FourthPower:0.##}% 위력으로 한 번 더 공격");
                Add(ELeaderReward.Push, "밀어내기", $"[B08] 마지막 타격 시 일반 적 밀어내기 (최대 {PushDistance:0.##}m)");
                Add(ELeaderReward.Finish, "완벽한 마무리", $"[B08] 마지막 타격이 주는 피해 +{FinishDamage:0.##}% (보스 +{FinishBoss:0.##}%)");
                Add(ELeaderReward.Refill, "손에 익은 동작", $"[B08] 종료 시 탄창 충전 대장 {RefillLeader:0.##}%·산탄총 부하 {RefillSquad:0.##}%");
                break;
            case EBossSkill.Rally:
                Add(ELeaderReward.Barrier, "버,버텨요...!", $"[B20] 대상에게 보호막 {BarrierShield:0.##} 부여");
                Add(ELeaderReward.Tower, "거, 거기는 안돼...!", $"[B20] 범위 내 가동 전초기지가 받는 피해 −{TowerReduction:0.##}%");
                Add(ELeaderReward.Snack, "이..이거, 드실래요...?", $"[B20] 중 첫 피격 후 {SnackSeconds:0.##}초간 매초 체력 회복 +{SnackHeal:0.##}");
                Add(ELeaderReward.Rage, "으그으으윽!!", $"[B20] 대상 피격 시 공격력 +{RageAttack:0.##}% 최대 {RageCount:0.##}회");
                break;
            case EBossSkill.Survival:
                Add(ELeaderReward.Solo, "혼자면 충분해", $"{SoloRadius:0.##}m 내 다른 대장이 없으면 생존본능 +{SoloExtra:0.##}초");
                Add(ELeaderReward.Comrade, "조용한 전우", $"{ComradeRadius:0.##}m 내 직속 부하에게 [B05] {ComradeRatio:0.##}% 공유");
                Add(ELeaderReward.Last, "아직 안 끝났어", $"[B05] 종료 시 체력 {LastThreshold:0.##}% 이하면 {LastSeconds:0.##}초간 {LastShield:0.##} 보호막");
                Add(ELeaderReward.Fight, "투쟁심", $"[B05] 중 직접 처치할 때마다 지속시간 +{FightExtra:0.##}초");
                break;
            case EBossSkill.Spores:
                Add(ELeaderReward.Spread, "포자 증식", $"[B29] 안에서 적이 쓰러지면 {SpreadSeconds:0.##}초짜리 작은 포자 최대 {SpreadCount:0.##}개");
                Add(ELeaderReward.Symbiosis, "공생 관계", $"[B29] 안의 아군은 매초 체력 회복 +{SymbiosisHeal:0.##}");
                Add(ELeaderReward.Parasite, "기생 포자", $"{ParasiteWait:0.##}초간 [B29]에 노출 시 방어력 감소 {ParasiteArmor:0.##}\n이탈 후 {ParasiteSeconds:0.##}초 유지");
                Add(ELeaderReward.Grow, "균사 확장", $"{GrowSeconds:0.##}초간 매초 [B29] 반경 +{GrowRate:0.##}% (최대 {GrowCap:0.##}%)");
                break;
            case EBossSkill.Escort:
                Add(ELeaderReward.Mobilize, "총동원령", $"[B26] 한 번에 최대 {MobilizeCount:0.##}명 승급 (비용은 인원별)");
                Add(ELeaderReward.Honor, "가문의 명예", $"직속 [B28] 1명당 대장이 주는 범위 피해 +{HonorDamage:0.##}% 최대 {HonorCount:0.##}명");
                Add(ELeaderReward.Protect, "아가씨를 지켜라!", $"대장 체력 {ProtectThreshold:0.##}% 이하 시 {ProtectSeconds:0.##}초간 [B28] 공격 속도 +{ProtectSpeed:0.##}%·받는 피해 −{ProtectReduction:0.##}%");
                Add(ELeaderReward.Everyone, "모두의 호위대", $"{EveryoneRadius:0.##}m 내 다른 부대의 부하와 주둔병도 [B28]로 승급 가능");
                break;
            case EBossSkill.Adaptation:
                Add(ELeaderReward.Experience, "경험의 축적", $"[B14] 중첩 유지시간 +{ExperienceExtra:0.##}초");
                Add(ELeaderReward.Warmup, "준비 운동", $"{WarmupReset:0.##}초 비전투 후 첫 [B14]을 {WarmupWait:0.##}초 만에 발동");
                Add(ELeaderReward.Journal, "연구 일지", $"능력치 연구 {JournalStep:0.##}단계마다 중첩 한도 +1 (최대 +{JournalCount:0.##})");
                Add(ELeaderReward.Study, "현장 학습", $"매초 중첩당 최저 레벨 연구비 −{CResourceText.Carrot} {StudyAmount:0.##}\n0이면 자동 연구");
                break;
        }
    }
}
