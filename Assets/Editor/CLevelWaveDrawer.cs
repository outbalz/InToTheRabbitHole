using UnityEditor;
using UnityEngine;

[CustomPropertyDrawer(typeof(CEnemyWaveSpawner.CLevelWave))]
public sealed class CLevelWaveDrawer : PropertyDrawer
{
    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        return EditorGUI.GetPropertyHeight(property, label, true);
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
            label = new GUIContent($"Lv. {index + 1}    ·    {total}마리    ·    {directions}방향");
        }

        EditorGUI.PropertyField(position, property, label, true);
    }
}
