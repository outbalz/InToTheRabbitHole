using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class CConstructionHud
{
    private static readonly Color Gold = new Color32(255, 229, 172, 255);
    private static readonly string[] Facilities = { "Boss Hall", "Recruit House", "Outpost", "Greenhouse", "Clinic", "Armory" };
    private static readonly string[] Descriptions =
    {
        "정착지를 관리할 대장 한 명을 임명합니다.", "부하를 충원합니다. 부대와 전초기지에 배정되지 않은 부하는 예비대로 대기합니다.",
        "중앙 밖 아군 근처에 새 정착지를 세웁니다. 탑 위 토끼는 [K46] 없이도 자동 공격합니다.", "신단 주변에만 건설합니다. 작물을 재배하고 [K53] 안의 주택·대장 관저·의료소 출신 유닛의 최대 체력을 높입니다.",
        "[K54]로 아군의 체력을 회복하고 [K52]로 체력 재생을 높입니다.", "[K56]으로 무기를 강화합니다. [K57]는 같은 정착지에서 새로 충원되는 부하에게 적용됩니다."
    };

    private CCarrotShrine _shrine;
    [Header("Village HUD")]
    [SerializeField] private Button _shrineButton, _upgrade;
    [SerializeField] private Button _cultivate;
    [SerializeField] private TMP_Text _cultivateLabel;
    private CSunpatch _pendingPatch;
    [SerializeField] private TMP_Text _tier, _score, _remain, _notice, _rewardTitle, _upgradeLabel;
    [SerializeField] private RectTransform _rewards;
    [Header("적 보스 공세와 엔딩")]
    [SerializeField] private CEnemyBossHud _enemyBossHud;
    [SerializeField] private CPortraitGauge _progress;
    [SerializeField] private CLeaderPortrait _leaderPrefab;
    [Header("Tooltips")]
    [SerializeField] private CTooltip _tip, _leaderTip, _candidateTip;
    private CLeaderSummary _summary;
    private bool _detailHeld;
    private bool _bound;
    private readonly List<CLeaderPortrait> _portraits = new();
    private readonly Dictionary<CUnitManager, int> _assignedCounts = new();
    private readonly List<(CRecruitmentBuilding Hall, CUnitManager Unit)> _leaders = new();
    private float _nextRefresh, _noticeUntil, _previousSpeed;
    private bool _paused, _manualPause;
    [SerializeField] private Button _pauseButton, _upgradeTool, _demolitionTool;
    [SerializeField] private Button _menuButton;
    internal Button MenuButton => _menuButton;
    internal bool MenuOpen { get; private set; }
    [SerializeField] private TMP_Text _pauseGlyph;
    [SerializeField] private GameObject _upgradeLight, _demolitionLight;
    private Func<string> _hover;
    private RectTransform _hoverTarget;
    internal bool IsHovering(RectTransform target) => target != null && _hoverTarget == target;
    private bool _portraitTip;
    private SOKeywordCatalog.EPanel _hoverKind;
    private CRecruitmentBuilding _tipPost;
    private Vector2 _postTipSize;
    private int _tipGuardCount;

    [Serializable]
    private sealed class CTooltip
    {
        public RectTransform Panel;
        public TMP_Text Label;
        private Vector2 _size;

        private CKeywordTooltips _keywords;
        private TMP_Text _shortcut;
        private Vector2 _bounds;

        internal void Initialize(CKeywordTooltips keywords)
        {
            _keywords = keywords;
            _size = Panel.rect.size;
            _keywords.RegisterTooltip(Label, SetShortcut);
            Panel.gameObject.SetActive(false);
        }

        private void SetShortcut(TMP_Text template)
        {
            if (_shortcut == null && template != null)
            {
                _shortcut = UnityEngine.Object.Instantiate(template, Panel, false);
                RectTransform rect = _shortcut.rectTransform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.right;
                rect.pivot = new Vector2(0.5f, 0);
                rect.anchoredPosition = new Vector2(0, 9);
            }
            if (_shortcut != null)
            {
                _shortcut.gameObject.SetActive(template != null);
                Fit();
            }
        }

        internal Vector2 Show(string text, Vector2 bounds, SOKeywordCatalog.EPanel kind = SOKeywordCatalog.EPanel.General)
        {
            Panel.gameObject.SetActive(true);
            _bounds = bounds;
            Label.text = _keywords.Format(Label, Panel, text, group: true, kind: kind);
            return Fit();
        }

        private Vector2 Fit()
        {
            float width = Mathf.Min(_size.x, _bounds.x - 20);
            Vector2 padding = -Label.rectTransform.sizeDelta;
            float preferred = Label.GetPreferredValues(Label.text, Mathf.Max(1, width - padding.x), 2000).y;
            if (_shortcut != null && _shortcut.gameObject.activeSelf)
            {
                float line = _shortcut.GetPreferredValues(_shortcut.text, width - 20, 2000).y;
                _shortcut.rectTransform.sizeDelta = new Vector2(-20, line);
                preferred += line + 8;
            }
            float height = Mathf.Min(_bounds.y - 20, Mathf.Max(_size.y, preferred + padding.y + 8));
            Panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            Panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            return new Vector2(width, height);
        }
    }

    private void EnableVillageHud()
    {
        _shrine = _wallet.Shrine;

        if (_shrine == null)
        {
            return;
        }

        if (!_bound)
        {
            BindVillageHud();
        }

        _shrine.Changed += RefreshShrine;
        _shrine.Notice += Announce;
        RefreshShrine();
    }

    private void DisableVillageHud()
    {
        if (_shrine != null)
        {
            _shrine.Changed -= RefreshShrine;
            _shrine.Notice -= Announce;
        }

        _manualPause = false;
        MenuOpen = false;
        PauseForReward(false);
    }

    private void BindVillageHud()
    {
        _bound = true;
        _tip.Initialize(_keywords);
        _leaderTip.Initialize(_keywords);
        _candidateTip.Initialize(_keywords);

        _shrineButton.onClick.AddListener(() =>
        {
            if (!_construction.HasPendingBossChoice && _shrine.Ready && _construction.SelectedOption < 0)
            {
                if (_construction.Tool != EBuildingTool.None)
                {
                    _construction.Cancel();
                }

                if (Tutorial == null || !Tutorial.BeforeUpgrade())
                {
                    _shrine.Upgrade();
                }
            }
        });

        if (TryGetComponent(out CSettlementHud management))
        {
            _management = management;
            management.Keywords = _keywords;
            Bind((RectTransform)management.PolicyTab.transform, () => management.PolicyTip, kind: SOKeywordCatalog.EPanel.Policy);
            Bind((RectTransform)management.OfferingTab.transform, () => management.OfferingTip, kind: SOKeywordCatalog.EPanel.Offering);

            for (int i = 0; i < management.Gifts.Length; i++)
            {
                int index = i;
                RectTransform slot = management.Gifts[index].ActiveSlot;

                if (slot != null)
                {
                    Bind(slot, () => management.ActiveTip(index), kind: SOKeywordCatalog.EPanel.Offering);
                }
            }
        }

        Bind((RectTransform)_shrineButton.transform, ShrineTip);
        Bind((RectTransform)_balance.transform.parent, () =>
            $"당근  {_wallet.Balance:N0}\n생산 +{_wallet.CarrotsPerSecond:0.##}/초 · 운영비 −{_wallet.Expense}/초\n온실 효율 {_shrine.GreenhouseMultiplier * 100:0}%\n자생지 수입  +{_wallet.SunpatchIncome:0.##} / 초");

        for (int i = 0; i < Facilities.Length; i++)
        {
            int index = i;
            RectTransform facility = (RectTransform)transform.Find("Building Menu/" + Facilities[i]);
            TMP_Text label = facility.Find("Label").GetComponent<TMP_Text>();
            Bind(facility, () => BuildingTip(index, label.text), kind: SOKeywordCatalog.EPanel.Construction);
        }

        if (_cultivate != null)
        {
            _cultivate.onClick.AddListener(() =>
            {
                if (_shownBuilding != null && _selection.SelectedBuilding == _shownBuilding &&
                    _construction.TryCultivate(_shownBuilding, _pendingPatch))
                {
                    _pendingPatch = null;
                    _nextBuildingRefresh = 0;
                }
            });

            Bind((RectTransform)_cultivate.transform, () =>
                "가까운 자생지 한 곳을 개척합니다.\n전초기지 강화에 따라 수입이 증가합니다.\n파손 시 생산이 멈추고 복구 후 다시 시작합니다.");
        }

        _upgrade.onClick.AddListener(() =>
        {
            if (_shownBuilding != null && _selection.SelectedBuilding == _shownBuilding)
            {
                if (_showingRestore)
                {
                    _shownBuilding.TryRestore();
                }
                else
                {
                    _shownBuilding.Upgrade();
                }
                _nextBuildingRefresh = 0;
            }
        });

        BindArmory();

        if (_menuButton != null)
        {
            Bind((RectTransform)_menuButton.transform, () => "메뉴 (Esc)");
        }

        if (_pauseButton != null)
        {
            _pauseButton.onClick.AddListener(ToggleManualPause);
            Bind((RectTransform)_pauseButton.transform, () => _manualPause ? "다시 재생 (Space)" : "일시정지 (Space)");
            BindTool(_upgradeTool, EBuildingTool.Upgrade, "업그레이드\nShift + 클릭으로 모든 정착지의 같은 종류·같은 레벨 건물을 한 단계 강화합니다.\n강화 가능한 건물만 포함 · 우클릭 종료");
            BindTool(_demolitionTool, EBuildingTool.Demolish, "연속 철거\n클릭 즉시 건설·강화 비용을 전액 돌려받습니다.\n대장 관저·전초기지 제외 · 우클릭 종료");
        }
        BindRewards();
        Bind((RectTransform)_upgrade.transform, UpgradeTip, kind: SOKeywordCatalog.EPanel.Upgrade);
    }

    private string ShrineTip()
    {
        string title = $"당근 신단  Lv. {_shrine.Level}";

        if (_shrine.AtMaximum)
        {
            return title + (_shrine.BossActive ? "\n적 보스 처치 필요" : "\n최고 레벨입니다.");
        }

        int next = _shrine.Level + 1;
        string message = $"{title} → Lv. {next}";

        if (_shrine.IncomeStep > 0)
        {
            message += $"\n기본 수입  {CResourceText.Carrot} +{_shrine.IncomeStep:0.##}/초";
        }

        if (_shrine.GreenhouseStep > 0)
        {
            float now = _shrine.GreenhouseMultiplier * 100f;
            message += $"\n온실 효율  {now:0.#}% → {now + _shrine.GreenhouseStep * 100f:0.#}%";
        }

        if (_shrine.FirstVisit)
        {
            for (int level = 2; level <= 5; level++)
            {
                if (_shrine.RequiredShrineLevel(level) == next && !_shrine.CanReachBuildingLevel(level))
                {
                    message += $"\n건물 Lv. {level} 강화 해금";
                }
            }
        }

        message += _shrine.FirstVisit ? "\n신단 강화 보상 선택" : "\n기존 보상 유지";

        if (_shrine.BossActive)
        {
            message += "\n적 보스 처치 후 강화 가능";
        }
        else if (!_shrine.Ready)
        {
            message += "\n적 처치 시 진척도 증가 · 신단 피격 시 감소";
        }
        else if (_construction.SelectedOption >= 0)
        {
            message += "\n건설 배치를 마친 뒤 강화하세요.";
        }

        CEnemyWaveSpawner waves = _shrine.AssaultSource;

        if (ExpansionNotice.Length > 0)
        {
            message += "\n" + ExpansionNotice;
        }

        for (int i = 0; waves != null && i < waves.ForecastCount; i++)
        {
            SOUnitDefinition boss = waves.ForecastAt(i, out string direction);
            message += $"\n강화 후 · {direction}에서 {boss.DisplayName} 등장";
        }

        return message;
    }

    private string BuildingTip(int index, string label)
    {
        string detail = index >= _buildButtons.Length ? "건설 준비 중" :
            $"{CResourceText.Carrot} {_construction.Cost(index)}  ·  건설 {_construction.CountBuilt(index)} / {_construction.Limit(index)}";
        return $"{label}    <color=#FFE1A5>{detail}</color>\n{Descriptions[index]}";
    }

    private void Bind(RectTransform target, Func<string> content, bool portrait = false,
        SOKeywordCatalog.EPanel kind = SOKeywordCatalog.EPanel.General)
    {
        target.GetComponent<CHudHover>().Hover = over =>
        {
            if (over || _hoverTarget == target)
            {
                _hoverTarget = over ? target : null;
                _hover = over ? content : null;
                _portraitTip = over && portrait;
                _hoverKind = portrait ? SOKeywordCatalog.EPanel.Portrait : kind;
                _nextRefresh = 0;
            }
        };
    }

    private void BindTool(Button button, EBuildingTool tool, string tip)
    {
        Bind((RectTransform)button.transform, () => tip);
        button.onClick.AddListener(() =>
        {
            _selection.ClearBuildingSelection();
            _construction.ToggleTool(tool);
        });
    }

    internal CTutorial Tutorial;
    private bool _dialoguePaused;

    internal void SetMenuOpen(bool open)
    {
        MenuOpen = open;
        PauseForReward(_shrine.Choosing);
    }

    private int _pauseToggleFrame = -1;
    internal bool UsedPause => _pauseToggleFrame >= 0;
    internal RectTransform PauseTarget => _pauseButton?.transform as RectTransform;
    internal RectTransform StudyTargetButton => _studyShortcut?.transform as RectTransform;
    internal RectTransform BalanceTarget => _balance.rectTransform;
    internal RectTransform ShrineTarget => _remain.rectTransform;
    internal CEnemyBossHud BossHud => _enemyBossHud;

    internal RectTransform LeaderFace(CUnitManager leader)
    {
        foreach (CLeaderPortrait portrait in _portraits)
        {
            if (portrait.Unit == leader && portrait.isActiveAndEnabled)
            {
                return portrait.Face.rectTransform;
            }
        }

        return null;
    }

    internal bool ShowingShrineOrBalanceTip => _tip.Panel.gameObject.activeInHierarchy &&
        (_hoverTarget == _shrineButton.transform || _hoverTarget == _balance.transform.parent);
    internal string ExpansionNotice { get; private set; } = "";

    private void ToggleManualPause()
    {
        if (_pauseToggleFrame == Time.frameCount || CTutorial.Blocking || _dialoguePaused ||
            _construction.StudiesOpen || _construction.PolicyOpen || _construction.HasPendingBossChoice ||
            _shrine.Choosing || _shrine.Cleared)
        {
            return;
        }

        _pauseToggleFrame = Time.frameCount;
        CSoundManager.Bank?.Click.Play();
        _manualPause = !_manualPause;
        PauseForReward(_shrine.Choosing);
        _nextRefresh = 0;
    }

    internal void PauseDialogue(bool pause)
    {
        _dialoguePaused = pause;
        PauseForReward(_shrine != null && _shrine.Choosing);
    }

    private void PauseForReward(bool pause)
    {
        pause |= _dialoguePaused || _manualPause || MenuOpen || _construction.StudiesOpen;
        pause &= _shrine == null || !_shrine.Cleared;

        if (_paused == pause)
        {
            return;
        }

        if (pause)
        {
            _previousSpeed = Time.timeScale;
        }

        Time.timeScale = pause ? 0 : _previousSpeed;
        _paused = pause;
    }

    private void RefreshShrine()
    {
        string warning = _shrine.Progress < _shrine.Required || _shrine.AtMaximum || _shrine.AssaultSource == null ? "" :
            _shrine.AssaultSource.ExpansionWarning(_shrine.Level);
        ExpansionNotice = warning.Length == 0 ? "" : $"<color=#FFB361>경고  {warning}</color>";
        _tier.text = $"Lv. {_shrine.Level}";
        _score.text = _shrine.Required >= 10000 ? $"{_shrine.Progress}/{_shrine.Required}" : $"{_shrine.Progress} / {_shrine.Required}";
        _remain.text = _shrine.BossActive ? "보스 처치 필요" : _shrine.AtMaximum ? "최고 레벨" : _shrine.Ready ? "강화하기 ↑" :
            $"강화까지 {_shrine.Required - _shrine.Progress}";
        _remain.color = _shrine.Ready ? Gold : Color.white;
        _progress.SetValue((float)_shrine.Progress / _shrine.Required, _shrine.Ready, shrine: true);
        _rewards.gameObject.SetActive(_shrine.Choosing);
        PauseForReward(_shrine.Choosing);

        if (_shrine.Cleared)
        {
            _construction.Cancel();
            CanvasGroup controls = GetComponent<CanvasGroup>();

            if (controls == null)
            {
                controls = gameObject.AddComponent<CanvasGroup>();
            }

            controls.interactable = false;
            controls.blocksRaycasts = false;
            if (!_victoryFadeStarted)
            {
                _victoryFadeStarted = true;
                _victoryHud = controls;
                _victoryAlpha = controls.alpha;
                _victoryStart = Time.unscaledTimeAsDouble;
                _victoryDuration = CSoundManager.Bank != null ? CSoundManager.Bank.VictoryHudFade : 1.2f;

                if (_selection != null && _selection.SelectionCamera != null &&
                    _selection.SelectionCamera.TryGetComponent(out CRTSCameraController controller))
                {
                    controller.ShowVillage(_shrine.transform.position);
                }
            }

            _keywords?.Hide();
            _tip.Panel.gameObject.SetActive(false);
            _notice.text = "";
            _noticeUntil = 0;

            if (_enemyBossHud != null)
            {
                _enemyBossHud.gameObject.SetActive(false);
            }

        }

        if (_shrine.Choosing)
        {
            ShowRewardChoices();
        }

        RefreshBalance();
    }

    private void Announce(string message)
    {
        _notice.text = message;
        _noticeUntil = Time.unscaledTime + 3;
    }

    private void ShowWorldTip(CRecruitmentBuilding post, Vector2 pointer, bool exchange)
    {
        RectTransform root = (RectTransform)transform;
        Camera camera = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(root, pointer, camera, out Vector2 local);

        if (_tipPost != post || _tipGuardCount != post.AssignedGuards || Time.unscaledTime >= _nextRefresh)
        {
            _tipPost = post;
            _tipGuardCount = post.AssignedGuards;
            string action = exchange ? "" : post.IsRestoring ? "이동 · 자력 복구 중" : post.IsRuined ? "이동 · 전초기지 파손" : "이동";
            _postTipSize = _tip.Show(exchange ? _construction.ExchangeInfo() : $"전초기지   주둔병 {post.AssignedGuards}/{post.GuardCapacity}명\n우클릭   {action}", root.rect.size);
        }

        float x = local.x - root.rect.xMin + 18;
        float y = root.rect.yMax - local.y;

        if (x + _postTipSize.x > root.rect.width - 10)
        {
            x -= _postTipSize.x + 36;
        }

        _tip.Panel.anchoredPosition = new Vector2(Mathf.Max(10, x),
            -Mathf.Clamp(y - _postTipSize.y / 2, 10, root.rect.height - _postTipSize.y - 10));
    }

    private void UpdateVillageHud()
    {
        if (_shrine == null)
        {
            return;
        }

        if (_pauseButton != null)
        {
            bool visible = !_shrine.Choosing && !_shrine.Cleared && !_construction.HasPendingBossChoice && !_construction.PolicyOpen;
            _pauseButton.gameObject.SetActive(visible);

            if (visible && CInputDispatcher.Pressed("Space"))
            {
                ToggleManualPause();
            }

            if (_menuButton != null)
            {
                _menuButton.gameObject.SetActive(visible);
            }

            if (_studyShortcut != null)
            {
                _studyShortcut.interactable = visible && StudyTarget() != null;
            }

            _upgradeTool.gameObject.SetActive(visible);
            _demolitionTool.gameObject.SetActive(visible);
            _pauseGlyph.text = _manualPause ? "\uE13F" : "\uE131";
            _upgradeLight.SetActive(_construction.Tool == EBuildingTool.Upgrade);
            _demolitionLight.SetActive(_construction.Tool == EBuildingTool.Demolish);
        }

        UpdateRespawnFlashes();
        bool allowTip = !_shrine.Choosing && !_construction.HasPendingBossChoice;

        if (_enemyBossHud != null)
        {
            _enemyBossHud.Show(_shrine.AssaultSource, allowTip && !_shrine.Cleared && !_construction.PolicyOpen);
        }

        bool showTip = allowTip && _hoverTarget != null;
        bool exchange = _construction.ExchangeHover != null;
        CRecruitmentBuilding post = allowTip && !showTip && CPathableGridHandler.HasInstance
            ? _construction.ExchangeHover ?? _selection.HoveredPost : null;
        _tip.Panel.gameObject.SetActive(post != null || (showTip && !_portraitTip));
        bool compact = showTip && _portraitTip && !_detailHeld && _summary != null;
        if (_summary != null)
        {
            _summary.gameObject.SetActive(compact);
        }
        _leaderTip.Panel.gameObject.SetActive(showTip && _portraitTip && !compact);

        if (post != null)
        {
            ShowWorldTip(post, _selection.PointerPosition, exchange);
        }
        else
        {
            _tipPost = null;
        }

        if (Time.unscaledTime < _nextRefresh)
        {
            return;
        }

        _nextRefresh = Time.unscaledTime + 0.1f;


        if (Time.unscaledTime > _noticeUntil)
        {
            _notice.text = _shrine.Withdrawing ? CCarrotShrine.WithdrawalText :
                _shrine.Respite > 0 ? $"재정비  {Mathf.CeilToInt(_shrine.Respite)}초" :
                !_shrine.Choosing ? ExpansionNotice : "";
        }

        RefreshPortraits();

        if (showTip && _hover != null)
        {
            CTooltip tip = _portraitTip ? _leaderTip : _tip;
            RectTransform root = (RectTransform)transform;
            Vector3 local = root.InverseTransformPoint(_hoverTarget.TransformPoint(_hoverTarget.rect.center));
            string content = _hover();
            RectTransform panel = compact ? _summary.Rect : tip.Panel;
            Vector2 size = compact ? _summary.Fit() : tip.Show(content, root.rect.size, _hoverKind);
            float x = Mathf.Clamp(local.x - root.rect.xMin - size.x / 2, 10, root.rect.width - size.x - 10);
            float y = root.rect.yMax - local.y;
            float offset = _hoverTarget.rect.height * _hoverTarget.localScale.y / 2 + (_portraitTip ? 52 : 12);
            float top = y < root.rect.height / 2 ? y + offset : y - offset - size.y;

            if (!_portraitTip && _upgradeTool != null && _upgradeTool.gameObject.activeInHierarchy &&
                local.x > 0 && local.y > 0)
            {
                RectTransform tools = (RectTransform)_upgradeTool.transform;
                float bottom = root.InverseTransformPoint(tools.TransformPoint(tools.rect.min)).y;
                top = Mathf.Max(top, root.rect.yMax - bottom + 12);
            }

            if (_portraitTip)
            {
                float space = Mathf.Max(1, y - offset - 12);
                float scale = Mathf.Min(1, space / size.y, (root.rect.width - 24) / size.x);
                panel.localScale = Vector3.one * scale;
                top = y - offset - size.y * scale;
            }
            panel.anchoredPosition = new Vector2(x, -Mathf.Clamp(top, 10, root.rect.height - size.y * panel.localScale.y - 10));
        }

    }

    private void RefreshCultivation(CRecruitmentBuilding building)
    {
        if (_cultivate == null)
        {
            return;
        }

        _pendingPatch = _construction.NextPatch(building, out float income);
        _cultivate.transform.parent.gameObject.SetActive(_pendingPatch != null);

        if (_pendingPatch != null)
        {
            _cultivate.interactable = _wallet.Balance >= building.CultivationCost;
            _cultivateLabel.text = $"자생지 개척  {CResourceText.Carrot} {building.CultivationCost}  (+{building.SunpatchIncome:0.##}/초)";
        }

        if (income > 0)
        {
            _buildingLevel.text += $"   ·   자생지 {CResourceText.Carrot} +{income:0.##}/초";
        }
    }

    private void RefreshUpgradeButton()
    {
        if (_showingRestore)
        {
            if (_shownBuilding.IsRestoring)
            {
                _upgrade.interactable = false;
                _upgradeLabel.text = $"복구 중 · {Mathf.FloorToInt(100f * _shownBuilding.Durability / _shownBuilding.MaxDurability)}%";
                return;
            }

            bool safe = _shownBuilding.AreaClear();
            _upgrade.interactable = safe && _wallet.Balance >= _shownBuilding.RepairCost;
            int missing = _shownBuilding.RepairCost - _wallet.Balance;
            _upgradeLabel.text = !safe ? "자동 복구 대기 · 적 근접" : missing > 0 ?
                $"복구 대기 · {CResourceText.Carrot} {missing} 부족" : $"자동 복구 · {CResourceText.Carrot} {_shownBuilding.RepairCost}";
            return;
        }

        if (_shownBuilding.ConstructionLocked)
        {
            _upgrade.interactable = false;
            _upgradeLabel.text = "전초기지 복구 필요";
            return;
        }

        int cost = _shownBuilding.UpgradeCost;
        _upgrade.interactable = _shownBuilding.CanUpgrade && _wallet.Balance >= cost;
        _upgradeLabel.text = _shownBuilding.Level >= 5 ? "최고 레벨" : _shownBuilding.CanUpgrade ?
            $"강화  ·  {CResourceText.Carrot} {cost}" : _shownBuilding.UnlockHint;
    }

    private void UpdateRespawnFlashes()
    {
        foreach (CLeaderPortrait slot in _portraits)
        {
            if (slot.FlashStart < 0f)
            {
                continue;
            }

            float t = Mathf.Clamp01((Time.unscaledTime - slot.FlashStart) / 0.52f);
            float light = Mathf.SmoothStep(0, 1, t / 0.25f) * (1 - Mathf.SmoothStep(0, 1, (t - 0.25f) / 0.75f));
            slot.Flash.color = new Color(1f, 0.96f, 0.83f, light * 0.86f);
            slot.Face.color = Color.Lerp(DownTint, Color.white, Mathf.SmoothStep(0, 1, t / 0.32f));

            if (t >= 1f)
            {
                slot.FlashStart = -1f;
                slot.Flash.enabled = false;
            }
        }
    }

    private static readonly Color DownTint = new Color32(64, 69, 82, 245);
    private Texture2D _haloTexture;

    private Texture2D PortraitHalo()
    {
        if (_haloTexture != null)
        {
            return _haloTexture;
        }

        const int size = 96;
        _haloTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "Portrait halo", wrapMode = TextureWrapMode.Clamp
        };

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 offset = new Vector2(x, y) * (2f / (size - 1)) - Vector2.one;
                float falloff = Mathf.Clamp01(1f - offset.sqrMagnitude);
                _haloTexture.SetPixel(x, y, new Color(1, 1, 1, falloff * falloff));
            }
        }

        _haloTexture.Apply(false, true);
        return _haloTexture;
    }

    private void OnDestroy()
    {
        if (_haloTexture != null)
        {
            Destroy(_haloTexture);
        }
    }

    private string PortraitDetails(CLeaderPortrait slot)
    {
        SOUnitDefinition definition = slot.Hall != null ? slot.Hall.BossDefinition : slot.Unit.Definition;
        string name = slot.Hall != null ? slot.Hall.BossName : definition.DisplayName;
        bool alive = slot.Unit != null && slot.Unit.SpawnVersion == slot.Version && slot.Unit.IsAlive;
        if (!_detailHeld && _summary != null)
        {
            CUnitStats stats = alive ? slot.Unit.Stats : null;
            SOBossSkill skill = definition.BossSkill;
            _summary.Name.text = name;
            _summary.Squad.text = $"부대   {slot.Followers.text}";
            _summary.Health.text = alive
                ? $"체력  {slot.Unit.Health.CurrentHealth:0} / {slot.Unit.Health.MaximumHealth:0}     방어력  {stats.Get(EStatType.Armor):0.#}"
                : DescribeRecruitment(slot.Hall);
            _summary.Gauge.fillAmount = alive ? (float)slot.Unit.Health.CurrentHealth / Mathf.Max(1, slot.Unit.Health.MaximumHealth) : 0;
            _summary.Attack.gameObject.SetActive(alive);
            _summary.Attack.text = alive ? $"공격력  {stats.Get(EStatType.AttackPower):0.#}     관통력  {stats.Get(EStatType.ArmorPenetration):0.#}%" : "";
            _summary.Passive.text = _keywords.Title(AbilityIds(skill).passive, "패시브 효과");
            string passive = definition.PassiveDescription;
            string auto = definition.AutoSkillDescription;
            if (skill != null && skill.Kind == EBossSkill.Escort && _construction.ResearchSettings is CArmoryOption settings)
            {
                float power = stats?.PassivePower ?? slot.Hall?.PassivePower ?? 1;
                passive = $"{settings.DiscountRadius:0.##}m 안의 건물 연구 비용 −{Mathf.Min(100, Mathf.RoundToInt(settings.DiscountPercent * power))}%";
                auto = $"직속 부하를 [B28]로 승급   {CResourceText.Carrot} {skill.CarrotCost}";
            }
            float cooldown = skill == null ? 0 : stats?.CooldownFor(skill) ?? skill.Cooldown;
            string timer = stats != null && stats.CooldownLeft > 0 ? $"남은 {Mathf.CeilToInt(stats.CooldownLeft)}초" : $"{cooldown:0.##}초";
            _summary.Skill.text = $"{definition.AutoSkillName}    ·    {timer}";
            string Format(TMP_Text label, string raw) => _keywords.Format(label, _summary.Rect, raw, true,
                kind: SOKeywordCatalog.EPanel.Portrait, section: _summary);
            _summary.SkillBody.text = Format(_summary.SkillBody, auto);
            _summary.PassiveBody.text = Format(_summary.PassiveBody, passive);
            return "";
        }
        string status = alive
            ? $"체력  {slot.Unit.Health.CurrentHealth:0} / {slot.Unit.Health.MaximumHealth:0}     ·     더블클릭으로 위치 보기"
            : DescribeRecruitment(slot.Hall);
        return BossDetails(definition, name, alive ? slot.Unit.Stats : null, slot.Hall) + $"\n\n<color=#FFE5AC>{status}</color>";
    }

    private bool CanSelectPortrait(CLeaderPortrait slot)
    {
        return !_shrine.Choosing && !_construction.HasPendingBossChoice &&
            slot.Unit != null && slot.Unit.SpawnVersion == slot.Version && slot.Unit.CanBeSelected;
    }

    private CLeaderPortrait CreatePortrait()
    {
        CLeaderPortrait slot = Instantiate(_leaderPrefab, transform, false);
        slot.name = _leaderPrefab.name;
        slot.Root.SetSiblingIndex(_buildingRect.GetSiblingIndex());
        slot.GetComponent<Button>().onClick.AddListener(() =>
        {
            if (CanSelectPortrait(slot))
            {
                _selection.SelectLeader(slot.Unit);
            }
        });

        slot.Halo.texture = slot.Flash.texture = PortraitHalo();
        Bind(slot.Root, () => PortraitDetails(slot), portrait: true);
        slot.Root.GetComponent<CHudHover>().DoubleClick = () =>
        {
            if (CanSelectPortrait(slot) && _selection.SelectionCamera != null &&
                _selection.SelectionCamera.TryGetComponent(out CRTSCameraController controller))
            {
                controller.FocusOn(slot.Unit);
            }
        };

        return slot;
    }

    private void RefreshPortraits()
    {
        if (!CPathableGridHandler.HasInstance || CPathableGridHandler.Instance.Navigation == null)
        {
            return;
        }

        _leaders.Clear();
        _assignedCounts.Clear();

        foreach (CRecruitmentBuilding hall in _construction.Buildings)
        {
            if (hall != null && hall.isActiveAndEnabled && hall.BossDefinition != null &&
                hall.BossDefinition.Portrait != null && hall.HasSpawned)
            {
                _leaders.Add((hall, hall.LiveBoss));
            }
        }

        foreach (CUnitManager unit in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
        {
            if (unit.Role == EUnitNavigationRole.Support && unit.IsAlive && unit.Leader != null)
            {
                CUnitManager leader = unit.Leader;
                _assignedCounts.TryGetValue(leader, out int assigned);
                _assignedCounts[leader] = assigned + 1;
            }

            if (unit.CanBeSelected && unit.Definition != null && unit.Definition.Portrait != null &&
                !HasPortrait(unit))
            {
                _leaders.Add((null, unit));
            }
        }

        int count = _construction.HasPendingBossChoice || _shrine.Choosing ? 0 : Mathf.Min(9, _leaders.Count);
        float spacing = _leaderPrefab.Root.rect.width + 8;
        float step = Mathf.Min(spacing, (((RectTransform)transform).rect.width - 72) / Mathf.Max(1, count));

        if (_enemyBossHud != null)
        {
            _enemyBossHud.PartyWidth = count > 0 ? count * step + 88 : 0;
        }

        while (_portraits.Count < count)
        {
            _portraits.Add(CreatePortrait());
        }

        for (int i = 0; i < _portraits.Count; i++)
        {
            CLeaderPortrait slot = _portraits[i];
            slot.Root.gameObject.SetActive(i < count);

            if (i >= count)
            {
                continue;
            }

            (CRecruitmentBuilding hall, CUnitManager unit) = _leaders[i];
            SOUnitDefinition definition = hall != null ? hall.BossDefinition : unit.Definition;
            float ratio = unit != null ? unit.Health.CurrentHealth / unit.Health.MaximumHealth : 0;
            bool selected = false;

            for (int j = 0; j < _selection.SelectedUnits.Count; j++)
            {
                selected |= unit != null && _selection.SelectedUnits[j] == unit;
            }

            slot.Root.localScale = Vector3.one * Mathf.Min(1, step / spacing);
            slot.Root.anchoredPosition = _leaderPrefab.Root.anchoredPosition + new Vector2(i * step, selected ? 8 : 0);
            if (hall != null && slot.Hall == hall && slot.Version < 0 && unit != null)
            {
                slot.FlashStart = Time.unscaledTime;
                slot.Flash.color = Color.clear;
                slot.Flash.enabled = true;
            }
            else if (unit == null || slot.Hall != hall)
            {
                slot.FlashStart = -1f;
                slot.Flash.enabled = false;
            }

            slot.Unit = unit;
            slot.Version = unit != null ? unit.SpawnVersion : -1;
            slot.Hall = hall;
            slot.Face.texture = definition.Portrait;
            slot.Face.uvRect = definition.PortraitUV;
            if (slot.FlashStart < 0)
            {
                slot.Face.color = unit != null ? Color.white : DownTint;
            }

            slot.Countdown.text = unit == null ? Mathf.Max(0, Mathf.CeilToInt(hall.ReplacementSeconds)).ToString() : "";
            slot.Cooldown.Show(unit != null ? unit.Stats : null);
            slot.Name.text = selected ? definition.DisplayName : "";
            int followers = 0;

            if (unit != null)
            {
                _assignedCounts.TryGetValue(unit, out followers);
            }

            int capacity = unit != null ? unit.SupportCapacity : hall.LeaderCapacity;
            slot.Followers.text = $"{followers}/{capacity}";
            int percent = ratio > 0 ? Mathf.Clamp(Mathf.RoundToInt(ratio * 100), 1, ratio < 1 ? 99 : 100) : 0;
            slot.Health.text = $"{percent}%";
            Color theme = definition.PortraitTheme;
            theme.a = unit == null ? 0.1f : selected ? 0.4f : 0.24f;
            slot.Halo.color = theme;
            slot.Bar.SetValue(ratio, selected);
        }
    }

    private bool HasPortrait(CUnitManager unit)
    {
        foreach ((CRecruitmentBuilding Hall, CUnitManager Unit) leader in _leaders)
        {
            if (leader.Unit == unit)
            {
                return true;
            }
        }

        return false;
    }
}
