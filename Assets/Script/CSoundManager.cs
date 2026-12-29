using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-150)]
[DisallowMultipleComponent]
public sealed partial class CSoundManager : MonoBehaviour
{
    private const string MusicKey = "Expedition.Audio.Music";
    private const string EffectsKey = "Expedition.Audio.Effects";
    private static CSoundManager _active;
    internal static float TutorialGain = 1;
    public static SOSoundBank Bank => _active != null ? _active._bank : null;

    [SerializeField] private SOSoundBank _bank;
    [SerializeField] private CCarrotShrine _shrine;
    [SerializeField] private Camera _view;
    [SerializeField, Range(0, 1)] private float _musicVolume = .28f;
    [SerializeField, Range(0, 1)] private float _effectsVolume = .7f;
    [SerializeField, Range(1, 24)] private int _voices = 12;
    [SerializeField, Min(.01f)] private float _fadeSeconds = 1.5f;
    [SerializeField, Min(1)] private float _combatFadeDistance = 75;
    [SerializeField, Min(1), InspectorName("화면 밖 전투음 감쇠 거리 (m)")]
    private float _outsideFadeDistance = 10f;
    [SerializeField, Range(0f, .5f), InspectorName("먼 전투음 잔여 음량")]
    private float _distantVolume = .16f;

    private sealed class CVoice
    {
        internal AudioSource Source;
        internal AudioLowPassFilter DistanceFilter;
        internal int Priority;
        internal float Gain;
    }

    private struct SPlayback
    {
        internal double Ready;
        internal int Next;
        internal AudioClip Last;
    }

    private readonly System.Random _audioRandom = new();
    private readonly Dictionary<SOSoundBank.CCue, SPlayback> _played = new();
    private readonly Dictionary<SOSoundBank.CCue, SPlayback> _outsidePlayed = new();
    private CVoice[] _pool;
    private int _sharedVoices;
    private const int SkillReserve = 8;
    private const int OutsideVoices = 6;
    private const int MenuVoices = 3;
    private AudioSource _music;
    private CAdaptiveMusic _adaptive;
    private static AudioSource _passingSource;
    private static CAdaptiveMusic _passingDecks;
    private static float _passingFade;
    internal Camera View => _view;

    // Move only the DSP timeline across scenes. The listener, shrine and SFX stay local.
    internal void CarryMusic()
    {
        if (_shrine != null && _shrine.Cleared)
        {
            return;
        }

        _music.transform.SetParent(null, false);
        DontDestroyOnLoad(_music.gameObject);
        _passingSource = _music;
        _passingDecks = _adaptive;
    }
    private float _fade;
    private bool _changed;
    public float MusicVolume => _musicVolume;
    public float EffectsVolume => _effectsVolume;

