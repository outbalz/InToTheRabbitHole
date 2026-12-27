using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public enum ELeaderGroundStyle
{
    [InspectorName("표시 안 함")] None = 0,
    [InspectorName("01 · 지휘 표식")] Command = 1,
    [InspectorName("03 · 별빛 나침반")] Compass = 3,
    [InspectorName("04 · 전술 조명")] TacticalLight = 4,
    [InspectorName("05 · 좌우 표식")] SidePointers = 5,
    [InspectorName("기존 선택 원")] Original = 6
}

public class CUnitSelectionManager : CSingleton<CUnitSelectionManager>
{
    [SerializeField] private Camera _selectionCamera;
    [SerializeField] private CVillageConstruction _construction;
    [SerializeField] private LayerMask _selectionMask = Physics.DefaultRaycastLayers;
    [SerializeField, Min(1f)] private float _dragThreshold = 8f;
    [SerializeField] private Canvas _overlay;
    [SerializeField] private RectTransform _selectionBox;
    [SerializeField] private Material _selectionRingMaterial;

    [Header("토끼 대장 선택 표시")]
    [SerializeField] private CSelectionFlagTheme _flagPrefab;
    [SerializeField, Range(0f, 1f)] private float _idleFlagAlpha = 0.27f;
    [SerializeField, Range(0f, 1f)] private float _hoverFlagAlpha = 0.78f;
    [SerializeField, Min(.1f)] private float _doubleClickSeconds = .35f;
    private readonly List<CSelectionFlagTheme> _flags = new List<CSelectionFlagTheme>();
    private CSelectionFlagTheme _hoverFlag;
    private CUnitManager _lastClick;
    private int _clickVersion;
    private double _clickTime;

    internal float HoverFlagAlpha => Mathf.Max(_hoverFlagAlpha, _idleFlagAlpha);

    internal void RegisterFlag(CSelectionFlagTheme flag)
    {
        if (!_flags.Contains(flag))
        {
            _flags.Add(flag);
        }
    }

    internal void UnregisterFlag(CSelectionFlagTheme flag)
    {
        _flags.Remove(flag);
    }

    private void UpdateFlagHover(Camera camera, Vector2 pointer)
    {
        float nearest = float.PositiveInfinity;

        foreach (CSelectionFlagTheme flag in _flags)
        {
            if (flag.Owner != null && flag.Owner.CanBeSelected &&
                flag.HitTest(camera, pointer, out float depth) && depth < nearest)
            {
                nearest = depth;
                _hoverFlag = flag;
            }
        }

        if (_hoverFlag != null && (PointerOverUI() ||
            PickBuilding(camera.ScreenPointToRay(pointer), nearest) != null))
        {
            _hoverFlag = null;
        }

        if (_hoverFlag != null)
        {
            _hoverFlag.Hovered = true;
        }
    }

    [SerializeField] private ELeaderGroundStyle _groundStyle = ELeaderGroundStyle.Compass;
    [SerializeField] private GameObject _lightPrefab;
    private ELeaderGroundStyle _lastGroundStyle;

    internal float IdleFlagAlpha => _idleFlagAlpha;
    internal ELeaderGroundStyle GroundStyle => _groundStyle;
    internal GameObject LightPrefab => _lightPrefab;
    internal CSelectionFlagTheme FlagPrefab => _flagPrefab;

    private readonly List<CUnitManager> _selection = new List<CUnitManager>();
    private readonly List<Collider> _selectionColliders = new List<Collider>();
    private Mesh _selectionRingMesh;
    private InputAction _mouseClick;
    private InputAction _mousePosition;
    private InputAction _mouseRightClick;
    private InputAction _attackMove;
    private InputAction _hold;
    private InputAction _shift;
    private bool _attackPending;
    private bool _additive;
    internal CRecruitmentBuilding VisibleBuilding { get; set; }
    private Vector2 _dragStart;
    private bool _trackingPointer;
    private bool _dragging;

    public IReadOnlyList<CUnitManager> SelectedUnits => _selection;
    public CRecruitmentBuilding SelectedBuilding { get; private set; }
    internal CRecruitmentBuilding HoveredPost { get; private set; }
    internal Vector2 PointerPosition { get; private set; }
    internal Camera SelectionCamera => _selectionCamera != null ? _selectionCamera : Camera.main;
    public event Action SelectionChanged;

