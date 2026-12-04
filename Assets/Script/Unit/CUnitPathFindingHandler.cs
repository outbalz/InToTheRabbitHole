using System.Collections.Generic;
using UnityEngine;

public enum EUnitNavigationRole { Leader, Support }

public class CUnitPathFindingHandler : MonoBehaviour
{
    private const int StraightLookAhead = 8;

    [SerializeField] private CUnitMovementCotroller _unitMovementController;
    [SerializeField] private EUnitNavigationRole _role = EUnitNavigationRole.Leader;
    [SerializeField] private CUnitPathFindingHandler _leader;
    [SerializeField] private Transform _targetTransform;
    [SerializeField] private int _pushPriority;
    [SerializeField] private int _teamId;
    [SerializeField, Range(1, 8)] private int _formationPairsPerRow = 3;
    [SerializeField, Min(1)] private int _formationSideSpacing = 2;

    private readonly Stack<int> _path = new Stack<int>();
    private readonly int[] _straightCandidates = new int[StraightLookAhead];
    private readonly List<int> _straightClaims = new List<int>();
    private readonly List<CUnitPathFindingHandler> _supports = new List<CUnitPathFindingHandler>();
    private readonly List<int> _trail = new List<int>();
    private CUnitPathFindingHandler _formationLeader;
    private int _formationSlot = -1;
    private Vector2Int _heading;
    private float _nextFormationCheck;
    private CNavigationScheduler _navigation;
    private int _pathVersion, _fieldVersion;
    private int[] _flow;
    private int _fieldGoal = -1;
    private bool _fieldPending;
    private int _occupiedCell = -1;
    private int _reservedCell = -1;
    private int _moveGoal = -1;
    private bool _yielding;
    private float _yieldWaitUntil;
    private CapsuleCollider _capsule;
    private float _straightRadius;
    internal int PathStart => _reservedCell >= 0 ? _reservedCell : _occupiedCell;
    internal int OccupiedCell => _occupiedCell;
    public bool CanBeSelected => isActiveAndEnabled && _role == EUnitNavigationRole.Leader;

    private void Awake()
    {
        _capsule = GetComponent<CapsuleCollider>();

        if (_unitMovementController == null && !TryGetComponent(out _unitMovementController))
        {
            Debug.LogError("A movement controller is required.", this);
            enabled = false;
        }

    }

    private void OnEnable()
    {

        if (_unitMovementController != null)
        {
            _unitMovementController.OnReachTargetPos += OnArrival;
            _unitMovementController.OnPositionChanged += OnStraightPositionChanged;
            BindGrid();
        }

    }

