using TMPro;
using UnityEngine;
using UnityEngine.UI;
using EReward = SOShrineRewards.EReward;

public sealed partial class CConstructionHud
{
    [SerializeField] private RectTransform _rewardLayout;
    [SerializeField] private Button _acceptReward;
    [SerializeField] private CRewardView[] _rewardViews;
    private int _rewardIndex;

    [System.Serializable]
    private sealed class CRewardView
    {
        public Button Button;
        public RawImage Portrait;
        public TMP_Text Icon, Title, Effect, Detail;
        [System.NonSerialized] public Vector2 Position;
    }

    private void BindCandidateTips()
    {
        for (int i = 0; i < _bossChoicePortraits.Length; i++)
        {
            int index = i;
            GameObject choice = _bossChoicePortraits[i].transform.parent.gameObject;
            choice.GetComponent<CHudHover>().Hover = over => ShowCandidateTip(index, over);
        }
    }

    private void ShowCandidateTip(int index, bool over)
    {
        if (!over || index >= _construction.BossChoices.Count)
        {
            _candidateTip.Panel.gameObject.SetActive(false);
            return;
        }

        CBossHallOption.SBossCandidate candidate = _construction.BossChoices[index];
        Vector2 bounds = ((RectTransform)transform).rect.size / _bossLayout.localScale.x;
        Vector2 size = _candidateTip.Show(BossDetails(candidate.Definition, candidate.DisplayName), bounds);
        float x = ((RectTransform)_bossChoiceLabels[index].transform.parent).anchoredPosition.x;
        float edge = Mathf.Max(0, (bounds.x - size.x) / 2 - 10);
        float side = Mathf.Abs(x) < 1 ? Mathf.Min(edge, size.x / 2 + 229) :
            Mathf.Clamp(x - Mathf.Sign(x) * (size.x / 2 + 196), -edge, edge);
        _candidateTip.Panel.anchoredPosition = new Vector2(side, Mathf.Max(0, 225 - size.y / 2));
    }

    private string BossDetails(SOUnitDefinition unit, string name, CUnitStats live = null, CRecruitmentBuilding hall = null)
    {
        string stats = live != null ? LiveStats(live, hall) : unit.StatDescription;

        if (string.IsNullOrWhiteSpace(stats))
        {
            stats = $"체력  {unit.MaximumHealth:0.#}     방어력  {unit.Armor:0.#}     이동 속도  {unit.MoveSpeed:0.##}";

            stats += $"\n공격력  {unit.Weapon.AttackPower:0.#}     관통력  {unit.Weapon.ArmorPenetration:0.#}     사거리  {unit.Weapon.MaximumRange:0.#}";
        }

        return $"<color=#FFE5AC><size=26>{name}</size></color>\n{stats}\n\n" +
            AbilityDetails(unit, live, hall) +
            HallDetails(unit.HallBonus);
    }

    private static string HallDetails(SOUnitDefinition.CHallBonus bonus)
    {
        if (bonus == null || (!bonus.AffectsHouse && bonus.CostDiscount == 0))
        {
            return "\n\n<color=#FFE5AC>보스 홀</color>  추가 효과 없음";
        }

        System.Collections.Generic.List<string> effects = new();

        void Add(string label, float value, string suffix = "%")
        {
            if (value > 0)
            {
                effects.Add($"{label} +{value:0.##}{suffix}");
            }
        }

        Add("체력", bonus.HealthPercent);
        Add("공격력", bonus.AttackPercent);
        Add("방어력", bonus.ArmorPercent);
        Add("방어력", bonus.FlatArmor, "");
        Add("이동 속도", bonus.MovePercent);

        if (bonus.Shotgun != null)
        {
            effects.Add("산탄총 지급 (무기고 직접 선택 우선)");
            Add("산탄총 공격력", bonus.ShotgunAttackPercent);
        }

        string description = bonus.AffectsHouse ? "주택 충원 유닛  " + string.Join(" · ", effects) : "";

        if (bonus.CostDiscount > 0)
        {
            description += (bonus.AffectsHouse ? "\n" : "") + $"정착지 건설·강화 비용 -{bonus.CostDiscount}%";
        }

        return $"\n\n<color=#FFE5AC>보스 홀  ·  소속 정착지</color>\n{description}";
    }

