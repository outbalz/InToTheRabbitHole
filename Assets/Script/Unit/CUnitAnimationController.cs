using UnityEngine;

[DefaultExecutionOrder(20)]
[DisallowMultipleComponent]
[RequireComponent(typeof(CUnitMovementCotroller))]
public class CUnitAnimationController : MonoBehaviour
{
    private static readonly int SpeedParameter = Animator.StringToHash("Speed");
    private static readonly int IdleState = Animator.StringToHash("Base Layer.Idle");

    [SerializeField] private Animator _animator;

    private CUnitMovementCotroller _movement;
    private RuntimeAnimatorController _validatedController;
    private bool _hasSpeedParameter;
    private float _lastSpeed;

    private void Awake()
    {
        _movement = GetComponent<CUnitMovementCotroller>();

        if (_animator == null)
        {
            _animator = GetComponentInChildren<Animator>(true);
        }

    }

    private void OnEnable() => ResetLocomotion();

    internal void ResetLocomotion()
    {
        _lastSpeed = 0f;

        if (_animator == null || !_animator.isActiveAndEnabled || !_animator.isInitialized)
        {
            return;
        }

        RefreshAnimatorParameters();

        if (_hasSpeedParameter)
        {
            _animator.SetFloat(SpeedParameter, 0f);
        }

        if (_animator.HasState(0, IdleState))
        {
            _animator.Play(IdleState, 0, 0f);
        }

    }

    private void Update()
    {

        if (_animator == null || !_animator.isActiveAndEnabled || !_animator.isInitialized)
        {
            return;
        }

        RefreshAnimatorParameters();
        float speed = _movement.PlanarSpeed;

        if (_hasSpeedParameter && !Mathf.Approximately(speed, _lastSpeed))
        {
            _animator.SetFloat(SpeedParameter, speed);
            _lastSpeed = speed;
        }

    }

    private void RefreshAnimatorParameters()
    {
        RuntimeAnimatorController controller = _animator.runtimeAnimatorController;

        if (controller == _validatedController)
        {
            return;
        }

        _validatedController = controller;
        _hasSpeedParameter = false;
        _lastSpeed = float.NaN;

        if (controller == null)
        {
            return;
        }

        foreach (AnimatorControllerParameter parameter in _animator.parameters)
        {

            if (parameter.nameHash == SpeedParameter && parameter.type == AnimatorControllerParameterType.Float)
            {
                _hasSpeedParameter = true;
                break;
            }

        }

    }
}
