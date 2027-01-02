using UnityEngine;
using UnityEngine.Playables;

[DefaultExecutionOrder(20)]
[DisallowMultipleComponent]
[RequireComponent(typeof(CUnitMovementCotroller))]
public class CUnitAnimationController : MonoBehaviour
{
#if UNITY_EDITOR
    internal float FilmInterval => _pacedGraph.IsValid() ? _poseInterval : 0f;
#endif
    private const float FullRateDistance = 12f;
    private const float FullRateScreenHeight = 0.025f;
    private const float MediumRateScreenHeight = 0.019f;
    private const float LowRateScreenHeight = 0.012f;
    private const float MediumPoseInterval = 1f / 24f;
    private const float LowPoseInterval = 1f / 15f;
    private const float DistantPoseInterval = 1f / 10f;
    private const float OffscreenPoseInterval = 1f / 8f;
    private const float CombatPoseInterval = 1f / 20f;
    private const float AttackEndGuard = 0.1f;
    private const float CombatBlendDuration = 0.06f;
    private const float MovingWeaponWeight = 0.65f;
    private const float MovingArmsOverlayWeight = 0.55f;
    private const float WeaponWeightBlendDuration = 0.12f;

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
    private static bool _perspectiveCamera;
    private static Vector3 _cameraPosition;
    private static Vector3 _cameraForward;
    private static float _verticalProjectionScale;
    private static readonly Plane[] CameraPlanes = new Plane[6];

    [SerializeField] private Animator _animator;
    [SerializeField] private bool _useDistanceBasedPoseRate = true;

    private CUnitMovementCotroller _movement;
    private CUnitManager _unit;
    private RuntimeAnimatorController _validatedController;
    private bool _hasSpeedParameter;
    private bool _hasReloadProgressParameter;
    [SerializeField] private bool _unarmed;
    private int _weaponLayer = -1;
    private int _weaponArmsLayer = -1;
    private float _defaultWeaponWeight;
    private EUnitCombatState _requestedWeaponState;
    private bool _aimSuppressed;
    private float _lastSpeed;
    private PlayableGraph _pacedGraph;
    private double _lastPoseTime;
    private double _nextPoseTime;
    private float _poseInterval;
    private double _fullRateUntil;
    private int _heldPoseFrame = -1;
    private float _posePhase;
    private float _originalAnimatorSpeed;
    private bool _poseScheduled;
    private bool _wasEnabledBeforeDeath;
    private float _poseBoundsRadius;

    private void Awake()
    {
        _movement = GetComponent<CUnitMovementCotroller>();
        _unit = GetComponent<CUnitManager>();
        _posePhase = (((uint)GetInstanceID() * 2654435761u) % 997u) / 997f;
        CapsuleCollider capsule = GetComponent<CapsuleCollider>();
        _poseBoundsRadius = capsule != null
            ? 0.5f * Mathf.Max(capsule.height, capsule.radius * 2f) * Mathf.Abs(transform.lossyScale.y)
            : 0.5f;

        if (_animator == null)
        {
            _animator = GetComponentInChildren<Animator>(true);
        }

    }

    private void OnEnable() => ResetLocomotion();

    private Transform _recoilBone;
    private Vector3 _recoilOffset, _appliedOffset;
    private float _recoilUntil;
    internal float RecoilRemaining => Mathf.Max(0, _recoilUntil - Time.time);

    internal void Recoil(Vector3 offset)
    {
        _recoilOffset = offset;
        _recoilUntil = Time.time + .16f;
    }

    private void RestoreRecoil()
    {
        if (_appliedOffset != Vector3.zero && _recoilBone != null)
        {
            _recoilBone.localPosition -= _appliedOffset;
            _appliedOffset = Vector3.zero;
        }
    }

    private void LateUpdate()
    {
        if (_recoilUntil <= Time.time || _animator == null || !_animator.isHuman || !_animator.isInitialized)
        {
            return;
        }

        _recoilBone = _animator.GetBoneTransform(HumanBodyBones.Hips);

        if (_recoilBone != null)
        {
            float t = Mathf.Clamp01(1 - RecoilRemaining / .16f);
            float amount = t < .3f ? t / .3f : (1 - t) / .7f;
            _appliedOffset = _recoilBone.parent.InverseTransformVector(_recoilOffset * amount);
            _recoilBone.localPosition += _appliedOffset;
        }
    }

    private void OnDisable()
    {
        RestoreRecoil();
        _recoilUntil = 0;
        RestoreAutomaticAnimation(false);
    }

    internal bool ShouldUpdateGrip(Animator animator) =>
        _heldPoseFrame != Time.frameCount || animator != _animator;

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

        if (_weaponLayer >= 0)
        {
            _animator.SetLayerWeight(_weaponLayer, _defaultWeaponWeight);
        }

        if (_weaponArmsLayer >= 0)
        {
            _animator.SetLayerWeight(_weaponArmsLayer, 0f);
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
            _animator.SetLayerWeight(_weaponLayer, 0f);
        }

        if (_weaponArmsLayer >= 0)
        {
            _animator.SetLayerWeight(_weaponArmsLayer, 0f);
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
        RestoreRecoil();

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

        UpdateWeaponLayerWeight();
        UpdatePoseRate();
    }

