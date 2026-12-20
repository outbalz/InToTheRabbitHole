using System.Collections.Generic;
using UnityEngine;

public sealed partial class CVillageConstruction
{
    [Header("4단계 · 인접 건물")]
    [SerializeField, InspectorName("인접 건물 조정")]
    [Tooltip("출입구와 좁은 골목을 비웁니다. 나란한 건물 사이의 공유 목책은 개별 장식 개수와 별도로 배치합니다.")]
    private bool _coordinateNeighbours = true;
    [SerializeField, Min(0f), InspectorName("공유 목책 최소 간격 (m)")] private float _minFenceGap = 1.25f;
    [SerializeField, Min(0f), InspectorName("인접 판정 최대 간격 (m)")] private float _maxNeighbourGap = 2.8f;

    [SerializeField, InspectorName("목책 끝 소품")] private bool _dressFenceEnds = true;

    private readonly List<SSettlementPlot> _alleys = new();
    private Dictionary<(Transform fence, EDecorProp prop), Transform> _tips = new();
    private Dictionary<(Transform fence, EDecorProp prop), Transform> _nextTips = new();
    private readonly List<SSettlementPlot> _sharedSides = new();
    private readonly List<Transform> _dividers = new();

    private void RefreshNeighbours()
    {
        _sharedSides.Clear();
        _alleys.Clear();
        int used = 0;

        if (_showDecorations && _coordinateNeighbours)
        {
            foreach (CRecruitmentBuilding building in _built)
            {
                if (building == null || !building.isActiveAndEnabled)
                {
                    continue;
                }

                Transform marker = building.transform;
                Vector3 door = building.Plot.ClosestPoint(marker.position - marker.forward * 20f);
                _decorBounds.Add(new SSettlementPlot(door - marker.forward * .65f, marker.rotation, new Vector3(.55f, 0, .75f)));
            }

            Transform source = _decorLibrary.transform.Find(nameof(EDecorProp.Fence));

            for (int i = 0; i < _built.Count; i++)
            {
                CRecruitmentBuilding a = _built[i];

                if (a == null || !a.isActiveAndEnabled)
                {
                    continue;
                }

                for (int j = i + 1; j < _built.Count; j++)
                {
                    CRecruitmentBuilding b = _built[j];

                    if (b != null && b.isActiveAndEnabled && a.Settlement == b.Settlement)
                    {
                        ArrangeSide(a, b, source, ref used);
                    }
                }
            }
        }

        while (_dividers.Count > used)
        {
            int last = _dividers.Count - 1;
            _dividers[last].gameObject.SetActive(false);
            Destroy(_dividers[last].gameObject);
            _dividers.RemoveAt(last);
        }
    }

    private void RefreshFenceTips()
    {
        if (_coordinateNeighbours && _dressFenceEnds && _showDecorations)
        {
            foreach (Transform divider in _dividers)
            {
                DressEnd(divider, true);
            }

            foreach (((CRecruitmentBuilding owner, EDecorProp prop, int copy) key, Transform item) in _decor)
            {
                if (key.prop == EDecorProp.Fence)
                {
                    DressEnd(item, false);
                }
            }
        }

        foreach (Transform unused in _tips.Values)
        {
            unused.gameObject.SetActive(false);
            Destroy(unused.gameObject);
        }

        _tips.Clear();
        (_tips, _nextTips) = (_nextTips, _tips);
    }

    private void DressEnd(Transform fence, bool shared)
    {
        Vector3 center = fence.position;
        int seed = Mathf.RoundToInt(center.x * 97f + center.z * 53f) & 255;
        float length = fence.GetComponent<MeshFilter>().sharedMesh.bounds.extents.z * fence.localScale.z;
        EDecorProp prop = seed % 3 == 0 ? EDecorProp.Logs : EDecorProp.Tuft;
        float sign = shared || (seed & 1) == 0 ? 1f : -1f;

        // A shared divider has a rear end and an open approach at the front.
        for (int i = 0; i < (shared ? 2 : 4); i++)
        {
            float end = i < 2 ? sign : -sign;
            float side = ((seed + i) & 1) == 0 ? 1f : -1f;
            Vector3 tip = center + fence.forward * (end * length) + fence.right * (side * .34f);

            if (!TryTip(fence, prop, tip, seed))
            {
                continue;
            }

            Vector3 offset = fence.forward * (end * .33f) - fence.right * (side * .33f);
            TryTip(fence, prop == EDecorProp.Logs ? EDecorProp.Tuft : EDecorProp.Flower, tip + offset, seed + 31);
            break;
        }
    }