    private void Awake()
    {
        _musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicKey, _musicVolume));
        _effectsVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(EffectsKey, _effectsVolume));
        if (_passingSource != null)
        {
            _music = _passingSource;
            _music.transform.SetParent(transform, false);
            _adaptive = _passingDecks;
            _fade = _passingFade;
            _passingSource = null;
            _passingDecks = null;
        }
        else
        {
            _music = CreateSource("BGM", true);
        }

        _sharedVoices = Mathf.Clamp(_voices, 1, 24);
        _pool = new CVoice[_sharedVoices + SkillReserve + OutsideVoices + MenuVoices];

        for (int i = 0; i < _pool.Length; i++)
        {
            _pool[i] = new CVoice { Source = CreateSource("SFX " + i, false) };

            if (i >= _sharedVoices + SkillReserve && i < _pool.Length - MenuVoices)
            {
                _pool[i].DistanceFilter = _pool[i].Source.gameObject.AddComponent<AudioLowPassFilter>();
            }
        }
    }

    private AudioSource CreateSource(string label, bool loop)
    {
        GameObject child = new(label);
        child.transform.SetParent(transform, false);
        AudioSource source = child.AddComponent<AudioSource>();
        source.loop = loop;
        source.playOnAwake = false;
        source.spatialBlend = 0;
        source.priority = loop ? 10 : 128;
        return source;
    }

    private void OnEnable()
    {
        _active = this;

        if (_adaptive == null && _bank != null && _bank.Adaptive && _bank.Songs is { Length: > 0 } &&
            System.Array.TrueForAll(_bank.Songs, song => song != null && song.Valid))
        {
            _adaptive = new CAdaptiveMusic(_bank, _music.transform);
        }
    }

    private void OnDisable()
    {
        EndVictory();

        if (_active == this)
        {
            _active = null;
        }

        SaveVolumes();
        if (_music != null && _music == _passingSource)
        {
            _passingFade = _fade;
        }
        else
        {
            _adaptive?.Dispose();
            _music?.Stop();
        }

        _adaptive = null;
        _fade = 0;
        _played.Clear();
        _outsidePlayed.Clear();

        foreach (CVoice voice in _pool)
        {
            voice.Source.Stop();
        }
    }

    public void SetMusicVolume(float value)
    {
        _musicVolume = Mathf.Clamp01(value);
        _music.volume = _musicVolume * _fade * _finalGain;
        _changed = true;
    }

    public void SetEffectsVolume(float value)
    {
        _effectsVolume = Mathf.Clamp01(value);

        foreach (CVoice voice in _pool)
        {
            voice.Source.volume = voice.Gain * _effectsVolume;
        }

        _changed = true;
    }

    public void SaveVolumes()
    {

        if (!_changed)
        {
            return;
        }

        PlayerPrefs.SetFloat(MusicKey, _musicVolume);
        PlayerPrefs.SetFloat(EffectsKey, _effectsVolume);
        PlayerPrefs.Save();
        _changed = false;
    }

    private void Update()
    {

        if (_bank == null)
        {
            return;
        }

        if (_shrine != null && _shrine.Cleared)
        {
            UpdateVictory();
            return;
        }

        UpdateFinalFade();
        float step = Time.unscaledDeltaTime / Mathf.Max(.01f, _fadeSeconds);

        if (_adaptive != null)
        {
            _fade = Mathf.MoveTowards(_fade, 1, step);
            _adaptive.Tick(_shrine != null ? _shrine.Level : 1, _shrine != null && _shrine.BossActive,
                _musicVolume * _fade * _finalGain * TutorialGain, false);
            return;
        }

        AudioClip next = _bank.Village;

        if (_shrine != null && _shrine.BossActive && _bank.BossBattle != null)
        {
            next = _bank.BossBattle;
        }

        if (_music.clip != next)
        {
            _fade = Mathf.MoveTowards(_fade, 0, step);

            if (_fade == 0)
            {
                _music.Stop();
                _music.clip = next;
            }
        }
        else if (next != null)
        {
            _fade = Mathf.MoveTowards(_fade, 1, step);
        }

        _music.volume = _musicVolume * _fade * _finalGain * TutorialGain;

        if (_music.clip != null && !_music.isPlaying)
        {
            _music.Play();
        }
    }

    internal static void Play(SOSoundBank.CCue cue, Vector3? point = null, bool skillHit = false)
    {

        if (_active != null && cue?.Clips != null && cue.Clips.Length > 0 && cue.Volume > 0)
        {
            _active.Emit(cue, point, skillHit);
        }
    }

    private void Emit(SOSoundBank.CCue cue, Vector3? point, bool skillHit)
    {
        if (_shrine != null && _shrine.Cleared && cue != _bank.Click && cue != _bank.Hover && cue != _bank.SliderTick)
        {
            return;
        }

        double now = Time.unscaledTimeAsDouble;
        if (_effectsVolume <= 0)
        {
            return;
        }

        float pan = 0;
        float gain = cue.Volume;
        float distanceMix = 0;
        bool outside = false;

        if (point.HasValue && _view != null)
        {
            Vector3 screen = _view.WorldToViewportPoint(point.Value);

            pan = Mathf.Clamp((screen.x - .5f) * 1.2f, -.85f, .85f);
            gain *= Mathf.Lerp(1, .25f, screen.z / Mathf.Max(1, _combatFadeDistance));
            outside = screen.z <= 0 || screen.x < 0 || screen.x > 1 || screen.y < 0 || screen.y > 1;

            if (outside)
            {
                // Measure beyond the frustum at the source's depth. Projection flips behind the camera.
                float distance;

                if (screen.z <= 0)
                {
                    Vector3 delta = point.Value - _view.transform.position;
                    distance = delta.magnitude;
                    pan = .85f * Vector3.Dot(delta.normalized, _view.transform.right);
                }
                else
                {
                    Vector3 edge = _view.ViewportToWorldPoint(new Vector3(
                        Mathf.Clamp01(screen.x), Mathf.Clamp01(screen.y), screen.z));
                    distance = Vector3.Distance(point.Value, edge);
                }

                distanceMix = 1f - Mathf.Exp(-distance / Mathf.Max(1f, _outsideFadeDistance));
                gain *= Mathf.Lerp(1f, _distantVolume, distanceMix);
            }
        }

        // Distant gunfire must never consume an on-screen shot's cooldown or voice.
        Dictionary<SOSoundBank.CCue, SPlayback> played = outside ? _outsidePlayed : _played;
        played.TryGetValue(cue, out SPlayback state);

        if (!skillHit && now < state.Ready)
        {
            return;
        }

        int priority = skillHit ? Mathf.Max(2, cue.Priority) : cue.Priority;
        int first = outside ? _sharedVoices + SkillReserve : 0;
        int menuStart = _pool.Length - MenuVoices;
        int available = outside ? menuStart : _sharedVoices + (skillHit ? SkillReserve : 0);
        // 메뉴음은 종류별로 같은 소스를 재사용해 짧은 입력이 전투 음성을 점유하지 않게 한다.
        CVoice choice = cue == _bank.Hover ? _pool[menuStart] :
            cue == _bank.Click ? _pool[menuStart + 1] :
            cue == _bank.SliderTick ? _pool[menuStart + 2] : null;

        if (choice != null)
        {
            available = 0;
        }

        for (int i = first; i < available; i++)
        {
            CVoice voice = _pool[i];

            if (!voice.Source.isPlaying)
            {
                choice = voice;
                break;
            }

            if (voice.Priority < priority && (choice == null || voice.Priority < choice.Priority))
            {
                choice = voice;
            }
        }

        if (choice == null)
        {
            return;
        }

        AudioClip clip = SelectClip(cue, ref state);

        if (clip == null)
        {
            return;
        }

        state.Last = clip;

        // Skill events have their own cadence. Don't consume the shared normal-fire cooldown.
        if (!skillHit)
        {
            state.Ready = now + cue.Interval;
        }

        played[cue] = state;
        choice.Priority = priority;
        choice.Gain = gain;
        AudioSource source = choice.Source;
        source.Stop();

        if (outside)
        {
            choice.DistanceFilter.cutoffFrequency = 22000f * Mathf.Pow(.08f, distanceMix);
        }

        source.clip = clip;
        source.pitch = cue.RandomPitch
            ? Mathf.Clamp(Mathf.Lerp(cue.MinPitch, cue.MaxPitch, (float)_audioRandom.NextDouble()), .1f, 3f)
            : 1f;
        source.panStereo = pan;
        source.volume = gain * _effectsVolume;
        source.Play();
    }

    private AudioClip SelectClip(SOSoundBank.CCue cue, ref SPlayback state)
    {
        AudioClip selected = null;
        int candidates = 0;
        int count = cue.Clips.Length;

        for (int i = 0; i < count; i++)
        {
            int index = (state.Next + i) % count;
            AudioClip clip = cue.Clips[index];

            if (clip == null)
            {
                continue;
            }

            if (!cue.RandomClip)
            {
                state.Next = (index + 1) % count;
                return clip;
            }

            // Only repeat the last clip if there is no other playable clip.
            if (clip == state.Last)
            {
                selected ??= clip;
            }
            else if (_audioRandom.Next(++candidates) == 0)
            {
                selected = clip;
            }
        }

        return selected;
    }
}
