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

        int discount = building.Discount;

        for (int i = 0; i < _hallButtons.Length; i++)
        {
            int level = building.HallLevel(i);
            int cost = building.HallCost(i, discount);
            bool capped = level >= building.HallCap;
            string cap = building.HallCap == int.MaxValue ? "무제한" : building.HallCap.ToString();
            string label = i == 0 ? $"능력치 +{settings.StatPercent:0.#}%" :
                i == 1 ? $"패시브 +{settings.PassivePercent:0.#}%" : $"자동시전 +{settings.SkillPercent:0.#}%";
            string action = capped ? "상한 도달" : $"당근 {cost}";

            if (!capped && discount > 0)
            {
                action = $"<color=#FFE5AC>{action} (-{discount}%)</color>";
            }

            Button button = _hallButtons[i];
            button.interactable = !capped && _wallet.Balance >= cost;
            button.GetComponentInChildren<TMP_Text>().text = $"{label}   Lv. {level}/{cap}   {action}";
        }
    }
}
