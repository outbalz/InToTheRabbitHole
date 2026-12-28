using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class CSoundControls : MonoBehaviour
{
    [SerializeField] private CSoundManager _manager;
    [SerializeField] private Button _toggle, _close;
    [SerializeField] private GameObject _panel, _pause;
    [SerializeField] private Slider _music, _effects;
    [SerializeField] private TMP_Text _musicValue, _effectsValue;

    private void Start()
    {
        BindVolumes(_manager, _music, _effects, _musicValue, _effectsValue);
        CMenuSound.Bind(_toggle, _close);
        _toggle.onClick.AddListener(() => Open(!_panel.activeSelf));
        _close.onClick.AddListener(() => Open(false));
    }

    public static void BindVolumes(CSoundManager manager, Slider music, Slider effects, TMP_Text musicValue, TMP_Text effectsValue)
    {
        const float musicCenter = 0.28f;
        const float effectsCenter = 0.70f;
        music.SetValueWithoutNotify(ToSlider(manager.MusicVolume, musicCenter));
        effects.SetValueWithoutNotify(ToSlider(manager.EffectsVolume, effectsCenter));
        musicValue.text = Percent(music.value);
        effectsValue.text = Percent(effects.value);
        int musicTick = Mathf.RoundToInt(music.value * 20f);
        int effectsTick = Mathf.RoundToInt(effects.value * 20f);
        music.onValueChanged.AddListener(value =>
        {
            manager.SetMusicVolume(ToVolume(value, musicCenter));
            musicValue.text = Percent(value);
            PlayTick(value, ref musicTick);
        });
        effects.onValueChanged.AddListener(value =>
        {
            manager.SetEffectsVolume(ToVolume(value, effectsCenter));
            effectsValue.text = Percent(value);
            PlayTick(value, ref effectsTick);
        });
    }

    private static void PlayTick(float value, ref int previous)
    {
        int tick = Mathf.RoundToInt(value * 20f);

        if (tick != previous)
        {
            previous = tick;
            CSoundManager.Bank?.SliderTick.Play();
        }
    }

    // 저장값은 실제 음량으로 유지하고 슬라이더의 양쪽 절반만 각각 선형 변환한다.
    private static float ToSlider(float volume, float center)
    {
        return volume <= center
            ? 0.5f * Mathf.InverseLerp(0f, center, volume)
            : 0.5f + 0.5f * Mathf.InverseLerp(center, 1f, volume);
    }

    private static float ToVolume(float slider, float center)
    {
        return slider <= 0.5f
            ? Mathf.Lerp(0f, center, slider * 2f)
            : Mathf.Lerp(center, 1f, slider * 2f - 1f);
    }

    private static string Percent(float value) => $"{Mathf.RoundToInt(value * 100)}%";

    private void Open(bool show)
    {
        _panel.SetActive(show);

        if (!show)
        {
            _manager.SaveVolumes();
        }
    }

    private void LateUpdate()
    {
        bool show = _pause.activeInHierarchy;

        if (_toggle.gameObject.activeSelf != show)
        {
            _toggle.gameObject.SetActive(show);
        }

        if (_panel.activeSelf && !show)
        {
            _panel.SetActive(false);
            _manager.SaveVolumes();
        }
    }

    private void OnDisable()
    {

        if (_manager != null && _panel != null)
        {
            _panel.SetActive(false);
            _manager.SaveVolumes();
        }
    }
}
