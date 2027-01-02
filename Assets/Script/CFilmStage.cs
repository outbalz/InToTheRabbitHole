#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

// A take exists only in the running battle scene. Stop Play Mode to discard the whole take.
internal static partial class CFilmStage
{
    private static CUnitManager _actor;
    private static int _version;
    private static GameObject _gate;
    private static CRTSCameraController _fixed;
    private static Vector3 _position;
    private static Quaternion _rotation;
    private static string _status;
    private static bool _open;
    private static bool Ready => _actor && _actor.SpawnVersion == _version && _actor.CanBeSelected;
    private static readonly string[] Shots = {
        "일반", "건설 격자", "경로", "방향장", "대열", "탐지", "표적", "충원", "LOD", "포즈", "부하 확인"
    };
    private static readonly int[][] Layers = {
        Array.Empty<int>(), new[]{0,1,2}, new[]{2,3,4}, new[]{5}, new[]{6,7}, new[]{8,9},
        new[]{8,10}, new[]{11}, new[]{12}, new[]{13}, new[]{14}
    };

    internal static void Shot(int i)
    {
        bool[] mask = CFilmingOverlay.Show;
        Array.Clear(mask,0,mask.Length);

        foreach (int layer in Layers[i])
        {
            mask[layer] = true;
        }

        CFilmingOverlay.Radius = i == 3 ? 10 : 24;
        CFilmingOverlay.Center = i == 1;
        CFilmingOverlay.Visible = i != 0;
    }

    internal static void Panel()
    {
        EditorGUILayout.LabelField("10분 시연 · 표시 프리셋", EditorStyles.boldLabel);
        int shot = GUILayout.SelectionGrid(-1, Shots, 3);

        if (shot >= 0)
        {
            Shot(shot);
        }

        VillagePanel();
        _open = EditorGUILayout.Foldout(_open,"플레이 모드 실험 배치",true);

        if (!_open)
        {
            return;
        }

        EditorGUILayout.HelpBox("새 전투 씬에서 튜토리얼 전체를 건너뛴 직후 사용하세요. 배치 시 정규 공세를 보류합니다. 시험용 유닛과 주택은 현재 판에만 추가됩니다. 각 실험 뒤 Play를 종료하세요.",MessageType.Info);
        bool playing = Application.isPlaying && CPathableGridHandler.HasInstance &&
            CPathableGridHandler.Grid != null && !CTutorial.Blocking;

        using (new EditorGUI.DisabledScope(!playing))
        {
            using (new EditorGUI.DisabledScope(Ready))
            {
                if (GUILayout.Button("열정적인 토끼와 부하 8명 배치"))
                {
                    Prepare();
                }
            }

            using (new EditorGUI.DisabledScope(!Ready))
            {
                if (GUILayout.Button(_fixed ? "자유 카메라 복원" : "통로 고정 구도"))
                {
                    Frame();
                }

                EditorGUILayout.BeginHorizontal();

                if (GUILayout.Button("주택 통로 전환"))
                {
                    Gate();
                }

                if (GUILayout.Button("건너편 이동"))
                {
                    March();
                }

                EditorGUILayout.EndHorizontal();
                EditorGUILayout.BeginHorizontal();

                if (GUILayout.Button("대장 근접 추적"))
                {
                    if (_fixed)
                    {
                        Frame();
                    }

                    UnityEngine.Object.FindFirstObjectByType<CRTSCameraController>()?.FocusOn(_actor);
                }

                if (GUILayout.Button("적 접근"))
                {
                    Hostiles();
                }

                EditorGUILayout.EndHorizontal();
            }
        }

        if (playing && !string.IsNullOrEmpty(_status))
        {
            EditorGUILayout.HelpBox(_status,MessageType.None);
        }
    }

    internal static void Frame()
    {
        if (_fixed)
        {
            _fixed.transform.SetPositionAndRotation(_position,_rotation);
            _fixed.enabled = true;
            _fixed = null;
            return;
        }

        _fixed = UnityEngine.Object.FindFirstObjectByType<CRTSCameraController>();

        if (!_fixed || !_fixed.enabled)
        {
            _fixed = null;
            return;
        }

        _position = _fixed.transform.position;
        _rotation = _fixed.transform.rotation;
        _fixed.enabled = false;
        _fixed.transform.position = new Vector3(0,20,23);
        _fixed.transform.LookAt(new Vector3(0,1,12));
    }

