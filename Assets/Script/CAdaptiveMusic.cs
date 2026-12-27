using UnityEngine;

// DSP time keeps the stems aligned. Combat rates only advance with simulation time.
internal sealed class CAdaptiveMusic : System.IDisposable
{
    private readonly SOSoundBank _bank;
    private readonly CDeck[] _decks;
    private int _current;
    private int _song;
    private float _level;
    private float _kills;
    private float _losses;
    private int _down;
    internal float Intensity { get; private set; }

    internal CAdaptiveMusic(SOSoundBank bank, Transform parent)
    {
        _bank = bank;
        _decks = new[] { new CDeck(parent), new CDeck(parent) };
        CUnitHealth.EnemyDefeated += Kill;
        CUnitHealth.AllyDown += Loss;
    }

    private void Kill(CUnitManager enemy) => _kills++;
    private void Loss() => _down++;

    public void Dispose()
    {
        CUnitHealth.EnemyDefeated -= Kill;
        CUnitHealth.AllyDown -= Loss;

        foreach (CDeck deck in _decks)
        {
            deck.Stop();
            Object.Destroy(deck.Root);
        }
    }

    private int Survivors()
    {
        CNavigationScheduler map = CPathableGridHandler.HasInstance ? CPathableGridHandler.Instance.Navigation : null;
        int count = 0;

        if (map != null)
        {
            foreach (CUnitManager unit in map.RegisteredUnits)
            {
                if (unit != null && unit.IsAlive && unit.Role != EUnitNavigationRole.Enemy)
                {
                    count++;
                }
            }
        }

        return count;
    }

    internal void Sample(float dt, bool boss, int survivors)
    {
        float seconds = Mathf.Max(1, _bank.MemorySeconds);
        float decay = Mathf.Exp(-dt / seconds);
        _kills *= decay;
        _losses *= decay;

        if (_down > 0)
        {
            _losses += (float)_down / (survivors + _down);
            _down = 0;
        }

        float offense = Mathf.Clamp01(_kills * 60 / (seconds * Mathf.Max(1, _bank.KillsPerMinute)));
        float pressure = Mathf.Clamp01(_losses / Mathf.Max(.01f, _bank.LossFraction));
        float target = Mathf.Lerp(offense, pressure, _bank.LossWeight);
        target = Mathf.Clamp01(target * (boss ? _bank.BossMultiplier : 1));
        float response = target > Intensity ? _bank.RiseSeconds : _bank.ReleaseSeconds;
        Intensity = Mathf.Lerp(Intensity, target, 1 - Mathf.Exp(-dt / Mathf.Max(.1f, response)));
    }

    internal void Tick(int level, bool boss, float volume, bool stop)
    {
        if (stop)
        {
            foreach (CDeck deck in _decks)
            {
                deck.Stop();
            }

            return;
        }

        Sample(Time.deltaTime, boss, _down > 0 ? Survivors() : 0);
        double now = AudioSettings.dspTime;
        CDeck current = _decks[_current];
        CDeck next = _decks[1 - _current];
        float overlap = Mathf.Clamp(_bank.CrossfadeSeconds, 2, 25);

        if (!current.Active)
        {
            current.Start(_bank.Songs[_song], now + .4, 0, overlap);
            _level = level;
        }

        if (!next.Active && now >= current.End - current.Overlap - 1)
        {
            _song = (_song + 1) % _bank.Songs.Length;
            next.Start(_bank.Songs[_song], System.Math.Max(now + .1, current.End - current.Overlap),
                current.Overlap, overlap);
        }

        if (now >= current.End)
        {
            current.Stop();
            _current = 1 - _current;
        }

        _level = Mathf.Lerp(_level, level, 1 - Mathf.Exp(-Time.deltaTime / 2));
        float growth = Mathf.Clamp01((_level - 1) / 19);

        foreach (CDeck deck in _decks)
        {
            if (deck.Active)
            {
                deck.Mix(now, growth, Intensity, volume);
            }
        }
    }

    private static float Smooth(float x) => Mathf.SmoothStep(0, 1, x);

