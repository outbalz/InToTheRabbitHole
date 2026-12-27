using System.Collections.Generic;
using UnityEngine;

// Buildings keep the same settlement throughout upgrades and changes to nearby plots.
internal sealed class CSettlement
{
    internal readonly int[] Budget = new int[7];
    internal readonly float[] Policy = new float[7];
    internal float Regen;
    internal int Services;
    internal SOUnitDefinition Hall;
    internal bool Allows(int index) => (Services & (1 << index)) != 0;
    internal readonly string Name;
    internal readonly int Number;
    internal int Weapon;
    internal bool WeaponSelected;
    internal bool Disabled;
    internal int ExpansionVersion;
    internal Vector3? Rear;
    internal float LostIncomeRate;
    internal CRecruitmentBuilding Outpost;
    internal readonly List<CRecruitmentBuilding> Posts = new();

    internal void RefreshPosts()
    {
        Outpost = null;

        foreach (CRecruitmentBuilding post in Posts)
        {
            if (post != null && !post.IsRuined && (Outpost == null || post.Level > Outpost.Level))
            {
                Outpost = post;
            }
        }

        if (Disabled && Outpost != null)
        {
            ExpansionVersion++;
        }

        Rear = null;
        Disabled = Posts.Count > 0 && Outpost == null;
        Outpost ??= Posts.Count > 0 ? Posts[0] : null;
    }

    internal CSettlement(int number)
    {
        Number = number;
        Name = number == 0 ? "중앙" : $"외곽 {number}";
    }
}

internal readonly struct SSettlementPlot
{
    internal readonly Vector2 Center;
    private readonly Vector2 _right, _forward, _extent;
    internal float Reach => _extent.magnitude;

    private float Projection(Vector2 axis) =>
        Mathf.Abs(Vector2.Dot(axis, _right)) * _extent.x + Mathf.Abs(Vector2.Dot(axis, _forward)) * _extent.y;

    internal bool Overlaps(SSettlementPlot other, Vector2 delta) =>
        Mathf.Abs(Vector2.Dot(delta, _right)) < _extent.x + other.Projection(_right) &&
        Mathf.Abs(Vector2.Dot(delta, _forward)) < _extent.y + other.Projection(_forward) &&
        Mathf.Abs(Vector2.Dot(delta, other._right)) < other._extent.x + Projection(other._right) &&
        Mathf.Abs(Vector2.Dot(delta, other._forward)) < other._extent.y + Projection(other._forward);

    internal SSettlementPlot(Vector3 center, Quaternion rotation, Vector3 half)
    {
        Vector3 right = rotation * Vector3.right;
        Center = new Vector2(center.x, center.z);
        _right = new Vector2(right.x, right.z);
        _forward = new Vector2(-right.z, right.x);
        _extent = new Vector2(half.x, half.z);
    }

    internal SSettlementPlot(Transform marker, Vector3 center, Vector3 size)
    {
        Vector3 world = marker.TransformPoint(center);
        Center = new Vector2(world.x, world.z);
        _right = new Vector2(marker.right.x, marker.right.z);
        _forward = new Vector2(marker.forward.x, marker.forward.z);
        _extent = new Vector2(Mathf.Abs(marker.lossyScale.x * size.x), Mathf.Abs(marker.lossyScale.z * size.z)) * 0.5f;
    }

    // In the boundary map each candidate cell has its own radial orientation.
    internal SSettlementPlot(SSettlementPlot source, Vector2 offset, Vector2 forward)
    {
        Vector2 right = new(forward.y, -forward.x);
        Center = right * offset.x + forward * offset.y;
        _right = right * source._right.x + forward * source._right.y;
        _forward = right * source._forward.x + forward * source._forward.y;
        _extent = source._extent;
    }

    private float PointDistance(Vector2 delta)
    {
        float x = Mathf.Max(0, Mathf.Abs(Vector2.Dot(delta, _right)) - _extent.x);
        float y = Mathf.Max(0, Mathf.Abs(Vector2.Dot(delta, _forward)) - _extent.y);
        return x * x + y * y;
    }

    internal Vector3 ClosestPoint(Vector3 point)
    {
        Vector2 delta = new Vector2(point.x, point.z) - Center;
        Vector2 edge = Center + _right * Mathf.Clamp(Vector2.Dot(delta, _right), -_extent.x, _extent.x)
            + _forward * Mathf.Clamp(Vector2.Dot(delta, _forward), -_extent.y, _extent.y);
        return new Vector3(edge.x, point.y, edge.y);
    }

    private float CornerDistance(Vector2 delta, SSettlementPlot other)
    {
        Vector2 u = other._right * other._extent.x;
        Vector2 v = other._forward * other._extent.y;
        return Mathf.Min(Mathf.Min(PointDistance(delta + u + v), PointDistance(delta + u - v)),
            Mathf.Min(PointDistance(delta - u + v), PointDistance(delta - u - v)));
    }

    // Overlaps are separately rejected by the grid. For disjoint rectangles a closest pair includes a corner.
    internal float GapSquared(SSettlementPlot other, Vector2 delta) =>
        other._extent == Vector2.zero ? PointDistance(delta) :
            Mathf.Min(CornerDistance(delta, other), other.CornerDistance(-delta, this));
}

