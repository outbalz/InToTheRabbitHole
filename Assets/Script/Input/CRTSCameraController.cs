using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public class CRTSCameraController : MonoBehaviour
{
    [SerializeField, Min(0f)] private float _edgePanSpeed = 10f;
    [SerializeField, Range(0f, 0.25f)] private float _edgeBand = 0.04f;
    [Header("Zoom relative to the scene camera")]
    [SerializeField, Range(0f, 0.5f)] private float _zoomPerStep = 0.13f;
    [SerializeField, Range(0.03f, 0.9f)] private float _closestZoom = 0.075f;
    [SerializeField, Min(1f)] private float _farthestZoom = 1.65f;
    [SerializeField, Range(0.05f, 0.95f)] private float _closeViewStartsAt = 0.34f;
    [SerializeField, Range(2f, 45f)] private float _closePitch = 12f;
    [SerializeField, Min(0f)] private float _closeFocusHeight = 1.45f;
    [SerializeField, Min(0.01f)] private float _zoomSmoothTime = 0.14f;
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
    private Vector2? _initialPointer;
    private bool _edgePanArmed;
    private Quaternion _baseRotation;
    private float _baseDistance;
    private float _baseOrthographicSize;
    private float _baseFieldOfView;
    private float _zoomOutLimit;
    private Vector3 _groundFocus;
    private float _zoom = 1f;
    private float _targetZoom = 1f;
    private float _zoomVelocity;
    private Vector2 _zoomPointer;
    private Vector3 _zoomAnchor;
    private bool _hasZoomAnchor;
    private bool _hasCloseFocus;
    private Vector3 _closeFocus;
    private float _closeYaw;

    internal float PerspectiveCoverage => _camera == null ? 0f :
        2f * Mathf.Atan(Mathf.Tan(_baseFieldOfView * 0.5f * Mathf.Deg2Rad) * _zoom) * Mathf.Rad2Deg;

    private float CloseViewStart => Mathf.Max(_closeViewStartsAt, _closestZoom + 0.01f);

    private Plane GroundPlane
    {
        get
        {
            CGrid<bool> grid = CPathableGridHandler.HasInstance ? CPathableGridHandler.Grid : null;
            float height = _limitToMap ? _mapGroundHeight : grid?.OriginPosition.y ?? 0f;
            return new Plane(Vector3.up, new Vector3(0f, height, 0f));
        }
    }

    private void Awake()
    {
        _camera = GetComponent<Camera>();
        _baseRotation = transform.rotation;
        _baseOrthographicSize = _camera.orthographicSize;
        _baseFieldOfView = _camera.fieldOfView;

        if (!GroundPoint(new Ray(transform.position, transform.forward), GroundPlane, out _groundFocus))
        {
            _groundFocus = transform.position + transform.forward * 20f;
        }

        _baseDistance = Vector3.Distance(transform.position, _groundFocus);
        _zoomOutLimit = _farthestZoom;

        if (_limitToMap && TryGetGroundFootprint(GroundPlane, out Rect footprint))
        {
            float fit = Mathf.Min(_mapBounds.width / footprint.width, _mapBounds.height / footprint.height);
            _zoomOutLimit = Mathf.Min(_farthestZoom, Mathf.Max(1f, fit));
        }
    }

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
            ResetPointer();
            return;
        }

        Vector2 pointer = _mousePosition.ReadValue<Vector2>();
        Rect viewport = _camera.pixelRect;

        if (!viewport.Contains(pointer))
        {
            ResetPointer();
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
                _hasZoomAnchor = false;
                MoveOnGround(_dragAnchor - current);
                ClampToMap(ground);
                GroundPoint(_camera.ScreenPointToRay(pointer), ground, out _dragAnchor);
            }

            return;
        }

        _dragging = false;

        if (scroll == 0f && _edgeBand > 0f && EdgePanReady(pointer))
        {
            PanAtEdge(pointer, viewport, ground);
        }
    }

    private void LateUpdate()
    {
        if (_camera.isActiveAndEnabled && _zoom != _targetZoom)
        {
            AdvanceZoom(GroundPlane, Time.unscaledDeltaTime);
        }
    }

    private void Zoom(Vector2 pointer, float scroll, Plane ground)
    {
        float steps = Mathf.Clamp(scroll, -3f, 3f);
        float target = Mathf.Clamp(_targetZoom * Mathf.Exp(-steps * _zoomPerStep), _closestZoom, _zoomOutLimit);

        if (target == _targetZoom)
        {
            return;
        }

        Ray ray = _camera.ScreenPointToRay(pointer);
        _zoomPointer = pointer;
        _hasZoomAnchor = _zoom >= CloseViewStart && GroundPoint(ray, ground, out _zoomAnchor);
        _targetZoom = target;

        if (!_hasCloseFocus && target < CloseViewStart)
        {
            SetCloseFocus(ray);
        }
    }

    private void SetCloseFocus(Ray ray)
    {
        _hasCloseFocus = true;
        Vector3 focus = _hasZoomAnchor ? _zoomAnchor : _groundFocus;
        _closeFocus = focus + Vector3.up * _closeFocusHeight;
        _closeYaw = _baseRotation.eulerAngles.y;
        CUnitManager unit = null;

        if (Physics.Raycast(ray, out RaycastHit hit, _camera.farClipPlane, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Collide))
        {
            unit = hit.collider.GetComponentInParent<CUnitManager>();
        }

        if (unit == null && CUnitSelectionManager.HasInstance)
        {
            foreach (CUnitManager selected in CUnitSelectionManager.Instance.SelectedUnits)
            {
                if (selected == null || !selected.isActiveAndEnabled)
                {
                    continue;
                }

                Vector3 screen = _camera.WorldToScreenPoint(selected.transform.position);

                if (screen.z > 0f && _camera.pixelRect.Contains(screen))
                {
                    unit = selected;
                    break;
                }
            }
        }

        if (unit == null)
        {
            return;
        }

        Animator animator = unit.GetComponentInChildren<Animator>();
        Transform head = animator != null && animator.avatar != null && animator.avatar.isValid && animator.isHuman
            ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
        _closeFocus = head != null ? head.position : unit.transform.position + Vector3.up * _closeFocusHeight;
        Vector3 facing = Vector3.ProjectOnPlane(unit.transform.forward, Vector3.up);

        if (facing.sqrMagnitude > 0.001f)
        {
            _closeYaw = Quaternion.LookRotation(-facing, Vector3.up).eulerAngles.y;
        }
    }

    private void AdvanceZoom(Plane ground, float deltaTime)
    {
        _zoom = Mathf.SmoothDamp(_zoom, _targetZoom, ref _zoomVelocity, _zoomSmoothTime, Mathf.Infinity, deltaTime);

        if (Mathf.Abs(_zoom - _targetZoom) < 0.0001f)
        {
            _zoom = _targetZoom;
            _zoomVelocity = 0f;
        }

        float close = CloseViewWeight();
        Quaternion rotation = _baseRotation;

        if (close > 0f)
        {
            Vector3 angles = _baseRotation.eulerAngles;
            rotation = Quaternion.Euler(Mathf.LerpAngle(angles.x, _closePitch, close),
                Mathf.LerpAngle(angles.y, _closeYaw, close), Mathf.LerpAngle(angles.z, 0f, close));
        }

        Vector3 focus = Vector3.Lerp(_groundFocus, _closeFocus, close);
        Vector3 position = focus - rotation * Vector3.forward * (_baseDistance * _zoom);
        transform.SetPositionAndRotation(position, rotation);

        if (_camera.orthographic)
        {
            _camera.orthographicSize = _baseOrthographicSize * _zoom;
        }

        if (_hasZoomAnchor && close == 0f
            && GroundPoint(_camera.ScreenPointToRay(_zoomPointer), ground, out Vector3 current))
        {
            MoveOnGround(_zoomAnchor - current, moveCloseFocus: false);
        }

        if (_hasCloseFocus && _targetZoom >= CloseViewStart && _zoom >= CloseViewStart)
        {
            _hasCloseFocus = false;
        }

        ClampToMap(ground, moveCloseFocus: false);
    }

    private float CloseViewWeight()
    {
        float progress = _hasCloseFocus ? Mathf.InverseLerp(CloseViewStart, _closestZoom, _zoom) : 0f;
        return Mathf.SmoothStep(0f, 1f, progress);
    }

    private bool EdgePanReady(Vector2 pointer)
    {
        _initialPointer ??= pointer;

        if (Mouse.current != null && Mouse.current.delta.ReadValue().sqrMagnitude > 0f)
        {
            _edgePanArmed |= (pointer - _initialPointer.Value).sqrMagnitude >= 4f;
        }

        return _edgePanArmed;
    }

    private void PanAtEdge(Vector2 pointer, Rect viewport, Plane ground)
    {
        float x = (pointer.x - viewport.xMin) / viewport.width;
        float y = (pointer.y - viewport.yMin) / viewport.height;
        Vector2 direction = Vector2.ClampMagnitude(new Vector2(EdgeAmount(x), EdgeAmount(y)), 1f);

        if (direction == Vector2.zero)
        {
            return;
        }

        _hasZoomAnchor = false;
        Vector3 right = Vector3.ProjectOnPlane(transform.right, Vector3.up).normalized;
        Vector3 forward = Vector3.Cross(right, Vector3.up);
        float speed = _edgePanSpeed * Mathf.Max(0.12f, _zoom);
        MoveOnGround((right * direction.x + forward * direction.y) * (speed * Time.unscaledDeltaTime));
        ClampToMap(ground);
    }

    private float EdgeAmount(float coordinate)
    {
        float nearEdge = Mathf.Clamp01(1f - coordinate / _edgeBand);
        float farEdge = Mathf.Clamp01(1f - (1f - coordinate) / _edgeBand);
        return farEdge - nearEdge;
    }

    private void MoveOnGround(Vector3 offset, bool moveCloseFocus = true)
    {
        offset.y = 0f;
        transform.position += offset;
        _groundFocus += offset;

        if (moveCloseFocus)
        {
            _closeFocus += offset;
        }
    }

    private void ClampToMap(Plane ground, bool moveCloseFocus = true)
    {
        if (!_limitToMap)
        {
            return;
        }

        // Near eye level the horizon can be visible. Constrain the camera and its focus.
        float close = CloseViewWeight();
        Rect footprint;

        if (close > 0f || !TryGetGroundFootprint(ground, out footprint))
        {
            Vector3 cameraPosition = transform.position;
            Vector3 focus = Vector3.Lerp(_groundFocus, _closeFocus, close);
            footprint = Rect.MinMaxRect(Mathf.Min(cameraPosition.x, focus.x), Mathf.Min(cameraPosition.z, focus.z),
                Mathf.Max(cameraPosition.x, focus.x), Mathf.Max(cameraPosition.z, focus.z));
        }

        float minX = _mapBounds.xMin - footprint.xMin;
        float minZ = _mapBounds.yMin - footprint.yMin;
        float x = Mathf.Clamp(0f, minX, Mathf.Max(minX, _mapBounds.xMax - footprint.xMax));
        float z = Mathf.Clamp(0f, minZ, Mathf.Max(minZ, _mapBounds.yMax - footprint.yMax));
        MoveOnGround(new Vector3(x, 0f, z), moveCloseFocus);
    }

    private bool TryGetGroundFootprint(Plane ground, out Rect footprint)
    {
        Vector3 cameraPosition = transform.position;
        Vector2 min = new Vector2(cameraPosition.x, cameraPosition.z);
        Vector2 max = min;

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
            ResetPointer();
        }
    }

    private void OnDisable() => ResetPointer();

    private void ResetPointer()
    {
        _dragging = false;
        _initialPointer = null;
        _edgePanArmed = false;
    }
}
