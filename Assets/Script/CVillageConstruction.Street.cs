using System.Collections.Generic;
using UnityEngine;

public sealed partial class CVillageConstruction
{
    [Header("길가 장식 · 자동 도로 사용 시")]
    [SerializeField, InspectorName("가로등")] private bool _showStreetLamps = true;
    [SerializeField, Range(3f, 18f), InspectorName("가로등 최소 간격 (m)")] private float _lampSpacing = 7f;
    [SerializeField, InspectorName("갈림길 이정표")] private bool _showJunctionSigns = true;
    [SerializeField, Min(5f), InspectorName("주요 길목 이정표 최소 간격 (m)")] private float _signSpacing = 18f;

    private bool StreetEnabled => _showPaths && (_showStreetLamps || _showJunctionSigns);
    private GameObject _lampPrefab;
    private int _lampLevel;
    private readonly List<(int cell, Vector3 position, Quaternion facing)> _lampSites = new();
    private readonly List<float> _nearestLamp = new();

    private int UnlockedDecorLevel()
    {
        if (_wallet == null || _wallet.Shrine == null)
        {
            return 0;
        }

        for (int level = 5; level >= 2; level--)
        {
            if (_wallet.Shrine.CanReachBuildingLevel(level))
            {
                return level;
            }
        }

        return 1;
    }

    private void PlaceUnlockedLamps()
    {
        // Keep the full road layout at level five. A long first road alone should
        // not light up an otherwise empty village.
        int count = _lampSites.Count;
        int target = _lampLevel switch
        {
            1 => Mathf.Min(count * 15 / 100, _built.Count / 4),
            2 => Mathf.Min(count * 35 / 100, _built.Count / 2),
            3 => Mathf.Min(count * 55 / 100, _built.Count * 3 / 4),
            4 => Mathf.Min(count * 75 / 100, _built.Count),
            5 => count,
            _ => 0
        };

        _nearestLamp.Clear();

        for (int i = 0; i < count; i++)
        {
            _nearestLamp.Add(float.PositiveInfinity);
        }

        // Start near the shrine and fill the largest gaps. The same prefix of
        // this ordering survives the next unlock, including after a debug reset.
        Vector3 previous = ShrineCenter;

        for (int placed = 0; placed < target; placed++)
        {
            int best = -1;
            float score = float.NegativeInfinity;

            for (int i = 0; i < count; i++)
            {
                if (_nearestLamp[i] < 0f)
                {
                    continue;
                }

                float distance = (_lampSites[i].position - previous).sqrMagnitude;

                if (placed > 0)
                {
                    _nearestLamp[i] = Mathf.Min(_nearestLamp[i], distance);
                }

                float priority = placed == 0 ? -distance : _nearestLamp[i];

                if (priority > score)
                {
                    best = i;
                    score = priority;
                }
            }

            _nearestLamp[best] = -1f;
            (int cell, Vector3 position, Quaternion facing) = _lampSites[best];
            PlaceStreetObject(cell, false, position, facing, _lampPrefab.transform, 1f);
            previous = position;
        }
    }
    private Dictionary<(int cell, bool sign), Transform> _street = new();
    private Dictionary<(int cell, bool sign), Transform> _nextStreet = new();

    private void RefreshStreet()
    {
        if (StreetEnabled)
        {
            if (_showStreetLamps && _lampPrefab == null)
            {
                _lampPrefab = Resources.Load<GameObject>("StreetLamp");
            }

            _lampSites.Clear();
            _groundPaint.PlaceStreet(this);
            PlaceUnlockedLamps();
        }

        foreach (Transform unused in _street.Values)
        {
            unused.gameObject.SetActive(false);
            Destroy(unused.gameObject);
        }

        _street.Clear();
        (_street, _nextStreet) = (_nextStreet, _street);
    }

