using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using static SOTutorial;

[DefaultExecutionOrder(200)]
public sealed partial class CTutorial : MonoBehaviour, IPointerClickHandler
{
    public SOTutorial Script;
    public CVillageConstruction Village;
    public CCarrotShrine Shrine;
    public CUnitSelectionManager Selection;
    public CConstructionHud Hud;
    public Camera View;
    public GameObject Dialogue, Reaction, Hint, SkipGuide;
    public Button Advance, Skip, Leave;
    public RawImage Left, Right, Small;
    public TMP_Text LeftName, RightName, Body, SmallName, Comment, Title, Detail;
    public Image LeftTag, RightTag;
    public RectTransform Highlight;
    public RectTransform Compass;
    public RectTransform GroundCompass;
    public float CompassDegreesPerSecond = 34f;
    public RectTransform[] Targets;
    public RectTransform[] Anchors;

    private static CTutorial _current;
    private int _released = -1;
    internal static bool Blocking => CExpeditionMenu.Blocking || (_current != null && (_current.Modal || _current._released == Time.frameCount));
    private bool Modal => _scene?.Mode == EMode.대화;
    private readonly HashSet<string> _shown = new();
    private CScene _scene;
    private CLine _line;
    private int _index;
    private float _elapsed, _tipTime, _poll;
    private CTip _tip;
    private string _captain = "", _injury, _direction;
    private bool _guided = true, _moved, _firstBattle, _offscreen;
    private CUnitManager _enemy;
    private int _version;
    private int _level;
    private CEnemyWaveSpawner Waves => Shrine.AssaultSource;
    private bool Busy => Village.HasPendingBossChoice || Shrine.Choosing || Village.PolicyOpen || Village.StudiesOpen;
    private bool EnemyAlive => _enemy != null && _enemy.SpawnVersion == _version && _enemy.IsAlive && !_enemy.Retreating;

    private CanvasGroup _hudGroup;
    private float _hudAlpha;
    private RawImage _speaker;
    private readonly List<(CUnitManager Unit, int Version)> _opening = new();

    private int _openingWave;

    private void TrackOpening(CUnitManager unit)
    {
        if (_openingWave != Waves.OpeningWave)
        {
            _opening.Clear();
            _openingWave = Waves.OpeningWave;
        }
        _opening.Add((unit, unit.SpawnVersion));
    }

    // Keep the source text unchanged for reaction timing and the dialogue typewriter.
    private sealed class CWordWrap : ITextPreprocessor
    {
        private static readonly Regex Word = new(@"(?:<[^>\r\n]+>|[^\s<])+");

        public string PreprocessText(string text) =>
            string.IsNullOrEmpty(text) ? text : Word.Replace(text, "<nobr>$&</nobr>");
    }

    private void Start()
    {
        var wrap = new CWordWrap();
        Body.textPreprocessor = Comment.textPreprocessor = wrap;
        Title.textPreprocessor = Detail.textPreprocessor = wrap;

        // Preload dynamic TMP pages before the typewriter starts changing the mesh.
        System.Text.StringBuilder glyphs = new();
        foreach (CScene scene in Script.Scenes)
        {
            foreach (CLine line in scene.Lines)
            {
                glyphs.Append(line.Speaker).Append(line.Text);
            }
        }

        foreach (CTip tip in Script.Tips)
        {
            glyphs.Append(tip.Title).Append(tip.Text);
        }

        if (Body.font.atlasPopulationMode == AtlasPopulationMode.Dynamic)
        {
            Body.font.TryAddCharacters(glyphs.ToString().Replace("\n", ""));
        }

        _current = this;
        Hud.Tutorial = this;
        _hudGroup = Hud.GetComponent<CanvasGroup>();
        Waves.OpeningSpawned += TrackOpening;
        _level = Shrine.Level;
        Advance.onClick.AddListener(Next);
        Skip.onClick.AddListener(SkipScene);
        Leave.onClick.AddListener(LeaveGuide);
        Reaction.GetComponent<Image>().raycastTarget = true;
        Small.raycastTarget = true;
        Shrine.BossKilled += Defeated;
        Waves.HoldOpening = true;

        if (CTitleMenu.ConsumeSkipGuide())
        {
            LeaveGuide();
            return;
        }

        Play("T01");
    }

