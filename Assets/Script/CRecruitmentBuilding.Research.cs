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
    internal int HallCost(int index, int discount) => Mathf.CeilToInt(
        (HallSettings.BaseCost + _hallLevels[index] * HallSettings.CostStep) * (100 - discount) / 100f);

    internal void ResearchHall(int index)
    {
        if (!isActiveAndEnabled || HallSettings == null || BossDefinition == null || index < 0 ||
            index >= _hallLevels.Length || _hallLevels[index] >= HallCap || !_wallet.TrySpend(HallCost(index, Discount)))
        {
            return;
        }

        _hallLevels[index]++;

        if (LiveBoss != null)
        {
            ApplyProduction(LiveBoss);
        }
    }
}