public sealed partial class CVillageConstruction
{
    private readonly CSettlement _central = new(0);
    private CSettlement _placement;
    private int _outpostSerial;
    private string _zoneMessage;
    private readonly List<LineRenderer> _arcs = new();
    private readonly List<LineRenderer> _rings = new();
    private int _usedArcs, _usedRings;

    private readonly struct SZone
    {
        internal readonly Vector2 Center;
        internal readonly float Radius;
        internal readonly CSettlement Owner;
        internal readonly SSettlementPlot Plot;
        internal readonly bool Extension;
        private readonly Vector2 _plotOffset;
        private readonly bool _outpost;

        internal SZone(Vector3 position, float radius, CSettlement owner)
        {
            Center = new Vector2(position.x, position.z);
            Radius = radius;
            Owner = owner;
            Plot = default;
            Extension = false;
            _plotOffset = default;
            _outpost = false;
        }

        internal SZone(CRecruitmentBuilding source, float radius, Vector2 offset)
        {
            Plot = source.Plot;
            _outpost = source.IsOutpost;
            Vector3 pivot = source.transform.position;
            Center = _outpost ? new Vector2(pivot.x, pivot.z) : Plot.Center - offset;
            _plotOffset = Center + offset - Plot.Center;
            Radius = radius;
            Owner = source.Settlement;
            Extension = !_outpost;
        }

        // The outpost grants a circular area, but all competing owners are ranked by the same plot gap.
        internal float Priority(Vector2 position, SSettlementPlot candidate, Vector2 offset = default)
        {
            Vector2 delta = position - Center;
            float distance = Extension ? Plot.GapSquared(candidate, delta + offset) : delta.sqrMagnitude;

            if (distance > Radius * Radius)
            {
                return float.PositiveInfinity;
            }

            return _outpost ? Plot.GapSquared(candidate, delta + _plotOffset + offset) : distance;
        }
    }

    private readonly List<SZone> _zones = new();
    private readonly List<SZone> _exclusions = new();
    private readonly Dictionary<CSettlement, int> _hallCounts = new();
    private readonly HashSet<CSettlement> _armoryOwners = new();
    private SSettlementPlot _candidatePlot, _localPlot;
    private bool _townOverlay;
    private float Expansion(int type) => type switch
    {
        0 => _hallBuildRadius,
        1 => _houseBuildRadius,
        4 => _clinicBuildRadius,
        5 => _armoryBuildRadius,
        _ => 0
    };

