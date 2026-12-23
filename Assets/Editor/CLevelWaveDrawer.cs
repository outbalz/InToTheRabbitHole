using UnityEditor;
using UnityEngine;

[CustomPropertyDrawer(typeof(CEnemyWaveSpawner.CLevelWave))]
public sealed class CLevelWaveDrawer : PropertyDrawer
{
    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        int count = property.isExpanded ? property.FindPropertyRelative("Bosses").arraySize : 0;
        return EditorGUI.GetPropertyHeight(property, label, true) + count * 3 * Row;
    }

    private static float Row => EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;

    private static void DrawDefense(Rect line, SOUnitDefinition boss)
    {
        if (boss == null)
        {
            EditorGUI.LabelField(line, "보스 에셋을 먼저 지정하세요.");
            return;
        }

        EditorGUI.LabelField(line, new GUIContent(boss.DisplayName + " · " + boss.name,
            "연결된 유닛 에셋을 직접 수정합니다. 같은 에셋을 참조하는 모든 곳에 반영됩니다."), EditorStyles.boldLabel);
        using (SerializedObject unit = new SerializedObject(boss))
        {
            line.y += Row;
            EditorGUI.PropertyField(line, unit.FindProperty("_maximumHealth"), new GUIContent("최대 체력"));
            line.y += Row;
            EditorGUI.PropertyField(line, unit.FindProperty("_armor"), new GUIContent("방어력"));
            unit.ApplyModifiedProperties();
        }
    }

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        string path = property.propertyPath;
        int start = path.LastIndexOf('[') + 1;
        int end = path.LastIndexOf(']');
        SerializedProperty groups = property.FindPropertyRelative("Groups");
        int total = 0;

        for (int i = 0; i < groups.arraySize; i++)
        {
            total += groups.GetArrayElementAtIndex(i).FindPropertyRelative("Count").intValue;
        }

        if (end > start && int.TryParse(path.Substring(start, end - start), out int index))
        {
            int directions = property.FindPropertyRelative("Directions").intValue;
            bool staged = property.serializedObject.FindProperty("_staged").boolValue;
            int parts = property.FindPropertyRelative("Weights").arraySize;
            float seconds = property.FindPropertyRelative("Period").floatValue;
            string mode = staged ? $" · {seconds:0.#}초 / {Mathf.Max(1, parts)}차" : "";
            label = new GUIContent($"Lv. {index + 1} · 기본 {total}마리 · {directions}방향{mode}");
        }

        position.height = EditorGUI.GetPropertyHeight(property, label, true);
        EditorGUI.PropertyField(position, property, label, true);

        if (!property.isExpanded || property.serializedObject.isEditingMultipleObjects)
        {
            return;
        }

        SerializedProperty bosses = property.FindPropertyRelative("Bosses");
        Rect line = new(position.x, position.yMax + EditorGUIUtility.standardVerticalSpacing,
            position.width, EditorGUIUtility.singleLineHeight);
        using (new EditorGUI.IndentLevelScope())
        {
            for (int i = 0; i < bosses.arraySize; i++)
            {
                DrawDefense(line, bosses.GetArrayElementAtIndex(i).objectReferenceValue as SOUnitDefinition);
                line.y += 3 * Row;
            }
        }
    }
}
