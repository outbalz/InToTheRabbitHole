using System.Collections.Generic;
using UnityEngine;

public sealed partial class CVillageConstruction
{
    [Header("공용 생활공간 · 지면")]
    [SerializeField, InspectorName("작은 마당")] private bool _commonYards = true;
    [SerializeField, Range(.4f, 1.8f), InspectorName("마당 여백 (m)")] private float _courtMargin = 1.05f;
    [SerializeField, InspectorName("도로 연결 샛길")] private bool _commonPaths = true;
    [SerializeField, Range(.35f, .9f), InspectorName("기존 도로 대비 샛길 폭")] private float _spurWidth = .62f;
    [SerializeField, Range(3f, 18f), InspectorName("샛길 탐색 반경 (m)")] private float _spurReach = 10f;

    private sealed partial class CVillageGround
    {
        private readonly Dictionary<int, Color32> _underlay = new();
        private readonly HashSet<int> _blocked = new();
        private readonly HashSet<(int town, int cell)> _targets = new();
        internal bool HasCommonGround { get; private set; }

        // Only change the published maturity, never the underlying placement or access data.
        private void PreserveSoil(CVillageConstruction village, bool greenery)
        {
            foreach (CCommonSite site in village._commons)
            {
                foreach ((string id, Transform item) in site.Parts)
                {
                    float radius = id switch
                    {
                        "Bush" or "Hedge" => .48f + .35f * item.localScale.x,
                        "Bed" => .94f,
                        "Tuft" or "Flower" or "Herb" or "Wildflower" or "Cap" or "Carrot" => .5f,
                        _ => 0f
                    };

                    if (radius > 0f)
                    {
                        LeaveSoil(item.position, radius);
                    }
                }
            }

            foreach (KeyValuePair<(CRecruitmentBuilding owner, EDecorProp prop, int copy), Transform> pair in village._decor)
            {
                if (pair.Key.prop is EDecorProp.Flower or EDecorProp.Tuft)
                {
                    LeaveSoil(pair.Value.position, .48f);
                }
            }

            foreach (KeyValuePair<(Transform fence, EDecorProp prop), Transform> pair in village._tips)
            {
                if (pair.Key.prop is EDecorProp.Flower or EDecorProp.Tuft)
                {
                    LeaveSoil(pair.Value.position, .48f);
                }
            }

            if (greenery)
            {
                foreach (int cell in _sprouts)
                {
                    Vector2 p = Position(cell);
                    LeaveSoil(new Vector3(p.x, 0f, p.y), .4f);
                }
            }
        }

        private void LeaveSoil(Vector3 point, float radius)
        {
            _grid.GetXY(point, out int cx, out int cy);
            int span = Mathf.CeilToInt((radius + .45f) / _step);
            Vector2 center = new(point.x, point.z);

            for (int y = Mathf.Max(0, cy - span); y <= Mathf.Min(_height - 1, cy + span); y++)
            {
                for (int x = Mathf.Max(0, cx - span); x <= Mathf.Min(_width - 1, cx + span); x++)
                {
                    int cell = y * _width + x;

                    if (_pixels[cell].a == 0 || (_pixels[cell].r == 0 && _pixels[cell].g == 0))
                    {
                        continue;
                    }

                    float d = Vector2.Distance(Position(cell), center);
                    byte limit = (byte)(255f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(radius, radius + .45f, d)));

                    if (limit < _pixels[cell].a)
                    {
                        _underlay.TryAdd(cell, _pixels[cell]);
                        _pixels[cell].a = limit;
                    }
                }
            }
        }

        // Publish a single mask. Restore the base pixels immediately so decorations
        // never treat their own access paths as pre-existing roads on the next refresh.
        internal void Publish(CVillageConstruction village, Vector4 settings)
        {
            HasCommonGround = false;
            bool greenery = village._showGreenery && village._decorRoot != null &&
                (village._commons.Count > 0 || settings.y > 0);

            if (greenery)
            {
                PrepareAccess(village._decorBounds);
            }

            if (!greenery || settings.x == 0 && settings.y == 0)
            {
                RefreshGreenery(village, greenery);
            }

            if (settings.x == 0 && settings.y == 0)
            {
                Shader.SetGlobalVector(VillageMap, Vector4.zero);
                return;
            }

            bool paths = village._commonPaths && settings.y > 0;
            bool yards = village._commonYards && settings.x > 0;

            if (village._showCommons && village._commons.Count > 0 && (paths || yards))
            {
                if (paths && !greenery)
                {
                    PrepareAccess(village._decorBounds);
                }

                foreach (CCommonSite site in village._commons)
                {
                    if (yards)
                    {
                        PaintCourt(site, village._courtMargin);
                    }

                    if (paths && site.Access.Count > 0)
                    {
                        DrawLane(site.Access, _radius * village._spurWidth);
                    }
                }

                HasCommonGround = true;
            }

            if (greenery)
            {
                RefreshGreenery(village, true);
            }

            if (village._paveYards)
            {
                PreserveSoil(village, greenery);
            }

            Mask.SetPixels32(_pixels);
            Mask.Apply(false, false);

            foreach (KeyValuePair<int, Color32> original in _underlay)
            {
                _pixels[original.Key] = original.Value;
            }

            _underlay.Clear();
            Vector2 corner = _origin - Vector2.one * (.5f * _step);
            Shader.SetGlobalTexture(VillageMask, Mask);
            Shader.SetGlobalVector(VillageMap, new Vector4(corner.x, corner.y, 1f / (_width * _step), 1f / (_height * _step)));
        }

