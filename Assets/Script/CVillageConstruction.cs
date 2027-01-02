using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
[RequireComponent(typeof(CCarrotWallet))]
public sealed partial class CVillageConstruction : MonoBehaviour
{
    internal bool HasPaidRefill { get; set; }
    internal bool HasReturnedLeader { get; set; }
    internal bool HasManualRally { get; set; }

    [SerializeField] private Camera _view;
    [SerializeField] private CUnitFactory _factory;
    [SerializeField] private Shader _previewShader;
    [SerializeField] private Transform _protectedObjective;
    [SerializeField, Tooltip("건물 입구가 신단 바깥을 향하도록 자동 회전합니다. 끄면 기존 드래그 회전으로 돌아갑니다.")]
    private bool _faceAwayFromShrine = true;
    [SerializeField, Min(0f)] private float _objectiveRadius = 10.5f;
    [SerializeField, Min(0.01f)] private float _buildingScale = 0.5f;
    [SerializeReference, SubclassSelector]
    private List<CBuildingOption> _options = new List<CBuildingOption>();

    private readonly HashSet<int> _cells = new HashSet<int>();
    private readonly Dictionary<CUnitPathFindingHandler, Vector3> _clearance = new Dictionary<CUnitPathFindingHandler, Vector3>();
    private readonly HashSet<CUnitPathFindingHandler> _clearingUnits = new HashSet<CUnitPathFindingHandler>();
    private readonly HashSet<SOUnitDefinition> _chosenBosses = new HashSet<SOUnitDefinition>();
    private readonly List<CBossHallOption.SBossCandidate> _bossChoices = new List<CBossHallOption.SBossCandidate>();
    private readonly HashSet<SOUnitDefinition> _offeredBosses = new HashSet<SOUnitDefinition>();
    private CRecruitmentBuilding _hallAwaitingBoss;
    private CCarrotWallet _wallet;
    private readonly List<CRecruitmentBuilding> _built = new();
    internal readonly Queue<(CUnitManager Unit, int Version)> Unhoused = new();
    internal IReadOnlyList<CRecruitmentBuilding> Buildings => _built;

    internal int CountBuilt(int option)
    {
        _built.RemoveAll(building => building == null);
        int count = 0;

        foreach (CRecruitmentBuilding building in _built)
        {
            if (building.TypeIndex == CCarrotShrine.TypeOf(_options[option]))
            {
                count++;
            }
        }

        return count;
    }

    internal int Limit(int option) => _wallet.Shrine == null ? int.MaxValue :
        _wallet.Shrine.Limit(_options[option]);
    private GameObject _staging;
    private GameObject _preview;
    private CBuildingGridFootprint _previewFootprint;
    private BoxCollider _previewPlot;
    private Material _previewMaterial;
    private InputAction _pointer, _confirm, _cancel, _shift;
    private bool _repeat;
    private int _resumeAfterChoice = -1;
    private CRecruitmentBuilding _upgradeTarget;
    private GameObject _upgradePreview;
    private GameObject _upgradeModel;
    private int _selected = -1;
    private int _finishedFrame = -1;
    private int _builtFrame = -1;
    private float _clearanceDeadline;
    private bool _pressed;
    private Vector2 _pressScreen;
    private Vector3 _lockedPosition;
    // Building entrances are on the local -Z face.
    private Quaternion PlacementRotation(Vector3 position)
    {
        Vector3 inward = ShrineCenter - position;
        inward.y = 0f;
        return _faceAwayFromShrine && inward.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(inward, Vector3.up) : Quaternion.identity;
    }

