using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(RawImage))]
public sealed class CPortraitFade : BaseMeshEffect
{
    [SerializeField, Range(0.05f, 0.5f)] private float _fadeHeight = 0.24f;

    public override void ModifyMesh(VertexHelper mesh)
    {
        if (!IsActive() || mesh.currentVertCount != 4)
        {
            return;
        }

        UIVertex bottom = default;
        UIVertex top = default;
        mesh.PopulateUIVertex(ref bottom, 0);
        mesh.PopulateUIVertex(ref top, 2);
        mesh.Clear();
        const int steps = 8;

        for (int row = 0; row <= steps + 1; row++)
        {
            float t = row == steps + 1 ? 1 : _fadeHeight * row / steps;
            UIVertex vertex = bottom;
            Color32 color = bottom.color;
            color.a = (byte)Mathf.RoundToInt(color.a * Mathf.SmoothStep(0, 1, t / _fadeHeight));
            vertex.color = color;
            vertex.position.y = Mathf.Lerp(bottom.position.y, top.position.y, t);
            vertex.uv0.y = Mathf.Lerp(bottom.uv0.y, top.uv0.y, t);
            mesh.AddVert(vertex);
            vertex.position.x = top.position.x;
            vertex.uv0.x = top.uv0.x;
            mesh.AddVert(vertex);

            if (row > 0)
            {
                int v = row * 2;
                mesh.AddTriangle(v - 2, v, v + 1);
                mesh.AddTriangle(v - 2, v + 1, v - 1);
            }
        }
    }
}
