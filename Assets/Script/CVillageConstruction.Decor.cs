using System.Collections.Generic;
using UnityEngine;

public sealed partial class CVillageConstruction
{
    public enum EDecorProp
    {
        [InspectorName("장작더미")] Logs,
        [InspectorName("판재묶음")] Boards,
        [InspectorName("목책")] Fence,
        [InspectorName("수레")] Cart,
        // Value 4 was the signpost, now reserved for road junctions.
        [InspectorName("당근상자")] Carrots = 5,
        [InspectorName("채소상자")] Lettuce,
        [InspectorName("물뿌리개")] Can,
        [InspectorName("손수레")] Barrow,
        [InspectorName("숫돌")] Grinder,
        [InspectorName("철괴")] Iron,
        [InspectorName("부품꾸러미")] Parts,
        [InspectorName("모루작업대")] Anvil,
        [InspectorName("천묶음")] Cloth,
        [InspectorName("양동이")] Pail,
        [InspectorName("침낭")] Roll,
        [InspectorName("밧줄")] Rope,
        [InspectorName("바구니")] Basket,
        [InspectorName("나무 상자")] Crate,
        [InspectorName("곡물 자루")] Sack,
        [InspectorName("나무 걸상")] Stool,
        [InspectorName("토기")] Pot,
        [InspectorName("탄약 상자")] Ammo,
        [InspectorName("들꽃")] Flower,
        [InspectorName("풀포기")] Tuft
    }

    [System.Serializable]
    public struct SDecorRule
    {
        [Min(0)] public int Level1, Level2, Level3, Level4, Level5;

        internal SDecorRule(int first)
        {
            Level1 = first;
            Level2 = first + 1;
            Level3 = first + 2;
            Level4 = first + 3;
            Level5 = first + 4;
        }

        internal int Count(int level) => level switch
        {
            1 => Level1,
            2 => Level2,
            3 => Level3,
            4 => Level4,
            _ => Level5
        };
    }

    [System.Serializable]
    private sealed class CDecorSettings
    {
        [InspectorName("생성 가능한 장식물"), Tooltip("목록에서 무작위로 선택합니다. 같은 종류를 여러 번 등록해도 후보 하나로 처리합니다.")]
        public EDecorProp[] Candidates;
        [InspectorName("레벨별 총 개수")] public SDecorRule Totals;

        internal CDecorSettings(int first, params EDecorProp[] candidates)
        {
            Candidates = candidates;
            Totals = new SDecorRule(first);
        }

        internal int Target(int level)
        {
            int target = 0;

            // A lower entry must not remove pieces during an upgrade.
            for (int i = 1; i <= Mathf.Min(level, 5); i++)
            {
                target = Mathf.Max(target, Totals.Count(i));
            }

            return Mathf.Min(target, 32);
        }
    }

    [Header("건물 장식 · 무작위 배치")]
    [SerializeField, InspectorName("건물 주변 자동 장식")] private bool _showDecorations = true;

    [SerializeField, InspectorName("대장 관저")] private CDecorSettings _hallDecorSettings = new(
        3, EDecorProp.Cart, EDecorProp.Boards, EDecorProp.Rope, EDecorProp.Fence, EDecorProp.Pail, EDecorProp.Cloth, EDecorProp.Crate, EDecorProp.Stool);

    [SerializeField, InspectorName("주택")] private CDecorSettings _houseDecorSettings = new(
        2, EDecorProp.Logs, EDecorProp.Pail, EDecorProp.Boards, EDecorProp.Fence, EDecorProp.Rope, EDecorProp.Cloth, EDecorProp.Basket, EDecorProp.Stool, EDecorProp.Pot);

    [SerializeField, InspectorName("전초기지")] private CDecorSettings _postDecorSettings = new(
        3, EDecorProp.Roll, EDecorProp.Rope, EDecorProp.Boards, EDecorProp.Fence, EDecorProp.Pail, EDecorProp.Parts, EDecorProp.Ammo, EDecorProp.Crate);

    [SerializeField, InspectorName("온실")] private CDecorSettings _farmDecorSettings = new(
        3, EDecorProp.Carrots, EDecorProp.Can, EDecorProp.Barrow, EDecorProp.Lettuce, EDecorProp.Pail, EDecorProp.Sack, EDecorProp.Basket, EDecorProp.Pot, EDecorProp.Tuft);

