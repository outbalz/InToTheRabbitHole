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
        public SUnitHit Hit;
    }

    [SerializeField] private Transform _muzzle;
    [SerializeField] private ParticleSystem _muzzleFlash;
    [SerializeField] private CShotProjectile _projectile;
    [SerializeField] private ParticleSystem _pelletFan;

    private readonly List<SPendingShot> _pending = new List<SPendingShot>(2);
    private ParticleSystem _flash;
    private ParticleSystem _pellets;
    private ObjectPool<CShotProjectile> _projectiles;
    private Action<CShotProjectile> _releaseProjectile;

    internal void SetMuzzle(Transform muzzle)
    {
        _muzzle = muzzle;

        if (_flash != null)
        {
            _flash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _flash.transform.SetParent(muzzle, false);
        }
    }

    internal bool QueueShot(CUnitManager target, SUnitHit hit)
    {

        if (!isActiveAndEnabled || _muzzle == null || _projectile == null)
        {
            return false;
        }

        _pending.Add(new SPendingShot { Target = target, TargetVersion = target.SpawnVersion, Hit = hit });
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
                PlayShot(target, shot.Hit);
            }

        }

        _pending.Clear();
    }

    private void PlayShot(CUnitManager target, SUnitHit hit)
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

        CShotProjectile shot = _projectiles.Get();
        shot.Launch(_muzzle.position, rotation, target, body, hit, _releaseProjectile);

        if (_pelletFan != null && hit.AreaRadius > 0f)
        {
            EmitPellets(target.transform.position, hit.AreaRadius);
        }

    }

    private void EmitPellets(Vector3 center, float radius)
    {

        if (_pellets == null)
        {
            _pellets = Instantiate(_pelletFan, _muzzle);
        }

        if (!_pellets.isPlaying)
        {
            _pellets.Play();
        }

        // Freeze the far arc at emission. Only the central shot follows the target.
        Vector3 origin = _muzzle.position;
        Vector3 forward = Vector3.ProjectOnPlane(center - transform.position, Vector3.up).normalized;

        if (forward.sqrMagnitude < 0.001f)
        {
            forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        }

        CGrid<bool> grid = CPathableGridHandler.HasInstance ? CPathableGridHandler.Grid : null;
        ParticleSystem.EmitParams particle = new ParticleSystem.EmitParams { position = origin };

        for (int i = 0; i < 6; i++)
        {
            float angle = (i - 2.5f) * 24f;
            Vector3 end = center + Quaternion.AngleAxis(angle, Vector3.up) * forward * radius;
            end.y = Mathf.Max(origin.y, center.y + 0.45f);

            if (grid != null)
            {
                // Raise the line enough to clear the ground even on rising terrain.
                for (int step = 1; step <= 4; step++)
                {
                    float t = step * 0.25f;
                    Vector3 point = Vector3.Lerp(origin, end, t);
                    float clearance = grid.GetSurfaceHeight(point) + 0.3f;
                    end.y += Mathf.Max(0f, clearance - point.y) / t;
                }

            }

            Vector3 path = end - origin;
            float lifetime = Mathf.Max(0.12f, path.magnitude / 32f);
            particle.startLifetime = lifetime;
            particle.velocity = path / lifetime;
            _pellets.Emit(particle, 1);
        }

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

        if (_pellets != null)
        {
            _pellets.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }


        if (_flash != null)
        {
            _flash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

    }

    private void OnDestroy() => _projectiles?.Dispose();
}
