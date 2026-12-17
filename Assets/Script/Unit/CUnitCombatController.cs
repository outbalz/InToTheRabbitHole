using UnityEngine;

public enum EUnitCombatState { Hold, Aim, Attack, Reload, Pursue }

[DefaultExecutionOrder(10)]
[DisallowMultipleComponent]
public class CUnitCombatController : MonoBehaviour
{
    private const float ScanInterval = 0.2f;
    private const float RepathInterval = 0.35f;

    private CUnitManager _unit;
    private SUnitWeaponSettings _weapon;
    private CUnitShotEffects _shotEffects;
    private int _targetVersion;
    private float _nextScan;
    private float _aimReadyAt;
    private float _reloadEndsAt;
    private float _reloadDuration;
    private float _readyToAttackAt;
    private float _nextRepath;
    private float _searchPendingUntil;
    private int _searchTicket;
    private CRecruitmentBuilding _postTarget;
    private float _retryPostAt;
    private bool HasPost => _postTarget != null && _postTarget.CanBeAttacked;
    private Vector3 TargetPoint => HasPost ? _postTarget.PostEdge(transform.position) : Target.transform.position;
    private bool PostInRange(float range) => HasPost && (TargetPoint - transform.position).sqrMagnitude <= range * range;

    public CUnitManager Target { get; private set; }
    public EUnitCombatState State { get; private set; }
    public int RoundsRemaining { get; private set; }
    internal bool CanAdvanceObjective => !isActiveAndEnabled || (State == EUnitCombatState.Hold && Target == null && !HasPost);
    private float ChaseRange => _unit.Role == EUnitNavigationRole.Support || _unit.Stats.HoldsPosition
        ? 0f : _unit.Definition.ChaseRange;
    private float DetectionRange => Mathf.Max(_weapon.MaximumRange, ChaseRange);
    private bool TargetInAttackRange => PostInRange(_weapon.MaximumRange) || IsTargetValid(Target, _targetVersion, _weapon.MaximumRange);
    private bool CanPursueTarget => PostInRange(DetectionRange) || Target != null && (_unit.AssignedOutpost is CRecruitmentBuilding outpost
        ? outpost.DefenseTarget == Target
        : ChaseRange > _weapon.MaximumRange && IsTargetValid(Target, _targetVersion, DetectionRange));
    internal bool ShouldContinuePursuit => State == EUnitCombatState.Pursue && CanPursueTarget && !TargetInAttackRange;

    internal void Initialize(CUnitManager unit, SUnitWeaponSettings weapon)
    {
        _unit = unit;
        _weapon = weapon;
        _shotEffects = weapon.UsesMagazine ? GetComponent<CUnitShotEffects>() : null;
        RoundsRemaining = weapon.MagazineSize;
        ResetCombat();
        enabled = weapon.Type != EUnitWeaponType.None && weapon.MaximumRange > 0f;
    }

    internal void RefreshStats(SUnitWeaponSettings settings)
    {
        int extra = settings.MagazineSize - _weapon.MagazineSize;
        RoundsRemaining = Mathf.Min(settings.MagazineSize, RoundsRemaining + Mathf.Max(0, extra));
        _weapon = settings;
    }

    private void OnDisable() => ResetCombat();

    private void ResetCombat()
    {
        _unit?.Navigation.SetEngaged(false);
        Target = null;
        _postTarget = null;
        _retryPostAt = 0;
        State = EUnitCombatState.Hold;
        _readyToAttackAt = 0f;
        _aimReadyAt = 0f;
        _reloadEndsAt = 0f;
        _nextRepath = 0f;
        _searchPendingUntil = 0f;
        _searchTicket++;
        _nextScan = Time.time + ((uint)GetInstanceID() % 8u) * (ScanInterval / 8f);
    }

