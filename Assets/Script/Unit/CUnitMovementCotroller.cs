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
    #endregion

    public void Update()
    {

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
        Vector3 moveDirection = (_targetPos - transform.position).normalized;
        float moveVector = _moveSpeed * Time.deltaTime;
        float distanceToTarget = (transform.position - _targetPos).sqrMagnitude;

        float angle = Mathf.Atan2(moveDirection.x, moveDirection.z) * Mathf.Rad2Deg;
        Quaternion quaternion = Quaternion.AngleAxis(angle, Vector3.up);

        if (moveVector * moveVector >= distanceToTarget)
        {
            transform.position = _targetPos;
            _isMoving = false;
            OnPositionChanged?.Invoke();
            OnReachTargetPos?.Invoke();
        }

        else
        {
            transform.position += moveDirection * moveVector;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, quaternion, _rotationSpeed * Time.deltaTime);
            OnPositionChanged?.Invoke();
        }

    }

    public void MoveTo(Vector3 targetPos)
    {
        _targetPos = targetPos;
        _isMoving = true;
    }

    internal void InitializeSpawn(float moveSpeed, float rotationSpeed)
    {
        StopMoving();
        _targetPos = transform.position;
        _moveSpeed = Mathf.Max(0.01f, moveSpeed);
        _rotationSpeed = Mathf.Max(0f, rotationSpeed);
    }

    public void StopMoving() => _isMoving = false;
}
