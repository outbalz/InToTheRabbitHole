using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class CVillageConstruction
{
    [SerializeField, Range(1f, 3f), InspectorName("건물 LOD 전환 거리 배율")]
    private float _buildingLodDistance = 1.8f;

    // Apply once per instance, including unbaked previews and merged player models.
    internal void ConfigureBuildingLod(GameObject model)
    {
        foreach (LODGroup group in model.GetComponentsInChildren<LODGroup>(true))
        {
            group.size *= _buildingLodDistance;
        }
    }

    [Serializable]
    private struct SRenderModel
    {
        public GameObject Source;
        public GameObject Model;
        public Mesh SelectionMesh;
    }

    // The player scene stores baked geometry. Editor play can cache selection meshes here too.
    [SerializeField, HideInInspector] private List<SRenderModel> _renderModels = new();

    internal GameObject RenderModel(GameObject source)
    {

        foreach (SRenderModel entry in _renderModels)
        {

            if (entry.Source == source && entry.Model != null)
            {
                return entry.Model;
            }

        }

        return source;
    }

    internal Mesh SelectionMesh(GameObject source)
    {
        foreach (SRenderModel entry in _renderModels)
        {
            if (entry.Source == source)
            {
                return entry.SelectionMesh;
            }

        }

#if UNITY_EDITOR
        // Editor play mode can bypass the player scene bake.
        Mesh mesh = BuildSelectionMesh(source);
        _renderModels.Add(new SRenderModel { Source = source, SelectionMesh = mesh });
        return mesh;
#else
        return null;
#endif
    }

    private void OnDestroy()
    {
        foreach (Material material in _roofMaterials.Values)
        {
            Destroy(material);
        }

#if UNITY_EDITOR
        foreach (SRenderModel entry in _renderModels)
        {
            if (entry.Model == null && entry.SelectionMesh != null)
            {
                Destroy(entry.SelectionMesh);
            }

        }

#endif
    }

#if UNITY_EDITOR
    private static Mesh BuildSelectionMesh(GameObject source)
    {
        // Pick one intermediate silhouette per LOD group. Include fixed walls and props too.
        HashSet<Renderer> parts = new(source.GetComponentsInChildren<MeshRenderer>());

        foreach (LODGroup group in source.GetComponentsInChildren<LODGroup>())
        {
            LOD[] levels = group.GetLODs();

            if (!group.enabled || levels.Length == 0)
            {
                continue;
            }

            int selected = Mathf.RoundToInt((levels.Length - 1) * 0.6f);

            for (int i = 0; i < levels.Length; i++)
            {
                if (i != selected)
                {
                    parts.ExceptWith(levels[i].renderers);
                }

            }

        }

        // Weld UV seams and sub-centimetre details in the picking mesh only.
        Dictionary<Vector3Int, int> cells = new();
        List<Vector3> vertices = new();
        List<int> triangles = new();
        Matrix4x4 toLocal = source.transform.worldToLocalMatrix;

        foreach (Renderer part in parts)
        {
            if (!part.enabled || !part.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null)
            {
                continue;
            }

            // Editor access also works for imported meshes with Read/Write disabled.
            using Mesh.MeshDataArray data = UnityEditor.MeshUtility.AcquireReadOnlyMeshData(filter.sharedMesh);
            Mesh.MeshData mesh = data[0];
            Matrix4x4 matrix = toLocal * part.localToWorldMatrix;
            bool mirrored = matrix.determinant < 0;
            int[] remap = new int[mesh.vertexCount];
            using Unity.Collections.NativeArray<Vector3> points = new(mesh.vertexCount, Unity.Collections.Allocator.Temp);
            mesh.GetVertices(points);

            for (int index = 0; index < points.Length; index++)
            {
                Vector3 point = matrix.MultiplyPoint3x4(points[index]);
                Vector3Int cell = Vector3Int.RoundToInt(point * 20f);

                if (!cells.TryGetValue(cell, out int vertex))
                {
                    vertex = vertices.Count;
                    vertices.Add(point);
                    cells.Add(cell, vertex);
                }

                remap[index] = vertex;
            }

            for (int slot = 0; slot < mesh.subMeshCount; slot++)
            {
                UnityEngine.Rendering.SubMeshDescriptor sub = mesh.GetSubMesh(slot);

                if (sub.topology != MeshTopology.Triangles)
                {
                    continue;
                }

                using Unity.Collections.NativeArray<int> indices = new(sub.indexCount, Unity.Collections.Allocator.Temp);
                mesh.GetIndices(indices, slot);

                for (int i = 0; i < indices.Length; i += 3)
                {
                    int a = remap[indices[i]];
                    int b = remap[indices[i + 1]];
                    int c = remap[indices[i + 2]];

                    if (a == b || b == c || a == c)
                    {
                        continue;
                    }

                    triangles.Add(a);
                    triangles.Add(mirrored ? c : b);
                    triangles.Add(mirrored ? b : c);
                }

            }

        }

        Mesh result = new Mesh { name = source.name + " selection" };

        if (vertices.Count > 65535)
        {
            result.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        }

        result.SetVertices(vertices);
        result.SetTriangles(triangles, 0);
        return result;
    }

    public void BakeRenderModels(Func<GameObject, bool> bake)
    {

        if (_renderModels.Count > 0)
        {
            return;
        }

        GameObject library = new GameObject("Building render models");
        library.SetActive(false);
        library.transform.SetParent(transform, false);

        foreach (CBuildingOption option in _options)
        {

            for (int level = 1; level <= 5; level++)
            {
                GameObject source = level == 1 ? option.Prefab : option.Progression?.Step(level)?.Model;

                if (source == null || RenderModel(source) != source)
                {
                    continue;
                }

                GameObject model = Instantiate(source, library.transform, false);

                Mesh selection = BuildSelectionMesh(source);

                if (!bake(model))
                {
                    DestroyImmediate(model);
                    model = source;
                }
                else
                {
                    model.name = source.name;
                }

                _renderModels.Add(new SRenderModel { Source = source, Model = model, SelectionMesh = selection });
            }

        }

    }
#endif
}
