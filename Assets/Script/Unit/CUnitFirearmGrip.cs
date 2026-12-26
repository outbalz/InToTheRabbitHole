using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Animator))]
public class CUnitFirearmGrip : MonoBehaviour
{
    private static readonly int AimState = Animator.StringToHash("Weapon.Aim");
    private static readonly int AttackState = Animator.StringToHash("Weapon.Attack");
    private static readonly int ReloadState = Animator.StringToHash("Weapon.Reload");
    private static readonly int ReloadProgress = Animator.StringToHash("ReloadProgress");

    [SerializeField] private Transform _weaponAnchor;
    [SerializeField] private Transform _leftHandGrip;
    [SerializeField] private Vector3 _aimPosition;
    [SerializeField] private Quaternion _aimRotation = Quaternion.identity;
    [SerializeField, Tooltip("Offset from the weapon's left-hand grip when aiming, in grip-local units.")]
    private Vector3 _aimGripOffset;
    [SerializeField] private Quaternion _holdWristRotation = Quaternion.identity;
    [SerializeField] private Quaternion _aimWristRotation = Quaternion.identity;
    [SerializeField] private AnimationCurve _reloadGripWeight = AnimationCurve.Constant(0f, 1f, 1f);

    private Animator _animator;
    private CUnitAnimationController _unitAnimation;
    private RuntimeAnimatorController _controller;
    private Transform _upperArm;
    private Transform _forearm;
    private Transform _hand;
    private Transform _middleFinger;
    private Transform _middleJoint;
    private Vector3 _holdPosition;
    private Quaternion _holdRotation;
    private int _weaponLayer = -1;

    internal GameObject WeaponObject => _weaponAnchor != null ? _weaponAnchor.gameObject : null;

    internal void SetLeftHandGrip(Transform grip) => _leftHandGrip = grip;

    private void Awake()
    {
        _animator = GetComponent<Animator>();
        _unitAnimation = GetComponentInParent<CUnitAnimationController>();

        if (!_animator.isHuman || _weaponAnchor == null || _leftHandGrip == null)
        {
            enabled = false;
            return;
        }

        _holdPosition = _weaponAnchor.localPosition;
        _holdRotation = _weaponAnchor.localRotation;
        _upperArm = _animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        _forearm = _animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        _hand = _animator.GetBoneTransform(HumanBodyBones.LeftHand);
        _middleFinger = _animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
        _middleJoint = _animator.GetBoneTransform(HumanBodyBones.LeftMiddleIntermediate);

        if (_upperArm == null || _forearm == null || _hand == null || _middleFinger == null || _middleJoint == null)
        {
            enabled = false;
        }

    }

    private void OnDisable()
    {

        if (_weaponAnchor != null && _hand != null)
        {
            _weaponAnchor.SetLocalPositionAndRotation(_holdPosition, _holdRotation);
        }

    }

    private void LateUpdate()
    {

        if (_unitAnimation != null && !_unitAnimation.ShouldUpdateGrip(_animator))
        {
            return;
        }

        if (!_animator.isActiveAndEnabled || !_animator.isInitialized || _leftHandGrip == null)
        {
            return;
        }

        if (_controller != _animator.runtimeAnimatorController)
        {
            _controller = _animator.runtimeAnimatorController;
            _weaponLayer = _animator.GetLayerIndex("Weapon");
        }

        if (_weaponLayer < 0)
        {
            return;
        }

        int current = _animator.GetCurrentAnimatorStateInfo(_weaponLayer).fullPathHash;
        float aim = AimWeight(current);
        float grip = GripWeight(current);

        if (_animator.IsInTransition(_weaponLayer))
        {
            int next = _animator.GetNextAnimatorStateInfo(_weaponLayer).fullPathHash;
            float blend = Mathf.Clamp01(_animator.GetAnimatorTransitionInfo(_weaponLayer).normalizedTime);
            aim = Mathf.Lerp(aim, AimWeight(next), blend);
            grip = Mathf.Lerp(grip, GripWeight(next), blend);
        }

        _weaponAnchor.SetLocalPositionAndRotation(Vector3.Lerp(_holdPosition, _aimPosition, aim),
            Quaternion.Slerp(_holdRotation, _aimRotation, aim));

        if (grip > 0f)
        {
            Quaternion wrist = _leftHandGrip.rotation * Quaternion.Slerp(_holdWristRotation, _aimWristRotation, aim);
            Vector3 contact = _leftHandGrip.TransformPoint(_aimGripOffset * aim);
            PlaceLeftHand(contact, wrist, grip);
        }

    }

    private static float AimWeight(int state) =>
        state == AimState || state == AttackState || state == ReloadState ? 1f : 0f;

    private float GripWeight(int state) => state == ReloadState
        ? Mathf.Clamp01(_reloadGripWeight.Evaluate(_animator.GetFloat(ReloadProgress)))
        : 1f;

    private void PlaceLeftHand(Vector3 targetContact, Quaternion targetRotation, float weight)
    {
        Vector3 shoulder = _upperArm.position;
        Vector3 elbow = _forearm.position;
        Vector3 wrist = _hand.position;
        Quaternion originalRotation = _hand.rotation;
        Vector3 palm = Vector3.Lerp(wrist, _middleFinger.position, 0.58f) +
            (_middleJoint.position - _middleFinger.position) * 0.22f;
        Vector3 palmOffset = Quaternion.Inverse(originalRotation) * (palm - wrist);
        Quaternion desiredRotation = Quaternion.Slerp(originalRotation, targetRotation, weight);
        Vector3 contact = Vector3.Lerp(palm, targetContact, weight);
        Vector3 delta = contact - desiredRotation * palmOffset - shoulder;
        float upperLength = Vector3.Distance(shoulder, elbow);
        float lowerLength = Vector3.Distance(elbow, wrist);
        const float tolerance = 0.0001f;

        if (delta.sqrMagnitude <= tolerance * tolerance || Mathf.Min(upperLength, lowerLength) <= tolerance)
        {
            return;
        }

        Vector3 direction = delta.normalized;
        float reach = Mathf.Clamp(delta.magnitude,
            Mathf.Abs(upperLength - lowerLength) + tolerance, upperLength + lowerLength - tolerance);
        Vector3 bend = Vector3.ProjectOnPlane(elbow - shoulder, direction);

        if (bend.sqrMagnitude <= tolerance * tolerance)
        {
            bend = Vector3.ProjectOnPlane(-transform.up, direction);

            if (bend.sqrMagnitude <= tolerance * tolerance)
            {
                bend = Vector3.ProjectOnPlane(transform.right, direction);
            }

        }

        // The animated elbow supplies the bend direction while the arm lengths constrain reach.
        float along = (upperLength * upperLength - lowerLength * lowerLength + reach * reach) / (2f * reach);
        float height = Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - along * along));
        Vector3 elbowTarget = shoulder + direction * along + bend.normalized * height;
        Vector3 wristTarget = shoulder + direction * reach;
        _upperArm.rotation = Quaternion.FromToRotation(elbow - shoulder, elbowTarget - shoulder) * _upperArm.rotation;
        _forearm.rotation = Quaternion.FromToRotation(_hand.position - _forearm.position, wristTarget - _forearm.position) *
            _forearm.rotation;
        _hand.rotation = desiredRotation;
    }
}