    private static string LiveStats(CUnitStats stats, CRecruitmentBuilding hall)
    {
        System.Text.StringBuilder text = new System.Text.StringBuilder(384);
        int column = 0;

        void Append(EStatType stat, string label, bool optional = false)
        {
            float value = stats.Get(stat);
            float delta = value - stats.Base(stat);
            bool changed = !Mathf.Approximately(delta, 0);

            if (optional && !changed)
            {
                return;
            }

            if (column > 0)
            {
                text.Append(column % 2 == 0 ? "\n" : "      ");
            }

            column++;
            text.Append(label).Append("  ").Append(value.ToString("0.##"));

            if (changed)
            {
                text.Append(delta > 0 ? " <color=#A4EBAD>" : " <color=#FFA393>");
                text.Append('(').Append(delta.ToString("+0.##;-0.##")).Append(")</color>");
            }
        }

        Append(EStatType.MaximumHealth, "최대 체력");
        Append(EStatType.Armor, "방어력");
        Append(EStatType.AttackPower, "공격력");
        Append(EStatType.ArmorPenetration, "관통력");
        Append(EStatType.MoveSpeed, "이동 속도");
        Append(EStatType.AttackRange, "사거리");
        Append(EStatType.AreaRadius, "효과 반경", true);
        Append(EStatType.MagazineSize, "장탄수", true);
        Append(EStatType.AttackSpeed, "공격 속도 배율", true);
        Append(EStatType.ReloadSpeed, "재장전 배율", true);
        Append(EStatType.HealthRegen, "전투 재생(%)", true);
        Append(EStatType.DamageReduction, "피해 감소(%)", true);
        Append(EStatType.GuardRadius, "호위 거리", true);
        Append(EStatType.DamageTransfer, "추가 분담(%p)", true);
        Append(EStatType.SkillCooldownReduction, "쿨다운 감소(%)", true);
        SProductionBonus production = stats.Production;
        bool first = true;

        void BuildingEffect(string name)
        {
            text.Append(first ? "\n\n<color=#FFE5AC>적용 중인 효과</color>\n" : "  ·  ");
            first = false;
            text.Append(name);
        }

        if (production.Regen > 0)
        {
            BuildingEffect("의료소");
        }

        float research = hall?.HallSettings != null ? hall.HallLevel(0) * hall.HallSettings.StatPercent : 0;

        if (research > 0)
        {
            BuildingEffect($"능력치 연구 Lv. {hall.HallLevel(0)}");
        }

        if (production.Attack > research || production.Magazine > 0 || production.Penetration > 0)
        {
            BuildingEffect("무기고");
        }

        if (production.Health > research)
        {
            BuildingEffect("온실");
        }

        for (int i = 0; i < stats.EffectCount; i++)
        {
            if (!stats.TryGetActiveEffect(i, out SOUnitEffect data, out int count, out float seconds))
            {
                continue;
            }

            BuildingEffect(data.DisplayName);

            if (count > 1)
            {
                text.Append(" ×").Append(count);
            }

            if (!float.IsPositiveInfinity(seconds))
            {
                text.Append(" (").Append(Mathf.CeilToInt(seconds)).Append("초)");
            }
        }

        return text.ToString();
    }