    private void CollectZones(int option, bool radialMap = false)
    {
        _zones.Clear();
        _exclusions.Clear();
        _hallCounts.Clear();
        _armoryOwners.Clear();
        CBuildingOption choice = _options[option];
        bool outpost = choice is COutpostOption;
        Vector2 offset = default;
        _candidatePlot = default;

        if (radialMap)
        {
            _candidatePlot = _localPlot;
        }
        else if (_previewPlot != null)
        {
            _candidatePlot = new SSettlementPlot(_previewPlot.transform, _previewPlot.center, _previewPlot.size);
            Vector3 pivot = _preview.transform.position;
            offset = _candidatePlot.Center - new Vector2(pivot.x, pivot.z);
        }

        if (_protectedObjective != null)
        {
            float radius = choice is CGreenhouseOption ? GreenhouseRange : _shrineBuildRadius;
            (outpost ? _exclusions : _zones).Add(new SZone(_protectedObjective.position, radius, _central));
        }

        if (choice is CGreenhouseOption)
        {
            return;
        }

        foreach (CRecruitmentBuilding building in _built)
        {
            if (building == null || !building.isActiveAndEnabled || building.DefenseTeam != choice.TeamId)
            {
                continue;
            }

            if (outpost)
            {
                if (building.IsOutpost && _outpostSpacing > 0)
                {
                    _exclusions.Add(new SZone(building.transform.position, _outpostSpacing, building.Settlement));
                }

                if (!Granted(EFacilityReward.Front))
                {
                    continue;
                }
            }

            if (building.Armory != null)
            {
                _armoryOwners.Add(building.Settlement);
            }

            if (building.TypeIndex == 0)
            {
                _hallCounts.TryGetValue(building.Settlement, out int count);
                _hallCounts[building.Settlement] = count + 1;
            }

            if (building.IsOutpost)
            {
                _zones.Add(new SZone(building, _outpostBuildRadius, offset));
            }
            else if (building.ExpansionEnabled && building.Settlement != _central && Expansion(building.TypeIndex) > 0)
            {
                _zones.Add(new SZone(building, Expansion(building.TypeIndex), offset));
            }
        }

        if (outpost && CPathableGridHandler.HasInstance && CPathableGridHandler.Instance.Navigation != null)
        {
            foreach (CUnitManager unit in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
            {
                if (unit.TeamId == choice.TeamId && unit.IsAlive && unit.isActiveAndEnabled &&
                    unit.Role != EUnitNavigationRole.Enemy)
                {
                    _zones.Add(new SZone(unit.transform.position, _allyBuildRadius, null));
                }
            }
        }
    }

    private bool HallFull(CSettlement owner) =>
        _hallCounts.TryGetValue(owner, out int count) && count >= _hallsPerSettlement;

    internal bool InBuildZone(int option, Vector3 point)
    {
        CollectZones(option);
        _placement = null;
        Vector2 position = new(point.x, point.z);

        if (OverlapsSunpatch(_candidatePlot))
        {
            _zoneMessage = "당근 자생지에는 건설할 수 없습니다";
            return false;
        }

        bool nearAlly = _options[option] is not COutpostOption;

        float nearest = float.PositiveInfinity;

        foreach (SZone zone in _zones)
        {
            float distance = zone.Priority(position, _candidatePlot);

            if (zone.Owner == null && !float.IsInfinity(distance))
            {
                nearAlly = true;
            }

            if (zone.Owner == null && _placement != null)
            {
                continue;
            }

            if (distance < nearest || (_placement == null && zone.Owner != null && !float.IsInfinity(distance)))
            {
                nearest = distance;
                _placement = zone.Owner;

                if (_placement == _central)
                {
                    break;
                }
            }
        }

        foreach (SZone exclusion in _exclusions)
        {
            if (exclusion.Owner == _placement && _placement != _central)
            {
                continue;
            }

            if ((position - exclusion.Center).sqrMagnitude <= exclusion.Radius * exclusion.Radius)
            {
                _zoneMessage = exclusion.Owner == _central ? "중앙 정착지 밖에 건설하세요" :
                    $"다른 전초기지에서 {_outpostSpacing}m 초과 거리를 확보하세요";
                return false;
            }
        }

        if (!nearAlly || float.IsPositiveInfinity(nearest))
        {
            _zoneMessage = _options[option] switch
            {
                CGreenhouseOption => $"신단 반경 {GreenhouseRange}m 이내에만 건설 가능",
                COutpostOption => $"아군 반경 {_allyBuildRadius}m 이내에 건설하세요",
                _ => "중앙 정착지 안이나 외곽 정착지에 이어서 건설하세요"
            };
            return false;
        }

        if (_placement?.Disabled == true && _options[option] is COutpostOption)
        {
            _zoneMessage = $"{_placement.Name} · 전초기지를 먼저 수리하세요";
            return false;
        }

        if (_options[option] is CArmoryOption && _armoryOwners.Contains(_placement))
        {
            _zoneMessage = $"{_placement.Name} · 정착지당 무기고 1채 한도";
            return false;
        }

        if (_options[option] is CBossHallOption && HallFull(_placement))
        {
            _zoneMessage = $"{_placement.Name} · 정착지당 대장 관저 {_hallsPerSettlement}채 한도";
            return false;
        }

        return true;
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

    // Zero marks unavailable cells, one marks potential new outposts, and settlements start at two.
    private const int SettlementOffset = 2;
    private float[] _nearest;
    private int[] _territory;
    private readonly Dictionary<(int Owner, int Edge), (int Next, float Inset)> _edges = new();
    private readonly List<(int Owner, int Edge)> _edgeStarts = new();
    private MaterialPropertyBlock _boundaryTint;
    private static readonly int BoundaryColor = Shader.PropertyToID("_BaseColor");
    private static readonly int LegacyColor = Shader.PropertyToID("_Color");
    private readonly List<Vector3> _outline = new();
    private float _nextBoundary;
    private Quaternion _boundaryRotation;
    private int _boundaryCount = -1;

    private void PaintZone(CGrid<bool> grid, SZone zone, bool exclude, bool hall)
    {
        float reach = zone.Radius + (zone.Extension ? zone.Plot.Reach + _candidatePlot.Reach : 0);
        bool radial = !_townOverlay && _faceAwayFromShrine && (zone.Extension || zone.Owner != null && zone.Owner != _central);
        Vector2 shrine = new(ShrineCenter.x, ShrineCenter.z);

        if (radial && zone.Extension)
        {
            reach += _candidatePlot.Center.magnitude;
        }

        float step = grid.CellSize;
        Vector2 origin = new(grid.OriginPosition.x, grid.OriginPosition.z);
        Vector2 cell = (zone.Center - origin) / step;
        int bottom = Mathf.Max(0, Mathf.FloorToInt(cell.y - reach / step));
        int top = Mathf.Min(grid.Height - 1, Mathf.CeilToInt(cell.y + reach / step));
        int owner = zone.Owner == null ? 1 : zone.Owner.Number + SettlementOffset;

        if (!_townOverlay && (exclude || (zone.Owner?.Disabled == true && _options[_selected] is COutpostOption) ||
            (hall && HallFull(zone.Owner)) || (_options[_selected] is CArmoryOption && _armoryOwners.Contains(zone.Owner))))
        {
            owner = 0;
        }

        for (int y = bottom; y <= top; y++)
        {
            float z = origin.y + y * step;
            float span = reach * reach - (z - zone.Center.y) * (z - zone.Center.y);

            if (span < 0)
            {
                continue;
            }

            float half = Mathf.Sqrt(span) / step;
            int left = Mathf.Max(0, Mathf.CeilToInt(cell.x - half));
            int right = Mathf.Min(grid.Width - 1, Mathf.FloorToInt(cell.x + half));

            if (right < left)
            {
                continue;
            }

            if (exclude || zone.Owner == null)
            {
                if (exclude && zone.Owner != _central && Granted(EFacilityReward.Front))
                {
                    int same = zone.Owner.Number + SettlementOffset;

                    for (int x = left; x <= right; x++)
                    {
                        int index = y * grid.Width + x;

                        if (_territory[index] != same)
                        {
                            _territory[index] = 0;
                        }
                    }
                }
                else
                {
                    System.Array.Fill(_territory, owner, y * grid.Width + left, right - left + 1);
                }

                continue;
            }

            for (int x = left; x <= right; x++)
            {
                int index = y * grid.Width + x;
                if (!_townOverlay && _options[_selected] is COutpostOption && _territory[index] == 0 && float.IsInfinity(_nearest[index]))
                {
                    continue;
                }

                Vector2 position = new(origin.x + x * step, z);
                SSettlementPlot candidate = _candidatePlot;

                if (radial)
                {
                    Vector2 inward = shrine - position;
                    Vector2 forward = inward.sqrMagnitude > 0.0001f ? inward.normalized : Vector2.up;
                    candidate = new SSettlementPlot(_candidatePlot, _candidatePlot.Center, forward);
                }

                float distance = zone.Priority(position, candidate, radial ? candidate.Center : default);

                if (distance < _nearest[index])
                {
                    _nearest[index] = zone.Owner == _central ? -1 : distance;
                    _territory[index] = owner;
                }
            }
        }
    }

    private void AddEdge(int owner, int start, int end, float inset)
    {
        _edgeStarts.Add((owner, start));
        _edges.Add((owner, start), (end, inset));
    }

    private void ApplyBoundaryColor(LineRenderer line, int owner)
    {
        foreach (CRecruitmentBuilding hall in _built)
        {
            if (hall == null || !hall.isActiveAndEnabled || hall.TypeIndex != 0 ||
                hall.Settlement.Number + SettlementOffset != owner || hall.BossDefinition == null)
            {
                continue;
            }

            Color theme = hall.BossDefinition.PortraitTheme;
            theme.a = line.sharedMaterial.GetColor(BoundaryColor).a;
            _boundaryTint ??= new MaterialPropertyBlock();
            _boundaryTint.SetColor(BoundaryColor, theme);
            _boundaryTint.SetColor(LegacyColor, theme);
            line.SetPropertyBlock(_boundaryTint);
            return;
        }

        // Reused lines must fall back to the prefab material when no boss has been appointed.
        line.SetPropertyBlock(null);
    }

    private void UpdateBoundary()
    {
        if (!CPathableGridHandler.HasInstance || _preview == null)
        {
            return;
        }

        bool moving = _options[_selected] is COutpostOption;
        Quaternion rotation = _faceAwayFromShrine ? Quaternion.identity : _preview.transform.rotation;

        if (_boundaryCount == _built.Count && rotation == _boundaryRotation && Time.unscaledTime < _nextBoundary)
        {
            return;
        }

        _boundaryCount = _built.Count;
        _boundaryRotation = rotation;
        _nextBoundary = Time.unscaledTime + (moving ? 0.1f : 1f);
        CollectZones(_selected, _faceAwayFromShrine);
        DrawBoundary(CPathableGridHandler.Grid);
    }

    private void DrawBoundary(CGrid<bool> grid)
    {
        int width = grid.Width;
        int height = grid.Height;
        int length = width * height;

        if (_territory == null || _territory.Length != length)
        {
            _territory = new int[length];
            _nearest = new float[length];
        }

        System.Array.Clear(_territory, 0, length);
        System.Array.Fill(_nearest, float.PositiveInfinity);
        bool hall = !_townOverlay && _options[_selected] is CBossHallOption;

        // Paint allied reach first, then assign eligible cells to existing settlements.
        foreach (SZone zone in _zones)
        {
            if (zone.Owner == null)
            {
                PaintZone(grid, zone, false, hall);
            }
        }

        foreach (SZone zone in _zones)
        {
            if (zone.Owner != null)
            {
                PaintZone(grid, zone, false, hall);
            }
        }

        foreach (SZone zone in _exclusions)
        {
            PaintZone(grid, zone, true, false);
        }

        if (!_townOverlay)
        {
            ExcludeSunpatches(grid);
        }

        _usedArcs = 0;
        _edgeStarts.Clear();
        _edges.Clear();

        // Connect edge midpoints at each square of four adjacent samples.
        int stride = (width + 2) * 2;
        float inset = Mathf.Min(grid.CellSize * 0.3f, _buildBoundaryPrefab.GetComponent<LineRenderer>().widthMultiplier * 0.8f);

        for (int y = -1; y < height; y++)
        {
            for (int x = -1; x < width; x++)
            {
                int index = y * width + x;
                int a = x >= 0 && y >= 0 ? _territory[index] : 0;
                int b = x + 1 < width && y >= 0 ? _territory[index + 1] : 0;
                int c = x + 1 < width && y + 1 < height ? _territory[index + width + 1] : 0;
                int d = x >= 0 && y + 1 < height ? _territory[index + width] : 0;

                if (a == b && b == c && c == d)
                {
                    continue;
                }

                int bottom = (y + 1) * stride + (x + 1) * 2;
                int right = bottom + 3;
                int top = bottom + stride;
                int left = bottom + 1;

                if (a != 0 && a != b)
                {
                    AddEdge(a, bottom, d != a ? left : c == a ? right : top, b == 0 ? 0 : -inset);
                }

                if (b != 0 && b != c)
                {
                    AddEdge(b, right, a != b ? bottom : d == b ? top : left, c == 0 ? 0 : -inset);
                }

                if (c != 0 && c != d)
                {
                    AddEdge(c, top, b != c ? right : a == c ? left : bottom, d == 0 ? 0 : inset);
                }

                if (d != 0 && d != a)
                {
                    AddEdge(d, left, c != d ? top : b == d ? bottom : right, a == 0 ? 0 : inset);
                }
            }
        }

        foreach ((int owner, int start) in _edgeStarts)
        {
            int current = start;
            _outline.Clear();

            while (_edges.Remove((owner, current), out (int Next, float Inset) segment))
            {
                float x = current % stride / 2 - 1 + (current % 2 == 0 ? 0.5f : 0f);
                float z = current / stride - 1 + (current % 2 == 1 ? 0.5f : 0f);
                Vector3 world = grid.OriginPosition + new Vector3(x, 0, z) * grid.CellSize;
                world += (current % 2 == 0 ? Vector3.right : Vector3.forward) * segment.Inset;
                world.y = grid.GetSurfaceHeight(world) + 0.12f;
                _outline.Add(world);
                current = segment.Next;
            }

            if (_outline.Count < 3)
            {
                continue;
            }

            LineRenderer line = GetLine(_arcs, _buildBoundaryPrefab, _usedArcs++);
            ApplyBoundaryColor(line, owner);
            line.loop = true;
            line.useWorldSpace = true;
            line.positionCount = _outline.Count;

            for (int i = 0; i < _outline.Count; i++)
            {
                line.SetPosition(i, _outline[i]);
            }
        }

        HideUnused(_arcs, _usedArcs);
    }

    private void Ring(Vector3 center, float radius, bool highlight = false, bool shortfall = false)
    {
        if (radius <= 0 || _serviceBoundaryPrefab == null)
        {
            return;
        }

        LineRenderer line = GetLine(_rings, _serviceBoundaryPrefab, _usedRings++);

        if (shortfall || Tool == EBuildingTool.Demolish)
        {
            Color tint = shortfall ? new Color(1f, 0.84f, 0.1f, 0.9f) : new Color(1f, 0.28f, 0.18f, 0.86f);
            _boundaryTint ??= new MaterialPropertyBlock();
            _boundaryTint.SetColor(BoundaryColor, tint);
            _boundaryTint.SetColor(LegacyColor, tint);
            line.SetPropertyBlock(_boundaryTint);
        }
        else
        {
            line.SetPropertyBlock(null);
        }

        line.transform.position = center + Vector3.up * 0.14f;
        line.transform.localScale = new Vector3(radius, 1, radius);
        line.widthMultiplier = _serviceBoundaryPrefab.GetComponent<LineRenderer>().widthMultiplier * (highlight ? 3 : 1);
    }

    internal void DisplayRanges(CRecruitmentBuilding selected, CSunpatch focus = null)
    {
        bool showBatch = Tool == EBuildingTool.Upgrade && _upgradeTarget != null && _showUpgradeBatch;
        bool building = _selected >= 0;
        bool placing = building && _preview != null && _preview.activeSelf;
        bool house = building && _options[_selected] is CRecruitHouseOption;
        _usedRings = 0;

        bool overlay = _buildBoundaryPrefab != null && Application.isFocused && !StudiesOpen && !PolicyOpen &&
            !HasPendingBossChoice && !_wallet.Shrine.Choosing && !_wallet.Shrine.Cleared &&
            !CTutorial.Blocking && CInputDispatcher.Held("Tab") && CPathableGridHandler.HasInstance;
        if (_townOverlay != overlay)
        {
            _townOverlay = overlay;
            _boundaryCount = -1;
            HideUnused(_arcs, 0);
        }

        if (_townOverlay)
        {
            if (_boundaryCount != _built.Count || Time.unscaledTime >= _nextBoundary)
            {
                _boundaryCount = _built.Count;
                _nextBoundary = Time.unscaledTime + 1f;
                _zones.Clear();
                _exclusions.Clear();
                _candidatePlot = default;
                CollectTownZones(_zones);
                DrawBoundary(CPathableGridHandler.Grid);
            }
        }
        else if (building && _buildBoundaryPrefab != null)
        {
            UpdateBoundary();
        }

        CRecruitmentBuilding target = building ? _upgradeTarget : Tool == EBuildingTool.None ? selected : null;
        CSettlement owner = target != null ? target.Settlement : placing && !_outside ? _placement : null;
        CServiceOption service = target != null ? target.Service : placing ? _options[_selected] as CServiceOption : null;
        bool hall = target != null ? target.TypeIndex == 0 : placing && _options[_selected] is CBossHallOption;
        bool showSources = house || target != null && target.IsHouse;
        Vector3 center = target != null ? target.transform.position : placing ? _preview.transform.position : default;
        int level = target == null ? 1 : target.Level + (building && target.NextStep != null ? 1 : 0);
        float radius = service is CGreenhouseOption or CClinicOption ? CServiceOption.At(service.Radius, level) : 0;
        Ring(center, radius);

        if (!building && focus != null && target != null && focus.Owner == target && !focus.Cultivated)
        {
            Ring(focus.transform.position, focus.Plot.Reach, true);
        }

        if (placing && _upgradeTarget == null && !_outside)
        {
            bool outpost = _options[_selected] is COutpostOption;
            float reach = outpost ? _outpostBuildRadius : Expansion(_selected);

            if (reach > 0 && (outpost || (_placement?.Outpost != null && !_placement.Disabled)))
            {
                foreach (CSunpatch patch in _sunpatches)
                {
                    if (patch == null || !patch.isActiveAndEnabled || patch.Owner != null)
                    {
                        continue;
                    }

                    SSettlementPlot field = patch.Plot;
                    float gap = outpost ? (field.Center - new Vector2(center.x, center.z)).sqrMagnitude :
                        _candidatePlot.GapSquared(field, field.Center - _candidatePlot.Center);

                    if (gap <= reach * reach)
                    {
                        Ring(patch.transform.position, field.Reach, true);
                    }
                }
            }
        }

        if (!building && target != null && target.RallyPoint is Vector3 rally)
        {
            Ring(rally, 0.85f, true);
            Ring(rally, 0.42f, true);
        }

        foreach (CRecruitmentBuilding b in _built)
        {
            if (b == null || !b.isActiveAndEnabled)
            {
                continue;
            }

            bool same = owner != null && owner == b.Settlement;
            float distance = CNavigationScheduler.PlanarDistanceSquared(center, b.transform.position);
            bool affected = false;
            bool shortfall = false;

            if (Tool == EBuildingTool.Exchange)
            {
                affected = IsExchangeTarget(b);

                if (affected)
                {
                    Ring(b.LiveBoss.transform.position, 1.1f, true);
                }
            }
            else if (showBatch)
            {
                affected = _upgradeBatch.Contains(b);
                shortfall = affected && _upgradeShortfall;
            }
            else if (Tool == EBuildingTool.Upgrade)
            {
                affected = b.CanUpgrade;
                shortfall = affected && _wallet.Balance < b.UpgradeCost;
            }
            else if (Tool == EBuildingTool.Demolish)
            {
                affected = b.CanDemolish;
            }
            else if (showSources)
            {
                if (b.Service is CGreenhouseOption)
                {
                    Ring(b.transform.position, b.Radius);
                    affected = owner != null && distance <= b.Radius * b.Radius;
                }
                else
                {
                    affected = same && (b.Hall?.AffectsHouse == true || b.Service is CArmoryOption or CClinicOption);
                }
            }
            else if (target != null && target.IsOutpost)
            {
                affected = same && b.Armory != null;
            }
            else if (b.IsOutpost)
            {
                affected = same && service is CArmoryOption;
            }
            else if (owner != null && (b.IsHouse || b.TypeIndex == 0 || b.Service is CClinicOption))
            {
                affected = service switch
                {
                    CGreenhouseOption => distance <= radius * radius,
                    CClinicOption or CArmoryOption => same,
                    _ => same && hall && (b.IsHouse || b.Service is CClinicOption &&
                        (target == null || target.Hall?.AffectsMedics == true))
                };
            }

            b.Highlight(affected, shortfall);

            if (affected)
            {
                Ring(b.transform.position, b.HighlightRadius, true, shortfall);
            }
        }

        HideUnused(_rings, _usedRings);
    }

    private void ClearRanges()
    {
        _boundaryCount = -1;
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