    public int OptionCount => _options.Count;
    internal int Constructed { get; private set; }
    internal int Founded => _outpostSerial;
    public string Label(int index) => _options[index]?.Label ?? "";
    public int Cost(int index) => _options[index]?.Cost ?? 0;
    public IReadOnlyList<CBossHallOption.SBossCandidate> BossChoices => _bossChoices;
    public bool HasPendingBossChoice => _hallAwaitingBoss != null;
    public event Action BossChoicesChanged;
    public int SelectedOption => _selected;
    public bool BlocksWorldInput => isActiveAndEnabled && (Tool != EBuildingTool.None || StudiesOpen || PolicyOpen || HasPendingBossChoice || _wallet?.Shrine?.Choosing == true ||
        _wallet?.Shrine?.Cleared == true ||
        (_selected >= 0 && _clearanceDeadline == 0f) || _finishedFrame == Time.frameCount);
    public string PlacementMessage { get; private set; } = "";

    private void Awake()
    {
        _wallet = GetComponent<CCarrotWallet>();
        InitializePolicies();
        InitializeDustRenderer();
    }

    private void Start()
    {
        _sunpatches = FindObjectsByType<CSunpatch>(FindObjectsSortMode.None);
        RefreshSunpatches();

        if (CInputDispatcher.HasInstance)
        {
            CInputDispatcher.Instance.TryGetAction("MousePosition", out _pointer);
            CInputDispatcher.Instance.TryGetAction("MouseClick", out _confirm);
            CInputDispatcher.Instance.TryGetAction("MouseRightClick", out _cancel);
            CInputDispatcher.Instance.TryGetAction("Shift", out _shift);
        }
    }

    public void Begin(int index)
    {
        if (!CanBegin(index))
        {
            return;
        }

        Cancel();
        _selected = index;
        _nextSnap = 0;
        _snapNeighbor = null;
        _preview = CreateBuilding(_options[index].Prefab, Vector3.zero, Quaternion.identity, out _previewFootprint);
        _preview.name = "Construction preview";
        _previewFootprint.enabled = false;
        _previewPlot = _previewFootprint.GetComponent<BoxCollider>();
        // CreateBuilding starts at the origin with identity rotation.
        _localPlot = new SSettlementPlot(_previewPlot.transform, _previewPlot.center, _previewPlot.size);
        _previewMaterial = CreatePreviewMaterial();

        PreparePreview(_preview);
        PlacementMessage = "건설 위치 선택 · Shift 연속 건설";
    }

