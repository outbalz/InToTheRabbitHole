using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class CUnitSelectionManager : CSingleton<CUnitSelectionManager>
{
    [SerializeField] private Camera _selectionCamera;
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
    public event Action SelectionChanged;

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

        Camera camera = _selectionCamera != null ? _selectionCamera : Camera.main;

        if (!Application.isFocused || camera == null ||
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

        if (!_trackingPointer && camera.pixelRect.Contains(pointer) && !PointerOverUI() &&
            _mouseRightClick != null && _mouseRightClick.enabled && _mouseRightClick.WasPressedThisFrame())
        {
            MoveSelection(camera.ScreenPointToRay(pointer));
        }

    }

    private static bool PointerOverUI() =>
        EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

    private void Select(Camera camera, Vector2 pointer, Rect box)
    {
        ClearSelection();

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

        else if (Physics.Raycast(camera.ScreenPointToRay(pointer), out RaycastHit hit, camera.farClipPlane,
            _selectionMask, QueryTriggerInteraction.Collide))
        {
            CUnitManager unit = hit.collider.GetComponentInParent<CUnitManager>();

            if (unit != null && unit.CanBeSelected)
            {
                AddSelection(unit);
            }

        }

        SelectionChanged?.Invoke();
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

    private void MoveSelection(Ray ray)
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

        Plane plane = new Plane(Vector3.up, grid.OriginPosition);

        if (!plane.Raycast(ray, out float distance))
        {
            return;
        }

        Vector3 destination = ray.GetPoint(distance);
        grid.GetXY(destination, out int goalX, out int goalY);

        if (goalX < 0 || goalX >= grid.Width || goalY < 0 || goalY >= grid.Height)
        {
            return;
        }

        if (_selection.Count == 1)
        {

            if (grid[goalX, goalY])
            {
                _selection[0].RequestMove(destination);
            }

            return;
        }

        // Give each selected leader a different walkable goal near the click.
        List<Vector3> goals = new List<Vector3>();

        for (int y = 0; y < grid.Height; y++)
        {

            for (int x = 0; x < grid.Width; x++)
            {

                if (grid[x, y])
                {
                    goals.Add(grid.GetWorldPosition(x, y));
                }

            }

        }

        goals.Sort((a, b) => (a - destination).sqrMagnitude.CompareTo((b - destination).sqrMagnitude));
        HashSet<CUnitManager> assigned = new HashSet<CUnitManager>();

        for (int i = 0; i < goals.Count && i < _selection.Count; i++)
        {
            Vector3 goal = goals[i];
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
        CancelDrag();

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
