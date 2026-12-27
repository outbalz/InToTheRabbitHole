using UnityEngine;
using UnityEngine.UI;

public sealed partial class CConstructionHud
{
    [SerializeField] private RectTransform _hallPanel;
    [SerializeField] private Button _hallStudy, _studyShortcut;

    [SerializeField] private Button _hallExchange;
    private TMPro.TMP_Text _exchangeLabel;

    private void BindExchange()
    {
        if (_hallExchange == null)
        {
            return;
        }

        _exchangeLabel = _hallExchange.GetComponentInChildren<TMPro.TMP_Text>(true);
        Bind((RectTransform)_hallExchange.transform, () => _shownBuilding == null ? "" :
            _shownBuilding.ExchangeBlock() ?? "다른 정착지의 대장 관저 또는 대장을 선택합니다.\n부대와 연구를 유지하며 소속을 바꿉니다.\n정원 초과 인원은 재배정됩니다. 현재 명령은 유지됩니다.\n재교환 대기시간 " + _shownBuilding.HallSettings.ExchangeCooldown + "초");
        _hallExchange.onClick.AddListener(() =>
        {
            if (_shownBuilding != null && _selection.SelectedBuilding == _shownBuilding &&
                _construction.BeginExchange(_shownBuilding))
            {
                _keywords?.Hide();
                _selection.ClearBuildingSelection();
                _shownBuilding = null;
                _buildingPanel.SetActive(false);
            }
        });
    }

    private void RefreshHall(CRecruitmentBuilding building)
    {
        if (_hallPanel == null)
        {
            return;
        }

        CBossHallOption settings = building.HallSettings;
        bool show = settings != null && building.BossDefinition != null;
        _hallPanel.gameObject.SetActive(show);

        if (show && _hallExchange != null)
        {
            _hallExchange.interactable = building.ExchangeBlock() == null && _construction.HasExchangeTarget(building);

            if (_exchangeLabel != null)
            {
                _exchangeLabel.text = building.ExchangeSeconds > 0 ? $"교환 {building.ExchangeSeconds}초" : "대장 교환";
            }
        }
    }

    private CRecruitmentBuilding StudyTarget()
    {
        for (int i = 0; _selection != null && i < _selection.SelectedUnits.Count; i++)
        {
            CUnitManager leader = _selection.SelectedUnits[i];

            if (leader != null && leader.Stats.Home is CRecruitmentBuilding home &&
                home.isActiveAndEnabled && home.HallSettings != null && home.BossDefinition?.BossSkill != null)
            {
                return home;
            }
        }

        for (int i = 0; i < _construction.Buildings.Count; i++)
        {
            CRecruitmentBuilding hall = _construction.Buildings[i];

            if (hall != null && hall.isActiveAndEnabled && hall.HallSettings != null && hall.BossDefinition?.BossSkill != null)
            {
                return hall;
            }
        }

        return null;
    }
}
