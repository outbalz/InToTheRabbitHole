using UnityEngine;

public enum EUnitCombatState { Hold, Aim, Attack, Reload, Pursue }

[DefaultExecutionOrder(10)]
[DisallowMultipleComponent]
public class CUnitCombatController : MonoBehaviour
{
#if UNITY_EDITOR
    internal float FilmRange => DetectionRange;
    internal Vector3? FilmTarget => _shrineTarget != null || HasPost || Target != null ? TargetPoint : null;
#endif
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
    private STargetReview _targetReview;
    private CRecruitmentBuilding _postTarget;
    private float _retryPostAt;
    private const float PursuitRangeMultiplier = 1.5f;
    private const float LostSightGrace = 1.5f;
    private const float StallInterval = 1f;
    private const float QueueDelay = 1.5f;
    private float _queueCheckAt;
    private const float RetryDelay = 2f;
    private float _outsideUntil;
    private float _progressDeadline;
    private Vector3 _progressPosition;
    private bool _retriedApproach;
    private CUnitManager _ignoredTarget;
    private int _ignoredVersion;
    private float _ignoredUntil;

    internal int IgnoredTargetId => _ignoredTarget != null && _ignoredTarget.SpawnVersion == _ignoredVersion &&
        Time.time < _ignoredUntil ? _ignoredTarget.GetInstanceID() : 0;
    private bool EnemyChase => _unit.Role == EUnitNavigationRole.Enemy && ChaseRange > _weapon.MaximumRange;
    private float RetentionRange => EnemyChase ? DetectionRange * PursuitRangeMultiplier : DetectionRange;
    private bool HasPost => _postTarget != null && _postTarget.CanBeAttacked;
    private CCarrotShrine _shrineTarget;
    private Vector3 _shrinePoint;
    private Vector3 TargetPoint => _shrineTarget != null ? _shrinePoint : HasPost ? _postTarget.PostEdge(transform.position) : Target.transform.position;
    private bool PostInRange(float range) => HasPost && (TargetPoint - transform.position).sqrMagnitude <= range * range;

    public CUnitManager Target { get; private set; }
    internal bool CanDefendInPlace => isActiveAndEnabled && TargetInAttackRange;
    internal float LastShotAt { get; private set; }
    public EUnitCombatState State { get; private set; }
    private int _reserveRounds;
    public int RoundsRemaining { get; private set; }
    internal bool CanAdvanceObjective => !isActiveAndEnabled || (State == EUnitCombatState.Hold && Target == null && !HasPost);
    private bool SuspendCombat => (_unit.Navigation.Regrouping && !_unit.Navigation.DefendingWhileBlocked) ||
        (_unit.Navigation.HasPriorityMove && !_unit.Navigation.AttackMoving && !_unit.Navigation.FightingThroughOrder);
    private bool MovingForCombat => _unit.Movement.IsMoving || (!_unit.Navigation.IsSettled &&
        !_unit.Navigation.FightingThroughOrder && !_unit.Navigation.DefendingWhileBlocked);
    private CRecruitmentBuilding _alertPost;
    private float _alertRange;

    internal void Alert(CRecruitmentBuilding post, float range)
    {
        if (Target == null)
        {
            _alertPost = post;
            _alertRange = range;
        }
    }

    private float ChaseRange
    {
        get
        {
            if (_unit.Role == EUnitNavigationRole.Support ||
                _unit.Navigation.HoldingGround || _unit.Navigation.FightingThroughOrder)
            {
                return 0;
            }

            float normal = _unit.Definition.ChaseRange;
            return _alertPost != null && !_unit.Navigation.HasPriorityMove && !_unit.Navigation.AttackMoving &&
                _alertPost.InCombat ? Mathf.Max(normal, _alertRange) : normal;
        }
    }
    internal float AttackRadius => _weapon.MaximumRange;

    internal bool InPursuitArea(Vector3 point)
    {
        float radius = ChaseRange;
        return CNavigationScheduler.PlanarDistanceSquared(_unit.Navigation.PursuitOrigin, point) <= radius * radius;
    }

    private float DetectionRange => Mathf.Max(_weapon.MaximumRange, ChaseRange);
    private bool TargetInAttackRange => _shrineTarget != null || PostInRange(_weapon.MaximumRange) || IsTargetValid(Target, _targetVersion, _weapon.MaximumRange);
    private bool CanPursueTarget => (HasPost && (PostInRange(RetentionRange) || _outsideUntil > Time.time)) || Target != null && (_unit.AssignedOutpost is CRecruitmentBuilding outpost
        ? outpost.DefenseTarget == Target
        : ChaseRange > _weapon.MaximumRange && IsTargetValid(Target, _targetVersion, _outsideUntil > Time.time ? float.MaxValue : RetentionRange));
    internal bool ShouldContinuePursuit => State == EUnitCombatState.Pursue && CanPursueTarget && !TargetInAttackRange;

