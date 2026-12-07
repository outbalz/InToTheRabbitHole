using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public class CRTSCameraController : MonoBehaviour
{
    [SerializeField, Min(0f)] private float _edgePanSpeed = 10f;
    [SerializeField, Range(0f, 0.25f)] private float _edgeBand = 0.04f;

    private Camera _camera;
    private InputAction _mousePosition;
    private InputAction _wheelClick;
    private Plane _dragPlane;
    private Vector3 _dragAnchor;
    private bool _dragging;

    private void Awake()
    {
        _camera = Camera.main;

        if(_camera == null)
        {
            _camera = GetComponent<Camera>();
        }

        if(_camera == null)
        {
            Debug.LogError("No main camera found. Assign a camera with the 'MainCamera' tag.", this);
            enabled = false;
            return;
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

        if (_wheelClick != null && _wheelClick.enabled && _wheelClick.IsPressed())
        {

            if (_wheelClick.WasPressedThisFrame())
            {
                CGrid<bool> grid = CPathableGridHandler.HasInstance ? CPathableGridHandler.Grid : null;
                _dragPlane = new Plane(Vector3.up, grid?.OriginPosition ?? Vector3.zero);
                _dragging = TryGetGroundPoint(pointer, out _dragAnchor);
            }

            if (_dragging && TryGetGroundPoint(pointer, out Vector3 current))
            {
                Vector3 offset = _dragAnchor - current;
                offset.y = 0f;
                transform.position += offset;
            }

            return;
        }

        _dragging = false;

        if (_edgeBand > 0f)
        {
            PanAtEdge(pointer, viewport);
        }

    }

    private void PanAtEdge(Vector2 pointer, Rect viewport)
    {
        float x = (pointer.x - viewport.xMin) / viewport.width;
        float y = (pointer.y - viewport.yMin) / viewport.height;
        Vector2 direction = new Vector2(EdgeAmount(x), EdgeAmount(y));
        direction = Vector2.ClampMagnitude(direction, 1f);

        Vector3 right = Vector3.ProjectOnPlane(transform.right, Vector3.up).normalized;
        Vector3 forward = Vector3.Cross(right, Vector3.up);
        transform.position += (right * direction.x + forward * direction.y) * (_edgePanSpeed * Time.deltaTime);
    }

    private float EdgeAmount(float coordinate)
    {
        float nearEdge = Mathf.Clamp01(1f - coordinate / _edgeBand);
        float farEdge = Mathf.Clamp01(1f - (1f - coordinate) / _edgeBand);
        return farEdge - nearEdge;
    }

    private bool TryGetGroundPoint(Vector2 pointer, out Vector3 point)
    {
        Ray ray = _camera.ScreenPointToRay(pointer);
        bool hit = _dragPlane.Raycast(ray, out float distance);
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
