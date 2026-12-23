using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(SOSettlementRules))]
public sealed class CSettlementRulesEditor : Editor
{
    private static readonly string[] Policies = { "War", "Food", "Recruit", "Watch", "Clinic", "Fort", "Leader" };
    private static readonly string[] Gifts = { "WarGift", "HealGift", "TowerGift", "ReturnGift", "ShrineGift", "SupplyGift" };
    private static readonly string[] Labels = { "소박한 봉헌", "정성스러운 봉헌", "성대한 봉헌", "대제례" };
    private static readonly string[] Levels = { "Small", "Normal", "Grand", "Feast" };

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUILayout.PropertyField(serializedObject.FindProperty("ReinforcementVacancy"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("ReserveMinimum"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("FrontLine"), new GUIContent("전선 유지와 수복"), true);
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("정착지 운영 정책", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("배급량별 최종 효과를 입력합니다. 배급량이 0이면 효과와 지출이 모두 중단됩니다.", MessageType.Info);

        foreach (string key in Policies)
        {
            SerializedProperty policy = serializedObject.FindProperty(key);

            if (!Expand(policy, policy.FindPropertyRelative("Name").stringValue))
            {
                continue;
            }

            using (new EditorGUI.IndentLevelScope())
            {
                EditorGUILayout.PropertyField(policy.FindPropertyRelative("Name"), new GUIContent("표시 이름"));
                SerializedProperty values = policy.FindPropertyRelative("Values");
                int count = Mathf.Max(1, EditorGUILayout.DelayedIntField("최대 배급량 / 초", values.arraySize));

                if (count != values.arraySize)
                {
                    values.arraySize = count;
                }

                SerializedProperty regen = key == "Food" ? serializedObject.FindProperty("Regeneration") : null;

                if (regen != null && regen.arraySize != count)
                {
                    regen.arraySize = count;
                }

                for (int i = 0; i < count; i++)
                {
                    SerializedProperty value = values.GetArrayElementAtIndex(i);
                    float limit = key is "Recruit" or "Fort" or "Leader" ? 100 : float.MaxValue;
                    value.floatValue = Mathf.Clamp(EditorGUILayout.FloatField($"초당 {i + 1}개 · 효과 (%)", value.floatValue), 0, limit);

                    if (regen != null)
                    {
                        SerializedProperty heal = regen.GetArrayElementAtIndex(i);
                        heal.floatValue = Mathf.Max(0, EditorGUILayout.FloatField("    초당 회복량", heal.floatValue));
                    }
                }
            }
        }

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("신단 봉헌", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("Reserve"), new GUIContent("최소 보유량 초기값"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("ReserveStep"), new GUIContent("보유량 조정 단위"));
        EditorGUILayout.HelpBox("각 단계는 독립적으로 설정합니다. 수호에는 손상된 탑, 귀환에는 부활 대기 중인 대장이 필요합니다. 자동 봉헌은 효과가 끝나고 재사용 대기시간이 지난 뒤 가능합니다.", MessageType.Info);

        foreach (string key in Gifts)
        {
            SerializedProperty gift = serializedObject.FindProperty(key);

            if (!Expand(gift, gift.FindPropertyRelative("Name").stringValue + "의 가호"))
            {
                continue;
            }

            using (new EditorGUI.IndentLevelScope())
            {
                EditorGUILayout.PropertyField(gift.FindPropertyRelative("Name"), new GUIContent("가호 이름"));

                for (int index = 0; index < Levels.Length; index++)
                {
                    SerializedProperty tier = gift.FindPropertyRelative(Levels[index]);

                    if (!Expand(tier, Labels[index]))
                    {
                        continue;
                    }

                    using (new EditorGUI.IndentLevelScope())
                    {
                        EditorGUILayout.PropertyField(tier.FindPropertyRelative("Cost"), new GUIContent("봉헌 비용"));
                        EditorGUILayout.PropertyField(tier.FindPropertyRelative("Power"), new GUIContent(key == "HealGift" ? "초당 회복량 (HP)" : "효과 (%)"));
                        SerializedProperty trigger = tier.FindPropertyRelative("Trigger");
                        EditorGUILayout.PropertyField(trigger, new GUIContent("자동 발동 조건"));

                        if ((EOfferingTrigger)trigger.enumValueIndex is EOfferingTrigger.Tower or EOfferingTrigger.Wounded or EOfferingTrigger.Vacancy)
                        {
                            EditorGUILayout.PropertyField(tier.FindPropertyRelative("Threshold"), new GUIContent("조건 기준 (%)"));
                        }

                        if (key != "ReturnGift")
                        {
                            EditorGUILayout.PropertyField(tier.FindPropertyRelative("Duration"), new GUIContent("지속 시간 (초)"));
                        }

                        EditorGUILayout.PropertyField(tier.FindPropertyRelative("Cooldown"), new GUIContent("재사용 대기시간 (초)"));
                    }
                }
            }
        }

        serializedObject.ApplyModifiedProperties();
    }

    private static bool Expand(SerializedProperty property, string title)
    {
        property.isExpanded = EditorGUILayout.Foldout(property.isExpanded, title, true);
        return property.isExpanded;
    }
}
