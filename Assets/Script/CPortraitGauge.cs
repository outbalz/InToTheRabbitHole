using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasRenderer))]
public sealed class CPortraitGauge : MaskableGraphic
{
    private float _ratio;
    private bool _lit;
    private bool _shrine;

    internal void SetValue(float ratio, bool lit, bool shrine = false)
    {
        ratio = Mathf.Clamp01(ratio);

        if (_ratio == ratio && _lit == lit && _shrine == shrine)
        {
            return;
        }

        _ratio = ratio;
        _lit = lit;
        _shrine = shrine;
        SetVerticesDirty();
    }

    private void Update()
    {
        if (_shrine && _lit)
        {
            SetVerticesDirty();
        }
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect area = rectTransform.rect;
        float fill = area.width * _ratio;

        // Layer translucent strips from the outer penumbra to the edge of the track.
        for (int i = 6; i > 0; i--)
        {
            Color shade = new Color(0.02f, 0.04f, 0.08f, (7 - i) * 0.022f);
            Strip(mesh, area.width, i, -1.5f, shade, shade);
        }

        if (_lit && fill > 0)
        {
            float intensity = _shrine ? 0.006f + 0.0025f * Mathf.Sin(Time.unscaledTime * 2.6f) : 0.006f;

            for (int i = 10; i > 0; i--)
            {
                Color glow = new Color(1f, 0.85f, 0.52f, (11 - i) * intensity);
                Strip(mesh, fill, i, 0, glow, glow);
            }
        }

        Strip(mesh, area.width, 0, 0, new Color32(22, 30, 42, 170), new Color32(9, 16, 27, 203));

        if (_shrine && fill > 0)
        {
            Strip(mesh, fill, 0, 0, new Color32(210, 138, 64, 255), new Color32(255, 239, 185, 255));
        }
        else if (fill > 0)
        {
            Color left = _ratio <= 0.25f ? new Color32(209, 86, 75, 255) :
                _ratio <= 0.5f ? new Color32(220, 155, 86, 255) : new Color32(126, 173, 148, 255);
            Color right = _ratio <= 0.25f ? new Color32(255, 165, 144, 255) :
                _ratio <= 0.5f ? new Color32(255, 230, 172, 255) : new Color32(193, 244, 203, 255);
            Strip(mesh, fill, 0, 0, left, right);
        }
    }

    private void Strip(VertexHelper mesh, float width, float spread, float offset, Color left, Color right)
    {
        Rect area = rectTransform.rect;
        float x = area.xMin - spread;
        float end = area.xMin + width + spread;
        float bottom = area.yMin + offset - spread;
        float top = area.yMax + offset + spread;
        int start = mesh.currentVertCount;
        mesh.AddVert(new Vector3(x, bottom), left, Vector2.zero);
        mesh.AddVert(new Vector3(x + 2, top), left, Vector2.zero);
        mesh.AddVert(new Vector3(end + 2, top), right, Vector2.zero);
        mesh.AddVert(new Vector3(end, bottom), right, Vector2.zero);
        mesh.AddTriangle(start, start + 1, start + 2);
        mesh.AddTriangle(start + 2, start + 3, start);
    }
}
