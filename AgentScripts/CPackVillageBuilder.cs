using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public static class CPackVillageBuilder
{
    private const string ScenePath = "Assets/Scenes/AutumnRabbitVillagePacks.unity";
    private const string Folder = "Assets/Prefab/PackVillage";
    private const string ModelRoot = "Assets/Model/kenney/";
    private const string Town = "kenney_city-kit-suburban_20";
    private const string Modular = "kenney_modular-buildings";
    private const string Industry = "kenney_city-kit-industrial_2.0";
    private const string Fantasy = "kenney_fantasy-town-kit_2.0";
    private const string Survival = "Props/kenney_survival-kit";
    private const string Defense = "Props/kenney_tower-defense-kit";
    private const string Food = "Props/kenney_food-kit";
    private const string Factory = "Props/kenney_factory-kit_3.0";

    private static Vector3 Size(float x, float y, float z) => new Vector3(x, y, z);
    private static Vector3 Polar(float radius, float angle) => Quaternion.Euler(0, angle, 0) * Vector3.forward * radius;

    private static Transform Group(string name, Transform parent = null)
    {
        Transform child = new GameObject(name).transform;
        child.SetParent(parent, false);
        return child;
    }

    // Fit the source FBX bounds, including models with an off-centre pivot.
    private static void Model(Transform parent, string pack, string name, Vector3 point, Vector3 size, float yaw = 0)
    {
        string path = ModelRoot + pack + "/FBX format/" + name + ".fbx";
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);

        if (!asset)
        {
            throw new FileNotFoundException(path);
        }

        GameObject item = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        Transform t = item.transform;
        t.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        t.localScale = Vector3.one;
        Renderer[] parts = item.GetComponentsInChildren<Renderer>();
        Bounds bounds = parts[0].bounds;

        foreach (Renderer part in parts)
        {
            bounds.Encapsulate(part.bounds);
        }

        Vector3 scale = Size(size.x / bounds.size.x, bounds.size.y > .001f ? size.y / bounds.size.y : 1, size.z / bounds.size.z);
        Quaternion rotation = Quaternion.Euler(0, yaw, 0);
        Vector3 anchor = Size(bounds.center.x, bounds.min.y, bounds.center.z);
        t.SetParent(parent, false);
        t.localScale = scale;
        t.localRotation = rotation;
        t.localPosition = point - rotation * Vector3.Scale(anchor, scale);
        PrefabUtility.RecordPrefabInstancePropertyModifications(t);
    }

    private static GameObject Assemble(string key, int stage, int district)
    {
        Transform root = Group(key);
        bool hall = key.StartsWith("Hall_");
        bool clinic = key.StartsWith("Clinic_");
        bool lab = key.StartsWith("Lab_");
        bool clay = key.StartsWith("HomeClay_");
        string suffix = new[]{"a","b","c","d"}[district];
        float height = 0;
        float width = hall ? 2.65f : 2.08f;
        int stacks = (hall ? new[]{0,1,3,5,8,11} : new[]{0,0,1,2,3,4})[stage];

        for (int i = 0; i < stacks; i++)
        {
            float block = hall ? .83f : .74f;
            Model(root, Modular, i == 0 ? "building-window-door-window" : "building-windows-sills-round", Vector3.up * height, Size(width, block, width));

            for (int side = 0; side < 4; side++)
            {
                float angle = 90 * side;
                Model(root, Modular, "window-white-wide", Polar(width * .50f, angle) + Vector3.up * (height + .18f), Size(width * .63f, block * .57f, .09f), angle);
            }

            height += block;
            width *= .994f;
        }

        float crownHeight = hall ? (stage == 0 ? 1.55f : 2.62f) : 1.45f;

        if (hall)
        {
            Model(root, Modular, "building-sample-tower-" + suffix, Vector3.up * height, Size(width, crownHeight, width));
            Model(root, Fantasy, district % 2 == 0 ? "banner-red" : "banner-green",
                Size(0, height + crownHeight * .56f, -width * .50f), Size(.53f,.76f,.08f));
        }
        else if (lab || clinic)
        {
            Model(root, Industry, lab ? "building-d" : "building-b", Vector3.up * height, Size(width,crownHeight,1.96f));
            Model(root, lab ? Industry : Factory, lab ? "solar-panel-landscape-group" : "indicator-special-cross",
                Size(0,height+crownHeight-.04f,0), lab ? Size(1.46f,.46f,1.08f) : Size(.84f,.20f,.84f));
        }
        else
        {
            Model(root, Town, clay ? "building-type-a" : "building-type-k", Vector3.up * height, Size(width,crownHeight,1.96f));
            Model(root, Town, "planter", Size(.62f,0,-1.02f), Size(.58f,.32f,.32f));
        }

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root.gameObject, Folder + "/" + key + ".prefab");
        UnityEngine.Object.DestroyImmediate(root.gameObject);
        return prefab;
    }

    private static void Layout(Transform reference, Transform parent)
    {
        Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();

        foreach (Transform level in reference)
        {
            Transform copy = Group(level.name, parent);

            foreach (Transform district in level)
            {
                Transform block = Group(district.name, copy);

                foreach (Transform house in district)
                {
                    string key = PrefabUtility.GetCorrespondingObjectFromSource(house.gameObject).name;

                    if (!prefabs.TryGetValue(key, out GameObject prefab))
                    {
                        prefab = Assemble(key, level.GetSiblingIndex(), district.GetSiblingIndex());
                        prefabs.Add(key, prefab);
                    }

                    Transform instance = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, block)).transform;
                    instance.localPosition = house.localPosition;
                    instance.localRotation = house.localRotation;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
                }
            }

            copy.gameObject.SetActive(level.name == "Level 12");
        }
    }

    private static void Grounds(Transform parent)
    {
        Model(parent, Defense, "tile-dirt", Vector3.down * .15f, Size(128,.15f,128));
        Model(parent, "kenney_nature-kit", "path_stoneCircle", Vector3.zero, Size(16.9f,.12f,16.9f));
        Model(parent, Fantasy, "fountain-round", Vector3.up * .12f, Size(4.6f,.33f,4.6f));
        Model(parent, Food, "carrot", Vector3.up * .37f, Size(3.0f,5.15f,3.0f));

        foreach (float radius in new[]{8.5f,12.65f,16.64f,20.72f})
        {
            int segments = Mathf.CeilToInt(radius * 3.1f);

            for (int i = 0; i < segments; i++)
            {
                float angle = i * 360f / segments;
                Model(parent,Town,"path-long",Polar(radius,angle),Size(radius * 2 * Mathf.PI / segments + .06f,.066f,.78f),angle);
            }
        }

        for (int q = 0; q < 4; q++)
        {
            float angle = q * 90;
            Model(parent,Town,"driveway-long",Polar(28.6f,angle)+Vector3.up*.068f,Size(2.7f,.055f,40.4f),angle);
            Model(parent,Fantasy,"stall-bench",Polar(4.3f,angle+45)+Vector3.up*.12f,Size(1.2f,.55f,.5f),angle+45);

            for (int i = 0; i < 2; i++)
            {
                float lamp = angle + 22.5f + 45*i;
                Model(parent,"Props/kenney_graveyard-kit_5.0","lightpost-single",Polar(6.8f,lamp)+Vector3.up*.12f,Size(.36f,1.6f,.36f),lamp);
            }

            for (int i = 0; i < 11; i++)
            {
                float a = angle + 7.5f + i * 7.5f;
                Model(parent,Town,"fence",Polar(21.65f,a),Size(2.85f,.62f,.23f),a);
            }

            for (int i = 0; i < 8; i++)
            {
                float a = angle + i * 11.25f;
                Model(parent,"kenney_nature-kit","plant_bush",Polar(2.03f,a)+Vector3.up*.39f,Size(.58f,.33f,.49f),a);
                Model(parent,"kenney_nature-kit","flower_yellowA",Polar(2.14f,a+3)+Vector3.up*.40f,Size(.24f,.39f,.24f),a);
            }
        }

        System.Random rng = new System.Random(336);

        for (int i = 0; i < 158; i++)
        {
            float a = (float)rng.NextDouble()*360;
            float r = 23.3f + (float)rng.NextDouble()*18;
            Vector3 point = Polar(r,a);

            if (Mathf.Min(Mathf.Abs(point.x),Mathf.Abs(point.z)) < 2.6f)
            {
                continue;
            }

            float h = 2 + (float)rng.NextDouble()*1.9f;

            if (i % 4 == 0)
            {
                Model(parent,"kenney_nature-kit","tree_oak",point,Size(h*.73f,h,h*.76f),a);
                Model(parent,"kenney_nature-kit","rock_smallA",point+Vector3.right,Size(1.2f,.72f,.96f),a);
            }
            else
            {
                Model(parent,Survival,i%3==0?"tree-autumn-tall":"tree-autumn",point,Size(h*.66f,h,h*.62f),a);
            }
        }
    }

    public static string Build()
    {
        Directory.CreateDirectory(Folder);
        AssetDatabase.Refresh();
        Scene old = SceneManager.GetActiveScene();
        Scene reference = EditorSceneManager.OpenPreviewScene("Assets/Scenes/AutumnRabbitVillage.unity");
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);

        try
        {
            GameObject[] roots = reference.GetRootGameObjects();
            Layout(roots.Single(o=>o.name=="Village milestones").transform,Group("Village milestones"));
            Grounds(Group("Pack scenery"));
            Camera source = roots.First(o=>o.GetComponent<Camera>()).GetComponent<Camera>();
            Camera camera = Group("Village overview").gameObject.AddComponent<Camera>();
            camera.CopyFrom(source);
            camera.transform.SetPositionAndRotation(source.transform.position,source.transform.rotation);
            camera.tag = "MainCamera";
            camera.gameObject.AddComponent<AudioListener>();
            camera.GetUniversalAdditionalCameraData().antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            Light sun = Group("Harvest afternoon sun").gameObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1,.95f,.86f);
            sun.intensity = 1.13f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(43,-38,0);
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.66f,.73f,.82f);
            RenderSettings.ambientEquatorColor = new Color(.56f,.53f,.44f);
            RenderSettings.ambientGroundColor = new Color(.36f,.32f,.27f);

            if (!EditorSceneManager.SaveScene(scene,ScenePath))
            {
                throw new IOException(ScenePath);
            }
        }
        finally
        {
            SceneManager.SetActiveScene(old);
            EditorSceneManager.CloseScene(scene,true);
            EditorSceneManager.ClosePreviewScene(reference);
        }

        return ScenePath;
    }
}