    private void Update()
    {

        if (_unit == null || _unit.Rallying || !_unit.isActiveAndEnabled || !_unit.IsRegistered || _unit.Stats.Get(EStatType.Stun) > 0)
        {
            return;
        }

        float now = Time.time;

        if (_unit.Role != EUnitNavigationRole.Enemy)
        {
            _unit.Stats.TickFacilities(now);
        }

        if (_unit.Navigation.HasPriorityMove)
        {
            Target = null;
            _postTarget = null;
            _searchPendingUntil = 0f;
            EnterState(EUnitCombatState.Hold, now);
            return;
        }

        CRecruitmentBuilding outpost = _unit.AssignedOutpost;
        if (outpost != null && outpost.IsRuined)
        {
            outpost = null;
        }

        bool moving = _unit.Movement.IsMoving || !_unit.Navigation.IsSettled;
        RefreshTarget(now, outpost, _unit.Role != EUnitNavigationRole.Support || !moving || State != EUnitCombatState.Hold);
        if (outpost == null || !outpost.IsRecheckingDefenseTarget)
        {
            bool interruptsRoute = outpost != null || _unit.Role != EUnitNavigationRole.Support;
            _unit.Navigation.SetEngaged(interruptsRoute && (TargetInAttackRange || CanPursueTarget));
        }

        moving = _unit.Movement.IsMoving || !_unit.Navigation.IsSettled;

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
            case EUnitCombatState.Pursue:
                UpdatePursuit(now);
                break;
        }

    }

    private void UpdateHold(float now)
    {
        EUnitCombatState next = EngagementState();

        if (next != EUnitCombatState.Hold)
        {
            EnterState(next, now);
            return;
        }

        TryReload(now);
    }

    private void UpdateAim(float now, bool moving)
    {

        if (!TargetInAttackRange)
        {

            if (_searchPendingUntil <= now || Target != null)
            {
                EnterState(EngagementState(), now);
            }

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

        bool facingTarget = _unit.Movement.FaceTowards(TargetPoint);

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

            bool canContinue = TargetInAttackRange && !moving && RoundsRemaining > 0 &&
                now >= _aimReadyAt && _unit.Movement.FaceTowards(TargetPoint);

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

        EUnitCombatState next = _searchPendingUntil > now ? EUnitCombatState.Aim : EngagementState();
        EnterState(next, now, immediateAnimation: _weapon.AutomaticFire);
    }

    private void Fire(float now)
    {
        CUnitManager target = Target;
        _unit.Stats.StartAttack(now);
        RoundsRemaining -= _weapon.UsesMagazine ? 1 : 0;
        _readyToAttackAt = now + _weapon.Cooldown;

        _unit.Animation?.PlayWeaponState(EUnitCombatState.Attack, immediate: _weapon.AutomaticFire);

        if (HasPost)
        {
            _postTarget.DamagePost(_weapon.AttackPower);
            return;
        }

        if (target == null || !target.IsAlive)
        {
            return;
        }

        float distance = Mathf.Sqrt(CNavigationScheduler.PlanarDistanceSquared(transform.position, target.transform.position));
        SUnitHit hit = new SUnitHit(_weapon, distance, _unit.TeamId, _unit.Stats.Get(EStatType.StatusDamage), _unit);

        if (_shotEffects == null || !_shotEffects.QueueShot(target, hit))
        {
            hit.Apply(target);
        }

    }

    internal void Refill(float percent)
    {
        if (!_weapon.UsesMagazine || percent <= 0)
        {
            return;
        }

        RoundsRemaining = Mathf.Min(_weapon.MagazineSize,
            RoundsRemaining + Mathf.CeilToInt(_weapon.MagazineSize * percent * 0.01f));

        if (State == EUnitCombatState.Reload && RoundsRemaining == _weapon.MagazineSize)
        {
            _reloadEndsAt = Time.time;
        }
    }

    private void UpdateReload(float now)
    {

        if (now < _reloadEndsAt)
        {
            _unit.Animation?.SetReloadProgress(1f - (_reloadEndsAt - now) / _reloadDuration);
            return;
        }

        RoundsRemaining = _weapon.MagazineSize;
        EnterState(EngagementState(), now);
    }

    private void UpdatePursuit(float now)
    {
        EUnitCombatState next = EngagementState();

        if (next != EUnitCombatState.Pursue)
        {
            EnterState(next, now);
            return;
        }

        if (TryReload(now) || now < _nextRepath)
        {
            return;
        }

        _nextRepath = now + RepathInterval;
        if (!_unit.Navigation.RequestPursuit(TargetPoint, _weapon.MaximumRange) && HasPost)
        {
            _postTarget = null;
            _retryPostAt = now + 2f;
            EnterState(EUnitCombatState.Hold, now);
        }
    }

    internal void RefreshPursuitPath() => _nextRepath = 0f;

    internal bool TryEngagePursuitBlocker(CUnitManager blocker)
    {

        if (_unit.AssignedOutpost != null || State != EUnitCombatState.Pursue || blocker == null || blocker == Target ||
            !IsTargetValid(blocker, blocker.SpawnVersion, DetectionRange))
        {
            return false;
        }

        _unit.Navigation.CancelPursuit();
        Target = blocker;
        _postTarget = null;
        _targetVersion = blocker.SpawnVersion;
        float now = Time.time;
        _aimReadyAt = now + _weapon.AimDelay;
        RefreshPursuitPath();
        EnterState(EngagementState(), now);
        return true;
    }

    private EUnitCombatState EngagementState()
    {

        if (TargetInAttackRange)
        {
            return EUnitCombatState.Aim;
        }

        return CanPursueTarget ? EUnitCombatState.Pursue : EUnitCombatState.Hold;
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

        if (State == EUnitCombatState.Aim && !_unit.Movement.IsMoving &&
            _unit.Animation?.IsAimTransitionFinished() == false)
        {
            return false;
        }

        EnterState(EUnitCombatState.Reload, now);
        return true;
    }

    private void RefreshTarget(float now, CRecruitmentBuilding outpost, bool canSearch)
    {
        if (!ReferenceEquals(_postTarget, null))
        {
            if (PostInRange(DetectionRange))
            {
                return;
            }

            _postTarget = null;
            _unit.Navigation.CancelPursuit();
            _nextScan = 0;
        }

        if (outpost != null)
        {
            CUnitManager shared = outpost.DefenseTarget;

            if (Target != shared || (shared != null && _targetVersion != shared.SpawnVersion))
            {
                _unit.Navigation.CancelPursuit();
                _nextRepath = now;
                Target = shared;
                _targetVersion = shared != null ? shared.SpawnVersion : 0;
                _aimReadyAt = now + _weapon.AimDelay;
            }

            return;
        }

        if (IsTargetValid(Target, _targetVersion, DetectionRange))
        {
            return;
        }

        bool lostTarget = !ReferenceEquals(Target, null);
        Target = null;

        if (!canSearch || _searchPendingUntil > now || (!lostTarget && now < _nextScan))
        {
            return;
        }

        _nextScan = now + ScanInterval;
        _searchPendingUntil = now + ScanInterval;
        _unit.Navigation.RequestEnemySearch(DetectionRange, ++_searchTicket);
    }

    internal void AcceptTarget(int ticket, CUnitManager target, int spawnVersion)
    {

        if (ticket != _searchTicket || !isActiveAndEnabled || _unit.AssignedOutpost is { IsRuined: false } ||
            _unit.Navigation.HasPriorityMove || _unit.Retreating)
        {
            return;
        }

        _searchPendingUntil = 0f;

        if (Target != null || HasPost)
        {
            return;
        }

        bool valid = IsTargetValid(target, spawnVersion, DetectionRange);

        if (_unit.Role == EUnitNavigationRole.Enemy && Time.time >= _retryPostAt)
        {
            float range = valid ? Mathf.Sqrt(CNavigationScheduler.PlanarDistanceSquared(transform.position,
                target.transform.position)) : DetectionRange;
            _postTarget = CRecruitmentBuilding.NearestEnemyPost(transform.position, _unit.TeamId, range);

            if (HasPost)
            {
                _aimReadyAt = Time.time + _weapon.AimDelay;
                return;
            }
        }

        if (valid)
        {
            Target = target;
            _targetVersion = spawnVersion;
            _aimReadyAt = Time.time + _weapon.AimDelay;
        }

    }

    private bool IsTargetValid(CUnitManager target, int spawnVersion, float range)
    {
        return target != null && target.IsAlive && !target.Retreating && target.isActiveAndEnabled && target.IsRegistered &&
            target.SpawnVersion == spawnVersion && target.TeamId != _unit.TeamId &&
            CNavigationScheduler.PlanarDistanceSquared(transform.position, target.transform.position) <= range * range;
    }

    private void EnterState(EUnitCombatState state, float now, bool immediateAnimation = false)
    {

        if (State == state)
        {
            return;
        }

        if (State == EUnitCombatState.Pursue)
        {
            _unit.Navigation.CancelPursuit();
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
                _reloadDuration = _weapon.ReloadTime;
                _reloadEndsAt = now + _reloadDuration;
                _unit.Animation?.SetReloadProgress(0f);
                break;
            case EUnitCombatState.Pursue:
                _nextRepath = now;
                break;
        }

        _unit.Animation?.PlayWeaponState(state, immediate: immediateAnimation);
    }
}
