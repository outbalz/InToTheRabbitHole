using TMPro;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasRenderer))]
public sealed class CSkillClock : MaskableGraphic
{
    [SerializeField] private TMP_Text _seconds;
    [SerializeField] private Color _background = new(0.035f, 0.058f, 0.1f, 0.77f);
    [SerializeField, Min(1)] private float _thickness = 2.5f;
    private float _remaining = 1;

    internal void Show(CUnitStats stats)
    {
        float left = stats?.CooldownLeft ?? 0;
        gameObject.SetActive(left > 0);

        if (left <= 0)
        {
            return;
        }

        float fraction = Mathf.Clamp01(left / stats.CooldownLength);
        _seconds.SetText("{0}", Mathf.Ceil(left));

        if (_remaining == fraction)
        {
            return;
        }

        _remaining = fraction;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect rect = rectTransform.rect;
        float radius = Mathf.Min(rect.width, rect.height) * 0.5f;
        const int segments = 64;

        void Arc(float inner, float amount, Color tint)
        {
            int start = mesh.currentVertCount;

            for (int i = 0; i <= segments; i++)
            {
                float angle = i * (2 * Mathf.PI / segments) * amount;
                Vector2 direction = new(Mathf.Sin(angle), Mathf.Cos(angle));
                mesh.AddVert(rect.center + direction * inner, tint, Vector2.zero);
                mesh.AddVert(rect.center + direction * radius, tint, Vector2.zero);

                if (i > 0)
                {
                    int n = start + i * 2;
                    mesh.AddTriangle(n - 2, n - 1, n + 1);
                    mesh.AddTriangle(n - 2, n + 1, n);
                }
            }
        }

        Arc(0, 1, _background);
        Arc(Mathf.Max(0, radius - _thickness), _remaining, color);
    }
}
