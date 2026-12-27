using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-150)]
[DisallowMultipleComponent]
public sealed class CSoundManager : MonoBehaviour
{
    private const string MusicKey = "Expedition.Audio.Music";
    private const string EffectsKey = "Expedition.Audio.Effects";
    private static CSoundManager _active;
    public static SOSoundBank Bank => _active != null ? _active._bank : null;

    [SerializeField] private SOSoundBank _bank;
    [SerializeField] private CCarrotShrine _shrine;
    [SerializeField] private Camera _view;
    [SerializeField, Range(0, 1)] private float _musicVolume = .45f;
    [SerializeField, Range(0, 1)] private float _effectsVolume = .7f;
    [SerializeField, Range(1, 24)] private int _voices = 12;
    [SerializeField, Min(.01f)] private float _fadeSeconds = 1.5f;
    [SerializeField, Min(1)] private float _combatFadeDistance = 75;

    private sealed class CVoice
    {
        internal AudioSource Source;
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
    private CVoice[] _pool;
    private AudioSource _music;
    private float _fade;
    private bool _changed;
    public float MusicVolume => _musicVolume;
    public float EffectsVolume => _effectsVolume;

    private void Awake()
    {
        _musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicKey, _musicVolume));
        _effectsVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(EffectsKey, _effectsVolume));
        _music = CreateSource("BGM", true);
        _pool = new CVoice[Mathf.Clamp(_voices, 1, 24)];

        for (int i = 0; i < _pool.Length; i++)
        {
            _pool[i] = new CVoice { Source = CreateSource("SFX " + i, false) };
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
    }

    private void OnDisable()
    {

        if (_active == this)
        {
            _active = null;
        }

        SaveVolumes();
        _played.Clear();

        if (_music != null)
        {
            _music.Stop();
        }

        foreach (CVoice voice in _pool)
        {
            voice.Source.Stop();
        }
    }

    public void SetMusicVolume(float value)
    {
        _musicVolume = Mathf.Clamp01(value);
        _music.volume = _musicVolume * _fade;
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

        AudioClip next = _bank.Village;

        if (_shrine != null && _shrine.Cleared)
        {
            next = null;
        }
        else if (_shrine != null && _shrine.BossActive && _bank.BossBattle != null)
        {
            next = _bank.BossBattle;
        }

        float step = Time.unscaledDeltaTime / Mathf.Max(.01f, _fadeSeconds);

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

        _music.volume = _musicVolume * _fade;

        if (_music.clip != null && !_music.isPlaying)
        {
            _music.Play();
        }
    }

    internal static void Play(SOSoundBank.CCue cue, Vector3? point = null)
    {

        if (_active != null && cue?.Clips != null && cue.Clips.Length > 0 && cue.Volume > 0)
        {
            _active.Emit(cue, point);
        }
    }

    private void Emit(SOSoundBank.CCue cue, Vector3? point)
    {
        double now = Time.unscaledTimeAsDouble;
        _played.TryGetValue(cue, out SPlayback state);

        if (_effectsVolume <= 0 || now < state.Ready)
        {
            return;
        }

        float pan = 0;
        float gain = cue.Volume;

        if (point.HasValue && _view != null)
        {
            Vector3 screen = _view.WorldToViewportPoint(point.Value);

            if (screen.z <= 0 || screen.x < 0 || screen.x > 1 || screen.y < 0 || screen.y > 1)
            {
                return;
            }

            pan = (screen.x - .5f) * 1.2f;
            gain *= Mathf.Lerp(1, .25f, screen.z / Mathf.Max(1, _combatFadeDistance));
        }

        CVoice choice = null;

        foreach (CVoice voice in _pool)
        {

            if (!voice.Source.isPlaying)
            {
                choice = voice;
                break;
            }

            if (voice.Priority < cue.Priority && (choice == null || voice.Priority < choice.Priority))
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
        state.Ready = now + cue.Interval;
        _played[cue] = state;
        choice.Priority = cue.Priority;
        choice.Gain = gain;
        AudioSource source = choice.Source;
        source.Stop();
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
