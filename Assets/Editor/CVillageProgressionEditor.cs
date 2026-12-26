using UnityEditor;
using UnityEngine;
using EFacility = SOBuildingProgression.EFacility;
using EReward = SOShrineRewards.EReward;

[CustomEditor(typeof(SOBuildingProgression))]
public sealed class CBuildingProgressionEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        SerializedProperty facility = serializedObject.FindProperty("Facility");
        SerializedProperty settings = serializedObject.FindProperty("Settings");
        EditorGUI.BeginChangeCheck();
        EditorGUILayout.PropertyField(facility, new GUIContent("시설 종류"));
        bool changed = EditorGUI.EndChangeCheck();
        EFacility type = (EFacility)facility.enumValueIndex;

        if (changed || settings.managedReferenceValue == null)
        {
            settings.managedReferenceValue = SOBuildingProgression.CreateSettings(type);
            serializedObject.ApplyModifiedProperties();
            serializedObject.Update();
            settings = serializedObject.FindProperty("Settings");
        }

        DrawBase(settings, type);
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("1레벨", EditorStyles.boldLabel);
        DrawEffects(settings, type, 1);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("Level1"), new GUIContent("1레벨 외형"));

        if (type == EFacility.RecruitHouse)
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty("StartingResidents"), new GUIContent("1레벨 최대 충원 인원"));
        }

        for (int level = 2; level <= 5; level++)
        {
            SerializedProperty step = serializedObject.FindProperty("Level" + level);
            step.isExpanded = EditorGUILayout.Foldout(step.isExpanded, $"{level}레벨", true);

            if (!step.isExpanded)
            {
                continue;
            }

            using (new EditorGUI.IndentLevelScope())
            {
                Draw(step, "Model", "외형 프리팹");

                Draw(step, "Cost", "강화 비용 (당근)");
                DrawEffects(settings, type, level);

                if (type == EFacility.WatchPost)
                {
                    Draw(step, "ExtraGuards", "추가 정원");
                    Draw(step, "ExtraDefenseRadius", "방어 반경 증가");
                    Draw(step, "ExtraDetectionRadius", "탐지 반경 증가");
                }
                else if (type == EFacility.RecruitHouse || type == EFacility.BossHall)
                {
                    Draw(step, "DelayMultiplier", type == EFacility.BossHall ? "재소환 시간 배율" : "재충원 시간 배율");
                    EditorGUILayout.HelpBox("직전 레벨에 곱합니다. 0.85는 대기 시간 15% 단축입니다.", MessageType.None);

                    if (type == EFacility.BossHall)
                    {
                        Draw(step, "ExtraSupport", "소속 부대 추가 정원");
                    }
                    else
                    {
                        Draw(step, "ExtraSupport", "최대 충원 인원 증가");
                        Draw(step, "RefillChange", "재충원 비용 증감 (+/−)");
                        Draw(step, "ResidentHealthPercent", "최대 체력 추가 (%)");
                        Draw(step, "ResidentArmor", "방어력 추가");
                    }
                }
            }
        }

        serializedObject.ApplyModifiedProperties();

        if (type == EFacility.RecruitHouse)
        {
            SOBuildingProgression house = (SOBuildingProgression)target;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("레벨별 누적 수치 · 첫 입주 무료", EditorStyles.boldLabel);

            for (int level = 1; level <= 5; level++)
            {
                SOBuildingProgression.SHouseStats stats = house.HouseAt(level);
                EditorGUILayout.HelpBox($"Lv.{level}   정원 {stats.Residents}명   재충원 {stats.Cost}개 / {stats.Delay:0.##}초\n" +
                    $"최대 체력 +{stats.HealthPercent:0.##}%   방어력 +{stats.Armor:0.##}", MessageType.None);
            }
        }
    }

    private static void DrawBase(SerializedProperty settings, EFacility type)
    {
        switch (type)
        {
            case EFacility.Infirmary:
                Draw(settings, "MedicSign", "의무병 머리 위 표식");
                break;
            case EFacility.BossHall:
                Draw(settings, "SupportCapacity", "기본 부대 정원");
                Draw(settings, "RespawnDelay", "기본 재소환 시간 (초)");
                Draw(settings, "TownBonusPerLevel", "레벨당 정착지 보너스 증가 (%)");
                break;
            case EFacility.RecruitHouse:
                Draw(settings, "Limit", "전체 주택 건설 상한");
                Draw(settings, "BuildCost", "건설 비용");
                Draw(settings, "RefillDelay", "기본 재충원 시간 (초)");
                Draw(settings, "RefillCost", "기본 재충원 비용");
                break;
            case EFacility.WatchPost:
                Draw(settings, "Capacity", "기본 배속 정원");
                Draw(settings, "DefenseRadius", "기본 방어 반경 (m)");
                Draw(settings, "DetectionRadius", "기본 탐지 반경 (m)");
                Draw(settings, "AttackInterval", "소총 공격 간격 (초)");
                Draw(settings, "RepairCost", "복구 비용 (당근)");
                Draw(settings, "RestoreSeconds", "완전 복구 시간 (초, 피격 제외)");
                Draw(settings, "RepairSafetyRadius", "복구 시 적 확인 반경 (m)");
                Draw(settings, "BaseRepairPercent", "기본 수리 (% 최대 체력/초)");
                Draw(settings, "FullGuardRepairPercent", "주둔율 100% 추가 수리 (%/초)");
                Draw(settings, "CombatRepairEfficiency", "교전 중 수리 효율 (%)");
                Draw(settings, "HitRepairEfficiency", "직접 피격 중 수리 효율 (%)");
                Draw(settings, "RepairDelay", "피격 효율 적용 시간 (초)");
                Draw(settings, "FireThreshold", "화재 시작 체력 비율");
                Draw(settings, "FireEffect", "화재 파티클");
                Draw(settings, "StatusPrefab", "체력 및 복구 표시");
                break;
            case EFacility.ArmouryForge:
                Draw(settings, "ResearchLevelsPerLevel", "레벨당 연구 상한 증가");
                DrawResearchCosts(settings.FindPropertyRelative("ResearchCosts"));
                Draw(settings, "AttackPerResearch", "연구당 공격력 증가 (%)");
                Draw(settings, "MagazinePerResearch", "연구당 장탄수 증가");
                Draw(settings, "PenetrationPerResearch", "연구당 관통력 증가 (%p)");
                Draw(settings, "DiscountRadius", "연구 할인 반경 (m)");
                Draw(settings, "DiscountPercent", "연구 할인율 (%)");
                break;
        }
    }

    private static void DrawEffects(SerializedProperty settings, EFacility type, int level)
    {
        void Value(string key, string label, int first = 1)
        {
            SerializedProperty values = settings.FindPropertyRelative(key);
            EditorGUILayout.PropertyField(values.GetArrayElementAtIndex(level - first), new GUIContent(label));
        }

        if (type >= EFacility.Greenhouse)
        {
            Value("Radius", "효과 반경 (m)");
        }

        switch (type)
        {
            case EFacility.WatchPost:
                Value("Durability", "전초기지 체력");
                Value("SunpatchIncome", "자생지 한 곳당 당근 / 초");
                Value("Roof", "지붕 화재 위치");
                Value("AttackPower", "발당 공격력");
                Value("AttackRange", "사거리 (m)");
                Value("LookoutPose", "탑 토끼 위치 XYZ · 크기 W");

                if (level >= COutpostOption.MgLevel)
                {
                    Value("MgShotsPerSecond", "MG 초당 발사 수", COutpostOption.MgLevel);
                }

                break;
            case EFacility.Greenhouse:
                Value("IncomePerSecond", "초당 당근 수입");
                Value("HealthPercent", "최대 체력 보너스 (%)");
                break;
            case EFacility.Infirmary:
                Value("HealPerSecond", "의료소 초당 체력 회복");
                Value("MedicCapacity", "대장별 의무병 정원");
                Value("SquadHealing", "의무병 전체 초당 체력 회복");
                Value("MedicRadius", "의무병 치료 반경 (m)");
                Value("MedicDelay", "무료 충원 대기시간 (초)");
                EditorGUILayout.HelpBox("정착지 최고 레벨 의료소 기준입니다. 각 의무병은 전체 회복량을 정원으로 나눈 만큼 범위 내 소속 대장과 부하 각각의 체력을 회복합니다.", MessageType.Info);
                Value("RegenPercent", "초당 체력 재생 보너스 (%p)");
                break;
            case EFacility.ArmouryForge:
                if (level == 1)
                {
                    Draw(settings, "AttackPercent", "기본 공격력 보너스 (%)");
                }
                else
                {
                    Value("AttackIncrease", "공격력 보너스 증가 (%p)", 2);
                }

                break;
        }
    }

    private static void DrawResearchCosts(SerializedProperty costs)
    {
        costs.isExpanded = EditorGUILayout.Foldout(costs.isExpanded, "공유 연구 · 누적 횟수별 비용", true);
        if (!costs.isExpanded)
        {
            return;
        }

        using (new EditorGUI.IndentLevelScope())
        {
            EditorGUILayout.HelpBox("모든 무기고의 공격력·장탄수·관통력 연구를 합산합니다. 할인 전 비용이며, 마지막 회차 이후에는 마지막 값을 사용합니다.", MessageType.Info);
            int count = Mathf.Max(1, EditorGUILayout.DelayedIntField("비용 단계 수", costs.arraySize));
            if (count != costs.arraySize)
            {
                costs.arraySize = count;
            }
            for (int i = 0; i < costs.arraySize; i++)
            {
                EditorGUILayout.PropertyField(costs.GetArrayElementAtIndex(i), new GUIContent($"{i + 1}번째 연구"));
            }
        }
    }

    private static void Draw(SerializedProperty step, string key, string label)
    {
        EditorGUILayout.PropertyField(step.FindPropertyRelative(key), new GUIContent(label));
    }
}

