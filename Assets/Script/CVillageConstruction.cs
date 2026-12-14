using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
[RequireComponent(typeof(CCarrotWallet))]
public sealed class CVillageConstruction : MonoBehaviour
{
    [SerializeField] private Camera _view;
    [SerializeField] private CUnitFactory _factory;
    [SerializeField] private Shader _previewShader;
    [SerializeField] private Transform _protectedObjective;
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
    private GameObject _staging;
    private GameObject _preview;
    private CBuildingGridFootprint _previewFootprint;
    private Material _previewMaterial;
    private InputAction _pointer, _confirm, _cancel;
    private int _selected = -1;
    private int _finishedFrame = -1;
    private int _builtFrame = -1;
    private float _clearanceDeadline;
    private bool _pressed;
    private Vector2 _pressScreen;
    private Vector3 _lockedPosition;
    private Quaternion _rotation = Quaternion.identity;

    public int OptionCount => _options.Count;
    public string Label(int index) => _options[index]?.Label ?? "";
    public int Cost(int index) => _options[index]?.Cost ?? 0;
    public IReadOnlyList<CBossHallOption.SBossCandidate> BossChoices => _bossChoices;
    public bool HasPendingBossChoice => _hallAwaitingBoss != null;
    public event Action BossChoicesChanged;
    public int SelectedOption => _selected;
    public bool BlocksWorldInput => isActiveAndEnabled && (HasPendingBossChoice ||
        (_selected >= 0 && _clearanceDeadline == 0f) || _finishedFrame == Time.frameCount);
    public string PlacementMessage { get; private set; } = "";

    private void Awake() => _wallet = GetComponent<CCarrotWallet>();

    private void Start()
    {
        if (CInputDispatcher.HasInstance)
        {
            CInputDispatcher.Instance.TryGetAction("MousePosition", out _pointer);
            CInputDispatcher.Instance.TryGetAction("MouseClick", out _confirm);
            CInputDispatcher.Instance.TryGetAction("MouseRightClick", out _cancel);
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
        _rotation = Quaternion.identity;
        _preview = CreateBuilding(_options[index].Prefab, Vector3.zero, _rotation, out _previewFootprint);
        _preview.name = "Construction preview";
        _previewFootprint.enabled = false;
        _previewMaterial = CreatePreviewMaterial();

        foreach (Collider collider in _preview.GetComponentsInChildren<Collider>(true))
        {
            collider.enabled = false;
        }

        foreach (Renderer renderer in _preview.GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            Array.Fill(materials, _previewMaterial);
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        PlacementMessage = "건설할 위치를 선택하세요";
    }

    public bool CanBegin(int index)
    {
        if (HasPendingBossChoice || index < 0 || index >= OptionCount || _previewShader == null ||
            _options[index] is not CBuildingOption option || !option.IsConfigured || _wallet.Balance < option.Cost)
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
        _hallAwaitingBoss.AssignBoss(candidate);
        _chosenBosses.Add(candidate.Definition);
        _hallAwaitingBoss = null;
        _bossChoices.Clear();
        _finishedFrame = Time.frameCount;
        BossChoicesChanged?.Invoke();
    }

    private void Update()
    {
        if (_clearanceDeadline > 0f)
        {
            UpdateConstructionClearance();
            return;
        }

        if (_selected < 0 || _pointer == null || _confirm == null || _cancel == null)
        {
            return;
        }

        if (_cancel.WasPressedThisFrame())
        {
            Cancel();
            return;
        }

        if (!Application.isFocused)
        {
            _pressed = false;
            _preview.SetActive(false);
            return;
        }

        bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        UpdatePlacement(_pointer.ReadValue<Vector2>(), _confirm.WasPressedThisFrame(), _confirm.WasReleasedThisFrame(), overUi);
    }

    private void UpdatePlacement(Vector2 pointer, bool pressed, bool released, bool overUi)
    {
        bool onScreen = _view.pixelRect.Contains(pointer);
        Vector3 ground = default;
        bool onGround = onScreen && TryGround(pointer, out ground);
        bool hasPosition = onGround || (onScreen && TryPreviewPlane(pointer, out ground));

        if (!_pressed && (overUi || !hasPosition))
        {
            _preview.SetActive(false);
            return;
        }

        if (!_pressed && pressed && onGround)
        {
            _pressed = true;
            _pressScreen = pointer;
            _lockedPosition = ground;
        }

        Vector3 position = _pressed ? _lockedPosition : ground;
        Quaternion rotation = _rotation;
        bool dragged = _pressed && (pointer - _pressScreen).sqrMagnitude >= 36f;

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
                TryBuild(position, rotation);
            }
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
        bool valid = onGround && CanBuild();
        _previewMaterial.SetColor("_BaseColor", valid ? new Color(0.2f, 0.64f, 1f, 0.52f) : new Color(1f, 0.22f, 0.24f, 0.52f));
        PlacementMessage = valid
            ? (_clearance.Count > 0 ? "건설 시 아군이 자리를 비웁니다 · 우클릭으로 취소" : "클릭하여 건설 · 드래그하여 회전 · 우클릭으로 취소")
            : "이 위치에는 건설할 수 없습니다 · 우클릭으로 취소";
        return valid;
    }

    private bool CanBuild()
    {
        if (!CanBegin(_selected) || !CPathableGridHandler.HasInstance)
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
            PlacementMessage = "아군이 자리를 비우는 중입니다";
            SendClearanceOrders();
            return null;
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

        SendClearanceOrders();

        if (_clearance.Count > 0)
        {
            return;
        }

        foreach (CUnitPathFindingHandler unit in _clearingUnits)
        {
            if (unit != null && unit.IsClearingConstruction)
            {
                return;
            }
        }

        CompleteBuild(_preview.transform.position, _preview.transform.rotation);
    }

    private void SendClearanceOrders()
    {
        foreach (KeyValuePair<CUnitPathFindingHandler, Vector3> entry in _clearance)
        {
            if (entry.Key.RequestConstructionClearance(entry.Value))
            {
                _clearingUnits.Add(entry.Key);
            }
        }
    }

    private CRecruitmentBuilding CompleteBuild(Vector3 position, Quaternion rotation)
    {
        CBuildingOption option = _options[_selected];
        GameObject building = CreateBuilding(option.Prefab, position, rotation, out CBuildingGridFootprint footprint);
        CRecruitmentBuilding recruitment = building.AddComponent<CRecruitmentBuilding>();
        recruitment.Initialize(footprint, _factory, _wallet, option.Label, option.Level);
        option.Configure(recruitment);

        if (!_wallet.TrySpend(option.Cost))
        {
            Destroy(building);
            return null;
        }

        _builtFrame = Time.frameCount;
        building.SetActive(true);

        ExtendClickVolume(building, footprint.GetComponent<BoxCollider>());
        Cancel();

        if (option is CBossHallOption hall)
        {
            OfferBossChoices(hall, recruitment);
        }

        return recruitment;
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

    private static void ExtendClickVolume(GameObject building, BoxCollider plot)
    {
        float bottom = plot.center.y - plot.size.y * 0.5f;
        float top = plot.center.y + plot.size.y * 0.5f;

        foreach (Renderer renderer in building.GetComponentsInChildren<Renderer>())
        {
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

    private void OnDisable() => Cancel();
}