    public void ClearBuildingSelection() => SelectedBuilding = null;

    public void SelectLeader(CUnitManager unit)
    {
        if (unit == null || !unit.CanBeSelected)
        {
            return;
        }

        _attackPending = false;
        ClearBuildingSelection();
        SelectSingle(unit, _shift?.IsPressed() == true);
        SelectionChanged?.Invoke();
    }

    private void Start()
    {

        if (!CInputDispatcher.HasInstance)
        {
            return;
        }

        CInputDispatcher input = CInputDispatcher.Instance;
        input.TryGetAction("MouseClick", out _mouseClick);
        input.TryGetAction("MousePosition", out _mousePosition);
        input.TryGetAction("MouseRightClick", out _mouseRightClick);
        input.TryGetAction("A", out _attackMove);
        input.TryGetAction("S", out _hold);
        input.TryGetAction("Shift", out _shift);
    }

    private void LateUpdate()
    {
        if (CTutorial.Blocking)
        {
            return;
        }

        HoveredPost = null;

        if (_hoverFlag != null)
        {
            _hoverFlag.Hovered = false;
            _hoverFlag = null;
        }


        if (_lastGroundStyle != _groundStyle)
        {
            _lastGroundStyle = _groundStyle;

            foreach (CUnitManager unit in _selection)
            {
                if (unit != null)
                {
                    UpdateGround(unit);
                }
            }
        }

        bool selectionChanged = false;

        for (int i = _selection.Count - 1; i >= 0; i--)
        {
            CUnitManager unit = _selection[i];

            if (unit == null || !unit.CanBeSelected)
            {
                RemoveSelectionAt(i);
                selectionChanged = true;
            }

        }

        if (selectionChanged)
        {
            SelectionChanged?.Invoke();
        }

        if (_selection.Count == 0 || CInputDispatcher.Pressed("Escape"))
        {
            _attackPending = false;
        }

        Camera camera = SelectionCamera;

        if (!Application.isFocused || camera == null || (_construction != null && _construction.BlocksWorldInput) ||
            _mouseClick == null || !_mouseClick.enabled || _mousePosition == null || !_mousePosition.enabled)
        {
            _attackPending = false;
            CancelDrag();
            return;
        }

        ProcessWorldInput(camera, _mousePosition.ReadValue<Vector2>());
    }