[CustomEditor(typeof(SOShrineRewards))]
public sealed class CShrineRewardsEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        SerializedProperty rules = serializedObject.FindProperty("Rules");
        EditorGUILayout.LabelField("건물 강화 해금 · 최고 도달 신단 레벨", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("모든 건물은 1레벨부터 건설합니다. 같은 값을 지정하면 여러 단계가 함께 열립니다. 강등 후에도 해금은 유지됩니다.", MessageType.Info);

        for (int level = 2; level <= 5; level++)
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty($"BuildingLevel{level}"),
                new GUIContent($"건물 Lv. {level} 필요 신단 레벨"));
        }

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("신단 최초 도달 보상", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("서로 다른 효과 3개를 뽑습니다. 건설 상한, 가중치 0, 획득 한도에 도달한 항목은 제외합니다. 부족한 자리는 아래 예비 보상으로 채웁니다.", MessageType.Info);

        for (int i = 0; i < rules.arraySize; i++)
        {
            SerializedProperty rule = rules.GetArrayElementAtIndex(i);
            SerializedProperty title = rule.FindPropertyRelative("Title");
            rule.isExpanded = EditorGUILayout.Foldout(rule.isExpanded, $"{i + 1}. {title.stringValue}", true);

            if (!rule.isExpanded)
            {
                continue;
            }

            using (new EditorGUI.IndentLevelScope())
            {
                EditorGUILayout.PropertyField(title, new GUIContent("보상 이름"));
                Draw(rule, "Description", "설명");
                SerializedProperty effect = rule.FindPropertyRelative("Effect");
                EditorGUILayout.PropertyField(effect, new GUIContent("효과"));
                EReward kind = (EReward)effect.intValue;

                if (kind == EReward.Capacity)
                {
                    Draw(rule, "Building", "대상 건물");
                }

                string unit = kind switch
                {
                    EReward.Capacity => "건설 상한 증가량",
                    EReward.Carrots => "즉시 지급 당근",
                    EReward.Income => "추가 당근 / 초",
                    _ => "온실 효율 증가 (%p)"
                };
                Draw(rule, "Amount", unit);
                Draw(rule, "Weight", "등장 가중치");
                Draw(rule, "MinLevel", "최소 신단 레벨");
                Draw(rule, "MaxLevel", "최대 신단 레벨");
                Draw(rule, "MaxPicks", "획득 한도 (0은 무제한)");

                if (GUILayout.Button("이 보상 삭제"))
                {
                    rules.DeleteArrayElementAtIndex(i);
                    break;
                }
            }
        }

        if (GUILayout.Button("보상 추가"))
        {
            int index = rules.arraySize++;
            SerializedProperty rule = rules.GetArrayElementAtIndex(index);
            rule.FindPropertyRelative("Title").stringValue = "새 보상";
            rule.FindPropertyRelative("Effect").intValue = (int)EReward.Carrots;
            rule.FindPropertyRelative("Description").stringValue = "";
            rule.FindPropertyRelative("Amount").floatValue = 1;
            rule.FindPropertyRelative("Weight").floatValue = 1;
            rule.FindPropertyRelative("MinLevel").intValue = 2;
            rule.FindPropertyRelative("MaxLevel").intValue = 20;
            rule.FindPropertyRelative("MaxPicks").intValue = 0;
            rule.isExpanded = true;
        }

        EditorGUILayout.PropertyField(serializedObject.FindProperty("Facilities"), new GUIContent("건물 고유 보상 · 거리 m / 시간 초"), true);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("Leaders"), new GUIContent("대장 고유 보상 · 거리 m / 시간 초"), true);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("ReserveCarrots"), new GUIContent("당근 지급량"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("ReserveIncome"), new GUIContent("추가 수입 / 초"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("ReserveGreenhousePercent"), new GUIContent("온실 효율 증가 (%p)"));
        serializedObject.ApplyModifiedProperties();
    }

    private static void Draw(SerializedProperty rule, string key, string label)
    {
        EditorGUILayout.PropertyField(rule.FindPropertyRelative(key), new GUIContent(label));
    }
}
