using UnityEditor;
using UnityEngine;

[CustomPropertyDrawer(typeof(CVillageConstruction.SDecorRule))]
public sealed class CDecorRuleDrawer : PropertyDrawer
{
    private static readonly string[] Fields = { "Level1", "Level2", "Level3", "Level4", "Level5" };

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label) =>
        3 * (EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing);

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        EditorGUI.BeginProperty(position, label, property);
        position = EditorGUI.IndentedRect(position);
        int indent = EditorGUI.indentLevel;
        EditorGUI.indentLevel = 0;
        float height = EditorGUIUtility.singleLineHeight;
        float line = height + EditorGUIUtility.standardVerticalSpacing;
        float step = position.width / Fields.Length;
        Rect title = new(position.x, position.y, position.width, height);
        EditorGUI.LabelField(title, new GUIContent(label.text, "건물 한 채의 전체 목표 수량입니다. 강화 시 기존 장식을 유지하므로 이전 레벨보다 낮게 설정할 수 없습니다. 최대 32개이며 공간이 부족하면 일부만 배치합니다."));
        int previous = 0;

        for (int i = 0; i < Fields.Length; i++)
        {
            Rect box = new(position.x + i * step, position.y + line, step - 3, height);
            EditorGUI.LabelField(box, $"Lv.{i + 1}", EditorStyles.centeredGreyMiniLabel);
            box.y += line;
            SerializedProperty count = property.FindPropertyRelative(Fields[i]);
            EditorGUI.BeginChangeCheck();
            int value = EditorGUI.IntField(box, count.intValue);

            if (EditorGUI.EndChangeCheck())
            {
                count.intValue = Mathf.Clamp(value, previous, 32);

                for (int j = i + 1; j < Fields.Length; j++)
                {
                    SerializedProperty later = property.FindPropertyRelative(Fields[j]);
                    later.intValue = Mathf.Max(later.intValue, count.intValue);
                }
            }

            previous = count.intValue;
        }

        EditorGUI.indentLevel = indent;
        EditorGUI.EndProperty();
    }
}
