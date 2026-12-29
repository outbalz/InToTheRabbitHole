using UnityEngine;

public sealed partial class CSoundManager
{
    // Seconds in FestivalOpening.wav, measured from the first lift whistle.
    // Each cue owns a separate flight. Both columns are in chronological order.
    private static readonly (double Lift, double Burst)[] Opening =
    {
        (0, 2), (4, 5.45), (5.37, 6.82), (5.6, 7.05), (6.25, 7.7),
        (7.25, 8.7), (8.1, 9.55), (8.95, 10.4), (11.1, 12.55), (14.85, 16.3)
    };

    private float _finalGain = 1;
    private bool _leavingResult;
    private AudioSource _anthem, _opening, _burst;
    private double _launchTime, _nextBurst, _nextLift;
    private bool _inFlight;
    private int _cueIndex, _location, _particleIndex;

    private double ThemeStart => _launchTime + Opening[0].Burst;
    internal double VictoryElapsed => _cueIndex == 0 ? -1 : AudioSettings.dspTime - ThemeStart;
    internal float VictoryResultFade => _bank.VictoryResultFade;
    private CVillageConstruction _village;
    private sealed class CRocket
    {
        public ParticleSystem Effect;
        public Vector3 Origin, Target;
        public double LastStep, End;
    }

    // At most three simultaneous flights during the opening.
    private readonly CRocket[] _rockets = new CRocket[3];
    private int _liftIndex;
    private readonly ParticleSystem[] _flowers = new ParticleSystem[5];
    private readonly System.Random _festivalRandom = new();

    private void UpdateFinalFade()
    {
        CUnitManager boss = _shrine != null && _shrine.AtMaximum && _shrine.AssaultSource != null
            ? _shrine.AssaultSource.LastBoss : null;
        float target = 1;

        if (boss != null)
        {
            float start = boss.Health.MaximumHealth * Mathf.Clamp(_bank.FinalFadePercent, 1, 100) * .01f;
            target = Mathf.Clamp01(boss.Health.CurrentHealth / Mathf.Max(.001f, start));
        }

        _finalGain = Mathf.Lerp(_finalGain, target, 1 - Mathf.Exp(-Time.unscaledDeltaTime / .12f));
    }

    private void BeginVictory()
    {
        _adaptive?.Tick(1, false, 0, true);
        _music.Stop();

        // Emit blocks new combat cues after victory. Let existing voices finish their tails.

        _anthem = CreateSource("Victory Theme", true);
        _opening = CreateSource("Festival Opening", false);
        _burst = CreateSource("Festival Burst", false);
        _anthem.clip = _bank.VictoryTheme;
        _opening.clip = _bank.FestivalOpening;
        _burst.clip = _bank.FestivalBurst;
        _launchTime = AudioSettings.dspTime + Mathf.Max(0, _bank.VictorySilence);
        _opening.PlayScheduled(_launchTime);
        _anthem.PlayScheduled(ThemeStart);
        ScheduleBurst(_launchTime + Opening[^1].Burst);
        _village = FindFirstObjectByType<CVillageConstruction>();
        for (int i = 0; i < _rockets.Length; i++)
        {
            _rockets[i] = new CRocket { Effect = PrepareFirework(_bank.LaunchEffect) };
        }

        for (int i = 0; i < _flowers.Length; i++)
        {
            _flowers[i] = PrepareFirework(_bank.BurstEffect);
        }
    }

    private void ScheduleBurst(double previous)
    {
        float spacing = BurstInterval();
        _nextBurst = previous + spacing;
        _nextLift = _nextBurst - Mathf.Min(1.45f, spacing * .9f);
        _inFlight = false;
    }

    private float BurstInterval()
    {
        Vector2 range = _bank.FireworkInterval;
        float min = Mathf.Max(.5f, range.x);
        return Mathf.Lerp(min, Mathf.Max(min, range.y), (float)_festivalRandom.NextDouble());
    }

