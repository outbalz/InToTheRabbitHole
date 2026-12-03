using System.Collections.Generic;
using UnityEngine;

public enum EUnitNavigationRole { Leader, Support }

public class CUnitPathFindingHandler : MonoBehaviour
{
    [SerializeField] private CUnitMovementCotroller _unitMovementController;
    [SerializeField] private EUnitNavigationRole _role = EUnitNavigationRole.Leader;
    [SerializeField] private CUnitPathFindingHandler _leader;
    [SerializeField] private Transform _targetTransform;
    [SerializeField] private int _pushPriority;
    [SerializeField] private int _teamId;

    private readonly Stack<int> _path = new Stack<int>();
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
    internal int PathStart => _reservedCell >= 0 ? _reservedCell : _occupiedCell;
    public bool CanBeSelected => isActiveAndEnabled && _role == EUnitNavigationRole.Leader;

    private void Awake()
    {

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
            BindGrid();
        }

    }

    private void OnDisable()
    {

        if (_unitMovementController != null)
        {
            _unitMovementController.OnReachTargetPos -= OnArrival;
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
    }

    private void UnbindGrid()
    {

        if (_reservedCell >= 0 && _unitMovementController != null)
        {
            _unitMovementController.StopMoving();
        }

        _navigation?.LeaveSource(this, _occupiedCell, _reservedCell);
        _navigation?.Release(this, _reservedCell);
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

        int next = _leader.FollowerStep(_occupiedCell);

        if (next >= 0)
        {
            MoveOneCell(next);
        }

    }

    private int FollowerStep(int cell)
    {
        int goal = _navigation.Cell(transform.position);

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
        return true;
    }

    internal bool CanYieldTo(CUnitPathFindingHandler requester, int cell) =>
        isActiveAndEnabled && _unitMovementController != null && _unitMovementController.isActiveAndEnabled &&
        _occupiedCell == cell && _reservedCell < 0 && Time.time >= _yieldWaitUntil &&
        _teamId == requester._teamId && _pushPriority < requester._pushPriority;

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

        _navigation.LeaveSource(this, _occupiedCell, _reservedCell);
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

        if (Time.time >= _yieldWaitUntil && _path.Count > 0 && MoveOneCell(_path.Peek()))
        {
            _path.Pop();
        }

    }
}
