#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

internal sealed class CFilmingWindow : EditorWindow
{
    [MenuItem("Tools/Demo/촬영 시각화")]
    internal static void Open() => GetWindow<CFilmingWindow>("촬영 시각화");

    private void OnEnable()
    {
        EditorApplication.update += Attach;
    }

    private void OnDisable()
    {
        EditorApplication.update -= Attach;
        CFilmingOverlay.Visible = false;
    }

    private static void Attach()
    {
        if (EditorApplication.isPlaying && EditorApplication.isPlayingOrWillChangePlaymode &&
            !EditorApplication.isCompiling && CFilmingOverlay.Visible && CFilmingOverlay.Active == null &&
            CPathableGridHandler.HasInstance)
        {
            GameObject host = new GameObject("Demo • 촬영 전용") { hideFlags = HideFlags.HideAndDontSave };
            host.AddComponent<CFilmingOverlay>();
        }
    }

    private Vector2 _scroll;
    private void OnGUI()
    {
        _scroll = EditorGUILayout.BeginScrollView(_scroll);
        CFilmStage.Panel();
        EditorGUILayout.HelpBox("전투 Play 모드 · 선택한 첫 대장 기준. 미선택 시 화면 중앙에 가까운 대장. 대상 고정은 적·부하도 가능합니다.", MessageType.Info);
        CFilmingOverlay.Visible = GUILayout.Toggle(CFilmingOverlay.Visible, "게임 화면에 표시", "Button");
        CFilmingOverlay.Pin = (CUnitManager)EditorGUILayout.ObjectField("대상 고정", CFilmingOverlay.Pin, typeof(CUnitManager), true);
        EditorGUILayout.LabelField("현재 대상", CFilmingOverlay.Focus != null ? CFilmingOverlay.Focus.name : "—");
        CFilmingOverlay.Radius = EditorGUILayout.IntSlider("표시 반경 (셀)", CFilmingOverlay.Radius, 5, 40);
        CFilmingOverlay.Opacity = EditorGUILayout.Slider("불투명도", CFilmingOverlay.Opacity, .15f, 1f);
        CFilmingOverlay.Center = EditorGUILayout.Toggle("그리드·방향장 화면 중심", CFilmingOverlay.Center);

        for (int i = 0; i < CFilmingOverlay.Names.Length; i++)
        {
            if (i == 0 || i == 6 || i == 12)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField(i == 0 ? "공간과 경로" : i == 6 ? "부대와 교전" : "표현과 부하", EditorStyles.boldLabel);
            }

            CFilmingOverlay.Show[i] = EditorGUILayout.ToggleLeft(CFilmingOverlay.Names[i], CFilmingOverlay.Show[i]);
        }

        if (GUILayout.Button("모두 끄기"))
        {
            System.Array.Clear(CFilmingOverlay.Show, 0, CFilmingOverlay.Show.Length);
        }

        EditorGUILayout.HelpBox("탐색 셀은 켠 뒤 새 이동 명령이 필요합니다. LOD는 카메라 투영 추정치입니다. 성능 표시는 편집기와 오버레이 비용을 포함합니다.", MessageType.None);
        EditorGUILayout.EndScrollView();
    }
}

[DefaultExecutionOrder(31000)]
public sealed class CFilmingOverlay : MonoBehaviour
{
    internal static readonly string[] Names = {
        "통행 가능 · 청록", "지형 차단 · 빨강", "건물 점유 · 금색",
        "마지막 탐색 셀 · 보라", "이동 경로와 목적지 · 금색", "공유 Flow Field · 청록",
        "대장 궤적 · 파랑", "부하 위치와 대열 목표 · 하늘색", "탐지 · 청록 / 사거리 · 금색",
        "표적 탐색 구역 · 보라", "현재 공격 대상 · 빨강", "예비대·지원·합류",
        "LOD 추정 단계", "포즈 갱신 주기", "프레임·유닛·렌더러", "화면 범례"
    };
    internal static readonly bool[] Show = new bool[Names.Length];
    internal static bool Visible, Center;
    internal static float Opacity = .9f;
    internal static int Radius = 16;
    internal static CUnitManager Pin, Focus;
    internal static CFilmingOverlay Active;
    private static readonly Color Mint = new(.14f, 1f, .81f), Gold = new(1f, .79f, .2f),
        Red = new(1f,.23f,.18f), Purple = new(.81f,.52f,1f), Blue = new(.22f,.7f,1f);
    private readonly List<int> _visited = new();
    private readonly List<(Vector2 Point, string Text, Color Tint)> _labels = new();
    private CUnitManager _owner;
    private int _version;
    private CUnitManager[] _units = System.Array.Empty<CUnitManager>();
    private CVillageConstruction _village;
    private Camera _cam;
    private CGrid<bool> _grid;
    private Material _ink;
    private GUIStyle _style;
    private double _refresh;
    private int _ally, _enemy, _renderers;
    private float _ms;
    private bool _counted;
    private readonly Dictionary<LODGroup, LOD[]> _levels = new();
    private readonly Dictionary<Vector2Int,Vector2> _labelZones = new();