    private void UpdateVictory()
    {
        if (_leavingResult)
        {
            return;
        }

        if (_anthem == null)
        {
            BeginVictory();
        }

        _anthem.volume = _musicVolume;
        _opening.volume = _burst.volume = _effectsVolume * _bank.FireworkVolume;
        double now = AudioSettings.dspTime;
        double elapsed = now - _launchTime;

        while (_cueIndex < Opening.Length && elapsed >= Opening[_cueIndex].Burst)
        {
            if (_cueIndex < _liftIndex)
            {
                Arrive(_rockets[_cueIndex % _rockets.Length], elapsed - Opening[_cueIndex].Burst < .45);
            }
            else
            {
                _liftIndex++;
            }

            _cueIndex++;
        }

        while (_liftIndex < Opening.Length && elapsed >= Opening[_liftIndex].Lift)
        {
            Launch(_rockets[_liftIndex % _rockets.Length], now, _launchTime + Opening[_liftIndex].Burst);
            _liftIndex++;
        }

        for (int i = _cueIndex; i < _liftIndex; i++)
        {
            MoveRocket(_rockets[i % _rockets.Length], now);
        }

        if (!_inFlight && now >= _nextLift && now < _nextBurst)
        {
            _inFlight = true;
            Launch(_rockets[0], now, _nextBurst);

            if (_bank.FestivalLaunch != null)
            {
                _burst.PlayOneShot(_bank.FestivalLaunch, _bank.RepeatLaunchVolume);
            }
        }

        if (_inFlight && now < _nextBurst)
        {
            MoveRocket(_rockets[0], now);
        }

        if (now >= _nextBurst)
        {
            _burst.PlayOneShot(_burst.clip);
            if (_inFlight)
            {
                Arrive(_rockets[0], true);
            }
            else
            {
                Burst(FireworkPosition(out _));
            }

            ScheduleBurst(now);
        }
    }

    private Vector3 FireworkPosition(out Vector3 origin)
    {
        Vector3 center = _village != null ? _village.ShrineCenter : _shrine.transform.position;
        int side = _location++ % 2 == 0 ? -1 : 1;
        origin = center + Vector3.up * 3 + Vector3.right * side * 4;

        if (_village != null && _location % 3 != 1)
        {
            var buildings = _village.Buildings;
            int start = _festivalRandom.Next(buildings.Count);

            for (int i = 0; i < buildings.Count; i++)
            {
                CRecruitmentBuilding building = buildings[(start + i) % buildings.Count];

                if (building == null)
                {
                    continue;
                }

                Vector3 roof = building.transform.position + Vector3.up * 3;

                if (_view != null)
                {
                    Vector3 p = _view.WorldToViewportPoint(roof);

                    if (p.z <= 0 || p.y < 0 || p.y > .74f || (p.x - .5f) * side is < 0 or > .48f)
                    {
                        continue;
                    }
                }

                origin = roof;
                break;
            }
        }

        if (_view == null)
        {
            return origin + Vector3.up * 7;
        }

        // Keep the skyburst in the open margins of the results panel even at close zoom.
        Vector3 screen = _view.WorldToViewportPoint(origin);
        float depth = Mathf.Clamp(screen.z * .8f, 5, 65);
        float altitude = Mathf.Clamp(screen.y + .19f + .05f * _festivalRandom.Next(4), .36f, .85f);
        float x = .5f + side * (.34f + .02f * _festivalRandom.Next(4));

        Vector3 target = _view.ViewportToWorldPoint(new Vector3(x, altitude, depth));

        // Keep the burst in the margin, but launch directly below it in world space.
        origin = new Vector3(target.x, Mathf.Min(origin.y, target.y - 1f), target.z);
        return target;
    }