    internal void Initialize(CUnitManager unit, SUnitWeaponSettings weapon)
    {
        _unit = unit;
        _weapon = weapon;
        _shotEffects = weapon.UsesMagazine ? GetComponent<CUnitShotEffects>() : null;
        RoundsRemaining = weapon.MagazineSize;
        _reserveRounds = 0;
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
        LastShotAt = float.NegativeInfinity;
        _targetReview = default;
        _shrineTarget = null;
        _alertPost = null;
        _unit?.Navigation.SetEngaged(false);
        Target = null;
        _postTarget = null;
        _retryPostAt = 0;
        _queueCheckAt = 0f;
        _ignoredTarget = null;
        _outsideUntil = 0f;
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

        if (_unit.IsMedic)
        {
            return;
        }

        // Switching targets can briefly enter Hold. Keep the queue timer across these scans.
        if (State != EUnitCombatState.Pursue && State != EUnitCombatState.Hold ||
            _unit.Movement.IsMoving || SuspendCombat)
        {
            _queueCheckAt = 0f;
        }

        _shrineTarget = null;

        if (SuspendCombat)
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

        bool moving = MovingForCombat;

        if (_unit.Navigation.FallingBehind && moving)
        {
            Target = null;
            EnterState(EUnitCombatState.Hold, now);
            return;
        }

        if (_unit.ShrineTarget != null && _unit.ShrineTarget.InAttackRange(_unit, _weapon.MaximumRange, out _shrinePoint))
        {
            _shrineTarget = _unit.ShrineTarget;
            _postTarget = null;
            Target = null;
            _searchPendingUntil = 0f;
        }
        else
        {
            RefreshTarget(now, outpost, _unit.Role != EUnitNavigationRole.Support || !moving || State != EUnitCombatState.Hold);

            if (_unit.Role != EUnitNavigationRole.Enemy && outpost == null && CPathableGridHandler.HasInstance)
            {
                ReviewTarget(now, CPathableGridHandler.Instance);
            }
        }

        if (outpost == null || !outpost.IsRecheckingDefenseTarget)
        {
            bool interruptsRoute = outpost != null || _unit.Role != EUnitNavigationRole.Support;
            _unit.Navigation.SetEngaged(interruptsRoute && (TargetInAttackRange || CanPursueTarget));
        }

        moving = MovingForCombat;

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
            (_shrineTarget != null || _unit.Animation?.IsAimTransitionFinished() != false))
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

        else if (_shrineTarget != null ? now < _readyToAttackAt : _unit.Animation?.IsAttackAnimationPlaying() == true)
        {
            return;
        }