    private void ProcessWorldInput(Camera camera, Vector2 pointer)
    {

        if (camera.pixelRect.Contains(pointer))
        {
            UpdateFlagHover(camera, pointer);
        }

        if (_selection.Count > 0 && _hold != null && _hold.WasPressedThisFrame())
        {
            _attackPending = false;
            CancelDrag();

            foreach (CUnitManager leader in _selection)
            {
                CSoundManager.Bank?.Hold.Play();
                leader.Navigation.HoldGround();
            }

            return;
        }

        if (_selection.Count > 0 && _attackMove?.WasPressedThisFrame() == true)
        {
            CancelDrag();
            _lastClick = null;
            _attackPending = true;
        }

        bool rightClick = _mouseRightClick?.WasPressedThisFrame() == true;

        if (rightClick)
        {
            _attackPending = false;
        }
        else if (_attackPending && _mouseClick.WasPressedThisFrame() &&
            camera.pixelRect.Contains(pointer) && !PointerOverUI())
        {
            _attackPending = false;
            CancelDrag();
            Ray attackRay = camera.ScreenPointToRay(pointer);
            MoveSelection(attackRay, _construction?.PickBuilding(attackRay, camera.farClipPlane), true);
            return;
        }

        if (SelectedBuilding != null && SelectedBuilding == VisibleBuilding && SelectedBuilding.TypeIndex == 0 &&
            !_trackingPointer && rightClick &&
            camera.pixelRect.Contains(pointer) && !PointerOverUI() && CPathableGridHandler.HasInstance &&
            CPathableGridHandler.Instance.TryGetGroundPoint(camera.ScreenPointToRay(pointer), out Vector3 point))
        {
            CNavigationScheduler map = CPathableGridHandler.Instance.Navigation;
            int cell = map != null ? map.Cell(point) : -1;
            CGrid<bool> grid = CPathableGridHandler.Grid;

            if (cell >= 0 && grid[cell % grid.Width, cell / grid.Width])
            {
                SelectedBuilding.SetRallyPoint(map.Position(cell));
            }

            return;
        }

        if (_mouseClick.WasPressedThisFrame())
        {
            CancelDrag();
            _trackingPointer = camera.pixelRect.Contains(pointer) && !PointerOverUI();
            _additive = _shift?.IsPressed() == true;
            _dragStart = pointer;
        }

        if (_trackingPointer)
        {
            _dragging |= (pointer - _dragStart).sqrMagnitude >= _dragThreshold * _dragThreshold;
            Rect box = Rect.MinMaxRect(
                Mathf.Min(_dragStart.x, pointer.x), Mathf.Min(_dragStart.y, pointer.y),
                Mathf.Max(_dragStart.x, pointer.x), Mathf.Max(_dragStart.y, pointer.y));

            if (_mouseClick.WasReleasedThisFrame())
            {

                if (_dragging || !PointerOverUI())
                {
                    Select(camera, pointer, box);
                }

                CancelDrag();
            }

            else if (_dragging)
            {
                DrawSelectionBox(box);
            }

        }

        if (_selection.Count > 0 && !_trackingPointer && camera.pixelRect.Contains(pointer) && !PointerOverUI() &&
            _mouseRightClick != null && _mouseRightClick.enabled)
        {
            PointerPosition = pointer;
            Ray ray = camera.ScreenPointToRay(pointer);
            CRecruitmentBuilding building = rightClick
                ? _construction?.PickBuilding(ray, camera.farClipPlane)
                : PickBuilding(ray, camera.farClipPlane);
            HoveredPost = building != null && building.IsOutpost ? building : null;

            if (rightClick)
            {
                MoveSelection(ray, building);
            }

        }

    }

    private static bool PointerOverUI() =>
        EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

    private void Select(Camera camera, Vector2 pointer, Rect box)
    {
        ClearBuildingSelection();

        if (_dragging)
        {
            if (!_additive)
            {
                ClearSelection();
            }

            _lastClick = null;

            foreach (CUnitManager unit in FindObjectsByType<CUnitManager>(FindObjectsSortMode.None))
            {
                Vector3 screen = camera.WorldToScreenPoint(unit.transform.position);

                if (unit.CanBeSelected && screen.z >= camera.nearClipPlane && screen.z <= camera.farClipPlane &&
                    camera.pixelRect.Contains(screen) && box.Contains(screen) && !_selection.Contains(unit) && HasSelectableCollider(unit))
                {
                    AddSelection(unit);
                }

            }

        }

        else
        {
            CUnitManager target = _hoverFlag != null ? _hoverFlag.Owner :
                SelectClickedObject(camera.ScreenPointToRay(pointer), camera.farClipPlane);

            if (target != null && target.CanBeSelected)
            {
                SelectSingle(target, _additive);
            }
            else if (!_additive || SelectedBuilding != null)
            {
                ClearSelection();
            }

            HandleBossClick(camera, _additive ? null : target);
        }

        SelectionChanged?.Invoke();
    }

    private void HandleBossClick(Camera camera, CUnitManager target)
    {
        double now = Time.unscaledTimeAsDouble;

        if (target != null && target == _lastClick && target.SpawnVersion == _clickVersion &&
            now - _clickTime <= _doubleClickSeconds && camera.TryGetComponent(out CRTSCameraController controller))
        {
            controller.FocusOn(target);
            _lastClick = null;
            return;
        }

        _lastClick = target;
        _clickVersion = target != null ? target.SpawnVersion : 0;
        _clickTime = now;
    }

