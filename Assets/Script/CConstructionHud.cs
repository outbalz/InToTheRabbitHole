using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(Canvas))]
[DefaultExecutionOrder(100)]
public sealed partial class CConstructionHud : MonoBehaviour
{
    [Serializable]
    private struct SBuildButton
    {
        public Button Button;
        public TMP_Text Price;
        public int Option;
    }

    [SerializeField] private CVillageConstruction _construction;
    [SerializeField] private CCarrotWallet _wallet;
    [SerializeField] private TMP_Text _balance;
    [SerializeField] private TMP_Text _income;
    [SerializeField] private TMP_Text _hint;
    [SerializeField] private SBuildButton[] _buildButtons;
    [Header("Boss selection")]
    [SerializeField] private GameObject _bossChoicePanel;
    [SerializeField] private TMP_Text[] _bossChoiceLabels;
    [SerializeField] private RawImage[] _bossChoicePortraits;
    [SerializeField] private TMP_Text[] _bossSubtitles;
    [SerializeField] private RectTransform _bossLayout;
    private int _selectedCandidate;
    [Header("Building information")]
    [SerializeField] private CUnitSelectionManager _selection;
    [SerializeField] private GameObject _buildingPanel;
    [SerializeField] private TMP_Text _buildingName;
    [SerializeField] private TMP_Text _buildingLevel;
    [SerializeField] private TMP_Text _buildingStatus;
    [SerializeField] private RectTransform _housePanel;
    [SerializeField] private TMP_Text _houseDetails;
    [Header("무기고")]
    [SerializeField] private RectTransform _armoryPanel;
    [SerializeField] private Button[] _equipmentButtons, _researchButtons;
    [SerializeField] private TMP_Text _researchTitle;
    [SerializeField, Min(0f)] private float _buildingPanelGap = 12f;
    [SerializeField] private string _levelLabel = "레벨";
    [SerializeField] private string _leaderActive = "대장 활동 중";
    [SerializeField] private string _bossChoicePending = "대장 선택 대기";
    [SerializeField] private string _leaderSpawning = "대장 생성 대기";
    [SerializeField] private string _leaderRespawning = "대장 리스폰";
    [SerializeField] private string _outpostGarrison = "배속 병력";
    [SerializeField] private string _waitingForSpace = "생성 가능한 공간 대기";
    [SerializeField] private string _waitingForCarrots = CResourceText.Carrot + " 부족";

    private Canvas _canvas;
    private RectTransform _buildingRect;
    private string _lastHint;
    private CRecruitmentBuilding _shownBuilding;
    private float _nextBuildingRefresh;
    private bool _showingRestore;

    private void Awake()
    {
        _canvas = GetComponent<Canvas>();

        if (_bossChoicePanel != null)
        {
            _bossChoicePanel.SetActive(false);
        }

        if (_buildingPanel != null)
        {
            _buildingRect = (RectTransform)_buildingPanel.transform;
            _buildingPanel.SetActive(false);
        }
    }

    private void OnEnable()
    {
        _wallet.Changed += RefreshBalance;
        _construction.BossChoicesChanged += RefreshBossChoices;
        EnableVillageHud();
    }

    private void Start()
    {
        _income.text = $"{_wallet.NetIncome:+0.##;-0.##;0} / 초";

        foreach (SBuildButton entry in _buildButtons)
        {
            entry.Price.text = _construction.Cost(entry.Option).ToString();
        }

        RefreshBossChoices();
    }

    private void LateUpdate()
    {
        UpdateVillageHud();
        string hint = _construction.PlacementMessage;

        if (_lastHint != hint)
        {
            _lastHint = hint;
            _hint.text = hint;
        }

        RefreshBuildingInformation();
        _selection.VisibleBuilding = _shownBuilding;
        CRecruitmentBuilding.RefreshOutpostBars(_canvas, _selection.SelectionCamera, _shownBuilding);
        _construction.DisplayRanges(_shownBuilding,
            _cultivate != null && _hoverTarget == _cultivate.transform ? _pendingPatch : null);
    }