    private sealed class CDeck
    {
        private static readonly float[] Delay = { 0, .1f, .27f, .56f, .65f, .65f };
        internal readonly GameObject Root = new("BGM");
        private readonly AudioSource[] _sources = new AudioSource[6];
        private readonly AudioHighPassFilter[] _high = new AudioHighPassFilter[6];
        private readonly AudioLowPassFilter[] _low = new AudioLowPassFilter[6];
        private readonly CMusicWidth[] _width = new CMusicWidth[6];
        private readonly float[] _mix = new float[6];
        private SOSoundBank.CSong _track;
        private double _start;
        private float _intro;
        internal double End { get; private set; }
        internal float Overlap { get; private set; }
        internal bool Active => _track != null;

        internal CDeck(Transform parent)
        {
            Root.transform.SetParent(parent, false);

            for (int i = 0; i < 6; i++)
            {
                GameObject layer = new("Layer " + i);
                layer.transform.SetParent(Root.transform, false);
                AudioSource source = layer.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.priority = 10;
                source.loop = i >= 4;
                _sources[i] = source;
                _high[i] = layer.AddComponent<AudioHighPassFilter>();
                _low[i] = layer.AddComponent<AudioLowPassFilter>();
                _width[i] = layer.AddComponent<CMusicWidth>();
            }
        }

        internal void Start(SOSoundBank.CSong song, double start, float intro, float overlap)
        {
            _track = song;
            Root.name = song.Name;
            _start = start;
            _intro = intro;
            Overlap = overlap;
            End = start + song.Layers[0].length - song.Trim;

            for (int i = 0; i < 6; i++)
            {
                AudioSource source = _sources[i];
                source.clip = song.Layers[i];
                source.volume = 0;
                source.PlayScheduled(start);
                source.SetScheduledEndTime(End);
            }
        }

        internal void Stop()
        {
            if (!Active)
            {
                return;
            }

            foreach (AudioSource source in _sources)
            {
                source.Stop();
                source.clip = null;
            }

            _track = null;
        }

        private static float Envelope(float time, float length, int i)
        {
            float x = Mathf.Clamp01(time / (length * (1 - Delay[i])));
            float bridge = i == 0 ? Mathf.Sin(Mathf.PI * x) : 0;
            return Mathf.Sin(Mathf.PI * .5f * Smooth(x)) * (1 + .54f * bridge * bridge);
        }

        internal void Mix(double now, float a, float war, float volume)
        {
            float mid = Smooth((a - .14f) / .66f);
            float late = Smooth((a - .52f) / .48f);
            _mix[0] = 1.15f - .43f * mid;
            _mix[1] = .024f + 1.02f * Smooth((a - .21f) / .67f) + .07f * war;
            _mix[2] = .045f + 1.16f * Smooth((a - .08f) / .72f);
            _mix[3] = .012f + .7f * late + (.08f + .4f * mid) * war;
            _mix[4] = Smooth((war - .12f) / .55f) * (.12f + .85f * mid);
            _mix[5] = Smooth((war - .28f) / .72f) * (.15f + .94f * late);

            // The four stems share energy. Include their measured cross terms before adding percussion.
            float power = 0;

            for (int i = 0; i < 4; i++)
            {
                for (int j = 0; j < 4; j++)
                {
                    power += _track.Power[i * 4 + j] * _mix[i] * _mix[j];
                }
            }

            for (int i = 4; i < 6; i++)
            {
                float rms = _track.Target[i - 4] * _mix[i];
                power += rms * rms;
            }

            float gain = volume * Mathf.Min(1.68f, (.058f + .01f * a) / Mathf.Sqrt(Mathf.Max(power, .000001f)));
            float growth = Smooth(a);
            float cutoff = 1650 * Mathf.Pow(6.45f, growth);

            for (int i = 0; i < 6; i++)
            {
                float enter = _intro > 0 ? Envelope((float)(now - _start) - _intro * Delay[i], _intro, i) : 1;
                float leave = Envelope((float)(End - now) - Overlap * Delay[i], Overlap, i);
                _sources[i].volume = Mathf.Clamp01(gain * _mix[i] * _track.Gain[i] * enter * leave);
                _high[i].cutoffFrequency = 168 - 143 * growth;
                _low[i].cutoffFrequency = cutoff;
                _width[i].Width = .26f + .74f * growth;
            }
        }
    }
}
