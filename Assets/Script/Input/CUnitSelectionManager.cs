using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class CUnitSelectionManager : CSingleton<CUnitSelectionManager>
{
    [SerializeField] private Camera _selectionCamera;
    [SerializeField] private CVillageConstruction _construction;
    [SerializeField] private LayerMask _selectionMask = Physics.DefaultRaycastLayers;
    [SerializeField, Min(1f)] private float _dragThreshold = 8f;
    [SerializeField] private Canvas _overlay;
    [SerializeField] private RectTransform _selectionBox;
    [SerializeField] private Material _selectionRingMaterial;

    private readonly List<CUnitManager> _selection = new List<CUnitManager>();
    private readonly List<Collider> _selectionColliders = new List<Collider>();
    private Mesh _selectionRingMesh;
    private InputAction _mouseClick;
    private InputAction _mousePosition;
    private InputAction _mouseRightClick;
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

        ClearSelection();
        ClearBuildingSelection();
        AddSelection(unit);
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
    }

    private void LateUpdate()
    {
        HoveredPost = null;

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

        Camera camera = SelectionCamera;

        if (!Application.isFocused || camera == null || (_construction != null && _construction.BlocksWorldInput) ||
            _mouseClick == null || !_mouseClick.enabled || _mousePosition == null || !_mousePosition.enabled)
        {
            CancelDrag();
            return;
        }

        Vector2 pointer = _mousePosition.ReadValue<Vector2>();

        if (_mouseClick.WasPressedThisFrame())
        {
            CancelDrag();
            _trackingPointer = camera.pixelRect.Contains(pointer) && !PointerOverUI();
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
            HoveredPost = PickPost(ray, camera.farClipPlane);

            if (_mouseRightClick.WasPressedThisFrame())
            {
                MoveSelection(ray, HoveredPost);
            }

        }

    }

    private static bool PointerOverUI() =>
        EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

    private void Select(Camera camera, Vector2 pointer, Rect box)
    {
        ClearSelection();
        ClearBuildingSelection();

        if (_dragging)
        {

            foreach (CUnitManager unit in FindObjectsByType<CUnitManager>(FindObjectsSortMode.None))
            {
                Vector3 screen = camera.WorldToScreenPoint(unit.transform.position);

                if (unit.CanBeSelected && screen.z >= camera.nearClipPlane && screen.z <= camera.farClipPlane &&
                    camera.pixelRect.Contains(screen) && box.Contains(screen) && HasSelectableCollider(unit))
                {
                    AddSelection(unit);
                }

            }

        }

        else
        {
            SelectClickedObject(camera.ScreenPointToRay(pointer), camera.farClipPlane);
        }

        SelectionChanged?.Invoke();
    }

    private void SelectClickedObject(Ray ray, float distance)
    {
        bool hitUnit = Physics.Raycast(ray, out RaycastHit unitHit, distance, _selectionMask, QueryTriggerInteraction.Collide);
        float buildingRange = hitUnit ? unitHit.distance : distance;

        CRecruitmentBuilding building = PickBuilding(ray, buildingRange);

        if (building != null)
        {
            SelectedBuilding = building;
            return;
        }

        if (hitUnit && unitHit.collider.GetComponentInParent<CUnitManager>() is CUnitManager unit && unit.CanBeSelected)
        {
            AddSelection(unit);
        }
    }

    private void AddSelection(CUnitManager unit)
    {
        _selection.Add(unit);
        unit.Deactivated += OnUnitDeactivated;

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

        if (unit == null)
        {
            return;
        }

        unit.Deactivated -= OnUnitDeactivated;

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
        // Plot boxes and decorative colliders only identify potential hits.
        if (!Physics.Raycast(ray, out RaycastHit hit, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide) ||
            hit.collider.GetComponentInParent<CRecruitmentBuilding>() == null)
        {
            return null;
        }

        return _construction != null ? _construction.PickBuilding(ray, distance) : null;
    }

    private CRecruitmentBuilding PickPost(Ray ray, float distance)
    {
        CRecruitmentBuilding building = PickBuilding(ray, distance);
        return building != null && building.IsOutpost ? building : null;
    }

    private void MoveSelection(Ray ray, CRecruitmentBuilding post)
    {

        if (_selection.Count == 0 || !CPathableGridHandler.HasInstance)
        {
            return;
        }

        CGrid<bool> grid = CPathableGridHandler.Grid;

        if (grid == null)
        {
            return;
        }

        Vector3 destination;

        if (post != null)
        {
            destination = post.PostEdge(_selection[0].transform.position);
        }
        else if (!CPathableGridHandler.Instance.TryGetGroundPoint(ray, out destination))
        {
            return;
        }

        grid.GetXY(destination, out int goalX, out int goalY);

        if (goalX < 0 || goalX >= grid.Width || goalY < 0 || goalY >= grid.Height)
        {
            return;
        }

        if (_selection.Count == 1 && post == null)
        {

            if (grid[goalX, goalY])
            {
                _selection[0].RequestMove(destination);
            }

            return;
        }

        List<Vector3> goals = FindMoveGoals(grid, destination, goalX, goalY, _selection.Count);
        CNavigationScheduler navigation = CPathableGridHandler.Instance.Navigation;

        if (post != null && navigation != null && goals.Count > 0)
        {
            post.TransferGuards(_selection, navigation, true);
        }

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
            nearest.RequestMove(goal);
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
            CancelDrag();
        }

    }
}