    private ParticleSystem PrepareFirework(GameObject prefab)
    {
        if (prefab == null)
        {
            return null;
        }

        GameObject holder = new("Festival VFX");
        holder.transform.SetParent(transform, false);
        holder.SetActive(false);
        GameObject instance = Instantiate(prefab, holder.transform);

        // Drive only the root particles. The prefab's timed explosion and auto-destroy
        // behaviours would duplicate the audio cues and stall at timeScale zero.
        foreach (MonoBehaviour script in instance.GetComponentsInChildren<MonoBehaviour>(true))
        {
            script.enabled = false;
        }

        foreach (Transform child in instance.transform)
        {
            child.gameObject.SetActive(false);
        }

        ParticleSystem effect = instance.GetComponent<ParticleSystem>();
        var sub = effect.subEmitters;
        sub.enabled = false;
        var main = effect.main;
        main.useUnscaledTime = true;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        main.stopAction = ParticleSystemStopAction.None;
        main.playOnAwake = false;
        main.loop = false;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        var limit = effect.limitVelocityOverLifetime;
        limit.enabled = false;
        holder.SetActive(true);
        return effect;
    }

    private void Launch(CRocket rocket, double now, double arrival)
    {
        rocket.Target = FireworkPosition(out rocket.Origin);
        rocket.LastStep = now;
        rocket.End = arrival;
        ParticleSystem effect = rocket.Effect;
        if (effect == null)
        {
            return;
        }

        effect.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        effect.transform.SetPositionAndRotation(rocket.Origin, Quaternion.identity);
        effect.transform.localScale = Vector3.one;
        // Bypass the rotated cone and drive the trail head on the audio clock.
        var shape = effect.shape;
        shape.enabled = false;
        var emission = effect.emission;
        emission.enabled = false;
        var main = effect.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = 0;
        float duration = (float)(arrival - now);
        effect.Play(false);
        effect.Emit(new ParticleSystem.EmitParams
        {
            position = rocket.Origin,
            velocity = (rocket.Target - rocket.Origin) / duration,
            startLifetime = duration + .1f,
            startSize = Mathf.Clamp(Vector3.Distance(rocket.Target, rocket.Origin) * .035f / Mathf.Max(.1f, duration), .28f, .85f)
        }, 1);
        effect.Pause(false);
    }

    private void MoveRocket(CRocket rocket, double now)
    {
        if (rocket.Effect != null && now > rocket.LastStep)
        {
            // Advance the native trail together with the moving particle.
            rocket.Effect.Simulate((float)(now - rocket.LastStep), false, false, false);
            rocket.LastStep = now;
        }
    }

    private void Arrive(CRocket rocket, bool visible)
    {
        MoveRocket(rocket, rocket.End);
        rocket.Effect?.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (visible)
        {
            Burst(rocket.Target);
        }
    }

    private void Burst(Vector3 target)
    {
        ParticleSystem effect = _flowers[_particleIndex];
        _particleIndex = (_particleIndex + 1) % _flowers.Length;

        if (effect != null)
        {
            effect.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            effect.transform.position = target;
            float height = _view == null ? 65 : 2 * _view.WorldToViewportPoint(target).z *
                Mathf.Tan(_view.fieldOfView * Mathf.Deg2Rad * .5f);
            effect.transform.localScale = Vector3.one * height * (.010f + .001f * _festivalRandom.Next(3));
            var main = effect.main;
            main.startSize = 1.45f;
            main.startSpeed = 15;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.3f, 1.9f);
            main.startColor = Color.HSVToRGB((float)_festivalRandom.NextDouble(), .65f, 1);
            var color = effect.colorOverLifetime;
            color.enabled = false;
            var trails = effect.trails;
            trails.lifetime = .5f;
            effect.Play(false);
        }
    }

    internal void EndVictory()
    {
        if (_shrine == null || !_shrine.Cleared)
        {
            return;
        }

        _leavingResult = true;

        if (_anthem != null)
        {
            _anthem.Stop();
            _opening.Stop();
            _burst.Stop();
            foreach (CRocket rocket in _rockets)
            {
                rocket?.Effect?.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            }

            foreach (ParticleSystem effect in _flowers)
            {
                effect?.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }
    }
}
