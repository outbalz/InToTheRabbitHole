using UnityEngine;

[DefaultExecutionOrder(20)]
[DisallowMultipleComponent]
[RequireComponent(typeof(CUnitMovementCotroller))]
public class CUnitAnimationController : MonoBehaviour
{
    private static readonly int SpeedParameter = Animator.StringToHash("Speed");
    private static readonly int IdleState = Animator.StringToHash("Base Layer.Idle");
    private static readonly int WeaponHoldState = Animator.StringToHash("Weapon.Hold");
    private static readonly int WeaponAimState = Animator.StringToHash("Weapon.Aim");
    private static readonly int WeaponAttackState = Animator.StringToHash("Weapon.Attack");
    private static readonly int WeaponReloadState = Animator.StringToHash("Weapon.Reload");
    private static readonly int ReloadProgressParameter = Animator.StringToHash("ReloadProgress");

    [SerializeField] private Animator _animator;

    private CUnitMovementCotroller _movement;
    private RuntimeAnimatorController _validatedController;
    private bool _hasSpeedParameter;
    private bool _hasReloadProgressParameter;
    private int _weaponLayer = -1;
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

        if (_weaponLayer >= 0 && _animator.HasState(_weaponLayer, WeaponHoldState))
        {
            _animator.Play(WeaponHoldState, _weaponLayer, 0f);
        }

    }

    internal void PlayWeaponState(EUnitCombatState state, bool immediate = false)
    {

        if (_animator == null || !_animator.isActiveAndEnabled || !_animator.isInitialized)
        {
            return;
        }

        RefreshAnimatorParameters();
        int stateHash = state switch
        {
            EUnitCombatState.Aim => WeaponAimState,
            EUnitCombatState.Attack => WeaponAttackState,
            EUnitCombatState.Reload => WeaponReloadState,
            _ => WeaponHoldState
        };

        if (_weaponLayer < 0 || !_animator.HasState(_weaponLayer, stateHash))
        {
            return;
        }

        if (immediate)
        {
            _animator.Play(stateHash, _weaponLayer, 0f);
            return;
        }

        AnimatorStateInfo stateInfo = _animator.IsInTransition(_weaponLayer)
            ? _animator.GetNextAnimatorStateInfo(_weaponLayer)
            : _animator.GetCurrentAnimatorStateInfo(_weaponLayer);

        if (stateInfo.fullPathHash != stateHash)
        {
            _animator.CrossFadeInFixedTime(stateHash, 0.06f, _weaponLayer, 0f);
        }

    }

    internal bool IsAttackAnimationPlaying()
    {

        if (!CanReadWeaponLayer())
        {
            return false;
        }

        if (_animator.IsInTransition(_weaponLayer))
        {
            return _animator.GetNextAnimatorStateInfo(_weaponLayer).fullPathHash == WeaponAttackState;
        }

        AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(_weaponLayer);
        return state.fullPathHash == WeaponAttackState && state.normalizedTime < 1f;
    }

    internal bool IsAimTransitionFinished()
    {
        return !CanReadWeaponLayer() || !_animator.HasState(_weaponLayer, WeaponAimState) ||
            (!_animator.IsInTransition(_weaponLayer) &&
             _animator.GetCurrentAnimatorStateInfo(_weaponLayer).fullPathHash == WeaponAimState);
    }

    private bool CanReadWeaponLayer()
    {

        if (_animator == null || !_animator.isActiveAndEnabled || !_animator.isInitialized)
        {
            return false;
        }

        RefreshAnimatorParameters();
        return _weaponLayer >= 0;
    }

    internal void SetReloadProgress(float progress)
    {

        if (_animator == null || !_animator.isActiveAndEnabled || !_animator.isInitialized)
        {
            return;
        }

        RefreshAnimatorParameters();

        if (_hasReloadProgressParameter)
        {
            _animator.SetFloat(ReloadProgressParameter, Mathf.Clamp01(progress));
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
        _hasReloadProgressParameter = false;
        _weaponLayer = -1;
        _lastSpeed = float.NaN;

        if (controller == null)
        {
            return;
        }

        _weaponLayer = _animator.GetLayerIndex("Weapon");

        foreach (AnimatorControllerParameter parameter in _animator.parameters)
        {

            if (parameter.nameHash == SpeedParameter && parameter.type == AnimatorControllerParameterType.Float)
            {
                _hasSpeedParameter = true;
            }

            if (parameter.nameHash == ReloadProgressParameter && parameter.type == AnimatorControllerParameterType.Float)
            {
                _hasReloadProgressParameter = true;
            }

        }

    }
}
