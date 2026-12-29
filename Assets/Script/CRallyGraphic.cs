using UnityEngine;
using UnityEngine.UI;

// One non-interactive canvas layer. Only the hall's simulation owns the destination.
[RequireComponent(typeof(CanvasRenderer))]
public sealed class CRallyGraphic : MaskableGraphic
{
    [System.Serializable]
    public sealed class CStyle
    {
        [Range(.1f, 2f), InspectorName("깃발 크기")] public float Flag = 1f;
        [Range(.1f, 2f), InspectorName("지면 표시 크기")] public float Ground = 1f;
        [Range(6, 30), InspectorName("점선 간격")] public float Spacing = 11;
        [Range(0, 120), InspectorName("점선 이동 속도")] public float Speed = 30;
        [Range(0, 2), InspectorName("발광 강도")] public float Glow = 1;
        public Texture2D Emblem;
    }

    private static readonly Color Gold = new(1, .83f, .48f);
    private static readonly Color Ivory = new(1, .96f, .8f);
    private static readonly Color Shadow = new(.035f, .045f, .11f, .8f);
    private CStyle _style;
    private CRecruitmentBuilding _hall;
    private Vector3 _lastPoint;
    private Vector2 _point, _start, _direction;
    private float _flagScale, _groundScale;
    private float _tilt, _pulse, _flow;
    private bool _outside, _link;
    private Color _theme;
    private VertexHelper _mesh;

    // The marker and building panel use the same canvas coordinates.
    internal float PanelOffset(Rect panel, Rect area)
    {
        float margin = _outside ? 44 * _flagScale : 52 * _groundScale;
        float width = Mathf.Max(margin, 82 * _flagScale);
        Rect marker = new(_point.x - margin - 8, _point.y - margin - 8,
            margin + width + 16, margin + 122 * _flagScale + 16);

        if (!panel.Overlaps(marker))
        {
            return 0;
        }

        float left = marker.xMin - panel.xMax;
        float right = marker.xMax - panel.xMin;
        bool fitsLeft = panel.xMin + left >= area.xMin;
        bool fitsRight = panel.xMax + right <= area.xMax;

        if (fitsLeft && (!fitsRight || -left <= right))
        {
            return left;
        }

        return fitsRight ? right : 0;
    }

    public override Texture mainTexture => _style?.Emblem != null ? _style.Emblem : Texture2D.whiteTexture;

