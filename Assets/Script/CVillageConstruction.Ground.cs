using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class CVillageConstruction
{
    private enum EGroundStyle
    {
        [InspectorName("기존 지면과 흙길")] Original,
        [InspectorName("석재 마당과 돌길")] Stone,
        [InspectorName("전체 흙바닥과 흙길")] Soil
    }

    [Header("정착지 지면 실험")]
    [SerializeField, InspectorName("지면 스타일")] private EGroundStyle _groundStyle = EGroundStyle.Stone;
    [SerializeField, InspectorName("외곽 정착지 연결")] private bool _linkOutposts = true;
    [SerializeField, InspectorName("건물 주변 생활 영역")] private bool _showYards = true;
    [SerializeField, InspectorName("자동 도로")] private bool _showPaths = true;
    [SerializeField, Range(0.4f, 3f), InspectorName("생활 영역 여백 (m)")] private float _yardMargin = 1.45f;
    [SerializeField, Range(0.6f, 2.5f), InspectorName("도로 폭 (m)")] private float _pathWidth = 1.35f;
    [SerializeField, InspectorName("신단 원형진 중심 보정 (X, Z)")] private Vector2 _platformOffset = new(-.94f, .02f);

    [Header("건물 성장에 따른 주변 환경 실험")]
    [SerializeField, InspectorName("레벨별 도로와 주변 환경 발전")] private bool _growDistricts = true;
    [SerializeField, InspectorName("건물 레벨에 따라 흙길을 돌길로 포장")]
    [Tooltip("모든 지면 스타일에서 도로만 흙길로 시작해 주변 건물 레벨에 따라 포장합니다. 끄면 선택한 스타일의 원래 도로로 돌아갑니다.")]
    private bool _progressivePaving = true;
    [SerializeField, InspectorName("건물 마당과 공용 생활공간 단계별 석재 포장")]
    [Tooltip("주변 건물 레벨에 따라 흙마당을 포장하되 식생 주변은 흙으로 남깁니다. 도로 포장과 별개로 적용합니다.")]
    private bool _paveYards = true;
    [SerializeField, Range(0f, 1.5f), InspectorName("최대 레벨 추가 도로 폭 (m)")] private float _extraRoadWidth = .85f;
    [SerializeField, Range(0f, 1.5f), InspectorName("최대 레벨 추가 마당 여백 (m)")] private float _extraYard = .7f;
    [SerializeField, Range(3f, 14f), InspectorName("건물 중심에서 발전 반경 (m)")] private float _districtRadius = 8f;

    private Vector3 _lastGrowth;
    private static readonly int VillageMask = Shader.PropertyToID("_RabbitVillageMask");
    private static readonly int VillageMap = Shader.PropertyToID("_RabbitVillageMap");
    private CVillageGround _groundPaint;
    private int _paintAfter;
    private Vector4 _lastPaint;
    private bool _lastLink, _lastDecorations;
    private static readonly int GroundStyle = Shader.PropertyToID("_RabbitGroundStyle");
    private static readonly int ProgressivePaving = Shader.PropertyToID("_RabbitProgressivePaving");
    private static readonly int YardPaving = Shader.PropertyToID("_RabbitYardPaving");
    private bool _lastPaving, _lastYardPaving;
    private int _lastStyle = -1;

    private void InvalidateGround()
    {
        // Footprints register with the navigation grid in LateUpdate.
        _paintAfter = Time.frameCount + 1;
    }

    private void LateUpdate()
    {
        CheckRoofSetting();
#if UNITY_EDITOR
        if (FilmBackdrop)
        {
            if (_paintAfter >= 0 && Time.frameCount >= _paintAfter)
            {
                _paintAfter = -1;
                FilmBackdrop.PaintNow();
            }
            return;
        }
#endif

        if (_lastStyle != (int)_groundStyle || _lastPaving != _progressivePaving || _lastYardPaving != _paveYards)
        {
            _lastStyle = (int)_groundStyle;
            Shader.SetGlobalFloat(GroundStyle, _lastStyle);
            _lastPaving = _progressivePaving;
            _lastYardPaving = _paveYards;
            Shader.SetGlobalFloat(YardPaving, _paveYards ? 1f : 0f);
            Shader.SetGlobalFloat(ProgressivePaving, _lastPaving ? 1f : 0f);
        }

        bool hasDecor = _built.Count > 0 && (_showDecorations || StreetEnabled || _showCommons || _showPaths && _showGreenery);

        if (!hasDecor)
        {
            ClearDecorations();
        }

        if (!_showPaths && !hasDecor && (!_showYards || _built.Count == 0))
        {
            ClearGround();
            return;
        }

        // The Orrery pivot is offset from the painted gold circle in the battle map.
        Vector4 settings = new(_showYards ? _yardMargin : 0f, _showPaths ? _pathWidth : 0f,
            ShrineCenter.x + _platformOffset.x, ShrineCenter.z + _platformOffset.y);

        if (Time.frameCount < _paintAfter || !CPathableGridHandler.HasInstance || CPathableGridHandler.Grid == null)
        {
            return;
        }

        Vector3 growth = _growDistricts ? new Vector3(_extraRoadWidth, _extraYard, _districtRadius)
            : new Vector3(0f, 0f, _progressivePaving || _paveYards ? _districtRadius : 0f);
        bool repaint = growth != _lastGrowth || _paintAfter >= 0 || settings != _lastPaint || _lastLink != _linkOutposts;

        if (repaint)
        {
            _groundPaint ??= new CVillageGround(CPathableGridHandler.Grid);
            _groundPaint.Paint(_built, _sunpatches, settings, _linkOutposts, growth);
            _lastGrowth = growth;
        }

        int unlocked = UnlockedDecorLevel();
        int lampLevel = _showStreetLamps && _showPaths ? unlocked : 0;

        if (_commonsLevel != unlocked)
        {
            _commonsLevel = unlocked;
            _decorDirty = true;
        }

        if (_lampLevel != lampLevel)
        {
            _lampLevel = lampLevel;
            _decorDirty = true;
        }

        bool refresh = hasDecor && (repaint || _lastDecorations != _showDecorations || _decorDirty || _decorRoot == null);

        if (refresh)
        {
            _decorDirty = false;
            RefreshDecorations();
        }

        if (repaint || refresh || !hasDecor && _groundPaint.HasCommonGround)
        {
            _groundPaint.Publish(this, settings);
        }

        _lastDecorations = _showDecorations;
        _lastLink = _linkOutposts;
        _lastPaint = settings;
        _paintAfter = -1;
    }

    private void ClearGround()
    {
        if (_groundPaint == null)
        {
            return;
        }

        Shader.SetGlobalVector(VillageMap, Vector4.zero);
        Shader.SetGlobalTexture(VillageMask, Texture2D.blackTexture);
        Destroy(_groundPaint.Mask);
        _groundPaint = null;
        _paintAfter = 0;
    }

    // One texel per map cell. R = yard, G = footpath, B = soil tone, A = local building maturity.
    private sealed partial class CVillageGround
    {
        internal readonly Texture2D Mask;
        private readonly CGrid<bool> _grid;
        private readonly int _width, _height;
        private readonly float _step;
        private readonly Vector2 _origin;
        private readonly Color32[] _pixels;
        private readonly bool[] _reserved;
        private readonly int[] _visited, _parent, _queue, _road;
        private readonly List<SGate> _gates = new();
        private readonly List<int> _route = new();
        private int _search, _network, _centralNetwork;
        private const int LocalRoad = -1, Shrine = -2, CentralRoad = -3;
        private Dictionary<(int town, int source, int target), int[]> _lanes = new();
        private Dictionary<(int town, int source, int target), int[]> _nextLanes = new();
        private readonly List<float> _spokes = new();
        private int _town;
        private Vector2 _shrine;
        private float _radius;
        private const float ShrineRim = 8.95f;
        private float RingCenter => ShrineRim + _radius;
        private readonly List<int> _ringCells = new();
        private static readonly int[] DX = { 1, 0, -1, 0, 1, -1, -1, 1 };
        private static readonly int[] DY = { 0, 1, 0, -1, 1, 1, -1, -1 };

        private readonly struct SGate
        {
            internal readonly int Town, Cell, Order;
            internal readonly float Angle;
            internal readonly bool Tower;

            internal SGate(CRecruitmentBuilding b, int cell, Vector2 delta, int order)
            {
                Town = b.Settlement.Number;
                Cell = cell;
                Order = order;
                Angle = Mathf.Atan2(delta.y, delta.x);
                Tower = b.IsOutpost;
            }
        }

        internal CVillageGround(CGrid<bool> grid)
        {
            _grid = grid;
            _width = grid.Width;
            _height = grid.Height;
            _step = grid.CellSize;
            _origin = new Vector2(grid.OriginPosition.x, grid.OriginPosition.z);
            int length = _width * _height;
            _pixels = new Color32[length];
            _reserved = new bool[length];
            _visited = new int[length];
            _parent = new int[length];
            _queue = new int[length];
            _road = new int[length];
            Mask = new Texture2D(_width, _height, TextureFormat.RGBA32, false, true)
            {
                name = "Settlement paths and yards", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
        }

        internal void Paint(List<CRecruitmentBuilding> buildings, CSunpatch[] patches, Vector4 settings, bool linkOutposts, Vector3 growth)
        {
            _shrine = new Vector2(settings.z, settings.w);
            _radius = settings.y * 0.5f;
            _roadGain = growth.x * .5f;
            Array.Clear(_pixels, 0, _pixels.Length);
            Array.Clear(_reserved, 0, _reserved.Length);
            _gates.Clear();
            _ringCells.Clear();
            ReserveShrine();

            foreach (CSunpatch patch in patches)
            {
                if (patch != null && patch.isActiveAndEnabled)
                {
                    PaintPlot(patch.Plot, 0.75f, -1);
                }
            }

            foreach (CRecruitmentBuilding b in buildings)
            {
                if (b == null || !b.isActiveAndEnabled)
                {
                    continue;
                }

                if (settings.x > 0f)
                {
                    PaintPlot(b.Plot, settings.x + growth.y * Maturity(b), b.TypeIndex);
                }

                if (growth.z > 0f && b.Level > 1)
                {
                    MarkDistrict(b.Plot.Center, growth.z, Maturity(b));
                }

                if (_radius > 0f && b.Settlement != null)
                {
                    AddGate(b);
                }
            }

            if (_radius > 0f)
            {
                PaintShrineRing();
                ConnectTowns(linkOutposts);
            }
        }

        private float _roadGain;

        private static float Maturity(CRecruitmentBuilding building) => Mathf.Clamp01((building.Level - 1) * .25f);

        // Keep the strongest local influence in the unused alpha channel. Overlap never stacks.
        private void MarkDistrict(Vector2 center, float radius, float strength)
        {
            Vector2 local = (center - _origin) / _step;
            int span = Mathf.CeilToInt(radius / _step);

            for (int y = Mathf.Max(0, (int)local.y - span); y <= Mathf.Min(_height - 1, (int)local.y + span); y++)
            {
                for (int x = Mathf.Max(0, (int)local.x - span); x <= Mathf.Min(_width - 1, (int)local.x + span); x++)
                {
                    int cell = y * _width + x;
                    float d = (Position(cell) - center).sqrMagnitude / (radius * radius);
                    float weight = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.12f, 1f, d));
                    _pixels[cell].a = (byte)Mathf.Max(_pixels[cell].a, strength * weight * 255f);
                }
            }
        }

        private float Development(int cell) => _pixels[cell].a / 255f;

        private void PaintShrineRing()
        {
            // Paint beneath the raised lip too. Navigation cells under the platform
            // are blocked, but their ground texture is visible along the curved edge.
            Vector2 center = (_shrine - _origin) / _step;
            float outer = RingCenter + _radius;
            int span = Mathf.CeilToInt((outer + _roadGain + .48f) / _step);

            for (int y = Mathf.Max(0, (int)center.y - span); y <= Mathf.Min(_height - 1, (int)center.y + span); y++)
            {
                for (int x = Mathf.Max(0, (int)center.x - span); x <= Mathf.Min(_width - 1, (int)center.x + span); x++)
                {
                    int cell = y * _width + x;
                    float distance = Vector2.Distance(Position(cell), _shrine);

                    float edge = outer + _roadGain * Development(cell);

                    if (distance < ShrineRim - 1.5f || distance > edge + .48f)
                    {
                        continue;
                    }

                    float weight = Mathf.Clamp01((edge + .48f - distance) / .94f);
                    _pixels[cell].g = (byte)(255f * weight);

                    if (Mathf.Abs(distance - RingCenter) <= _step * .7f && Open(x, y))
                    {
                        _ringCells.Add(cell);
                    }
                }
            }

        }

        private Vector2 Position(int cell) => _origin + new Vector2(cell % _width, cell / _width) * _step;
        private bool Inside(int x, int y) => x >= 0 && y >= 0 && x < _width && y < _height;
        private bool Open(int x, int y) => Inside(x, y) && _grid[x, y] && !_reserved[y * _width + x];

        internal bool CanDecorate(Vector3 point)
        {
            _grid.GetXY(point, out int x, out int y);
            return Inside(x, y) && !_reserved[y * _width + x] && _pixels[y * _width + x].g < 48 &&
                CPathableGridHandler.Instance.IsTerrainCell(x, y);
        }

        private void ReserveShrine()
        {
            Vector2 center = (_shrine - _origin) / _step;
            int radius = Mathf.CeilToInt(ShrineRim / _step);

            for (int y = Mathf.Max(0, (int)center.y - radius); y <= Mathf.Min(_height - 1, (int)center.y + radius); y++)
            {
                for (int x = Mathf.Max(0, (int)center.x - radius); x <= Mathf.Min(_width - 1, (int)center.x + radius); x++)
                {
                    int index = y * _width + x;
                    _reserved[index] = (Position(index) - _shrine).sqrMagnitude < ShrineRim * ShrineRim;
                }
            }
        }

        private void PaintPlot(SSettlementPlot plot, float margin, int type, bool common = false)
        {
            Vector2 center = (plot.Center - _origin) / _step;
            int span = Mathf.CeilToInt((plot.Reach + margin) / _step);
            byte tone = type switch { 0 or 4 => 228, 1 => 149, 2 => 112, 3 => 69, _ => 20 };

            for (int y = Mathf.Max(0, (int)center.y - span); y <= Mathf.Min(_height - 1, (int)center.y + span); y++)
            {
                for (int x = Mathf.Max(0, (int)center.x - span); x <= Mathf.Min(_width - 1, (int)center.x + span); x++)
                {
                    int cell = y * _width + x;
                    Vector2 p = Position(cell);
                    Vector3 world = new(p.x, 0, p.y);
                    float gap = Vector3.Distance(world, plot.ClosestPoint(world));

                    if (gap > margin)
                    {
                        continue;
                    }

                    if (type < 0)
                    {
                        _reserved[cell] = true;
                        continue;
                    }

                    if (_reserved[cell] || (!_grid[x, y] && gap > _step))
                    {
                        continue;
                    }

                    byte strength = (byte)(255f * (1f - Mathf.SmoothStep(0f, 1f, gap / margin)));

                    if (strength > _pixels[cell].r)
                    {
                        if (common)
                        {
                            _underlay.TryAdd(cell, _pixels[cell]);
                        }

                        _pixels[cell].r = strength;
                        _pixels[cell].b = (byte)(tone * strength / 255);
                    }
                }
            }
        }

        private void AddGate(CRecruitmentBuilding b)
        {
            Transform t = b.transform;
            SSettlementPlot plot = b.Plot;
            int best = FindGateCell(plot, t.position, -t.forward, out _);

            // A sunpatch can block the entire approach in front of an outpost.
            if (best < 0 && b.IsOutpost)
            {
                int left = FindGateCell(plot, t.position, -t.right, out float leftScore);
                int right = FindGateCell(plot, t.position, t.right, out float rightScore);
                best = leftScore <= rightScore ? left : right;

                if (best < 0)
                {
                    best = FindGateCell(plot, t.position, t.forward, out _);
                }
            }

            if (best >= 0)
            {
                _gates.Add(new SGate(b, best, Position(best) - _shrine, _gates.Count));
            }
        }

        private int FindGateCell(SSettlementPlot plot, Vector3 position, Vector3 direction, out float score)
        {
            Vector3 entry = plot.ClosestPoint(position + direction * 20f);
            Vector3 outside = entry + direction * 0.85f;
            _grid.GetXY(outside, out int x, out int y);
            int best = -1;
            score = 4f;
            int span = Mathf.CeilToInt(2f / _step);

            for (int j = y - span; j <= y + span; j++)
            {
                for (int i = x - span; i <= x + span; i++)
                {
                    if (!Open(i, j))
                    {
                        continue;
                    }

                    int cell = j * _width + i;
                    float d = (Position(cell) - new Vector2(outside.x, outside.z)).sqrMagnitude;

                    if (d < score)
                    {
                        best = cell;
                        score = d;
                    }
                }
            }

            return best;
        }

        private void ConnectTowns(bool linkOutposts)
        {
            _centralNetwork = 0;
            _nextLanes.Clear();
            // Append new doors after existing ones so earlier branches never depend on later builds.
            _gates.Sort((a, b) =>
            {
                int town = a.Town.CompareTo(b.Town);

                if (town != 0)
                {
                    return town;
                }

                return a.Tower == b.Tower ? a.Order.CompareTo(b.Order) : b.Tower.CompareTo(a.Tower);
            });

            int start = 0;

            while (start < _gates.Count)
            {
                _network++;
                SGate first = _gates[start];
                int end = start + 1;
                _town = first.Town;

                if (_town == 0)
                {
                    _centralNetwork = _network;
                }

                Stamp(first.Cell);

                while (end < _gates.Count && _gates[end].Town == first.Town)
                {
                    Connect(_gates[end].Cell, LocalRoad, 32f);
                    end++;
                }

                if (first.Town == 0)
                {
                    _spokes.Clear();
                    bool closed = false;

                    for (int i = start; i < end; i++)
                    {
                        SGate gate = _gates[i];
                        float degrees = gate.Angle * Mathf.Rad2Deg;
                        bool approach = true;

                        foreach (float previous in _spokes)
                        {
                            if (Mathf.Abs(Mathf.DeltaAngle(degrees, previous)) < 95f)
                            {
                                approach = false;
                                break;
                            }
                        }

                        if (approach)
                        {
                            Connect(gate.Cell, Shrine, 24f);
                            _spokes.Add(degrees);
                        }

                        if (!closed && _spokes.Count >= 3 && i - start >= 4 &&
                            Vector2.Distance(Position(first.Cell), Position(gate.Cell)) < 15f)
                        {
                            Connect(gate.Cell, first.Cell, 17f);
                            closed = true;
                        }
                    }
                }
                else if (linkOutposts && first.Tower)
                {
                    Connect(first.Cell, CentralRoad, float.PositiveInfinity);
                }

                start = end;
            }

            (_nextLanes, _lanes) = (_lanes, _nextLanes);
        }

        private bool Reached(int cell, int target) => target switch
        {
            LocalRoad => _road[cell] == _network,
            CentralRoad when _centralNetwork != 0 && _road[cell] == _centralNetwork => true,
            CentralRoad or Shrine => Vector2.Distance(Position(cell), _shrine) <= RingCenter + _step * .5f,
            _ => cell == target
        };

        private bool StillOpen(int[] lane, int target)
        {
            if (!Reached(lane[0], target))
            {
                return false;
            }

            int previous = lane[0];

            foreach (int cell in lane)
            {
                int x = cell % _width;
                int y = cell / _width;

                if (!Open(x, y) || !Open(previous % _width, y) || !Open(x, previous / _width))
                {
                    return false;
                }

                previous = cell;
            }

            return true;
        }

        private void Connect(int source, int destination, float limit)
        {
            (int town, int source, int target) key = (_town, source, destination);

            if (_lanes.TryGetValue(key, out int[] lane) && StillOpen(lane, destination))
            {
                _nextLanes[key] = lane;
                DrawLane(lane);
                return;
            }

            int head = 0;
            int tail = 1;
            _queue[0] = source;
            _visited[source] = ++_search;
            _parent[source] = -1;
            int startX = source % _width;
            int startY = source / _width;
            float maxDistance = limit * limit / (_step * _step);

            while (head < tail)
            {
                int cell = _queue[head++];
                if (Reached(cell, destination))
                {
                    lane = TraceLane(cell);
                    _nextLanes[key] = lane;
                    DrawLane(lane);
                    return;
                }

                int x = cell % _width;
                int y = cell / _width;

                for (int dir = 0; dir < 8; dir++)
                {
                    int u = x + DX[dir];
                    int v = y + DY[dir];
                    int next = v * _width + u;

                    if (!Inside(u, v) || _visited[next] == _search || !Open(u, v) ||
                        (u - startX) * (u - startX) + (v - startY) * (v - startY) > maxDistance ||
                        dir >= 4 && (!Open(u, y) || !Open(x, v)))
                    {
                        continue;
                    }

                    _parent[next] = cell;
                    _visited[next] = _search;
                    _queue[tail++] = next;
                }
            }

            Stamp(source);
        }

        private int[] TraceLane(int cell)
        {
            _route.Clear();

            while (cell >= 0)
            {
                _route.Add(cell);
                cell = _parent[cell];
            }

            return _route.ToArray();
        }

        private void DrawLane(IReadOnlyList<int> lane, float spurRadius = 0f)
        {
            for (int i = 0; i < lane.Count; i++)
            {
                int current = lane[i];
                int window = Mathf.Min(4, Mathf.Min(i, lane.Count - i - 1));
                Vector2 average = default;

                for (int j = i - window; j <= i + window; j++)
                {
                    average += Position(lane[j]);
                }

                // Round stair steps within the route's clearance, retaining door endpoints.
                Vector2 offset = Vector2.ClampMagnitude(average / (window * 2 + 1) - Position(current), _step * 0.75f);
                int x = current % _width + Mathf.RoundToInt(offset.x / _step);
                int y = current / _width + Mathf.RoundToInt(offset.y / _step);
                Stamp(current, Open(x, y) ? offset : default, spurRadius);
            }
        }

        private void Stamp(int cell, Vector2 offset = default, float spurRadius = 0f)
        {
            bool spur = spurRadius > 0f;

            if (!spur && (_centralNetwork == 0 || _road[cell] != _centralNetwork))
            {
                _road[cell] = _network;
            }

            float radius = (spur ? spurRadius : _radius) + _roadGain * Development(cell) * (spur ? .45f : 1f);
            int span = Mathf.CeilToInt((radius + 0.48f) / _step + 0.75f);

            for (int dy = -span; dy <= span; dy++)
            {
                for (int dx = -span; dx <= span; dx++)
                {
                    int x = cell % _width + dx;
                    int y = cell / _width + dy;

                    if (!Open(x, y))
                    {
                        continue;
                    }

                    float d = (new Vector2(dx, dy) * _step - offset).magnitude;
                    float intensity = Mathf.Clamp01((radius + 0.48f - d) / 0.94f);
                    int index = y * _width + x;

                    if (spur)
                    {
                        if (intensity <= 0f || _blocked.Contains(index))
                        {
                            continue;
                        }

                        _underlay.TryAdd(index, _pixels[index]);
                    }

                    _pixels[index].g = (byte)Mathf.Max(_pixels[index].g, intensity * 255f);
                }
            }
        }
    }
}
