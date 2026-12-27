using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class CTitleMenu : MonoBehaviour
{
    public GameObject Controls, Settings, ConfirmExit, Loading;
    public Button StartRun, ShowControls, ShowSettings, Exit, Quit;
    public Button[] Back;
    public Toggle Tutorial;
    public Slider Music, Effects;
    public TMP_Text MusicValue, EffectsValue;
    public CSoundManager Sound;
    public CanvasGroup Menu;

    private GameObject _panel;
    private GameObject _opener;
    private bool _loading;
    private static bool _skipNextGuide;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetChoice() => _skipNextGuide = false;

    internal static bool ConsumeSkipGuide()
    {
        bool skip = _skipNextGuide;
        _skipNextGuide = false;
        return skip;
    }

    private void Start()
    {
        Music.SetValueWithoutNotify(Sound.MusicVolume);
        Effects.SetValueWithoutNotify(Sound.EffectsVolume);
        RefreshValues();
        Music.onValueChanged.AddListener(value =>
        {
            Sound.SetMusicVolume(value);
            RefreshValues();
        });
        Effects.onValueChanged.AddListener(value =>
        {
            Sound.SetEffectsVolume(value);
            RefreshValues();
        });
        StartRun.onClick.AddListener(Begin);
        ShowControls.onClick.AddListener(() => Open(Controls, ShowControls));
        ShowSettings.onClick.AddListener(() => Open(Settings, ShowSettings));
        Exit.onClick.AddListener(() => Open(ConfirmExit, Exit));
        Quit.onClick.AddListener(EndDemo);

        foreach (Button button in Back)
        {
            button.onClick.AddListener(Close);
        }
    }

    private void RefreshValues()
    {
        MusicValue.text = Mathf.RoundToInt(Music.value * 100f) + "%";
        EffectsValue.text = Mathf.RoundToInt(Effects.value * 100f) + "%";
    }

    private void Update()
    {
        if (!_loading && _panel != null && CInputDispatcher.Pressed("Escape"))
        {
            Close();
        }
    }

    private void Open(GameObject panel, Button opener)
    {
        _panel = panel;
        _opener = opener.gameObject;
        Menu.interactable = false;
        _panel.SetActive(true);
        EventSystem.current.SetSelectedGameObject(null);
    }

    private void Close()
    {
        Sound.SaveVolumes();
        _panel.SetActive(false);
        _panel = null;
        Menu.interactable = true;
        EventSystem.current.SetSelectedGameObject(_opener);
    }

    private void Begin()
    {
        if (_loading)
        {
            return;
        }

        _loading = true;
        Menu.interactable = false;
        Loading.SetActive(true);
        Sound.SaveVolumes();
        _skipNextGuide = !Tutorial.isOn;
        Time.timeScale = 1f;
        SceneManager.LoadSceneAsync("RTS_BattleMap");
    }

    private void EndDemo()
    {
        Sound.SaveVolumes();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
