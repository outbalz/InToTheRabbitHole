using UnityEngine;
using UnityEngine.UI;

// A custom sprite replaces the hollow outline, never the button's fill.
public sealed class CStudyBorder : Image
{
    private bool _square;
    private float _width = 1;

    internal void Show(Sprite art, Color tint, bool square, float width)
    {
        sprite = art;
        color = tint;

        if (_square != square || _width != width)
        {
            _square = square;
            _width = width;
            SetVerticesDirty();
        }
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        if (sprite != null)
        {
            base.OnPopulateMesh(mesh);
            return;
        }

        mesh.Clear();
        Rect rect = rectTransform.rect;
        Vector2 outer = rect.size * .5f;
        Vector2 inner = Vector2.Max(Vector2.zero, outer - Vector2.one * _width);

        if (_width <= 0 || outer.x <= 0 || outer.y <= 0)
        {
            return;
        }

        int segments = _square ? 4 : 64;

        for (int i = 0; i < segments; i++)
        {
            float angle = 2 * Mathf.PI * i / segments;
            Vector2 point = _square ? new Vector2(i is 0 or 3 ? 1 : -1, i < 2 ? 1 : -1) :
                new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            mesh.AddVert(rect.center + Vector2.Scale(outer, point), color, Vector2.zero);
            mesh.AddVert(rect.center + Vector2.Scale(inner, point), color, Vector2.zero);
            int a = 2 * i;
            int b = 2 * ((i + 1) % segments);
            mesh.AddTriangle(a, a + 1, b);
            mesh.AddTriangle(b, a + 1, b + 1);
        }
    }
}
