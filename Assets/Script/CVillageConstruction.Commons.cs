using System.Collections.Generic;
using UnityEngine;

public sealed partial class CVillageConstruction
{
    [System.Serializable]
    private sealed class CCommonRule
    {
        [InspectorName("생성 허용")] public bool Enabled = true;
        [Range(0, 100), InspectorName("생성 확률 (%)"), Tooltip("탐색된 빈터마다 한 번 판정합니다. 빈 공간이 부족하면 생략합니다.")]
        public int Chance;
        [Min(0), InspectorName("같은 종류 최소 간격 (m)")] public float Spacing;
        [Min(0), InspectorName("정착지별 최대 개수")] public int Limit;
        [Range(1, 5), InspectorName("등장 레벨 (건물 상한)")] public int Level;

        internal CCommonRule(int chance, float spacing, int limit, int level)
        {
            Chance = chance;
            Spacing = spacing;
            Limit = limit;
            Level = level;
        }
    }

    [Header("5단계 · 정착지 공용 생활공간")]
    [SerializeField, InspectorName("공용 생활공간 자동 생성")] private bool _showCommons = true;
    [SerializeField, InspectorName("공동 우물")] private CCommonRule _wellRule = new(60, 14, 1, 3);
    [SerializeField, InspectorName("공동 빨래터")] private CCommonRule _laundryRule = new(42, 9, 3, 2);
    [SerializeField, InspectorName("벤치 공원")] private CCommonRule _parkRule = new(45, 9, 3, 3);
    [SerializeField, InspectorName("골목 적재 공간")] private CCommonRule _storageRule = new(35, 6, 5, 1);
    [SerializeField, InspectorName("공동 당근 텃밭")] private CCommonRule _patchRule = new(42, 9, 3, 3);
    [SerializeField, InspectorName("동굴 정원")] private CCommonRule _grottoRule = new(30, 6, 5, 1);

    [SerializeField, InspectorName("건물 사이 빨랫줄")] private CCommonRule _lineRule = new(38, 9, 3, 2);
    [SerializeField, InspectorName("공동 식사 공간")] private CCommonRule _diningRule = new(42, 8, 3, 2);
    [SerializeField, InspectorName("야외 작업장")] private CCommonRule _workshopRule = new(35, 10, 2, 4);
    [SerializeField, InspectorName("야외 보급소")] private CCommonRule _supplyRule = new(35, 10, 2, 4);
    [SerializeField, InspectorName("약초 정원")] private CCommonRule _herbsRule = new(40, 8, 3, 3);
    [SerializeField, InspectorName("작은 시장")] private CCommonRule _marketRule = new(50, 15, 1, 5);

    private enum ECommon { Well, Laundry, Park, Storage, Patch, Grotto, Line, Dining, Workshop, Supply, Herbs, Market }

    [SerializeField, Range(2f, 6f), InspectorName("빈터 확장 반경 (m)")] private float _lotRadius = 4.2f;
    [SerializeField, Range(.4f, 1.8f), InspectorName("빈터 소품 밀도")] private float _lotDensity = 1f;
    [SerializeField, InspectorName("빈터 경계 목책과 수풀")] private bool _lotBorders = true;

    private sealed class CCommonSite
    {
        internal CSettlement Town;
        internal int Center;
        internal ECommon Kind;
        internal Transform View;
        internal readonly List<int> Cells = new();
        internal readonly HashSet<int> Interior = new();
        internal readonly List<int> Access = new();
        internal readonly List<(string id, Transform item)> Parts = new();
        internal int Used;
        internal CRecruitmentBuilding LineA, LineB;
    }

    private readonly List<CCommonSite> _commons = new();
    private readonly List<CCommonSite> _retained = new();
    private int _commonsLevel;

    private CCommonRule CommonRule(ECommon kind) => kind switch
    {
        ECommon.Well => _wellRule,
        ECommon.Laundry => _laundryRule,
        ECommon.Park => _parkRule,
        ECommon.Storage => _storageRule,
        ECommon.Patch => _patchRule,
        ECommon.Grotto => _grottoRule,
        ECommon.Line => _lineRule,
        ECommon.Dining => _diningRule,
        ECommon.Workshop => _workshopRule,
        ECommon.Supply => _supplyRule,
        ECommon.Herbs => _herbsRule,
        ECommon.Market => _marketRule,
        _ => throw new System.ArgumentOutOfRangeException(nameof(kind))
    };

    private static int LotHash(int cell, int salt)
    {
        uint seed = unchecked((uint)cell * 73856093u + (uint)salt * 2654435761u);
        seed = unchecked((seed ^ seed >> 16) * 2246822519u);
        return (int)((seed ^ seed >> 13) & 0x7fffffff);
    }

