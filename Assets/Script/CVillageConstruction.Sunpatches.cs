using UnityEngine;

public sealed partial class CVillageConstruction
{
    private CSunpatch[] _sunpatches = System.Array.Empty<CSunpatch>();

    internal void RefreshSunpatches()
    {
        float income = 0;

        foreach (CSettlement town in Towns)
        {
            town.LostIncomeRate = 0;
        }


        foreach (CSunpatch patch in _sunpatches)
        {
            if (patch == null || !patch.isActiveAndEnabled)
            {
                continue;
            }

            SSettlementPlot plot = patch.Plot;
            CRecruitmentBuilding owner = null;
            float nearest = float.PositiveInfinity;

            foreach (CRecruitmentBuilding building in _built)
            {
                if (building == null || !building.isActiveAndEnabled || building.Settlement?.Outpost == null || !building.ExpansionEnabled)
                {
                    continue;
                }

                CRecruitmentBuilding post = building.Settlement.Outpost;
                float radius = building.IsOutpost ? _outpostBuildRadius : Expansion(building.TypeIndex);

                if (radius <= 0 || !post.isActiveAndEnabled)
                {
                    continue;
                }

                SZone zone = new(building, radius, Vector2.zero);
                float distance = zone.Priority(plot.Center, plot);

                if (float.IsPositiveInfinity(distance))
                {
                    continue;
                }

                // Keep a connected settlement's claim, including while its tower is ruined.
                if (post == patch.Owner)
                {
                    owner = post;
                    break;
                }

                if (distance < nearest)
                {
                    owner = post;
                    nearest = distance;
                }
            }

            income += patch.Assign(owner);

            if (owner != null && owner.IsRuined && patch.Cultivated)
            {
                owner.Settlement.LostIncomeRate += owner.PotentialIncome;
            }
        }

        _wallet.SetSunpatchIncome(income);
    }

    internal CSunpatch NextPatch(CRecruitmentBuilding post, out float income)
    {
        income = 0;
        CSunpatch next = null;
        float nearest = float.PositiveInfinity;

        if (post == null || !post.IsOutpost || !post.isActiveAndEnabled || post.ConstructionLocked)
        {
            return null;
        }

        foreach (CSunpatch patch in _sunpatches)
        {
            if (patch == null || !patch.isActiveAndEnabled || patch.Owner != post)
            {
                continue;
            }

            if (patch.Cultivated)
            {
                income += post.SunpatchIncome;
                continue;
            }

            float distance = CNavigationScheduler.PlanarDistanceSquared(post.transform.position, patch.transform.position);

            if (distance < nearest)
            {
                nearest = distance;
                next = patch;
            }
        }

        return next;
    }

    internal bool TryCultivate(CRecruitmentBuilding post, CSunpatch patch)
    {
        if (patch == null || patch != NextPatch(post, out _) || !_wallet.TrySpend(post.CultivationCost, "자생지 개척"))
        {
            return false;
        }

        patch.Cultivate();
        RefreshSunpatches();
        return true;
    }

    private bool OverlapsSunpatch(SSettlementPlot candidate)
    {
        foreach (CSunpatch patch in _sunpatches)
        {
            if (patch != null && patch.isActiveAndEnabled)
            {
                SSettlementPlot field = patch.Plot;

                if (field.Overlaps(candidate, candidate.Center - field.Center))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void ExcludeSunpatches(CGrid<bool> grid)
    {
        Vector2 origin = new(grid.OriginPosition.x, grid.OriginPosition.z);
        Vector3 pivot = _preview.transform.position;
        bool radial = _faceAwayFromShrine;
        Vector2 offset = radial ? Vector2.zero : _candidatePlot.Center - new Vector2(pivot.x, pivot.z);
        Vector2 shrine = new(ShrineCenter.x, ShrineCenter.z);
        float step = grid.CellSize;

        foreach (CSunpatch patch in _sunpatches)
        {
            if (patch == null || !patch.isActiveAndEnabled)
            {
                continue;
            }

            SSettlementPlot field = patch.Plot;
            Vector2 center = (field.Center - origin - offset) / step;
            float radius = (field.Reach + _candidatePlot.Reach + (radial ? _candidatePlot.Center.magnitude : 0)) / step;
            int left = Mathf.Max(0, Mathf.FloorToInt(center.x - radius));
            int right = Mathf.Min(grid.Width - 1, Mathf.CeilToInt(center.x + radius));
            int bottom = Mathf.Max(0, Mathf.FloorToInt(center.y - radius));
            int top = Mathf.Min(grid.Height - 1, Mathf.CeilToInt(center.y + radius));

            for (int y = bottom; y <= top; y++)
            {
                for (int x = left; x <= right; x++)
                {
                    int index = y * grid.Width + x;

                    if (_territory[index] == 0)
                    {
                        continue;
                    }

                    Vector2 point = origin + new Vector2(x, y) * step;
                    SSettlementPlot plot = _candidatePlot;
                    if (radial)
                    {
                        Vector2 inward = shrine - point;
                        plot = new SSettlementPlot(plot, plot.Center, inward.sqrMagnitude > .0001f ? inward.normalized : Vector2.up);
                    }

                    if (field.Overlaps(plot, point + (radial ? plot.Center : offset) - field.Center))
                    {
                        _territory[index] = 0;
                    }
                }
            }
        }
    }
}
