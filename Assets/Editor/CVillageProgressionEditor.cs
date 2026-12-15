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
        EditorGUILayout.PropertyField(facility, new GUIContent("시설 종류"));
        EFacility type = (EFacility)facility.enumValueIndex;
        bool future = type >= EFacility.Greenhouse;

        if (future)
        {
            EditorGUILayout.HelpBox("현재 건설 메뉴에서는 준비 중입니다. 단계별 외형만 지정합니다.", MessageType.Info);
        }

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

                if (future)
                {
                    continue;
                }

                Draw(step, "Cost", "강화 비용 (당근)");

                if (type == EFacility.WatchPost)
                {
                    Draw(step, "ExtraGuards", "추가 정원");
                    Draw(step, "ExtraDefenseRadius", "방어 반경 증가");
                    Draw(step, "ExtraDetectionRadius", "탐지 반경 증가");
                }
                else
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
                        Draw(step, "RefillDiscount", "재충원 당근 비용 감소");
                    }
                }
            }
        }

        serializedObject.ApplyModifiedProperties();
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
        EditorGUILayout.HelpBox("신단이 처음 도달한 레벨에서 서로 다른 효과 3개를 뽑습니다. 가중치가 0인 항목과 상한에 도달한 항목은 제외됩니다.", MessageType.Info);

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
                EReward kind = (EReward)effect.enumValueIndex;

                if (kind == EReward.Capacity || kind == EReward.Unlock)
                {
                    Draw(rule, "Building", "대상 건물");
                }

                string unit = kind switch
                {
                    EReward.Unlock => "해금 단계 수",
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
            rule.FindPropertyRelative("Description").stringValue = "";
            rule.FindPropertyRelative("Amount").floatValue = 1;
            rule.FindPropertyRelative("Weight").floatValue = 1;
            rule.FindPropertyRelative("MinLevel").intValue = 2;
            rule.FindPropertyRelative("MaxLevel").intValue = 20;
            rule.FindPropertyRelative("MaxPicks").intValue = 0;
            rule.isExpanded = true;
        }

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