    private bool TryTip(Transform fence, EDecorProp prop, Vector3 position, int seed)
    {
        Transform source = _decorLibrary.transform.Find(prop.ToString());

        if (source == null)
        {
            return false;
        }

        float scale = PropSize(prop) * (.82f + seed % 7 * .035f);
        Quaternion rotation = fence.rotation * Quaternion.Euler(0, prop == EDecorProp.Logs ? 90 : seed, 0);
        Vector3 half = source.GetComponent<MeshFilter>().sharedMesh.bounds.extents * scale;

        if (!ReserveDecoration(position, rotation, half))
        {
            return false;
        }

        if (!_tips.Remove((fence, prop), out Transform instance) || instance == null)
        {
            instance = Instantiate(source, _decorRoot);
        }

        instance.localScale = Vector3.one * scale;
        instance.SetPositionAndRotation(position, rotation);
        _nextTips.Add((fence, prop), instance);
        return true;
    }

    private bool AllowsDivider(CRecruitmentBuilding building)
    {
        CDecorSettings rules = RulesFor(building);
        return rules.Target(building.Level) > 0 && System.Array.IndexOf(rules.Candidates, EDecorProp.Fence) >= 0;
    }

    private void ArrangeSide(CRecruitmentBuilding a, CRecruitmentBuilding b, Transform source, ref int used)
    {
        SSettlementPlot first = a.Plot;
        SSettlementPlot second = b.Plot;
        float range = first.Reach + second.Reach + _maxNeighbourGap;

        if ((second.Center - first.Center).sqrMagnitude > range * range)
        {
            return;
        }

        Vector3 fa = a.transform.forward;
        Vector3 fb = b.transform.forward;

        if (Vector3.Dot(fa, fb) < .72f)
        {
            return;
        }

        // Use the bisector so radial plots share a single boundary.
        Vector3 back = (fa + fb).normalized;
        Vector3 delta = new(second.Center.x - first.Center.x, 0, second.Center.y - first.Center.y);

        if (Mathf.Abs(Vector3.Dot(delta, back)) > 1.15f)
        {
            return;
        }

        Vector3 middle = new Vector3(first.Center.x, a.transform.position.y, first.Center.y) + delta * .5f;
        Vector3 left = first.ClosestPoint(middle);
        Vector3 right = second.ClosestPoint(middle);
        float gap = Mathf.Abs(Vector3.Dot(right - left, Vector3.Cross(Vector3.up, back)));

        if (gap > _maxNeighbourGap)
        {
            return;
        }

        Vector3 center = (left + right) * .5f;
        Quaternion rotation = Quaternion.LookRotation(back);
        _sharedSides.Add(new SSettlementPlot(center, rotation, new Vector3(gap * .5f + .15f, 0, 1.55f)));

        if (gap >= _minFenceGap && source != null && (AllowsDivider(a) || AllowsDivider(b)))
        {
            Vector3 position = center + back * .42f;
            Vector3 scale = new(1.14f, 1.14f, 1.65f);
            Vector3 half = Vector3.Scale(source.GetComponent<MeshFilter>().sharedMesh.bounds.extents, scale);

            if (ReserveDecoration(position, rotation, half))
            {
                if (used == _dividers.Count)
                {
                    Transform divider = Instantiate(source, _decorRoot);
                    divider.name = "Shared fence";
                    divider.localScale = scale;
                    _dividers.Add(divider);
                }

                _dividers[used++].SetPositionAndRotation(position, rotation);
            }
        }

        // Reserve visual clearance only. These shapes never affect navigation.
        float clearance = gap < _minFenceGap ? gap * .5f : .38f;
        _alleys.Add(new SSettlementPlot(center, rotation, new Vector3(clearance, 0, 1.5f)));
    }
}
