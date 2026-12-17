using UnityEngine;

internal enum EBuildingEffect
{
    Build, Upgrade, Demolish
}

public sealed partial class CVillageConstruction
{
    [Header("건물 작업 효과")]
    [SerializeField] private ParticleSystem _constructionDust;
    [SerializeField] private ParticleSystem _upgradeStars;
    [SerializeField] private ParticleSystem _demolitionChips;
    [SerializeField, Range(0, 48)] private int _buildDustCount = 18;
    [SerializeField, Range(0, 48)] private int _upgradeStarCount = 16;
    [SerializeField, Range(0, 48)] private int _demolitionDustCount = 28;
    [SerializeField, Range(0, 48)] private int _chipCount = 14;

    [SerializeField, Range(0.5f, 2f)] private float _dustSizeScale = 1.55f;
    [SerializeField, Range(0.5f, 2f)] private float _dustDurationScale = 1.55f;
    [SerializeField, Range(0.45f, 1.5f)] private float _groundDustLifetime = 0.9f;
    [SerializeField, Range(0f, 1f)] private float _groundDustOpacity = 0.64f;
    private float DustTiming => 0.5f * (_dustDurationScale / 1.55f);
    internal float DustLifetime => 0.8f * DustTiming;

    [SerializeField, Range(0.2f, 0.45f)] private float _dustCoverTime = 0.32f;

    private void InitializeDustRenderer()
    {
        if (_constructionDust == null || !_constructionDust.TryGetComponent(out ParticleSystemRenderer renderer))
        {
            return;
        }

        // URP interpolates adjacent tiles using TEXCOORD0.zw and TEXCOORD1.x.
        if (renderer.sharedMaterial == null || !renderer.sharedMaterial.IsKeywordEnabled("_FLIPBOOKBLENDING_ON"))
        {
            return;
        }

        System.Collections.Generic.List<ParticleSystemVertexStream> streams = new();
        renderer.GetActiveVertexStreams(streams);

        if (!streams.Contains(ParticleSystemVertexStream.UV2))
        {
            streams.Add(ParticleSystemVertexStream.UV2);
        }

        if (!streams.Contains(ParticleSystemVertexStream.AnimBlend))
        {
            streams.Add(ParticleSystemVertexStream.AnimBlend);
        }

        renderer.SetActiveVertexStreams(streams);
    }

    // Project the building extents onto the camera plane so the roof and facade
    // disappear together, even when looking down at a tall watchtower.
    internal float CoverWithDust(BoxCollider plot, Bounds bounds, EBuildingEffect effect)
    {
        bool demolition = effect == EBuildingEffect.Demolish;
        int count = demolition ? _demolitionDustCount : _buildDustCount;

        if (_constructionDust == null || !_constructionDust.gameObject.activeInHierarchy)
        {
            return 0f;
        }

        // The low layer uses the same fade curve but outlasts the facade cloud.
        PlayBuildingEffect(plot, demolition ? EBuildingEffect.Demolish : EBuildingEffect.Build);

        if (count <= 0 || _view == null)
        {
            return 0f;
        }

        Transform cameraTransform = _view.transform;
        Vector3 facing = (cameraTransform.position - bounds.center).normalized;
        Vector3 right = cameraTransform.right;
        Vector3 up = cameraTransform.up;
        Vector3 half = bounds.extents;

        float Extent(Vector3 axis) => Mathf.Abs(axis.x) * half.x + Mathf.Abs(axis.y) * half.y + Mathf.Abs(axis.z) * half.z;

        float width = Mathf.Max(0.75f, Extent(right));
        float height = Mathf.Max(0.75f, Extent(up));
        float depth = Extent(facing);
        float size = Mathf.Clamp(Mathf.Min(width, height) * 1.55f, 1.7f, 4.5f) * _dustSizeScale;
        float life = DustLifetime;
        int clouds = Mathf.Clamp(count * (demolition ? 2 : 3) + Mathf.CeilToInt(5f * height / width), 12, 72);

        // Leave room for simultaneous upgrades without replacing another plot's dust.
        ParticleSystem.MainModule main = _constructionDust.main;
        int required = _constructionDust.particleCount + clouds;

        if (required > main.maxParticles && main.maxParticles < 4096)
        {
            main.maxParticles = Mathf.Min(4096, Mathf.NextPowerOfTwo(required));
        }

        for (int i = 0; i < clouds; i++)
        {
            // Keep the extra construction puffs in front of the emerging silhouette.
            float spread = !demolition && i < count ? 0.58f : 1f;
            float x = SampleEffect(-0.94f, 0.94f) * spread;
            float y = SampleEffect(-0.98f, 0.95f) * spread;
            Vector3 offset = right * (x * width) + up * (y * height);
            Color shade = Color.Lerp(new Color32(166, 137, 113, 255), new Color32(255, 230, 187, 255),
                Mathf.Clamp01(0.5f + y * 0.27f + SampleEffect(-0.17f, 0.17f)));
            // Align the dense part of the cloud with the facade at the model swap.
            // Higher puffs travel farther, converging on the bottom of the projected plot.
            float lifetime = life * SampleEffect(0.92f, 1.08f);
            float swapTime = life * _dustCoverTime;
            float drop = Mathf.Max(0.15f, height * (0.93f + y * 0.83f));
            Vector3 settle = Vector3.Slerp(Vector3.down, -up, 0.7f);
            Vector3 velocity = settle * (drop / (lifetime - swapTime)) + right * (x * 0.36f);
            Vector3 cover = bounds.center + offset * 0.83f + facing * (depth * SampleEffect(0.87f, 1.14f));

            _constructionDust.Emit(new ParticleSystem.EmitParams
            {
                position = cover - velocity * swapTime,
                velocity = velocity,
                startSize = size * SampleEffect(0.84f, 1.18f),
                startLifetime = lifetime,
                startColor = shade
            }, 1);
        }

        return life * _dustCoverTime;
    }

