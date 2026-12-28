using UnityEngine;
using UnityEngine.UI;

public sealed class CTitleMenu : CMenuBase
{
    public GameObject ConfirmExit;
    public Button StartRun, Exit, Quit;
    public Toggle Tutorial;
    private static bool _skipNextGuide;
    internal static bool Guided { get; private set; } = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetChoice()
    {
        _skipNextGuide = false;
        Guided = true;
    }

    internal static void PrepareRun(bool guided)
    {
        Guided = guided;
        _skipNextGuide = !guided;
    }

    internal static bool ConsumeSkipGuide()
    {
        bool skip = _skipNextGuide;
        _skipNextGuide = false;
        return skip;
    }

    protected override void Start()
    {
        Cursor.lockState = CursorLockMode.None;
        base.Start();
        CMenuSound.Bind(StartRun, Exit, Quit);
        CMenuSound.HoverOnly(Tutorial);
        Tutorial.onValueChanged.AddListener(_ => CMenuSound.Click());
        StartRun.onClick.AddListener(Begin);
        Exit.onClick.AddListener(() => Open(ConfirmExit, Exit));
        Quit.onClick.AddListener(EndDemo);
    }

    private void Update()
    {
        if (!LoadingScene && Panel != null && CInputDispatcher.Pressed("Escape"))
        {
            DismissPanel();
        }
    }

    private void Begin()
    {
        if (LoadingScene)
        {
            return;
        }

        PrepareRun(Tutorial.isOn);
        Time.timeScale = 1f;
        Load("RTS_BattleMap");
    }
}
