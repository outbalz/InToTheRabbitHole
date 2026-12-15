using System.Collections.Generic;
using UnityEngine;

public sealed partial class CVillageConstruction
{
    private readonly struct SZone
    {
        internal readonly Vector3 Origin;
        internal readonly float Radius;

        internal SZone(Vector3 origin, float radius)
        {
            Origin = origin;
            Radius = radius;
        }

        internal bool Contains(Vector3 point) =>
            CNavigationScheduler.PlanarDistanceSquared(point, Origin) <= Radius * Radius;
    }

    private readonly List<SZone> _zones = new();
    private readonly List<SZone> _lastZones = new();
    private readonly List<(float Start, float End)> _covered = new();
    private readonly List<LineRenderer> _arcs = new();
    private readonly List<LineRenderer> _rings = new();
    private int _usedArcs, _usedRings;
    private const float Turn = Mathf.PI * 2;

    private void CollectZones(int option)
    {
        _zones.Clear();

        if (_protectedObjective != null)
        {
            _zones.Add(new SZone(_protectedObjective.position, _shrineBuildRadius));
        }

        CBuildingOption choice = _options[option];

        if (choice is CGreenhouseOption)
        {
            return;
        }

        if (choice is COutpostOption)
        {
            if (CPathableGridHandler.HasInstance && CPathableGridHandler.Instance.Navigation != null)
            {
                foreach (CUnitManager unit in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
                {
                    if (unit.TeamId == choice.TeamId && unit.IsAlive && unit.isActiveAndEnabled &&
                        unit.Role != EUnitNavigationRole.Enemy)
                    {
                        _zones.Add(new SZone(unit.transform.position, _allyBuildRadius));
                    }
                }
            }

            return;
        }

        foreach (CRecruitmentBuilding building in _built)
        {
            if (building != null && building.isActiveAndEnabled && building.DefenseTeam == choice.TeamId &&
                (building.TypeIndex == 0 || building.IsOutpost))
            {
                _zones.Add(new SZone(building.transform.position, building.IsOutpost ? _outpostBuildRadius : _hallBuildRadius));
            }
        }
    }

    internal bool InBuildZone(int option, Vector3 point)
    {
        CollectZones(option);

        foreach (SZone zone in _zones)
        {
            if (zone.Contains(point))
            {
                return true;
            }
        }

        return false;
    }

    private LineRenderer GetLine(List<LineRenderer> pool, Transform prefab, int index)
    {
        if (index == pool.Count)
        {
            pool.Add(Instantiate(prefab, transform).GetComponent<LineRenderer>());
        }

        LineRenderer line = pool[index];
        line.gameObject.SetActive(true);
        return line;
    }

    private static void HideUnused(List<LineRenderer> pool, int used)
    {
        for (int i = used; i < pool.Count && pool[i].gameObject.activeSelf; i++)
        {
            pool[i].gameObject.SetActive(false);
        }
    }

    private void DrawArc(SZone zone, float start, float end)
    {
        if (end - start < 0.00001f)
        {
            return;
        }

        LineRenderer line = GetLine(_arcs, _buildBoundaryPrefab, _usedArcs++);
        line.loop = false;
        line.useWorldSpace = false;
        line.transform.position = zone.Origin + Vector3.up * 0.12f;
        int segments = Mathf.Max(1, Mathf.CeilToInt(192 * (end - start) / Turn));
        line.positionCount = segments + 1;

        for (int i = 0; i <= segments; i++)
        {
            float angle = Mathf.Lerp(start, end, (float)i / segments);
            line.SetPosition(i, new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * zone.Radius);
        }
    }

    // Each intersecting disc covers one angular interval, split at zero if necessary.
    private void DrawExposedBoundary(int index)
    {
        SZone zone = _zones[index];
        float r = zone.Radius;
        _covered.Clear();

        for (int j = 0; j < _zones.Count; j++)
        {
            if (j == index)
            {
                continue;
            }

            SZone other = _zones[j];
            float s = other.Radius;
            Vector3 delta = other.Origin - zone.Origin;
            float d = Mathf.Sqrt(delta.x * delta.x + delta.z * delta.z);

            if (d + r <= s && (s > r || j < index))
            {
                return;
            }

            if (d >= r + s || d + s <= r || d <= 0)
            {
                continue;
            }

            float center = Mathf.Atan2(delta.z, delta.x);
            float half = Mathf.Acos(Mathf.Clamp((d * d + r * r - s * s) / (2 * d * r), -1, 1));
            float start = Mathf.Repeat(center - half, Turn);
            float end = start + 2 * half;
            _covered.Add((start, Mathf.Min(end, Turn)));

            if (end > Turn)
            {
                _covered.Add((0, end - Turn));
            }
        }

        _covered.Sort();
        float cursor = 0;

        foreach ((float start, float end) in _covered)
        {
            DrawArc(zone, cursor, start);
            cursor = Mathf.Max(cursor, end);
        }

        DrawArc(zone, cursor, Turn);
    }

    private void UpdateBoundary()
    {
        CollectZones(_selected);
        bool changed = _zones.Count != _lastZones.Count;

        for (int i = 0; !changed && i < _zones.Count; i++)
        {
            changed = _zones[i].Radius != _lastZones[i].Radius || _zones[i].Origin != _lastZones[i].Origin;
        }

        if (!changed)
        {
            return;
        }

        _lastZones.Clear();
        _lastZones.AddRange(_zones);
        _usedArcs = 0;

        for (int i = 0; i < _zones.Count; i++)
        {
            DrawExposedBoundary(i);
        }

        HideUnused(_arcs, _usedArcs);
    }

    private void Ring(Vector3 center, float radius, bool highlight = false)
    {
        if (radius <= 0 || _serviceBoundaryPrefab == null)
        {
            return;
        }

        LineRenderer line = GetLine(_rings, _serviceBoundaryPrefab, _usedRings++);
        line.transform.position = center + Vector3.up * 0.14f;
        line.transform.localScale = new Vector3(radius, 1, radius);
        line.widthMultiplier = _serviceBoundaryPrefab.GetComponent<LineRenderer>().widthMultiplier * (highlight ? 3 : 1);
    }

    internal void DisplayRanges(CRecruitmentBuilding selected)
    {
        bool building = _selected >= 0;
        bool placing = building && _preview != null && _preview.activeSelf;
        bool house = building && _options[_selected] is CRecruitHouseOption;
        _usedRings = 0;

        if (building && _buildBoundaryPrefab != null)
        {
            UpdateBoundary();
        }

        CRecruitmentBuilding target = building ? _upgradeTarget : selected;
        Vector3 center = default;
        float radius = 0;

        if (placing && _options[_selected] is CServiceOption service)
        {
            center = _preview.transform.position;
            radius = CServiceOption.At(service.Radius, 1);
        }
        else if (target != null)
        {
            center = target.transform.position;
            radius = target.BonusRadius;

            if (building && target.Service != null && target.NextStep != null)
            {
                radius = CServiceOption.At(target.Service.Radius, target.Level + 1);
            }
        }

        Ring(center, radius);

        foreach (CRecruitmentBuilding b in _built)
        {
            if (b == null || !b.isActiveAndEnabled)
            {
                continue;
            }

            if (house && b.BonusRadius > 0)
            {
                Ring(b.transform.position, b.BonusRadius);
            }

            bool affected = radius > 0 && (b.IsHouse || (b.TypeIndex == 0 && target?.Hall == null)) &&
                CNavigationScheduler.PlanarDistanceSquared(center, b.transform.position) <= radius * radius;
            b.Highlight(affected);

            if (affected)
            {
                Ring(b.transform.position, b.HighlightRadius, true);
            }
        }

        HideUnused(_rings, _usedRings);
    }

    private void ClearRanges()
    {
        _lastZones.Clear();
        HideUnused(_arcs, 0);
        HideUnused(_rings, 0);

        foreach (CRecruitmentBuilding building in _built)
        {
            if (building != null)
            {
                building.Highlight(false);
            }
        }
    }
}
