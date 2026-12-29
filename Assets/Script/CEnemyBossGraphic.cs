using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasRenderer))]
public sealed class CEnemyBossGraphic : MaskableGraphic
{
    public enum EStyle { Portrait, Ring, Gauge, Arrow, Backdrop, Frame }

    [SerializeField] private EStyle _style;
    [SerializeField] private Texture2D _portrait;
    [SerializeField, Range(0, 1)] private float _ratio = .72f;
    [SerializeField] private Color _start = new Color32(177, 34, 57, 255);
    [SerializeField] private Color _middle = new Color32(244, 80, 73, 255);
    [SerializeField] private Color _end = new Color32(255, 172, 112, 255);
    public override Texture mainTexture => _portrait != null ? _portrait : Texture2D.whiteTexture;

    internal void SetPortrait(Texture2D portrait)
    {
        _portrait = portrait;
        SetMaterialDirty();
        SetVerticesDirty();
    }

    // Keep the lower silhouette inside the rim and let ears, crowns and gestures overlap its top.
    private void DrawPortrait(VertexHelper vh, Rect rect)
    {
        float diameter = Mathf.Min(rect.width, rect.height);
        float size = diameter * 1.46f;
        float offset = _portrait != null && _portrait.name == "CunningFox" ? .045f : 0f;
        Vector2 origin = rect.center + new Vector2(diameter * offset, -diameter * .5f);

        void Add(Vector2 point)
        {
            Vector2 uv = (point - origin) / size + Vector2.right * .5f;
            vh.AddVert(point, Color.white, uv);
        }

        Add(rect.center);

        for (int i = 0; i <= 40; i++)
        {
            float angle = Mathf.PI * i / 40;
            Add(rect.center + new Vector2(Mathf.Cos(angle), -Mathf.Sin(angle)) * (diameter * .5f));

            if (i > 0)
            {
                vh.AddTriangle(0, i, i + 1);
            }
        }

        int first = vh.currentVertCount;
        Vector2 left = new Vector2(origin.x - size * .5f, rect.center.y);
        Vector2 top = new Vector2(left.x, origin.y + size);
        Add(left);
        Add(top);
        Add(top + Vector2.right * size);
        Add(left + Vector2.right * size);
        vh.AddTriangle(first, first + 1, first + 2);
        vh.AddTriangle(first, first + 2, first + 3);
    }

    internal void SetRatio(float ratio)
    {
        _ratio = ratio;
        SetVerticesDirty();
    }

    private void Strip(VertexHelper vh, Rect r, float a, float b, float pad, float offset, Color left, Color right)
    {
        float slant = r.height * .14f;
        float x = r.xMin + r.width * a - pad;
        float end = r.xMin + r.width * b + pad;
        float low = r.yMin - pad + offset;
        float high = r.yMax + pad + offset;
        int k = vh.currentVertCount;
        vh.AddVert(new Vector2(x - slant, low), left, Vector2.zero);
        vh.AddVert(new Vector2(x + slant, high), left, Vector2.zero);
        vh.AddVert(new Vector2(end + slant, high), right, Vector2.zero);
        vh.AddVert(new Vector2(end - slant, low), right, Vector2.zero);
        vh.AddTriangle(k, k + 1, k + 2);
        vh.AddTriangle(k, k + 2, k + 3);
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = rectTransform.rect;
        Color shadow = new Color(.04f,.015f,.06f,.85f);

        if (_style == EStyle.Gauge)
        {
            for (int i = 6; i > 0; i--)
            {
                Color ink = new Color(.06f,.03f,.09f,.09f);
                Strip(vh, r, 0, 1, i, -2, ink, ink);
            }

            Strip(vh, r, 0, 1, 0, 0, shadow, shadow);

            if (_ratio > 0)
            {
                Strip(vh, r, 0, .64f * _ratio, 0, 0, _start, _middle);
                Strip(vh, r, .64f * _ratio, _ratio, 0, 0, _middle, _end);
                Color glint = new Color(1,.83f,.62f,.57f);
                Strip(vh, new Rect(r.xMin + r.height * .12f,r.yMax - 1.5f,r.width,1.5f),0,_ratio,0,0,glint,glint);
            }

            if (r.width > 110)
            {
                Color line = new Color(.12f,.04f,.08f,.55f);

                for (int i = 1; i < 4; i++)
                {
                    Strip(vh, r, i * .25f, i * .25f + 2 / r.width, 0, 0, line, line);
                }
            }

            return;
        }

        if (_style == EStyle.Arrow)
        {
            vh.AddVert(new Vector2(r.center.x,r.yMax),new Color32(255,244,198,255),Vector2.zero);
            vh.AddVert(new Vector2(r.xMax,r.yMin),_middle,Vector2.zero);
            vh.AddVert(new Vector2(r.center.x,r.yMin + r.height * .32f),_end,Vector2.zero);
            vh.AddVert(new Vector2(r.xMin,r.yMin),_middle,Vector2.zero);
            vh.AddTriangle(0,1,2);
            vh.AddTriangle(0,2,3);
            return;
        }

        bool backdrop = _style == EStyle.Backdrop;
        bool ring = _style == EStyle.Ring;
        if (_style == EStyle.Portrait)
        {
            DrawPortrait(vh, r);
            return;
        }

        Vector2 uv = new Vector2(.5f,.5f);
        Vector2 radius = r.size * .5f;
        Vector2 inner = backdrop ? radius : radius - Vector2.one * (ring ? 4 : 3);
        vh.AddVert(r.center, backdrop ? color : Color.white, uv);

        for (int i = 0; i <= 80; i++)
        {
            float a = i * (Mathf.PI * 2 / 80);
            Vector2 dir = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
            int k = vh.currentVertCount;
            vh.AddVert(r.center + Vector2.Scale(dir, inner), backdrop ? Color.clear : Color.white, uv + dir * .5f);

            if (i > 0 && backdrop)
            {
                vh.AddTriangle(0, k - 1, k);
            }

            if (backdrop)
            {
                continue;
            }

            Color rim = ring ? (i <= 80 * _ratio ? new Color32(255,134,104,255) : new Color32(58,29,37,255))
                : Color.Lerp(new Color32(130,52,35,255),new Color32(255,234,173,255),.5f + .34f * (dir.y - dir.x));
            vh.AddVert(r.center + Vector2.Scale(dir,inner),rim,uv);
            vh.AddVert(r.center + Vector2.Scale(dir,radius),rim,uv);

            if (i > 0)
            {
                vh.AddTriangle(k-2,k-1,k+1);
                vh.AddTriangle(k+1,k-1,k+2);
            }
        }
    }
}