    private void RefreshCommons()
    {
        if (_showCommons)
        {
            foreach (CRecruitmentBuilding b in _built)
            {
                if (b != null && b.isActiveAndEnabled)
                {
                    Transform t = b.transform;
                    Vector3 door = b.Plot.ClosestPoint(t.position - t.forward * 20f);
                    _decorBounds.Add(new SSettlementPlot(door - t.forward, t.rotation, new Vector3(.8f, 0, 1.1f)));
                }
            }

            _groundPaint.FindLots(this);
        }

        foreach (CCommonSite site in _commons)
        {
            if (!_retained.Contains(site) && site.View != null)
            {
                site.View.gameObject.SetActive(false);
                Destroy(site.View.gameObject);
            }
        }

        _commons.Clear();
        _commons.AddRange(_retained);
        _retained.Clear();
    }

    private sealed partial class CVillageGround
    {
        private struct SLotCell
        {
            internal CSettlement Town;
            internal Vector2 Direction;
            internal bool InsideTown, Homes, Farm, Clinic, Supply, Armory, Post;
        }

        private readonly Dictionary<int, SLotCell> _coverage = new();
        private readonly Dictionary<int, int> _depth = new();
        private readonly List<int> _peaks = new();
        private readonly List<int> _surveyed = new();
        private readonly HashSet<int> _claimed = new();
        private readonly HashSet<int> _entrances = new();
        private readonly CCommonSite _probe = new();

        // Exclude open wilderness. A cell needs buildings in different directions,
        // or a building on one side and the protected shrine on the other.
        private void Survey(CRecruitmentBuilding building, bool central)
        {
            Vector2 center = building.Plot.Center;
            Vector2 grid = (center - _origin) / _step;
            const float reach = 8.5f;
            int span = Mathf.CeilToInt(reach / _step);

            for (int y = (int)grid.y - span; y <= (int)grid.y + span; y++)
            {
                for (int x = (int)grid.x - span; x <= (int)grid.x + span; x++)
                {
                    int cell = y * _width + x;

                    if (!Walkable(x, y) || _pixels[cell].g > 18)
                    {
                        continue;
                    }

                    Vector2 p = Position(cell);
                    Vector2 direction = center - p;

                    if (direction.sqrMagnitude > reach * reach)
                    {
                        continue;
                    }

                    direction.Normalize();

                    if (!_coverage.TryGetValue(cell, out SLotCell info))
                    {
                        info.Town = building.Settlement;
                        info.Direction = direction;
                    }

                    if (info.Town != building.Settlement)
                    {
                        continue;
                    }

                    info.InsideTown |= Vector2.Dot(direction, info.Direction) < .32f ||
                        central && (p - _shrine).sqrMagnitude < 225f && Vector2.Dot(direction, (_shrine - p).normalized) < -.35f;
                    info.Homes |= building.IsHouse;
                    info.Farm |= building.Service is CGreenhouseOption;
                    info.Clinic |= building.Service is CClinicOption;
                    info.Armory |= building.Service is CArmoryOption;
                    info.Post |= building.IsOutpost || (!building.IsHouse && building.Service == null);
                    info.Supply |= building.IsOutpost || building.Service is CArmoryOption;
                    _coverage[cell] = info;
                }
            }
        }

        private int Neighbour(int cell, int i) => cell + DX[i] + DY[i] * _width;

        // Distance from the edge gives wide pockets priority over narrow alleys.
        private void MeasureLots()
        {
            int head = 0;
            int tail = 0;
            _depth.Clear();
            _peaks.Clear();

            foreach (KeyValuePair<int, SLotCell> entry in _coverage)
            {
                if (!entry.Value.InsideTown)
                {
                    continue;
                }

                int cell = entry.Key;

                for (int i = 0; i < 8; i++)
                {
                    if (!_coverage.TryGetValue(Neighbour(cell, i), out SLotCell next) ||
                        !next.InsideTown || next.Town != entry.Value.Town)
                    {
                        _depth[cell] = 1;
                        _queue[tail++] = cell;
                        break;
                    }
                }
            }

            while (head < tail)
            {
                int cell = _queue[head++];
                int distance = _depth[cell];

                for (int i = 0; i < 8; i++)
                {
                    int next = Neighbour(cell, i);

                    if (_coverage.TryGetValue(next, out SLotCell info) && info.InsideTown && _depth.TryAdd(next, distance + 1))
                    {
                        _queue[tail++] = next;
                    }
                }
            }

            foreach (KeyValuePair<int, int> entry in _depth)
            {
                if (entry.Value < 2)
                {
                    continue;
                }

                bool peak = true;

                for (int i = 0; i < 8; i++)
                {
                    int next = Neighbour(entry.Key, i);

                    if (_depth.TryGetValue(next, out int d) && (d > entry.Value ||
                        d == entry.Value && LotHash(next, 0) > LotHash(entry.Key, 0)))
                    {
                        peak = false;
                        break;
                    }
                }

                if (peak)
                {
                    _peaks.Add(entry.Key);
                }
            }

            _peaks.Sort((a, b) => _depth[b].CompareTo(_depth[a]));
        }

