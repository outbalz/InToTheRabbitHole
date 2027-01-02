#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed partial class CVillageConstruction
{
    internal CTitleVillage FilmBackdrop;
    internal void RestoreFilmPost(Transform root, GameObject view, BoxCollider plot, CTitleVillageData.SBuilding lot, int town)
    {
        CBuildingOption option = _options[lot.Kind];
        GameObject host = new("Film post");
        host.SetActive(false);
        host.transform.SetParent(root, false);
        host.transform.SetPositionAndRotation(view.transform.position, view.transform.rotation);
        CRecruitmentBuilding post = host.AddComponent<CRecruitmentBuilding>();
        post.Initialize(plot.GetComponent<CBuildingGridFootprint>(), _factory, _wallet, option, view, _buildingScale);
        post.FilmLot(plot, lot, town);
        option.Configure(post);
        host.SetActive(true);
    }
    internal void RequestFilmPaint() => _paintAfter = Time.frameCount + 2;
    internal SOBuildingProgression[] FilmModels => _options.ConvertAll(option => option.Progression).ToArray();

    internal void FilmGround(List<CRecruitmentBuilding> buildings)
    {
        foreach (CRecruitmentBuilding real in _built)
        {
            if (real && !buildings.Exists(b => (b.transform.position-real.transform.position).sqrMagnitude < .01f))
            {
                buildings.Add(real);
            }
        }
        Vector4 settings = new(_showYards ? _yardMargin : 0, _showPaths ? _pathWidth : 0,
            ShrineCenter.x + _platformOffset.x, ShrineCenter.z + _platformOffset.y);
        Vector3 growth = new(_extraRoadWidth, _extraYard, _districtRadius);
        _groundPaint ??= new CVillageGround(CPathableGridHandler.Grid);
        _groundPaint.Paint(buildings, _sunpatches, settings, _linkOutposts, growth);
        _groundPaint.Publish(this, settings);
    }
}

public sealed partial class CRecruitmentBuilding
{
    internal void FilmLot(BoxCollider plot, CTitleVillageData.SBuilding lot, int town)
    {
        _clickVolume = plot;
        _plotCenter = plot.center;
        _plotSize = plot.size;
        _isHouse = lot.Kind == 1;
        _guards = lot.Kind == 2 ? Array.Empty<CUnitManager>() : null;
        TypeIndex = lot.Kind;
        Level = lot.Level;
        Settlement = new CSettlement(town);
    }
}

public sealed partial class CTitleVillage
{
    private bool _film;
    private CTitleVillageData _snapshot;
    private readonly List<(GameObject View, BoxCollider Plot, CTitleVillageData.SBuilding Lot)> _plots = new();
    internal readonly List<GameObject> Street = new();
    internal int Plots { get; private set; }

    internal static CTitleVillage FilmRestore(CTitleVillageData data, SOBuildingProgression[] models)
    {
        GameObject host = new("12.29 · 촬영 마을");
        host.SetActive(false);
        CTitleVillage village = host.AddComponent<CTitleVillage>();
        village._film = true;
        village._snapshot = data;
        village._models = models;
        village.Restore(data);
        host.SetActive(true);
        return village;
    }

    private void RegisterPlot(GameObject view, CTitleVillageData.SBuilding lot)
    {
        BoxCollider plot = Array.Find(view.GetComponentsInChildren<BoxCollider>(true), box => box.name == "PlacementFootprint");
        if (!plot)
        {
            throw new InvalidOperationException(view.name + " · 점유 영역 없음");
        }

        if (!plot.TryGetComponent(out CBuildingGridFootprint footprint))
        {
            footprint = plot.gameObject.AddComponent<CBuildingGridFootprint>();
        }
        footprint.UsePlot(plot);
        footprint.enabled = true;
        plot.gameObject.SetActive(true);
        Plots++;
        _plots.Add((view,plot,lot));
        if (lot.Kind == 1 && lot.Position.x > 12 && lot.Position.x < 23 &&
            lot.Position.z > 15 && lot.Position.z < 22)
        {
            Street.Add(view);
        }
    }

