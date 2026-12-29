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
    [Header("대장 더블클릭 추적")]
    [SerializeField, Min(1f)] private float _followDistance = 4.8f;
    [SerializeField, Min(0f), Tooltip("화면 아래쪽에 이동 명령 공간을 확보하기 위해 추적 중심을 카메라 쪽으로 옮기는 거리")]
    private float _followGroundOffset = .85f;
    [SerializeField, Min(.01f)] private float _followSmoothTime = .18f;
    [Header("원정 성공 · 마을 전경")]
    [SerializeField, Min(.1f), InspectorName("전환 시간 (초)")] private float _victorySeconds = 2.65f;
    [SerializeField, Min(1f), InspectorName("전경 높이")] private float _victoryHeight = 31f;
    [SerializeField, Min(1f), InspectorName("신단과의 수평 거리")] private float _victoryDistance = 41f;
    [SerializeField, Range(20f, 90f), InspectorName("전경 시야각")] private float _victoryFov = 57f;
    private bool _victory;
    private CUnitManager _followUnit;
    private int _followVersion;
    private Vector3 _followVelocity;

    [Header("Map bounds (world X/Z)")]
    [SerializeField] private bool _limitToMap;
    [SerializeField] private Rect _mapBounds = new Rect(-64f, -64f, 128f, 128f);
    [SerializeField] private float _mapGroundHeight;
    [SerializeField, Range(0f, 1f), Tooltip("원근 카메라의 화면 반폭 중 좌우 이동 한도에서 제외할 비율")]
    private float _horizontalInsetRatio;
    [SerializeField, Tooltip("화면 반높이에 비례해 줄일 북쪽(-Z), 남쪽(+Z) 이동 한도")]
    private Vector2 _verticalInsetRatios;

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
    private Vector3 _initialGroundFocus;
    private Rect _initialCameraSpan;
    private Vector3 _groundFocus;
    private float _zoom = 1f;
    internal float CurrentZoom => _zoom;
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

        _initialGroundFocus = _groundFocus;
        _initialCameraSpan = GroundSpan(transform.position, _groundFocus);
        _baseDistance = Vector3.Distance(transform.position, _groundFocus);
        _zoomOutLimit = _farthestZoom;

        if (_limitToMap && _camera.orthographic)
        {
            Rect footprint = GetOrthographicFootprint(GroundPlane);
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
        if (_victory || CTutorial.Blocking)
        {
            return;
        }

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
            StopFollowing();
            Zoom(pointer, scroll, ground);
        }

        if (_wheelClick != null && _wheelClick.enabled && _wheelClick.IsPressed())
        {
            if (_wheelClick.WasPressedThisFrame())
            {
                StopFollowing();
                _dragging = GroundPoint(_camera.ScreenPointToRay(pointer), ground, out _dragAnchor);
            }

            if (_dragging && GroundPoint(_camera.ScreenPointToRay(pointer), ground, out Vector3 current))
            {
                _hasZoomAnchor = false;

                if (!_camera.orthographic && _zoom != _targetZoom)
                {
                    _dragAnchor = current;
                }
                else
                {
                    MoveOnGround(_dragAnchor - current);
                    ClampToMap(ground);
                    GroundPoint(_camera.ScreenPointToRay(pointer), ground, out _dragAnchor);
                }
            }

            return;
        }

        _dragging = false;

        if (scroll == 0f && (_zoom == _targetZoom || _followUnit != null) && _edgeBand > 0f && EdgePanReady(pointer))
        {
            PanAtEdge(pointer, viewport, ground);
        }
    }

    private void LateUpdate()
    {
        if (_victory || CTutorial.Blocking)
        {
            return;
        }

        if (!ReferenceEquals(_followUnit, null) && (_followUnit == null || !_followUnit.isActiveAndEnabled || !_followUnit.IsAlive ||
            _followUnit.Retreating || _followUnit.SpawnVersion != _followVersion))
        {
            StopFollowing();
        }

        if (_camera.isActiveAndEnabled && (_zoom != _targetZoom || _followUnit != null))
        {
            AdvanceZoom(GroundPlane, Time.unscaledDeltaTime);
        }
    }

    internal void ShowVillage(Vector3 shrine)
    {
        if (_victory)
        {
            return;
        }

        _victory = true;
        StopFollowing();
        ResetPointer();
        StartCoroutine(FrameVillage(shrine));
    }

    private System.Collections.IEnumerator FrameVillage(Vector3 shrine)
    {
        Quaternion startRotation = transform.rotation;
        float startDistance = _baseDistance * _zoom;
        Vector3 startFocus = transform.position + transform.forward * startDistance;
        float startFov = _camera.fieldOfView;
        Vector3 forward = Vector3.ProjectOnPlane(_baseRotation * Vector3.forward, Vector3.up).normalized;
        Vector3 view = forward * _victoryDistance - Vector3.up * _victoryHeight;
        Quaternion endRotation = Quaternion.LookRotation(view);
        double start = Time.unscaledTimeAsDouble;
        float progress = 0f;

        while (progress < 1f)
        {
            yield return null;
            progress = Mathf.Clamp01((float)(Time.unscaledTimeAsDouble - start) / _victorySeconds);
            float blend = Mathf.SmoothStep(0f, 1f, progress);
            // Pull back before crossing the village when starting at unit height.
            float pullback = Mathf.SmoothStep(0f, 1f, progress * 1.25f);
            float distance = Mathf.Lerp(startDistance, view.magnitude, pullback);
            Quaternion rotation = Quaternion.Slerp(startRotation, endRotation, blend);
            _groundFocus = Vector3.Lerp(startFocus, shrine, blend);
            _targetZoom = _zoom = distance / _baseDistance;
            transform.SetPositionAndRotation(_groundFocus - rotation * Vector3.forward * distance, rotation);

            if (_camera.orthographic)
            {
                _camera.orthographicSize = _baseOrthographicSize * _zoom;
            }
            else
            {
                _camera.fieldOfView = Mathf.Lerp(startFov, _victoryFov, blend);
            }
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

        _targetZoom = target;

        // In perspective, dolly along the view and keep the ground focus and heading stable.
        if (!_camera.orthographic)
        {
            _hasZoomAnchor = false;
            return;
        }

        Ray ray = _camera.ScreenPointToRay(pointer);
        _zoomPointer = pointer;
        _hasZoomAnchor = _zoom >= CloseViewStart && TryGetZoomAnchor(ray, ground, out _zoomAnchor);
        if (!_hasCloseFocus && target < CloseViewStart)
        {
            SetCloseFocus(ray);
        }
    }

    private bool TryGetZoomAnchor(Ray ray, Plane ground, out Vector3 anchor)
    {
        if (!GroundPoint(ray, ground, out anchor) ||
            _camera.transform.InverseTransformPoint(anchor).z > _camera.farClipPlane)
        {
            return false;
        }

        // At a shallow camera angle the cursor can project far beyond the playable map.
        return !_limitToMap || _mapBounds.Contains(new Vector2(anchor.x, anchor.z));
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
        float smooth = _zoomSmoothTime;

        if (_followUnit != null)
        {
            smooth = _followSmoothTime;
            _targetZoom = Mathf.Clamp(_followDistance / _baseDistance, _closestZoom, _zoomOutLimit);
            Vector3 forward = Vector3.ProjectOnPlane(_baseRotation * Vector3.forward, Vector3.up).normalized;
            Vector3 target = _followUnit.transform.position - forward * _followGroundOffset;
            target.y = _groundFocus.y;
            Vector3 next = Vector3.SmoothDamp(_groundFocus, target, ref _followVelocity,
                smooth * .66f, Mathf.Infinity, deltaTime);
            MoveOnGround(next - _groundFocus);
        }

        _zoom = Mathf.SmoothDamp(_zoom, _targetZoom, ref _zoomVelocity, smooth, Mathf.Infinity, deltaTime);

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
                _camera.orthographic ? Mathf.LerpAngle(angles.y, _closeYaw, close) : angles.y,
                Mathf.LerpAngle(angles.z, 0f, close));
        }

        Vector3 focus = _camera.orthographic
            ? Vector3.Lerp(_groundFocus, _closeFocus, close)
            : _groundFocus + Vector3.up * (_closeFocusHeight * close);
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

        ClampToMap(ground);
    }

    private float CloseViewWeight()
    {
        float progress = !_camera.orthographic || _hasCloseFocus
            ? Mathf.InverseLerp(CloseViewStart, _closestZoom, _zoom)
            : 0f;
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

        StopFollowing();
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

    internal void FocusOn(CUnitManager unit)
    {
        if (unit == null || !unit.isActiveAndEnabled || !unit.IsAlive || unit.Retreating)
        {
            return;
        }

        ResetPointer();
        _hasZoomAnchor = false;
        _followUnit = unit;
        _followVersion = unit.SpawnVersion;
        _followVelocity = Vector3.zero;
        _zoomVelocity = 0f;

        if (_camera.orthographic)
        {
            _hasCloseFocus = true;
            _closeFocus = _groundFocus + Vector3.up * _closeFocusHeight;
            _closeYaw = _baseRotation.eulerAngles.y;
        }
    }

    private void StopFollowing()
    {
        if (ReferenceEquals(_followUnit, null))
        {
            return;
        }

        _followUnit = null;
        _targetZoom = _zoom;
        _zoomVelocity = 0f;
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

    private void ClampToMap(Plane ground)
    {
        if (!_limitToMap)
        {
            return;
        }

        if (!_camera.orthographic)
        {
            // Measure at the focus depth so the distant horizon cannot lock the camera in place.
            float halfHeight = _baseDistance * _zoom * Mathf.Tan(_camera.fieldOfView * Mathf.Deg2Rad * 0.5f);
            float halfWidth = halfHeight * _camera.aspect;
            float inset = Mathf.Min(_mapBounds.width * 0.5f, halfWidth * _horizontalInsetRatio);
            float focusX = Mathf.Clamp(_groundFocus.x, _mapBounds.xMin + inset, _mapBounds.xMax - inset);
            float northInset = Mathf.Min(_mapBounds.height * 0.5f, halfHeight * Mathf.Clamp01(_verticalInsetRatios.x));
            float southInset = Mathf.Min(_mapBounds.height * 0.5f, halfHeight * Mathf.Clamp01(_verticalInsetRatios.y));
            float focusZ = Mathf.Clamp(_groundFocus.z, _mapBounds.yMin + northInset, _mapBounds.yMax - southInset);
            MoveOnGround(new Vector3(focusX - _groundFocus.x, 0f, focusZ - _groundFocus.z));
            return;
        }

        float close = CloseViewWeight();
        Vector3 focus = Vector3.Lerp(_groundFocus, _closeFocus, close);
        Rect cameraSpan = GroundSpan(transform.position, focus);
        Rect footprint = GetOrthographicFootprint(ground);

        if (close > 0f)
        {
            footprint = Rect.MinMaxRect(Mathf.Lerp(footprint.xMin, cameraSpan.xMin, close),
                Mathf.Lerp(footprint.yMin, cameraSpan.yMin, close),
                Mathf.Lerp(footprint.xMax, cameraSpan.xMax, close),
                Mathf.Lerp(footprint.yMax, cameraSpan.yMax, close));
        }

        float x = ClampOffset(_mapBounds.xMin - footprint.xMin, _mapBounds.xMax - footprint.xMax,
            _initialGroundFocus.x - focus.x, close);
        float z = ClampOffset(_mapBounds.yMin - footprint.yMin, _mapBounds.yMax - footprint.yMax,
            _initialGroundFocus.z - focus.z, close);
        // Allow the authored camera to begin outside the map and ease that allowance out on zoom-in.
        float overview = Mathf.InverseLerp(CloseViewStart, 1f, _zoom);
        float minX = Mathf.Lerp(_mapBounds.xMin, Mathf.Min(_mapBounds.xMin, _initialCameraSpan.xMin), overview) - cameraSpan.xMin;
        float maxX = Mathf.Lerp(_mapBounds.xMax, Mathf.Max(_mapBounds.xMax, _initialCameraSpan.xMax), overview) - cameraSpan.xMax;
        float minZ = Mathf.Lerp(_mapBounds.yMin, Mathf.Min(_mapBounds.yMin, _initialCameraSpan.yMin), overview) - cameraSpan.yMin;
        float maxZ = Mathf.Lerp(_mapBounds.yMax, Mathf.Max(_mapBounds.yMax, _initialCameraSpan.yMax), overview) - cameraSpan.yMax;
        x = Mathf.Clamp(x, Mathf.Min(minX, maxX), Mathf.Max(minX, maxX));
        z = Mathf.Clamp(z, Mathf.Min(minZ, maxZ), Mathf.Max(minZ, maxZ));
        MoveOnGround(new Vector3(x, 0f, z));
    }

    private static float ClampOffset(float fromMin, float fromMax, float initialFocusOffset, float close)
    {
        float min = Mathf.Min(fromMin, fromMax);
        float max = Mathf.Max(fromMin, fromMax);
        // Keep the authored overview usable even if a shallow corner projects beyond the map.
        min = Mathf.Lerp(Mathf.Min(min, initialFocusOffset), min, close);
        max = Mathf.Lerp(Mathf.Max(max, initialFocusOffset), max, close);
        return Mathf.Clamp(0f, min, max);
    }

    private Rect GetOrthographicFootprint(Plane ground)
    {
        Vector3 forward = _baseRotation * Vector3.forward;
        Vector3 cameraPosition = _groundFocus - forward * (_baseDistance * _zoom);
        float extent = _baseOrthographicSize * _zoom;
        Vector3 right = (_baseRotation * Vector3.right) * (extent * _camera.aspect);
        Vector3 up = (_baseRotation * Vector3.up) * extent;
        Rect footprint = GroundSpan(cameraPosition, _groundFocus);

        for (int corner = 0; corner < 4; corner++)
        {
            Vector3 cornerOffset = ((corner & 1) == 0 ? -right : right) + (corner < 2 ? -up : up);
            Ray ray = new Ray(cameraPosition + cornerOffset, forward);

            if (GroundPoint(ray, ground, out Vector3 point))
            {
                footprint = Rect.MinMaxRect(Mathf.Min(footprint.xMin, point.x), Mathf.Min(footprint.yMin, point.z),
                    Mathf.Max(footprint.xMax, point.x), Mathf.Max(footprint.yMax, point.z));
            }
        }

        return footprint;
    }

    private static Rect GroundSpan(Vector3 a, Vector3 b) => Rect.MinMaxRect(
        Mathf.Min(a.x, b.x), Mathf.Min(a.z, b.z), Mathf.Max(a.x, b.x), Mathf.Max(a.z, b.z));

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