    private void UpdateWeaponLayerWeight()
    {
        if (_weaponLayer < 0)
        {
            return;
        }

        bool carryingWhileMoving = IsMovingForPose &&
            (_requestedWeaponState == EUnitCombatState.Hold || _requestedWeaponState == EUnitCombatState.Pursue || _aimSuppressed);
        // Finish restoring both arm layers by the end of the aim transition.
        bool aiming = !_aimSuppressed && (_requestedWeaponState == EUnitCombatState.Aim ||
            _requestedWeaponState == EUnitCombatState.Attack);
        float blendStep = Time.deltaTime / (aiming ? CombatBlendDuration : WeaponWeightBlendDuration);
        float weaponTarget = _defaultWeaponWeight * (carryingWhileMoving ? MovingWeaponWeight : 1f);
        BlendLayerWeight(_weaponLayer, weaponTarget, blendStep * _defaultWeaponWeight * (1f - MovingWeaponWeight));

        if (_weaponArmsLayer >= 0)
        {
            // The synchronized layer reinforces the same weapon pose on the arms only.
            float armsWeight = MovingArmsOverlayWeight * _defaultWeaponWeight;
            BlendLayerWeight(_weaponArmsLayer, carryingWhileMoving ? armsWeight : 0f, blendStep * armsWeight);
        }
    }

    private void BlendLayerWeight(int layer, float target, float step)
    {
        float weight = _animator.GetLayerWeight(layer);

        if (weight != target)
        {
            _animator.SetLayerWeight(layer, Mathf.MoveTowards(weight, target, step));
        }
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

        bool alreadyPlaying = _poseScheduled;
        RestoreAnimatorSpeed();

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

            if (!alreadyPlaying)
            {
                _pacedGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
                _pacedGraph.Play();
            }

            _poseScheduled = true;
        }
        else
        {
            // Keep the corrected arm and the weapon anchor together until the next pose.
            _heldPoseFrame = Time.frameCount;

            if (alreadyPlaying)
            {
                _pacedGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            }
        }
    }

    private float GetPoseInterval()
    {
        if (!_useDistanceBasedPoseRate || _unit == null || _unit.Role == EUnitNavigationRole.Leader || _validatedController == null ||
            _animator.applyRootMotion || _animator.updateMode != AnimatorUpdateMode.Normal ||
            Time.timeAsDouble < _fullRateUntil)
        {
            return 0f;
        }

        if (NeedsContinuousCombatPose())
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
                _cameraForward = camera.transform.forward;
                _verticalProjectionScale = Mathf.Abs(camera.projectionMatrix.m11);
                _perspectiveCamera = !camera.orthographic;
                GeometryUtility.CalculateFrustumPlanes(camera, CameraPlanes);
            }
        }

        if (!_hasCamera)
        {
            return 0f;
        }

        Vector3 center = transform.position + Vector3.up * _poseBoundsRadius;

        Vector3 relativePosition = center - _cameraPosition;

        if (relativePosition.sqrMagnitude <= FullRateDistance * FullRateDistance)
        {
            return 0f;
        }

        foreach (Plane plane in CameraPlanes)
        {
            if (plane.GetDistanceToPoint(center) < -_poseBoundsRadius)
            {
                return OffscreenPoseInterval;
            }
        }

        // Project the unit's diameter at the near side of its bounds to estimate its screen height.
        float projectedHeight = _poseBoundsRadius * _verticalProjectionScale;

        if (_perspectiveCamera)
        {
            float depth = Vector3.Dot(relativePosition, _cameraForward) - _poseBoundsRadius;
            projectedHeight /= Mathf.Max(0.01f, depth);
        }

        if (projectedHeight >= FullRateScreenHeight)
        {
            return 0f;
        }

        if (projectedHeight >= MediumRateScreenHeight)
        {
            return MediumPoseInterval;
        }

        if (_requestedWeaponState == EUnitCombatState.Attack || _requestedWeaponState == EUnitCombatState.Aim)
        {
            return CombatPoseInterval;
        }

        return projectedHeight >= LowRateScreenHeight ? LowPoseInterval : DistantPoseInterval;
    }

    private bool NeedsContinuousCombatPose()
    {

        if (_weaponLayer < 0 || (_requestedWeaponState != EUnitCombatState.Aim &&
            _requestedWeaponState != EUnitCombatState.Attack))
        {
            return false;
        }

        // Gameplay reads the end of aiming and the end of non-looping attacks.
        if (_animator.IsInTransition(_weaponLayer))
        {
            return true;
        }

        if (_requestedWeaponState != EUnitCombatState.Attack)
        {
            return false;
        }

        AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(_weaponLayer);
        float remaining = (1f - state.normalizedTime) * state.length;
        return state.fullPathHash != WeaponAttackState || remaining <= AttackEndGuard;
    }

    private void RestoreAutomaticAnimation(bool catchUp)
    {
        _heldPoseFrame = -1;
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
        _weaponArmsLayer = -1;
        _lastSpeed = float.NaN;

        if (controller == null)
        {
            return;
        }

        _weaponLayer = _animator.GetLayerIndex("Weapon");
        _weaponArmsLayer = _animator.GetLayerIndex("Weapon Arms");

        if (_weaponLayer >= 0)
        {
            _defaultWeaponWeight = _unarmed ? 0f : _animator.GetLayerWeight(_weaponLayer);
            if (_unarmed)
            {
                _animator.SetLayerWeight(_weaponLayer, 0f);
            }
        }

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