    private bool TryStreet(int cell, bool sign, Vector3 position, Vector3 towardRoad)
    {
        foreach (KeyValuePair<(int cell, bool sign), Transform> placed in _nextStreet)
        {
            // Junction signs are always reserved before lamp candidates.
            float gap = sign ? _signSpacing : 3f;

            if ((placed.Value.position - position).sqrMagnitude < gap * gap)
            {
                return false;
            }
        }

        if (!sign)
        {
            foreach ((int other, Vector3 point, Quaternion _) in _lampSites)
            {
                if (other == cell || (point - position).sqrMagnitude < _lampSpacing * _lampSpacing)
                {
                    return false;
                }
            }
        }

        Transform source = sign ? _decorLibrary.transform.Find("Sign") : _lampPrefab.transform;
        float scale = sign ? 1.08f : 1f;
        Quaternion facing = Quaternion.LookRotation(towardRoad) * Quaternion.Euler(0, sign ? 0 : -90, 0);
        Bounds mesh = source.GetComponent<MeshFilter>().sharedMesh.bounds;
        Vector3 center = position + facing * (mesh.center * scale);

        if (!ReserveDecoration(center, facing, mesh.extents * scale + new Vector3(.08f, 0, .08f)))
        {
            return false;
        }

        if (sign)
        {
            PlaceStreetObject(cell, true, position, facing, source, scale);
        }
        else
        {
            _lampSites.Add((cell, position, facing));
        }

        return true;
    }

    private void PlaceStreetObject(int cell, bool sign, Vector3 position, Quaternion facing, Transform source, float scale)
    {
        if (!_street.Remove((cell, sign), out Transform instance))
        {
            instance = Instantiate(source, _decorRoot);
            instance.localScale = Vector3.one * scale;
        }

        instance.SetPositionAndRotation(position, facing);
        _nextStreet.Add((cell, sign), instance);
    }

    private sealed partial class CVillageGround
    {
        private readonly HashSet<(int a, int b)> _edges = new();
        private readonly Dictionary<int, int> _degree = new();

        internal void PlaceStreet(CVillageConstruction village)
        {
            // Count distinct undirected segments. A bend or a shared stretch has degree two.
            _edges.Clear();
            _degree.Clear();

            foreach (int[] lane in _lanes.Values)
            {
                for (int i = 1; i < lane.Length; i++)
                {
                    int a = lane[i - 1];
                    int b = lane[i];

                    if (_edges.Add(a < b ? (a, b) : (b, a)))
                    {
                        _degree.TryGetValue(a, out int first);
                        _degree.TryGetValue(b, out int second);
                        _degree[a] = first + 1;
                        _degree[b] = second + 1;
                    }
                }
            }

            if (village._showJunctionSigns)
            {
                // TraceLane runs from the destination back to the starting gate.
                // Prefer shrine approaches over incoming outpost links.
                PlaceWaymarks(village, Shrine);
                PlaceWaymarks(village, CentralRoad);
            }

            if (!village._showStreetLamps || village._lampPrefab == null)
            {
                return;
            }

            foreach (int[] lane in _lanes.Values)
            {
                for (int i = 2; i < lane.Length - 2; i += 2)
                {
                    int cell = lane[i];

                    if (_degree[cell] != 2)
                    {
                        continue;
                    }

                    Vector2 tangent = (Position(lane[i + 2]) - Position(lane[i - 2])).normalized;
                    Vector2 side = new(-tangent.y, tangent.x);
                    TryShoulder(village, cell, false, (cell ^ (cell >> 4)) % 2 == 0 ? side : -side);
                }
            }
        }

        private void PlaceWaymarks(CVillageConstruction village, int target)
        {
            foreach (KeyValuePair<(int town, int source, int target), int[]> road in _lanes)
            {
                if (road.Key.target != target)
                {
                    continue;
                }

                foreach (int cell in road.Value)
                {
                    if (_degree.TryGetValue(cell, out int degree) && degree >= 3 &&
                        TryShoulder(village, cell, true, Vector2.right))
                    {
                        break;
                    }
                }
            }
        }

        private bool TryShoulder(CVillageConstruction village, int cell, bool sign, Vector2 side)
        {
            int samples = sign ? 12 : 2;

            for (int i = 0; i < samples; i++)
            {
                float angle = i * (Mathf.PI * 2f / samples);
                Vector2 normal = side * Mathf.Cos(angle) + new Vector2(-side.y, side.x) * Mathf.Sin(angle);
                Vector2 point = Position(cell) + normal * (_radius + (sign ? 1.02f : .99f));

                if (!ClearOfGates(point))
                {
                    continue;
                }

                Vector3 position = new(point.x, 0, point.y);
                position.y = _grid.GetSurfaceHeight(position);

                if (village.TryStreet(cell, sign, position, new Vector3(-normal.x, 0, -normal.y)))
                {
                    return true;
                }
            }

            return false;
        }

        private bool ClearOfGates(Vector2 point)
        {
            foreach (SGate gate in _gates)
            {
                if ((Position(gate.Cell) - point).sqrMagnitude < 1.44f)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
