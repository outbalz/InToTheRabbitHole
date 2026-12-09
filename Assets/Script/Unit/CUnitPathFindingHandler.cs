using System.Collections.Generic;
using UnityEngine;

public enum EUnitNavigationRole { Leader, Support, Enemy }

public class CUnitPathFindingHandler : MonoBehaviour
{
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
    private readonly List<int> _trail = new List<int>();
    private CUnitManager _formationLeader;
    private int _formationSlot = -1;
    private int _settledFormationAnchor = -1;
    private int _settledFormationGoal = -1;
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
    private bool _pursuitMove;
    private bool _pursuitLeg;
    private float _nextLeaderRetry;
    private float _nextObjectiveCheck;
    private bool _straightMoving;
    private CapsuleCollider _capsule;
    internal float OccupancyRadius { get; private set; }
    internal int PathStart => _reservedCell >= 0 ? _reservedCell : _occupiedCell;
    internal int OccupiedCell => _occupiedCell;
    internal bool IsSettled => _moveGoal < 0 && _reservedCell < 0 && _path.Count == 0;
    internal bool HasManualMove => _unit.Role == EUnitNavigationRole.Leader && !_pursuitMove &&
        (_moveGoal >= 0 || (_reservedCell >= 0 && !_pursuitLeg));
    internal void RequestEnemySearch(float range, int ticket) => _navigation?.EnqueueTargetSearch(_unit, range, ticket);
    internal void InitializeFormation(SOUnitDefinition definition)
    {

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
        _fieldPending = false;
        _fieldGoal = -1;
        _flow = null;
        _path.Clear();
        ClearMoveGoal();
        ClearSettledFormation();
        _nextLeaderRetry = 0f;
        _nextObjectiveCheck = 0f;
        _trail.Clear();
        _heading = Vector2Int.zero;
        _nextFormationCheck = 0f;
    }

