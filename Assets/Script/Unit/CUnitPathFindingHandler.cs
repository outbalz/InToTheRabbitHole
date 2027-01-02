using System.Collections.Generic;
using UnityEngine;

public enum EUnitNavigationRole { Leader, Support, Enemy }

public class CUnitPathFindingHandler : MonoBehaviour
{
#if UNITY_EDITOR
    internal Stack<int> FilmPath => _path;
    internal IReadOnlyList<int> FilmTrail => _trail;
    internal IReadOnlyList<int> FilmSteps => _waypoints;
    internal int FilmStepIndex => Mathf.Max(0, _nextWaypoint - 1);
    internal int FilmNext => _reservedCell;
    internal int FilmGoal => _moveGoal;
    internal int FilmSlot => _settledFormationGoal;
    internal int FilmFieldGoal => _fieldGoal;
    internal int FilmDirection(int cell) => _flow != null && cell < _flow.Length ? _flow[cell] : -1;
    internal Vector3? FilmReserve => _reserveMove ? _assemblyPoint : null;
#endif
    private const int StraightLookAhead = 8;
    private const int ObjectiveLookAhead = 3;

    [SerializeField] private Transform _targetTransform;
    [SerializeField, Range(1, 8)] private int _formationPairsPerRow = 3;
    [SerializeField, Min(1)] private int _formationSideSpacing = 2;

    private CUnitManager _unit;
    private CUnitMovementCotroller _unitMovementController;
    private readonly Stack<int> _path = new Stack<int>();
    private readonly int[] _straightCandidates = new int[StraightLookAhead];
    private readonly List<int> _transitClaims = new List<int>();
    private readonly List<int> _waypoints = new List<int>();
    private int _nextWaypoint;
    private readonly List<CUnitManager> _supports = new List<CUnitManager>();
    private readonly List<int> _followRoute = new List<int>(10);
    private readonly List<int> _trail = new List<int>();
    private CUnitManager _formationLeader;
    private int _formationSlot = -1;
    private int _settledFormationAnchor = -1;
    private int _settledFormationGoal = -1;
    private bool _hasReservedFormationGoal;
    private Vector2Int _heading;
    private float _nextFormationCheck;
    private CNavigationScheduler _navigation;
    private int _pathVersion, _fieldVersion;
    private int[] _flow;
    private int _fieldGoal = -1;
    private bool _fieldPending;
    private int _occupiedCell = -1;
    private int _positionCell = -1;
    private int _reservedCell = -1;
    private int _moveGoal = -1;
    private int _guardCell = -1;
    private bool _engaged;
    private bool _marchingToObjective;
    private Vector3? _returnPosition;
    private Vector3? _constructionDestination;
    private bool _manualMove;
    private Vector3? _leaderOrder;
    private float _blockedSince;
    private float _retryOrderAt;
    private bool _regrouping;
    private float _nextRegroupDetour;
    private float _defendAt;
    private bool _regroupBlocked;
    internal bool DefendingWhileBlocked => _regroupBlocked && _reservedCell < 0 && !HasPriorityMove;
    internal bool FightingThroughOrder => !_constructionDestination.HasValue && _leaderOrder.HasValue && _blockedSince > 0f &&
        Time.time - _blockedSince >= 0.45f;
    internal bool Regrouping => _regrouping;
    internal bool FallingBehind => _unit.Role == EUnitNavigationRole.Support && _unit.Leader is CUnitManager leader &&
        CNavigationScheduler.PlanarDistanceSquared(transform.position, leader.transform.position) > 36f;
    private float _retryReturnAt;
    private bool _pursuitMove;
    private float _nextLeaderRetry;
    private float _nextObjectiveCheck;
    private Vector3 _marchAnchor;
    private float _marchBlockedUntil;
    private bool CanPassRanks => _unit.Role == EUnitNavigationRole.Enemy && _unit.Stats.Milestone &&
        !_unit.Rallying && !_unit.Retreating && !_unit.AttackLogged && Time.time >= _marchBlockedUntil;
    private bool _straightMoving;
    private CapsuleCollider _capsule;
    internal float OccupancyRadius { get; private set; }
    internal int PathStart => _reservedCell >= 0 ? _reservedCell : _occupiedCell;
    internal int OccupiedCell => _occupiedCell;
    internal bool IsSettled => _moveGoal < 0 && _reservedCell < 0 && _path.Count == 0;
    internal Vector3 CommandPoint { get; private set; }
    private Vector3? _encounterOrigin;
    private Vector3 _assemblyPoint;
    private bool _reserveMove;
    internal bool AtReservePoint => _reserveMove &&
        CNavigationScheduler.PlanarDistanceSquared(transform.position, _assemblyPoint) <= 16f;
    private CRecruitmentBuilding _temporaryPost;
    private float _joinUntil;
    private SOSettlementRules.CFrontLine _joinRules;
    private Vector3? _transferGoal;
    internal bool Joining => _joinRules != null;

    internal void BeginJoin(SOSettlementRules.CFrontLine rules, Vector3? transferGoal = null)
    {
        _joinRules = rules;
        _transferGoal = transferGoal;
        _joinUntil = Time.time + (rules?.Sprint ?? 0);
    }

    private void EndJoin()
    {
        if (_joinRules == null)
        {
            return;
        }

        _joinRules = null;
        _transferGoal = null;

        if (_unitMovementController != null)
        {
            _unitMovementController.MarchMultiplier = 1f;
        }
    }

    private void UpdateJoin()
    {
        Vector3? goal = _transferGoal ?? _unit.Leader?.transform.position ??
            _unit.AssignedOutpost?.transform.position ?? _unit.WaitingHall?.DefensePost?.transform.position;

        if (!goal.HasValue || Time.time >= _joinUntil ||
            CNavigationScheduler.PlanarDistanceSquared(transform.position, goal.Value) <= _joinRules.Arrival * _joinRules.Arrival)
        {
            if (_unit.Leader != null && !_transferGoal.HasValue && goal.HasValue &&
                CNavigationScheduler.PlanarDistanceSquared(transform.position, goal.Value) <= _joinRules.Arrival * _joinRules.Arrival)
            {
                _unit.Stats.FirstSquadArrival(_unit.Leader);
                _unit.Leader.Stats.StudyJoined(_unit);
            }

            EndJoin();
            return;
        }

        _unitMovementController.MarchMultiplier = 1 + _joinRules.Speed * .01f;
    }


    internal void ReserveMove(Vector3 point)
    {

        if (_constructionDestination.HasValue || (_reserveMove && _assemblyPoint == point &&
            (_returnPosition.HasValue || CNavigationScheduler.PlanarDistanceSquared(transform.position, point) <= 16f)))
        {
            return;
        }

        _reserveMove = true;
        AssembleAt(point);
    }

    internal void EndReserveMove()
    {
        if (_transferGoal.HasValue)
        {
            EndJoin();
        }


        if (_reserveMove)
        {
            _reserveMove = false;
            _returnPosition = null;

            if (!_constructionDestination.HasValue)
            {
                ClearRoute();
            }

        }

    }
    internal Vector3 PursuitOrigin => AttackMoving ? _encounterOrigin ?? transform.position : CommandPoint;

