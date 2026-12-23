using UnityEngine;

public class CUnitMovementCotroller : MonoBehaviour
{
    #region inspector
    [SerializeField] private float _moveSpeed = 5f;
    [SerializeField] private float _rotationSpeed = 90f;
    [SerializeField] private Vector3 _targetPos = Vector3.zero;
    #endregion

    #region private var
    private bool _isMoving = false;
    #endregion

    #region property
    public System.Action OnReachTargetPos;
    internal event System.Action OnPositionChanged;
    internal float MarchMultiplier { get; set; } = 1f;
    public float PlanarSpeed { get; private set; }
    internal bool IsMoving => _isMoving;
    #endregion

    public void Update()
    {
        PlanarSpeed = 0f;

        if (_isMoving)
        {
            MoveToTarget();
        }

    }

    private void OnDestroy()
    {
        OnReachTargetPos = null;
        OnPositionChanged = null;
    }

    private void MoveToTarget()
    {
        Vector3 start = transform.position;
        Vector3 moveDirection = (_targetPos - start).normalized;
        float deltaTime = Time.deltaTime;
        float moveVector = _moveSpeed * MarchMultiplier * deltaTime;
        float distanceToTarget = (start - _targetPos).sqrMagnitude;
        bool arrived = moveVector * moveVector >= distanceToTarget;

        float angle = Mathf.Atan2(moveDirection.x, moveDirection.z) * Mathf.Rad2Deg;
        Quaternion quaternion = Quaternion.AngleAxis(angle, Vector3.up);

        if (arrived)
        {
            transform.position = _targetPos;
            _isMoving = false;
        }

        else
        {
            transform.position += moveDirection * moveVector;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, quaternion, _rotationSpeed * deltaTime);
        }

        Vector3 displacement = transform.position - start;
        PlanarSpeed = deltaTime > 0f ? new Vector2(displacement.x, displacement.z).magnitude / deltaTime : 0f;
        OnPositionChanged?.Invoke();

        if (arrived)
        {
            OnReachTargetPos?.Invoke();
        }

    }

    public void MoveTo(Vector3 targetPos)
    {
        _targetPos = targetPos;
        _isMoving = true;
    }

    internal bool FaceTowards(Vector3 position)
    {
        Vector3 direction = position - transform.position;
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.0001f || _rotationSpeed <= 0f)
        {
            return true;
        }

        Quaternion facing = Quaternion.LookRotation(direction);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, facing, _rotationSpeed * Time.deltaTime);
        return Quaternion.Angle(transform.rotation, facing) <= 3f;
    }

    internal void SetMoveSpeed(float speed) => _moveSpeed = speed;

    internal void InitializeSpawn(float moveSpeed, float rotationSpeed)
    {
        StopMoving();
        MarchMultiplier = 1f;
        _targetPos = transform.position;
        _moveSpeed = Mathf.Max(0.01f, moveSpeed);
        _rotationSpeed = Mathf.Max(0f, rotationSpeed);
    }

    private void OnDisable() => StopMoving();

    public void StopMoving()
    {
        _isMoving = false;
        PlanarSpeed = 0f;
    }
}