    [SerializeField, InspectorName("의료소")] private CDecorSettings _clinicDecorSettings = new(
        2, EDecorProp.Cloth, EDecorProp.Pail, EDecorProp.Roll, EDecorProp.Fence, EDecorProp.Pot, EDecorProp.Flower, EDecorProp.Basket);

    [SerializeField, InspectorName("무기고")] private CDecorSettings _armoryDecorSettings = new(
        3, EDecorProp.Grinder, EDecorProp.Iron, EDecorProp.Anvil, EDecorProp.Parts, EDecorProp.Boards, EDecorProp.Rope, EDecorProp.Ammo, EDecorProp.Crate, EDecorProp.Stool);

    private CDecorSettings RulesFor(CRecruitmentBuilding building)
    {
        if (building.IsHouse)
        {
            return _houseDecorSettings;
        }

        if (building.IsOutpost)
        {
            return _postDecorSettings;
        }

        return building.Service switch
        {
            CGreenhouseOption => _farmDecorSettings,
            CClinicOption => _clinicDecorSettings,
            CArmoryOption => _armoryDecorSettings,
            _ => _hallDecorSettings
        };
    }

    private static float PropSize(EDecorProp prop) => prop switch
    {
        EDecorProp.Logs => .62f,
        EDecorProp.Boards => .61f,
        EDecorProp.Fence => 1.14f,
        EDecorProp.Cart => 1.19f,
        EDecorProp.Carrots => .51f,
        EDecorProp.Lettuce => .44f,
        EDecorProp.Can => .4f,
        EDecorProp.Barrow => .9f,
        EDecorProp.Grinder => .67f,
        EDecorProp.Iron => .45f,
        EDecorProp.Parts => .39f,
        EDecorProp.Anvil => .6f,
        EDecorProp.Cloth => .57f,
        EDecorProp.Pail => .37f,
        EDecorProp.Roll => .67f,
        EDecorProp.Rope => .48f,
        EDecorProp.Basket => .44f,
        EDecorProp.Crate => .72f,
        EDecorProp.Sack => .49f,
        EDecorProp.Stool => .42f,
        EDecorProp.Pot => .45f,
        EDecorProp.Ammo => .51f,
        EDecorProp.Flower => .32f,
        EDecorProp.Tuft => .41f,
        _ => 1f
    };

    private volatile bool _decorDirty;

    private void OnValidate()
    {
        _decorDirty = true;
    }

    internal void InvalidateDecorations()
    {
        _decorDirty = true;

        if (_growDistricts || _progressivePaving || _paveYards)
        {
            InvalidateGround();
        }
    }

    private readonly Dictionary<EDecorProp, Transform> _sources = new();
    private readonly System.Random _decorRandom = new();
    private readonly List<EDecorProp> _pool = new();
    private readonly Dictionary<EDecorProp, int> _counts = new();
    private readonly List<(CRecruitmentBuilding owner, EDecorProp prop, int copy)> _pending = new();
    private GameObject _decorLibrary;
    private Transform _decorRoot;
    private readonly List<SSettlementPlot> _decorBounds = new();
    private Dictionary<(CRecruitmentBuilding owner, EDecorProp prop, int copy), Transform> _decor = new();
    private Dictionary<(CRecruitmentBuilding owner, EDecorProp prop, int copy), Transform> _nextDecor = new();

    private void ClearDecorations()
    {
        _grassBatch.Release();
        _flowerBatch.Release();

        if (_decorRoot != null)
        {
            _decorRoot.gameObject.SetActive(false);
            Destroy(_decorRoot.gameObject);
            _decorRoot = null;
            _decor.Clear();
            _nextDecor.Clear();
            _street.Clear();
            _nextStreet.Clear();
            _dividers.Clear();
            _commons.Clear();
            _tips.Clear();
            _alleys.Clear();
            _sharedSides.Clear();
            _decorBounds.Clear();
        }
    }

