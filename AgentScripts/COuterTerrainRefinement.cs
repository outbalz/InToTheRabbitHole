using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class COuterTerrainRefinement
{
    private const string Folder = "Assets/Scenes/OuterMapShowcase/";
    private const string Chromisu = "Assets/Model/Extra/Handpainted_Grass_and_Ground_Textures/Demo/terrain_layers/";
    private const string MegaKit = "Assets/Model/Extra/Stylized Nature MegaKit/FBX (Unity)/";
    private const string TerrainName = "Handpainted Terrain";
    private const float Size = 384;
    private const float Half = Size / 2;
    private const float LegacyExteriorScale = 1.5f;
    private const float AvenueEnd = Half - 2f;
    private const int AlphaResolution = 1024;
    private const int DetailResolution = 768;
    private static readonly string[] TreeNames = {
        "CommonTree_2", "TwistedTree_2", "CommonTree_4", "TwistedTree_3", "CommonTree_5"
    };
    private static readonly string[] Scenes = {
        "04_MainRoadsAndTrails", "06_RatBurrowBanks", "09_HillsAndCuts", "12_ForestClearing"
    };

    private readonly struct SRoute
    {
        public readonly Vector2 Center;
        public readonly Vector2 Forward;
        public readonly float HalfWidth;
        private readonly float halfLength;

        public SRoute(Transform strip)
        {
            Center = new Vector2(strip.position.x, strip.position.z);
            Forward = new Vector2(strip.forward.x, strip.forward.z);
            HalfWidth = Mathf.Abs(strip.lossyScale.x) * .5f;
            halfLength = Mathf.Abs(strip.lossyScale.z) * .5f;
        }

        public float Distance(Vector2 point)
        {
            Vector2 relative = point - Center;
            float along = Mathf.Clamp(Vector2.Dot(relative, Forward), -halfLength, halfLength);
            return (relative - Forward * along).magnitude;
        }
    }

    private static T Require<T>(string path) where T : UnityEngine.Object
    {
        T asset = AssetDatabase.LoadAssetAtPath<T>(path);

        if (!asset)
        {
            throw new FileNotFoundException(path);
        }

        return asset;
    }

    private static TerrainLayer[] Layers()
    {
        string[] names = {
            "Grass_swamp_normal_up", "Grass_desatured_up", "Grass_lighted_up",
            "dirt_desatured_rocks_up", "dirt_lighted_up", "dirt_clay_up"
        };
        return names.Select(name => Require<TerrainLayer>(Chromisu + name + ".terrainlayer")).ToArray();
    }

    private static DetailPrototype Detail(string name, float width, float height)
    {
        return new DetailPrototype
        {
            prototype = Require<GameObject>(MegaKit + name + ".fbx"),
            usePrototypeMesh = true,
            useInstancing = true,
            renderMode = DetailRenderMode.VertexLit,
            minWidth = width * .55f,
            maxWidth = width,
            minHeight = height * .62f,
            maxHeight = height,
            noiseSpread = .19f,
            healthyColor = Color.white,
            dryColor = Color.white,
            density = 1,
            alignToGround = 20,
            positionJitter = .9f
        };
    }

    private static float Noise(Vector2 point, float scale, float offset)
    {
        return Mathf.PerlinNoise(point.x * scale + offset, point.y * scale + 7.8f + offset);
    }

    private static float EdgeForestWeight(Vector2 point)
    {
        float edge = Mathf.Max(Mathf.Abs(point.x), Mathf.Abs(point.y));
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.42f * Half, .90f * Half, edge));
    }

    private static float RoadWeight(Vector2 point, SRoute[] roads, float noise)
    {
        float weight = 0;

        foreach (SRoute route in roads)
        {
            float distance = route.Distance(point);
            float width = route.HalfWidth * Mathf.Lerp(.78f, 1.24f, noise);
            weight = Mathf.Max(weight, 1 - Mathf.SmoothStep(0, 1, (distance - width + .35f) / .85f));
        }

        return weight;
    }

    private static float[,] CanopyCoverage(List<Vector2> crowns, int resolution, float step, float origin)
    {
        const float radius = 3f;
        float[,] coverage = new float[resolution, resolution];

        foreach (Vector2 crown in crowns)
        {
            int minX = Mathf.Max(0, Mathf.CeilToInt((crown.x - radius - origin) / step));
            int maxX = Mathf.Min(resolution - 1, Mathf.FloorToInt((crown.x + radius - origin) / step));
            int minZ = Mathf.Max(0, Mathf.CeilToInt((crown.y - radius - origin) / step));
            int maxZ = Mathf.Min(resolution - 1, Mathf.FloorToInt((crown.y + radius - origin) / step));

            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Vector2 point = new Vector2(origin + x * step, origin + z * step);
                    float distance = (point - crown).sqrMagnitude / (radius * radius);
                    float shade = 1 - Mathf.SmoothStep(0, 1, distance);
                    coverage[z, x] = Mathf.Max(coverage[z, x], shade);
                }
            }
        }

        return coverage;
    }

    private static void Paint(TerrainData data, SRoute[] roads, List<Vector2> crowns, int variant)
    {
        float[,,] splats = new float[AlphaResolution, AlphaResolution, 6];
        float offset = 33 + variant * 11.37f;
        float step = Size / (AlphaResolution - 1);
        float[,] canopy = CanopyCoverage(crowns, AlphaResolution, step, -Half);
        SRoute[] avenues = roads.Where(road => road.HalfWidth >= 1.2f).ToArray();
        SRoute[] trails = roads.Where(road => road.HalfWidth < 1.2f).ToArray();

        for (int z = 0; z < AlphaResolution; z++)
        {
            for (int x = 0; x < AlphaResolution; x++)
            {
                Vector2 point = new Vector2(x, z) * step - Vector2.one * Half;
                float broad = Noise(point, .072f, offset);
                float edges = Noise(point, .43f, offset);
                float forest = canopy[z, x];
                float perimeter = EdgeForestWeight(point);
                float worn = Mathf.SmoothStep(0, 1, (broad - .52f) * 4.5f) *
                    (.42f + .26f * edges) * Mathf.Lerp(1f, .52f, perimeter * forest);
                float main = RoadWeight(point, avenues, edges);
                float trail = RoadWeight(point, trails, edges) * (1 - main);
                float field = 1 - main - trail;
                float grass = (1 - worn) * field;
                float shade = Mathf.Clamp01(forest * .52f + (1 - broad) * .24f + perimeter * .21f);
                float fresh = Mathf.Clamp01((edges - .33f) * .85f) * (1 - shade);
                splats[z, x, 0] = grass * (1 - shade - fresh);
                splats[z, x, 1] = grass * shade;
                splats[z, x, 2] = grass * fresh;
                splats[z, x, 3] = worn * field;
                splats[z, x, 4] = main;
                splats[z, x, 5] = trail;
            }
        }

        data.SetAlphamaps(0, 0, splats);
    }

    private static void Grow(TerrainData data, SRoute[] roads, List<Vector2> crowns, Bounds[] landmarks, int variant)
    {
        const int kinds = 4;
        int[][,] density = new int[kinds][,];

        for (int i = 0; i < kinds; i++)
        {
            density[i] = new int[DetailResolution, DetailResolution];
        }

        float step = Size / DetailResolution;
        float[,] canopy = CanopyCoverage(crowns, DetailResolution, step, -Half + step * .5f);
        System.Random random = new System.Random(804 + variant * 19);

        for (int z = 0; z < DetailResolution; z++)
        {
            for (int x = 0; x < DetailResolution; x++)
            {
                Vector2 point = new Vector2(x + .5f, z + .5f) * step - Vector2.one * Half;
                float radius = point.magnitude;

                if (radius < 22.5f || !CanPlant(point, roads, landmarks, .48f))
                {
                    continue;
                }

                float forest = canopy[z, x];
                float clumps = Noise(point, .24f, 129 + variant * 13);
                float sparse = Mathf.SmoothStep(0, 1, (radius - 23) / 17);
                float grass = Mathf.Clamp01((clumps - .27f) * 1.75f + forest * .28f);
                double roll = random.NextDouble();
                double tallGrassRoll = random.NextDouble();
                double fernRoll = random.NextDouble();
                double cloverRoll = random.NextDouble();

                if (roll < grass * .63f)
                {
                    density[0][z, x] = clumps > .72f ? 2 : 1;
                }

                if (radius > 28 && tallGrassRoll < grass * sparse * .35f)
                {
                    density[1][z, x] = 1;
                }

                if (forest > .32f && fernRoll < grass * .012f)
                {
                    density[2][z, x] = 1;
                }

                if (cloverRoll < .009f && clumps > .53f)
                {
                    density[3][z, x] = 1;
                }
            }
        }

        for (int i = 0; i < kinds; i++)
        {
            data.SetDetailLayer(0, 0, i, density[i]);
        }
    }

    private static Vector3 ExpandLegacy(Vector3 point) => new Vector3(point.x * LegacyExteriorScale, point.y, point.z * LegacyExteriorScale);

    private static bool IsTree(Transform item) => item.name.Contains("Tree") || item.name.StartsWith("tree-autumn");

    private static void ResizeVegetation(Transform item, float scale)
    {
        Renderer[] renderers = item.GetComponentsInChildren<Renderer>();
        Bounds bounds = renderers[0].bounds;

        foreach (Renderer renderer in renderers)
        {
            bounds.Encapsulate(renderer.bounds);
        }

        Vector3 basePoint = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        item.position += (1f - scale) * (basePoint - item.position);
        item.localScale *= scale;
    }

    private static void ExpandExterior(Transform exterior, Transform routes, Transform vegetation)
    {
        Transform[] strips = routes.Cast<Transform>().Where(item => item.GetComponentInChildren<MeshRenderer>(true)).ToArray();

        // Saved outer maps have four 48.3-unit avenue strips before the expansion.
        if (strips.Any(strip => Mathf.Abs(strip.localScale.z) >= 60f))
        {
            return;
        }

        foreach (Transform item in routes)
        {
            if (!item.GetComponentInChildren<MeshRenderer>(true))
            {
                item.position = ExpandLegacy(item.position);
            }
            else if (Mathf.Abs(item.localScale.x) > 2.4f)
            {
                float length = item.localScale.z;
                float addition = (Vector3.Dot(item.position, item.forward) + length / 2) * (LegacyExteriorScale - 1);
                item.position += item.forward * (addition / 2);
                item.localScale = new Vector3(item.localScale.x, item.localScale.y, length + addition);
            }
            else
            {
                item.position = ExpandLegacy(item.position);
                Vector3 scale = item.localScale;
                item.localScale = new Vector3(scale.x, scale.y, scale.z * LegacyExteriorScale);
            }

            PrefabUtility.RecordPrefabInstancePropertyModifications(item);
        }

        foreach (Transform item in exterior.Find("Landmarks"))
        {
            item.position = ExpandLegacy(item.position);

            if (IsTree(item))
            {
                ResizeVegetation(item, .55f);
            }

            PrefabUtility.RecordPrefabInstancePropertyModifications(item);
        }

        foreach (Transform item in vegetation)
        {
            item.position = ExpandLegacy(item.position);

            if (IsTree(item) || item.name.StartsWith("Bush"))
            {
                ResizeVegetation(item, IsTree(item) ? .55f : .68f);
            }

            PrefabUtility.RecordPrefabInstancePropertyModifications(item);
        }
    }

    private static void ExtendAvenues(Transform routes)
    {
        foreach (Transform item in routes)
        {
            if (item.name.StartsWith("Approach ", StringComparison.Ordinal))
            {
                Vector3 direction = Vector3.ProjectOnPlane(item.position, Vector3.up).normalized;
                item.position = direction * (Half - 12f) + Vector3.up * item.position.y;
            }
            else if (item.GetComponentInChildren<MeshRenderer>(true) && Mathf.Abs(item.localScale.x) > 2.4f)
            {
                Vector3 scale = item.localScale;
                float addition = AvenueEnd - Vector3.Dot(item.position, item.forward) - scale.z * .5f;
                item.position += item.forward * (addition * .5f);
                item.localScale = new Vector3(scale.x, scale.y, scale.z + addition);
            }

            PrefabUtility.RecordPrefabInstancePropertyModifications(item);
        }
    }

    private static bool CanPlant(Vector2 point, SRoute[] roads, Bounds[] landmarks, float clearance)
    {
        foreach (SRoute road in roads)
        {
            if (road.Distance(point) < road.HalfWidth + clearance)
            {
                return false;
            }
        }

        foreach (Bounds landmark in landmarks)
        {
            if (point.x >= landmark.min.x - clearance && point.x <= landmark.max.x + clearance &&
                point.y >= landmark.min.z - clearance && point.y <= landmark.max.z + clearance)
            {
                return false;
            }
        }

        return true;
    }

    private static GameObject GetOriginalTree(string treeName)
    {
        string name = treeName == "CommonTree_2" ? treeName + "_LOD0" : treeName;
        return Require<GameObject>(MegaKit + name + ".fbx");
    }

    private static GameObject GetTreeLodPrefab(string treeName)
    {
        string prefabPath = Folder + treeName + "_LOD.prefab";
        GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);

        if (existing)
        {
            return existing;
        }

        GameObject root = new GameObject(treeName + "_LOD");

        try
        {
            float[] screenHeights = { .08f, .035f, .003f };
            LOD[] levels = new LOD[screenHeights.Length];
            GameObject original = GetOriginalTree(treeName);
            Material[] materials = original.GetComponentInChildren<MeshRenderer>().sharedMaterials;

            for (int index = 0; index < levels.Length; index++)
            {
                string name = treeName + "_LOD" + index;
                MeshFilter source = index == 0
                    ? original.GetComponentsInChildren<MeshFilter>().Single()
                    : Require<GameObject>(MegaKit + name + ".fbx").GetComponentsInChildren<MeshFilter>()
                        .Single(filter => filter.name == name);
                GameObject child = new GameObject(name);
                child.transform.SetParent(root.transform, false);
                child.transform.SetLocalPositionAndRotation(source.transform.position, source.transform.rotation);
                child.transform.localScale = source.transform.lossyScale;
                child.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
                MeshRenderer renderer = child.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = materials;
                levels[index] = new LOD(screenHeights[index], new Renderer[] { renderer });
            }

            LODGroup group = root.AddComponent<LODGroup>();
            group.SetLODs(levels);
            group.RecalculateBounds();
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);

            if (!prefab)
            {
                throw new IOException(prefabPath);
            }

            return prefab;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    public static string UpdateTreeLod()
    {
        Dictionary<GameObject, GameObject> replacements = TreeNames.ToDictionary(GetOriginalTree, GetTreeLodPrefab);
        int count = 0;

        foreach (string scene in Scenes)
        {
            TerrainData data = Require<TerrainData>(Folder + scene + "_Terrain.asset");
            TreePrototype[] prototypes = data.treePrototypes;
            bool changed = false;

            foreach (TreePrototype prototype in prototypes)
            {
                if (prototype.prefab && replacements.TryGetValue(prototype.prefab, out GameObject lodPrefab))
                {
                    prototype.prefab = lodPrefab;
                    changed = true;
                }
            }

            if (changed)
            {
                TreeInstance[] instances = data.treeInstances;
                data.SetTreeInstances(Array.Empty<TreeInstance>(), false);
                data.treePrototypes = prototypes;
                data.SetTreeInstances(instances, false);
                EditorUtility.SetDirty(data);
                count++;
            }
        }

        AssetDatabase.SaveAssets();
        return $"Updated tree prototypes on {count} Terrains.";
    }

    private static void PlantForest(TerrainData data, SRoute[] roads, List<Vector2> crowns, Bounds[] landmarks, int variant)
    {
        GameObject[] models = TreeNames.Select(GetTreeLodPrefab).Concat(new[]
        {
            Require<GameObject>(MegaKit + "Bush_Common.fbx"),
            Require<GameObject>(MegaKit + "Rock_Medium_2.fbx")
        }).ToArray();

        if (!data.treePrototypes.Select(prototype => prototype.prefab).SequenceEqual(models))
        {
            data.SetTreeInstances(Array.Empty<TreeInstance>(), false);
            data.treePrototypes = models.Select(model => new TreePrototype { prefab = model }).ToArray();
        }

        // Native FBX bounds at scale one. Normalize heights to the existing scene's vegetation.
        float[] modelHeights = { 7.64f, 18.94f, 9.44f, 16.08f, 7f, 1.58f, 1.9f };
        float[] modelWidths = { 4.46f, 10.56f, 3.82f, 11.5f, 4.22f, 1.96f, 3.04f };
        const int cells = 170;
        const float margin = 1.6f;
        float spacing = (Size - margin * 2) / cells;
        System.Random random = new System.Random(2550 + variant * 37);
        List<TreeInstance> instances = new List<TreeInstance>();
        Vector2[] establishedTrees = crowns.ToArray();

        for (int z = 0; z < cells; z++)
        {
            for (int x = 0; x < cells; x++)
            {
                Vector2 point = new Vector2(
                    x + Mathf.Lerp(.18f, .82f, (float)random.NextDouble()),
                    z + Mathf.Lerp(.18f, .82f, (float)random.NextDouble())) * spacing - Vector2.one * (Half - margin);
                float radius = point.magnitude;

                if (radius < (variant == 3 ? 36f : 31f) || !CanPlant(point, roads, landmarks, 2.7f) ||
                    establishedTrees.Any(tree => (tree - point).sqrMagnitude < 9f))
                {
                    continue;
                }

                float woodland = Noise(point, .055f, 18 + variant * 7);
                float perimeter = EdgeForestWeight(point);
                float transition = Mathf.SmoothStep(.35f, 1f, (radius - 31f) / 29f);
                float interiorChance = .026f + woodland * .18f + (variant == 3 ? .018f : 0f);
                float edgeChance = .88f + woodland * .12f;
                float treeChance = Mathf.Lerp(interiorChance, edgeChance, perimeter) * transition;
                double roll = random.NextDouble();

                if (roll >= treeChance + .045f)
                {
                    continue;
                }

                bool isTree = roll < treeChance;
                int kind = isTree ? random.Next(TreeNames.Length) :
                    (random.NextDouble() < .68 ? TreeNames.Length : models.Length - 1);
                float variation = (float)random.NextDouble();
                float height = isTree ? Mathf.Lerp(1.98f, 3.35f, variation) : Mathf.Lerp(.24f, .63f, variation);
                float width = isTree ? height * Mathf.Lerp(.67f, .81f, perimeter) : height * 1.55f;
                instances.Add(new TreeInstance
                {
                    position = new Vector3((point.x + Half) / Size, 0, (point.y + Half) / Size),
                    rotation = (float)random.NextDouble() * 2f * Mathf.PI,
                    prototypeIndex = kind,
                    widthScale = width / modelWidths[kind],
                    heightScale = height / modelHeights[kind],
                    color = Color.white,
                    lightmapColor = Color.white
                });

                if (isTree)
                {
                    crowns.Add(point);
                }
            }
        }

        data.SetTreeInstances(instances.ToArray(), true);
    }

    private static void Refine(Scene scene, string file, int variant, TerrainLayer[] layers, DetailPrototype[] grass)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        Transform scenery = roots.Single(root => root.name == "Pack scenery").transform;
        Transform exterior = roots.Single(root => root.name.StartsWith("Exterior ")).transform;
        Transform routes = exterior.Find("Approach routes");
        Transform plantings = exterior.Find("Forest and ground cover");
        ExpandExterior(exterior, routes, plantings);
        ExtendAvenues(routes);
        SRoute[] strips = routes.Cast<Transform>().Where(child => child.GetComponentInChildren<MeshRenderer>(true)).Select(child => new SRoute(child)).ToArray();

        if (strips.Length < 4)
        {
            throw new InvalidOperationException("Missing route geometry in " + scene.path);
        }

        List<Vector2> crowns = plantings.Cast<Transform>()
            .Where(IsTree)
            .Select(tree => new Vector2(tree.position.x, tree.position.z)).ToList();
        Bounds[] landmarks = exterior.Find("Landmarks").GetComponentsInChildren<Renderer>()
            .Select(renderer => renderer.bounds).ToArray();

        string dataPath = Folder + file + "_Terrain.asset";
        TerrainData data = AssetDatabase.LoadAssetAtPath<TerrainData>(dataPath);

        if (!data)
        {
            data = new TerrainData { name = file + " Terrain" };
            AssetDatabase.CreateAsset(data, dataPath);
        }

        data.heightmapResolution = 129;
        data.size = new Vector3(Size, 1, Size);
        data.alphamapResolution = AlphaResolution;
        data.terrainLayers = layers;
        data.SetDetailResolution(DetailResolution, 16);
        data.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
        data.detailPrototypes = grass;
        PlantForest(data, strips, crowns, landmarks, variant);
        Paint(data, strips, crowns, variant);
        Grow(data, strips, crowns, landmarks, variant);
        EditorUtility.SetDirty(data);

        Terrain terrain = roots.FirstOrDefault(root => root.name == TerrainName)?.GetComponent<Terrain>();

        if (!terrain)
        {
            GameObject ground = Terrain.CreateTerrainGameObject(data);
            ground.name = TerrainName;
            UnityEngine.Object.DestroyImmediate(ground.GetComponent<TerrainCollider>());
            terrain = ground.GetComponent<Terrain>();
        }

        terrain.terrainData = data;
        terrain.transform.position = new Vector3(-Half, -.044f, -Half);
        terrain.drawInstanced = true;
        terrain.detailObjectDistance = 215;
        terrain.detailObjectDensity = 1;
        terrain.treeDistance = 340;
        terrain.treeBillboardDistance = 340;
        terrain.treeMaximumFullLODCount = data.treeInstanceCount;
        terrain.materialTemplate = PaintMaterial();
        terrain.Flush();

        foreach (Transform child in routes)
        {
            if (child.GetComponentInChildren<MeshRenderer>(true))
            {
                child.gameObject.SetActive(false);
            }
        }

        scenery.Find("ground_grass").gameObject.SetActive(false);
        CRTSCameraController camera = roots.Select(root => root.GetComponent<CRTSCameraController>()).FirstOrDefault(item => item);

        if (camera)
        {
            SerializedObject settings = new SerializedObject(camera);
            settings.FindProperty("_mapBounds").rectValue = new Rect(-Half, -Half, Size, Size);
            SerializedProperty range = settings.FindProperty("_orthographicZoomRange");
            range.vector2Value = new Vector2(range.vector2Value.x, 76f);
            settings.FindProperty("_edgePanSpeed").floatValue = 42f;
            settings.ApplyModifiedPropertiesWithoutUndo();
            camera.GetComponent<Camera>().farClipPlane = 340f;
            ConfigureRenderQuality(camera, terrain);
        }

        EditorSceneManager.MarkSceneDirty(scene);
    }

    private static void ConfigureRenderQuality(CRTSCameraController camera, Terrain terrain)
    {
        CMapRenderQuality quality = camera.GetComponent<CMapRenderQuality>();

        if (!quality)
        {
            quality = camera.gameObject.AddComponent<CMapRenderQuality>();
        }

        SerializedObject settings = new SerializedObject(quality);
        settings.FindProperty("_terrain").objectReferenceValue = terrain;
        settings.ApplyModifiedPropertiesWithoutUndo();
    }

    private static Material PaintMaterial()
    {
        const string path = Folder + "Painted Terrain.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);

        if (!material)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit")) { name = "Painted Terrain" };
            AssetDatabase.CreateAsset(material, path);
        }

        return material;
    }

    public static string Build()
    {
        TerrainLayer[] layers = Layers();
        DetailPrototype[] grass = {
            Detail("Grass_Common_Short", .45f, .48f),
            Detail("Grass_Wispy_Tall", .40f, .48f),
            Detail("Fern_1", .10f, .19f),
            Detail("Clover_1", .43f, .42f)
        };
        ForEachScene((scene, file, variant) =>
        {
            Refine(scene, file, variant, layers, grass);
            AssetDatabase.SaveAssets();
        });
        return "Four 384-unit scenes painted and planted with existing Chromisu and MegaKit assets.";
    }

    public static string UpdateRenderQuality()
    {
        ForEachScene((scene, file, variant) =>
        {
            GameObject[] roots = scene.GetRootGameObjects();
            CRTSCameraController camera = roots.Select(root => root.GetComponent<CRTSCameraController>()).Single(item => item);
            Terrain terrain = roots.Single(root => root.name == TerrainName).GetComponent<Terrain>();
            ConfigureRenderQuality(camera, terrain);
            EditorSceneManager.MarkSceneDirty(scene);
        });
        return "Connected map rendering quality to all four showcase cameras.";
    }

    private static void ForEachScene(Action<Scene, string, int> update)
    {
        Scene previous = SceneManager.GetActiveScene();

        for (int variant = 0; variant < Scenes.Length; variant++)
        {
            string file = Scenes[variant];
            string path = Folder + file + ".unity";
            Scene scene = SceneManager.GetSceneByPath(path);
            bool alreadyOpen = scene.isLoaded;

            if (!alreadyOpen)
            {
                scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            }

            SceneManager.SetActiveScene(scene);

            try
            {
                update(scene, file, variant);

                if (!EditorSceneManager.SaveScene(scene))
                {
                    throw new IOException(path);
                }
            }
            finally
            {
                SceneManager.SetActiveScene(previous);

                if (!alreadyOpen)
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }
    }
}