    private void UnbindGrid()
    {

        if (_reservedCell >= 0 && _unitMovementController != null)
        {
            _unitMovementController.StopMoving();
        }

        _navigation?.ReleaseTransit(_transitClaims);
        _navigation?.ReleaseStop(_unit, _reservedCell >= 0 ? _reservedCell : _occupiedCell);
        _navigation?.RemoveUnitPosition(_unit);
        ResetNavigation();
        _occupiedCell = -1;
        _positionCell = -1;
        _reservedCell = -1;
        _pursuitLeg = false;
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

        Vector3? destination = HasManualMove && _moveGoal >= 0 ? _navigation.Position(_moveGoal) : null;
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

    internal void RequestMove(Vector3 destination)
    {

        if (!isActiveAndEnabled || _unit.Role != EUnitNavigationRole.Leader || !BindGrid())
        {
            return;
        }

        _pathVersion++;
        _path.Clear();
        _nextLeaderRetry = 0f;
        ClearMoveGoal();
        _moveGoal = _navigation.ClaimGoal(_unit, _navigation.Cell(destination), PathStart);

        if (_reservedCell < 0 && _moveGoal == _occupiedCell)
        {
            ClearMoveGoal();
        }

        if (_moveGoal >= 0)
        {
            QueueMove();
        }

    }

    internal void RequestPursuit(Vector3 target, float range)
    {

        if (_unit.Role == EUnitNavigationRole.Support || !isActiveAndEnabled || HasManualMove || !BindGrid())
        {
            return;
        }

        if (_pursuitMove && _navigation.IsUsablePursuitGoal(_unit, _moveGoal, target, range))
        {
            return;
        }

        // Plan from the reserved landing cell while the current leg is still in motion.
        int start = PathStart;

        if (CNavigationScheduler.PlanarDistanceSquared(_navigation.Position(start), target) <= range * range)
        {
            return;
        }

        int goal = _navigation.ClaimPursuitGoal(_unit, start, target, range);

        if (goal < 0)
        {
            return;
        }

        CancelPursuit();
        _moveGoal = goal;
        _pursuitMove = true;
        QueueMove();
    }

    internal void CancelPursuit()
    {

        if (!_pursuitMove)
        {
            return;
        }

        _pathVersion++;
        _path.Clear();
        _nextLeaderRetry = 0f;
        ClearMoveGoal();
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
        LeaveFormation();
        ResetNavigation();
    }

    private void Update()
    {

        if (!BindGrid() || _reservedCell >= 0)
        {
            return;
        }

        if (_unit.Role != EUnitNavigationRole.Support)
        {
            AdvancePath();

            if (_unit.Role == EUnitNavigationRole.Enemy && IsSettled && _unit.Combat?.CanAdvanceObjective != false)
            {
                AdvanceObjective();
            }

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

            if (distance <= 5 || leaderDistance <= formationRadius + 5)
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
    }

    private int ResolveFormationGoal(CUnitPathFindingHandler leader)
    {

        if (!leader.IsSettled)
        {
            ClearSettledFormation();
            int movingGoal = leader.FormationGoal(_formationSlot);
            return movingGoal >= 0 ? _navigation.FindStopNear(_unit, movingGoal, _occupiedCell, 2) : -1;
        }

        if (_settledFormationAnchor == leader._occupiedCell &&
            !_navigation.MustYieldToLeaderGoal(_unit, _settledFormationGoal, includeSettledLeaders: true))
        {
            return _settledFormationGoal;
        }

        ClearSettledFormation();
        _settledFormationAnchor = leader._occupiedCell;
        int requested = leader.FormationGoal(_formationSlot);
        int reserved = _navigation.ClaimFormationGoal(_unit, requested, _occupiedCell, 2);
        _settledFormationGoal = reserved >= 0 ? reserved : _occupiedCell;
        return _settledFormationGoal;
    }

    private void ClearSettledFormation()
    {
        _navigation?.ReleaseFormationGoal(_unit, _settledFormationGoal);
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

    private int FollowerStep(int cell)
    {
        int goal = _occupiedCell;

        if (goal < 0 || goal == cell)
        {
            return -1;
        }

        if (goal != _fieldGoal && !_fieldPending)
        {
            _fieldPending = true;
            Queue(ENavigationSearch.FlowField, _fieldVersion, goal);
        }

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

    private void AdvanceObjective()
    {

        if (Time.time < _nextObjectiveCheck)
        {
            return;
        }

        _nextObjectiveCheck = Time.time + 0.1f;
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

        for (int i = count - 1; i >= 0; i--)
        {

            if (TryMoveToStop(_straightCandidates[i]))
            {
                return;
            }

        }

        if (count > 0)
        {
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
        : _unit.Role != EUnitNavigationRole.Support && request.Version == _pathVersion;

    internal void Reject(SNavigationRequest request)
    {

        if (request.Mode == ENavigationSearch.FlowField)
        {
            _fieldPending = false;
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

    private bool TryMoveToStop(int cell, IEnumerable<int> path = null)
    {

        if (cell == _occupiedCell)
        {
            return false;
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
        _pursuitLeg = _pursuitMove;
        int waypoint = _waypoints.Count > 0 ? _waypoints[_nextWaypoint++] : cell;
        _unitMovementController.MoveTo(_navigation.Position(waypoint));
        return true;
    }

    private void ClearMoveGoal()
    {
        _navigation?.ReleaseGoal(_unit, _moveGoal);
        _moveGoal = -1;
        _pursuitMove = false;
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
        _pursuitLeg = false;
        _straightMoving = false;

        if (_moveGoal == _occupiedCell)
        {
            bool reachedPursuitGoal = _pursuitMove;
            ClearMoveGoal();

            if (reachedPursuitGoal)
            {
                _unit.Combat?.RefreshPursuitPath();
            }

        }

        if (_unit.Role != EUnitNavigationRole.Support)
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

        _nextLeaderRetry = Time.time + 0.1f;
    }

    private bool TryAdvanceTo(int target, int count)
    {

        if (!TryMoveToStop(target, _path))
        {
            return false;
        }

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
        Vector3 offset = bounds.center - transform.position;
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
