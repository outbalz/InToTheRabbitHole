using UnityEngine;

public enum EUnitCombatState { Hold, Aim, Attack, Reload }

[DefaultExecutionOrder(10)]
[DisallowMultipleComponent]
public class CUnitCombatController : MonoBehaviour
{
    private const float ScanInterval = 0.2f;

    private CUnitManager _unit;
    private SUnitWeaponSettings _weapon;
    private int _targetVersion;
    private float _nextScan;
    private float _aimReadyAt;
    private float _reloadEndsAt;
    private float _readyToAttackAt;

    public CUnitManager Target { get; private set; }
    public EUnitCombatState State { get; private set; }
    public int RoundsRemaining { get; private set; }

    internal void Initialize(CUnitManager unit, SUnitWeaponSettings weapon)
    {
        _unit = unit;
        _weapon = weapon;
        RoundsRemaining = weapon.MagazineSize;
        ResetCombat();
        enabled = weapon.Type != EUnitWeaponType.None && weapon.MaximumRange > 0f;
    }

    private void OnDisable() => ResetCombat();

    private void ResetCombat()
    {
        Target = null;
        State = EUnitCombatState.Hold;
        _readyToAttackAt = 0f;
        _aimReadyAt = 0f;
        _reloadEndsAt = 0f;
        _nextScan = Time.time + ((uint)GetInstanceID() % 8u) * (ScanInterval / 8f);
    }

    private void Update()
    {

        if (_unit == null || !_unit.isActiveAndEnabled || !_unit.IsRegistered)
        {
            return;
        }

        float now = Time.time;
        bool moving = _unit.Movement.IsMoving || !_unit.Navigation.IsSettled;
        RefreshTarget(now, !moving || State != EUnitCombatState.Hold);

        switch (State)
        {
            case EUnitCombatState.Hold:
                UpdateHold(now);
                break;
            case EUnitCombatState.Aim:
                UpdateAim(now, moving);
                break;
            case EUnitCombatState.Attack:
                UpdateAttack(now, moving);
                break;
            case EUnitCombatState.Reload:
                UpdateReload(now);
                break;
        }

    }

    private void UpdateHold(float now)
    {

        if (Target != null)
        {
            EnterState(EUnitCombatState.Aim, now);
            return;
        }

        TryReload(now);
    }

    private void UpdateAim(float now, bool moving)
    {

        if (Target == null)
        {
            EnterState(EUnitCombatState.Hold, now);
            return;
        }

        if (TryReload(now))
        {
            return;
        }

        if (moving)
        {
            _aimReadyAt = now + _weapon.AimDelay;
            return;
        }

        bool facingTarget = _unit.Movement.FaceTowards(Target.transform.position);

        if (facingTarget && now >= _aimReadyAt && now >= _readyToAttackAt &&
            (!_weapon.UsesMagazine || RoundsRemaining > 0) &&
            _unit.Animation?.IsAimTransitionFinished() != false)
        {
            EnterState(EUnitCombatState.Attack, now);
        }

    }

    private void UpdateAttack(float now, bool moving)
    {

        if (_weapon.AutomaticFire)
        {

            if (moving)
            {
                _aimReadyAt = now + _weapon.AimDelay;
            }

            bool canContinue = Target != null && !moving && RoundsRemaining > 0 &&
                now >= _aimReadyAt && _unit.Movement.FaceTowards(Target.transform.position);

            if (now < _readyToAttackAt)
            {
                return;
            }

            if (canContinue)
            {
                Fire(now);
                return;
            }

        }

        else if (_unit.Animation?.IsAttackAnimationPlaying() == true)
        {
            return;
        }

        EnterState(Target != null ? EUnitCombatState.Aim : EUnitCombatState.Hold, now,
            immediateAnimation: _weapon.AutomaticFire);
    }

    private void Fire(float now)
    {
        RoundsRemaining -= _weapon.UsesMagazine ? 1 : 0;
        _readyToAttackAt = now + _weapon.Cooldown;

        _unit.Animation?.PlayWeaponState(EUnitCombatState.Attack, immediate: _weapon.AutomaticFire);
    }

    private void UpdateReload(float now)
    {

        if (now < _reloadEndsAt)
        {
            _unit.Animation?.SetReloadProgress(1f - (_reloadEndsAt - now) / _weapon.ReloadTime);
            return;
        }

        RoundsRemaining = _weapon.MagazineSize;
        EnterState(Target != null ? EUnitCombatState.Aim : EUnitCombatState.Hold, now);
    }

    private bool TryReload(float now)
    {

        if (!_weapon.UsesMagazine || RoundsRemaining > 0 || now < _readyToAttackAt)
        {
            return false;
        }

        if (_weapon.ReloadTime <= 0f)
        {
            RoundsRemaining = _weapon.MagazineSize;
            return false;
        }

        if (State == EUnitCombatState.Aim && _unit.Animation?.IsAimTransitionFinished() == false)
        {
            return false;
        }

        EnterState(EUnitCombatState.Reload, now);
        return true;
    }

    private void RefreshTarget(float now, bool canSearch)
    {

        if (IsTargetValid())
        {
            return;
        }

        bool lostTarget = !ReferenceEquals(Target, null);
        Target = null;

        if (!canSearch || (!lostTarget && now < _nextScan))
        {
            return;
        }

        _nextScan = now + ScanInterval;
        Target = _unit.Navigation.FindNearestEnemy(_weapon.MaximumRange);

        if (Target != null)
        {
            _targetVersion = Target.SpawnVersion;
            _aimReadyAt = now + _weapon.AimDelay;
        }

    }

    private bool IsTargetValid()
    {
        float range = _weapon.MaximumRange;
        return Target != null && Target.isActiveAndEnabled && Target.IsRegistered &&
            Target.SpawnVersion == _targetVersion && Target.TeamId != _unit.TeamId &&
            CNavigationScheduler.PlanarDistanceSquared(transform.position, Target.transform.position) <= range * range;
    }

    private void EnterState(EUnitCombatState state, float now, bool immediateAnimation = false)
    {

        if (State == state)
        {
            return;
        }

        State = state;

        switch (state)
        {
            case EUnitCombatState.Aim:
                _aimReadyAt = now + _weapon.AimDelay;
                break;
            case EUnitCombatState.Attack:
                Fire(now);
                return;
            case EUnitCombatState.Reload:
                _reloadEndsAt = now + _weapon.ReloadTime;
                _unit.Animation?.SetReloadProgress(0f);
                break;
        }

        _unit.Animation?.PlayWeaponState(state, immediate: immediateAnimation);
    }
}