    private void OnDisable()
    {
        LeaveFormation();

        if (_unitMovementController != null)
        {
            _unitMovementController.OnReachTargetPos -= OnArrival;
            _unitMovementController.OnPositionChanged -= OnStraightPositionChanged;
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
        _moveGoal = -1;
        _yielding = false;
        _yieldWaitUntil = 0f;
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

        if (_straightClaims.Count > 0)
        {
            ReleaseStraightClaims(-1);
        }

        else
        {
            _navigation?.LeaveSource(this, _occupiedCell, _reservedCell);
            _navigation?.Release(this, _reservedCell);
        }

        _occupiedCell = -1;
        _reservedCell = -1;
        _navigation = null;
        ResetNavigation();
    }

    private bool BindGrid()
    {
        var current = CPathableGridHandler.HasInstance ? CPathableGridHandler.Instance.Navigation : null;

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
            _occupiedCell = current.Register(this);

            if (_occupiedCell < 0)
            {
                Debug.LogWarning("No free walkable cell for this unit. Spawn cancelled.", this);
                gameObject.SetActive(false);
                return false;
            }

            transform.position = current.Position(_occupiedCell);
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

    public void RequestMove(Vector3 destination)
    {

        if (!isActiveAndEnabled || _role != EUnitNavigationRole.Leader || !BindGrid())
        {
            return;
        }

        _pathVersion++;
        _path.Clear();
        _moveGoal = _navigation.Cell(destination);

        if (_moveGoal >= 0 && !_yielding)
        {
            Queue(ENavigationSearch.LeaderPath, _pathVersion, _moveGoal);
        }

    }

    public void Follow(CUnitPathFindingHandler leader)
    {
        LeaveFormation();
        ResetNavigation();
        _role = EUnitNavigationRole.Support;
        _leader = leader;
    }

    private void Update()
    {

        if (!BindGrid() || _reservedCell >= 0 || Time.time < _yieldWaitUntil)
        {
            return;
        }

        if (_role == EUnitNavigationRole.Leader)
        {
            AdvanceLeader();
            return;
        }

        if (_leader == null || !_leader.isActiveAndEnabled || _leader._role != EUnitNavigationRole.Leader)
        {
            return;
        }

        if (!_leader.BindGrid())
        {
            return;
        }

        JoinFormation();

        if (Time.time < _nextFormationCheck)
        {
            return;
        }

        _nextFormationCheck = Time.time + 0.1f;
        int goal = _leader.FormationGoal(_formationSlot);
        int next = -1;

        if (goal == _occupiedCell)
        {
            return;
        }

        if (goal >= 0)
        {
            Vector2Int offset = _navigation.Coordinates(goal) - _navigation.Coordinates(_occupiedCell);
            int distance = Mathf.Max(Mathf.Abs(offset.x), Mathf.Abs(offset.y));
            Vector2Int leaderOffset = _navigation.Coordinates(_leader._occupiedCell) - _navigation.Coordinates(_occupiedCell);
            int leaderDistance = Mathf.Max(Mathf.Abs(leaderOffset.x), Mathf.Abs(leaderOffset.y));

            Vector2Int slotOffset = _navigation.Coordinates(goal) - _navigation.Coordinates(_leader._occupiedCell);
            int formationRadius = Mathf.Max(Mathf.Abs(slotOffset.x), Mathf.Abs(slotOffset.y));

            if (distance <= 5 || leaderDistance <= formationRadius + 5)
            {
                next = _navigation.LocalStep(this, _occupiedCell, goal);
            }

            else
            {
                next = _leader.FollowerStep(_occupiedCell);
            }

        }

        else
        {
            next = _leader.FollowerStep(_occupiedCell);
        }

        if (next >= 0)
        {
            MoveOneCell(next);
        }

    }

    private void JoinFormation()
    {

        if (_formationLeader == _leader)
        {
            return;
        }

        LeaveFormation();
        _formationLeader = _leader;
        _formationSlot = _leader._supports.IndexOf(null);

        if (_formationSlot < 0)
        {
            _formationSlot = _leader._supports.Count;
            _leader._supports.Add(this);
        }

        else
        {
            _leader._supports[_formationSlot] = this;
        }

    }

    private void LeaveFormation()
    {

        if (_formationLeader != null)
        {
            var supports = _formationLeader._supports;
            supports[_formationSlot] = null;

            while (supports.Count > 0 && supports[supports.Count - 1] == null)
            {
                supports.RemoveAt(supports.Count - 1);
            }

        }

        _formationLeader = null;
        _formationSlot = -1;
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

    internal bool IsSupportOf(CUnitPathFindingHandler leader) =>
        _role == EUnitNavigationRole.Support && _leader == leader && leader != null && leader.CanBeSelected;

    internal bool BlocksLeaderStep(int from, int to)
    {

        if (_role != EUnitNavigationRole.Support || _leader == null || !_leader.CanBeSelected ||
            _leader._navigation != _navigation)
        {
            return false;
        }

        if (_leader._straightClaims.Count > 0)
        {

            foreach (int cell in _leader._straightClaims)
            {

                if (cell != from && _navigation.StepUsesCell(from, to, cell))
                {
                    return true;
                }

            }

            return false;
        }

        int next = _leader._reservedCell;

        if (next < 0 && _leader._path.Count > 0)
        {
            next = _leader._path.Peek();
        }

        return _navigation.OverlapsStep(from, to, _leader._occupiedCell, next);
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

        int next = _flow[cell];
        // Leave the leader's current cell free.
        return next == goal ? -1 : next;
    }

    private void Queue(ENavigationSearch mode, int version, int goal)
    {
        _navigation.Enqueue(new SNavigationRequest
        {
            Unit = this, Mode = mode, Version = version, Goal = goal
        });
    }

    internal bool IsCurrent(SNavigationRequest request) => _role == EUnitNavigationRole.Leader && request.Version == (request.Mode == ENavigationSearch.FlowField ? _fieldVersion : _pathVersion);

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
            _moveGoal = -1;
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

        AdvanceLeader();
    }

    private bool MoveOneCell(int cell)
    {

        if (_reservedCell >= 0 || !_navigation.TryReserveStep(this, _occupiedCell, cell))
        {

            if (_reservedCell < 0)
            {
                _navigation.TryClearDestination(this, _occupiedCell, cell);
            }

            return false;
        }

        BeginReservedStep(cell);

        if (_role == EUnitNavigationRole.Leader)
        {
            // The claim already succeeded. A stationary escort can sidestep concurrently.
            _navigation.TryClearDestination(this, _occupiedCell, cell);
        }

        return true;
    }

    internal bool CanYieldTo(CUnitPathFindingHandler requester, int cell) =>
        isActiveAndEnabled && _unitMovementController != null && _unitMovementController.isActiveAndEnabled &&
        _occupiedCell == cell && _reservedCell < 0 && Time.time >= _yieldWaitUntil &&
        ((_role == EUnitNavigationRole.Support && _leader == requester && requester.CanBeSelected) ||
        (_teamId == requester._teamId && !requester.IsSupportOf(this) && _pushPriority < requester._pushPriority));

    internal void BeginYield(int cell)
    {
        _yielding = true;
        _pathVersion++;
        _path.Clear();
        BeginReservedStep(cell);
    }

    private void BeginReservedStep(int cell)
    {
        _reservedCell = cell;
        _unitMovementController.MoveTo(_navigation.Position(cell));
    }

    private void OnArrival()
    {

        if (_reservedCell < 0)
        {
            return;
        }

        if (_straightClaims.Count > 0)
        {
            ReleaseStraightClaims(_reservedCell);
        }

        else
        {
            _navigation.LeaveSource(this, _occupiedCell, _reservedCell);

            if (_role == EUnitNavigationRole.Leader)
            {
                int ahead = _reservedCell;
                int count = 0;

                foreach (int next in _path)
                {
                    ahead = next;

                    if (++count == 3)
                    {
                        break;
                    }

                }

                _heading = _navigation.Coordinates(ahead) - _navigation.Coordinates(_occupiedCell);
                RecordVacatedCell();
            }

        }

        _occupiedCell = _reservedCell;
        _reservedCell = -1;

        if (_moveGoal == _occupiedCell)
        {
            _moveGoal = -1;
        }

        if (_yielding)
        {
            _yielding = false;
            _yieldWaitUntil = Time.time + 0.25f;

            if (_role == EUnitNavigationRole.Leader && _moveGoal >= 0)
            {
                Queue(ENavigationSearch.LeaderPath, _pathVersion, _moveGoal);
            }

            return;
        }

        if (_role == EUnitNavigationRole.Leader)
        {
            AdvanceLeader();
        }

    }

    private void AdvanceLeader()
    {

        if (_reservedCell >= 0 || Time.time < _yieldWaitUntil || _path.Count == 0)
        {
            return;
        }

        int count = 0;

        foreach (int cell in _path)
        {
            _straightCandidates[count++] = cell;

            if (count == StraightLookAhead)
            {
                break;
            }

        }

        _straightRadius = _navigation.CellSize * 0.25f;

        if (_capsule != null && _capsule.enabled)
        {
            Bounds bounds = _capsule.bounds;
            Vector3 offset = bounds.center - transform.position;
            _straightRadius = Mathf.Max(bounds.extents.x + Mathf.Abs(offset.x),
                bounds.extents.z + Mathf.Abs(offset.z));
        }

        for (int i = count - 1; i > 0; i--)
        {
            int target = _straightCandidates[i];

            if (!_navigation.TryReserveStraight(this, _occupiedCell, target, _straightRadius, _straightClaims))
            {
                continue;
            }

            _heading = _navigation.Coordinates(target) - _navigation.Coordinates(_occupiedCell);

            for (int step = 0; step <= i; step++)
            {
                _path.Pop();
            }

            BeginReservedStep(target);
            return;
        }

        if (MoveOneCell(_path.Peek()))
        {
            _path.Pop();
        }

    }

    private void OnStraightPositionChanged()
    {

        if (_straightClaims.Count == 0)
        {
            return;
        }

        Vector3 position = transform.position;
        int cell = _navigation.Cell(position);

        if (cell >= 0 && cell != _occupiedCell)
        {
            RecordVacatedCell();
            _occupiedCell = cell;
        }

        _navigation.AdvanceStraight(this, position, _occupiedCell, _reservedCell, _straightRadius, _straightClaims);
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

    private void ReleaseStraightClaims(int keep)
    {

        foreach (int cell in _straightClaims)
        {

            if (cell != keep)
            {
                _navigation.Release(this, cell);
            }

        }

        _straightClaims.Clear();
    }
}