    internal void AssembleAt(Vector3 point)
    {
        ResetSupportWait();
        ClearRoute();
        _assemblyPoint = point;
        _returnPosition = point;
        _retryReturnAt = 0;
    }

    private Vector3? _attackDestination;
    internal bool AttackMoving => !_constructionDestination.HasValue && _attackDestination.HasValue;
    internal float HoldStarted { get; private set; }
    internal bool HoldingGround { get; private set; }
    internal bool HasPriorityMove => _leaderOrder.HasValue || _manualMove || _constructionDestination.HasValue;
    internal Vector3? ConstructionDestination => _constructionDestination;
    internal void RequestEnemySearch(float range, int ticket) => _navigation?.EnqueueTargetSearch(_unit, range, ticket);
    internal void InitializeFormation(SOUnitDefinition definition)
    {
        CommandPoint = transform.position;
        _encounterOrigin = null;
        _westWidth = 0f;


        foreach (CUnitManager support in _supports)
        {

            if (support != null)
            {
                support.Navigation.ClearSettledFormation();
                support.Navigation._formationLeader = null;
                support.Navigation._formationSlot = -1;
            }

        }

        _supports.Clear();
        _formationPairsPerRow = definition.FormationPairsPerRow;
        _formationSideSpacing = definition.FormationSideSpacing;
    }

    private void Awake()
    {
        _unit = GetComponent<CUnitManager>();
        _unitMovementController = _unit != null ? _unit.Movement : null;
        _capsule = GetComponent<CapsuleCollider>();

        if (_unitMovementController == null)
        {
            Debug.LogError("A unit manager with a movement controller is required.", this);
            enabled = false;
        }

    }

    private void OnEnable()
    {

        if (_unitMovementController != null)
        {
            _unitMovementController.OnReachTargetPos += OnArrival;
            _unitMovementController.OnPositionChanged += OnPositionChanged;
            BindGrid();
        }

    }

    private void OnDisable()
    {
        // Grid ownership and movement callbacks must be released on every pool return.
        EndJoin();
        _temporaryPost = null;
        _reserveMove = false;
        _attackDestination = null;
        HoldingGround = false;
        _engaged = false;
        _returnPosition = null;
        _constructionDestination = null;
        _marchingToObjective = false;
        LeaveFormation();

        if (_unitMovementController != null)
        {
            _unitMovementController.OnReachTargetPos -= OnArrival;
            _unitMovementController.OnPositionChanged -= OnPositionChanged;
        }

        UnbindGrid();
    }

    private void ResetNavigation()
    {
        _pathVersion++;
        _fieldVersion++;
        _leaderOrder = null;
        _regrouping = false;
        ResetSupportWait();
        _fieldPending = false;
        _fieldGoal = -1;
        _flow = null;
        _path.Clear();
        ClearMoveGoal();
        _guardCell = -1;
        ClearSettledFormation();
        _nextLeaderRetry = 0f;
        _nextObjectiveCheck = 0f;
        _marchAnchor = transform.position;
        _marchBlockedUntil = Time.time + 2f;
        _trail.Clear();
        _heading = Vector2Int.zero;
        _nextFormationCheck = 0f;
        _retryReturnAt = 0f;
    }

    private void UnbindGrid()
    {

        if (_reservedCell >= 0 && _unitMovementController != null)
        {
            _unitMovementController.StopMoving();
        }

        _navigation?.ReleaseTransit(_transitClaims);
        _pendingPush = 0;
        _navigation?.ReleaseStop(_unit, _reservedCell >= 0 ? _reservedCell : _occupiedCell);
        _navigation?.RemoveUnitPosition(_unit);
        ResetNavigation();
        _occupiedCell = -1;
        _positionCell = -1;
        _reservedCell = -1;
        IsBeingPushed = false;
        _straightMoving = false;
        _waypoints.Clear();
        _navigation = null;
    }

    internal Vector3? PrepareForGridRebuild(CNavigationScheduler oldNavigation)
    {

        if (_navigation != oldNavigation)
        {
            return null;
        }

        Vector3? destination = _leaderOrder ?? (_manualMove && _moveGoal >= 0 ? _navigation.Position(_moveGoal) : (Vector3?)null);
        UnbindGrid();
        return destination;
    }

    internal void ResumeAfterGridRebuild()
    {

        if (isActiveAndEnabled && _unitMovementController != null && _unit.isActiveAndEnabled)
        {
            BindGrid();
        }

    }

    internal void RestoreMoveAfterGridRebuild(Vector3 destination)
    {
        RequestMove(destination, AttackMoving);
    }

    private bool BindGrid()
    {
        CNavigationScheduler current = CPathableGridHandler.HasInstance ? CPathableGridHandler.Instance.Navigation : null;

        if (_navigation != current)
        {
            UnbindGrid();
            _navigation = current;
        }

        if (current == null)
        {
            return false;
        }

        if (_occupiedCell < 0)
        {
            OccupancyRadius = GetMovementRadius();
            _occupiedCell = current.Register(_unit);

            if (_occupiedCell < 0)
            {
                Debug.LogWarning("No free walkable cell for this unit. Spawn cancelled.", this);
                gameObject.SetActive(false);
                return false;
            }

            transform.position = current.Position(_occupiedCell);
            _positionCell = current.UpdateUnitPosition(_unit, _positionCell);
        }

        return true;
    }

    [ContextMenu("Find Path")]
    private void FindPath()
    {

        if (_targetTransform != null)
        {
            RequestMove(_targetTransform.position);
        }

    }

    private void HaltTransit()
    {
        if (_reservedCell < 0)
        {
            return;
        }

        int here = _navigation.Cell(transform.position);

        // Keep the existing reservation until arrival if this cell cannot be occupied safely.
        if (!_navigation.TryHalt(_unit, _reservedCell, here))
        {
            return;
        }

        _unitMovementController.StopMoving();
        _navigation.ReleaseTransit(_transitClaims);
        _waypoints.Clear();
        _occupiedCell = here;
        _reservedCell = -1;
        IsBeingPushed = false;
        _straightMoving = false;
        _positionCell = _navigation.UpdateUnitPosition(_unit, _positionCell);
    }

    internal void HoldGround()
    {
        if (!_unit.CanBeSelected || !BindGrid())
        {
            return;
        }

        CommandPoint = transform.position;
        _encounterOrigin = null;
        HoldStarted = Time.time;
        HoldingGround = true;
        _attackDestination = null;
        _leaderOrder = null;
        _returnPosition = null;
        _constructionDestination = null;
        _engaged = false;
        _blockedSince = 0;
        ClearRoute();
        HaltTransit();
    }