    // Separate from gameplay randomness so effects cannot change wave or reward rolls.
    private readonly System.Random _effectRandom = new();

    private float SampleEffect(float min, float max) => Mathf.Lerp(min, max, (float)_effectRandom.NextDouble());

    internal void PlayBuildingEffect(BoxCollider plot, EBuildingEffect effect)
    {
        bool upgrade = effect == EBuildingEffect.Upgrade;
        bool demolition = effect == EBuildingEffect.Demolish;
        ParticleSystem burst = upgrade ? _upgradeStars : _constructionDust;

        if (burst == null || plot == null)
        {
            return;
        }

        Transform marker = plot.transform;
        Vector3 center = marker.TransformPoint(plot.center);
        center.y = plot.transform.root.position.y + 0.15f;
        Vector3 half = plot.size * 0.5f;
        Vector3 right = marker.TransformVector(Vector3.right * half.x);
        Vector3 forward = marker.TransformVector(Vector3.forward * half.z);
        float height = Mathf.Clamp(plot.bounds.max.y - center.y, 1.5f, 8f);
        int count = upgrade ? _upgradeStarCount : demolition ? _demolitionDustCount : _buildDustCount;
        ParticleSystem.MainModule main = burst.main;
        float phase = SampleEffect(0, Mathf.PI * 2);

        for (int i = 0; i < count; i++)
        {
            float angle = phase + (i + SampleEffect(-0.3f, 0.3f)) * Mathf.PI * 2 / count;
            float x = Mathf.Cos(angle);
            float z = Mathf.Sin(angle);
            Vector3 rim = (right * x + forward * z) / Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
            float radius = demolition ? SampleEffect(0.1f, 0.95f) : upgrade ? SampleEffect(0.78f, 1f) : SampleEffect(0.93f, 1.08f);
            float rise = upgrade ? height * SampleEffect(0.1f, 0.9f) : SampleEffect(0.08f, demolition ? 0.38f : 0.23f);
            ParticleSystem.EmitParams particle = new()
            {
                position = center + rim * radius + Vector3.up * rise
            };

            if (upgrade)
            {
                particle.velocity = Vector3.up * SampleEffect(1.5f, 3.3f);
            }
            else
            {
                float lifetime = _groundDustLifetime * SampleEffect(0.9f, 1.1f);
                particle.velocity = (rim.normalized * SampleEffect(0.35f, 0.85f) + Vector3.down * (rise + 0.12f)) / lifetime;
                float size = main.startSize.Evaluate(0f, SampleEffect(0f, 1f));
                particle.startSize = size * _dustSizeScale * (demolition ? 1.15f : 1f);
                particle.startLifetime = lifetime;
                Color dust = main.startColor.Evaluate(0f, SampleEffect(0f, 1f));
                Color tint = demolition ? new Color32(208, 169, 129, 235) :
                    new Color(1f, dust.g * 1.08f, dust.b * 1.1f, Mathf.Min(1f, dust.a * 1.42f));
                tint.a *= _groundDustOpacity;
                particle.startColor = tint;
            }

            burst.Emit(particle, 1);
        }

        if (!demolition || _demolitionChips == null)
        {
            return;
        }

        for (int i = 0; i < _chipCount; i++)
        {
            Vector3 scatter = right * SampleEffect(-0.7f, 0.7f) + forward * SampleEffect(-0.7f, 0.7f);
            _demolitionChips.Emit(new ParticleSystem.EmitParams
            {
                position = center + scatter,
                velocity = scatter.normalized * SampleEffect(0.5f, 1.9f) + Vector3.up * SampleEffect(1.3f, 3.4f)
            }, 1);
        }
    }
}
