using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public class CRTSCameraController : MonoBehaviour
{
    [SerializeField, Min(0f)] private float _edgePanSpeed = 10f;
    [SerializeField, Range(0f, 0.25f)] private float _edgeBand = 0.04f;
    [SerializeField, Range(0f, .5f)] private float _zoomPerStep = .13f;
    [SerializeField] private Vector2 _orthographicZoomRange = new Vector2(6f, 28f);
    [SerializeField] private Vector2 _perspectiveZoomRange = new Vector2(25f, 65f);
    [Header("Map bounds (world X/Z)")]
    [SerializeField] private bool _limitToMap;
    [SerializeField] private Rect _mapBounds = new Rect(-64f, -64f, 128f, 128f);
    [SerializeField] private float _mapGroundHeight;

    private Camera _camera;
    private InputAction _mousePosition;
    private InputAction _wheelClick;
    private InputAction _mouseScroll;
    private Vector3 _dragAnchor;
    private bool _dragging;

    private Plane GroundPlane
    {
        get
        {
            CGrid<bool> grid = CPathableGridHandler.HasInstance ? CPathableGridHandler.Grid : null;
            float height = _limitToMap ? _mapGroundHeight : grid?.OriginPosition.y ?? 0f;
            return new Plane(Vector3.up, new Vector3(0f, height, 0f));
        }
    }

    private float ProjectionSize
    {
        get => _camera.orthographic ? _camera.orthographicSize : _camera.fieldOfView;
        set
        {
            if (_camera.orthographic)
            {
                _camera.orthographicSize = value;
            }
            else
            {
                _camera.fieldOfView = value;
            }
        }
    }

    private void Awake() => _camera = GetComponent<Camera>();

    private void Start()
    {
        if (!CInputDispatcher.HasInstance)
        {
            return;
        }

        CInputDispatcher input = CInputDispatcher.Instance;
        input.TryGetAction("MousePosition", out _mousePosition);
        input.TryGetAction("WheelClick", out _wheelClick);
        input.TryGetAction("MouseScroll", out _mouseScroll);
    }

    private void Update()
    {
        if (!Application.isFocused || !_camera.isActiveAndEnabled || _mousePosition == null || !_mousePosition.enabled)
        {
            _dragging = false;
            return;
        }

        Vector2 pointer = _mousePosition.ReadValue<Vector2>();
        Rect viewport = _camera.pixelRect;

        if (!viewport.Contains(pointer))
        {
            _dragging = false;
            return;
        }

        Plane ground = GroundPlane;
        float scroll = _mouseScroll != null && _mouseScroll.enabled ? _mouseScroll.ReadValue<float>() : 0f;

        if (scroll != 0f)
        {
            Zoom(pointer, scroll, ground);
        }

        if (_wheelClick != null && _wheelClick.enabled && _wheelClick.IsPressed())
        {
            if (_wheelClick.WasPressedThisFrame())
            {
                _dragging = GroundPoint(_camera.ScreenPointToRay(pointer), ground, out _dragAnchor);
            }

            if (_dragging && GroundPoint(_camera.ScreenPointToRay(pointer), ground, out Vector3 current))
            {
                MoveOnGround(_dragAnchor - current);
                ClampToMap(ground);
                GroundPoint(_camera.ScreenPointToRay(pointer), ground, out _dragAnchor);
            }

            return;
        }

        _dragging = false;

        if (_edgeBand > 0f)
        {
            PanAtEdge(pointer, viewport);
        }
    }

    private void LateUpdate()
    {
        if (_limitToMap && _camera.isActiveAndEnabled)
        {
            ClampToMap(GroundPlane);
        }
    }

    private void Zoom(Vector2 pointer, float scroll, Plane ground)
    {
        if (_zoomPerStep <= 0f)
        {
            return;
        }

        bool anchored = GroundPoint(_camera.ScreenPointToRay(pointer), ground, out Vector3 anchor);
        Vector2 range = _camera.orthographic ? _orthographicZoomRange : _perspectiveZoomRange;
        float largest = _camera.orthographic ? float.MaxValue : 179f;
        float minimum = Mathf.Clamp(range.x, .1f, largest);
        float maximum = Mathf.Clamp(range.y, minimum, largest);
        ProjectionSize = Mathf.Clamp(ProjectionSize * Mathf.Exp(-scroll * _zoomPerStep), minimum, maximum);

        if (_limitToMap)
        {
            FitToMap(ground, out _);
        }

        if (anchored && GroundPoint(_camera.ScreenPointToRay(pointer), ground, out Vector3 current))
        {
            MoveOnGround(anchor - current);
        }

        ClampToMap(ground);
    }

    private void PanAtEdge(Vector2 pointer, Rect viewport)
    {
        float x = (pointer.x - viewport.xMin) / viewport.width;
        float y = (pointer.y - viewport.yMin) / viewport.height;
        Vector2 direction = Vector2.ClampMagnitude(new Vector2(EdgeAmount(x), EdgeAmount(y)), 1f);
        Vector3 right = Vector3.ProjectOnPlane(transform.right, Vector3.up).normalized;
        Vector3 forward = Vector3.Cross(right, Vector3.up);
        MoveOnGround((right * direction.x + forward * direction.y) * (_edgePanSpeed * Time.unscaledDeltaTime));
    }

    private float EdgeAmount(float coordinate)
    {
        float nearEdge = Mathf.Clamp01(1f - coordinate / _edgeBand);
        float farEdge = Mathf.Clamp01(1f - (1f - coordinate) / _edgeBand);
        return farEdge - nearEdge;
    }

    private void MoveOnGround(Vector3 offset)
    {
        offset.y = 0f;
        transform.position += offset;
    }

    private void ClampToMap(Plane ground)
    {
        if (!_limitToMap || !FitToMap(ground, out Rect footprint))
        {
            return;
        }

        float minX = _mapBounds.xMin - footprint.xMin;
        float minZ = _mapBounds.yMin - footprint.yMin;
        float x = Mathf.Clamp(0f, minX, Mathf.Max(minX, _mapBounds.xMax - footprint.xMax));
        float z = Mathf.Clamp(0f, minZ, Mathf.Max(minZ, _mapBounds.yMax - footprint.yMax));
        transform.position += new Vector3(x, 0f, z);
    }

    private bool FitToMap(Plane ground, out Rect footprint)
    {
        if (ViewFits(ground, out footprint))
        {
            return true;
        }

        // A wider viewport can require zooming closer to keep all four corners in bounds.
        float upper = ProjectionSize;
        float lower = Mathf.Min(.1f, upper);
        ProjectionSize = lower;

        if (!ViewFits(ground, out footprint))
        {
            ProjectionSize = upper;
            return false;
        }

        for (int step = 0; step < 16; step++)
        {
            ProjectionSize = (lower + upper) * .5f;

            if (ViewFits(ground, out _))
            {
                lower = ProjectionSize;
            }
            else
            {
                upper = ProjectionSize;
            }
        }

        ProjectionSize = lower;
        return ViewFits(ground, out footprint);
    }

    private bool ViewFits(Plane ground, out Rect footprint)
    {
        Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);

        for (int corner = 0; corner < 4; corner++)
        {
            Ray ray = _camera.ViewportPointToRay(new Vector3(corner % 2, corner / 2, 0f));

            if (!GroundPoint(ray, ground, out Vector3 point))
            {
                footprint = default;
                return false;
            }

            Vector2 xz = new Vector2(point.x, point.z);
            min = Vector2.Min(min, xz);
            max = Vector2.Max(max, xz);
        }

        footprint = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        return footprint.width <= _mapBounds.width && footprint.height <= _mapBounds.height;
    }

    private static bool GroundPoint(Ray ray, Plane ground, out Vector3 point)
    {
        bool hit = ground.Raycast(ray, out float distance);
        point = ray.GetPoint(distance);
        return hit;
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused)
        {
            _dragging = false;
        }
    }

    private void OnDisable() => _dragging = false;
}
