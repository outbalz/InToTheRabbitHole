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
        _music.SetValueWithoutNotify(_manager.MusicVolume);
        _effects.SetValueWithoutNotify(_manager.EffectsVolume);
        _musicValue.text = Percent(_music.value);
        _effectsValue.text = Percent(_effects.value);
        _toggle.onClick.AddListener(() => Open(!_panel.activeSelf));
        _close.onClick.AddListener(() => Open(false));
        _music.onValueChanged.AddListener(value =>
        {
            _manager.SetMusicVolume(value);
            _musicValue.text = Percent(value);
        });
        _effects.onValueChanged.AddListener(value =>
        {
            _manager.SetEffectsVolume(value);
            _effectsValue.text = Percent(value);
            CSoundManager.Bank?.Click.Play();
        });
    }

    private static string Percent(float value) => $"{Mathf.RoundToInt(value * 100)}%";

    private void Open(bool show)
    {
        _panel.SetActive(show);
        CSoundManager.Bank?.Click.Play();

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