    internal void RequestMove(Vector3 destination, bool attackMove = false)
    {

        if (!isActiveAndEnabled || (_unit.Role != EUnitNavigationRole.Leader && !_unit.Retreating && !_unit.Rallying && !_unit.IsMedic) || !BindGrid())
        {
            return;
        }

        _unit.Stats.AttackOrder(attackMove);
        HoldingGround = false;
        _attackDestination = null;
        _engaged = false;
        _returnPosition = null;
        _constructionDestination = null;
        ClearRoute();
        _leaderOrder = null;
        _blockedSince = 0f;

        if (_unit.Retreating)
        {
            // Keep the combat cell for targeting, but no longer reserve space in the crowd.
            _unitMovementController.StopMoving();
            _navigation.ReleaseTransit(_transitClaims);
            _navigation.ReleaseStop(_unit, PathStart);
            _reservedCell = -1;
            IsBeingPushed = false;
            _straightMoving = false;
            _waypoints.Clear();
            _pendingPush = 0f;
            int here = _navigation.Cell(transform.position);

            if (here >= 0)
            {
                _occupiedCell = here;
            }

            _moveGoal = _navigation.WithdrawalGoal(_occupiedCell, destination);

            if (_moveGoal >= 0 && _moveGoal != _occupiedCell)
            {
                _manualMove = true;
                QueueMove();
            }
            else
            {
                ClearMoveGoal();
            }

            return;
        }

        int requested = _navigation.Cell(destination);

        // A new building may have covered the rally point during the respawn delay.
        if (attackMove && !_navigation.CanReach(PathStart, requested))
        {
            requested = _navigation.ClaimReturnGoal(_unit, destination, PathStart);

            if (requested < 0)
            {
                return;
            }

            _navigation.ReleaseGoal(_unit, requested);
            destination = _navigation.Position(requested);
        }

        CommandPoint = destination;
        _encounterOrigin = null;

        if (_unit.Role == EUnitNavigationRole.Leader && !_unit.Rallying && !_unit.Retreating &&
            _navigation.CanReach(PathStart, requested))
        {
            if (attackMove)
            {
                _attackDestination = destination;
            }

            _leaderOrder = destination;
            PlanLeaderOrder(requested);
            return;
        }

        _moveGoal = requested >= 0 ? _navigation.ClaimGoal(_unit, requested, PathStart) :
            _navigation.ClaimReturnGoal(_unit, destination, PathStart);

        if (_reservedCell < 0 && _moveGoal == _occupiedCell)
        {
            ClearMoveGoal();
        }

        if (_moveGoal >= 0)
        {
            _manualMove = true;
            QueueMove();
        }

    }

    private void PlanLeaderOrder(int requested)
    {
        ClearRoute();
        _manualMove = true;
        _retryOrderAt = Time.time + 0.6f;
        _moveGoal = _navigation.ClaimGoal(_unit, requested, PathStart, expand: true);

        if (_moveGoal < 0 || _moveGoal == PathStart)
        {
            FinishOrderLeg();
            return;
        }

        QueueMove();
    }

    private void FinishOrderLeg()
    {
        ClearMoveGoal();

        if (_constructionDestination.HasValue || !_leaderOrder.HasValue)
        {
            return;
        }

        // Arrival at a staging cell outside the normal 2 m tolerance is temporary.
        if (CNavigationScheduler.PlanarDistanceSquared(_navigation.Position(PathStart), _leaderOrder.Value) <= 4f)
        {
            _leaderOrder = null;
            _attackDestination = null;
            _blockedSince = 0f;
            return;
        }

        _manualMove = true;

        if (_blockedSince == 0f)
        {
            _blockedSince = Time.time;
        }
    }

    internal void EndRally()
    {
        _unit.Rallying = false;

        if (_manualMove && !_unit.Retreating)
        {
            ClearRoute();
        }

    }

    internal bool RequestConstructionClearance(Vector3 destination, bool immediate)
    {
        if (!isActiveAndEnabled || !BindGrid())
        {
            return false;
        }

        if (immediate)
        {
            int landing = _navigation.Cell(destination);

            // During transit the endpoint owns the stop, not the cell under the model.
            if (!_navigation.CanReach(PathStart, landing) || !_navigation.TryHalt(_unit, PathStart, landing))
            {
                return false;
            }

            _unitMovementController.StopMoving();
            _navigation.ReleaseTransit(_transitClaims);
            _waypoints.Clear();
            _pendingPush = 0;
            _reservedCell = -1;
            _occupiedCell = landing;
            _straightMoving = false;
            IsBeingPushed = false;
            transform.position = _navigation.Position(landing);
            _positionCell = _navigation.UpdateUnitPosition(_unit, _positionCell);
        }

        if (immediate || _constructionDestination != destination)
        {
            _engaged = false;
            ClearSettledFormation();
            ClearRoute();
            _constructionDestination = destination;
            _blockedSince = 0;

            if (!immediate)
            {
                HaltTransit();
            }
        }

        return true;
    }

    internal void ReleaseConstructionClearance()
    {
        if (_constructionDestination.HasValue)
        {
            if (HoldingGround)
            {
                CommandPoint = transform.position;
            }

            _constructionDestination = null;
            ClearRoute();
            _retryOrderAt = 0;
        }
    }

    internal bool TryLeaveQueue(Vector3 target, float attackRange)
    {
        if (_reservedCell >= 0 || _occupiedCell < 0 || _navigation == null || HasPriorityMove)
        {
            return false;
        }

        // Prefer an exposed opponent already in range over moving deeper into the crowd.
        float nearest = attackRange * attackRange;
        CUnitManager alternate = null;

        foreach (CUnitManager other in _navigation.RegisteredUnits)
        {
            if (other.TeamId == _unit.TeamId || !other.IsAlive)
            {
                continue;
            }

            float distance = CNavigationScheduler.PlanarDistanceSquared(transform.position, other.transform.position);

            if (distance <= nearest && other.Navigation._positionCell >= 0 &&
                _navigation.HasClearLine(_occupiedCell, other.Navigation._positionCell))
            {
                nearest = distance;
                alternate = other;
            }
        }

        if (alternate != null && _unit.Combat.TryEngagePursuitBlocker(alternate))
        {
            return true;
        }

        return TryShortDetour(target);
    }

    private bool TryShortDetour(Vector3 target)
    {
        int step = _navigation.ReserveQueueExit(_unit, _occupiedCell, target, _waypoints, _transitClaims, CanPassRanks);

        if (step < 0)
        {
            return false;
        }

        ClearRoute();
        _straightMoving = false;
        _reservedCell = step;
        _nextWaypoint = 1;
        _unitMovementController.MoveTo(_navigation.Position(_waypoints[0]));
        _unit.Combat.RefreshPursuitPath();
        return true;
    }

    internal int PursuitGoal => _pursuitMove ? _moveGoal : -1;

    internal void ResumeMarch()
    {
        _returnPosition = null;
        _marchingToObjective = true;
        CancelPursuit();
    }

    internal bool RequestPursuit(Vector3 target, float range, int excluded = -1)
    {

        if (HoldingGround || !_engaged || !isActiveAndEnabled || !BindGrid())
        {
            return false;
        }

        if (_pursuitMove && _moveGoal != excluded && _navigation.IsUsablePursuitGoal(_unit, _moveGoal, target, range))
        {
            return true;
        }

        // Plan from the reserved landing cell while the current leg is still in motion.
        int start = PathStart;

        if (CNavigationScheduler.PlanarDistanceSquared(_navigation.Position(start), target) <= range * range)
        {
            return true;
        }

        int goal = _navigation.ClaimPursuitGoal(_unit, start, target, range, excluded);

        if (goal < 0)
        {
            return false;
        }

        ClearRoute();
        _moveGoal = goal;
        _pursuitMove = true;
        QueueMove();
        return true;
    }

