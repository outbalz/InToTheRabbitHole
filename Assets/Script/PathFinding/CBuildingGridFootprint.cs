using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class CBuildingGridFootprint : MonoBehaviour
{
    [SerializeField, Tooltip("Optional footprint size in local X/Z. Zero uses the building's base meshes.")]
    private Vector2 _localSize;
    [SerializeField] private Vector2 _localCenter;

    private Bounds _autoBounds;
    private bool _hasAutoBounds;

    private void OnEnable()
    {

        if (CPathableGridHandler.HasInstance)
        {
            CPathableGridHandler.Instance.RegisterFootprint(this);
        }

    }

    private void OnDisable()
    {

        if (CPathableGridHandler.HasInstance)
        {
            CPathableGridHandler.Instance.UnregisterFootprint(this);
        }

    }

    public void RefreshFootprint()
    {
        _hasAutoBounds = false;

        if (isActiveAndEnabled && CPathableGridHandler.HasInstance)
        {
            CPathableGridHandler.Instance.InvalidateFootprints();
        }

    }

    internal void CollectCells(CGrid<bool> grid, HashSet<int> cells)
    {
        Bounds local = LocalBounds();

        if (local.size.x <= 0f || local.size.z <= 0f)
        {
            return;
        }

        Vector3 world = transform.TransformPoint(new Vector3(local.center.x, 0f, local.center.z));
        Vector3 right = transform.TransformVector(Vector3.right * local.extents.x);
        Vector3 forward = transform.TransformVector(Vector3.forward * local.extents.z);
        Vector2 u = new Vector2(right.x, right.z);
        Vector2 v = new Vector2(forward.x, forward.z);
        Vector2 axisU = new Vector2(-u.y, u.x).normalized;
        Vector2 axisV = new Vector2(-v.y, v.x).normalized;
        float half = grid.CellSize * 0.5f;
        float xReach = Mathf.Abs(u.x) + Mathf.Abs(v.x) + half;
        float zReach = Mathf.Abs(u.y) + Mathf.Abs(v.y) + half;
        float uReach = ProjectionReach(axisU, u, v, half);
        float vReach = ProjectionReach(axisV, u, v, half);
        Vector3 span = new Vector3(xReach, 0f, zReach);
        grid.GetXY(world - span, out int minX, out int minY);
        grid.GetXY(world + span, out int maxX, out int maxY);
        int lastX = Mathf.Min(grid.Width - 1, maxX);
        int lastY = Mathf.Min(grid.Height - 1, maxY);
        const float edgeTolerance = 0.0001f;

        for (int y = Mathf.Max(0, minY); y <= lastY; y++)
        {

            for (int x = Mathf.Max(0, minX); x <= lastX; x++)
            {
                Vector3 offset = grid.GetWorldPosition(x, y) - world;
                Vector2 delta = new Vector2(offset.x, offset.z);

                if (Mathf.Abs(delta.x) < xReach - edgeTolerance && Mathf.Abs(delta.y) < zReach - edgeTolerance &&
                    Mathf.Abs(Vector2.Dot(delta, axisU)) < uReach - edgeTolerance &&
                    Mathf.Abs(Vector2.Dot(delta, axisV)) < vReach - edgeTolerance)
                {
                    cells.Add(x + y * grid.Width);
                }

            }

        }

    }

    internal void UsePlot(BoxCollider plot)
    {
        _localSize = new Vector2(plot.size.x, plot.size.z);
        _localCenter = new Vector2(plot.center.x, plot.center.z);
        RefreshFootprint();
    }

    internal bool IsInsideGrid(CGrid<bool> grid)
    {
        Bounds local = LocalBounds();
        Vector3 min = grid.OriginPosition - Vector3.one * (grid.CellSize * 0.5f);
        float maxX = min.x + grid.Width * grid.CellSize;
        float maxZ = min.z + grid.Height * grid.CellSize;

        for (int corner = 0; corner < 4; corner++)
        {
            Vector3 point = transform.TransformPoint(new Vector3(
                (corner & 1) == 0 ? local.min.x : local.max.x, 0f, corner < 2 ? local.min.z : local.max.z));

            if (point.x < min.x || point.x > maxX || point.z < min.z || point.z > maxZ)
            {
                return false;
            }
        }

        return true;
    }

    private static float ProjectionReach(Vector2 axis, Vector2 u, Vector2 v, float half) =>
        Mathf.Abs(Vector2.Dot(axis, u)) + Mathf.Abs(Vector2.Dot(axis, v)) + half * (Mathf.Abs(axis.x) + Mathf.Abs(axis.y));

    internal Bounds LocalBounds()
    {

        if (_localSize.x > 0f && _localSize.y > 0f)
        {
            return new Bounds(new Vector3(_localCenter.x, 0f, _localCenter.y), new Vector3(_localSize.x, 0f, _localSize.y));
        }

        if (!_hasAutoBounds)
        {
            _autoBounds = MeasureBase();
            _hasAutoBounds = true;
        }

        return _autoBounds;
    }

    private Bounds MeasureBase()
    {
        List<(Bounds Bounds, bool Foundation)> meshes = new List<(Bounds, bool)>();
        float bottom = float.PositiveInfinity;
        float foundationBottom = float.PositiveInfinity;
        Matrix4x4 fromWorld = transform.worldToLocalMatrix;

        foreach (MeshFilter filter in GetComponentsInChildren<MeshFilter>())
        {
            string part = filter.name;

            if (filter.sharedMesh == null || part.Contains("apron", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Bounds bounds = TransformBounds(filter.sharedMesh.bounds, fromWorld * filter.transform.localToWorldMatrix);

            if (bounds.size.x < 0.01f || bounds.size.z < 0.01f)
            {
                continue;
            }

            bool foundation = part.StartsWith("floor", StringComparison.OrdinalIgnoreCase) ||
                part.Contains("foundation", StringComparison.OrdinalIgnoreCase);
            meshes.Add((bounds, foundation));
            bottom = Mathf.Min(bottom, bounds.min.y);

            if (foundation)
            {
                foundationBottom = Mathf.Min(foundationBottom, bounds.min.y);
            }

        }

        bool hasFoundation = !float.IsPositiveInfinity(foundationBottom);
        float baseLevel = hasFoundation ? foundationBottom : bottom;
        Bounds result = default;
        bool hasBounds = false;

        foreach ((Bounds bounds, bool foundation) in meshes)
        {

            if ((hasFoundation && !foundation) || bounds.min.y > baseLevel + 0.15f)
            {
                continue;
            }

            if (hasBounds)
            {
                result.Encapsulate(bounds);
            }

            else
            {
                result = bounds;
                hasBounds = true;
            }

        }

        return result;
    }

    private static Bounds TransformBounds(Bounds bounds, Matrix4x4 matrix)
    {
        Vector3 u = matrix.MultiplyVector(Vector3.right * bounds.extents.x);
        Vector3 v = matrix.MultiplyVector(Vector3.up * bounds.extents.y);
        Vector3 w = matrix.MultiplyVector(Vector3.forward * bounds.extents.z);
        Vector3 extent = new Vector3(Mathf.Abs(u.x) + Mathf.Abs(v.x) + Mathf.Abs(w.x),
            Mathf.Abs(u.y) + Mathf.Abs(v.y) + Mathf.Abs(w.y), Mathf.Abs(u.z) + Mathf.Abs(v.z) + Mathf.Abs(w.z));
        return new Bounds(matrix.MultiplyPoint3x4(bounds.center), extent * 2f);
    }
}
