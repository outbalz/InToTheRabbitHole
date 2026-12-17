using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Image))]
public sealed class CPanelGradient : BaseMeshEffect
{
    public enum EShape
    {
        FromLeft, FromBottom, CenterBand, Halo, Diagonal
    }

    public EShape Shape;
    public Color EndColor = Color.clear;

    public override void ModifyMesh(VertexHelper mesh)
    {
        if (!IsActive() || mesh.currentVertCount != 4)
        {
            return;
        }

        UIVertex start = default;
        UIVertex end = default;
        mesh.PopulateUIVertex(ref start, 0);
        mesh.PopulateUIVertex(ref end, 2);
        Color tint = start.color;
        int columns = Shape == EShape.Halo ? 16 : Shape == EShape.CenterBand ? 2 : 1;
        int rows = Shape == EShape.Halo ? 12 : 1;
        mesh.Clear();

        for (int y = 0; y <= rows; y++)
        {
            for (int x = 0; x <= columns; x++)
            {
                float u = (float)x / columns;
                float v = (float)y / rows;
                float fade = Shape switch
                {
                    EShape.FromLeft => u,
                    EShape.FromBottom => v,
                    EShape.CenterBand => Mathf.Abs(2 * u - 1),
                    EShape.Halo => Mathf.SmoothStep(0, 1, new Vector2(2 * u - 1, 2 * v - 1).magnitude),
                    _ => u * 0.8f + (1 - v) * 0.2f
                };
                UIVertex vertex = start;
                vertex.position.x = Mathf.Lerp(start.position.x, end.position.x, u);
                vertex.position.y = Mathf.Lerp(start.position.y, end.position.y, v);
                vertex.color = Color.Lerp(tint, EndColor, fade);
                mesh.AddVert(vertex);

                if (x > 0 && y > 0)
                {
                    int top = y * (columns + 1) + x;
                    int bottom = top - columns - 1;
                    mesh.AddTriangle(bottom - 1, top - 1, top);
                    mesh.AddTriangle(top, bottom, bottom - 1);
                }
            }
        }
    }
}