    private string UpgradeTip()
    {
        if (_shownBuilding != null && _shownBuilding.IsRuined)
        {
            return $"자동 복구 · {CResourceText.Carrot} {_shownBuilding.RepairCost} · 기본 {_shownBuilding.RestoreSeconds:0.#}초\n반경 {_shownBuilding.RepairRadius:0.#}m 안에 적이 없으면 복구를 시작합니다.\n체력이 가득 차면 재가동하고, 복구 중 체력이 0이 되면 전액 환불합니다.";
        }

        if (_shownBuilding != null && _shownBuilding.ConstructionLocked)
        {
            return "이 정착지의 전초기지를 복구하면 다시 강화할 수 있습니다.";
        }

        SOBuildingProgression.CStep step = _shownBuilding?.NextStep;

        if (step == null)
        {
            return "최고 레벨입니다.";
        }

        string effect = _shownBuilding.Service != null ? _shownBuilding.ServiceDescription(_shownBuilding.Level + 1) :
            _shownBuilding.IsOutpost ?
            $"정원 +{step.ExtraGuards}   방어 반경 +{step.ExtraDefenseRadius:0.#}   탐지 반경 +{step.ExtraDetectionRadius:0.#}\n" +
            DescribeLookout(_shownBuilding, _shownBuilding.Level + 1) :
            _shownBuilding.IsHouse ? DescribeHouseUpgrade(_shownBuilding) :
            $"재소환 시간 ×{step.DelayMultiplier:0.##}   정원 +{step.ExtraSupport}";
        string requirement = _shownBuilding.CanUpgrade ? "" : $"\n{_shownBuilding.UnlockHint}";
        return $"{_shownBuilding.DisplayName} Lv. {_shownBuilding.Level + 1}  ·  {CResourceText.Carrot} {_shownBuilding.UpgradeCost}{requirement}\n{effect}";
    }

    private static string DescribeHouseUpgrade(CRecruitmentBuilding house)
    {
        SOBuildingProgression.SHouseStats current = house.HouseStats(house.Level);
        SOBuildingProgression.SHouseStats next = house.HouseStats(house.Level + 1);
        return $"정원 {current.Residents} → {next.Residents}명   재충원 {CResourceText.Carrot} {current.Cost} → {next.Cost}   {current.Delay:0.##} → {next.Delay:0.##}초\n" +
            $"최대 체력 +{current.HealthPercent:0.##}% → +{next.HealthPercent:0.##}%   방어력 +{current.Armor:0.##} → +{next.Armor:0.##}";
    }

    private void BindRewards()
    {
        for (int i = 0; i < _rewardViews.Length; i++)
        {
            int index = i;
            CRewardView view = _rewardViews[i];
            view.Position = ((RectTransform)view.Button.transform).anchoredPosition;
            view.Button.onClick.AddListener(() => SelectReward(index));
        }

        _acceptReward.onClick.AddListener(() => _shrine.Choose(_rewardIndex));
    }

    private void ShowRewardChoices()
    {
        FitBossLayout();
        _rewardTitle.text = $"당근 신단  Lv. {_shrine.Level}";

        for (int i = 0; i < _rewardViews.Length; i++)
        {
            SOShrineRewards.CRule rule = _shrine.Reward(i);
            CRewardView view = _rewardViews[i];
            view.Title.text = rule.Title;
            view.Effect.text = _shrine.Offer(i);
            view.Detail.text = rule.Description;
            SOUnitDefinition captain = rule.CaptainDefinition;
            bool portrait = view.Portrait != null && captain != null && captain.Portrait != null;
            view.Icon.gameObject.SetActive(!portrait);

            if (view.Portrait != null)
            {
                view.Portrait.gameObject.SetActive(portrait);
                view.Portrait.texture = portrait ? captain.Portrait : null;
            }

            if (portrait)
            {
                view.Portrait.uvRect = captain.PortraitUV;
                continue;
            }

            int icon = rule.Effect == EReward.Greenhouse ? 3 : (int)rule.Building;
            view.Icon.text = !rule.Unique && rule.Effect is EReward.Carrots or EReward.Income ? CResourceText.Carrot :
                transform.Find("Building Menu/" + Facilities[icon] + "/Icon").GetComponent<TMP_Text>().text;
        }

        SelectReward(0);
    }

    private void SelectReward(int index)
    {
        _rewardIndex = index;

        for (int i = 0; i < _rewardViews.Length; i++)
        {
            CRewardView view = _rewardViews[i];
            bool active = i == index;
            ((RectTransform)view.Button.transform).anchoredPosition = view.Position + Vector2.up * (active ? 12 : 0);
            view.Title.color = view.Icon.color = view.Effect.color = active ? Gold : Color.white;
        }
    }
}
