using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Read Escape before the construction tools and popups consume it.
[DefaultExecutionOrder(-80)]
public sealed class CExpeditionMenu : CMenuBase
{
    public CConstructionHud Hud;
    public CVillageConstruction Village;
    public CCarrotShrine Shrine;
    public GameObject Pause, Result, Confirmation;
    public TMP_Text Subtitle, Prompt, ConfirmLabel, ResultLevel;
    public TMP_Text Duration, Waves, Towns, Buildings, Kills, Bosses, Losses, Demotions;
    public Button Resume, Restart, Home, Exit, Confirm, ResultHome, NewRun;

    private static CExpeditionMenu _active;
    private int _released = -1;
    private int _kills, _losses;
    private double _start;
    private Button _pending;
    private CanvasGroup _resultFade;
    private float _resultOpacity;

    internal static bool Blocking => CSceneFlight.Active || _active != null &&
        (_active.Hud.MenuOpen || _active.Shrine.Cleared || _active.LoadingScene || _active._released == Time.frameCount);

    private void OnEnable()
    {
        _active = this;
        CSceneFlight.DeferHud(this);
        CUnitHealth.EnemyDefeated += CountKill;
        CUnitHealth.SupportFell += CountLoss;
    }

    private void OnDisable()
    {
        CUnitHealth.EnemyDefeated -= CountKill;
        CUnitHealth.SupportFell -= CountLoss;

        if (_active == this)
        {
            Cursor.lockState = CursorLockMode.None;
            _active = null;
        }
    }

    private void CountKill(CUnitManager unit)
    {
        if (unit.gameObject.scene == gameObject.scene)
        {
            _kills++;
        }
    }

    private void CountLoss(CUnitManager unit)
    {
        if (unit.gameObject.scene == gameObject.scene)
        {
            _losses++;
        }
    }

    protected override void Start()
    {
        base.Start();
        _start = Time.timeAsDouble;
        CMenuSound.Bind(Resume, Restart, Home, Exit, Confirm, NewRun, ResultHome);

        if (Hud.MenuButton != null)
        {
            CMenuSound.Bind(Hud.MenuButton);
            Hud.MenuButton.onClick.AddListener(ShowMenu);
        }

        Resume.onClick.AddListener(Continue);
        Restart.onClick.AddListener(() => Ask(Restart, "다시 시작"));
        Home.onClick.AddListener(() => Ask(Home, "타이틀로"));
        Exit.onClick.AddListener(() => Ask(Exit, "게임 종료"));
        Confirm.onClick.AddListener(Proceed);
        NewRun.onClick.AddListener(Begin);
        ResultHome.onClick.AddListener(() => Load("Title"));
    }

    private void Ask(Button button, string action)
    {
        _pending = button;
        Prompt.text = "현재 원정의 진행 상황이 사라집니다.\n계속할까요?";
        ConfirmLabel.text = action;
        Open(Confirmation, button);
    }

    private void Proceed()
    {
        SaveVillage();

        if (_pending == Exit)
        {
            EndDemo();
        }
        else if (_pending == Home)
        {
            Load("Title");
        }
        else
        {
            Begin();
        }
    }

    private void Begin()
    {
        CTitleMenu.PrepareRun(CTitleMenu.Guided);
        Load("RTS_BattleMap");
    }

    private bool _savedVillage;

    private void OnApplicationQuit()
    {
        SaveVillage();
    }

    private void SaveVillage()
    {
        if (!_savedVillage && Village != null)
        {
            _savedVillage = Village.SaveTitleVillage();
        }
    }

    private void ShowMenu()
    {
        if (CTutorial.Blocking || Village.StudiesOpen || Village.PolicyOpen ||
            Village.HasPendingBossChoice || Shrine.Choosing)
        {
            return;
        }

        Hud.SetMenuOpen(true);
    }

    private void Continue()
    {
        _released = Time.frameCount;
        Hud.SetMenuOpen(false);
        Pause.SetActive(false);
    }

    private void Update()
    {
        if (CSceneFlight.Active || LoadingScene || Shrine.Cleared || !CInputDispatcher.Pressed("Escape"))
        {
            return;
        }

        if (Panel != null)
        {
            DismissPanel();
        }
        else if (Hud.MenuOpen)
        {
            Continue();
        }
        else if (!CTutorial.Blocking && !Village.BlocksWorldInput && Village.SelectedOption < 0)
        {
            ShowMenu();
        }
    }

    private void LateUpdate()
    {
        CursorLockMode desired = Application.isFocused && !CSceneFlight.Active && !LoadingScene &&
            !Hud.MenuOpen && Panel == null && !Shrine.Cleared
            ? CursorLockMode.Confined : CursorLockMode.None;

        if (Cursor.lockState != desired)
        {
            Cursor.lockState = desired;
        }

        if (LoadingScene)
        {
            return;
        }

        if (Result.activeSelf)
        {
            UpdateResultFade();
            return;
        }

        if (!Shrine.Cleared && Panel != null)
        {
            if (Pause.activeSelf)
            {
                Pause.SetActive(false);
            }

            return;
        }

        if (!Shrine.Cleared && (!Hud.MenuOpen || Pause.activeSelf))
        {
            return;
        }

        int seconds = (int)(Time.timeAsDouble - _start);
        string elapsed = $"{seconds / 60}분 {seconds % 60:00}초";
        string level = $"당근 신단 Lv. {Shrine.Level}";

        if (!Shrine.Cleared)
        {
            Subtitle.text = $"{level}    ·    {elapsed}";
            Pause.SetActive(true);
            return;
        }

        if (Panel != null)
        {
            Close();
        }

        Pause.SetActive(false);
        SaveVillage();
        Duration.text = elapsed;
        Waves.text = Shrine.TotalWaves.ToString("N0");
        Towns.text = Village.Founded.ToString("N0");
        Buildings.text = Village.Constructed.ToString("N0");
        Kills.text = _kills.ToString("N0");
        Bosses.text = Shrine.BossesDefeated.ToString("N0");
        Losses.text = _losses.ToString("N0");
        Demotions.text = Shrine.Demotions.ToString("N0");
        ResultLevel.text = level;
        if (!Result.TryGetComponent(out _resultFade))
        {
            _resultFade = Result.AddComponent<CanvasGroup>();
        }

        _resultOpacity = _resultFade.alpha;
        _resultFade.alpha = 0;
        _resultFade.interactable = _resultFade.blocksRaycasts = false;
        Result.SetActive(true);
        UpdateResultFade();
    }

    private void UpdateResultFade()
    {
        if (_resultFade == null)
        {
            return;
        }

        double elapsed = Sound.VictoryElapsed;
        if (elapsed < 0)
        {
            return;
        }

        float duration = Sound.VictoryResultFade;
        float progress = duration > 0 ? Mathf.Clamp01((float)elapsed / duration) : 1;
        _resultFade.alpha = Mathf.SmoothStep(0, _resultOpacity, progress);
        if (progress >= 1)
        {
            _resultFade.interactable = _resultFade.blocksRaycasts = true;
            _resultFade = null;
        }
    }
}