    internal void CancelPursuit()
    {

        if (!_pursuitMove)
        {
            return;
        }

        ClearRoute();
    }

    internal void SetEngaged(bool engaged)
    {
        if (_engaged == engaged || _navigation == null || HoldingGround || (HasPriorityMove && !AttackMoving))
        {
            return;
        }

        if (AttackMoving)
        {
            _encounterOrigin = engaged ? transform.position : (Vector3?)null;
            _leaderOrder = null;
            _blockedSince = 0;

            if (engaged)
            {
                HaltTransit();
            }
        }
        else if (engaged && !_returnPosition.HasValue && !_marchingToObjective)
        {
            _returnPosition = _unit.Role == EUnitNavigationRole.Leader ? CommandPoint :
                _moveGoal >= 0 ? _navigation.Position(_moveGoal) : transform.position;
        }

        _engaged = engaged;
        _retryReturnAt = 0f;
        ClearRoute();
    }

    private void ClearRoute()
    {
        _pathVersion++;
        _path.Clear();
        _nextLeaderRetry = 0f;
        ClearMoveGoal();
    }

    private void ReturnAfterEngagement(Vector3 destination)
    {
        AdvancePath();

        if (_moveGoal >= 0 || Time.time < _retryReturnAt)
        {
            return;
        }

        _retryReturnAt = Time.time + 0.35f;
        _moveGoal = _navigation.ClaimReturnGoal(_unit, destination, _occupiedCell);

        if (_moveGoal == _occupiedCell)
        {
            ClearMoveGoal();
            _returnPosition = null;
        }
        else if (_moveGoal >= 0)
        {
            QueueMove();
        }
    }

    private void QueueMove()
    {

        foreach (CUnitManager support in _supports)
        {

            if (support != null)
            {
                support.Navigation.ClearSettledFormation();
            }

        }

        Queue(ENavigationSearch.LeaderPath, _pathVersion, _moveGoal);
    }

    internal void ResetFollowing()
    {
        EndJoin();
        _temporaryPost = null;
        _reserveMove = false;
        _engaged = false;
        _returnPosition = null;
        LeaveFormation();
        ResetNavigation();
    }

    private void Update()
    {

        // Keep normal queue delays. Only release a boss that cannot make progress before combat.
        if (_unit.Role == EUnitNavigationRole.Enemy && _unit.Stats.Milestone && !_unit.AttackLogged &&
            (_unit.Rallying || CNavigationScheduler.PlanarDistanceSquared(transform.position, _marchAnchor) >= 0.5625f))
        {
            _marchAnchor = transform.position;
            _marchBlockedUntil = Time.time + 2f;
        }

        if (_unit.Role == EUnitNavigationRole.Support)
        {
            if (Joining)
            {
                UpdateJoin();
            }

            _regrouping = _unit.Leader is CUnitManager leaderUnit &&
                CNavigationScheduler.PlanarDistanceSquared(transform.position, leaderUnit.transform.position) >
                (_regrouping ? 25f : 100f);

            if (_reservedCell >= 0 || HasPriorityMove)
            {
                ResetSupportWait();
            }
        }

        if (!BindGrid() || _reservedCell >= 0)
        {
            return;
        }

        // Temporarily yield even under a hold or move order. Keep the order for release.
        if (_constructionDestination is Vector3 clearance)
        {
            AdvancePath();

            if (_reservedCell < 0 && _moveGoal < 0 &&
                _navigation.TryClaimConstructionGoal(_unit, clearance, _occupiedCell, out int constructionGoal))
            {
                _moveGoal = constructionGoal;
                QueueMove();
            }

            return;
        }

        if (HoldingGround)
        {
            return;
        }

        if (!_engaged && !_leaderOrder.HasValue && !_constructionDestination.HasValue && _attackDestination is Vector3 resume)
        {
            RequestMove(resume, true);
            return;
        }

        if (_leaderOrder is Vector3 order)
        {
            AdvancePath();

            if (_reservedCell < 0 && Time.time >= _retryOrderAt && (_moveGoal < 0 || FightingThroughOrder))
            {
                PlanLeaderOrder(_navigation.Cell(order));
            }

            return;
        }

        if (_engaged)
        {
            AdvancePath();
            return;
        }

        if (_unit.IsMedic)
        {
            AdvancePath();
            return;
        }

        if (_unit.WaitingHall is CRecruitmentBuilding hall)
        {
            CRecruitmentBuilding post = hall.DefensePost;

            if (post != _temporaryPost)
            {
                ClearRoute();
                _guardCell = -1;
                _returnPosition = null;
                _temporaryPost = post;

                if (post == null)
                {
                    AssembleAt(hall.AssemblyPoint);
                }
            }

            if (post != null)
            {
                UpdateGuardPosition(post);
                return;
            }

            if (_assemblyPoint != hall.AssemblyPoint)
            {
                AssembleAt(hall.AssemblyPoint);
            }
        }

        if (_returnPosition is Vector3 destination)
        {
            ReturnAfterEngagement(destination);

            if (_reserveMove || _unit.WaitingHall != null)
            {
                if (_reservedCell >= 0 || !_returnPosition.HasValue)
                {
                    ResetSupportWait();
                }
                else if (ShouldDetour())
                {
                    TryShortDetour(destination);
                }
            }

            return;
        }

        if (_unit.Role != EUnitNavigationRole.Support)
        {
            AdvancePath();

            if (_unit.Role == EUnitNavigationRole.Enemy && !_unit.Retreating && !_unit.Rallying &&
                IsSettled && _unit.Combat?.CanAdvanceObjective != false)
            {
                AdvanceObjective();
            }

            return;
        }

        if (_unit.AssignedOutpost is CRecruitmentBuilding outpost)
        {
            UpdateGuardPosition(outpost);
            return;
        }

        if (Time.time < _nextFormationCheck)
        {
            return;
        }

        _nextFormationCheck = Time.time + 0.1f;
        bool mustYield = _navigation.MustYieldToLeaderGoal(_unit, _occupiedCell);
        CUnitManager leader = _unit.Leader;

        if (!_unit.IsSupportOf(leader) || !leader.Navigation.BindGrid())
        {
            LeaveFormation();

            if (mustYield)
            {
                TryYieldStop();
            }

            return;
        }

        CUnitPathFindingHandler leaderNavigation = leader.Navigation;
        JoinFormation(leader);
        // A fresh recruit may start on the enemy side of a bottleneck.
        // Keep following every tick, even while firing from a blocked cell.
        // A valid outer rank can be over 6 m away. A fallback wait cell is not a claimed slot.
        bool inPosition = _hasReservedFormationGoal && _settledFormationGoal == _occupiedCell &&
            leaderNavigation.IsSettled && _settledFormationAnchor == leaderNavigation._occupiedCell;

        if (inPosition)
        {
            _regrouping = false;
        }

        bool waitingForSlot = leaderNavigation.IsSettled && _settledFormationAnchor == leaderNavigation._occupiedCell &&
            _settledFormationGoal >= 0 && _settledFormationGoal != _occupiedCell;

        if (mustYield || inPosition || (!FallingBehind && !waitingForSlot))
        {
            ResetSupportWait();
        }
        else if (ShouldDetour())
        {
            if (waitingForSlot && !FallingBehind)
            {
                if (TrySettleNearby(leaderNavigation))
                {
                    return;
                }
            }
            else if (TryRegroupAroundBlocker(leader))
            {
                return;
            }
        }

        int goal = ResolveFormationGoal(leaderNavigation);

        if (mustYield)
        {
            int formationStop = goal >= 0 ? _navigation.LocalStep(_unit, _occupiedCell, goal, OccupancyRadius) : -1;

            if (formationStop < 0 || !TryMoveToStop(formationStop))
            {

                if (goal == _occupiedCell)
                {
                    ClearSettledFormation();
                }

                TryYieldStop();
            }

            return;
        }

        if (!leaderNavigation.IsSettled)
        {
            float gap = CNavigationScheduler.PlanarDistanceSquared(transform.position, leader.transform.position);

            // Keep a firing position during short stops and turns at the front of a column.
            bool frontStopped = leaderNavigation._reservedCell < 0 &&
                (leaderNavigation.FightingThroughOrder || leader.Combat.Target != null);

            if ((frontStopped && gap <= 16f) || (gap <= 12.25f && _unit.Combat.Target != null))
            {
                return;
            }

            if (gap > 12.25f && TryFollowColumn(leaderNavigation))
            {
                return;
            }
        }

        int next = -1;

        if (goal == _occupiedCell)
        {
            return;
        }

        if (goal >= 0)
        {
            Vector2Int offset = _navigation.Coordinates(goal) - _navigation.Coordinates(_occupiedCell);
            int distance = Mathf.Max(Mathf.Abs(offset.x), Mathf.Abs(offset.y));
            Vector2Int leaderOffset = _navigation.Coordinates(leaderNavigation._occupiedCell) - _navigation.Coordinates(_occupiedCell);
            int leaderDistance = Mathf.Max(Mathf.Abs(leaderOffset.x), Mathf.Abs(leaderOffset.y));

            Vector2Int slotOffset = _navigation.Coordinates(goal) - _navigation.Coordinates(leaderNavigation._occupiedCell);
            int formationRadius = Mathf.Max(Mathf.Abs(slotOffset.x), Mathf.Abs(slotOffset.y));

            // A nearby slot can be on the far side of a whole row of houses.
            if (leaderNavigation.IsSettled && (_moveGoal >= 0 || distance > 5 ||
                !_navigation.HasClearLine(_occupiedCell, goal)))
            {
                if (_moveGoal != goal)
                {
                    ClearRoute();
                    _moveGoal = goal;
                    QueueMove();
                }
                else
                {
                    AdvancePath();
                }

                return;
            }

            if ((!FallingBehind || leaderNavigation.IsSettled) && (distance <= 5 || leaderDistance <= formationRadius + 5) &&
                _navigation.HasClearLine(_occupiedCell, goal))
            {
                next = _navigation.LocalStep(_unit, _occupiedCell, goal, OccupancyRadius);
            }

            else
            {
                next = leaderNavigation.FollowerStep(_occupiedCell);
            }

        }

        else
        {
            next = leaderNavigation.FollowerStep(_occupiedCell);
        }

        if (next >= 0 && !TryMoveToStop(next))
        {
            int fallback = _navigation.LocalStep(_unit, _occupiedCell, next, OccupancyRadius);

            if (fallback >= 0)
            {
                TryMoveToStop(fallback);
            }

        }

    }

