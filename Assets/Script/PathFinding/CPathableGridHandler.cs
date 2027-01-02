using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-100)]
public class CPathableGridHandler : CSingleton<CPathableGridHandler>
{
#if UNITY_EDITOR
    internal bool FilmBuilding(int cell) => _blocked.Contains(cell);
#endif
    #region inspector
    [SerializeField] private LayerMask _pathBlockLayerMask;
    [SerializeField, Tooltip("Optional mesh-map ground colliders. Terrain and common ground colliders are detected automatically.")]
    private Collider[] _groundColliders;
    [SerializeField, Tooltip("그리드 생성 후 충돌을 끌 배경 전용 그룹")]
    private Transform[] _sceneryRoots = System.Array.Empty<Transform>();
    [Header("Fallback for scenes without a ground surface")]
    [SerializeField] private int _gridWidth = 10;
    [SerializeField] private int _gridHeight = 10;
    [Header("Grid settings")]
    [SerializeField] private bool _drawDebug = true;
    [SerializeField, Min(0.1f)] private float _cellSize = 1f;
    [SerializeField, Min(1)] private int _clusterSize = 8;
    [SerializeField, Min(1)] private int _maxConcurrentJobs = 4;
    [SerializeField, Tooltip("Optional override. If empty, use the objective marker nearest the map center.")]
    private CEnemyMarchObjective _enemyObjective;
    [Header("Corpses")]
    [SerializeField, Min(0)] private int _maxCorpses = 40;
    [SerializeField, InspectorName("아군 표적 재선택")] internal CAllyTargetRules AllyTargets = new();
    private CNavigationMap.CBuild _initialMap;
    private CNavigationScheduler _navigation;
    internal CNavigationScheduler Navigation
    {
        get
        {
            if (_initialMap != null)
            {
                _navigation = CreateNavigation();
            }

            return _navigation;
        }
    }
    #endregion

    #region private var
    private CGrid<bool> _grid;
    private List<CNavigationGroundSurface> _groundSurfaces;
    private readonly HashSet<CBuildingGridFootprint> _footprints = new HashSet<CBuildingGridFootprint>();
    private HashSet<int> _blocked = new HashSet<int>();
    private HashSet<int> _nextBlocked = new HashSet<int>();
    private bool _footprintsDirty;
    private bool _objectiveDirty = true;
    private CEnemyMarchObjective _activeEnemyObjective;
    private readonly CUnitCorpseRegistry _corpses = new CUnitCorpseRegistry();
    #endregion

    #region property
    public static CGrid<bool> Grid => Instance._grid;
    #endregion

    // Includes walkable terrain temporarily occupied by a building footprint.
    internal bool IsTerrainCell(int x, int y) => _grid[x, y] || _blocked.Contains(y * _grid.Width + x);

    internal void TrackCorpse(CUnitHealth health)
    {
        _grid.GetXY(health.transform.position, out int x, out int y);
        _corpses.Add(health, new Vector2Int(x, y), _maxCorpses);
    }

    protected override void Awake()
    {
        base.Awake();

        if (Instance != this)
        {
            return;
        }

        _grid = CNavigationGridBuilder.Build(gameObject.scene, transform.position, Mathf.Max(1, _gridWidth),
            Mathf.Max(1, _gridHeight), Mathf.Max(0.1f, _cellSize), _drawDebug, _pathBlockLayerMask, _groundColliders,
            out _groundSurfaces);

        foreach (CBuildingGridFootprint footprint in FindObjectsByType<CBuildingGridFootprint>(FindObjectsSortMode.None))
        {

            if (footprint.isActiveAndEnabled && footprint.gameObject.scene == gameObject.scene)
            {
                _footprints.Add(footprint);
            }

        }

        UpdateFootprintCells();
        if (CSceneFlight.Active && Application.platform != RuntimePlatform.WebGLPlayer)
        {
            _initialMap = new CNavigationMap.CBuild(_grid, Mathf.Max(1, _clusterSize), true);
        }
        else
        {
            _navigation = CreateNavigation();
        }

        DisableSceneryColliders();
    }

    private void DisableSceneryColliders()
    {
        foreach (Transform root in _sceneryRoots)
        {
            if (root == null)
            {
                continue;
            }

            foreach (Collider obstacle in root.GetComponentsInChildren<Collider>(true))
            {
                if (obstacle.isTrigger || obstacle is TerrainCollider || obstacle.attachedRigidbody != null ||
                    obstacle.GetComponentInParent<CBuildingGridFootprint>() != null ||
                    obstacle.GetComponentInParent<CUnitManager>() != null ||
                    _groundSurfaces.Exists(surface => surface.UsesCollider(obstacle)))
                {
                    continue;
                }

                obstacle.enabled = false;
            }
        }
    }