        private void PrepareAccess(List<SSettlementPlot> occupied)
        {
            _targets.Clear();
            _blocked.Clear();

            foreach (int cell in _ringCells)
            {
                _targets.Add((0, cell));
            }

            foreach (KeyValuePair<(int town, int source, int target), int[]> lane in _lanes)
            {
                foreach (int cell in lane.Value)
                {
                    _targets.Add((lane.Key.town, cell));
                }
            }

            BlockPlots(occupied, 0);
        }

        private void BlockPlots(List<SSettlementPlot> occupied, int start)
        {
            for (int i = start; i < occupied.Count; i++)
            {
                SSettlementPlot plot = occupied[i];
                Vector2 center = (plot.Center - _origin) / _step;
                int span = Mathf.CeilToInt(plot.Reach / _step) + 1;

                for (int y = (int)center.y - span; y <= (int)center.y + span; y++)
                {
                    for (int x = (int)center.x - span; x <= (int)center.x + span; x++)
                    {
                        int index = y * _width + x;

                        if (Inside(x, y) && DistanceTo(plot, index) < _step * .52f)
                        {
                            _blocked.Add(index);
                        }
                    }
                }
            }
        }

        private float DistanceTo(SSettlementPlot plot, int cell)
        {
            Vector2 p = Position(cell);
            Vector3 world = new(p.x, 0, p.y);
            return Vector3.Distance(world, plot.ClosestPoint(world));
        }

        private bool Walkable(int x, int y) => Open(x, y) && !_blocked.Contains(y * _width + x);

        private void PaintCourt(CCommonSite site, float margin)
        {
            float strength = site.Kind switch
            {
                ECommon.Grotto => .46f,
                ECommon.Park or ECommon.Patch => .74f,
                _ => .95f
            };

            int span = Mathf.CeilToInt(1.45f / _step);
            Vector2 center = Position(site.Center);

            foreach (int cell in site.Cells)
            {
                float inset = 1.45f;

                for (int y = -span; y <= span; y++)
                {
                    for (int x = -span; x <= span; x++)
                    {
                        float distance = (x * x + y * y) * _step * _step;

                        if (distance < inset * inset && !site.Interior.Contains(cell + x + y * _width))
                        {
                            inset = Mathf.Sqrt(distance);
                        }
                    }
                }

                float feather = Mathf.SmoothStep(0f, 1f, (inset + margin - 1.24f) / 1.35f);
                float wear = Mathf.Clamp01(1.25f - Vector2.Distance(Position(cell), center) * .16f);
                byte value = (byte)(strength * 255 * feather * wear);

                if (_pixels[cell].r < value)
                {
                    _underlay.TryAdd(cell, _pixels[cell]);
                    _pixels[cell].r = value;
                    _pixels[cell].b = (byte)(value * .46f);
                }
            }
        }

        private void ConnectCourt(CCommonSite site, float reach)
        {
            int head = 0;
            int tail = 1;
            _queue[0] = site.Center;
            _visited[site.Center] = ++_search;
            _parent[site.Center] = -1;

            while (head < tail)
            {
                int cell = _queue[head++];

                if (_targets.Contains((site.Town.Number, cell)))
                {
                    while (cell >= 0)
                    {
                        site.Access.Add(cell);
                        cell = _parent[cell];
                    }

                    return;
                }

                int x = cell % _width;
                int y = cell / _width;

                for (int i = 0; i < DX.Length; i++)
                {
                    int u = x + DX[i];
                    int v = y + DY[i];
                    int next = v * _width + u;

                    if (!Walkable(u, v) || _visited[next] == _search ||
                        (Position(next) - Position(site.Center)).sqrMagnitude > reach * reach ||
                        i >= 4 && (!Walkable(x, v) || !Walkable(u, y)))
                    {
                        continue;
                    }

                    _parent[next] = cell;
                    _visited[next] = _search;
                    _queue[tail++] = next;
                }
            }
        }
    }
}