    private void RefreshDecorations()
    {
        if (_decorLibrary == null)
        {
            _decorLibrary = Resources.Load<GameObject>("VillageDecor");
        }

        if (_decorLibrary == null)
        {
            return;
        }

        if (_decorRoot == null)
        {
            _decorRoot = new GameObject("Village decorations").transform;
            _decorRoot.SetParent(transform, true);
        }

        _decorBounds.Clear();
        _pending.Clear();

        foreach (CRecruitmentBuilding building in _built)
        {
            if (building != null)
            {
                _decorBounds.Add(building.Plot);
            }
        }

        RefreshNeighbours();
        int alleyStart = _decorBounds.Count;
        _decorBounds.AddRange(_alleys);

        foreach (CRecruitmentBuilding building in _built)
        {
            if (_showDecorations && building != null && building.isActiveAndEnabled)
            {
                CollectDecorations(building);
            }
        }

        // Give all surviving objects priority, including those owned by later buildings.
        foreach ((CRecruitmentBuilding owner, EDecorProp prop, int copy) in _pending)
        {
            TryDecoration(owner, prop, copy);
        }

        _pending.Clear();

        foreach (Transform unused in _decor.Values)
        {
            unused.gameObject.SetActive(false);
            Destroy(unused.gameObject);
        }

        _decor.Clear();
        (_decor, _nextDecor) = (_nextDecor, _decor);
        RefreshStreet();
        RefreshCommons();
        _decorBounds.RemoveRange(alleyStart, _alleys.Count);
        RefreshFenceTips();
    }

    private void CollectDecorations(CRecruitmentBuilding building)
    {
        CDecorSettings settings = RulesFor(building);
        List<EDecorProp> choices = building.DecorationChoices;
        _pool.Clear();

        foreach (EDecorProp candidate in settings.Candidates)
        {
            if ((int)candidate != 4 && !_pool.Contains(candidate))
            {
                _pool.Add(candidate);
            }
        }

        int target = _pool.Count == 0 ? 0 : settings.Target(building.Level);
        _counts.Clear();

        // Store the actual draws on the building. Repainting roads, toggling the
        // layer and upgrading must not re-roll the existing part of the list.
        for (int i = choices.Count - 1; i >= 0; i--)
        {
            if (!_pool.Contains(choices[i]))
            {
                choices.RemoveAt(i);
            }
        }

        if (choices.Count > target)
        {
            choices.RemoveRange(target, choices.Count - target);
        }

        for (int i = 0; i < target; i++)
        {
            if (i == choices.Count)
            {
                choices.Add(DrawProp(i == 0 ? null : choices[i - 1]));
            }

            EDecorProp prop = choices[i];
            _counts.TryGetValue(prop, out int copy);
            _counts[prop] = copy + 1;
            (CRecruitmentBuilding, EDecorProp, int) key = (building, prop, copy);

            if (_decor.TryGetValue(key, out Transform existing) && existing != null)
            {
                Vector3 half = existing.GetComponent<MeshFilter>().sharedMesh.bounds.extents * PropSize(prop);

                if (ReserveDecoration(existing.position, existing.rotation, half, prop == EDecorProp.Fence))
                {
                    _decor.Remove(key);
                    _nextDecor.Add(key, existing);
                    continue;
                }
            }

            _pending.Add(key);
        }
    }

    private EDecorProp DrawProp(EDecorProp? previous)
    {
        if (_pool.Count == 1)
        {
            return _pool[0];
        }

        // Weighted reservoir sampling keeps repeats possible without favouring
        // identical full sets at the final level. Never repeat adjacent draws.
        EDecorProp selected = _pool[0];
        double total = 0;

        foreach (EDecorProp prop in _pool)
        {
            if (prop == previous)
            {
                continue;
            }

            _counts.TryGetValue(prop, out int used);
            double weight = 1.0 / (1 + 3 * used);
            total += weight;

            if (_decorRandom.NextDouble() * total < weight)
            {
                selected = prop;
            }
        }

        return selected;
    }