    private void RefreshBuildingInformation()
    {
        if (_buildingPanel == null || _selection == null)
        {
            return;
        }

        CRecruitmentBuilding building = _selection.SelectedBuilding;

        if (_construction.HasPendingBossChoice || _shrine?.Choosing == true || building == null ||
            !building.isActiveAndEnabled || !PositionBuildingPanel(building))
        {
            _shownBuilding = null;

            if (_buildingPanel.activeSelf)
            {
                _buildingPanel.SetActive(false);
            }

            return;
        }

        if (_shownBuilding == building && Time.unscaledTime < _nextBuildingRefresh)
        {
            return;
        }

        _shownBuilding = building;
        _showingRestore = building.IsRuined;
        RefreshUpgradeButton();

        _nextBuildingRefresh = Time.unscaledTime + 0.1f;
        _buildingName.text = $"{building.DisplayName} · {building.Settlement.Name}";
        _buildingLevel.text = $"{_levelLabel} {building.Level}";
        RefreshCultivation(building);
        string status = DescribeRecruitment(building);
        _buildingStatus.text = building.BossName == null ? status : $"{building.BossName}\n{status}";
        RefreshArmory(building);
        RefreshHall(building);
        _housePanel.gameObject.SetActive(building.IsHouse);

        if (building.IsHouse)
        {
            string details = DescribeHouse(building);

            if (_houseDetails.text != details)
            {
                _houseDetails.text = details;
                UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(_housePanel);
                PositionBuildingPanel(building);
            }
        }

        if (!_buildingPanel.activeSelf)
        {
            _buildingPanel.SetActive(true);
        }
    }