    private bool TryFollowColumn(CUnitPathFindingHandler leader)
    {
        // Prefer the actual lane around a corner over a shortcut to a shifting wing.
        int anchor = leader._occupiedCell;
        Vector2Int origin = _navigation.Coordinates(_occupiedCell);
        Vector2Int forward = _navigation.Coordinates(anchor) - origin;

        // A distant recruit arriving from the side need not visit the leader's old trail.
        int span = Mathf.Max(Mathf.Abs(forward.x), Mathf.Abs(forward.y));

        if (span > StraightLookAhead && _navigation.HasClearLine(_occupiedCell, anchor))
        {
            int stepLength = Mathf.Min(StraightLookAhead, span - 4);
            int direct = _navigation.WalkableCell(origin + Vector2Int.RoundToInt((Vector2)forward * (stepLength / (float)span)));

            if (direct >= 0 && TryMoveToStop(direct))
            {
                return true;
            }
        }

        for (int i = leader._trail.Count - 2; i >= 0; i--)
        {
            int cell = leader._trail[i];
            Vector2Int delta = _navigation.Coordinates(cell) - origin;

            if (delta.sqrMagnitude <= 64 && (delta.x * forward.x + delta.y * forward.y) > 0 &&
                (forward - delta).sqrMagnitude < forward.sqrMagnitude && TryMoveToStop(cell))
            {
                return true;
            }
        }

        // Retain the intervening flow cells so a bend or an occupied landing
        // does not discard the whole move. Terrain, enemy and stop checks still apply.
        leader.RefreshFollowField(anchor);

        if (leader._flow == null || leader._fieldGoal < 0 ||
            (_navigation.Coordinates(leader._fieldGoal) - _navigation.Coordinates(anchor)).sqrMagnitude > 16)
        {
            return false;
        }

        _followRoute.Clear();
        int step = _occupiedCell;

        for (int i = 0; i < 10; i++)
        {
            int next = leader._flow[step];

            if (next < 0 || next == step || next == anchor || next == leader._fieldGoal)
            {
                break;
            }

            _followRoute.Add(next);
            step = next;
        }

        for (int i = _followRoute.Count - 1; i >= 0; i--)
        {
            if (TryMoveToStop(_followRoute[i], _followRoute))
            {
                return true;
            }
        }

        return false;
    }

    private void ResetSupportWait()
    {
        _defendAt = 0f;
        _nextRegroupDetour = 0f;
        _regroupBlocked = false;
    }

    // Keep retrying the original route while firing. Only detour if there is no target in range.
    private bool ShouldDetour()
    {
        float now = Time.time;

        if (_defendAt == 0f)
        {
            _defendAt = now + 0.5f;
            _nextRegroupDetour = now + 1.5f;
        }

        _regroupBlocked = now >= _defendAt;

        if (now < _nextRegroupDetour || _unit.Combat != null && _unit.Combat.CanDefendInPlace)
        {
            return false;
        }

        _nextRegroupDetour = now + 0.5f;
        return true;
    }

    private bool TryRegroupAroundBlocker(CUnitManager leader)
    {
        if (_settledFormationGoal == _occupiedCell)
        {
            ClearSettledFormation();
        }

        return TryShortDetour(leader.transform.position);
    }

    // A crowded lane can block a squad member even inside the regroup radius.
    // Only adopt a reachable, unclaimed stop on the same side of the buildings.
    private bool TrySettleNearby(CUnitPathFindingHandler leader)
    {
        int anchor = leader._occupiedCell;
        int stop = _navigation.FindStopNear(_unit, _occupiedCell, _occupiedCell, 3, anchor);

        if (stop < 0 || stop == _settledFormationGoal ||
            CNavigationScheduler.PlanarDistanceSquared(_navigation.Position(stop), leader.transform.position) > 36f ||
            _navigation.MustYieldToLeaderGoal(_unit, stop, includeSettledLeaders: true))
        {
            return false;
        }

        if (stop != _occupiedCell && (!_navigation.HasClearLine(_occupiedCell, stop) || !TryMoveToStop(stop)))
        {
            return false;
        }

        ClearSettledFormation();
        ResetSupportWait();
        _settledFormationAnchor = anchor;
        _settledFormationGoal = _navigation.ClaimFormationGoal(_unit, stop, _occupiedCell, 0, anchor);
        _hasReservedFormationGoal = _settledFormationGoal >= 0;
        return true;
    }