    private CUnitManager SelectClickedObject(Ray ray, float distance)
    {
        bool hitUnit = Physics.Raycast(ray, out RaycastHit unitHit, distance, _selectionMask, QueryTriggerInteraction.Collide);
        float buildingRange = hitUnit ? unitHit.distance : distance;

        CRecruitmentBuilding building = PickBuilding(ray, buildingRange);

        if (building != null)
        {
            SelectedBuilding = building;
            return null;
        }

        if (hitUnit && unitHit.collider.GetComponentInParent<CUnitManager>() is CUnitManager unit && unit.CanBeSelected)
        {
            return unit;
        }

        if (Physics.Raycast(ray, out RaycastHit hit, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide) &&
            hit.collider.GetComponentInParent<CUnitManager>() is CUnitManager enemy &&
            enemy.Role == EUnitNavigationRole.Enemy && enemy.Definition != null && enemy.Definition.BossAura != null)
        {
            return enemy;
        }

        return null;
    }

    private void SelectSingle(CUnitManager unit, bool additive)
    {
        if (!additive)
        {
            ClearSelection();
        }

        int index = _selection.IndexOf(unit);

        if (index >= 0)
        {
            RemoveSelectionAt(index);
        }
        else
        {
            AddSelection(unit);
        }
    }

    private void AddSelection(CUnitManager unit)
    {
        CSoundManager.Bank?.Select.Play();
        _selection.Add(unit);
        unit.Deactivated += OnUnitDeactivated;

        if (unit.Flag != null)
        {
            unit.Flag.Selected = true;
        }

        UpdateGround(unit);
    }

    private void UpdateGround(CUnitManager unit)
    {
        if (unit.Flag != null && _groundStyle != ELeaderGroundStyle.Original)
        {
            if (unit.TryGetComponent(out CUnitSelectionRing existing))
            {
                existing.Hide();
            }

            return;
        }

        if (_selectionRingMaterial == null)
        {
            return;
        }

        if (_selectionRingMesh == null)
        {
            _selectionRingMesh = CUnitSelectionRing.CreateMesh();
        }

        if (!unit.TryGetComponent(out CUnitSelectionRing ring))
        {
            ring = unit.gameObject.AddComponent<CUnitSelectionRing>();
        }

        ring.Show(_selectionRingMesh, _selectionRingMaterial);
    }

    private void OnUnitDeactivated(CUnitManager unit)
    {
        int index = _selection.IndexOf(unit);

        if (index >= 0)
        {
            RemoveSelectionAt(index);
            SelectionChanged?.Invoke();
        }

    }

    private void ClearSelection()
    {

        for (int i = _selection.Count - 1; i >= 0; i--)
        {
            RemoveSelectionAt(i);
        }

    }

    private void RemoveSelectionAt(int index)
    {
        CUnitManager unit = _selection[index];
        _selection.RemoveAt(index);

        if (_selection.Count == 0)
        {
            _attackPending = false;
        }

        if (unit == null)
        {
            return;
        }

        unit.Deactivated -= OnUnitDeactivated;

        if (unit.Flag != null)
        {
            unit.Flag.Selected = false;
        }

        if (unit.TryGetComponent(out CUnitSelectionRing ring))
        {
            ring.Hide();
        }

    }

    private bool HasSelectableCollider(CUnitManager unit)
    {
        unit.GetComponentsInChildren(false, _selectionColliders);
        bool selectable = false;

        foreach (Collider collider in _selectionColliders)
        {

            if (collider.enabled && (_selectionMask.value & (1 << collider.gameObject.layer)) != 0 &&
                collider.GetComponentInParent<CUnitManager>() == unit)
            {
                selectable = true;
                break;
            }

        }

        _selectionColliders.Clear();
        return selectable;
    }

    private CRecruitmentBuilding PickBuilding(Ray ray, float distance)
    {
        // Only building surfaces compete within the distance allowed by unit selection.

        return _construction != null ? _construction.PickBuilding(ray, distance) : null;
    }

    internal event Action<Vector3> Ordered;