    private void ResolveEnemyObjective()
    {
        _objectiveDirty = false;
        _activeEnemyObjective = _enemyObjective != null && _enemyObjective.isActiveAndEnabled ? _enemyObjective : null;

        if (_activeEnemyObjective != null)
        {
            return;
        }

        Vector3 center = _grid.OriginPosition +
            new Vector3(_grid.Width - 1, 0f, _grid.Height - 1) * (_grid.CellSize * 0.5f);
        float nearest = float.PositiveInfinity;

        foreach (CEnemyMarchObjective objective in FindObjectsByType<CEnemyMarchObjective>(FindObjectsSortMode.None))
        {
            float distance = CNavigationScheduler.PlanarDistanceSquared(center, objective.Position);

            if (objective.isActiveAndEnabled && objective.gameObject.scene == gameObject.scene && distance < nearest)
            {
                nearest = distance;
                _activeEnemyObjective = objective;
            }

        }

    }

    internal void InvalidateEnemyObjective() => _objectiveDirty = true;

    internal void RegisterFootprint(CBuildingGridFootprint footprint)
    {

        if (footprint.gameObject.scene == gameObject.scene && _footprints.Add(footprint))
        {
            InvalidateFootprints();
        }

    }

    internal void UnregisterFootprint(CBuildingGridFootprint footprint)
    {

        if (_footprints.Remove(footprint))
        {
            InvalidateFootprints();
        }

    }

    internal void InvalidateFootprints() => _footprintsDirty = true;

    public bool TryGetGroundPoint(Ray ray, out Vector3 position)
    {
        position = default;

        if (_grid == null)
        {
            return false;
        }

        float closest = Mathf.Infinity;
        bool hasCollider = false;

        foreach (CNavigationGroundSurface surface in _groundSurfaces)
        {

            if (!surface.HasCollider)
            {
                continue;
            }

            hasCollider = true;

            if (surface.Raycast(ray, closest, out RaycastHit hit))
            {
                closest = hit.distance;
                position = hit.point;
            }

        }

        if (hasCollider)
        {
            return closest < Mathf.Infinity;
        }

        Plane fallback = new Plane(Vector3.up, _grid.OriginPosition);

        if (!fallback.Raycast(ray, out float distance))
        {
            return false;
        }

        position = ray.GetPoint(distance);
        position.y = _grid.GetSurfaceHeight(position);
        return true;
    }

    private bool UpdateFootprintCells()
    {
        _footprintsDirty = false;
        _nextBlocked.Clear();

        foreach (CBuildingGridFootprint footprint in _footprints)
        {
            footprint.CollectCells(_grid, _nextBlocked);
        }

        // Only remember cells that a building changed from passable to blocked.
        bool changed = false;
        _nextBlocked.RemoveWhere(cell => !_blocked.Contains(cell) && !_grid[cell % _grid.Width, cell / _grid.Width]);

        foreach (int cell in _blocked)
        {

            if (!_nextBlocked.Contains(cell))
            {
                _grid[cell % _grid.Width, cell / _grid.Width] = true;
                changed = true;
            }

        }

        foreach (int cell in _nextBlocked)
        {

            if (_grid[cell % _grid.Width, cell / _grid.Width])
            {
                _grid[cell % _grid.Width, cell / _grid.Width] = false;
                changed = true;
            }

        }

        (_blocked, _nextBlocked) = (_nextBlocked, _blocked);
        return changed;
    }

    private CNavigationScheduler CreateNavigation()
    {
        using CNavigationMap.CBuild build = _initialMap ?? new CNavigationMap.CBuild(_grid, Mathf.Max(1, _clusterSize), false);
        _initialMap = null;
        CNavigationScheduler navigation = new CNavigationScheduler(_grid, new CNavigationMap(build), Mathf.Max(1, _maxConcurrentJobs));
        navigation.SetObjective(_activeEnemyObjective);
        return navigation;
    }

    private void LateUpdate()
    {
        if (_initialMap != null && _initialMap.IsPending && CSceneFlight.Active)
        {
            return;
        }

        if (_objectiveDirty)
        {
            ResolveEnemyObjective();
            Navigation.SetObjective(_activeEnemyObjective);
        }

        if (_footprintsDirty && UpdateFootprintCells())
        {
            RebuildNavigation();
        }

        Navigation?.Tick();
    }

    private void RebuildNavigation()
    {
        CUnitPathFindingHandler[] units = FindObjectsByType<CUnitPathFindingHandler>(FindObjectsSortMode.None);
        Vector3?[] destinations = new Vector3?[units.Length];

        for (int i = 0; i < units.Length; i++)
        {
            destinations[i] = units[i].PrepareForGridRebuild(Navigation);
        }

        Navigation.Dispose();
        _navigation = CreateNavigation();

        for (int i = 0; i < units.Length; i++)
        {
            units[i].ResumeAfterGridRebuild();
        }

        for (int i = 0; i < units.Length; i++)
        {

            if (destinations[i] is Vector3 destination)
            {
                units[i].RestoreMoveAfterGridRebuild(destination);
            }

        }

    }

    protected override void OnDestroy()
    {
        _initialMap?.Dispose();
        _initialMap = null;
        _navigation?.Dispose();
        _navigation = null;
        base.OnDestroy();
    }

}
