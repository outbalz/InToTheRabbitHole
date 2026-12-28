using UnityEngine;
using UnityEngine.UI;

// Draw the fine marks as UI geometry so the dial can rotate independently of the flag.
[RequireComponent(typeof(CanvasRenderer))]
public sealed class CLoadingDial : MaskableGraphic
{
    public bool Backdrop;

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect rect = rectTransform.rect;
        Vector2 center = rect.center;

        void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color start, Color end)
        {
            int index = mesh.currentVertCount;
            mesh.AddVert(a, start, Vector2.zero);
            mesh.AddVert(b, start, Vector2.zero);
            mesh.AddVert(c, end, Vector2.zero);
            mesh.AddVert(d, end, Vector2.zero);
            mesh.AddTriangle(index, index + 1, index + 2);
            mesh.AddTriangle(index, index + 2, index + 3);
        }

        if (Backdrop)
        {
            Color sky = new(.055f, .13f, .245f, .76f);
            Color dark = new(.01f, .025f, .065f, .995f);
            Vector2 scale = rect.size * .7f;

            for (int i = 0; i < 96; i++)
            {
                Vector2 a = Vector2.Scale(Direction(i, 96), scale);
                Vector2 b = Vector2.Scale(Direction(i + 1, 96), scale);
                Quad(center, center, center + a, center + b, sky, dark);
                Quad(center + a, center + b, center + b * 2, center + a * 2, dark, dark);
            }

            return;
        }

        // A single UV quad keeps the material's distance field continuous as the dial turns.
        base.OnPopulateMesh(mesh);
    }

    private static Vector2 Direction(int i, int n)
    {
        float angle = 2 * Mathf.PI * i / n;
        return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
    }
}
