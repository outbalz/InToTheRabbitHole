using UnityEngine;
using UnityEngine.Playables;

[DefaultExecutionOrder(20)]
[DisallowMultipleComponent]
[RequireComponent(typeof(CUnitMovementCotroller))]
public class CUnitAnimationController : MonoBehaviour
{
    private const float FullRateDistance = 12f;
    private const float MediumRateDistance = 24f;
    private const float MediumPoseInterval = 1f / 20f;
    private const float DistantPoseInterval = 1f / 10f;
    private const float CombatBlendDuration = 0.06f;

    private static readonly int SpeedParameter = Animator.StringToHash("Speed");
    private static readonly int IdleState = Animator.StringToHash("Base Layer.Idle");
    private static readonly int[] DeathStates =
    {
        Animator.StringToHash("Base Layer.Death01"),
        Animator.StringToHash("Base Layer.Death02"),
        Animator.StringToHash("Base Layer.Death03")
    };
    private static readonly int WeaponHoldState = Animator.StringToHash("Weapon.Hold");
    private static readonly int WeaponAimState = Animator.StringToHash("Weapon.Aim");
    private static readonly int WeaponAttackState = Animator.StringToHash("Weapon.Attack");
    private static readonly int WeaponReloadState = Animator.StringToHash("Weapon.Reload");
    private static readonly int ReloadProgressParameter = Animator.StringToHash("ReloadProgress");
    private static int _cameraFrame = -1;
    private static bool _hasCamera;
    private static Vector3 _cameraPosition;

    [SerializeField] private Animator _animator;
    [SerializeField] private bool _useDistanceBasedPoseRate = true;

    private CUnitMovementCotroller _movement;
    private CUnitManager _unit;
    private RuntimeAnimatorController _validatedController;
    private bool _hasSpeedParameter;
    private bool _hasReloadProgressParameter;
    private int _weaponLayer = -1;
    private EUnitCombatState _requestedWeaponState;
    private bool _aimSuppressed;
    private float _lastSpeed;
    private PlayableGraph _pacedGraph;
    private double _lastPoseTime;
    private double _nextPoseTime;
    private float _poseInterval;
    private double _fullRateUntil;
    private int _poseFrame = -1;
    private float _posePhase;
    private float _originalAnimatorSpeed;
    private bool _poseScheduled;
    private bool _wasEnabledBeforeDeath;
    private int _mutedWeaponLayer = -1;
    private float _weaponWeightBeforeDeath;

    private void Awake()
    {
        _movement = GetComponent<CUnitMovementCotroller>();
        _unit = GetComponent<CUnitManager>();
        _posePhase = (((uint)GetInstanceID() * 2654435761u) % 997u) / 997f;

        if (_animator == null)
        {
            _animator = GetComponentInChildren<Animator>(true);
        }

    }

    private void OnEnable() => ResetLocomotion();

    private void OnDisable() => RestoreAutomaticAnimation(false);

    internal bool ShouldUpdateGrip(Animator animator) =>
        animator != _animator || !_pacedGraph.IsValid() || _poseFrame == Time.frameCount;

    internal void ResetLocomotion()
    {
        RestoreAutomaticAnimation(false);
        _requestedWeaponState = EUnitCombatState.Hold;
        _aimSuppressed = false;
        _fullRateUntil = 0d;
        _lastSpeed = 0f;

        if (_animator == null || !_animator.isActiveAndEnabled || !_animator.isInitialized)
        {
            return;
        }

        RefreshAnimatorParameters();

        if (_mutedWeaponLayer >= 0)
        {
            _animator.SetLayerWeight(_mutedWeaponLayer, _weaponWeightBeforeDeath);
            _mutedWeaponLayer = -1;
        }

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

    internal int PlayDeath()
    {
        _wasEnabledBeforeDeath = enabled;
        enabled = false;

        if (_animator == null || !_animator.isActiveAndEnabled || !_animator.isInitialized)
        {
            return 0;
        }

        int state = DeathStates[Random.Range(0, DeathStates.Length)];

        if (!_animator.HasState(0, state))
        {
            return 0;
        }

        RefreshAnimatorParameters();

        if (_weaponLayer >= 0)
        {
            _mutedWeaponLayer = _weaponLayer;
            _weaponWeightBeforeDeath = _animator.GetLayerWeight(_weaponLayer);
            _animator.SetLayerWeight(_weaponLayer, 0f);
        }

        _animator.Play(state, 0, 0f);
        return state;
    }

    internal void RestoreAfterDeath() => enabled = _wasEnabledBeforeDeath;

    internal bool IsDeathAnimationPlaying(int state)
    {
        AnimatorStateInfo info = _animator.GetCurrentAnimatorStateInfo(0);
        return info.fullPathHash == state && info.normalizedTime < 1f;
    }

    internal void PlayWeaponState(EUnitCombatState state, bool immediate = false)
    {
        _requestedWeaponState = state;
        _aimSuppressed = state == EUnitCombatState.Aim && IsMovingForPose;

        if (_animator == null || !_animator.isActiveAndEnabled || !_animator.isInitialized)
        {
            return;
        }

        RefreshAnimatorParameters();
        EUnitCombatState pose = _aimSuppressed ? EUnitCombatState.Hold : state;
        int stateHash = pose switch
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

        RestoreAutomaticAnimation(true);
        _fullRateUntil = Time.timeAsDouble + CombatBlendDuration;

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
            _animator.CrossFadeInFixedTime(stateHash, CombatBlendDuration, _weaponLayer, 0f);
        }

    }