    private void OnDisable()
    {
        if (_current != this)
        {
            return;
        }

        _current = null;
        CSoundManager.TutorialGain = 1;
        Advance.onClick.RemoveListener(Next);
        Skip.onClick.RemoveListener(SkipScene);
        Leave.onClick.RemoveListener(LeaveGuide);
        Shrine.BossKilled -= Defeated;
        if (Waves != null)
        {
            Waves.OpeningSpawned -= TrackOpening;
            Waves.HoldOpening = false;
        }

        if (Hud != null)
        {
            Hud.Tutorial = null;
            Hud.PauseDialogue(false);
        }

        if (Modal && _hudGroup != null)
        {
            _hudGroup.alpha = _hudAlpha;
        }
        RestoreCamera();
        ClearPanels();
    }

    public void OnPointerClick(PointerEventData data)
    {
        if (data.button != PointerEventData.InputButton.Left || _scene == null || Modal ||
            CExpeditionMenu.Blocking || !Reaction.activeInHierarchy ||
            data.pointerPressRaycast.gameObject == null ||
            !data.pointerPressRaycast.gameObject.transform.IsChildOf(Reaction.transform))
        {
            return;
        }

        AdvanceReaction(true);
    }

    private void AdvanceReaction(bool clicked)
    {
        if (_scene.Id == "T03" && _index == 2 && Village.SelectedOption != 0)
        {
            return;
        }

        if (_scene.Mode == EMode.안내 && Waves.HoldOpening && _index == _scene.Lines.Length - 1)
        {
            if (clicked)
            {
                End();
            }

            return;
        }

        NextLine();
    }

    private void Defeated()
    {
        if (Shrine.Level == 5)
        {
            _kingDefeated = true;
        }
    }

    private bool _kingDefeated;

    private void ClearPanels()
    {
        Dialogue.SetActive(false);
        Reaction.SetActive(false);
        SkipGuide.SetActive(false);
        Hint.SetActive(false);
        Highlight.gameObject.SetActive(false);
        if (Compass != null)
        {
            Compass.gameObject.SetActive(false);
        }

        if (GroundCompass != null)
        {
            GroundCompass.gameObject.SetActive(false);
        }
    }

    private void LeaveGuide()
    {
        _guided = false;
        _firstBattle = true;
        _opening.Clear();
        Waves.OpeningSpawned -= TrackOpening;
        if (Waves.HoldOpening)
        {
            Waves.BeginOpening(Script.FirstWaveDelay);
        }

        End();
    }

    private void SkipScene()
    {
        string id = _scene?.Id;
        End();
        if (id == "T01")
        {
            _shown.Add("T02");
        }
    }

    private void End()
    {
        string id = _scene?.Id;
        if (_stage != null && !_returning)
        {
            ReturnShot();
            return;
        }

        CSoundManager.TutorialGain = 1;
        if (Modal)
        {
            _hudGroup.alpha = _hudAlpha;
            _released = Time.frameCount;
            Hud.PauseDialogue(false);
            RestoreCamera();
        }

        _scene = null;
        CloseTip();
        _tip = null;
        ClearPanels();
        if (id == "T08" && Waves.HoldOpening)
        {
            Waves.BeginOpening(Script.FirstWaveDelay);
        }
    }

    private bool Play(string id)
    {
        if (!_shown.Add(id))
        {
            return false;
        }

        _scene = Array.Find(Script.Scenes, s => s.Id == id);
        if (_scene == null)
        {
            if (id == "T08")
            {
                Waves.HoldOpening = false;
            }
            return false;
        }

        _index = -1;
        CloseTip();
        _tip = null;
        ClearPanels();
        if (Modal)
        {
            _hudAlpha = _hudGroup.alpha;
            _hudGroup.alpha = 0;
            Hud.PauseDialogue(true);
            SetShot(id);
            Portrait(Left, Actor("열정적인 토끼"), null, false);
            Portrait(Right, Actor("게으른 토끼"), null, false);
        }

        Dialogue.SetActive(Modal);
        Reaction.SetActive(!Modal);
        NextLine();
        return true;
    }