        EUnitCombatState next = _searchPendingUntil > now ? EUnitCombatState.Aim : EngagementState();
        EnterState(next, now, immediateAnimation: _weapon.AutomaticFire);
    }

    private void Fire(float now)
    {
        LastShotAt = now;

        if (_unit.AssignedOutpost != null)
        {
            CGameplayStats.Active?.GuardShot(_unit);
        }

        CUnitManager target = Target;
        if (_unit.Role == EUnitNavigationRole.Enemy && !_unit.AttackLogged && (_shrineTarget != null || HasPost || target != null && target.IsAlive))
        {
            _unit.AttackLogged = true;
            CGameplayStats.Active?.FirstAttack(_unit, _shrineTarget != null ? "신단" : HasPost ? "전초기지" : "유닛");
        }

        if (_unit.Role == EUnitNavigationRole.Leader)
        {
            CGameplayStats.Active?.LeaderContact(_unit);
        }

        _unit.Health.OnFirstShot(now);
        _unit.Stats.StartAttack(now);

        if (_unit.Role != EUnitNavigationRole.Enemy && target != null && target.IsAlive)
        {
            CGameplayStats.Active?.AllyAttack(_unit, target);
        }
        if (_weapon.UsesMagazine && _reserveRounds>0)
        {
            _reserveRounds--;
        }
        else
        {
            RoundsRemaining -= _weapon.UsesMagazine ? 1 : 0;
        }
        _readyToAttackAt = now + _weapon.Cooldown;

        SOSoundBank sounds = CSoundManager.Bank;

        if (sounds != null)
        {
            sounds.AttackSound(_unit.Definition, _weapon).PlayAt(transform.position);
        }

        _unit.Animation?.PlayWeaponState(EUnitCombatState.Attack, immediate: _weapon.AutomaticFire);

        if (_shrineTarget != null)
        {
            _shrineTarget.TakeHit(_weapon.AttackPower, _unit);
            return;
        }

        if (HasPost)
        {
            _postTarget.DamagePost(_weapon.AttackPower, _unit);
            return;
        }

        if (target == null || !target.IsAlive)
        {
            return;
        }

        float distance = Mathf.Sqrt(CNavigationScheduler.PlanarDistanceSquared(transform.position, target.transform.position));
        CGameplayStats.Active?.AttackDistance(_unit.Definition, distance, _weapon.MaximumRange);
        SUnitHit hit = new SUnitHit(_weapon, distance, _unit.TeamId, _unit.Stats.Get(EStatType.StatusDamage), _unit);

        if (_shotEffects == null || !_shotEffects.QueueShot(target, hit))
        {
            hit.Apply(target);
        }

    }

    internal void Refill(float percent, bool bank = false)
    {
        if (!_weapon.UsesMagazine || percent <= 0)
        {
            return;
        }

        int total = RoundsRemaining + Mathf.CeilToInt(_weapon.MagazineSize * percent * .01f);
        if (bank)
        {
            _reserveRounds = Mathf.Min(_weapon.MagazineSize,_reserveRounds + Mathf.Max(0,total - _weapon.MagazineSize));
        }
        RoundsRemaining = Mathf.Min(_weapon.MagazineSize,total);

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
        _unit.Stats.StudyReload();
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

        if (TryReload(now))
        {
            return;
        }

        int excluded = -1;

        if (EnemyChase)
        {
            if (_queueCheckAt == 0f)
            {
                _queueCheckAt = now + QueueDelay;
            }
            else if (now >= _queueCheckAt)
            {
                _queueCheckAt = now + StallInterval;

                if (_unit.Navigation.TryLeaveQueue(TargetPoint, _weapon.MaximumRange))
                {
                    ResetProgress(now);
                    return;
                }
            }

            if (CNavigationScheduler.PlanarDistanceSquared(transform.position, _progressPosition) >= 0.0625f)
            {
                ResetProgress(now);
            }
            else if (now >= _progressDeadline)
            {
                if (_retriedApproach)
                {
                    AbandonTarget(now);
                    return;
                }

                excluded = _unit.Navigation.PursuitGoal;
                _unit.Navigation.CancelPursuit();
                _retriedApproach = true;
                _progressDeadline = now + StallInterval;
                _nextRepath = now;
            }
        }

        if (now < _nextRepath)
        {
            return;
        }

        _nextRepath = now + RepathInterval;

        if (!_unit.Navigation.RequestPursuit(TargetPoint, _weapon.MaximumRange, excluded) &&
            (_retriedApproach || (HasPost && !EnemyChase)))
        {
            AbandonTarget(now);
        }
    }

    private void ResetProgress(float now)
    {
        _progressPosition = transform.position;
        _progressDeadline = now + StallInterval;
        _retriedApproach = false;
    }

    private void AbandonTarget(float now)
    {
        if (HasPost)
        {
            _retryPostAt = now + RetryDelay;
        }
        else
        {
            _ignoredTarget = Target;
            _ignoredVersion = _targetVersion;
            _ignoredUntil = now + RetryDelay;
        }

        _postTarget = null;
        Target = null;
        _outsideUntil = 0f;
        _nextScan = now;
        _unit.Navigation.ResumeMarch();
        EnterState(EUnitCombatState.Hold, now);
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
        _outsideUntil = 0f;
        ResetProgress(Time.time);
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

    private CUnitManager PreferDefender(CRecruitmentBuilding post, CUnitManager candidate)
    {

        if (candidate != null && IsTargetValid(candidate, candidate.SpawnVersion, AttackRadius))
        {
            return candidate;
        }

        return post.LocalDefender(transform.position, DetectionRange, IgnoredTargetId) ?? candidate;
    }

    private void ReviewTarget(float now, CPathableGridHandler grid)
    {
        bool ready = State == EUnitCombatState.Reload ? grid.AllyTargets.Reload :
            State != EUnitCombatState.Attack || (_weapon.AutomaticFire && now >= _readyToAttackAt);
        CUnitManager pick = _targetReview.Pick(transform.position, Target, AttackRadius, ready, grid);

        if (pick == null || !IsTargetValid(pick, pick.SpawnVersion, AttackRadius))
        {
            return;
        }

        CGameplayStats.Active?.Retarget(Target, CGameplayStats.ERetarget.Unit);
        Target = pick;
        _targetVersion = pick.SpawnVersion;
        _aimReadyAt = now + _weapon.AimDelay;
        _unit.Navigation.CancelPursuit();
        _nextRepath = now;
    }

    internal void ClearGuardTarget()
    {
        Target = null;
        _searchTicket++;
        _searchPendingUntil = _nextScan = 0f;
        _unit.Navigation.CancelPursuit();
    }

    private void RefreshTarget(float now, CRecruitmentBuilding outpost, bool canSearch)
    {
        // A post remains the fallback while the next batched unit scan is pending.
        if (HasPost && canSearch && now >= _nextScan && now >= _searchPendingUntil)
        {
            _nextScan = _searchPendingUntil = now + ScanInterval;
            _unit.Navigation.RequestEnemySearch(DetectionRange, ++_searchTicket);
        }

        // Only an existing live target gets extra distance and time to round obstacles.
        if (EnemyChase && (HasPost || IsTargetValid(Target, _targetVersion, float.MaxValue)))
        {
            if (PostInRange(RetentionRange) || IsTargetValid(Target, _targetVersion, RetentionRange))
            {
                _outsideUntil = 0f;
                return;
            }

            if (_outsideUntil == 0f)
            {
                _outsideUntil = now + LostSightGrace;
            }

            if (now < _outsideUntil)
            {
                return;
            }

            AbandonTarget(now);
        }

        _outsideUntil = 0f;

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

            if (shared == null || !IsTargetValid(shared, shared.SpawnVersion, AttackRadius))
            {
                if (IsTargetValid(Target, _targetVersion, AttackRadius))
                {
                    return;
                }

                if (now >= _nextScan && now >= _searchPendingUntil)
                {
                    _nextScan = _searchPendingUntil = now + ScanInterval;
                    _unit.Navigation.RequestEnemySearch(AttackRadius, ++_searchTicket);
                }

                if (!outpost.InGuardArea(transform.position))
                {
                    shared = null;
                }
            }

            if (_targetVersion == (Target != null ? Target.SpawnVersion : -1) && Target != shared &&
                IsTargetValid(Target, _targetVersion, AttackRadius) && shared != null &&
                (State == EUnitCombatState.Attack && (!_weapon.AutomaticFire || now < _readyToAttackAt) ||
                 State == EUnitCombatState.Reload && CPathableGridHandler.HasInstance && !CPathableGridHandler.Instance.AllyTargets.Reload))
            {
                return;
            }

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

        if (ticket != _searchTicket || !isActiveAndEnabled ||
            SuspendCombat || _unit.Retreating)
        {
            return;
        }

        _searchPendingUntil = 0f;

        if (_unit.AssignedOutpost is { IsRuined: false } postOwner)
        {
            CUnitManager shared = postOwner.DefenseTarget;

            if (!IsTargetValid(target, spawnVersion, AttackRadius) ||
                IsTargetValid(Target, _targetVersion, AttackRadius) ||
                shared != null && IsTargetValid(shared, shared.SpawnVersion, AttackRadius))
            {
                return;
            }

            _unit.Navigation.CancelPursuit();
            Target = target;
            _targetVersion = spawnVersion;
            _aimReadyAt = Time.time + _weapon.AimDelay;
            return;
        }

        if (_shrineTarget != null || Target != null)
        {
            return;
        }

        CUnitManager candidate = IsTargetValid(target, spawnVersion, DetectionRange) ? target : null;

        if (_unit.Role == EUnitNavigationRole.Enemy && Time.time >= _retryPostAt)
        {
            bool retained = HasPost;
            CRecruitmentBuilding post = retained ? _postTarget :
                CRecruitmentBuilding.NearestEnemyPost(transform.position, _unit.TeamId, DetectionRange);

            if (post != null)
            {
                candidate = PreferDefender(post, candidate);

                if (candidate == null)
                {

                    if (!retained)
                    {
                        _postTarget = post;
                        _aimReadyAt = Time.time + _weapon.AimDelay;
                    }

                    return;
                }

                if (retained)
                {
                    _unit.Navigation.CancelPursuit();
                    _outsideUntil = 0f;
                    ResetProgress(Time.time);
                    _nextRepath = Time.time;
                }

            }

        }

        if (candidate != null)
        {
            _postTarget = null;
            Target = candidate;
            _targetVersion = candidate.SpawnVersion;
            _aimReadyAt = Time.time + _weapon.AimDelay;
        }

    }

    private bool IsTargetValid(CUnitManager target, int spawnVersion, float range)
    {
        return target != null && target.IsAlive && target.isActiveAndEnabled && target.IsRegistered &&
            target.SpawnVersion == spawnVersion && target.TeamId != _unit.TeamId &&
            (_unit.Role != EUnitNavigationRole.Leader || range <= _weapon.MaximumRange ||
                CNavigationScheduler.PlanarDistanceSquared(transform.position, target.transform.position) <= _weapon.MaximumRange * _weapon.MaximumRange ||
                InPursuitArea(target.transform.position)) &&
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
                ResetProgress(now);
                _nextRepath = now;
                break;
        }

        _unit.Animation?.PlayWeaponState(state, immediate: immediateAnimation);
    }
}