    internal void RestoreFilmPosts(CVillageConstruction scene)
    {
        int town = 0;
        foreach (var (view, plot, lot) in _plots)
        {
            if (lot.Kind == 2)
            {
                scene.RestoreFilmPost(transform, view, plot, lot, ++town);
            }
        }
    }

    internal void PaintNow()
    {
        CVillageConstruction scene = Object.FindFirstObjectByType<CVillageConstruction>();
        List<CRecruitmentBuilding> buildings = new();
        try
        {
            foreach ((GameObject view, BoxCollider plot, CTitleVillageData.SBuilding lot) in _plots)
            {
                if (!view.activeInHierarchy)
                {
                    continue;
                }
                int town = 0, post = 0;
                float best = (lot.Position - scene.ShrineCenter).sqrMagnitude;
                foreach (CTitleVillageData.SBuilding other in _snapshot.Buildings)
                {
                    if (other.Kind != 2)
                    {
                        continue;
                    }
                    post++;
                    float d = (other.Position - lot.Position).sqrMagnitude;
                    if (d < best && lot.Kind != 3)
                    {
                        best = d;
                        town = post;
                    }
                }
                // Short-lived adapters only. Never register with the economy or tick recruitment.
                CRecruitmentBuilding b = view.AddComponent<CRecruitmentBuilding>();
                buildings.Add(b);
                b.FilmLot(plot,lot,town);
                if (lot.Kind == 1)
                {
                    scene.ApplyRoof(b,view);
                }
            }
            if (string.IsNullOrEmpty(_snapshot.Mask) || buildings.Count != _plots.Count)
            {
                scene.FilmGround(new List<CRecruitmentBuilding>(buildings));
            }
            else
            {
                CVillageConstruction.ShowTitleGround(_snapshot,_mask);
            }
        }
        finally
        {
            foreach (CRecruitmentBuilding b in buildings)
            {
                b.enabled = false;
                Destroy(b);
            }
        }
    }
}

internal static partial class CFilmStage
{
    private const string Folder = "Tools/DemoFilm/";
    private static readonly string[] Kinds = { "BossHall","House","Outpost","Greenhouse","Clinic","Armory" };
    private static readonly int[] Levels = { 1,4,9,13,16,19,20 };
    private static int _level = 19;
    private static CTitleVillage _village;
    private static bool _panel = true;
    private static Pose? _saved;
    private static readonly List<CUnitManager> Captains = new();
    private static readonly List<(CUnitManager Unit,int Version)> Attackers = new();
    private static readonly Vector2[] Sites = {
        new(9,17), new(-3,35), new(-47,4), new(43,36), new(-39,-35), new(25,-32)
    };

