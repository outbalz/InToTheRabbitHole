using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class CCustomVillageBuilder
{
    private const string LayoutPath = "Assets/Scenes/AutumnRabbitVillagePacks.unity";
    private const string ScenePath = "Assets/Scenes/AutumnRabbitVillageCustom.unity";
    private const string BuildingFolder = "Assets/Prefab/Building/";

    public static string Build()
    {
        if (File.Exists(ScenePath) || !AssetDatabase.CopyAsset(LayoutPath, ScenePath))
        {
            throw new IOException("Could not create " + ScenePath);
        }

        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        HashSet<string> usedPrefabs = new HashSet<string>();
        List<int> stageCounts = new List<int>();

        try
        {
            Transform milestones = scene.GetRootGameObjects().Single(root => root.name == "Village milestones").transform;

            foreach (Transform level in milestones)
            {
                int stage = int.Parse(level.name.Substring("Level ".Length));
                int count = 0;

                foreach (Transform district in level)
                {
                    Transform[] slots = district.Cast<Transform>().ToArray();

                    foreach (Transform slot in slots)
                    {
                        string role = slot.name.Split('_')[0];
                        string family = role switch
                        {
                            "Hall" => "BossHall",
                            "Lab" => "Lap",
                            "Clinic" => "Clinic",
                            "HomeClay" or "HomeSlate" => "house",
                            _ => throw new InvalidOperationException(slot.name)
                        };
                        string path = BuildingFolder + family + "_L" + stage + ".prefab";
                        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);

                        if (!prefab)
                        {
                            throw new FileNotFoundException(path);
                        }

                        Place(prefab, slot, family == "BossHall" ? 2.67f : 2.15f);
                        usedPrefabs.Add(path);
                        count++;
                        UnityEngine.Object.DestroyImmediate(slot.gameObject);
                    }
                }

                stageCounts.Add(count);
                level.gameObject.SetActive(stage == 12);
            }

            if (usedPrefabs.Count != 24 || !EditorSceneManager.SaveScene(scene))
            {
                throw new InvalidOperationException("Could not save all 24 building prefabs in " + ScenePath);
            }
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
        }

        string[] dependencies = AssetDatabase.GetDependencies(ScenePath, true);

        if (dependencies.Any(path => path.StartsWith("Assets/Prefab/AutumnVillage/") || path.StartsWith("Assets/Prefab/PackVillage/") || path.StartsWith(BuildingFolder + "OLD/")))
        {
            throw new InvalidOperationException("Unexpected dependency in " + ScenePath);
        }

        return usedPrefabs.Count + " source prefabs, instances per stage: " + string.Join(", ", stageCounts);
    }

    private static void Place(GameObject prefab, Transform slot, float footprint)
    {
        // These prefabs were saved with showcase positions and a 0.5 root scale.
        Transform building = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, slot.parent)).transform;
        building.localPosition = Vector3.zero;
        building.localRotation = Quaternion.identity;
        Renderer[] renderers = building.GetComponentsInChildren<Renderer>();
        Bounds bounds = renderers[0].bounds;

        foreach (Renderer renderer in renderers)
        {
            bounds.Encapsulate(renderer.bounds);
        }

        Vector3 bottomCenter = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        Vector3 offset = slot.parent.InverseTransformPoint(bottomCenter);
        float fit = footprint / Mathf.Max(bounds.size.x, bounds.size.z);
        building.localScale *= fit;
        building.localRotation = slot.localRotation;
        building.localPosition = new Vector3(slot.localPosition.x, .07f, slot.localPosition.z) - building.localRotation * (offset * fit);
        building.SetSiblingIndex(slot.GetSiblingIndex());
        PrefabUtility.RecordPrefabInstancePropertyModifications(building);
    }
}