    private bool IsMovingForPose => _movement != null && (_movement.IsMoving || _movement.PlanarSpeed > 0f);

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
            RestoreAutomaticAnimation(false);
            return;
        }

        RefreshAnimatorParameters();
        float speed = _movement.PlanarSpeed;

        if (_hasSpeedParameter && !Mathf.Approximately(speed, _lastSpeed))
        {
            _animator.SetFloat(SpeedParameter, speed);
            _lastSpeed = speed;
        }

        if (_requestedWeaponState == EUnitCombatState.Aim && _aimSuppressed != IsMovingForPose)
        {
            PlayWeaponState(EUnitCombatState.Aim);
        }

        UpdatePoseRate();
    }

    private void UpdatePoseRate()
    {
        float interval = GetPoseInterval();

        if (interval == 0f)
        {
            RestoreAutomaticAnimation(true);
            return;
        }

        double now = Time.timeAsDouble;

        if (!_pacedGraph.IsValid())
        {
            PlayableGraph graph = _animator.playableGraph;

            if (!graph.IsValid() || !graph.IsPlaying() || graph.GetTimeUpdateMode() != DirectorUpdateMode.GameTime)
            {
                return;
            }

            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            _pacedGraph = graph;
            _lastPoseTime = now - Time.deltaTime;
            _nextPoseTime = now + interval * _posePhase;
            _poseInterval = interval;
        }

        if (_poseScheduled)
        {
            RestoreAnimatorSpeed();
            _pacedGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        }

        if (interval != _poseInterval)
        {
            _poseInterval = interval;
            _nextPoseTime = _lastPoseTime + interval;
        }

        float elapsed = (float)(now - _lastPoseTime);

        if (now + 0.0001d >= _nextPoseTime && elapsed > 0f && Time.deltaTime > 0f)
        {
            _lastPoseTime = now;
            _nextPoseTime += interval;

            if (_nextPoseTime <= now)
            {
                // Spread pose updates again if a long frame made several units miss a tick together.
                _nextPoseTime = now + interval * (0.5f + _posePhase);
            }

            // Let Unity batch the due Animators in its normal animation phase.
            _originalAnimatorSpeed = _animator.speed;
            _animator.speed = _originalAnimatorSpeed * (elapsed / Time.deltaTime);
            _pacedGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            _pacedGraph.Play();
            _poseScheduled = true;
            _poseFrame = Time.frameCount;
        }
    }

    private float GetPoseInterval()
    {
        if (!_useDistanceBasedPoseRate || _unit == null || _unit.Role == EUnitNavigationRole.Leader || _validatedController == null ||
            _animator.applyRootMotion || _animator.updateMode != AnimatorUpdateMode.Normal ||
            (_unit.Combat != null && _unit.Combat.State != EUnitCombatState.Hold) ||
            Time.timeAsDouble < _fullRateUntil)
        {
            return 0f;
        }

        if (_cameraFrame != Time.frameCount)
        {
            _cameraFrame = Time.frameCount;
            Camera camera = Camera.main;
            _hasCamera = camera != null;

            if (_hasCamera)
            {
                _cameraPosition = camera.transform.position;
            }
        }

        float distanceSquared = (_cameraPosition - transform.position).sqrMagnitude;

        if (!_hasCamera || distanceSquared <= FullRateDistance * FullRateDistance)
        {
            return 0f;
        }

        return distanceSquared <= MediumRateDistance * MediumRateDistance ? MediumPoseInterval : DistantPoseInterval;
    }

    private void RestoreAutomaticAnimation(bool catchUp)
    {
        RestoreAnimatorSpeed();

        if (!_pacedGraph.IsValid())
        {
            return;
        }

        // The automatic Animator update will also process this frame's delta.
        float pending = (float)(Time.timeAsDouble - _lastPoseTime) - Time.deltaTime;

        if (catchUp && pending > 0.0001f)
        {
            _pacedGraph.Evaluate(pending);
        }

        _pacedGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        _pacedGraph.Play();
        _pacedGraph = default;
    }

    private void RestoreAnimatorSpeed()
    {
        if (!_poseScheduled)
        {
            return;
        }

        if (_animator != null)
        {
            _animator.speed = _originalAnimatorSpeed;
        }

        _poseScheduled = false;
    }

    private void RefreshAnimatorParameters()
    {
        RuntimeAnimatorController controller = _animator.runtimeAnimatorController;

        if (controller == _validatedController)
        {
            return;
        }

        RestoreAutomaticAnimation(false);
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