    private bool PositionBuildingPanel(CRecruitmentBuilding building)
    {
        Camera view = _selection.SelectionCamera;

        if (view == null)
        {
            return false;
        }

        Vector3 screen = view.WorldToScreenPoint(building.InformationAnchor);

        if (screen.z < view.nearClipPlane || screen.z > view.farClipPlane || !view.pixelRect.Contains(screen))
        {
            return false;
        }

        RectTransform parent = (RectTransform)_buildingRect.parent;
        Camera uiCamera = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, uiCamera, out Vector2 local))
        {
            return false;
        }

        Rect area = parent.rect;
        Vector2 size = _buildingRect.rect.size;
        Vector2 pivot = _buildingRect.pivot;
        local.x = Mathf.Clamp(local.x, area.xMin + size.x * pivot.x, area.xMax - size.x * (1f - pivot.x));
        float extra = building.Armory != null ? _armoryPanel.anchoredPosition.y : 0;

        if (building.BossDefinition != null && _hallPanel != null)
        {
            extra = _hallPanel.anchoredPosition.y;
        }

        if (building.IsHouse)
        {
            extra = _housePanel.anchoredPosition.y + _housePanel.rect.height * (1 - _housePanel.pivot.y);
        }

        local.y = Mathf.Min(local.y + _buildingPanelGap + size.y * pivot.y, area.yMax - size.y * (1f - pivot.y) - extra - 8);
        _buildingRect.localPosition = new Vector3(local.x, local.y, _buildingRect.localPosition.z);
        return true;
    }

    private static string DescribeLookout(CRecruitmentBuilding building, int level)
    {
        COutpostOption option = building.LookoutSettings;
        SUnitWeaponSettings weapon = building.LookoutWeapon(level);
        string power = Stat(weapon.AttackPower, CServiceOption.At(option.AttackPower, level));
        string penetration = Stat(weapon.ArmorPenetration, option.LookoutDefinition?.Weapon.ArmorPenetration ?? 0);
        return $"공격력 {power} x {building.EffectiveRate(level):0.##}rps / AP {penetration}";

        static string Stat(float value, float baseline)
        {
            float delta = value - baseline;
            return Mathf.Approximately(delta, 0) ? $"{value:0.##}" :
                $"{value:0.##} <color=#A4EBAD>(+{delta:0.##})</color>";
        }
    }

    private static string DescribeHouse(CRecruitmentBuilding building)
    {
        SProductionBonus bonus = building.NextRecruitInfo(out string weapon);
        System.Collections.Generic.List<string> lines = new();

        void Add(string label, float value, string suffix = "%")
        {
            if (value > 0)
            {
                lines.Add($"{label} +{value:0.##}{suffix}");
            }
        }

        Add("최대 체력", bonus.Health);
        Add("체력 재생", bonus.Regen, "%/초");
        Add("공격력", bonus.Attack);
        Add("방어력", bonus.FlatArmor, "");
        Add("방어력", bonus.ArmorPercent);
        Add("이동 속도", bonus.MovePercent);
        Add("장탄수", bonus.Magazine, "발");
        Add("방어 관통력", bonus.Penetration, "");

        string effects = lines.Count == 0 ? "적용 중인 보너스 없음" : string.Join("\n", lines);
        return $"<color=#FFE5AC>다음 충원 무기  ·  {weapon}</color>\n{effects}";
    }

    private string DescribeRecruitment(CRecruitmentBuilding building)
    {
        if (building.Service != null)
        {
            return building.ServiceDescription(building.Level);
        }

        if (building.AwaitsBoss)
        {
            return _bossChoicePending;
        }

        if (building.IsOutpost)
        {
            string status = building.IsRuined ? "파손 · 기존 구역 내 건설·강화 가능" : DescribeLookout(building, building.Level);
            return $"체력 {Mathf.CeilToInt(building.Durability)}/{building.MaxDurability:0} · {_outpostGarrison} {building.AssignedGuards}/{building.GuardCapacity}\n{status}";
        }

        if (building.IsHouse)
        {
            building.CountResidents(out int followers, out int guards, out int reserves);
            int total = followers + guards + reserves;
            string status = $"부하 {total}/{building.Capacity}  ·  재충원 {CResourceText.Carrot} {building.RefillCost}";

            int incoming = building.Transfers(true);
            int outgoing = building.Transfers(false);

            if (incoming > 0)
            {
                status += $" · 지원 도착 예정 {incoming}";
            }

            if (total + incoming < building.Capacity)
            {
                int next = Mathf.CeilToInt(building.ReplacementSeconds);
                string reason = next > 0 ? $"재충원 {next}초" : building.NeedsCarrots ?
                    _waitingForCarrots : _waitingForSpace;
                status += $" · {reason}";
            }

            string dispatched = outgoing > 0 ? $"  ·  파견 {outgoing}" : "";
            return $"{status}\n대장 {followers}  ·  전초기지 {guards}  ·  예비대 {reserves - outgoing}{dispatched}";
        }

        if (building.HasLiveUnit)
        {
            return _leaderActive;
        }

        string waiting = building.HasSpawned ? _leaderRespawning : _leaderSpawning;
        int seconds = Mathf.CeilToInt(building.ReplacementSeconds);

        if (seconds > 0)
        {
            return $"{waiting} · {seconds}초";
        }

        return building.NeedsCarrots
            ? $"{waiting}\n{_waitingForCarrots} · {building.RefillCost}개 필요"
            : $"{waiting}\n{_waitingForSpace}";
    }

    private void RefreshBalance()
    {
        _balance.text = _wallet.Balance.ToString("N0");
        _income.text = $"{_wallet.NetIncome:+0.##;-0.##;0} / 초";

        foreach (SBuildButton entry in _buildButtons)
        {
            entry.Button.interactable = _construction.CanBegin(entry.Option);
        }
    }

    private void RefreshBossChoices()
    {
        RefreshBalance();

        if (_bossChoicePanel == null)
        {
            return;
        }

        bool picking = _construction.HasPendingBossChoice;
        _bossChoicePanel.SetActive(picking);
        _selectedCandidate = -1;

        if (!picking)
        {
            return;
        }

        for (int i = 0; i < _bossChoiceLabels.Length; i++)
        {
            TMP_Text label = _bossChoiceLabels[i];
            bool available = i < _construction.BossChoices.Count;
            label.transform.parent.gameObject.SetActive(available);

            if (available)
            {
                CBossHallOption.SBossCandidate candidate = _construction.BossChoices[i];
                label.text = candidate.DisplayName;
                _bossSubtitles[i].text = candidate.Subtitle;

                if (_bossChoicePortraits != null && i < _bossChoicePortraits.Length && _bossChoicePortraits[i] != null)
                {
                    RawImage portrait = _bossChoicePortraits[i];
                    portrait.texture = candidate.Definition.Portrait;
                    portrait.uvRect = candidate.Definition.PortraitUV;
                    portrait.enabled = portrait.texture != null;
                }

            }
        }

        FitBossLayout();
        SelectCandidate(0);
    }

    public void SelectCandidate(int index)
    {
        int count = _construction.BossChoices.Count;

        if (!_construction.HasPendingBossChoice || index < 0 || index >= count)
        {
            return;
        }

        _selectedCandidate = index;

        for (int i = 0; i < count; i++)
        {
            bool selected = i == index;
            TMP_Text label = _bossChoiceLabels[i];
            RectTransform choice = (RectTransform)label.transform.parent;
            choice.anchoredPosition = new Vector2((i - (count - 1) * 0.5f) * 390, selected ? 10 : 0);
            label.color = selected ? Gold : Color.white;
            _bossSubtitles[i].color = selected ? Gold : Color.white;
        }
    }

    public void AppointCandidate()
    {
        if (_selectedCandidate >= 0 && _construction.HasPendingBossChoice)
        {
            _construction.ChooseBoss(_selectedCandidate);
        }
    }

    private void OnRectTransformDimensionsChange() => FitBossLayout();

    private void FitBossLayout()
    {
        if (_bossLayout != null && transform is RectTransform root)
        {
            Rect area = root.rect;
            _bossLayout.localScale = Vector3.one * Mathf.Min(1f, area.width / 1220f, area.height / 940f);

            if (_rewardLayout != null)
            {
                _rewardLayout.localScale = _bossLayout.localScale;
            }
        }
    }

    private void OnDisable()
    {
        DisableVillageHud();
        _wallet.Changed -= RefreshBalance;
        _construction.BossChoicesChanged -= RefreshBossChoices;
    }
}
