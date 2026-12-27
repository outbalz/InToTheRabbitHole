using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Shared world-space layers. No emitter, light or coroutine per affected unit.
public sealed class CCombatParticles : MonoBehaviour
{
    private static CCombatParticles _active;
    private ParticleSystem _stars, _motes, _marks, _halos, _guards;
    private readonly Dictionary<CUnitManager, int> _protected = new();
    private readonly List<CUnitManager> _expired = new();
    private ParticleSystem.Particle[] _rings = new ParticleSystem.Particle[128];

    private static CCombatParticles Active
    {
        get
        {
            if (_active == null)
            {
                _active = new GameObject("Combat particles").AddComponent<CCombatParticles>();
            }

            return _active;
        }
    }

    private void Awake()
    {
        _stars = Layer("Recovery", "StudyStar", false);
        _motes = Layer("Cinders and spores", "StudyEmber", false);
        _marks = Layer("Control", "StudySegments", true);
        _halos = Layer("Impact", "StudyHalo", true);
        _guards = Layer("Barrier", "StudySegments", true, false);
    }

    private ParticleSystem Layer(string label, string material, bool ground, bool fade = true)
    {
        GameObject child = new(label);
        child.transform.SetParent(transform, false);
        ParticleSystem system = child.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = system.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 1024;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        ParticleSystem.EmissionModule emission = system.emission;
        emission.enabled = false;
        ParticleSystem.ShapeModule shape = system.shape;
        shape.enabled = false;
        ParticleSystemRenderer view = child.GetComponent<ParticleSystemRenderer>();
        view.renderMode = ground ? ParticleSystemRenderMode.HorizontalBillboard : ParticleSystemRenderMode.Billboard;
        view.maxParticleSize = 2;
        view.shadowCastingMode = ShadowCastingMode.Off;
        view.receiveShadows = false;
        view.sharedMaterial = Resources.Load<Material>(material);

        if (fade)
        {
            ParticleSystem.ColorOverLifetimeModule tint = system.colorOverLifetime;
            Gradient gradient = new();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .1f),
                    new GradientAlphaKey(.8f, .48f), new GradientAlphaKey(0, 1) });
            tint.enabled = true;
            tint.color = gradient;
        }

        system.Play();
        return system;
    }

    private static void Emit(ParticleSystem layer, Vector3 position, Vector3 velocity, Color color,
        float size, float life, float rotation = 0, float spin = 0)
    {
        layer.Emit(new ParticleSystem.EmitParams
        {
            position = position, velocity = velocity, startColor = color, startSize = size,
            startLifetime = life, rotation = rotation, angularVelocity = spin
        }, 1);
    }

    internal static void Heal(CUnitManager unit)
    {
        Vector3 center = unit.transform.position;
        Vector3 side = Vector3.right * ((unit.GetInstanceID() & 2) == 0 ? .34f : -.34f);
        Color mint = new(.055f, 1f, .6f, 1f);
        Emit(Active._motes, center + side + Vector3.up * .34f, Vector3.up * .72f, mint * .72f, .43f, .72f);
        Emit(Active._stars, center + side + Vector3.up * .34f, Vector3.up * .72f, mint, .245f, .72f, 0);
        Emit(Active._stars, center - side + Vector3.up * .18f, Vector3.up * .55f, mint, .16f, .55f, 0);
    }

    internal static void Barrier(CUnitManager unit)
    {
        Active._protected[unit] = unit.SpawnVersion;
    }

    private void LateUpdate()
    {
        if (_protected.Count == 0)
        {
            return;
        }

        if (_protected.Count > _rings.Length)
        {
            System.Array.Resize(ref _rings, Mathf.NextPowerOfTwo(_protected.Count));
            ParticleSystem.MainModule main = _guards.main;
            main.maxParticles = _rings.Length;
        }

        int count = 0;

        foreach (KeyValuePair<CUnitManager, int> entry in _protected)
        {
            CUnitManager unit = entry.Key;

            if (unit == null || !unit.isActiveAndEnabled || !unit.IsAlive ||
                unit.SpawnVersion != entry.Value || !unit.Stats.HasBarrier)
            {
                _expired.Add(unit);
                continue;
            }

            float phase = Time.time * 2 + (unit.GetInstanceID() & 15);
            _rings[count++] = new ParticleSystem.Particle
            {
                position = unit.transform.position + Vector3.up * (.21f + .045f * Mathf.Sin(phase)),
                startColor = new Color(.18f, .75f, 1f, .7f),
                startSize = unit.Role == EUnitNavigationRole.Leader ? 1.22f : .82f,
                rotation = phase * 16, startLifetime = 1, remainingLifetime = 1
            };
        }

        foreach (CUnitManager unit in _expired)
        {
            _protected.Remove(unit);
        }

        _expired.Clear();
        _guards.SetParticles(_rings, count);
    }

    internal static void Medicine(Vector3 center, float radius)
    {
        Emit(Active._halos, center + Vector3.up * .065f, Vector3.zero,
            new Color(.1f, 1, .55f, .24f), radius * 2, .86f);
    }

    internal static void Control(Vector3 center, float radius, int tick)
    {
        Vector3 floor = center + Vector3.up * .085f;
        Emit(Active._marks, floor, Vector3.zero, new Color(1, .58f, .15f, .78f),
            radius * 2, .42f, tick * 7, 28);

        if (tick == 0)
        {
            Emit(Active._halos, floor, Vector3.zero, new Color(1, .36f, .12f, .44f), radius * 2, .36f);
        }
    }

    internal static void Scatter(Vector3 center, float radius, int step, bool spores = false)
    {
        int count = spores ? 5 : 18;
        Color tint = spores ? new Color(.54f, 1, .32f, .7f) : new Color(1, .34f, .04f, .93f);
        Vector3 floor = center + Vector3.up * .065f;
        Emit(Active._halos, floor, Vector3.zero, tint * (spores ? .43f : .68f), radius * 2, spores ? .42f : 1.12f);

        for (int i = 0; i < count; i++)
        {
            float angle = i * 2.4f + step * 1.17f;
            Vector3 direction = new(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            float speed = .3f + i % 5 * .15f;
            Vector3 point = floor + direction * (radius * Mathf.Sqrt((i + .5f) / count));
            Color light = spores ? tint : Color.Lerp(tint, new Color(1, .78f, .18f, 1), i % 4 * .28f);
            Emit(Active._motes, point, Vector3.up * speed + direction * .12f, light,
                spores ? .26f : .25f + .21f * speed, spores ? .7f : .68f + .59f * speed);
        }
    }

    internal static void Blast(Vector3 center, float radius)
    {
        Vector3 floor = center + Vector3.up * .1f;
        Emit(Active._halos, floor, Vector3.zero, new Color(1, .68f, .22f, .85f), radius * 2, .32f);

        for (int i = 0; i < 22; i++)
        {
            float angle = i * 2 * Mathf.PI / 22;
            Vector3 outward = new(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            Emit(Active._motes, floor + outward * radius * .2f, outward * radius * 2 + Vector3.up * (i % 4),
                new Color(1, .48f, .12f, 1), .48f, .4f);
        }
    }
}
