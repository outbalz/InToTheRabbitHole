using System;
using UnityEngine;

[RequireComponent(typeof(TrailRenderer))]
public class CShotProjectile : MonoBehaviour
{
    [SerializeField, Min(1f)] private float _speed = 35f;

    private TrailRenderer _trail;
    private CUnitManager _target;
    private CapsuleCollider _body;
    private int _targetVersion;
    private Vector3 _destination;
    private SUnitHit _hit;
    private Action<CShotProjectile> _release;
    private float _fadeUntil;

    private void Awake() => _trail = GetComponent<TrailRenderer>();

    internal static Vector3 AimPoint(CUnitManager target, CapsuleCollider body) =>
        body != null && body.enabled ? body.bounds.center : target.transform.position + Vector3.up * 0.5f;

    internal void Launch(Vector3 origin, Quaternion rotation, CUnitManager target, CapsuleCollider body,
        SUnitHit hit, Action<CShotProjectile> release)
    {
        _target = target;
        _body = body;
        _targetVersion = target.SpawnVersion;
        _destination = AimPoint(target, body);
        _hit = hit;
        _release = release;
        transform.SetPositionAndRotation(origin, rotation);
        gameObject.SetActive(true);
        _fadeUntil = 0f;
        _trail.emitting = true;
        _trail.Clear();
        _trail.AddPosition(origin);
    }

    private void Update()
    {

        if (_fadeUntil > 0f)
        {

            if (Time.time >= _fadeUntil)
            {
                _trail.Clear();
                _release(this);
            }

            return;
        }

        bool targetAlive = _target != null && _target.isActiveAndEnabled && _target.IsAlive &&
            _target.SpawnVersion == _targetVersion;

        if (targetAlive)
        {
            _destination = AimPoint(_target, _body);
        }

        transform.position = Vector3.MoveTowards(transform.position, _destination, _speed * Time.deltaTime);

        if (transform.position == _destination)
        {

            if (targetAlive)
            {
                _hit.Apply(_target);
            }

            _target = null;
            _body = null;
            _trail.AddPosition(_destination);
            _trail.emitting = false;
            _fadeUntil = Time.time + _trail.time;
        }

    }
}