    private void Awake()
    {
        Active = this;
        _ink = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
        _ink.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        _ink.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        _ink.SetInt("_Cull", 0);
        _ink.SetInt("_ZWrite", 0);
        _ink.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
    }

    private void OnDestroy()
    {
        if (Active == this)
        {
            Active = null;
            Focus = null;
        }

        if (_ink != null)
        {
            DestroyImmediate(_ink);
        }
    }

    internal static void RecordSearch(CUnitManager unit, SNavigationJob job)
    {
        if (!Visible || !Show[3] || !Active || !unit || unit != ResolveSelection())
        {
            return;
        }

        Active._owner = unit;
        Active._version = unit.SpawnVersion;
        Active._visited.Clear();

        for (int i = 0; i < job.Nodes.Length; ++i)
        {
            // Positive stamps in the same array describe coarse regions, not cells.
            if (job.Nodes[i].Stamp == -job.Stamp)
            {
                Active._visited.Add(i);
            }
        }
    }

    private static CUnitManager ResolveSelection()
    {
        if (Pin && Pin.isActiveAndEnabled && Pin.IsAlive)
        {
            return Pin;
        }

        if (CUnitSelectionManager.HasInstance && CUnitSelectionManager.Instance.SelectedUnits.Count > 0)
        {
            return CUnitSelectionManager.Instance.SelectedUnits[0];
        }

        return Focus;
    }

    private void LateUpdate()
    {
        if (!Visible || System.Array.IndexOf(Show, true) < 0 || !CPathableGridHandler.HasInstance)
        {
            _grid = null;
            return;
        }

        _cam = Camera.main;
        _grid = CPathableGridHandler.Grid;

        if (!_cam || _grid == null)
        {
            return;
        }

        _ms = Mathf.Lerp(_ms, Time.unscaledDeltaTime * 1000f, .1f);
        double now = Time.realtimeSinceStartupAsDouble;

        if (now >= _refresh || Show[14] && !_counted)
        {
            _refresh = now + .35;
            _units = FindObjectsByType<CUnitManager>(FindObjectsSortMode.None);
            _counted = Show[14];

            if (_counted)
            {
                _renderers = 0;

                foreach (Renderer item in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                {
                    if (item.isVisible && item.enabled)
                    {
                        _renderers++;
                    }
                }
            }
        }

        if (Show[11] && !_village)
        {
            _village = FindFirstObjectByType<CVillageConstruction>();
        }

        Focus = null;
        Focus = ResolveSelection();
        float best = Focus ? -1 : float.MaxValue;
        _ally = _enemy = 0;

        foreach (CUnitManager u in _units)
        {
            if (!Live(u))
            {
                continue;
            }

            if (u.Role == EUnitNavigationRole.Enemy)
            {
                _enemy++;
            }
            else
            {
                _ally++;
            }

            if (best >= 0 && u.CanBeSelected)
            {
                Vector3 p = _cam.WorldToViewportPoint(u.transform.position);
                float d = new Vector2(p.x - .5f, p.y - .5f).sqrMagnitude;

                if (p.z > 0 && d < best)
                {
                    best = d;
                    Focus = u;
                }
            }
        }
    }

    private static bool Live(CUnitManager u) => u && u.isActiveAndEnabled && u.IsAlive && u.Navigation;
    private bool Valid(int id) => id >= 0 && id < _grid.Width * _grid.Height;
    private Vector3 Cell(int id) => _grid.GetWorldPosition(id % _grid.Width, id / _grid.Width);
    private Vector3 Project(Vector3 world)
    {
        Vector3 p = _cam.WorldToScreenPoint(world);
        p.y = Screen.height - p.y;
        return p;
    }

    private void OnGUI()
    {
        if (!Visible || Event.current.type != EventType.Repaint || !_cam || _grid == null || !_ink ||
            !CPathableGridHandler.HasInstance || _grid != CPathableGridHandler.Grid)
        {
            return;
        }

        GUI.depth = -1000;
        _labels.Clear();
        _labelZones.Clear();
        GL.PushMatrix();
        GL.LoadPixelMatrix(0, Screen.width, Screen.height, 0);
        _ink.SetPass(0);
        GL.Begin(GL.QUADS);

        try
        {
            Draw();
        }
        finally
        {
            GL.End();
            GL.PopMatrix();
        }

        _style ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
        _style.fontSize = Mathf.Clamp(Screen.height / 58, 13, 24);

        foreach ((Vector2 point, string label, Color tint) in _labels)
        {
            Vector2 size = _style.CalcSize(new GUIContent(label)) + new Vector2(12, 4);
            Rect rect = new Rect(point - size / 2, size);
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, new Color(.02f,.04f,.09f,.86f * Opacity), 0, 4);
            _style.normal.textColor = tint * new Color(1,1,1,Opacity);
            GUI.Label(rect, label, _style);
        }
    }