    private void MoveSelection(Ray ray, CRecruitmentBuilding building, bool attackMove = false)
    {
        if (_selection.Count == 0 || !CPathableGridHandler.HasInstance)
        {
            return;
        }

        CGrid<bool> grid = CPathableGridHandler.Grid;
        CNavigationScheduler navigation = CPathableGridHandler.Instance.Navigation;

        if (grid == null || navigation == null)
        {
            return;
        }

        if (building != null)
        {
            MoveToEdge(grid, navigation, building, default, attackMove);
            return;
        }

        if (!CPathableGridHandler.Instance.TryGetGroundPoint(ray, out Vector3 destination))
        {
            return;
        }

        grid.GetXY(destination, out int goalX, out int goalY);

        if (goalX < 0 || goalX >= grid.Width || goalY < 0 || goalY >= grid.Height)
        {
            return;
        }

        if (!grid[goalX, goalY])
        {
            MoveToEdge(grid, navigation, null, destination, attackMove);
            return;
        }

        if (_selection.Count == 1)
        {
            (attackMove ? CSoundManager.Bank?.AttackMove : CSoundManager.Bank?.Move)?.Play();
            _selection[0].RequestMove(destination, attackMove);
            Ordered?.Invoke(destination);
            return;
        }

        List<Vector3> goals = FindMoveGoals(grid, destination, goalX, goalY, _selection.Count);
        HashSet<CUnitManager> assigned = new HashSet<CUnitManager>();

        foreach (Vector3 goal in goals)
        {
            CUnitManager nearest = null;
            float bestDistance = float.PositiveInfinity;

            foreach (CUnitManager unit in _selection)
            {
                float squaredDistance = (unit.transform.position - goal).sqrMagnitude;

                if (!assigned.Contains(unit) && squaredDistance < bestDistance)
                {
                    bestDistance = squaredDistance;
                    nearest = unit;
                }

            }

            assigned.Add(nearest);
            (attackMove ? CSoundManager.Bank?.AttackMove : CSoundManager.Bank?.Move)?.Play();
            nearest.RequestMove(goal, attackMove);
            Ordered?.Invoke(goal);
        }

    }

    private void MoveToEdge(CGrid<bool> grid, CNavigationScheduler navigation,
        CRecruitmentBuilding building, Vector3 point, bool attackMove)
    {
        SSettlementPlot plot = building != null ? building.Plot : default;
        int radius = Mathf.CeilToInt((building != null ? 2f * plot.Reach + 2f : 2f) / grid.CellSize);
        HashSet<int> assigned = new();
        List<Vector3> ring = new();

        foreach (CUnitManager leader in _selection)
        {
            Vector3 origin = leader.transform.position;
            Vector3 edge = building != null ? plot.ClosestPoint(origin) : point;
            grid.GetXY(edge, out int x, out int y);
            int best = -1;
            float distance = float.PositiveInfinity;

            for (int r = 0; r <= radius; r++)
            {
                ring.Clear();
                AddWalkableRing(grid, x, y, r, ring);

                foreach (Vector3 candidate in ring)
                {
                    float offset = CNavigationScheduler.PlanarDistanceSquared(edge, candidate);
                    int cell = navigation.Cell(candidate);

                    if (offset < distance && !assigned.Contains(cell) &&
                        navigation.CanReach(leader.Navigation.PathStart, cell) &&
                        navigation.CanStop(leader, cell, allowAlliedSupport: true))
                    {
                        best = cell;
                        distance = offset;
                    }
                }

                if (distance <= r * r * grid.CellSize * grid.CellSize)
                {
                    break;
                }
            }

            if (best >= 0)
            {
                assigned.Add(best);
                (attackMove ? CSoundManager.Bank?.AttackMove : CSoundManager.Bank?.Move)?.Play();
                leader.RequestMove(navigation.Position(best), attackMove);
                Ordered?.Invoke(navigation.Position(best));
            }
        }
    }

