using UnityEngine;

public class CUnitMovementCotroller : MonoBehaviour
{
    [SerializeField] private float _moveSpeed = 5f;
    [SerializeField] private float _rotationSpeed = 90f;
    [SerializeField] private Vector3 _targetPos = Vector3.zero;

    private bool _isMoving = false;

    public event System.Action OnReachTargetPos;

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
    }

    private void MoveToTarget()
    {
        Vector3 moveDirection = (_targetPos - transform.position).normalized;
        float moveVector = _moveSpeed * Time.deltaTime;
        float distanceToTarget = (transform.position - _targetPos).sqrMagnitude;

        float angle = Vector3.Angle(transform.forward, moveDirection);
        Quaternion quaternion = Quaternion.AngleAxis(angle, Vector3.up);

        if (moveVector * moveVector >= distanceToTarget)
        {
            transform.position = _targetPos;
            _isMoving = false;
            OnReachTargetPos?.Invoke();
        }

        else
        {
            transform.position += moveDirection * moveVector;
            transform.rotation = Quaternion.Slerp(transform.rotation, quaternion, Time.deltaTime * _rotationSpeed);
        }
    }
}