using UnityEngine;

// After the hand pose, before CUnitShotEffects flushes its queued shots.
[DefaultExecutionOrder(50)]
[DisallowMultipleComponent]
[RequireComponent(typeof(Animator), typeof(CUnitFirearmGrip), typeof(CUnitShotEffects))]
public sealed class CLookoutPose : MonoBehaviour
{
    [System.Serializable]
    private struct SEquipment
    {
        public GameObject Model;
        public Transform Muzzle;
        public Transform Grip;
    }

    [SerializeField] private SEquipment _rifle;
    [SerializeField] private SEquipment _mg;
    private Transform _muzzle;
    private Transform _chest;
    private CUnitManager _target;
    private CapsuleCollider _body;
    private int _version;
    private bool _firing;

    private void Awake()
    {
        _chest = GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Chest);
    }

    internal void Equip(int level)
    {
        bool upgraded = level >= COutpostOption.MgLevel;
        SEquipment equipment = upgraded ? _mg : _rifle;

        if (_muzzle == equipment.Muzzle)
        {
            return;
        }

        _rifle.Model.SetActive(!upgraded);
        _mg.Model.SetActive(upgraded);
        _muzzle = equipment.Muzzle;
        GetComponent<CUnitFirearmGrip>().SetLeftHandGrip(equipment.Grip);
        GetComponent<CUnitShotEffects>().SetMuzzle(_muzzle);
    }

    internal void Track(CUnitManager target)
    {
        _target = target;
        _body = target != null ? target.GetComponent<CapsuleCollider>() : null;
        _version = target != null ? target.SpawnVersion : 0;
    }

    internal void AlignForShot() => _firing = true;

    private void LateUpdate()
    {
        bool firing = _firing;
        _firing = false;

        if (_target == null || !_target.IsAlive || _target.SpawnVersion != _version || _muzzle == null)
        {
            return;
        }

        Vector3 point = CShotProjectile.AimPoint(_target, _body);
        Vector3 pivot = _chest.position;
        Vector3 forward = _muzzle.forward;
        Vector3 offset = _muzzle.position - pivot;
        Vector3 lateral = offset - forward * Vector3.Dot(offset, forward);
        float reach = (point - pivot).sqrMagnitude - lateral.sqrMagnitude;

        if (reach <= 0f)
        {
            return;
        }

        // Match a point on the animated ray at the target's distance from the chest.
        Vector3 ray = lateral + forward * Mathf.Sqrt(reach);
        Vector3 from = Vector3.ProjectOnPlane(pivot + ray - transform.position, Vector3.up);
        Vector3 to = Vector3.ProjectOnPlane(point - transform.position, Vector3.up);
        float yaw = Vector3.SignedAngle(from, to, Vector3.up);
        float step = firing ? 180f : 1080f * Time.deltaTime;
        float applied = Mathf.Clamp(yaw, -step, step);
        Quaternion turn = Quaternion.AngleAxis(applied, Vector3.up);
        transform.rotation = turn * transform.rotation;

        // Keep the vertical pose while turning, without twisting the torso backwards.
        Vector3 goal = Quaternion.AngleAxis(applied - yaw, Vector3.up) * (point - transform.position);
        Vector3 chestToGoal = goal - (_chest.position - transform.position);
        _chest.rotation = Quaternion.FromToRotation(turn * ray, chestToGoal) * _chest.rotation;
    }
}
