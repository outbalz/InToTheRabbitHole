using System.Collections.Generic;
using UnityEngine;

public sealed partial class CVillageConstruction
{
    [Header("건물 식별 실험")]
    [SerializeField, InspectorName("건물 종류와 대장에 따라 지붕 색상 구분")]
    private bool _colorRoofs = true;

    private readonly Dictionary<(Material source, Color color), Material> _roofMaterials = new();
    private readonly Dictionary<Material, Material> _roofSources = new();
    private readonly List<MeshRenderer> _roofRenderers = new();
    private readonly List<Material> _roofSlots = new();
    private bool _lastColorRoofs = true;

    private void CheckRoofSetting()
    {
        if (_lastColorRoofs == _colorRoofs)
        {
            return;
        }

        _lastColorRoofs = _colorRoofs;

        foreach (CRecruitmentBuilding building in _built)
        {
            if (building != null)
            {
                building.RefreshRoof();
            }
        }
    }

    internal void RefreshCommandRoofs(CSettlement town)
    {
        foreach (CRecruitmentBuilding building in _built)
        {
            if (building != null && building.Settlement == town && (building.IsOutpost || building.TypeIndex == 0))
            {
                building.RefreshRoof();
            }
        }
    }

    private Color CommandColor(CSettlement town)
    {
        foreach (CRecruitmentBuilding hall in _built)
        {
            if (hall != null && hall.Settlement == town && hall.TypeIndex == 0 && hall.BossDefinition != null)
            {
                Color theme = hall.BossDefinition.PortraitTheme;
                theme.a = 1f;
                return theme;
            }
        }

        return new Color(.96f, .96f, .94f);
    }

    internal static bool IsRoofMaterial(string id) =>
        id == "Red cedar roof" || id == "House shingles" || id.Contains("M_Roof");

    private Color RoofTint(CRecruitmentBuilding building)
    {
        if (!_colorRoofs || building.Service is CGreenhouseOption || building.IsHouse && building.Level > 3)
        {
            return Color.clear;
        }

        Color color = building.Service switch
        {
            CClinicOption => new Color32(73, 181, 159, 255), // 38 Apothecary sage
            CArmoryOption => new Color(.72f, .415f, .235f),
            _ when building.IsHouse && building.Level == 1 => new Color(.23f, .475f, .57f),
            _ when building.IsHouse && building.Level == 2 => new Color(.17f, .495f, .625f),
            _ when building.IsHouse => new Color(.18f, .435f, .60f),
            _ => CommandColor(building.Settlement)
        };

        color *= .87f;
        color.a = 1f;
        return color;
    }

    // Swap only roof slots. Property blocks remain available to highlights and fire damage.
    internal void ApplyRoof(CRecruitmentBuilding building, GameObject model)
    {
        if (model == null || building.Service is CGreenhouseOption)
        {
            return;
        }

        Color color = RoofTint(building);
        model.GetComponentsInChildren(true, _roofRenderers);

        foreach (MeshRenderer renderer in _roofRenderers)
        {
            renderer.GetSharedMaterials(_roofSlots);
            bool changed = false;

            for (int i = 0; i < _roofSlots.Count; i++)
            {
                Material current = _roofSlots[i];

                if (current == null)
                {
                    continue;
                }

                if (!_roofSources.TryGetValue(current, out Material source))
                {
                    source = current;
                }

                string id = source.name;

                if (!IsRoofMaterial(id))
                {
                    continue;
                }

                Material replacement = source;

                if (color.a > 0f)
                {
                    if (!_roofMaterials.TryGetValue((source, color), out replacement))
                    {
                        replacement = new Material(source) { name = id + " · Village" };
                        replacement.SetColor("_Color", color);
                        _roofMaterials.Add((source, color), replacement);
                        _roofSources.Add(replacement, source);
                    }
                }

                if (replacement != current)
                {
                    _roofSlots[i] = replacement;
                    changed = true;
                }
            }

            if (changed)
            {
                renderer.SetSharedMaterials(_roofSlots);
            }
        }

        _roofRenderers.Clear();
        _roofSlots.Clear();
    }
}

public sealed partial class CRecruitmentBuilding
{
    internal void RefreshRoof()
    {
        _village.ApplyRoof(this, _model);
    }
}