    internal void Show(CRecruitmentBuilding hall, Camera view, CStyle style)
    {
        if (view == null)
        {
            enabled = false;
            return;
        }

        Vector3 world = hall.RallyPoint.Value;

        if (_hall != hall || world != _lastPoint)
        {
            _pulse = Time.unscaledTime;
            _lastPoint = world;
            _hall = hall;
        }

        _style = style;
        float zoom = view.TryGetComponent(out CRTSCameraController controller) ? controller.CurrentZoom : 1f;
        float scale = 1f / (1f + .75f * zoom);
        _flagScale = style.Flag * scale;
        _groundScale = style.Ground * scale;
        _theme = hall.BossDefinition != null ? hall.BossDefinition.PortraitTheme : Gold;
        _theme.a = 1;
        _flow = Mathf.Repeat(_flow + Time.unscaledDeltaTime * style.Speed, style.Spacing);
        Vector3 screen = view.WorldToScreenPoint(world);
        Vector3 source = view.WorldToScreenPoint(hall.transform.position);
        Rect frame = rectTransform.rect;
        Camera ui = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, source, ui, out _start);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screen, ui, out _point);
        _outside = screen.z < view.nearClipPlane || !view.pixelRect.Contains(screen) ||
            _point.y + 121 * _flagScale > frame.yMax;
        _link = source.z >= view.nearClipPlane && frame.Contains(_start);

        if (_outside)
        {
            Vector2 delta = _point - frame.center;

            if (screen.z < 0)
            {
                delta = -delta;
            }

            _direction = delta.sqrMagnitude > .001f ? delta.normalized : Vector2.down;
            float margin = 62 * Mathf.Max(1, _flagScale);
            Vector2 room = frame.size * .5f - Vector2.one * margin;
            float distance = Mathf.Min(room.x / Mathf.Max(.001f, Mathf.Abs(_direction.x)),
                room.y / Mathf.Max(.001f, Mathf.Abs(_direction.y)));
            _point = frame.center + _direction * distance;
        }
        else
        {
            _tilt = Mathf.Clamp(Mathf.Abs((view.transform.position - world).normalized.y), .24f, .78f);
        }

        SetVerticesDirty();
    }

    protected override void OnDisable()
    {
        _hall = null;
        base.OnDisable();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();

        if (_hall == null)
        {
            return;
        }

        _mesh = vh;

        if (_link)
        {
            DrawTrail();
        }

        if (_outside)
        {
            float size = 36 * _flagScale;
            float border = Mathf.Min(1, _flagScale);
            Oval(_point, size + 3 * border, 1, Shadow, Shadow);
            Oval(_point, size, 1, Gold, Gold);
            Color ink = new(.055f, .105f, .19f, .96f);
            Oval(_point, size - 2 * border, 1, ink, ink);
            Vector2 side = Vector2.Perpendicular(_direction) * border;
            Vector2 tip = _point + _direction * (size + 19 * border);
            Quad(tip, tip - _direction * (14 * border) + side * 11, tip - _direction * (10 * border),
                tip - _direction * (14 * border) - side * 11, Gold, Gold);
            Banner(_point + new Vector2(-.3f, -.65f) * size, .6f * _flagScale);
        }
        else
        {
            Ground();
            Banner(_point, 1.5f * _flagScale);
        }

        _mesh = null;
    }

    private void DrawTrail()
    {
        Vector2 delta = _point - _start;
        float length = delta.magnitude;
        float end = _outside ? 44 * _flagScale : 52 * _groundScale;

        if (length < end + 32)
        {
            return;
        }

        Vector2 bend = -Vector2.Perpendicular(delta.normalized) * Mathf.Min(78, length * .14f);
        Color tint = Color.Lerp(_theme, Ivory, .84f);
        float interval = Mathf.Max(6, _style.Spacing);

        for (float d = 24 + _flow; d < length - end; d += interval)
        {
            float t = d / length;
            Vector2 p = _start + delta * t + bend * (2 * t * (1 - t));
            Oval(p, 3.1f, 1, Shadow, Shadow, 8);
            Oval(p, 2, 1, tint, tint, 8);
        }

        for (float d = 78; d < length - end - 8; d += 155)
        {
            float t = d / length;
            Vector2 p = _start + delta * t + bend * (2 * t * (1 - t));
            Vector2 axis = (delta + bend * (2 - 4 * t)).normalized * 7;
            Vector2 side = Vector2.Perpendicular(axis);
            Line(p - axis + side, p, 6, Shadow);
            Line(p - axis - side, p, 6, Shadow);
            Line(p - axis + side, p, 3, Ivory);
            Line(p - axis - side, p, 3, Ivory);
        }
    }

    private void Ground()
    {
        float radius = 49 * _groundScale;
        Color light = Color.Lerp(_theme, Gold, .66f);
        light.a = Mathf.Clamp01(.8f * _style.Glow);
        Oval(_point, radius * 1.8f, _tilt, light, new Color(light.r, light.g, light.b, 0));
        Ring(radius, 5, Shadow);
        Ring(radius, 2.5f, Gold);
        Ring(radius * .82f, 1.2f, Ivory);
        float age = (Time.unscaledTime - _pulse) / .85f;

        if (age < 1)
        {
            Ring(radius * (1 + age * .7f), 2, new Color(1, .94f, .7f, 1 - age));
        }

        for (int i = 0; i < 4; i++)
        {
            Vector2 dir = Direction(i, 4);
            Vector2 center = _point + new Vector2(dir.x, dir.y * _tilt) * radius;
            float detail = Mathf.Min(1, _groundScale);
            Vector2 side = Vector2.Perpendicular(dir) * (4 * detail);
            Quad(center + dir * (7 * detail), center + side, center - dir * (7 * detail), center - side, Ivory, Gold);
        }
    }

    private void Banner(Vector2 p, float scale)
    {
        float wave = Mathf.Sin(Time.unscaledTime * 2) * 2;
        float sign = p.x + scale * 54 > rectTransform.rect.xMax ? -1 : 1;
        Vector2 V(float x, float y) => p + new Vector2(x * sign, y) * scale;
        Vector2 top = V(0, 73);
        Line(p, top, scale * 5, Shadow);
        Line(p, top, scale * 2.4f, Gold);
        Quad(V(0, 80), V(4, 74), V(0, 68), V(-4, 74), Ivory, Gold);
        Vector2 a = V(1, 69), b = V(25, 65 + wave * .5f), c = V(53, 58 + wave);
        Vector2 d = V(25, 47 + wave * .5f), e = V(1, 39);
        Color dark = Color.Lerp(_theme, new Color(.04f,.065f,.14f), .58f);
        Color bright = Color.Lerp(_theme, Color.white, .21f);
        Quad(a, e, d, b, dark, bright);
        Quad(b, d, c, c, bright, dark);
        Line(a, b, scale * 1.6f, Gold);
        Line(b, c, scale * 1.6f, Gold);
        Line(c, d, scale * 1.6f, Gold);
        Line(d, e, scale * 1.6f, Gold);

        if (_style.Emblem != null)
        {
            // Crop the white rabbit inside BossMarker, leaving its original border out.
            int n = _mesh.currentVertCount;
            _mesh.AddVert(V(6, 47), Color.white, new Vector2(.25f, .26f));
            _mesh.AddVert(V(6, 67), Color.white, new Vector2(.25f, .79f));
            _mesh.AddVert(V(22, 67), Color.white, new Vector2(.75f, .79f));
            _mesh.AddVert(V(22, 47), Color.white, new Vector2(.75f, .26f));
            Indices(n);
        }
    }

    private static Vector2 Direction(int index, int count)
    {
        float angle = index * (Mathf.PI * 2 / count);
        return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
    }

    private void Ring(float radius, float width, Color tint)
    {
        width *= Mathf.Min(1, _groundScale);
        Vector2 previous = Vector2.right;

        for (int i = 1; i <= 64; i++)
        {
            Vector2 next = Direction(i, 64);
            next.y *= _tilt;
            Quad(_point + previous * (radius - width), _point + previous * (radius + width),
                _point + next * (radius + width), _point + next * (radius - width), tint, tint);
            previous = next;
        }
    }

    private void Oval(Vector2 center, float radius, float tilt, Color inner, Color outer, int sides = 48)
    {
        int first = _mesh.currentVertCount;
        Vertex(center, inner);

        for (int i = 0; i <= sides; i++)
        {
            Vector2 dir = Direction(i, sides);
            Vertex(center + new Vector2(dir.x, dir.y * tilt) * radius, outer);

            if (i > 0)
            {
                _mesh.AddTriangle(first, first + i, first + i + 1);
            }
        }
    }

    private void Line(Vector2 a, Vector2 b, float width, Color tint)
    {
        Vector2 offset = Vector2.Perpendicular((b - a).normalized) * (.5f * width);
        Quad(a - offset, a + offset, b + offset, b - offset, tint, tint);
    }

    private void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color start, Color end)
    {
        int n = _mesh.currentVertCount;
        Vertex(a, start);
        Vertex(b, start);
        Vertex(c, end);
        Vertex(d, end);
        Indices(n);
    }

    private void Vertex(Vector2 point, Color tint)
    {
        // Solid fill samples the white center of the rabbit emblem.
        _mesh.AddVert(point, tint, new Vector2(.5f, .4f));
    }

    private void Indices(int n)
    {
        _mesh.AddTriangle(n, n + 1, n + 2);
        _mesh.AddTriangle(n, n + 2, n + 3);
    }
}