    private void PreparePreview(GameObject preview)
    {
        foreach (CBuildingGridFootprint footprint in preview.GetComponentsInChildren<CBuildingGridFootprint>(true))
        {
            footprint.enabled = false;
        }

        foreach (Collider collider in preview.GetComponentsInChildren<Collider>(true))
        {
            collider.enabled = false;
        }

        foreach (Renderer renderer in preview.GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            Array.Fill(materials, _previewMaterial);
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
    }

    public bool CanBegin(int index)
    {
        if (HasPendingBossChoice || index < 0 || index >= OptionCount || _previewShader == null ||
            _options[index] is not CBuildingOption option || !option.IsConfigured || _wallet.Shrine?.Choosing == true)
        {
            return false;
        }

        return CanPlaceNew(index);
    }

    private bool CanPlaceNew(int index)
    {
        CBuildingOption option = _options[index];

        if (HasPendingBossChoice || _wallet.Shrine?.Choosing == true ||
            _wallet.Balance < PlacementCost(index, null) || CountBuilt(index) >= Limit(index))
        {
            return false;
        }

        if (option is CBossHallOption hall)
        {
            foreach (CBossHallOption.SBossCandidate candidate in hall.BossCandidates)
            {
                if (hall.Allows(candidate.Definition) && !_chosenBosses.Contains(candidate.Definition))
                {
                    return true;
                }
            }

            return false;
        }

        return true;
    }

    public void ChooseBoss(int index)
    {
        if (!HasPendingBossChoice || index < 0 || index >= _bossChoices.Count)
        {
            return;
        }

        CBossHallOption.SBossCandidate candidate = _bossChoices[index];
        CSoundManager.Bank?.Appoint.Play();
        _hallAwaitingBoss.AssignBoss(candidate);
        RefreshServices();
        _chosenBosses.Add(candidate.Definition);
        _hallAwaitingBoss = null;
        _bossChoices.Clear();
        _finishedFrame = Time.frameCount;
        BossChoicesChanged?.Invoke();
        int resume = _resumeAfterChoice;
        _resumeAfterChoice = -1;

        if (resume >= 0 && CanPlaceNew(resume))
        {
            Begin(resume);
        }
    }

    private readonly CRecruitmentBuilding.CReserveDispatch _dispatch = new();
    internal void RequestReserveDispatch() => _dispatch.RequestRefresh();
#if UNITY_EDITOR
    internal void FilmTransfers(CFilmingOverlay overlay) => _dispatch.FilmTransfers(overlay);
#endif

    private void Update()
    {
        if (CTutorial.Blocking)
        {
            return;
        }

        TickReservations();
        TickPolicies();
        TickServices();
        _dispatch.Tick(this);

        if (_clearanceDeadline > 0f)
        {
            if (_cancel?.WasPressedThisFrame() == true || CInputDispatcher.Pressed("Escape"))
            {
                Cancel();
            }
            else
            {
                UpdateConstructionClearance();
            }

            return;
        }

        if ((_selected < 0 && Tool == EBuildingTool.None) || _pointer == null || _confirm == null || _cancel == null)
        {
            return;
        }

        if (_cancel.WasPressedThisFrame() || CInputDispatcher.Pressed("Escape"))
        {
            Cancel();
            return;
        }

        if (!Application.isFocused)
        {
            _pressed = false;
            _toolPress = null;
            ClearUpgradePreview();

            if (_preview != null)
            {
                _preview.SetActive(false);
            }

            return;
        }

        bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

        if (Tool != EBuildingTool.None)
        {
            Vector2 pointer = _pointer.ReadValue<Vector2>();
            if (Tool == EBuildingTool.Exchange)
            {
                UpdateExchange(!overUi && _view.pixelRect.Contains(pointer) ? PickExchange(pointer) : null,
                    _confirm.WasPressedThisFrame(), _confirm.WasReleasedThisFrame());
                return;
            }

            CRecruitmentBuilding target = !overUi && _view.pixelRect.Contains(pointer)
                ? PickBuilding(_view.ScreenPointToRay(pointer), Mathf.Infinity) : null;
            UpdateTool(target, _confirm.WasPressedThisFrame(), _confirm.WasReleasedThisFrame(), _shift?.IsPressed() == true);
            return;
        }

        UpdatePlacement(_pointer.ReadValue<Vector2>(), _confirm.WasPressedThisFrame(), _confirm.WasReleasedThisFrame(), overUi);
    }

    [SerializeField, Range(0, 8), InspectorName("건설 스냅 반경 (m)")]
    private float _snapDistance = 5.5f;
    private readonly List<(float Score, int Index)> _snapCells = new();
    private Vector3 _snapOrigin, _snapResult;
    private float _nextSnap;
    private CRecruitmentBuilding _snapNeighbor;

    private Vector3 SnapPlacement(Vector3 ground, Vector2 pointer)
    {
        Transform preview = _preview.transform;
        preview.SetPositionAndRotation(ground, PlacementRotation(ground));
        if (CanBuild())
        {
            _nextSnap = 0;
            return ground;
        }

        CGrid<bool> grid = CPathableGridHandler.Grid;
        CRecruitmentBuilding neighbor = PickBuilding(_view.ScreenPointToRay(pointer), _view.farClipPlane);
        if (neighbor == null)
        {
            foreach (CRecruitmentBuilding building in _built)
            {
                if (building != null && CNavigationScheduler.PlanarDistanceSquared(
                    building.Plot.ClosestPoint(ground), ground) < .001f)
                {
                    neighbor = building;
                    break;
                }
            }
        }

        if (ground == _snapOrigin && _snapNeighbor == neighbor && Time.unscaledTime < _nextSnap)
        {
            preview.SetPositionAndRotation(_snapResult, PlacementRotation(_snapResult));
            if (_snapResult == ground || CanBuild())
            {
                return _snapResult;
            }
        }

        _snapOrigin = _snapResult = ground;
        _snapNeighbor = neighbor;
        _nextSnap = Time.unscaledTime + .2f;
        _snapCells.Clear();
        grid.GetXY(ground, out int cx, out int cy);
        int reach = Mathf.CeilToInt(_snapDistance / grid.CellSize);
        Vector3 shrine = ShrineCenter;
        float radius = neighbor == null ? 0 : Mathf.Sqrt(CNavigationScheduler.PlanarDistanceSquared(
            neighbor.transform.position, shrine));

        for (int y = Mathf.Max(0, cy - reach); y <= Mathf.Min(grid.Height - 1, cy + reach); y++)
        {
            for (int x = Mathf.Max(0, cx - reach); x <= Mathf.Min(grid.Width - 1, cx + reach); x++)
            {
                if (!grid[x, y] || (x == cx && y == cy))
                {
                    continue;
                }

                Vector3 point = grid.GetWorldPosition(x, y);
                float score = CNavigationScheduler.PlanarDistanceSquared(point, ground);
                if (score > _snapDistance * _snapDistance)
                {
                    continue;
                }

                if (neighbor != null)
                {
                    float gap = Mathf.Abs(Mathf.Sqrt(CNavigationScheduler.PlanarDistanceSquared(point, shrine)) - radius);
                    if (gap > grid.CellSize * .75f)
                    {
                        score += _snapDistance * _snapDistance;
                    }
                }

                _snapCells.Add((score, y * grid.Width + x));
            }
        }

        // Index breaks equal-distance ties without switching sides on successive frames.
        _snapCells.Sort();
        foreach ((float _, int index) in _snapCells)
        {
            Vector3 point = grid.GetWorldPosition(index % grid.Width, index / grid.Width);
            preview.SetPositionAndRotation(point, PlacementRotation(point));
            if (CanBuild())
            {
                _snapResult = point;
                break;
            }
        }
        return _snapResult;
    }

    private void UpdatePlacement(Vector2 pointer, bool pressed, bool released, bool overUi)
    {
        bool onScreen = _view.pixelRect.Contains(pointer);
        Vector3 ground = default;
        bool onGround = onScreen && TryGround(pointer, out ground);
        bool hasPosition = onGround || (onScreen && TryPreviewPlane(pointer, out ground));

        if (!_pressed && (overUi || !onScreen))
        {
            ClearUpgradePreview();
            _preview.SetActive(false);
            return;
        }

        if (!_pressed && !hasPosition)
        {
            _preview.SetActive(false);
            return;
        }

        if (!_pressed && onGround && _snapDistance > 0f && CanPlaceNew(_selected))
        {
            ground = SnapPlacement(ground, pointer);
        }

        if (!_pressed && pressed && onGround)
        {
            _pressed = true;
            _pressScreen = pointer;
            _lockedPosition = ground;
        }

        Vector3 position = _pressed ? _lockedPosition : ground;
        Quaternion rotation = PlacementRotation(position);
        bool dragged = !_faceAwayFromShrine && _pressed && (pointer - _pressScreen).sqrMagnitude >= 36f;

        if (dragged && new Plane(Vector3.up, position).Raycast(_view.ScreenPointToRay(pointer), out float distance))
        {
            Vector3 direction = _view.ScreenPointToRay(pointer).GetPoint(distance) - position;
            direction.y = 0f;

            if (direction.sqrMagnitude > 0.001f)
            {
                rotation = Quaternion.LookRotation(direction, Vector3.up);
            }
        }

        bool valid = UpdatePreview(position, rotation, _pressed || onGround);

        if (_pressed && released)
        {
            _pressed = false;

            if (valid && onScreen && !overUi)
            {
                _repeat = _shift != null && _shift.IsPressed();
                TryBuild(position, rotation);
            }
        }
    }

    internal CRecruitmentBuilding PickBuilding(Ray ray, float distance)
    {
        CRecruitmentBuilding nearest = null;

        foreach (CRecruitmentBuilding building in _built)
        {
            if (building == null || !building.isActiveAndEnabled)
            {
                continue;
            }

            if (building.HitBy(ray, out RaycastHit hit) && hit.distance < distance)
            {
                nearest = building;
                distance = hit.distance;
            }

        }

        return nearest;
    }

    private void ClearUpgradePreview()
    {
        if (_upgradePreview != null)
        {
            _upgradePreview.SetActive(false);
            Destroy(_upgradePreview);

            if (_upgradeTarget != null)
            {
                _upgradeTarget.ShowModel(true);
            }
        }

        _upgradeTarget = null;
        _upgradePreview = null;
        _upgradeModel = null;
    }

    private void SetUpgradeTarget(CRecruitmentBuilding target)
    {
        GameObject model = Tool == EBuildingTool.Demolish
            ? target != null && target.CanDemolish ? target.ModelSource : null
            : target != null && !target.ConstructionLocked ? target.NextStep?.Model : null;

        bool deferPreview = target != null && target.DustVisible;

        if (_upgradeTarget == target && _upgradeModel == model && (model == null || deferPreview || _upgradePreview != null))
        {
            return;
        }

        ClearUpgradePreview();
        _upgradeTarget = target;
        _upgradeModel = model;

        if (target == null)
        {
            return;
        }

        if (_preview != null)
        {
            _preview.SetActive(false);
        }

        if (model != null && !deferPreview)
        {
            _upgradePreview = Instantiate(model, _staging.transform);
            ConfigureBuildingLod(_upgradePreview);
            _upgradePreview.SetActive(false);
            _upgradePreview.transform.SetParent(null, false);
            _upgradePreview.transform.SetPositionAndRotation(target.transform.position, target.transform.rotation);
            _upgradePreview.transform.localScale = model.transform.localScale * _buildingScale;
            PreparePreview(_upgradePreview);
            target.ShowModel(false);
            _upgradePreview.SetActive(true);
        }
    }

    private bool TryPreviewPlane(Vector2 pointer, out Vector3 position)
    {
        Ray ray = _view.ScreenPointToRay(pointer);
        Vector3 planeOrigin = _protectedObjective != null ? _protectedObjective.position : Vector3.zero;
        bool hit = new Plane(Vector3.up, planeOrigin).Raycast(ray, out float distance);
        position = ray.GetPoint(distance);
        return hit;
    }

    private bool TryGround(Vector2 pointer, out Vector3 position)
    {
        position = default;

        if (!CPathableGridHandler.HasInstance ||
            !CPathableGridHandler.Instance.TryGetGroundPoint(_view.ScreenPointToRay(pointer), out Vector3 hit))
        {
            return false;
        }

        CGrid<bool> grid = CPathableGridHandler.Grid;
        grid.GetXY(hit, out int x, out int z);
        position = grid.GetWorldPosition(x, z);
        return true;
    }

    private bool UpdatePreview(Vector3 position, Quaternion rotation, bool onGround)
    {
        _preview.transform.SetPositionAndRotation(position, rotation);
        _preview.SetActive(true);
        _outside = false;
        bool valid = onGround && CanBuild();
        int price = PlacementCost(_selected, position);
        _previewMaterial.SetColor("_BaseColor", valid ? new Color(0.2f, 0.64f, 1f, 0.52f) : new Color(1f, 0.22f, 0.24f, 0.52f));
        PlacementMessage = valid
            ? (_clearance.Count > 0 ? (Time.timeScale == 0f ? "건설 시 아군이 즉시 비킵니다 · 우클릭으로 취소" :
                "건설 시 아군이 자리를 비웁니다 · 우클릭으로 취소") :
                _faceAwayFromShrine ? "클릭 건설 · Shift 연속 건설 · 우클릭 취소" : "클릭 건설 · Shift 연속 건설 · 드래그 회전 · 우클릭 취소")
            : CountBuilt(_selected) >= Limit(_selected) ? "건설 상한 도달"
            : _wallet.Balance < price ? "건설 " + CResourceText.Carrot + " 부족"
            : _outside ? _zoneMessage
            : "이 위치에는 건설할 수 없습니다 · 우클릭으로 취소";

        if (valid)
        {
            PlacementMessage = $"{_placement?.Name ?? "새 외곽"} 정착지 · {PlacementMessage}";
        }

        if (price < Cost(_selected))
        {
            PlacementMessage = $"{(_options[_selected] is COutpostOption ? "증설 할인" : "대장 관저 할인")} · {CResourceText.Carrot} {Cost(_selected)} → {price}    {PlacementMessage}";
        }

        return valid;
    }

    private bool CanBuild()
    {
        _outside = !InBuildZone(_selected, _preview.transform.position);

        if (_outside || !CanPlaceNew(_selected) || !CPathableGridHandler.HasInstance ||
            _wallet.Balance < PlacementCost(_selected, _preview.transform.position))
        {
            return false;
        }

        CGrid<bool> grid = CPathableGridHandler.Grid;
        CNavigationScheduler navigation = CPathableGridHandler.Instance.Navigation;
        int team = _options[_selected].TeamId;
        _cells.Clear();
        _previewFootprint.CollectCells(grid, _cells);

        if (!_previewFootprint.IsInsideGrid(grid) || _cells.Count == 0)
        {
            return false;
        }

        foreach (int cell in _cells)
        {
            if (!grid[cell % grid.Width, cell / grid.Width] || !navigation.AllowsConstruction(cell, team) ||
                (_protectedObjective != null && CNavigationScheduler.PlanarDistanceSquared(navigation.Position(cell),
                    _protectedObjective.position) < _objectiveRadius * _objectiveRadius))
            {
                return false;
            }

            // Keep the eight neighboring cells open for movement around the final footprint.
            for (int direction = 0; direction < 8; direction++)
            {
                int neighbor = CGridSteps.Neighbor(cell, direction, grid.Width, grid.Height);

                if (neighbor < 0 || (!_cells.Contains(neighbor) && !grid[neighbor % grid.Width, neighbor / grid.Width]))
                {
                    return false;
                }
            }
        }

        return navigation.TryPlanConstructionClearance(_cells, team, _clearance);
    }

    private CRecruitmentBuilding TryBuild(Vector3 position, Quaternion rotation)
    {
        if (_selected < 0 || _builtFrame == Time.frameCount || !UpdatePreview(position, rotation, true))
        {
            return null;
        }

        if (_clearance.Count > 0)
        {
            _clearanceDeadline = Time.time + 8f;
            _finishedFrame = Time.frameCount;
            return ClearAndBuild(position, rotation);
        }

        return CompleteBuild(position, rotation);
    }

    private void UpdateConstructionClearance()
    {
        if (!CanBuild() || Time.time >= _clearanceDeadline)
        {
            Cancel();
            PlacementMessage = "부지를 비울 수 없어 건설을 취소했습니다";
            return;
        }

        ClearAndBuild(_preview.transform.position, _preview.transform.rotation);
    }

    private CRecruitmentBuilding ClearAndBuild(Vector3 position, Quaternion rotation)
    {
        bool immediate = Time.timeScale == 0f;

        foreach (KeyValuePair<CUnitPathFindingHandler, Vector3> entry in _clearance)
        {
            if (!entry.Key.RequestConstructionClearance(entry.Value, immediate))
            {
                Cancel();
                PlacementMessage = "아군이 이동할 빈자리가 없어 건설을 취소했습니다";
                return null;
            }

            _clearingUnits.Add(entry.Key);
        }

        // Only the footprint matters. A route can change after the unit has already left it.
        if (!immediate && _clearance.Count > 0)
        {
            PlacementMessage = "아군이 자리를 비우는 중입니다 · 우클릭으로 취소";
            return null;
        }

        if (immediate && (!CanBuild() || _clearance.Count != 0))
        {
            Cancel();
            PlacementMessage = "부지를 비울 수 없어 건설을 취소했습니다";
            return null;
        }

        return CompleteBuild(position, rotation);
    }

    private CRecruitmentBuilding CompleteBuild(Vector3 position, Quaternion rotation)
    {
        if (!CanPlaceNew(_selected) || !InBuildZone(_selected, position))
        {
            return null;
        }

        CBuildingOption option = _options[_selected];
        GameObject model = CreateBuilding(RenderModel(option.Prefab), position, rotation, out CBuildingGridFootprint footprint);
        GameObject building = new GameObject(option.Label);
        building.SetActive(false);
        building.transform.SetPositionAndRotation(position, rotation);
        model.transform.SetParent(building.transform, true);
        footprint.transform.SetParent(building.transform, true);
        model.SetActive(true);
        CRecruitmentBuilding recruitment = building.AddComponent<CRecruitmentBuilding>();
        recruitment.Initialize(footprint, _factory, _wallet, option, model, _buildingScale);
        option.Configure(recruitment);

        int paid = PlacementCost(_selected, position);

        if (!_wallet.TrySpend(paid, "건설"))
        {
            Destroy(building);
            return null;
        }

        _builtFrame = Time.frameCount;
        recruitment.RecordConstruction(paid);
        recruitment.Settlement = _placement ?? FoundTown();
        recruitment.ExpansionFrom = recruitment.Settlement.ExpansionVersion + (recruitment.Settlement.Disabled ? 1 : 0);

        if (recruitment.IsOutpost)
        {
            recruitment.Settlement.Posts.Add(recruitment);
            recruitment.PostStats = CGameplayStats.Active?.RegisterPost(recruitment.Settlement, position);
            recruitment.Settlement.RefreshPosts();
        }

        _wallet.Shrine?.RecordFacility(recruitment.TypeIndex);
        _built.Add(recruitment);
        Constructed++;
        CSoundManager.Bank?.Build.Play();
        CGameplayStats.Active?.Record("건설", ((SOShrineRewards.EBuilding)recruitment.TypeIndex).ToString(), paid);
        recruitment.RefreshRoof();
        InvalidateGround();
        building.SetActive(true);

        ExtendClickVolume(building, footprint.GetComponent<BoxCollider>());
        RefreshServices();
        recruitment.AssignUnhoused();
        recruitment.ShowWorkEffect(EBuildingEffect.Build);
        int repeat = _repeat ? _selected : -1;
        Cancel();

        if (option is CBossHallOption hall)
        {
            _resumeAfterChoice = repeat;
            OfferBossChoices(hall, recruitment);
        }
        else if (repeat >= 0 && CanPlaceNew(repeat))
        {
            Begin(repeat);
        }

        return recruitment;
    }

    internal bool Demolish(CRecruitmentBuilding building)
    {
        if (building == null || !building.CanDemolish || HasPendingBossChoice ||
            _wallet.Shrine?.Choosing == true || !_built.Remove(building))
        {
            return false;
        }

        if (Tool != EBuildingTool.Demolish)
        {
            Cancel();
        }

        building.ShowWorkEffect(EBuildingEffect.Demolish);
        InvalidateGround();
        building.DetachResidents();
        building.gameObject.SetActive(false);
        RefreshServices();
        _wallet.Grant(building.Refund, "철거 환불");
        CSoundManager.Bank?.Demolish.Play();
        CGameplayStats.Active?.Record("철거", ((SOShrineRewards.EBuilding)building.TypeIndex).ToString(), building.Level);
        Destroy(building.gameObject);
        return true;
    }

    private void OfferBossChoices(CBossHallOption hall, CRecruitmentBuilding recruitment)
    {
        _bossChoices.Clear();
        _offeredBosses.Clear();

        foreach (CBossHallOption.SBossCandidate candidate in hall.BossCandidates)
        {
            if (hall.Allows(candidate.Definition) && !_chosenBosses.Contains(candidate.Definition) && _offeredBosses.Add(candidate.Definition))
            {
                _bossChoices.Add(candidate);
            }
        }

        const int ChoiceLimit = 3;

        if (_bossChoices.Count > ChoiceLimit)
        {
            for (int i = 0; i < ChoiceLimit; i++)
            {
                int other = UnityEngine.Random.Range(i, _bossChoices.Count);
                (_bossChoices[i], _bossChoices[other]) = (_bossChoices[other], _bossChoices[i]);
            }

            _bossChoices.RemoveRange(ChoiceLimit, _bossChoices.Count - ChoiceLimit);
        }

        _hallAwaitingBoss = recruitment;
        BossChoicesChanged?.Invoke();
    }

    internal static void ExtendClickVolume(GameObject building, BoxCollider plot)
    {
        float bottom = plot.center.y - plot.size.y * 0.5f;
        float top = plot.center.y + plot.size.y * 0.5f;

        foreach (Renderer renderer in building.GetComponentsInChildren<Renderer>())
        {
            if (renderer is ParticleSystemRenderer)
            {
                continue;
            }

            Vector3 worldTop = renderer.bounds.center;
            worldTop.y = renderer.bounds.max.y;
            top = Mathf.Max(top, plot.transform.InverseTransformPoint(worldTop).y);
        }

        plot.size = new Vector3(plot.size.x, top - bottom, plot.size.z);
        plot.center = new Vector3(plot.center.x, (bottom + top) * 0.5f, plot.center.z);
    }

    private GameObject CreateBuilding(GameObject prefab, Vector3 position, Quaternion rotation, out CBuildingGridFootprint footprint)
    {
        if (_staging == null)
        {
            _staging = new GameObject("Inactive construction staging");
            _staging.transform.SetParent(transform, false);
            _staging.SetActive(false);
        }

        GameObject building = Instantiate(prefab, _staging.transform);
        ConfigureBuildingLod(building);
        building.SetActive(false);
        building.transform.SetParent(null, false);
        building.transform.SetPositionAndRotation(position, rotation);
        building.transform.localScale = prefab.transform.localScale * _buildingScale;
        BoxCollider plot = Array.Find(building.GetComponentsInChildren<BoxCollider>(true), candidate => candidate.name == "PlacementFootprint");
        footprint = plot.GetComponent<CBuildingGridFootprint>();

        if (footprint == null)
        {
            footprint = plot.gameObject.AddComponent<CBuildingGridFootprint>();
        }

        footprint.UsePlot(plot);
        plot.isTrigger = true;
        return building;
    }

    private Material CreatePreviewMaterial()
    {
        Material material = new Material(_previewShader);
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.SetOverrideTag("RenderType", "Transparent");
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)RenderQueue.Transparent;
        return material;
    }

    public void Cancel()
    {
        Tool = EBuildingTool.None;
        _exchangeFrom = null;
        ExchangeHover = null;
        _toolPress = null;
        _upgradeBatch.Clear();
        ClearRanges();
        ClearUpgradePreview();
        _repeat = false;
        _resumeAfterChoice = -1;
        foreach (CUnitPathFindingHandler unit in _clearingUnits)
        {
            if (unit != null)
            {
                unit.ReleaseConstructionClearance();
            }
        }

        _clearingUnits.Clear();
        _clearanceDeadline = 0f;

        if (_preview != null)
        {
            _preview.SetActive(false);
            Destroy(_preview);
        }

        if (_previewMaterial != null)
        {
            Destroy(_previewMaterial);
        }

        _preview = null;
        _previewMaterial = null;
        _clearance.Clear();
        _selected = -1;
        _pressed = false;
        _finishedFrame = Time.frameCount;
        PlacementMessage = "";
    }

    private void OnDisable()
    {
        Cancel();
        ClearDecorations();
        ClearGround();
        Shader.SetGlobalFloat(GroundStyle, 0f);
        _lastStyle = -1;
    }
}
