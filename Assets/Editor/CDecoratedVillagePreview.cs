using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class CDecoratedVillagePreview : EditorWindow
{
    public const string ScenePath = "Assets/Scenes/AutumnRabbitVillageDecorated.unity";
    public const string PrefabFolder = "Assets/Prefab/DecoratedBuildings";
    private const string TemplatePath = "Assets/Scenes/AutumnRabbitVillageCustom.unity";
    private int selectedLevel = 12;

    [MenuItem("Tools/Autumn Village/Decorated village (levels 1-20)")]
    private static void Open()
    {
        CDecoratedVillagePreview window = GetWindow<CDecoratedVillagePreview>("장식 성장");
        window.Show();
    }

    private void OnGUI()
    {
        selectedLevel = EditorGUILayout.IntSlider("건물 레벨", selectedLevel, 1, 20);

        if (GUILayout.Button("마을에서 보기"))
        {
            Scene scene = SceneManager.GetActiveScene();

            if (scene.path != ScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                {
                    return;
                }

                scene = EditorSceneManager.OpenScene(ScenePath);
            }

            Apply(scene, selectedLevel);
        }
    }

    public static int Milestone(int level) => level < 4 ? 1 : level / 4 * 4;

    public static void Apply(Scene scene, int level)
    {
        Transform old = scene.GetRootGameObjects().FirstOrDefault(root => root.name.StartsWith("Village level ") || root.name == "Village milestones")?.transform;
        Scene template = EditorSceneManager.OpenPreviewScene(TemplatePath);
        GameObject next = new GameObject("Village level " + level.ToString("00"));
        SceneManager.MoveGameObjectToScene(next, scene);

        try
        {
            Transform layouts = template.GetRootGameObjects().Single(root => root.name == "Village milestones").transform;
            Transform layout = layouts.Find("Level " + Milestone(level).ToString("00"));

            foreach (Transform district in layout)
            {
                Transform block = new GameObject(district.name).transform;
                block.SetParent(next.transform, false);
                int houses = district.GetSiblingIndex();

                foreach (Transform slot in district)
                {
                    GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(slot.gameObject);
                    string family = source.name.Split('_')[0];

                    if (family == "house")
                    {
                        family = new[] { "RifleHouse", "ShotgunHouse", "MachineGunHouse" }[houses++ % 3];
                    }

                    string path = PrefabFolder + "/" + family + "/" + family + "_L" + level.ToString("00") + ".prefab";
                    GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);

                    if (!asset)
                    {
                        throw new FileNotFoundException(path);
                    }

                    Transform building = ((GameObject)PrefabUtility.InstantiatePrefab(asset, block)).transform;
                    building.localRotation = slot.localRotation;
                    building.localScale = slot.localScale / source.transform.localScale.x;
                    building.localPosition = slot.localPosition;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(building);
                }
            }

            CVillageRoadsideLayout.Apply(next.transform);
        }
        catch
        {
            DestroyImmediate(next);
            throw;
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(template);
        }

        Undo.RegisterCreatedObjectUndo(next, "Change village level");

        if (old)
        {
            Undo.DestroyObjectImmediate(old.gameObject);
        }

        EditorSceneManager.MarkSceneDirty(scene);
    }
}