    private void Next()
    {
        if (!Modal || _returning)
        {
            return;
        }

        if (Body.maxVisibleCharacters < Body.textInfo.characterCount)
        {
            Body.maxVisibleCharacters = int.MaxValue;
            return;
        }

        NextLine();
    }

    private CActor Actor(string speaker) => Array.Find(Script.Actors, a => a.Name == speaker);

    private bool Matches(CLine line)
    {
        if (line.OffscreenOnly && (!_offscreen || Visible()))
        {
            _offscreen = false;
            return false;
        }

        string key = line.Captain;
        if (string.IsNullOrEmpty(key))
        {
            return true;
        }

        if (_scene.Id == "X01")
        {
            return _injury == key;
        }

        if (key == "fallback")
        {
            return !Array.Exists(_scene.Lines, l => l.Captain == _captain && _captain.Length > 0);
        }

        return key.StartsWith("!") ? Array.IndexOf(key.Substring(1).Split('/'), _captain) < 0 : key == _captain;
    }

    private void NextLine()
    {
        while (++_index < _scene.Lines.Length)
        {
            _line = _scene.Lines[_index];
            if (!Matches(_line) || string.IsNullOrWhiteSpace(_line.Text))
            {
                continue;
            }

            _elapsed = 0;
            if (_scene.Id == "T01" && _stage != null && _index is 9 or 10)
            {
                Aim(_index == 9 ? _blue : _red);
            }

            CSoundManager.TutorialGain = (_scene.Id, _index) switch
            {
                ("T01", 8) => .32f,
                ("X05", 3) => 0,
                _ => 1
            };

            if (_scene.Id == "T07" && _index == _scene.Lines.Length - 1)
            {
                _poll = Time.unscaledTime + .16f;
            }
            string speaker = _line.Speaker == "현장 대장" ? _captain : _line.Speaker;
            CActor actor = Actor(speaker);
            bool right = actor != null && actor.Right;
            string content = _line.Text.Replace("[보스 공세 방향]", _direction ?? "")
                .Replace("**네**", "<b>네</b>").Replace("거대 당근", "<b>거대 당근</b>")
                .Replace("<b>", "<color=#" + ColorUtility.ToHtmlStringRGB(Script.Keyword) + ">").Replace("</b>", "</color>");
            if (Modal)
            {
                LeftTag.gameObject.SetActive(!right);
                RightTag.gameObject.SetActive(right);
                (right ? RightName : LeftName).text = speaker;
                (right ? RightTag : LeftTag).color = actor?.Theme ?? Color.gray;
                (right ? Left : Right).color = Dim;
                Portrait(right ? Right : Left, actor, _line, true);
                Body.text = content;
                Body.maxVisibleCharacters = Script.CharactersPerSecond > 0 ? 0 : int.MaxValue;
                Body.ForceMeshUpdate();
                if (_scene.Id == "T12" && _line.Text.Contains("**네**"))
                {
                    Left.color = new Color(.22f, .22f, .25f);
                }
            }
            else
            {
                Comment.text = content;
                SmallName.text = speaker;
                Portrait(Small, actor, _line, true);
            }
            return;
        }

        End();
    }

    private Color Dim => Color.Lerp(Color.black, Color.white, Script.ListenerBrightness);
    private void Portrait(RawImage image, CActor actor, CLine line, bool active)
    {
        Texture texture = line?.OverridePortrait;
        if (texture == null && actor?.Expressions != null && line != null)
        {
            texture = Array.Find(actor.Expressions, p => p.Face == line.Face)?.Portrait;
        }

        if (active)
        {
            if (_speaker != null)
            {
                _speaker.rectTransform.localRotation = Quaternion.identity;
                _speaker.rectTransform.localScale = Vector3.one;
            }
            _speaker = image;
        }

        image.texture = texture != null ? texture : actor?.Portrait;
        image.enabled = image.texture != null;
        image.uvRect = actor?.Crop ?? new Rect(0, 0, 1, 1);
        if (actor?.Name == "모브 렛2")
        {
            Rect crop = image.uvRect;
            image.uvRect = new Rect(crop.xMax, crop.y, -crop.width, crop.height);
        }
        image.color = active ? Color.white : Dim;
    }