    private static Vector3 Point(float x,float z)
    {
        CGrid<bool> grid = CPathableGridHandler.Grid;
        grid.GetXY(new Vector3(x,0,z),out int col,out int row);
        return grid.GetWorldPosition(col,row);
    }

    private static SOUnitDefinition Definition(string id) =>
        Array.Find(Resources.FindObjectsOfTypeAll<SOUnitDefinition>(), d => d.name == id);

    internal static void Prepare()
    {
        CVillageConstruction village = UnityEngine.Object.FindFirstObjectByType<CVillageConstruction>();
        CUnitFactory factory = UnityEngine.Object.FindFirstObjectByType<CUnitFactory>();
        SOUnitDefinition leader = Definition("RedRabbitLeader");
        SOUnitDefinition support = Definition("MobRabbit_M1Garand");

        if (!village || village.Buildings.Count != 0 || !factory || !leader || !support || Ready)
        {
            _status = "건설 전의 새 RTS_BattleMap에서 시작하세요. 유닛 원본도 확인하세요.";
            return;
        }

        _actor = factory.Spawn(leader,Point(-10,12),Quaternion.LookRotation(Vector3.right));

        if (!_actor)
        {
            _status = "대장 배치 실패. 빈 씬으로 재시작하세요.";
            return;
        }

        _version = _actor.SpawnVersion;
        CFilmingOverlay.Pin = _actor;
        CEnemyWaveSpawner waves = UnityEngine.Object.FindFirstObjectByType<CEnemyWaveSpawner>();

        if (waves)
        {
            waves.HoldOpening = true;
        }

        int count = 0;

        for (int i = 0; i < 8; ++i)
        {
            Vector3 p = Point(-12-i/4*1.5f,10+i%4*1.5f);

            if (factory.Spawn(support,p,_actor.transform.rotation,_actor))
            {
                count++;
            }
        }

        _status = $"대장 1명 · 부하 {count}명 배치. 카메라를 신단 남쪽 길목으로 옮기세요.";
    }

    internal static void Gate()
    {
        if (!_gate)
        {
            CVillageConstruction village = UnityEngine.Object.FindFirstObjectByType<CVillageConstruction>();
            _gate = new GameObject("촬영용 통로");
            _gate.SetActive(false);

            foreach (float z in new[]{7.5f,11f,16.5f,20f})
            {
                village.FilmHouse(_gate.transform,Point(0,z));
            }
        }

        _gate.SetActive(!_gate.activeSelf);
        Shot(1);
        _status = "주택은 길찾기용 점유 영역만 등록합니다. 부대가 통로를 벗어난 뒤 전환하세요.";
    }

    internal static void March()
    {
        CFilmingOverlay.Pin = _actor;
        _actor.RequestMove(_actor.transform.position.x < 0 ? Point(11,15) : Point(-10,12));
    }

    internal static void Hostiles()
    {
        SOUnitDefinition type = Definition("WolfRifle");
        CUnitFactory factory = UnityEngine.Object.FindFirstObjectByType<CUnitFactory>();

        if (!type || !factory)
        {
            _status = "적 유닛 원본을 찾지 못했습니다.";
            return;
        }

        Vector3 p = _actor.transform.position;
        float side = p.x < 0 ? 1 : -1;
        int count = 0;

        for (int i = 0; i < 4; ++i)
        {
            CUnitManager enemy = factory.Spawn(type,Point(p.x+side*10,p.z+i-2),Quaternion.LookRotation(Vector3.left*side));

            if (enemy)
            {
                enemy.RequestMove(p,true);
                count++;
            }
        }

        _status = $"적 {count}명 배치. 탐지 → 표적 순으로 전환하세요.";
    }
}

public sealed partial class CVillageConstruction
{
    internal void FilmHouse(Transform parent,Vector3 point)
    {
        CBuildingOption house = _options.Find(option => option is CRecruitHouseOption);
        GameObject model = CreateBuilding(RenderModel(house.Prefab),point,Quaternion.identity,out CBuildingGridFootprint footprint);
        model.transform.SetParent(parent,true);
        model.SetActive(true);
    }
}
#endif