    private void TryDecoration(CRecruitmentBuilding owner, EDecorProp prop, int copy)
    {
        if (!_sources.TryGetValue(prop, out Transform source))
        {
            source = _decorLibrary.transform.Find(prop.ToString());

            if (source == null)
            {
                return;
            }

            _sources.Add(prop, source);
        }

        SSettlementPlot plot = owner.Plot;
        Transform marker = owner.transform;
        Vector3 center = new(plot.Center.x, marker.position.y, plot.Center.y);
        int seed = Mathf.RoundToInt(center.x * 100f) * 7381 ^ Mathf.RoundToInt(center.z * 100f) * 193;
        seed ^= seed >> 5;
        int side = (seed & 1) == 0 ? 1 : -1;
        float size = PropSize(prop);
        Vector3 half = source.GetComponent<MeshFilter>().sharedMesh.bounds.extents * size;
        float jitter = ((seed >> 5 & 7) - 3.5f) * 1.8f;
        int start = prop == EDecorProp.Fence ? 2 : ((int)prop + copy) % 2;

        // Keep the front doorway clear. Try both sides and the back before a second row.
        for (int attempt = 0; attempt < 32; attempt++)
        {
            int edge = (start + attempt / 2) % 3;
            bool back = edge == 2;
            Vector3 outward = back ? marker.forward : marker.right * (edge == 0 ? side : -side);
            Vector3 tangent = back ? marker.right : -marker.forward;
            float yaw = prop switch
            {
                EDecorProp.Fence or EDecorProp.Cart or EDecorProp.Barrow => back ? 90f : 0f,
                EDecorProp.Roll or EDecorProp.Rope => back ? 0f : 90f,
                _ => jitter
            };
            Quaternion rotation = marker.rotation * Quaternion.Euler(0, yaw, 0);
            float reach = Mathf.Abs(Vector3.Dot(rotation * Vector3.right, outward)) * half.x +
                Mathf.Abs(Vector3.Dot(rotation * Vector3.forward, outward)) * half.z;
            int pair = attempt % 18 / 6;
            float along = (pair == 0 ? .34f : pair == 1 ? 1.02f : 0f) + ((seed >> 2 & 7) - 3.5f) * .035f;
            along *= ((attempt + copy + (int)prop) & 1) == 0 ? 1 : -1;
            Vector3 rim = plot.ClosestPoint(center + outward * 20f + tangent * along);
            Vector3 position = rim + outward * (reach + (attempt < 18 ? .13f : .82f));

            if (!ReserveDecoration(position, rotation, half, prop == EDecorProp.Fence))
            {
                continue;
            }

            if (!_decor.Remove((owner, prop, copy), out Transform instance) || instance == null)
            {
                instance = Instantiate(source, _decorRoot);
                instance.localScale = Vector3.one * size;
            }

            instance.SetPositionAndRotation(position, rotation);
            _nextDecor.Add((owner, prop, copy), instance);
            return;
        }
    }

    private bool ReserveDecoration(Vector3 position, Quaternion rotation, Vector3 half, bool personalFence = false)
    {
        Vector3 right = rotation * Vector3.right * half.x;
        Vector3 forward = rotation * Vector3.forward * half.z;
        SSettlementPlot bounds = new(position, rotation, half + Vector3.one * .025f);

        if (personalFence)
        {
            foreach (SSettlementPlot side in _sharedSides)
            {
                if (side.Overlaps(bounds, bounds.Center - side.Center))
                {
                    return false;
                }
            }
        }

        foreach (SSettlementPlot occupied in _decorBounds)
        {
            Vector2 delta = bounds.Center - occupied.Center;
            float reach = bounds.Reach + occupied.Reach;

            if (delta.sqrMagnitude < reach * reach && occupied.Overlaps(bounds, delta))
            {
                return false;
            }
        }

        // Sample the oriented footprint, including the ends of long objects like carts and fences.
        int columns = Mathf.Max(1, Mathf.CeilToInt(right.magnitude * 8));
        int rows = Mathf.Max(1, Mathf.CeilToInt(forward.magnitude * 8));

        for (int x = 0; x <= columns; x++)
        {
            for (int z = 0; z <= rows; z++)
            {
                Vector3 point = position + right * (2f * x / columns - 1f) + forward * (2f * z / rows - 1f);

                if (!_groundPaint.CanDecorate(point))
                {
                    return false;
                }
            }
        }

        _decorBounds.Add(bounds);
        return true;
    }
}

public sealed partial class CRecruitmentBuilding
{
    internal readonly List<CVillageConstruction.EDecorProp> DecorationChoices = new();
}
