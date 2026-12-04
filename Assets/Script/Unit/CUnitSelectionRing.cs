using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
public class CUnitSelectionRing : MonoBehaviour
{
    private const int Segments = 48;
    private MeshFilter _meshFilter;
    private MeshRenderer _renderer;

    internal void Show(Mesh mesh, Material material)
    {

        if (_renderer == null)
        {
            GameObject ring = new GameObject("Selection Ring", typeof(MeshFilter), typeof(MeshRenderer));
            ring.layer = gameObject.layer;
            ring.transform.SetParent(transform, false);
            ring.transform.localPosition = Vector3.up * 0.025f;
            _meshFilter = ring.GetComponent<MeshFilter>();
            _renderer = ring.GetComponent<MeshRenderer>();
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
        }

        _meshFilter.sharedMesh = mesh;
        _renderer.sharedMaterial = material;
        _renderer.enabled = true;
    }

    internal void Hide()
    {

        if (_renderer != null)
        {
            _renderer.enabled = false;
        }

    }

    internal static Mesh CreateMesh()
    {
        const float outerRadius = 0.5f;
        const float innerRadius = 0.435f;
        Vector3[] vertices = new Vector3[Segments * 2];
        int[] triangles = new int[Segments * 6];

        for (int i = 0; i < Segments; i++)
        {
            float angle = i * (2f * Mathf.PI / Segments);
            Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            int outer = i * 2;
            int inner = outer + 1;
            int nextOuter = (outer + 2) % vertices.Length;
            int triangle = i * 6;
            vertices[outer] = direction * outerRadius;
            vertices[inner] = direction * innerRadius;
            triangles[triangle] = outer;
            triangles[triangle + 1] = inner;
            triangles[triangle + 2] = nextOuter;
            triangles[triangle + 3] = inner;
            triangles[triangle + 4] = nextOuter + 1;
            triangles[triangle + 5] = nextOuter;
        }

        Mesh mesh = new Mesh { name = "Unit Selection Ring" };
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        return mesh;
    }
}