    private static void VillagePanel()
    {
        _panel = EditorGUILayout.Foldout(_panel,"12.29 원정 복원",true);
        if (!_panel)
        {
            return;
        }
        using (new EditorGUI.DisabledScope(_village))
        {
            _level = EditorGUILayout.IntPopup("단계",_level,Array.ConvertAll(Levels,n => "Lv."+n),Levels);
            using (new EditorGUI.DisabledScope(!Application.isPlaying || !CPathableGridHandler.HasInstance ||
                CPathableGridHandler.Grid == null || CTutorial.Blocking || Ready))
            {
                if (GUILayout.Button("빈 전투 맵에서 복원"))
                {
                    Village();
                }
            }
        }
        EditorGUILayout.HelpBox(_status ?? "튜토리얼 건너뛰기 후 사용. 다른 단계는 Play 재시작. 중간 건물과 부대 위치는 추정입니다.", MessageType.Info);
        if (!_village || !Ready)
        {
            return;
        }

        EditorGUI.BeginChangeCheck();
        float speed = EditorGUILayout.Slider("촬영 배속", Time.timeScale, 0, 2);
        if (EditorGUI.EndChangeCheck())
        {
            Time.timeScale = speed;
        }
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("구도 저장"))
        {
            Transform t = Camera.main.transform;
            _saved = new Pose(t.position,t.rotation);
        }
        if (GUILayout.Button("구도 복원") && _saved.HasValue)
        {
            if (!_fixed)
            {
                Frame();
            }
            Camera.main.transform.SetPositionAndRotation(_saved.Value.position,_saved.Value.rotation);
        }
        if (GUILayout.Button("고정 해제") && _fixed)
        {
            Frame();
        }
        EditorGUILayout.EndHorizontal();
        using (new EditorGUI.DisabledScope(_village.Street.Count == 0))
        {
            if (GUILayout.Button("서남쪽 주택 전환 · 부대가 빠진 뒤 사용"))
            {
                Street();
            }
        }
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("골목 횡단"))
        {
            CFilmingOverlay.Pin = _actor;
            _actor.RequestMove(Free(_actor.transform.position.x < 17 ? 26.25f : 9.25f,17.25f));
        }
        if (GUILayout.Button("남쪽 의료소 앞 이동"))
        {
            CFilmingOverlay.Pin = _actor;
            _actor.RequestMove(Free(-9.25f,38.25f));
        }
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.LabelField("해당 전선에 적 부대 재배치");
        string[] lanes = { "남쪽","동쪽","서쪽","북동","북서" };
        int lane = GUILayout.SelectionGrid(-1,lanes[..(Captains.Count-1)],3);
        if (lane >= 0)
        {
            Assault(lane + 1);
        }
    }

    // Events contain counts, but no lot IDs. Match each tier to surviving lots in snapshot order.
    internal static CTitleVillageData Snapshot(int level, List<string> leaders)
    {
        CTitleVillageData data = JsonUtility.FromJson<CTitleVillageData>(File.ReadAllText(Folder+"Village.json"));
        int[,] counts = new int[Kinds.Length,6];
        foreach (string line in File.ReadLines(Folder+"Events.csv"))
        {
            string[] fields = line.Split(',');
            if (!int.TryParse(fields[0],out int at) || at > level)
            {
                continue;
            }
            if (fields[1] == "대장 영입")
            {
                leaders.Add(fields[2]);
                continue;
            }
            int kind = Array.IndexOf(Kinds,fields[2]);
            int tier = fields[1] == "강화" ? int.Parse(fields[3]) : 1;
            counts[kind,tier] += fields[1] == "철거" ? -1 : 1;
        }
        int[] seen = new int[Kinds.Length];
        List<CTitleVillageData.SBuilding> lots = new();
        foreach (CTitleVillageData.SBuilding original in data.Buildings)
        {
            CTitleVillageData.SBuilding lot = original;
            int index = ++seen[lot.Kind];
            if (index > counts[lot.Kind,1])
            {
                continue;
            }
            lot.Level = 1;
            while (lot.Level < original.Level && index <= counts[lot.Kind,lot.Level+1])
            {
                lot.Level++;
            }
            lots.Add(lot);
        }
        if (lots.Count != data.Buildings.Count)
        {
            data.Mask = null;
            data.Props.RemoveAll(p => !lots.Exists(b => (b.Position-p.Position).sqrMagnitude < 12));
        }
        data.Buildings = lots;
        return data;
    }

    internal static void Village()
    {
        CVillageConstruction scene = Object.FindFirstObjectByType<CVillageConstruction>();
        if (!scene || scene.Buildings.Count != 0 || Ready || _village)
        {
            _status = "새 전투 맵이 필요합니다.";
            return;
        }
        List<string> leaders = new();
        CTitleVillageData data = Snapshot(_level,leaders);
        Object.FindFirstObjectByType<CEnemyWaveSpawner>().HoldOpening = true;
        _village = CTitleVillage.FilmRestore(data,scene.FilmModels);
        _village.RestoreFilmPosts(scene);
        scene.FilmBackdrop = _village;
        scene.RequestFilmPaint();
        CPathableGridHandler.Instance.StartCoroutine(Deploy(leaders));
    }

    private static Vector3 Free(float x,float z)
    {
        CGrid<bool> grid = CPathableGridHandler.Grid;
        grid.GetXY(new Vector3(x,0,z),out int col,out int row);
        for (int r=0; r<=16; r++)
        {
            for (int i=-r; i<=r; i++)
            {
                for (int j=-r; j<=r; j++)
                {
                    int a = col+i, b = row+j;
                    if (Math.Max(Math.Abs(i),Math.Abs(j)) == r && a>=0 && b>=0 && a<grid.Width && b<grid.Height && grid[a,b])
                    {
                        return grid.GetWorldPosition(a,b);
                    }
                }
            }
        }
        throw new InvalidOperationException("촬영 위치에 통행 가능한 칸이 없습니다.");
    }

    private static IEnumerator Deploy(List<string> leaders)
    {
        for (int i=0; i<5; i++)
        {
            yield return null;
        }
        Captains.Clear();
        Attackers.Clear();
        CUnitFactory factory = Object.FindFirstObjectByType<CUnitFactory>();
        SOUnitDefinition support = Definition("MobRabbit_M1Garand");
        SOUnitDefinition[] units = Resources.FindObjectsOfTypeAll<SOUnitDefinition>();
        int count = 0;
        foreach (string name in leaders)
        {
            SOUnitDefinition leader = Array.Find(units,d => d.DisplayName == name);
            if (!leader)
            {
                throw new InvalidOperationException(name);
            }
            Vector2 site = Sites[Captains.Count];
            Vector3 p = Free(site.x,site.y);
            Quaternion turn = Quaternion.LookRotation(Captains.Count == 0 ? Vector3.right : Vector3.ProjectOnPlane(p,Vector3.up));
            CUnitManager captain = factory.Spawn(leader,p,turn);
            Captains.Add(captain);
            for (int i=0; i<8; i++)
            {
                Vector3 q = p + turn * new Vector3((i%4-1.5f)*1.2f,0,-1.5f-i/4*1.3f);
                if (factory.Spawn(support,Free(q.x,q.z),turn,captain))
                {
                    count++;
                }
            }
        }
        _actor = Captains[0];
        _version = _actor.SpawnVersion;
        CFilmingOverlay.Pin = _actor;
        _status = $"Lv.{_level} · 건물 {_village.Plots} · 대장 {Captains.Count} · 부하 {count} · 비교 주택 {_village.Street.Count}";
    }

    internal static void Street()
    {
        foreach (GameObject house in _village.Street)
        {
            house.SetActive(!house.activeSelf);
        }
        Object.FindFirstObjectByType<CVillageConstruction>().RequestFilmPaint();
    }

    internal static void Assault(int index)
    {
        CUnitFactory factory = Object.FindFirstObjectByType<CUnitFactory>();
        foreach ((CUnitManager unit,int version) in Attackers)
        {
            if (unit && unit.SpawnVersion == version && unit.IsAlive)
            {
                factory.Despawn(unit);
            }
        }
        Attackers.Clear();
        CUnitManager captain = Captains[index];
        if (!captain || !captain.IsAlive)
        {
            return;
        }
        CFilmingOverlay.Pin = captain;
        Vector3 p = captain.transform.position;
        Vector3 dir = index == 0 ? Vector3.right : Vector3.ProjectOnPlane(p,Vector3.up).normalized;
        for (int i=0; i<4; i++)
        {
            Vector3 q = p+dir*10+Vector3.Cross(dir,Vector3.up)*(i-1.5f);
            CUnitManager enemy = factory.Spawn(Definition("WolfRifle"),Free(q.x,q.z),Quaternion.LookRotation(-dir));
            if (enemy)
            {
                Attackers.Add((enemy,enemy.SpawnVersion));
                enemy.RequestMove(p,true);
            }
        }
    }
}
#endif
