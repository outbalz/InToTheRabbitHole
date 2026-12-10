using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;

[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
public class CUnitShotEffects : MonoBehaviour
{
    private struct SPendingShot
    {
        public CUnitManager Target;
        public int TargetVersion;
        public float Damage;
    }

    [SerializeField] private Transform _muzzle;
    [SerializeField] private ParticleSystem _muzzleFlash;
    [SerializeField] private CShotProjectile _projectile;

    private readonly List<SPendingShot> _pending = new List<SPendingShot>(2);
    private ParticleSystem _flash;
    private ObjectPool<CShotProjectile> _projectiles;
    private Action<CShotProjectile> _releaseProjectile;

    internal bool QueueShot(CUnitManager target, float damage)
    {

        if (!isActiveAndEnabled || _muzzle == null || _projectile == null)
        {
            return false;
        }

        _pending.Add(new SPendingShot { Target = target, TargetVersion = target.SpawnVersion, Damage = damage });
        return true;
    }

    private void LateUpdate() => FlushPendingShots();

    internal void FlushPendingShots()
    {

        foreach (SPendingShot shot in _pending)
        {
            CUnitManager target = shot.Target;

            if (target != null && target.isActiveAndEnabled && target.IsAlive && target.SpawnVersion == shot.TargetVersion)
            {
                PlayShot(target, shot.Damage);
            }

        }

        _pending.Clear();
    }

    private void PlayShot(CUnitManager target, float damage)
    {
        CapsuleCollider body = target.GetComponent<CapsuleCollider>();
        Vector3 direction = CShotProjectile.AimPoint(target, body) - _muzzle.position;
        Quaternion rotation = direction.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(direction) : _muzzle.rotation;

        if (_flash == null && _muzzleFlash != null)
        {
            _flash = Instantiate(_muzzleFlash, _muzzle);
        }

        if (_flash != null)
        {
            _flash.transform.rotation = rotation;
            _flash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _flash.Play(true);
        }

        if (_projectiles == null)
        {
            _releaseProjectile = ReleaseProjectile;
            _projectiles = new ObjectPool<CShotProjectile>(CreateProjectile,
                actionOnRelease: shot => shot.gameObject.SetActive(false),
                actionOnDestroy: DestroyProjectile, defaultCapacity: 2, maxSize: 8);
        }

        _projectiles.Get().Launch(_muzzle.position, rotation, target, body, damage, _releaseProjectile);
    }

    private static void DestroyProjectile(CShotProjectile shot)
    {

        if (shot != null)
        {
            Destroy(shot.gameObject);
        }

    }

    private CShotProjectile CreateProjectile()
    {
        CShotProjectile shot = Instantiate(_projectile);
        shot.gameObject.SetActive(false);
        return shot;
    }

    private void ReleaseProjectile(CShotProjectile shot)
    {

        if (this != null)
        {
            _projectiles.Release(shot);
        }

        else
        {
            Destroy(shot.gameObject);
        }

    }

    private void OnDisable()
    {
        _pending.Clear();

        if (_flash != null)
        {
            _flash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

    }

    private void OnDestroy() => _projectiles?.Dispose();
}
