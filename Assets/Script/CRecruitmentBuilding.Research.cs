using UnityEngine;

public sealed partial class CRecruitmentBuilding
{
    internal CBossHallOption HallSettings;
    private readonly int[] _hallLevels = new int[3];
    internal int HallCap => BossDefinition?.BossSkill?.Kind == EBossSkill.Adaptation ?
        int.MaxValue : Level * HallSettings.LevelsPerHallLevel;
    internal int HallLevel(int index) => _hallLevels[index];
    internal float PassivePower => 1 + HallSettings.PassivePercent * _hallLevels[1] / 100;
    internal float SkillPower => 1 + HallSettings.SkillPercent * _hallLevels[2] / 100;
    private readonly int[] _study = new int[3];

    internal void Study(int points)
    {
        int index = 0;

        for (int i = 1; i < _hallLevels.Length; i++)
        {
            if (_hallLevels[i] < _hallLevels[index])
            {
                index = i;
            }
        }

        _study[index] += points;

        if (HallCost(index, Discount) == 0)
        {
            ResearchHall(index);
        }
    }

    internal int HallCost(int index, int discount) => Mathf.Max(0, Mathf.CeilToInt(
        (HallSettings.BaseCost + _hallLevels[index] * HallSettings.CostStep) * (100 - discount) / 100f) - _study[index]);

    internal void ResearchHall(int index)
    {
        if (!isActiveAndEnabled || HallSettings == null || BossDefinition == null || index < 0 ||
            index >= _hallLevels.Length || _hallLevels[index] >= HallCap || !_wallet.TrySpend(HallCost(index, Discount), "대장 연구"))
        {
            return;
        }

        _study[index] = 0;
        _hallLevels[index]++;

        if (index == 2 && BossDefinition.BossSkill?.Kind == EBossSkill.Escort)
        {
            foreach (CUnitManager unit in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
            {
                unit.Stats.RefreshPromotion(this);
            }
        }

        if (LiveBoss != null)
        {
            ApplyProduction(LiveBoss);
        }
    }
}
