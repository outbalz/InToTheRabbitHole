using System;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(Canvas))]
[DefaultExecutionOrder(100)]
public sealed class CConstructionHud : MonoBehaviour
{
    [Serializable]
    private struct SBuildButton
    {
        public Button Button;
        public Text Price;
        public int Option;
    }

    [SerializeField] private CVillageConstruction _construction;
    [SerializeField] private CCarrotWallet _wallet;
    [SerializeField] private Text _balance;
    [SerializeField] private Text _income;
    [SerializeField] private Text _hint;
    [SerializeField] private SBuildButton[] _buildButtons;
    [Header("Boss selection")]
    [SerializeField] private GameObject _bossChoicePanel;
    [SerializeField] private Text[] _bossChoiceLabels;
    [Header("Building information")]
    [SerializeField] private CUnitSelectionManager _selection;
    [SerializeField] private GameObject _buildingPanel;
    [SerializeField] private Text _buildingName;
    [SerializeField] private Text _buildingLevel;
    [SerializeField] private Text _buildingStatus;
    [SerializeField, Min(0f)] private float _buildingPanelGap = 12f;
    [SerializeField] private string _levelLabel = "레벨";
    [SerializeField] private string _leaderActive = "대장 활동 중";
    [SerializeField] private string _bossChoicePending = "대장 선택 대기";
    [SerializeField] private string _leaderSpawning = "대장 생성 대기";
    [SerializeField] private string _leaderRespawning = "대장 리스폰";
    [SerializeField] private string _supportAssigned = "부하 1/1 · 대장 소속";
    [SerializeField] private string _supportAtOutpost = "부하 1/1 · 전초기지 소속";
    [SerializeField] private string _outpostGarrison = "배속 병력";
    [SerializeField] private string _supportInReserve = "부하 1/1 · 예비대 대기";
    [SerializeField] private string _supportSpawning = "부하 0/1 · 첫 충원 대기";
    [SerializeField] private string _supportRefilling = "부하 0/1 · 재충원";
    [SerializeField] private string _waitingForSpace = "생성 가능한 공간 대기";
    [SerializeField] private string _waitingForCarrots = "당근 부족";

    private Font _systemFont;
    private Canvas _canvas;
    private RectTransform _buildingRect;
    private string _lastHint;
    private CRecruitmentBuilding _shownBuilding;
    private float _nextBuildingRefresh;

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

        Font defaultFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        _systemFont = Font.CreateDynamicFontFromOSFont(
            new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR" }, 24);

        if (_systemFont == null)
        {
            return;
        }

        foreach (Text label in GetComponentsInChildren<Text>(true))
        {
            if (label.font == defaultFont)
            {
                label.font = _systemFont;
            }
        }
    }

    private void OnEnable()
    {
        _wallet.Changed += RefreshBalance;
        _construction.BossChoicesChanged += RefreshBossChoices;
    }

    private void Start()
    {
        _income.text = $"+{_wallet.CarrotsPerSecond:0.##} / 초";

        foreach (SBuildButton entry in _buildButtons)
        {
            entry.Price.text = _construction.Cost(entry.Option).ToString();
        }

        RefreshBossChoices();
    }

    private void LateUpdate()
    {
        string hint = _construction.PlacementMessage;

        if (_lastHint != hint)
        {
            _lastHint = hint;
            _hint.text = hint;
        }

        RefreshBuildingInformation();
    }

    private void RefreshBuildingInformation()
    {
        if (_buildingPanel == null || _selection == null)
        {
            return;
        }

        CRecruitmentBuilding building = _selection.SelectedBuilding;

        if (building == null || !building.isActiveAndEnabled || !PositionBuildingPanel(building))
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
        _nextBuildingRefresh = Time.unscaledTime + 0.1f;
        _buildingName.text = building.DisplayName;
        _buildingLevel.text = $"{_levelLabel} {building.Level}";
        string status = DescribeRecruitment(building);
        _buildingStatus.text = building.BossName == null ? status : $"{building.BossName}\n{status}";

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
        local.y = Mathf.Min(local.y + _buildingPanelGap + size.y * pivot.y, area.yMax - size.y * (1f - pivot.y));
        _buildingRect.localPosition = new Vector3(local.x, local.y, _buildingRect.localPosition.z);
        return true;
    }

    private string DescribeRecruitment(CRecruitmentBuilding building)
    {
        if (building.AwaitsBoss)
        {
            return _bossChoicePending;
        }

        if (building.IsOutpost)
        {
            return $"{_outpostGarrison} {building.AssignedGuards}/{building.GuardCapacity}";
        }

        if (building.HasLiveUnit)
        {
            if (!building.IsHouse)
            {
                return _leaderActive;
            }

            return building.HasAssignedOutpost ? _supportAtOutpost : building.HasAssignedLeader ? _supportAssigned : _supportInReserve;
        }

        string waiting = building.IsHouse
            ? (building.HasSpawned ? _supportRefilling : _supportSpawning)
            : (building.HasSpawned ? _leaderRespawning : _leaderSpawning);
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
        _balance.text = $"당근  {_wallet.Balance:N0}";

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

        if (!picking)
        {
            return;
        }

        for (int i = 0; i < _bossChoiceLabels.Length; i++)
        {
            Text label = _bossChoiceLabels[i];
            bool available = i < _construction.BossChoices.Count;
            label.transform.parent.gameObject.SetActive(available);

            if (available)
            {
                label.text = _construction.BossChoices[i].DisplayName;
            }
        }
    }

    private void OnDisable()
    {
        _wallet.Changed -= RefreshBalance;
        _construction.BossChoicesChanged -= RefreshBossChoices;
    }

    private void OnDestroy()
    {
        if (_systemFont != null)
        {
            Destroy(_systemFont);
        }
    }
}