        internal void FindLots(CVillageConstruction village)
        {
            PrepareAccess(village._decorBounds);
            _coverage.Clear();
            _claimed.Clear();
            _surveyed.Clear();
            _entrances.Clear();

            foreach (CRecruitmentBuilding b in village._built)
            {
                if (b != null && b.isActiveAndEnabled && b.Settlement != null)
                {
                    Survey(b, b.Settlement == village._central);
                }
            }

            MeasureLots();

            foreach (CCommonSite old in village._commons)
            {
                if (!_claimed.Contains(old.Center) && !_entrances.Contains(old.Center) && _depth.ContainsKey(old.Center) && _coverage[old.Center].Town == old.Town)
                {
                    TryLot(village, old.Center, old);
                }
            }

            foreach (int cell in _peaks)
            {
                if (!_claimed.Contains(cell) && !_entrances.Contains(cell))
                {
                    TryLot(village, cell, null);
                }
            }
        }

        private void TryLot(CVillageConstruction village, int cell, CCommonSite old)
        {
            SLotCell info = _coverage[cell];
            Vector2 center = Position(cell);

            foreach (int previous in _surveyed)
            {
                if ((Position(previous) - center).sqrMagnitude < 27f)
                {
                    return;
                }
            }

            // Walk connected cells only. A one-cell neck cannot join two courtyards.
            _probe.Cells.Clear();
            _probe.Interior.Clear();
            _probe.Cells.Add(cell);
            _probe.Interior.Add(cell);
            float radius = village._lotRadius * (.76f + LotHash(cell, 23) % 25 * .01f);

            for (int j = 0; j < _probe.Cells.Count; j++)
            {
                int current = _probe.Cells[j];

                if (_depth[current] == 1 && current != cell)
                {
                    continue;
                }

                for (int i = 0; i < 4; i++)
                {
                    int next = Neighbour(current, i);

                    if (_depth.ContainsKey(next) && _coverage[next].Town == info.Town && !_claimed.Contains(next) &&
                        (Position(next) - center).sqrMagnitude <= radius * radius && _probe.Interior.Add(next))
                    {
                        _probe.Cells.Add(next);
                    }
                }
            }

            float area = _probe.Cells.Count * _step * _step;

            if (area < 4f)
            {
                return;
            }

            _surveyed.Add(cell);
            CRecruitmentBuilding lineA = null;
            CRecruitmentBuilding lineB = null;
            int best = -1;
            ECommon kind = default;

            for (ECommon candidate = ECommon.Well; candidate <= ECommon.Market; candidate++)
            {
                CCommonRule rule = village.CommonRule(candidate);
                bool compact = candidate is ECommon.Storage or ECommon.Grotto;

                if (!rule.Enabled || rule.Level > village._commonsLevel || rule.Limit <= 0 ||
                    LotHash(cell, (int)candidate + 1) % 100 >= rule.Chance || !compact && area < 8f)
                {
                    continue;
                }

                int count = 0;
                bool close = false;

                foreach (CCommonSite other in village._retained)
                {
                    if (other.Kind == candidate && other.Town == info.Town)
                    {
                        count++;
                        close |= (Position(other.Center) - center).sqrMagnitude < rule.Spacing * rule.Spacing;
                    }
                }

                if (close || count >= rule.Limit)
                {
                    continue;
                }

                // Leave spacious courtyards available for larger civic uses.
                if (compact && rule.Chance < 100 && area > 22f && LotHash(cell, 47) % 3 != 0)
                {
                    continue;
                }

                if (candidate == ECommon.Line && (!info.Homes ||
                    !FindClothesline(village, info.Town, center, out lineA, out lineB)))
                {
                    continue;
                }

                if (candidate == ECommon.Market && area < 15f)
                {
                    continue;
                }

                int score = LotHash(cell, (int)candidate + 11) % 100 + (candidate switch
                {
                    ECommon.Well when area > 14f => 115,
                    ECommon.Patch when info.Farm => 95,
                    ECommon.Park when info.Clinic => 70,
                    ECommon.Laundry when info.Homes => 45,
                    ECommon.Storage when info.Supply => 50,
                    ECommon.Line => 65,
                    ECommon.Dining when info.Homes => 50,
                    ECommon.Workshop when info.Armory => 110,
                    ECommon.Supply when info.Post => 110,
                    ECommon.Herbs when info.Clinic => 110,
                    ECommon.Market when area > 24f => 105,
                    _ => 0
                });

                if (old != null && old.Kind == candidate)
                {
                    score += 300;
                }

                if (score > best)
                {
                    best = score;
                    kind = candidate;
                }
            }

            if (best < 0)
            {
                return;
            }

            CCommonSite site = old ?? new CCommonSite();
            site.Center = cell;
            site.Town = info.Town;
            site.Kind = kind;
            site.LineA = kind == ECommon.Line ? lineA : null;
            site.LineB = kind == ECommon.Line ? lineB : null;
            site.Cells.Clear();
            site.Cells.AddRange(_probe.Cells);
            site.Interior.Clear();
            site.Interior.UnionWith(site.Cells);
            site.Access.Clear();

            if (_radius > 0 && village._commonPaths)
            {
                ConnectCourt(site, village._spurReach);
            }

            int start = village._decorBounds.Count;

            if (!Furnish(village, site))
            {
                return;
            }

            BlockPlots(village._decorBounds, start);
            _claimed.UnionWith(site.Cells);
            village._retained.Add(site);
        }
    }
}