    private void JoinFormation(CUnitManager leader)
    {

        if (_formationLeader == leader)
        {
            return;
        }

        LeaveFormation();
        _formationLeader = leader;
        List<CUnitManager> supports = leader.Navigation._supports;
        _formationSlot = supports.IndexOf(null);

        if (_formationSlot < 0)
        {
            _formationSlot = supports.Count;
            supports.Add(_unit);
        }

        else
        {
            supports[_formationSlot] = _unit;
        }

    }

    private void UpdateGuardPosition(CRecruitmentBuilding outpost)
    {
        if (_navigation.MustYieldToLeaderGoal(_unit, _occupiedCell))
        {
            _pathVersion++;
            _path.Clear();
            ClearMoveGoal();
            _guardCell = -1;
            TryYieldStop();
            return;
        }

        if (_moveGoal >= 0)
        {
            AdvancePath();
            return;
        }

        if (_occupiedCell == _guardCell || Time.time < _nextFormationCheck)
        {
            return;
        }

        _nextFormationCheck = Time.time + 0.4f;
        int candidate = outpost.GuardCell(_navigation, _unit, _occupiedCell);

        if (candidate < 0 || candidate == _occupiedCell)
        {
            _guardCell = candidate;
            return;
        }

        _moveGoal = _navigation.ClaimGoal(_unit, candidate, _occupiedCell);

        if (_moveGoal >= 0)
        {
            _guardCell = _moveGoal;
            Queue(ENavigationSearch.LeaderPath, ++_pathVersion, _moveGoal);
        }
    }

    private void LeaveFormation()
    {
        ClearSettledFormation();

        if (_formationLeader != null)
        {
            List<CUnitManager> supports = _formationLeader.Navigation._supports;
            supports[_formationSlot] = null;

            while (supports.Count > 0 && supports[supports.Count - 1] == null)
            {
                supports.RemoveAt(supports.Count - 1);
            }

        }

        _formationLeader = null;
        _formationSlot = -1;
        _regrouping = false;
        ResetSupportWait();
    }

    private int ResolveFormationGoal(CUnitPathFindingHandler leader)
    {

        if (!leader.IsSettled)
        {
            ClearSettledFormation();
            int movingGoal = leader.FormationGoal(_formationSlot);
            return movingGoal >= 0 ? _navigation.FindStopNear(_unit, movingGoal, _occupiedCell, 2, leader._occupiedCell) : -1;
        }

        if (_settledFormationAnchor == leader._occupiedCell &&
            !_navigation.MustYieldToLeaderGoal(_unit, _settledFormationGoal, includeSettledLeaders: true))
        {
            return _settledFormationGoal;
        }

        ClearSettledFormation();
        _settledFormationAnchor = leader._occupiedCell;
        int requested = leader.FormationGoal(_formationSlot);
        int reserved = _navigation.ClaimFormationGoal(_unit, requested, _occupiedCell, 2, leader._occupiedCell);
        _hasReservedFormationGoal = reserved >= 0;
        _settledFormationGoal = _hasReservedFormationGoal ? reserved : _occupiedCell;
        return _settledFormationGoal;
    }

    private void ClearSettledFormation()
    {
        if (_settledFormationGoal >= 0 && _moveGoal == _settledFormationGoal && !_manualMove &&
            !_constructionDestination.HasValue && !_pursuitMove)
        {
            ClearRoute();
        }

        _navigation?.ReleaseFormationGoal(_unit, _settledFormationGoal);
        // Moving leaders refresh their slots every tick. Preserve the blocked timer until actual movement.
        _hasReservedFormationGoal = false;
        _settledFormationAnchor = -1;
        _settledFormationGoal = -1;
    }

    private int FormationGoal(int slot)
    {
        Vector2Int origin = _navigation.Coordinates(_occupiedCell);
        Vector2Int forward = _heading;

        if (forward == Vector2Int.zero)
        {
            Vector3 facing = transform.forward;
            forward = Mathf.Abs(facing.x) > Mathf.Abs(facing.z)
                ? new Vector2Int(facing.x >= 0f ? 1 : -1, 0)
                : new Vector2Int(0, facing.z >= 0f ? 1 : -1);
        }

        Vector2Int right = new Vector2Int(forward.y, -forward.x);
        int pair = slot / 2;
        int pairsPerRow = Mathf.Max(1, _formationPairsPerRow);
        Vector2 forwardAxis = ((Vector2)forward).normalized;
        Vector2 rightAxis = ((Vector2)right).normalized;
        Vector2 rowOffset = -forwardAxis * (1 + 2 * (pair / pairsPerRow));
        int lateral = (1 + pair % pairsPerRow) * Mathf.Max(1, _formationSideSpacing);
        int signedLateral = slot % 2 == 0 ? -lateral : lateral;
        int wingCell = _navigation.WalkableCell(origin + Vector2Int.RoundToInt(rowOffset + rightAxis * signedLateral));
        Vector2Int adjacentSide = Vector2Int.RoundToInt(rightAxis);
        bool hasWidth = _navigation.WalkableCell(origin - adjacentSide) >= 0 &&
            _navigation.WalkableCell(origin + adjacentSide) >= 0;

        if (hasWidth && wingCell >= 0)
        {
            return wingCell;
        }

        // The trail contains previously vacated cells in travel order.
        int trailIndex = _trail.Count - 2 - slot;
        return trailIndex >= 0 ? _trail[trailIndex] :
            _navigation.WalkableCell(origin - Vector2Int.RoundToInt(forwardAxis * (slot + 2)));
    }

    private void RefreshFollowField(int goal)
    {
        if (goal != _fieldGoal && !_fieldPending)
        {
            _fieldPending = true;
            Queue(ENavigationSearch.FlowField, _fieldVersion, goal);
        }
    }

    private int FollowerStep(int cell)
    {
        int goal = _occupiedCell;

        if (goal < 0 || goal == cell)
        {
            return -1;
        }

        RefreshFollowField(goal);

        if (_flow == null)
        {
            return -1;
        }

        int next = -1;

        for (int i = 0; i < 5; i++)
        {
            int step = _flow[cell];

            if (step < 0 || step == goal || step == cell)
            {
                break;
            }

            next = step;
            cell = step;
        }

        return next;
    }

    private float _westWidth, _westOffset;

    internal void SetWestLane(float width, int slot)
    {
        _westWidth = Mathf.Clamp(width, 0f, 11f);
        // Alternate slots across seven lanes, including small reinforcement groups.
        _westOffset = (slot * 3 % 7) / 6f - .5f;
    }

