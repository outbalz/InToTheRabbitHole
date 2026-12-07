using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class COuterMapBuilder
{
    private const string Template = "Assets/Scenes/AutumnRabbitVillageDecorated.unity";
    private const string Output = "Assets/Scenes/OuterMapShowcase/";
    private const string GroundModel = Kenney + Nature + "/FBX format/ground_grass.fbx";
    private const string Kenney = "Assets/Model/kenney/";
    private const string Nature = "kenney_nature-kit";
    private const string Survival = "Props/kenney_survival-kit";
    private const string MegaKit = "Assets/Model/Extra/Stylized Nature MegaKit/FBX (Unity)/";
    private const string CliffFile = "Assets/Model/Extra/SimplePolygon_ModularCliffs/SimplePolygon_ModularCliffs.fbx";
    private static readonly string[] Names = {"04_MainRoadsAndTrails","06_RatBurrowBanks","09_HillsAndCuts","12_ForestClearing"};
    private static readonly Dictionary<string, GameObject> Models = new Dictionary<string, GameObject>();
    private static Material meadow;
    private static Material avenue;
    private static Material earth;
    private static Material plaza;
    private static Material opening;
    private static Material bank;

    private static Vector3 Ground(float x, float z) => new Vector3(x, 0, z);
    private static Vector3 Size(float x, float y, float z) => new Vector3(x, y, z);
    private static string Pack(string pack, string model) => Kenney + pack + "/FBX format/" + model + ".fbx";

    private static Transform Group(string name, Transform parent = null)
    {
        Transform child = new GameObject(name).transform;
        child.SetParent(parent, false);
        return child;
    }

    private static GameObject Asset(string path)
    {
        if (!Models.TryGetValue(path, out GameObject model))
        {
            model = AssetDatabase.LoadAssetAtPath<GameObject>(path);

            if (!model)
            {
                throw new FileNotFoundException(path);
            }

            Models.Add(path, model);
        }

        return model;
    }

    private static Transform Place(Transform parent, string path, Vector3 point, Vector3 size, float yaw = 0)
    {
        Transform model = ((GameObject)PrefabUtility.InstantiatePrefab(Asset(path), parent)).transform;
        model.localPosition = Vector3.zero;
        model.localRotation = Quaternion.identity;
        model.localScale = Vector3.one;
        Renderer[] parts = model.GetComponentsInChildren<Renderer>();
        Bounds bounds = parts[0].bounds;

        foreach (Renderer part in parts)
        {
            bounds.Encapsulate(part.bounds);
        }

        Fit(model, bounds, point, size, yaw);
        PrefabUtility.RecordPrefabInstancePropertyModifications(model);
        return model;
    }

    private static Material Surface(string name, Color color)
    {
        string path = Output + name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);

        if (!material)
        {
            Material source = Asset(GroundModel).GetComponentInChildren<MeshRenderer>().sharedMaterial;
            material = new Material(source) { name = name };
            AssetDatabase.CreateAsset(material,path);
        }

        material.SetColor("_BaseColor",color);
        material.SetFloat("_Smoothness",0);
        EditorUtility.SetDirty(material);
        return material;
    }

    private static void Paint(Transform model, Material material)
    {
        foreach (Renderer part in model.GetComponentsInChildren<Renderer>())
        {
            part.sharedMaterials = part.sharedMaterials.Select(source => material).ToArray();
            PrefabUtility.RecordPrefabInstancePropertyModifications(part);
        }
    }

    private static void Fit(Transform model, Bounds bounds, Vector3 point, Vector3 size, float yaw)
    {
        Vector3 scale = Size(size.x / bounds.size.x, bounds.size.y > .001f ? size.y / bounds.size.y : 1, size.z / bounds.size.z);
        model.localScale = scale;
        model.localRotation = Quaternion.Euler(0, yaw, 0);
        Vector3 bottom = Size(bounds.center.x, bounds.min.y, bounds.center.z);
        model.localPosition = point - model.localRotation * Vector3.Scale(bottom, scale);
    }

    private static void Cliff(Transform parent, string piece, Vector3 point, Vector3 size, float yaw)
    {
        MeshFilter source = Asset(CliffFile).GetComponentsInChildren<MeshFilter>().Single(p => p.name == piece);
        Transform cliff = Group("Cliff " + piece, parent);
        cliff.gameObject.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
        MeshRenderer renderer = cliff.gameObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = source.GetComponent<MeshRenderer>().sharedMaterials;
        Fit(cliff, source.sharedMesh.bounds, point, size, yaw);
    }

    private static void Burrow(Transform landmarks, Vector3 site, float yaw)
    {
        Quaternion facing = Quaternion.Euler(0,yaw,0);
        Vector3 front = facing * Vector3.forward;
        Vector3 side = facing * Vector3.right;
        Transform shell = Place(landmarks,Pack(Nature,"cliff_blockCave_rock"),site,Size(5.4f,2.42f,4.2f),yaw);
        Paint(shell,bank);
        Transform mouth = Group("Burrow opening",landmarks);
        Paint(Place(mouth,Pack("Props/kenney_food-kit","plate"),Vector3.zero,Size(2.42f,.05f,1.57f)),opening);
        mouth.localRotation = facing * Quaternion.Euler(90,0,0);
        mouth.localPosition = site + front*2.105f + Vector3.up*.78f;

        for (int i = -1; i <= 1; i++)
        {
            Vector3 point = site + side*i*1.75f - front*.95f;
            Place(landmarks,MegaKit+"Rock_Medium_2.fbx",point,Size(2.8f,2.65f+i*.18f,3.2f),yaw+i*35);
        }

        Place(landmarks,MegaKit+"DeadTree_2.fbx",site - side*2.1f - front*.62f,Size(1.9f,2.25f,1.6f),yaw);
        Place(landmarks,MegaKit+"Bush_Common.fbx",site + side*1.85f + front*1.55f,Size(1.5f,1.1f,1.25f),yaw);
    }

    private static float Range(System.Random rng, float min, float max) => Mathf.Lerp(min, max, (float)rng.NextDouble());

    private static void Trail(Transform parent, Vector3[] nodes, float width)
    {
        Material surface = width > 2 ? avenue : earth;

        for (int span = 0; span < nodes.Length - 1; span++)
        {
            Vector3 a = nodes[span];
            Vector3 b = nodes[span + 1];
            float distance = Vector3.Distance(a, b);
            float yaw = Mathf.Atan2(b.x - a.x, b.z - a.z) * Mathf.Rad2Deg;
            Vector3 point = (a + b) * .5f;
            point.y = width > 2 ? .078f : .014f + .002f * (span % 2);
            Paint(Place(parent,GroundModel,point,Size(width,.01f,distance + (width > 2 ? 0 : .7f)),yaw),surface);
        }
    }

    private static float DistanceToTrail(Vector3 point, Vector3[] nodes)
    {
        float nearest = float.PositiveInfinity;

        for (int i = 0; i < nodes.Length - 1; i++)
        {
            Vector3 edge = nodes[i+1] - nodes[i];
            float t = Mathf.Clamp01(Vector3.Dot(point - nodes[i], edge) / edge.sqrMagnitude);
            nearest = Mathf.Min(nearest, Vector3.Distance(point, nodes[i] + edge*t));
        }

        return nearest;
    }

    private static void Plant(Transform parent, Vector3 point, System.Random rng, bool low)
    {
        if (low)
        {
            string item = rng.Next(3) == 0 ? "Rock_Medium_2" : "Bush_Common";
            float width = Range(rng,.6f,1.55f);
            Place(parent, MegaKit + item + ".fbx", point, Size(width,width*.60f,width*.8f), Range(rng,0,360));
            return;
        }

        float h = Range(rng,3.6f,6.1f);
        int kind = rng.Next(5);
        string path = kind switch
        {
            0 => MegaKit + "CommonTree_2_LOD0.fbx",
            1 => MegaKit + "TwistedTree_2.fbx",
            2 => MegaKit + "CommonTree_4.fbx",
            3 => MegaKit + "TwistedTree_3.fbx",
            _ => MegaKit + "CommonTree_5.fbx"
        };
        Place(parent, path, point, Size(h*.67f,h,h*.67f), Range(rng,0,360));
    }

    private static Vector3[] Rotate(Vector3[] path, int quarter)
    {
        Quaternion turn = Quaternion.Euler(0, 90 * quarter, 0);
        return path.Select(point => turn * point).ToArray();
    }

    private static void Populate(Transform exterior, int variant)
    {
        Transform routes = Group("Approach routes", exterior);
        Transform landmarks = Group("Landmarks", exterior);
        Transform plantings = Group("Forest and ground cover", exterior);
        List<Vector3[]> paths = new List<Vector3[]>();
        List<Vector3> clear = new List<Vector3>();
        Vector3[] shortcut = {Ground(0,24), Ground(6,24), Ground(13,25), Ground(19,29), Ground(23,35), Ground(31,39), Ground(38,42)};
        Vector3[] burrowApproach = {Ground(0,24), Ground(-5,24.5f), Ground(-10,26), Ground(-14,28)};

        for (int q = 0; q < 4; q++)
        {
            Quaternion turn = Quaternion.Euler(0,90*q,0);
            Transform spawn = Group("Approach " + (q + 1), routes);
            spawn.localPosition = turn * Ground(0,47);
            Vector3[] road = Rotate(new[]{Ground(0,8.7f),Ground(0,57)}, q);
            Trail(routes, road, 3.1f);

            if (variant == 0)
            {
                Vector3[] trail = Rotate(shortcut,q);
                Trail(routes,trail,1.60f);
                paths.Add(trail);
                Vector3 fence = trail[3] + turn * Ground(1,-1.4f);
                Place(landmarks, Pack(Survival,"fence"), fence, Size(3.2f,.78f,.45f),45+q*90);
            }

            if (variant == 1)
            {
                Vector3 site = turn * Ground(-15.2f,30.4f);
                Vector3 approach = turn * burrowApproach[burrowApproach.Length - 1] - site;
                float yaw = Mathf.Atan2(approach.x,approach.z)*Mathf.Rad2Deg;
                Vector3[] trail = Rotate(burrowApproach,q);
                Trail(routes,trail,1.55f);
                paths.Add(trail);
                clear.Add(site);
                Burrow(landmarks,site,yaw);
                Group("Burrow emergence " + (q + 1),routes).localPosition = trail[trail.Length - 1];
            }
        }

        if (variant == 2)
        {
            foreach (int side in new[]{-1,1})
            {
                Cliff(landmarks,"Plane.038",Ground(side*9,29),Size(12,3.9f,8), side*12);
                Cliff(landmarks,"Plane.023",Ground(side*17,35),Size(12,4.7f,9), side*23);
                Cliff(landmarks,"Plane.033",Ground(-28,side*8),Size(9,3.8f,8), side*20+75);
                Cliff(landmarks,"Plane.018",Ground(-35,side*14),Size(9,4.4f,8), side*25+55);
                clear.Add(Ground(side*9,29));
                clear.Add(Ground(side*17,35));
                clear.Add(Ground(-28,side*8));
                clear.Add(Ground(-35,side*14));
                Place(landmarks,MegaKit+"TwistedTree_4.fbx",Size(side*13,3.2f,31),Size(3.8f,5.2f,3.6f),side*22);
                Place(landmarks,MegaKit+"Rock_Medium_2.fbx",Ground(side*9,24.3f),Size(3.7f,1.4f,2.2f),side*29);
            }
        }

        System.Random rng = new System.Random(451 + variant);
        int amount = variant == 3 ? 495 : 225;
        List<Vector3> crowns = new List<Vector3>();

        for (int i = 0; i < amount; i++)
        {
            float angle = Range(rng,0,Mathf.PI*2);
            float radius = Range(rng,variant == 3 ? 33f : 26f,53f);
            Vector3 point = Ground(Mathf.Cos(angle)*radius, Mathf.Sin(angle)*radius);

            if (Mathf.Min(Mathf.Abs(point.x),Mathf.Abs(point.z)) < 3.8f ||
                paths.Any(path => DistanceToTrail(point,path) < 2.65f) ||
                clear.Any(site => Vector3.Distance(point,site) < (variant == 2 ? 6.7f : 6.0f)))
            {
                continue;
            }

            bool low = radius < 31f || (variant == 2 && point.z < -9 && radius < 43) || rng.Next(5) == 0;

            if (!low)
            {
                if (crowns.Any(crown => Vector3.Distance(crown,point) < 2.25f))
                {
                    continue;
                }

                crowns.Add(point);
            }

            Plant(plantings, point, rng, low);
        }

        if (variant == 3)
        {
            for (int i = 0; i < 20; i++)
            {
                float angle = Range(rng,0,Mathf.PI*2);
                float radius = Range(rng,23.7f,31.4f);
                Vector3 point = Ground(Mathf.Cos(angle)*radius, Mathf.Sin(angle)*radius);

                if (Mathf.Min(Mathf.Abs(point.x),Mathf.Abs(point.z)) > 4)
                {
                    Plant(plantings,point,rng,true);
                }
            }
        }
    }

    private static void SetGround(Transform scenery)
    {
        Paint(Place(scenery, GroundModel, Vector3.down * .045f, Size(160,.02f,160)),meadow);
        Paint(Place(scenery, Pack("Props/kenney_food-kit","plate"), Vector3.down * .06f, Size(16.9f,.11f,16.9f)),plaza);
    }

    public static string Build()
    {
        Directory.CreateDirectory(Output);
        AssetDatabase.Refresh();

        meadow = Surface("Dry Meadow",new Color(.56f,.54f,.30f));
        avenue = Surface("Pale Dirt Road",new Color(.80f,.67f,.49f));
        earth = Surface("Foot Trail",new Color(.60f,.43f,.27f));
        plaza = Surface("Plaza Stone",new Color(.78f,.68f,.54f));
        opening = Surface("Burrow Interior",new Color(.12f,.085f,.055f));
        bank = Surface("Earth Bank",new Color(.56f,.40f,.26f));
        AssetDatabase.SaveAssets();

        Scene original = SceneManager.GetActiveScene();

        for (int i = 0; i < Names.Length; i++)
        {
            string path = Output + Names[i] + ".unity";

            if (!File.Exists(path) && !AssetDatabase.CopyAsset(Template,path))
            {
                throw new IOException(path);
            }

            Scene scene = EditorSceneManager.OpenScene(path,OpenSceneMode.Additive);
            SceneManager.SetActiveScene(scene);

            try
            {
                CDecoratedVillagePreview.Apply(scene,8);
                GameObject[] roots = scene.GetRootGameObjects();
                Transform scenery = roots.Single(root => root.name == "Pack scenery").transform;

                foreach (GameObject previous in roots.Where(root => root.name.StartsWith("Exterior ")))
                {
                    UnityEngine.Object.DestroyImmediate(previous);
                }

                string[] replace = {"rock_smallA","driveway-long","tile-dirt","ground_grass","plate","path_stoneCircle"};

                foreach (Transform child in scenery.Cast<Transform>().Where(child => child.name.StartsWith("tree") || replace.Contains(child.name)).ToArray())
                {
                    UnityEngine.Object.DestroyImmediate(child.gameObject);
                }

                SetGround(scenery);
                Populate(Group("Exterior " + Names[i]),i);
                Camera camera = roots.Select(root => root.GetComponent<Camera>()).First(component => component);
                camera.orthographicSize = 35.5f;
                camera.transform.rotation = Quaternion.Euler(54,0,0);
                camera.transform.position = Vector3.up * .65f - camera.transform.forward * 57f;

                if (!EditorSceneManager.SaveScene(scene))
                {
                    throw new IOException(path);
                }
            }
            finally
            {
                SceneManager.SetActiveScene(original);
                EditorSceneManager.CloseScene(scene,true);
            }
        }

        return string.Join(", ", Names);
    }
}
