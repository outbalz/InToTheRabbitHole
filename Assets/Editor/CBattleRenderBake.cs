using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Work on Unity's scene copy. Prefab assets and the editable map remain untouched.
public sealed class CBattleRenderBake : IProcessSceneWithReport
{
    public int callbackOrder => 0;

    public void OnProcessScene(Scene scene, BuildReport report)
    {

        if (scene.path != "Assets/Scenes/RTS_BattleMap.unity")
        {
            return;
        }

        foreach (GameObject root in scene.GetRootGameObjects())
        {

            if (root.name == "Cavern verge" && root.transform.Find("Verge batches") == null)
            {
                BakeVerge(root);
            }

            foreach (CVillageConstruction village in root.GetComponentsInChildren<CVillageConstruction>(true))
            {
                village.BakeRenderModels(BakeBuilding);
            }

        }

    }

    private static bool Eligible(MeshRenderer renderer)
    {

        if (!renderer || !renderer.enabled || renderer.HasPropertyBlock() ||
            !renderer.TryGetComponent(out MeshFilter filter) || !filter.sharedMesh)
        {
            return false;
        }

        Material[] materials = renderer.sharedMaterials;
        return materials.Length == filter.sharedMesh.subMeshCount &&
            materials.All(m => m && m.shader.name == "Cave/Moonlit Cel" && m.renderQueue <= 2500);
    }

    private static GameObject Child(Transform parent, string name)
    {
        GameObject child = new GameObject(name);
        child.transform.SetParent(parent, false);
        child.layer = parent.gameObject.layer;
        return child;
    }

    // Copy only the channels used by Moonlit Cel. Import settings and player CPU copies stay unchanged.
    private static Mesh ReadMesh(Mesh source)
    {
        using Mesh.MeshDataArray data = MeshUtility.AcquireReadOnlyMeshData(source);
        Mesh.MeshData input = data[0];
        Mesh copy = new Mesh { name = source.name, indexFormat = input.indexFormat };

        try
        {
            using NativeArray<Vector3> points = new(input.vertexCount, Allocator.Temp);
            input.GetVertices(points);
            copy.SetVertices(points);

            if (input.HasVertexAttribute(VertexAttribute.Normal))
            {
                input.GetNormals(points);
                copy.SetNormals(points);
            }

            if (input.HasVertexAttribute(VertexAttribute.TexCoord0))
            {
                using NativeArray<Vector2> uv = new(input.vertexCount, Allocator.Temp);
                input.GetUVs(0, uv);
                copy.SetUVs(0, uv);
            }

            copy.subMeshCount = input.subMeshCount;

            for (int slot = 0; slot < input.subMeshCount; slot++)
            {
                SubMeshDescriptor sub = input.GetSubMesh(slot);
                using NativeArray<int> indices = new(sub.indexCount, Allocator.Temp);
                input.GetIndices(indices, slot, false);
                copy.SetIndices(indices, sub.topology, slot, false, sub.baseVertex);
            }

            copy.RecalculateBounds();
            return copy;
        }
        catch
        {
            Object.DestroyImmediate(copy);
            throw;
        }
    }

    private static void CheckPart(Mesh mesh, int slot)
    {
        if (mesh.vertexCount == 0 || slot >= mesh.subMeshCount || mesh.GetTopology(slot) != MeshTopology.Triangles ||
            mesh.GetIndexCount(slot) == 0 || mesh.GetIndexCount(slot) % 3 != 0)
        {
            throw new System.InvalidOperationException($"Invalid triangle data: {mesh.name} [{slot}]");
        }
    }

    private static MeshRenderer Combine(Transform parent, Material material, MeshRenderer source,
        List<CombineInstance> parts)
    {
        Mesh mesh = new Mesh { name = parent.name + " " + material.name };
        Dictionary<Mesh, Mesh> copies = new();

        try
        {
            long expected = 0;
            CombineInstance[] inputs = parts.ToArray();

            for (int i = 0; i < inputs.Length; i++)
            {
                Mesh input = inputs[i].mesh;
                int slot = inputs[i].subMeshIndex;
                CheckPart(input, slot);
                expected += input.GetIndexCount(slot);

                if (!input.isReadable)
                {
                    if (!copies.TryGetValue(input, out Mesh copy))
                    {
                        copy = ReadMesh(input);
                        copies.Add(input, copy);
                    }

                    inputs[i].mesh = copy;
                }
            }

            if (parts.Sum(part => part.mesh.vertexCount) > 65535)
            {
                mesh.indexFormat = IndexFormat.UInt32;
            }

            mesh.CombineMeshes(inputs, true, true);
            CheckPart(mesh, 0);

            if (mesh.GetIndexCount(0) != expected)
            {
                throw new System.InvalidOperationException($"Incomplete merge: {mesh.GetIndexCount(0)} / {expected} indices");
            }

            // CombineMeshes can copy the entire vertex buffer once per material slot.
            if (parts.Any(part => part.mesh.subMeshCount > 1 || part.mesh.HasVertexAttribute(VertexAttribute.Tangent)))
            {
                mesh = Compact(mesh, mesh.triangles);
            }
        }
        catch
        {
            Object.DestroyImmediate(mesh);
            throw;
        }
        finally
        {
            foreach (Mesh copy in copies.Values)
            {
                Object.DestroyImmediate(copy);
            }
        }

        GameObject child = Child(parent, material.name);
        child.layer = source.gameObject.layer;
        child.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = child.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = source.shadowCastingMode;
        renderer.receiveShadows = source.receiveShadows;
        renderer.renderingLayerMask = source.renderingLayerMask;
        renderer.lightProbeUsage = source.lightProbeUsage;
        renderer.reflectionProbeUsage = source.reflectionProbeUsage;
        return renderer;
    }

