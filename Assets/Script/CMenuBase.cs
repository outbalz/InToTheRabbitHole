using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public abstract class CMenuBase : MonoBehaviour
{
    public GameObject Controls, Settings, Loading;
    public Button ShowControls, ShowSettings;
    public Button[] Back;
    public Slider Music, Effects;
    public TMP_Text MusicValue, EffectsValue;
    public CSoundManager Sound;
    public CanvasGroup Menu;

    protected GameObject Panel { get; private set; }
    protected bool LoadingScene { get; private set; }
    private Button _opener;
    private TMP_Dropdown _display;
    private Coroutine _displayChange;
    private static Vector2Int _windowSize;

    protected virtual void Start()
    {
        CSceneFlight.Arrive(this);
        CMenuSound.Bind(ShowControls, ShowSettings);
        CMenuSound.Bind(Back);
        CSoundControls.BindVolumes(Sound, Music, Effects, MusicValue, EffectsValue);
        _display = Settings.GetComponentInChildren<TMP_Dropdown>(true);
        CMenuSound.HoverOnly(_display);
        _display.onValueChanged.AddListener(ApplyDisplayMode);
        ShowControls.onClick.AddListener(() => Open(Controls, ShowControls));
        ShowSettings.onClick.AddListener(() => Open(Settings, ShowSettings));

        foreach (Button button in Back)
        {
            button.onClick.AddListener(Close);
        }
    }

    protected void Open(GameObject panel, Button opener)
    {
        if (panel == Settings)
        {
            SyncDisplayMode();
        }

        Panel = panel;
        _opener = opener;
        Menu.interactable = false;
        Panel.SetActive(true);
        EventSystem.current.SetSelectedGameObject(null);
    }

    private void SyncDisplayMode()
    {
        _display.SetValueWithoutNotify(Screen.fullScreenMode switch
        {
            FullScreenMode.ExclusiveFullScreen => 0,
            FullScreenMode.Windowed => 2,
            _ => 1
        });
    }

    private void ApplyDisplayMode(int index)
    {
        CMenuSound.Click();
        FullScreenMode mode = index switch
        {
            0 => FullScreenMode.ExclusiveFullScreen,
            1 => FullScreenMode.FullScreenWindow,
            _ => FullScreenMode.Windowed
        };

        if (Screen.fullScreenMode == FullScreenMode.Windowed)
        {
            _windowSize = new Vector2Int(Screen.width, Screen.height);
        }

        DisplayInfo monitor = Screen.mainWindowDisplayInfo;
        int width = monitor.width;
        int height = monitor.height;

        if (mode == FullScreenMode.Windowed)
        {
            // Leave room for the window frame when the old size no longer fits.
            RectInt area = monitor.workArea;
            Vector2Int size = _windowSize;

            if (size.x <= 0 || size.y <= 0 || size.x >= area.width || size.y + 48 > area.height)
            {
                int scale = Mathf.Max(1, Mathf.FloorToInt(Mathf.Min(area.width / 16f, area.height / 9f) * .85f));
                size = new Vector2Int(scale * 16, scale * 9);
            }

            width = size.x;
            height = size.y;
        }

        if (_displayChange != null)
        {
            StopCoroutine(_displayChange);
        }

        _displayChange = StartCoroutine(ChangeDisplay(width, height, mode));
    }

    private IEnumerator ChangeDisplay(int width, int height, FullScreenMode mode)
    {
        // Resize the swap chain before requesting exclusive ownership on Windows.
        if (mode == FullScreenMode.ExclusiveFullScreen && Screen.fullScreenMode == FullScreenMode.Windowed)
        {
            Screen.SetResolution(width, height, FullScreenMode.FullScreenWindow);
            yield return null;
            yield return null;
        }

        Screen.SetResolution(width, height, mode);
        yield return null;
        yield return null;

        // The OS may fall back to borderless fullscreen.
        SyncDisplayMode();
        _displayChange = null;
    }

    protected void DismissPanel()
    {
        if (Panel == Settings && _display.IsExpanded)
        {
            _display.Hide();
            return;
        }

        Close();
    }

    protected void Close()
    {
        Sound.SaveVolumes();
        Panel.SetActive(false);
        Panel = null;
        Menu.interactable = true;
        EventSystem.current.SetSelectedGameObject(_opener.gameObject);
    }

    protected void Load(string scene)
    {
        if (LoadingScene)
        {
            return;
        }

        LoadingScene = true;
        Menu.interactable = false;
        Sound.SaveVolumes();
        Sound.EndVictory();
        CSceneFlight.Depart(this, scene);
    }

    protected void EndDemo()
    {
        Sound.SaveVolumes();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