    // BattleMap world X decreases from the west gate towards the shrine.
    // Each cross section has its own clear width around the cliff.
    private bool TryWestLane()
    {
        if (_westWidth <= 0f)
        {
            return false;
        }

        Vector3 p = _navigation.Position(_occupiedCell);
        if (p.x <= 43f)
        {
            return false;
        }

        (float x, float center, float clearance) = p.x switch
        {
            > 101f => (101f, 23.5f, 9f),
            > 87f => (87f, 28f, 10f),
            > 78f => (78f, 33.5f, 9f),
            > 73f => (73f, 38.5f, 7f),
            > 68f => (68f, 42.5f, 9f),
            _ => (p.x > 64f ? 64f : p.x - 3f, 44.5f, 11f)
        };
        float z = center + _westOffset * Mathf.Min(clearance, _westWidth);
        Vector3 direction = new Vector3(-Mathf.Max(1f, p.x - x), 0f, z - p.z).normalized;
        for (int step = ObjectiveLookAhead; step > 0; step--)
        {
            int cell = _navigation.Cell(p + direction * (_navigation.CellSize * step));
            if (cell >= 0 && _navigation.HasClearLine(_occupiedCell, cell) && TryMoveToStop(cell))
            {
                return true;
            }
        }

        // Buildings and blocked terrain still force a normal path search.
        return false;
    }

    private void AdvanceObjective()
    {

        if (Time.time < _nextObjectiveCheck)
        {
            return;
        }

        _nextObjectiveCheck = Time.time + 0.1f;

        if (TryWestLane())
        {
            _marchingToObjective = true;
            return;
        }

        int count = 0;
        int cell = _occupiedCell;

        while (count < ObjectiveLookAhead)
        {
            int next = _navigation.ObjectiveStep(cell);

            if (next < 0 || next == cell)
            {
                break;
            }

            _straightCandidates[count++] = next;
            cell = next;
        }

        _marchingToObjective = count > 0;

        for (int i = count - 1; i >= 0; i--)
        {

            if (TryMoveToStop(_straightCandidates[i]))
            {
                return;
            }

        }

        if (count > 0)
        {
            if (CanPassRanks)
            {
                int beyond = cell;

                for (int i = count; i < 10; i++)
                {
                    int next = _navigation.ObjectiveStep(beyond);

                    if (next < 0 || next == beyond)
                    {
                        break;
                    }

                    beyond = next;
                }

                if (TryShortDetour(_navigation.Position(beyond)))
                {
                    return;
                }
            }

            int detour = _navigation.LocalStep(_unit, _occupiedCell, cell, OccupancyRadius);

            if (detour >= 0)
            {
                TryMoveToStop(detour);
            }

        }

    }

    private void Queue(ENavigationSearch mode, int version, int goal)
    {
        _navigation.Enqueue(new SNavigationRequest
        {
            Unit = _unit, Mode = mode, Version = version, Goal = goal
        });
    }

    internal bool IsCurrent(SNavigationRequest request) => request.Mode == ENavigationSearch.FlowField
        ? _unit.Role == EUnitNavigationRole.Leader && request.Version == _fieldVersion
        : (_unit.IsMedic || _unit.Role != EUnitNavigationRole.Support || _unit.WaitingHall != null || _reserveMove ||
            _unit.AssignedOutpost != null || _constructionDestination.HasValue ||
            (_settledFormationGoal >= 0 && _settledFormationGoal == request.Goal)) &&
            request.Version == _pathVersion;

    internal void Reject(SNavigationRequest request)
    {

        if (request.Mode == ENavigationSearch.FlowField)
        {
            _fieldPending = false;
        }

        else
        {
            ClearMoveGoal();
        }

    }

    internal void Accept(SNavigationRequest request, SNavigationJob job)
    {

        if (request.Mode == ENavigationSearch.FlowField)
        {

            if (_flow == null)
            {
                _flow = new int[job.Flow.Length];
            }

            job.Flow.CopyTo(_flow);
            _fieldGoal = job.Goal;
            _fieldPending = false;
            return;
        }

        if (job.Nodes[job.Goal].Stamp != -job.Stamp)
        {
            ClearMoveGoal();
            return;
        }

        if (PathStart != job.Start)
        {
            Queue(request.Mode, request.Version, request.Goal);
            return;
        }

#if UNITY_EDITOR
        CFilmingOverlay.RecordSearch(_unit, job);
#endif
        for (int cell = job.Goal; cell != job.Start; cell = job.Nodes[cell].Parent)
        {
            _path.Push(cell);
        }

        AdvancePath();
    }