    private static CombineInstance Part(Transform parent, MeshRenderer renderer, Mesh mesh, int subMesh)
    {
        return new CombineInstance
        {
            mesh = mesh,
            subMeshIndex = subMesh,
            transform = parent.worldToLocalMatrix * renderer.transform.localToWorldMatrix
        };
    }

    private static Renderer[] MergeLevel(Transform parent, IEnumerable<MeshRenderer> sources)
    {
        List<Renderer> output = new();
        IEnumerable<(MeshRenderer renderer, Material material, int slot)> slots = sources.SelectMany(r =>
            r.sharedMaterials.Select((material, i) => (r, material, i)));

        foreach (IGrouping<(Material, int, ShadowCastingMode, bool, uint), (MeshRenderer renderer, Material material, int slot)> group
            in slots.GroupBy(x => (x.material, x.renderer.gameObject.layer, x.renderer.shadowCastingMode,
                x.renderer.receiveShadows, x.renderer.renderingLayerMask)))
        {
            List<CombineInstance> parts = new();

            foreach ((MeshRenderer renderer, Material material, int slot) in group)
            {
                parts.Add(Part(parent, renderer, renderer.GetComponent<MeshFilter>().sharedMesh, slot));
            }

            output.Add(Combine(parent, group.Key.Item1, group.First().renderer, parts));
        }

        return output.ToArray();
    }

    private static bool BakeBuilding(GameObject model)
    {
        // A failed template is discarded by BakeRenderModels, which then uses its source prefab.
        int originalChildren = model.transform.childCount;

        try
        {
            return MergeBuilding(model);
        }
        catch (System.Exception error)
        {
            while (model.transform.childCount > originalChildren)
            {
                DiscardBatch(model.transform.GetChild(originalChildren));
            }

            Debug.LogWarning($"[Battle bake] Kept original building {model.name}: {error.Message}");
            return false;
        }
    }

    private static void DiscardBatch(Transform batch)
    {
        foreach (MeshFilter filter in batch.GetComponentsInChildren<MeshFilter>(true))
        {
            Object.DestroyImmediate(filter.sharedMesh);
        }

        Object.DestroyImmediate(batch.gameObject);
    }

    private static bool MergeBuilding(GameObject model)
    {
        // The template library itself is inactive. Respect disabled bays and decorations inside it.
        bool Visible(Transform t)
        {

            while (t != model.transform)
            {

                if (!t.gameObject.activeSelf)
                {
                    return false;
                }

                t = t.parent;
            }

            return true;
        }

        HashSet<Renderer> managed = new();
        List<LODGroup> replaced = new();
        List<MeshRenderer>[] levels = { new(), new(), new() };

        foreach (LODGroup group in model.GetComponentsInChildren<LODGroup>(true))
        {
            LOD[] lods = group.GetLODs();
            Renderer[] members = lods.SelectMany(lod => lod.renderers).ToArray();
            managed.UnionWith(members);

            if (!group.enabled || !Visible(group.transform) || lods.Length == 0 ||
                lods.Any(lod => lod.renderers.Length == 0) ||
                members.Any(r => r is not MeshRenderer mr || !Visible(mr.transform) || !Eligible(mr)))
            {
                continue;
            }

            replaced.Add(group);

            for (int i = 0; i < levels.Length; i++)
            {
                int index = Mathf.RoundToInt((lods.Length - 1) * i * 0.4f);
                levels[i].AddRange(lods[index].renderers.Cast<MeshRenderer>());
            }

        }

        MeshRenderer[] fixedParts = model.GetComponentsInChildren<MeshRenderer>(true)
            .Where(r => !managed.Contains(r) && Visible(r.transform) && Eligible(r)).ToArray();

        if (fixedParts.Length == 0 && replaced.Count == 0)
        {
            return false;
        }

        Transform parts = Child(model.transform, "Permanent structure").transform;
        MergeLevel(parts, fixedParts);
        HashSet<Renderer> obsolete = new(fixedParts);

        if (replaced.Count > 0)
        {
            Transform detail = Child(model.transform, "Building detail").transform;
            LODGroup group = detail.gameObject.AddComponent<LODGroup>();
            group.SetLODs(new[]
            {
                new LOD(0.48f, MergeLevel(detail, levels[0])),
                new LOD(0.18f, MergeLevel(detail, levels[1])),
                new LOD(0f, MergeLevel(detail, levels[2]))
            });
            group.RecalculateBounds();

            foreach (LODGroup original in replaced)
            {
                obsolete.UnionWith(original.GetLODs().SelectMany(lod => lod.renderers));
                Object.DestroyImmediate(original);
            }

        }

        foreach (Renderer renderer in obsolete)
        {
            Object.DestroyImmediate(renderer);
        }

        return true;
    }