    private void AnimateSpeaker()
    {
        if (_speaker == null || _scene == null)
        {
            return;
        }

        float pulse = Mathf.Sin(Mathf.Clamp01(_elapsed / .38f) * Mathf.PI);
        (float angle, float zoom, Color tint) = _line.Face switch
        {
            EFace.미소 => (-2, .025f, new Color(1, .98f, .94f)),
            EFace.놀람 => (3, .085f, Color.white),
            EFace.결의 => (0, .045f, Color.white),
            EFace.분노 => (-3, .065f, new Color(1, .86f, .85f)),
            EFace.당황 => (5, -.035f, new Color(1, .94f, .96f)),
            EFace.무심 => (-1, 0, new Color(.92f, .94f, 1)),
            EFace.걱정 => (3, -.02f, new Color(.88f, .92f, 1)),
            EFace.비웃음 => (-4, .02f, new Color(1, .95f, .95f)),
            _ => (0, 0, Color.white)
        };
        _speaker.color = tint;
        _speaker.rectTransform.localRotation = Quaternion.Euler(0, 0, angle * (.4f + pulse * .6f));
        _speaker.rectTransform.localScale = Vector3.one * (1 + pulse * zoom);
    }

    private void Update()
    {
        // Results also block input. Release the dialogue pause and camera before that guard.
        if (Shrine.Cleared)
        {
            enabled = false;
            return;
        }

        if (CExpeditionMenu.Blocking || _returning)
        {
            return;
        }

        AnimateSpeaker();
        if (Modal)
        {
            _elapsed += Time.unscaledDeltaTime;
            if (_line.Seconds > 0 && _elapsed >= _line.Seconds)
            {
                NextLine();
                return;
            }

            if (Body.maxVisibleCharacters != int.MaxValue)
            {
                Body.maxVisibleCharacters = Mathf.FloorToInt(_elapsed * Script.CharactersPerSecond);
            }

            if (CInputDispatcher.Pressed("Escape"))
            {
                SkipScene();
            }
            else if (CInputDispatcher.Pressed("Space"))
            {
                Next();
            }
            return;
        }

        if (_guided)
        {
            CheckTipActions();
        }

        if (Busy)
        {
            ClearPanels();
            return;
        }

        if (Time.timeScale <= 0)
        {
            return;
        }

        if (_scene != null)
        {
            Reaction.SetActive(true);
            _elapsed += Time.unscaledDeltaTime;
            if (_scene.Id == "T03" && _index == 2 && Village.SelectedOption == 0)
            {
                NextLine();
            }
            else if ((_line.OffscreenOnly && Visible()) || _elapsed >= ReactionDuration())
            {
                AdvanceReaction(false);
            }
        }

        if (Time.unscaledTime >= _poll)
        {
            _poll = Time.unscaledTime + .15f;
            Tick();
        }
    }

    private void UpdateHint()
    {
        if ((_tip.Id == "Pause" && Hud.IsHovering(Hud.PauseTarget)) ||
            (_tip.Id == "Study" && Hud.IsHovering(Hud.StudyTargetButton)))
        {
            CloseTip();
            return;
        }

        if (_tip.Id is "Expansion" or "Refill" && Hud.ShowingShrineOrBalanceTip)
        {
            Hint.SetActive(false);
            Highlight.gameObject.SetActive(false);
            return;
        }

        Hint.SetActive(true);

        if (Time.timeScale <= 0 || (Mouse.current != null &&
            RectTransformUtility.RectangleContainsScreenPoint((RectTransform)Hint.transform, Mouse.current.position.ReadValue())))
        {
            return;
        }

        if (_tipTime <= Time.unscaledDeltaTime)
        {
            CloseTip();
            return;
        }

        _tipTime -= Time.unscaledDeltaTime;
    }

    private float ReactionDuration()
    {
        float duration = _line.Seconds > 0 ? _line.Seconds :
            Mathf.Max(2, 1 + Comment.text.Length / Mathf.Max(1, Script.ReadingSpeed));
        return _scene.Id == "E12" && _index == 3 ? Mathf.Max(duration, Script.KingWaitSeconds) : duration;
    }

}
