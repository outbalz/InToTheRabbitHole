using UnityEngine;
using UnityEngine.UI;

// One UI mesh behind the lettering. The same seed and real-time clock on both
// sides of the scene cut keep each mote on its path while simulation is paused.
[RequireComponent(typeof(CanvasRenderer))]
public sealed class CLoadingDust : MaskableGraphic
{
    [Range(0, 300)] public int Count = 124;
    [Range(.1f, 2f), Tooltip("입자와 빛 번짐의 크기 배율입니다. 1은 기존 크기입니다.")]
    public float SizeMultiplier = .4f;
    [Range(0, 2)] public float Brightness = 1f;
    [Range(.25f, 3)] public float DriftSpeed = 1f;
    public Color Warm = new Color32(255, 202, 126, 255);
    public Color Cool = new Color32(176, 218, 255, 255);

    private struct SMote
    {
        public Vector2 Position;
        public float Phase, Lifetime, Size, Opacity;
    }

    private const int Sides = 12;
    private static readonly Vector2[] Circle = CreateCircle();
    private SMote[] _motes;
    private float _elapsed;

    private static Vector2[] CreateCircle()
    {
        Vector2[] points = new Vector2[Sides];

        for (int i = 0; i < Sides; i++)
        {
            float angle = i * (2 * Mathf.PI / Sides);
            points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }

        return points;
    }

    private void Update()
    {
        SetTime((float)(Time.realtimeSinceStartupAsDouble % 36000));
    }

    private void SetTime(float seconds)
    {
        _elapsed = seconds;
        SetVerticesDirty();
    }

    private void Seed(int count)
    {
        System.Random random = new(37);
        float Next() => (float)random.NextDouble();
        _motes = new SMote[count];

        for (int i = 0; i < count; i++)
        {
            float size = Next();
            _motes[i] = new SMote
            {
                Position = new Vector2(Next(), Next() * 1.1f - .1f),
                Phase = Next(),
                Lifetime = 5 + Next() * 6,
                Size = .65f + 1.9f * size * size * size,
                Opacity = .26f + .68f * Next()
            };
        }
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        int count = Mathf.Clamp(Count, 0, 300);

        if (_motes == null || _motes.Length != count)
        {
            Seed(count);
        }

        Rect rect = rectTransform.rect;
        float scale = Mathf.Min(rect.width / 1920, rect.height / 1080);
        float particleScale = scale * SizeMultiplier;

        for (int i = 0; i < count; i++)
        {
            SMote mote = _motes[i];
            float age = Mathf.Repeat(mote.Phase + _elapsed * DriftSpeed / mote.Lifetime, 1);
            float fade = Mathf.SmoothStep(0, 1, Mathf.Min(age, 1 - age) / .3f);
            float pulse = .82f + .18f * Mathf.Cos(age * 12.57f + i);
            Vector2 p = rect.min + Vector2.Scale(mote.Position, rect.size)
                + scale * new Vector2(19 * age + 5 * Mathf.Sin(age * 6.28f + i), 115 * age);
            Color tint = (i % 3 == 0 ? Cool : Warm) * color;
            tint.a *= Mathf.Clamp01(Brightness * fade * pulse * mote.Opacity);
            float radius = particleScale * mote.Size;
            int center = mesh.currentVertCount;
            mesh.AddVert(p, tint, Vector2.zero);
            AddRing(mesh, p, radius * .74f, tint, center);
            tint.a *= .25f;
            AddRing(mesh, p, radius + 1.35f * particleScale, tint, center);
            tint.a *= .42f;
            AddRing(mesh, p, radius * 2 + 3 * particleScale, tint, center);
            tint.a = 0;
            AddRing(mesh, p, radius * 4 + 10 * particleScale, tint, center);
        }
    }

    private static void AddRing(VertexHelper mesh, Vector2 p, float radius, Color tint, int center)
    {
        int start = mesh.currentVertCount;

        foreach (Vector2 offset in Circle)
        {
            mesh.AddVert(p + offset * radius, tint, Vector2.zero);
        }

        for (int i = 0; i < Sides; i++)
        {
            int a = start + i;
            int b = start + (i + 1) % Sides;

            if (start == center + 1)
            {
                mesh.AddTriangle(center, b, a);
            }
            else
            {
                mesh.AddTriangle(a - Sides, b, a);
                mesh.AddTriangle(a - Sides, b - Sides, b);
            }
        }
    }
}
