using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class CAutumnVillagePreview
{
    private const string Menu = "Tools/Autumn Village/";
    private const string ScenePath = "Assets/Scenes/AutumnRabbitVillage.unity";
    private const string PacksPath = "Assets/Scenes/AutumnRabbitVillagePacks.unity";
    private const string CustomPath = "Assets/Scenes/AutumnRabbitVillageCustom.unity";

    [MenuItem(Menu + "Open original scene")] private static void OpenOriginal() => Open(ScenePath);
    [MenuItem(Menu + "Open asset pack scene")] private static void OpenPacks() => Open(PacksPath);
    [MenuItem(Menu + "Open custom prefab scene")] private static void OpenCustom() => Open(CustomPath);

    private static void Open(string path)
    {
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            EditorSceneManager.OpenScene(path);
        }
    }

    [MenuItem(Menu + "Level 01")] private static void Level01() => Show("Level 01");
    [MenuItem(Menu + "Level 04")] private static void Level04() => Show("Level 04");
    [MenuItem(Menu + "Level 08")] private static void Level08() => Show("Level 08");
    [MenuItem(Menu + "Level 12")] private static void Level12() => Show("Level 12");
    [MenuItem(Menu + "Level 16")] private static void Level16() => Show("Level 16");
    [MenuItem(Menu + "Level 20")] private static void Level20() => Show("Level 20");

    private static void Show(string stage)
    {
        Scene scene = SceneManager.GetActiveScene();

        if (scene.path == CDecoratedVillagePreview.ScenePath)
        {
            CDecoratedVillagePreview.Apply(scene, int.Parse(stage.Substring("Level ".Length)));
            return;
        }

        if (scene.path != PacksPath && scene.path != ScenePath && scene.path != CustomPath)
        {
            scene = SceneManager.GetSceneByPath(ScenePath);
        }

        if (!scene.isLoaded)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            scene = EditorSceneManager.OpenScene(ScenePath);
        }

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name != "Village milestones")
            {
                continue;
            }

            foreach (Transform child in root.transform)
            {
                bool visible = child.name == stage;

                if (child.gameObject.activeSelf != visible)
                {
                    Undo.RecordObject(child.gameObject, "Preview " + stage);
                    child.gameObject.SetActive(visible);
                }
            }

            break;
        }
    }
}