    private void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color tint, float alpha)
    {
        tint.a = alpha * Opacity;
        GL.Color(tint);
        GL.Vertex3(a.x,a.y,0);
        GL.Vertex3(b.x,b.y,0);
        GL.Vertex3(c.x,c.y,0);
        GL.Vertex3(d.x,d.y,0);
    }

    private void Line(Vector3 from, Vector3 to, Color tint, float width = 2, bool arrow = false)
    {
        Vector3 a = Project(from), b = Project(to);

        if (a.z <= 0 || b.z <= 0)
        {
            return;
        }

        Vector2 start = a, end = b;
        Vector2 along = (end - start).normalized;
        Vector2 side = new Vector2(-along.y, along.x);
        Vector2 w = side * width * .5f;
        Quad(start - w, start + w, end + w, end - w, tint, 1);

        if (arrow)
        {
            float l = Mathf.Min(Vector2.Distance(start,end) * .48f, width * 4);
            Vector2 basePoint = end - along * l;
            Quad(end, basePoint + side * l * .55f, basePoint - side * l * .55f, end, tint, 1);
        }
    }

    private void Tile(Vector3 p, float size, Color tint, float alpha)
    {
        Vector3 x = Vector3.right * size * .47f, z = Vector3.forward * size * .47f;
        Vector3 a = Project(p-x-z), b = Project(p+x-z), c = Project(p+x+z), d = Project(p-x+z);

        if (a.z > 0 && b.z > 0 && c.z > 0 && d.z > 0)
        {
            Quad(a,b,c,d,tint,alpha);
        }
    }

    private void Ring(Vector3 p, float radius, Color tint, int segments = 24)
    {
        Vector3 a = p + Vector3.right * radius;

        for (int i = 1; i <= segments; i++)
        {
            float t = i * Mathf.PI * 2 / segments;
            Vector3 b = p + new Vector3(Mathf.Cos(t),0,Mathf.Sin(t)) * radius;
            Line(a,b,tint);
            a = b;
        }
    }

    private void Draw()
    {
        CUnitManager unit = Live(Focus) ? Focus : null;
        CUnitManager leader = unit && unit.Leader ? unit.Leader : unit;
        float size = _grid.CellSize;
        Vector3 origin = _grid.OriginPosition;
        Vector3 center = unit ? unit.transform.position : origin;

        if (Center || !unit)
        {
            Ray ray = _cam.ViewportPointToRay(new Vector3(.5f,.5f,0));

            if (CPathableGridHandler.Instance.TryGetGroundPoint(ray, out Vector3 hit))
            {
                center = hit;
            }
            else if (new Plane(Vector3.up, center).Raycast(ray, out float t))
            {
                center = ray.GetPoint(t);
            }
        }

        _grid.GetXY(center, out int cx, out int cy);

        if (Show[0] || Show[1] || Show[2] || Show[5])
        {
            for (int y = Mathf.Max(0,cy-Radius); y <= Mathf.Min(_grid.Height-1,cy+Radius); y++)
            {
                for (int x = Mathf.Max(0,cx-Radius); x <= Mathf.Min(_grid.Width-1,cx+Radius); x++)
                {
                    int id = y * _grid.Width + x;
                    int kind = _grid[x,y] ? 0 : CPathableGridHandler.Instance.FilmBuilding(id) ? 2 : 1;
                    Vector3 p = Cell(id);

                    // Void cells use the grid origin below the cliff. Project their
                    // footprint onto the viewed play surface so adjacent tiles meet.
                    if (kind == 1 && Mathf.Approximately(p.y, origin.y))
                    {
                        p.y = center.y;
                    }

                    if (Show[kind])
                    {
                        Tile(p,size, kind == 0 ? Mint : kind == 1 ? Red : Gold,kind == 0 ? .22f : .47f);
                    }

                    if (Show[5] && leader && leader.Navigation.FilmFieldGoal >= 0)
                    {
                        int next = leader.Navigation.FilmDirection(id);

                        if (Valid(next) && next != id)
                        {
                            Vector3 v = (Cell(next)-p).normalized * size * .38f;
                            Line(p-v,p+v,Mint,1.6f,true);
                        }
                    }
                }
            }
        }

        if (unit)
        {
            DrawUnit(unit, leader);
        }

        if (Show[11] && _village)
        {
            _village.FilmTransfers(this);
        }

        if (Show[7] || Show[11] || Show[12] || Show[13])
        {
            foreach (CUnitManager u in _units)
            {
                if (!Live(u))
                {
                    continue;
                }

                Vector3 p = u.transform.position;
                CUnitPathFindingHandler nav = u.Navigation;

                if (Show[7] && leader && u.Leader == leader)
                {
                    Ring(p,.27f,Blue,12);
                    int slot = nav.FilmSlot >= 0 ? nav.FilmSlot : nav.FilmNext;

                    if (Valid(slot))
                    {
                        Line(p,Cell(slot),Blue,2,true);
                        Tile(Cell(slot),size,Blue,.6f);
                    }
                }

                if (Show[11])
                {
                    if (nav.FilmReserve is Vector3 rear)
                    {
                        Ring(p,.34f,Mint,12);
                        Line(p,rear,Mint,1.5f,true);
                        Ring(rear,.6f,Gold);
                    }
                    else if (nav.Joining && u.Leader)
                    {
                        Line(p,u.Leader.transform.position,Gold,2,true);
                        Ring(p,.35f,Gold,12);
                    }
                }

                if (Show[12] || Show[13])
                {
                    Pose(u,p);
                }
            }
        }

        if (Show[14])
        {
            _labels.Add((new Vector2(Screen.width*.5f,Screen.height*.15f),
                $"Editor  {_ms:F1} ms  ·  {1000f / Mathf.Max(.01f,_ms):F0} FPS  |  아군 {_ally}  적 {_enemy}  |  가시 Renderer {_renderers}",Color.white));
        }

        if (Show[15])
        {
            float y = Screen.height * .22f;

            for (int i = 0; i < Names.Length-1; i++)
            {
                if (Show[i])
                {
                    _labels.Add((new Vector2(Screen.width*.14f,y),Names[i],Color.white));
                    y += Mathf.Clamp(Screen.height/58,13,24) + 12;
                }
            }
        }
    }

    private void DrawUnit(CUnitManager unit, CUnitManager leader)
    {
        Vector3 p = unit.transform.position;
        CUnitPathFindingHandler nav = unit.Navigation;
        float size = _grid.CellSize;

        if (Show[3] && _owner == unit && _version == unit.SpawnVersion)
        {
            foreach (int id in _visited)
            {
                if (Valid(id))
                {
                    Tile(Cell(id),size,Purple,.45f);
                }
            }
        }

        if (Show[4])
        {
            Vector3 a = p;

            for (int i = nav.FilmStepIndex; i < nav.FilmSteps.Count; i++)
            {
                Vector3 b = Cell(nav.FilmSteps[i]);
                Line(a,b,Gold,3);
                a = b;
            }

            if (Valid(nav.FilmNext))
            {
                Line(a,Cell(nav.FilmNext),Gold,3);
                a = Cell(nav.FilmNext);
            }

            foreach (int id in nav.FilmPath)
            {
                Line(a,Cell(id),Gold,3);
                a = Cell(id);
            }

            if (Valid(nav.FilmGoal))
            {
                Ring(Cell(nav.FilmGoal),size,Gold);
            }
        }

        if (Show[6])
        {
            IReadOnlyList<int> trail = leader.Navigation.FilmTrail;

            for (int i = 1; i < trail.Count; i++)
            {
                Line(Cell(trail[i-1]),Cell(trail[i]),Blue,3);
            }
        }

        if (!unit.Combat || !unit.Combat.isActiveAndEnabled)
        {
            return;
        }

        if (Show[9])
        {
            float range = unit.Combat.FilmRange;
            int stride = CCombatTargetSearch.FilmBucket;
            float bucket = stride * size;
            Vector3 lower = _grid.OriginPosition - new Vector3(.5f,0,.5f) * size;
            Vector3 offset = p - lower;

            int maxX = Mathf.Min((_grid.Width-1)/stride, Mathf.FloorToInt((offset.x+range)/bucket));
            int maxY = Mathf.Min((_grid.Height-1)/stride, Mathf.FloorToInt((offset.z+range)/bucket));

            for (int y = Mathf.Max(0,Mathf.FloorToInt((offset.z-range)/bucket)); y <= maxY; y++)
            {
                for (int x = Mathf.Max(0,Mathf.FloorToInt((offset.x-range)/bucket)); x <= maxX; x++)
                {
                    Vector3 point = lower + new Vector3(x+.5f,0,y+.5f)*bucket;
                    point.y = p.y;
                    Tile(point,bucket,Purple,.32f);
                }
            }
        }

        if (Show[8])
        {
            Ring(p,unit.Combat.FilmRange,Mint,80);
            Ring(p,unit.Combat.AttackRadius,Gold,64);
        }

        if (Show[10] && unit.Combat.FilmTarget is Vector3 target)
        {
            Line(p,target,Red,3,true);
            Ring(target,.45f,Red);
        }
    }

    internal void Transfer(CUnitManager unit, Vector3 destination, string from, string to)
    {
        Vector3 p = unit.transform.position;
        Line(p,destination,Purple,3,true);
        Ring(p,.45f,Purple);
        Label(p,$"{from} → {to}",Purple);
    }

    private void Label(Vector3 p, string text, Color color)
    {
        Vector3 s = Project(p + Vector3.up * 1.65f);

        if (s.z > 0 && s.x > 0 && s.y > 0 && s.x < Screen.width && s.y < Screen.height)
        {
            _labels.Add((s,text,color));
        }
    }

    private void Pose(CUnitManager unit, Vector3 p)
    {
        Vector3 screen = _cam.WorldToViewportPoint(p);

        if (screen.z <= 0 || screen.x < 0 || screen.x > 1 || screen.y < 0 || screen.y > 1)
        {
            return;
        }

        Color color = Color.white;
        string text = "";

        if (Show[12] && unit.TryGetComponent(out LODGroup group) && group.enabled)
        {
            if (!_levels.TryGetValue(group,out LOD[] levels))
            {
                levels = group.GetLODs();
                _levels.Add(group,levels);
            }

            Vector3 scale = group.transform.lossyScale;
            float distance = Vector3.Distance(_cam.transform.position,group.transform.TransformPoint(group.localReferencePoint));
            float half = _cam.orthographic ? _cam.orthographicSize : distance * Mathf.Tan(_cam.fieldOfView*Mathf.Deg2Rad*.5f);
            float h = group.size * Mathf.Max(Mathf.Abs(scale.x),Mathf.Max(Mathf.Abs(scale.y),Mathf.Abs(scale.z))) * QualitySettings.lodBias / Mathf.Max(.001f,2*half);
            int index = QualitySettings.maximumLODLevel;

            while (index < levels.Length && h < levels[index].screenRelativeTransitionHeight)
            {
                index++;
            }

            color = index == 0 ? Mint : index == 1 ? Gold : Purple;
            text = index < levels.Length ? $"~L{index}" : "~Cull";
        }

        if (Show[13] && unit.Animation != null && unit.Animation.enabled)
        {
            float interval = unit.Animation.FilmInterval;
            text += interval > 0 ? $" {1f/interval:F0}Hz" : " Full";
        }

        if (text.Length > 0)
        {
            Vector3 s = Project(p + Vector3.up * 1.65f);
            float em = Mathf.Clamp(Screen.height / 58, 13, 24);
            Vector2Int zone = new(Mathf.FloorToInt(s.x / (em * 6)), Mathf.FloorToInt(s.y / (em * 2)));

            for (int y = zone.y - 1; y <= zone.y + 1; y++)
            {
                for (int x = zone.x - 1; x <= zone.x + 1; x++)
                {
                    if (_labelZones.TryGetValue(new Vector2Int(x,y), out Vector2 point) &&
                        Mathf.Abs(point.x-s.x) < em * 6 && Mathf.Abs(point.y-s.y) < em * 2)
                    {
                        return;
                    }
                }
            }

            _labelZones[zone] = s;
            Label(p,text,color);
        }
    }
}

internal sealed partial class CCombatTargetSearch
{
    internal const int FilmBucket = CellsPerBucket;
}
#endif
