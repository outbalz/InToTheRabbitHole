using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class CConstructionHud
{
    [SerializeField] private RectTransform _hallPanel;
    [SerializeField] private Button[] _hallButtons = System.Array.Empty<Button>();

    private void RefreshHall(CRecruitmentBuilding building)
    {
        if (_hallPanel == null)
        {
            return;
        }

        CBossHallOption settings = building.HallSettings;
        bool show = settings != null && building.BossDefinition != null;
        _hallPanel.gameObject.SetActive(show);

        if (!show)
        {
            return;
        }

        for (int i = 0; i < _hallButtons.Length; i++)
        {
            Button button = _hallButtons[i];
            button.interactable = true;
            button.GetComponentInChildren<TMP_Text>().text = "대장 연구  ·  " + CStudyPanel.Branches[i] + "  ›";
        }
    }
}
