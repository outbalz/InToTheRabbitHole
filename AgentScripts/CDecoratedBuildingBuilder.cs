using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class CDecoratedBuildingBuilder
{
    private const string Kenney = "Assets/Model/kenney/";
    private static string Town(string name) => Kenney + "kenney_fantasy-town-kit_2.0/FBX format/" + name + ".fbx";
    private static string Camp(string name) => Kenney + "Props/kenney_survival-kit/FBX format/" + name + ".fbx";
    private static string Space(string name) => Kenney + "Props/kenney_space-kit/FBX format/" + name + ".fbx";
    private static string Furniture(string name) => Kenney + "Props/kenney_furniture-kit/FBX format/" + name + ".fbx";
    private static string Food(string name) => Kenney + "Props/kenney_food-kit/FBX format/" + name + ".fbx";
    private static string Suburban(string name) => Kenney + "kenney_city-kit-suburban_20/FBX format/" + name + ".fbx";
    private static string Garden(string name) => "Assets/Model/Extra/StylizedGardenProps/" + name + "_01.fbx";
    private static string Kitchen(string name) => "Assets/Model/KayKit/Props/KayKit_Restaurant_Bits_1.0/" + name + ".fbx";

    // Entries are unlocked in order. The marker and supplies identify each resident group.
    private static readonly Dictionary<string, string[]> Themes = new Dictionary<string, string[]>
    {
        {"RifleHouse", new[]{Town("stall-green"), Camp("signpost-single"), Kitchen("crate_carrots"), Camp("bedroll-packed"), Garden("Birdhouse"), Town("stall-green")}},
        {"ShotgunHouse", new[]{Town("stall-red"), Town("cart"), Food("pumpkin"), Camp("barrel-open"), Kitchen("crate_tomatoes"), Town("stall-red")}},
        {"MachineGunHouse", new[]{Space("machine_generatorLarge"), Space("barrels_rail"), Camp("workbench-anvil"), Space("machine_wireless"), Camp("box-large"), Space("machine_generator")}},
        {"Clinic", new[]{Camp("tent-canvas"), Camp("bedroll-frame"), Garden("Flower_Pot"), Camp("bottle-large"), Camp("bedroll-packed"), Garden("Bench_Garden")}},
        {"Lap", new[]{Space("satelliteDish_large"), Space("machine_wireless"), Camp("workbench"), Space("machine_barrel"), Camp("bottle-large"), Space("satelliteDish_detailed")}},
        {"BossHall", new[]{Camp("signpost"), Town("cart-high"), Camp("chest"), Space("machine_wireless"), Town("lantern"), Garden("Bench_Garden")}}
    };

    private static string[] Recipe(string family, string[] theme) => new[]{
        theme[0], theme[1], Furniture("lampWall"), theme[2], Town("stall-stool"),
        Suburban("planter"), theme[3], Food("pot-stew-lid"), Camp("bucket"), Food("pumpkin"),
        Town(family == "RifleHouse" || family == "Lap" ? "banner-green" : "banner-red"), theme[4], Kitchen("crate_onions"), Suburban("planter"), Furniture("plantSmall1"),
        theme[5], Kitchen("crate_lettuce"), Furniture("lampWall"), Camp("resource-wood"), Garden("Gnome")
    };

    // x and z express the ground position in units of the shell footprint. w is relative prop size.
    private static readonly Vector3[] Sites = {
        new Vector3(-.32f,-.62f,.33f), new Vector3(.32f,-.61f,.28f), new Vector3(-.60f,-.39f,.16f),
        new Vector3(.30f,.62f,.29f), new Vector3(.60f,-.38f,.16f), new Vector3(-.60f,-.20f,.15f),
        new Vector3(-.32f,.62f,.27f), new Vector3(.60f,-.18f,.15f), new Vector3(-.60f,0,.14f),
        new Vector3(.60f,0,.16f), new Vector3(-.09f,-.62f,.14f), new Vector3(.60f,.18f,.15f),
        new Vector3(.10f,-.61f,.14f), new Vector3(-.60f,.18f,.15f), new Vector3(.60f,.38f,.16f),
        new Vector3(0,.65f,.23f), new Vector3(-.60f,.37f,.16f), new Vector3(.50f,.58f,.14f),
        new Vector3(-.52f,.58f,.16f), new Vector3(.50f,-.57f,.13f)
    };

    private static Bounds VisualBounds(Transform item)
    {
        Renderer[] parts = item.GetComponentsInChildren<Renderer>();
        Bounds bounds = parts[0].bounds;

        foreach (Renderer part in parts)
        {
            bounds.Encapsulate(part.bounds);
        }

        return bounds;
    }

    private static GameObject Model(string path, Transform parent)
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);

        if (!asset)
        {
            throw new FileNotFoundException(path);
        }

        return (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
    }

    private static bool IsFacade(int index) => index == 2 || index == 5 || index == 10 || index == 13 || index == 17;

    private static void Mount(Transform prop, Transform body, Bounds shell, int index)
    {
        bool windowBox = index == 5 || index == 13;
        bool side = index == 10 || index == 17;
        prop.localRotation = Quaternion.Euler(0, side ? -90 : 0, 0);
        Bounds bounds = VisualBounds(prop);
        float diameter = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
        float size = index == 10 ? .35f : windowBox ? .26f : .18f;
        float fit = shell.size.x * size / diameter;
        float x = shell.center.x + shell.size.x * (index == 5 ? -.25f : index == 13 ? .25f : -.38f);
        float height = shell.min.y + (windowBox
            ? shell.size.y > 1.1f ? .43f : .12f
            : Mathf.Clamp(shell.size.y * (index == 10 ? .46f : .37f), .31f, 1.75f));
        float z = shell.center.z - shell.size.z * (index == 17 ? .29f : .12f);

        // Select the wall at the mounting point to account for roof overhangs.
        Renderer face = body.GetComponentsInChildren<Renderer>()
            .Where(part => !part.name.Contains("roof") && (part.name.Contains("wall") || part.name.StartsWith("building-")))
            .Where(part => part.bounds.min.y <= height + .02f && part.bounds.max.y >= height - .02f)
            .Where(part => side ? part.bounds.min.z <= z && part.bounds.max.z >= z : part.bounds.min.x <= x && part.bounds.max.x >= x)
            .OrderBy(part => side ? -part.bounds.max.x : part.bounds.min.z)
            .FirstOrDefault();
        Bounds surface = face ? face.bounds : shell;
        Vector3 contact = side ? new Vector3(surface.max.x - .009f, height, z) : new Vector3(x, height, surface.min.z + .009f);
        Vector3 anchor = side ? new Vector3(bounds.min.x, bounds.min.y, bounds.center.z) : new Vector3(bounds.center.x, bounds.min.y, bounds.max.z);
        prop.localScale *= fit;
        prop.localPosition = contact - anchor * fit;
    }

    private static void Make(Transform root, string family, int level, string[] props, string folder)
    {
        string shell = family.EndsWith("House") ? "house" : family;
        int milestone = CDecoratedVillagePreview.Milestone(level);
        Transform body = Model("Assets/Prefab/Building/" + shell + "_L" + milestone + ".prefab", root).transform;
        body.localPosition = Vector3.zero;
        PrefabUtility.RecordPrefabInstancePropertyModifications(body);
        Bounds building = VisualBounds(body);
        Transform yard = new GameObject("Decorations").transform;
        yard.SetParent(root, false);

        for (int index = 0; index < level; index++)
        {
            Vector3 site = Sites[index];
            Transform prop = Model(props[index], yard).transform;
            prop.localPosition = Vector3.zero;

            if (IsFacade(index))
            {
                Mount(prop, body, building, index);
                PrefabUtility.RecordPrefabInstancePropertyModifications(prop);
                continue;
            }

            prop.localRotation = Quaternion.Euler(0, Mathf.Abs(site.x) > .55f ? 90 : 0, 0);
            Bounds bounds = VisualBounds(prop);
            float diameter = Mathf.Max(bounds.size.x, bounds.size.z, bounds.size.y);
            float fit = building.size.x * site.z / diameter;
            Vector3 anchor = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            Vector3 destination = new Vector3(building.center.x + site.x * building.size.x, building.min.y, building.center.z + site.y * building.size.z);

            if (index == 15 && shell == "house")
            {
                Bounds rooftop = body.GetComponentsInChildren<Renderer>().OrderByDescending(part => part.bounds.max.y).First().bounds;
                destination = new Vector3(rooftop.center.x, rooftop.max.y - .035f, rooftop.center.z);
                fit = building.size.x * .44f / diameter;
            }

            prop.localScale *= fit;
            prop.localPosition = destination - anchor * fit;
            PrefabUtility.RecordPrefabInstancePropertyModifications(prop);
        }

        if (!PrefabUtility.SaveAsPrefabAsset(root.gameObject, folder + "/" + root.name + ".prefab"))
        {
            throw new IOException(root.name);
        }
    }

    public static string Build()
    {
        string destination = CDecoratedVillagePreview.ScenePath;

        foreach (string family in Themes.Keys)
        {
            Directory.CreateDirectory(CDecoratedVillagePreview.PrefabFolder + "/" + family);
        }

        AssetDatabase.Refresh();
        Scene old = SceneManager.GetActiveScene();
        Scene work = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(work);

        try
        {
            foreach (KeyValuePair<string, string[]> theme in Themes)
            {
                string folder = CDecoratedVillagePreview.PrefabFolder + "/" + theme.Key;
                string[] recipe = Recipe(theme.Key, theme.Value);

                for (int level = 1; level <= 20; level++)
                {
                    GameObject root = new GameObject(theme.Key + "_L" + level.ToString("00"));
                    Make(root.transform, theme.Key, level, recipe, folder);
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }
        }
        finally
        {
            SceneManager.SetActiveScene(old);
            EditorSceneManager.CloseScene(work, true);
        }

        if (File.Exists(destination))
        {
            return destination;
        }

        if (!AssetDatabase.CopyAsset("Assets/Scenes/AutumnRabbitVillageCustom.unity", destination))
        {
            throw new IOException(destination);
        }

        Scene scene = EditorSceneManager.OpenScene(destination, OpenSceneMode.Additive);

        try
        {
            CDecoratedVillagePreview.Apply(scene, 12);

            if (!EditorSceneManager.SaveScene(scene))
            {
                throw new IOException(destination);
            }
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
        }

        return destination;
    }
}
