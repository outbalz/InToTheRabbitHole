using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class CConstructionHud
{
    private static readonly string[] ResearchNames = { "[K02|공격력]", "[K06|장탄수]", "[K14|관통력]" };

    private static string ResearchPrice(int cost, int discount, bool capped)
    {
        if (capped)
        {
            return "상한 도달";
        }

        string price = $"{CResourceText.Carrot} {cost}";
        return discount > 0 ? $"<color=#FFE5AC>{price} (-{discount}%)</color>" : price;
    }

    private void BindArmory()
    {
        for (int i = 0; i < _hallButtons.Length; i++)
        {
            int index = i;
            _hallButtons[i].onClick.AddListener(() =>
            {
                if (_shownBuilding != null && _selection.SelectedBuilding == _shownBuilding)
                {
                    OpenStudies(_shownBuilding, index * 18);
                    _nextBuildingRefresh = 0;
                }
            });
        }

        for (int i = 0; i < _equipmentButtons.Length; i++)
        {
            int index = i;
            _equipmentButtons[i].onClick.AddListener(() => ArmoryAction(index, false));
            _researchButtons[i].onClick.AddListener(() => ArmoryAction(index, true));
        }
    }

    private void ArmoryAction(int index, bool research)
    {
        if (_shownBuilding == null || _shownBuilding.Armory == null || _selection.SelectedBuilding != _shownBuilding)
        {
            return;
        }

        if (research)
        {
            _shownBuilding.Research(index);
        }
        else
        {
            _shownBuilding.ChooseWeapon(index);
        }

        _nextBuildingRefresh = 0;
    }

    private void RefreshArmory(CRecruitmentBuilding building)
    {
        CArmoryOption settings = building.Armory;
        _armoryPanel.gameObject.SetActive(settings != null);

        if (settings == null)
        {
            return;
        }

        int discount = building.Discount;
        int cost = building.ResearchCost(discount);
        _researchTitle.text = _keywords.Format(_researchTitle, _armoryPanel, "공유 연구");

        for (int i = 0; i < _researchButtons.Length; i++)
        {
            Button choice = _equipmentButtons[i];
            Transform selected = choice.transform.Find("Selected");

            if (selected != null)
            {
                selected.gameObject.SetActive(building.WeaponChoice == i);
            }

            choice.GetComponentInChildren<TMP_Text>().color = building.WeaponChoice == i ? Gold : Color.white;
            choice.targetGraphic.color = building.WeaponChoice == i ?
                new Color32(85, 112, 103, 255) : new Color32(43, 55, 69, 255);
            Button button = _researchButtons[i];
            int level = building.ResearchLevel(i);
            bool capped = level >= building.LimitFor(i);
            string value = i == 0 ? $"{settings.AttackPerResearch * _construction.ResearchMultiplier:0.##}%" :
                i == 1 ? settings.MagazinePerResearch.ToString() : $"{settings.PenetrationPerResearch:0.#}%p";
            string action = ResearchPrice(cost, discount, capped);
            button.interactable = !capped && _wallet.Balance >= cost;
            TMP_Text label = button.GetComponentInChildren<TMP_Text>();
            string Bonus(int rank) => i == 0 ? $"+{rank * settings.AttackPerResearch * _construction.ResearchMultiplier:0.##}%" :
                i == 1 ? $"+{rank * settings.MagazinePerResearch}" : $"+{rank * settings.PenetrationPerResearch:0.#}";
            label.text = _keywords.Format(label, _armoryPanel,
                $"{ResearchNames[i]} +{value}   Lv. {level}/{building.LimitFor(i)}   {action}",
                current: Bonus(level), next: Bonus(capped ? level : level + 1),
                context: capped ? "공유 연구 · 상한 도달" : "공유 연구 · 현재 → 연구 후");
        }
    }
}
