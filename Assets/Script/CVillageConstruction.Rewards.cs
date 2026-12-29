using UnityEngine;
using F = EFacilityReward;

public sealed partial class CVillageConstruction
{
    private int _special = -1;
    private readonly System.Collections.Generic.List<int> _researchOrder = new();
    internal int CompletedArmoryResearch => _researchOrder.Count;
    internal float ResearchMultiplier { get; private set; } = 1;
    internal Vector3 ShrineCenter => _protectedObjective != null ? _protectedObjective.position : transform.position;
    private CFacilityRewards Rules => _wallet.Shrine.FacilityValues;
    internal bool Granted(F id) => _wallet != null && _wallet.Shrine != null && _wallet.Shrine.Granted(id);

    internal void ApplyFacilityReward(F id)
    {
        if (id == F.Command)
        {
            foreach (CRecruitmentBuilding hall in _built)
            {
                if (hall != null && hall.LiveBoss is CUnitManager leader)
                {
                    leader.SupportCapacity = hall.LeaderCapacity;
                }
            }
        }

        if (id == F.Remote)
        {
            foreach (CRecruitmentBuilding building in _built)
            {
                if (building != null && building.IsOutpost)
                {
                    building.RefreshDistance();
                }
            }
        }

        _boundaryCount = -1;
        RefreshServices();
    }

    private int PlacementCost(int option, Vector3? position)
    {
        int cost = DiscountedCost(Cost(option), position);

        if (_options[option] is COutpostOption && Granted(F.Front) &&
            (position.HasValue ? _placement?.Outpost != null : _built.Exists(b => b != null && b.IsOutpost && !b.IsRuined)))
        {
            cost = Mathf.CeilToInt(cost * Mathf.Clamp01(1 - Rules.FrontDiscount * 0.01f));
        }

        return cost;
    }

    internal int ResearchLimit(int index) => ArmoryCap + (index == _special ? Rules.SpecialLevels : 0);

    internal void Invest(int index)
    {
        CSoundManager.Bank?.ArmoryResearch.Play();
        ArmoryResearch[index]++;
        _researchOrder.Add(index);
        RefreshServices();
    }

    private void UpdateResearchRewards()
    {
        ResearchMultiplier = 1;

        if (Granted(F.Lab))
        {
            int labs = 0;

            foreach (CRecruitmentBuilding building in _built)
            {
                if (building != null && building.isActiveAndEnabled && building.Armory != null && building.Level >= Rules.LabLevel)
                {
                    labs++;
                }
            }

            ResearchMultiplier += Mathf.Clamp(labs - Rules.LabStart + 1, 0, Rules.LabCount) * Rules.LabRate * 0.01f;
        }

        if (_special >= 0 || !Granted(F.Special))
        {
            return;
        }

        int cap = ArmoryCap;

        if (cap <= 0)
        {
            return;
        }

        _special = FirstAtCap(cap);
    }

    private int FirstAtCap(int cap)
    {
        // 무기고 철거로 공유 상한이 낮아져도 해당 단계에 먼저 도달한 분야를 찾는다.
        for (int i = 0; i < ArmoryResearch.Length; i++)
        {
            if (ArmoryResearch[i] < cap)
            {
                continue;
            }

            int[] levels = new int[ArmoryResearch.Length];

            foreach (int index in _researchOrder)
            {
                if (++levels[index] == cap)
                {
                    return index;
                }
            }

            return i;
        }

        return -1;
    }
}