    private void TryYieldStop()
    {

        if (!isActiveAndEnabled || !_unit.isActiveAndEnabled || !_unitMovementController.isActiveAndEnabled ||
            _reservedCell >= 0)
        {
            return;
        }

        Vector2Int origin = _navigation.Coordinates(_occupiedCell);

        for (int distance = 1; distance <= 5; distance++)
        {

            for (int z = -distance; z <= distance; z++)
            {

                for (int x = -distance; x <= distance; x++)
                {

                    if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) != distance)
                    {
                        continue;
                    }

                    int candidate = _navigation.WalkableCell(origin + new Vector2Int(x, z));

                    if (candidate >= 0 && TryMoveToStop(candidate))
                    {
                        return;
                    }

                }

            }

        }

    }

    internal bool PushBlocked(Vector3 origin, float distance)
    {
        if (_navigation == null || _occupiedCell < 0)
        {
            return false;
        }

        Vector3 start = transform.position;
        Vector3 direction = start - origin;
        direction.y = 0;
        direction.Normalize();
        for (float d = _navigation.CellSize * .25f; d <= distance + .001f; d += _navigation.CellSize * .25f)
        {
            int cell = _navigation.Cell(start + direction * d);
            if (cell < 0 || _navigation.WalkableCell(_navigation.Coordinates(cell)) < 0)
            {
                return true;
            }
        }
        return false;
    }

    internal void PushAway(Vector3 origin, float distance, bool burst = false)
    {
        if (_unit.Retreating || _navigation == null || _occupiedCell < 0 || distance <= 0)
        {
            return;
        }

        if (burst && _reservedCell >= 0 && !IsBeingPushed)
        {
            HaltTransit();

            if (_reservedCell >= 0)
            {
                Recoil(origin);
                return;
            }
        }

        if (_reservedCell >= 0)
        {
            if (distance > _pendingPush)
            {
                _pushFrom = origin;
                _pendingPush = distance;
                _pendingBurst = burst;
            }

            return;
        }

        Vector3 start = transform.position;
        Vector3 direction = start - origin;
        direction.y = 0;
        direction.Normalize();
        int stop = -1;

        for (float d = _navigation.CellSize * 0.25f; d <= distance + 0.001f; d += _navigation.CellSize * 0.25f)
        {
            int cell = _navigation.Cell(start + direction * d);

            if (cell < 0 || _navigation.WalkableCell(_navigation.Coordinates(cell)) < 0)
            {
                break;
            }

            if (_navigation.CanStop(_unit, cell) &&
                CNavigationScheduler.PlanarDistanceSquared(_navigation.Position(cell), start) <= distance * distance)
            {
                stop = cell;
            }
        }

        if (stop >= 0 && stop != _occupiedCell &&
            _navigation.TryReserveStraight(_unit, _occupiedCell, stop, OccupancyRadius, _transitClaims))
        {
            _path.Clear();
            _waypoints.Clear();
            _reservedCell = stop;
            IsBeingPushed = true;
            _straightMoving = true;

            if (burst)
            {
                _unitMovementController.PushTo(_navigation.Position(stop));
            }
            else
            {
                _unitMovementController.MoveTo(_navigation.Position(stop));
            }
        }
        else if (burst)
        {
            Recoil(origin);
        }
    }

    private void Recoil(Vector3 origin)
    {
        Vector3 direction = transform.position - origin;
        direction.y = 0;
        _unit.Animation?.Recoil(direction.normalized * (_navigation.CellSize * .32f));
    }

    private Vector3 _pushFrom;
    private float _pendingPush;
    private bool _pendingBurst;
    internal bool IsBeingPushed { get; private set; }

    private bool TryMoveToStop(int cell, IEnumerable<int> path = null)
    {

        if (cell == _occupiedCell || (_pursuitMove && _unit.Role == EUnitNavigationRole.Leader &&
            !_unit.Combat.InPursuitArea(_navigation.Position(cell))))
        {
            return false;
        }

        if (_unit.Retreating)
        {
            if (!_navigation.HasClearLine(_occupiedCell, cell))
            {
                return false;
            }

            _reservedCell = cell;
            _unitMovementController.MoveTo(_navigation.Position(cell));
            return true;
        }

        Vector2Int delta = _navigation.Coordinates(cell) - _navigation.Coordinates(_occupiedCell);
        bool straight = Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.y)) > 1;
        bool reserved = straight
            ? _navigation.TryReserveStraight(_unit, _occupiedCell, cell, OccupancyRadius, _transitClaims)
            : _navigation.TryReserveStep(_unit, _occupiedCell, cell, _transitClaims);

        _straightMoving = straight && reserved;
        _nextWaypoint = 0;

        if (!reserved && (!straight || !_navigation.TryReserveRoute(_unit, _occupiedCell, cell,
            path, _waypoints, _transitClaims)))
        {
            return false;
        }

        if (_unit.Role == EUnitNavigationRole.Leader)
        {
            _heading = delta;
        }

        _reservedCell = cell;
        int waypoint = _waypoints.Count > 0 ? _waypoints[_nextWaypoint++] : cell;
        _unitMovementController.MoveTo(_navigation.Position(waypoint));
        return true;
    }

    private void ClearMoveGoal()
    {
        _navigation?.ReleaseGoal(_unit, _moveGoal);
        _moveGoal = -1;
        _pursuitMove = false;
        _manualMove = false;
    }

    private void OnArrival()
    {

        if (_reservedCell < 0)
        {
            return;
        }

        if (_nextWaypoint < _waypoints.Count)
        {
            _unitMovementController.MoveTo(_navigation.Position(_waypoints[_nextWaypoint++]));
            return;
        }

        _waypoints.Clear();
        _navigation.ReleaseTransit(_transitClaims);
        _occupiedCell = _reservedCell;
        _reservedCell = -1;
        ResetSupportWait();
        IsBeingPushed = false;
        _straightMoving = false;

        if (_pendingPush > 0)
        {
            float pending = _pendingPush;
            _pendingPush = 0;
            PushAway(_pushFrom, pending, _pendingBurst);

            if (_reservedCell >= 0)
            {
                return;
            }
        }

        if (_moveGoal == _occupiedCell)
        {
            bool reachedPursuitGoal = _pursuitMove;
            FinishOrderLeg();

            if (!_engaged && !reachedPursuitGoal && !_constructionDestination.HasValue)
            {
                _returnPosition = null;
            }

            if (reachedPursuitGoal)
            {
                _unit.Combat?.RefreshPursuitPath();
            }

        }

        if (_unit.Role != EUnitNavigationRole.Support || _unit.WaitingHall != null || _reserveMove || _constructionDestination.HasValue)
        {
            AdvancePath();
        }

    }

    private void AdvancePath()
    {

        if (_reservedCell >= 0 || _path.Count == 0 || Time.time < _nextLeaderRetry)
        {
            return;
        }

        if (_pursuitMove && _unit.Combat?.ShouldContinuePursuit != true)
        {
            CancelPursuit();
            return;
        }

        int count = 0;
        int lookAhead = _pursuitMove ? 3 : StraightLookAhead;

        foreach (int cell in _path)
        {
            _straightCandidates[count++] = cell;

            if (count == lookAhead)
            {
                break;
            }

        }

        for (int i = count - 1; i >= 0; i--)
        {

            if (TryAdvanceTo(_straightCandidates[i], i + 1))
            {
                return;
            }

        }

        if (_unit.Retreating)
        {
            ClearRoute();
            return;
        }

        // An allied queue can occupy every nearby stopping cell. Try landing beyond it.
        if (!_pursuitMove)
        {
            int distance = 0;

            foreach (int cell in _path)
            {

                if (++distance > count && TryAdvanceTo(cell, distance))
                {
                    return;
                }

            }

        }

        else if (_unit.Combat != null &&
            _unit.Combat.TryEngagePursuitBlocker(_navigation.FindPursuitBlocker(_unit, _occupiedCell, _path.Peek())))
        {
            return;
        }

        if (_leaderOrder.HasValue && _blockedSince == 0f)
        {
            _blockedSince = Time.time;
        }

        _nextLeaderRetry = Time.time + 0.1f;
    }

    private bool TryAdvanceTo(int target, int count)
    {

        if (!TryMoveToStop(target, _path))
        {
            return false;
        }

        _blockedSince = 0f;

        for (int step = 0; step < count; step++)
        {
            _path.Pop();
        }

        return true;
    }

    private float GetMovementRadius()
    {

        if (_capsule == null || !_capsule.enabled)
        {
            return _navigation.CellSize * 0.25f;
        }

        Bounds bounds = _capsule.bounds;
        // Physics may still report the old world center on the frame a pooled unit moves.
        Vector3 offset = transform.TransformVector(_capsule.center);
        return Mathf.Max(bounds.extents.x + Mathf.Abs(offset.x), bounds.extents.z + Mathf.Abs(offset.z));
    }

    private void OnPositionChanged()
    {

        if (_navigation == null || _occupiedCell < 0)
        {
            return;
        }

        if (_reservedCell < 0)
        {
            _positionCell = _navigation.UpdateUnitPosition(_unit, _positionCell);
            return;
        }

        Vector3 position = transform.position;
        position.y = _navigation.SurfaceHeight(position);
        transform.position = position;
        _positionCell = _navigation.UpdateUnitPosition(_unit, _positionCell);
        int cell = _navigation.Cell(position);

        if (cell >= 0 && cell != _occupiedCell)
        {

            if (_unit.Role == EUnitNavigationRole.Leader)
            {
                RecordVacatedCell();
            }

            _occupiedCell = cell;
        }

        if (_straightMoving)
        {
            _navigation.AdvanceStraight(position, _occupiedCell, _reservedCell, OccupancyRadius, _transitClaims);
        }

    }

    private void RecordVacatedCell()
    {
        _trail.Remove(_occupiedCell);
        _trail.Add(_occupiedCell);

        if (_trail.Count > _supports.Count + 8)
        {
            _trail.RemoveAt(0);
        }

    }

}