    private static Mesh Simplify(Mesh source)
    {
        CheckPart(source, 0);
        Mesh copy = ReadMesh(source);

        try
        {
            MeshLodUtility.GenerateMeshLods(copy, 6);
            int level = source.name.StartsWith("SM_Mushroom") ? 4 : 3;
            int[] indices = copy.GetIndices(0, Mathf.Min(level, copy.lodCount - 1), true);

            if (indices.Length == 0 || indices.Length % 3 != 0)
            {
                throw new System.InvalidOperationException($"Invalid LOD: {source.name}");
            }

            return Compact(copy, indices);
        }
        catch
        {
            Object.DestroyImmediate(copy);
            throw;
        }
    }

    // Moonlit Cel only consumes position, normal and UV0. Keep vertex seams intact.
    private static Mesh Compact(Mesh copy, int[] indices)
    {
        int[] used = indices.Distinct().ToArray();
        int[] remap = new int[copy.vertexCount];

        for (int i = 0; i < used.Length; i++)
        {
            remap[used[i]] = i;
        }

        Vector3[] positions = copy.vertices;
        Vector3[] normals = copy.normals;
        Vector2[] uv = copy.uv;
        Mesh result = new Mesh
        {
            name = copy.name,
            indexFormat = used.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16,
            vertices = used.Select(i => positions[i]).ToArray(),
            normals = normals.Length == 0 ? normals : used.Select(i => normals[i]).ToArray(),
            uv = uv.Length == 0 ? uv : used.Select(i => uv[i]).ToArray(),
            triangles = indices.Select(i => remap[i]).ToArray()
        };
        Object.DestroyImmediate(copy);
        return result;
    }

    private static void BakeVerge(GameObject root)
    {
        const float cell = 8f;
        HashSet<string> names = new() { "SM_Mushroom_04", "SM_Mushroom_05", "SM_Pebble_01", "SM_Pebble_04" };
        Dictionary<Mesh, Mesh> cache = new();
        MeshRenderer[] props = root.GetComponentsInChildren<MeshRenderer>()
            .Where(r => Eligible(r) && r.sharedMaterials.Length == 1 && !r.GetComponentInParent<LODGroup>() &&
                names.Contains(r.GetComponent<MeshFilter>().sharedMesh.name)).ToArray();
        Transform batches = Child(root.transform, "Verge batches").transform;

        foreach (IGrouping<Vector2Int, MeshRenderer> region in props.GroupBy(r =>
            new Vector2Int(Mathf.FloorToInt(r.bounds.center.x / cell), Mathf.FloorToInt(r.bounds.center.z / cell))))
        {
            Transform tile = Child(batches, region.Key.ToString()).transform;
            tile.position = region.First().bounds.center;
            MeshRenderer[] near = region.ToArray();
            Transform[] parents = near.Select(r => r.transform.parent).ToArray();

            try
            {
                Renderer[] far = BakeTile(tile, near, cache);

                foreach (MeshRenderer renderer in near)
                {
                    renderer.transform.SetParent(tile, true);
                }

                LODGroup lod = tile.gameObject.AddComponent<LODGroup>();
                lod.SetLODs(new[] { new LOD(0.55f, near), new LOD(0f, far) });
                lod.RecalculateBounds();
            }
            catch (System.Exception error)
            {
                for (int i = 0; i < near.Length; i++)
                {
                    if (near[i].transform.parent == tile)
                    {
                        near[i].transform.SetParent(parents[i], true);
                    }
                }

                DiscardBatch(tile);
                Debug.LogWarning($"[Battle bake] Kept original verge {region.Key}: {error.Message}");
            }
        }

        foreach (Mesh mesh in cache.Values)
        {
            Object.DestroyImmediate(mesh);
        }
    }

    private static Renderer[] BakeTile(Transform tile, MeshRenderer[] region, Dictionary<Mesh, Mesh> cache)
    {
        List<Renderer> far = new();

        foreach (IGrouping<(Material, int, ShadowCastingMode, bool, uint), MeshRenderer> group in region.GroupBy(r =>
            (r.sharedMaterial, r.gameObject.layer, r.shadowCastingMode, r.receiveShadows, r.renderingLayerMask)))
        {
            List<CombineInstance> parts = new();

            foreach (MeshRenderer renderer in group)
            {
                Mesh source = renderer.GetComponent<MeshFilter>().sharedMesh;

                if (!cache.TryGetValue(source, out Mesh low))
                {
                    low = Simplify(source);
                    cache.Add(source, low);
                }

                parts.Add(Part(tile, renderer, low, 0));
            }

            far.Add(Combine(tile, group.Key.Item1, group.First(), parts));
        }

        return far.ToArray();
    }
}