    private static List<Vector3> FindMoveGoals(CGrid<bool> grid, Vector3 destination, int goalX, int goalY, int count)
    {
        List<Vector3> goals = new List<Vector3>(count);
        int maxRadius = Mathf.Max(Mathf.Max(goalX, grid.Width - 1 - goalX), Mathf.Max(goalY, grid.Height - 1 - goalY));
        int radius = 0;

        while (radius <= maxRadius && goals.Count < count)
        {
            AddWalkableRing(grid, goalX, goalY, radius, goals);
            radius++;
        }

        Comparison<Vector3> nearestFirst = (a, b) =>
            (a - destination).sqrMagnitude.CompareTo((b - destination).sqrMagnitude);
        goals.Sort(nearestFirst);

        if (goals.Count >= count && radius <= maxRadius)
        {
            // A later ring may be closer on uneven terrain. Its horizontal distance
            // bounds its full distance to the click.
            Vector3 center = grid.GetWorldPosition(goalX, goalY);
            float offset = Mathf.Max(Mathf.Abs(destination.x - center.x), Mathf.Abs(destination.z - center.z));
            float cutoff = Vector3.Distance(goals[count - 1], destination);
            int lastRadius = Mathf.Min(maxRadius, Mathf.CeilToInt((cutoff + offset) / grid.CellSize));

            if (radius <= lastRadius)
            {
                for (; radius <= lastRadius; radius++)
                {
                    AddWalkableRing(grid, goalX, goalY, radius, goals);
                }

                goals.Sort(nearestFirst);
            }
        }

        if (goals.Count > count)
        {
            goals.RemoveRange(count, goals.Count - count);
        }

        return goals;
    }

    private static void AddWalkableRing(CGrid<bool> grid, int centerX, int centerY, int radius, List<Vector3> goals)
    {
        int left = centerX - radius;
        int right = centerX + radius;
        int bottom = centerY - radius;
        int top = centerY + radius;

        for (int x = Mathf.Max(0, left); x <= Mathf.Min(grid.Width - 1, right); x++)
        {
            if (grid[x, bottom])
            {
                goals.Add(grid.GetWorldPosition(x, bottom));
            }

            if (top != bottom && grid[x, top])
            {
                goals.Add(grid.GetWorldPosition(x, top));
            }
        }

        for (int y = Mathf.Max(0, bottom + 1); y <= Mathf.Min(grid.Height - 1, top - 1); y++)
        {
            if (grid[left, y])
            {
                goals.Add(grid.GetWorldPosition(left, y));
            }

            if (grid[right, y])
            {
                goals.Add(grid.GetWorldPosition(right, y));
            }
        }
    }

    private void DrawSelectionBox(Rect box)
    {

        if (_selectionBox == null)
        {
            GameObject canvasObject = new GameObject("Unit Selection Overlay", typeof(RectTransform), typeof(Canvas));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(canvasObject, gameObject.scene);
            _overlay = canvasObject.GetComponent<Canvas>();
            _overlay.renderMode = RenderMode.ScreenSpaceOverlay;
            _overlay.sortingOrder = 100;

            GameObject boxObject = new GameObject("Selection Box", typeof(RectTransform), typeof(Image), typeof(Outline));
            _selectionBox = boxObject.GetComponent<RectTransform>();
            _selectionBox.SetParent(_overlay.transform, false);
            _selectionBox.anchorMin = _selectionBox.anchorMax = _selectionBox.pivot = Vector2.zero;

            Image image = boxObject.GetComponent<Image>();
            image.color = new Color(0.25f, 0.8f, 1f, 0.18f);
            image.raycastTarget = false;
            Outline outline = boxObject.GetComponent<Outline>();
            outline.effectColor = new Color(0.25f, 0.8f, 1f, 0.95f);
        }

        _selectionBox.anchoredPosition = box.min;
        _selectionBox.sizeDelta = box.size;
        _selectionBox.gameObject.SetActive(true);
    }

    private void CancelDrag()
    {
        _trackingPointer = false;
        _dragging = false;

        if (_selectionBox != null)
        {
            _selectionBox.gameObject.SetActive(false);
        }

    }

    private void OnDisable()
    {
        HoveredPost = null;

        if (_hoverFlag != null)
        {
            _hoverFlag.Hovered = false;
            _hoverFlag = null;
        }

        CancelDrag();
        ClearBuildingSelection();

        if (_selection.Count > 0)
        {
            ClearSelection();
            SelectionChanged?.Invoke();
        }

    }

    protected override void OnDestroy()
    {

        if (_overlay != null)
        {
            Destroy(_overlay.gameObject);
        }

        if (_selectionRingMesh != null)
        {
            Destroy(_selectionRingMesh);
        }

        base.OnDestroy();
    }

    private void OnApplicationFocus(bool focused)
    {

        if (!focused)
        {
            _attackPending = false;
            CancelDrag();
        }

    }
}
