using UnityEditor;
using UnityEngine;

public sealed class CVillagePlayTools : EditorWindow
{
    [SerializeField] private int _amount = 10000;
    private CCarrotWallet _wallet;

    [MenuItem("Tools/Rabbit Hole/게임플레이 통계 폴더")]
    private static void OpenStats()
    {
        string path = System.IO.Path.Combine(Application.persistentDataPath, "GameplayStats");

        if (System.IO.Directory.Exists(path))
        {
            EditorUtility.RevealInFinder(path);
        }
        else
        {
            EditorUtility.DisplayDialog("게임플레이 통계", "전투 맵에서 통계 기록을 켜고 플레이하면 기록이 생성됩니다.", "확인");
        }
    }

    [MenuItem("Tools/Rabbit Hole/플레이 테스트")]
    private static void Open()
    {
        GetWindow<CVillagePlayTools>("플레이 테스트").minSize = new Vector2(315, 420);
    }

    private void OnInspectorUpdate()
    {
        Repaint();
    }

    private static bool Toggle(SerializedObject settings, string field, string label)
    {
        SerializedProperty property = settings.FindProperty(field);
        bool value = EditorGUILayout.ToggleLeft(label, property.boolValue);

        if (value != property.boolValue)
        {
            property.boolValue = value;
        }

        return value;
    }

    private void OnGUI()
    {
        if (!EditorApplication.isPlaying)
        {
            EditorGUILayout.HelpBox("전투 맵에서 플레이 모드를 시작하세요.", MessageType.Info);
            return;
        }

        if (_wallet == null)
        {
            _wallet = FindFirstObjectByType<CCarrotWallet>();
        }

        if (_wallet == null || _wallet.Shrine == null)
        {
            EditorGUILayout.HelpBox("활성화된 당근 신단을 찾을 수 없습니다.", MessageType.Info);
            return;
        }

        CCarrotShrine shrine = _wallet.Shrine;

        if (!string.IsNullOrEmpty(_wallet.StatsFolder) && GUILayout.Button("게임플레이 통계 저장 및 폴더 열기"))
        {
            _wallet.SaveStats();
            EditorUtility.RevealInFinder(System.IO.Path.Combine(_wallet.StatsFolder, "levels.csv"));
        }
        EditorGUILayout.Space();
        EditorGUILayout.LabelField($"당근  {_wallet.Balance:N0}", EditorStyles.boldLabel);
        _amount = Mathf.Clamp(EditorGUILayout.IntField("지급량", _amount), 1, 10000000);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("+1,000"))
            {
                shrine.DebugGrantCarrots(1000);
            }

            if (GUILayout.Button("+10,000"))
            {
                shrine.DebugGrantCarrots(10000);
            }

            if (GUILayout.Button("입력량 지급"))
            {
                shrine.DebugGrantCarrots(_amount);
            }
        }

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("건물 강화", EditorStyles.boldLabel);
        bool unlocked = shrine.DebugBuildingsUnlocked;

        if (GUILayout.Button(unlocked ? "신단 레벨 제한 복원" : "건물 5레벨까지 즉시 해금", GUILayout.Height(26)))
        {
            shrine.DebugSetBuildingUnlock(!unlocked);
        }

        EditorGUILayout.HelpBox("신단 도달 조건만 해제합니다. 비용과 정착지 제한은 유지됩니다.", MessageType.None);
        EditorGUILayout.Space();
        EditorGUILayout.LabelField($"당근 신단  Lv.{shrine.Level}    {shrine.Progress} / {shrine.Required}", EditorStyles.boldLabel);

        using (new EditorGUI.DisabledScope(shrine.Choosing || shrine.Cleared || shrine.AtMaximum || (shrine.Progress >= shrine.Required && !shrine.WaitingForWaves)))
        {
            if (GUILayout.Button("신단 진척도 채우기"))
            {
                shrine.DebugFillProgress();
            }
        }

        CVillageConstruction village = _wallet.GetComponent<CVillageConstruction>();

        if (village != null)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("배치 비교 · 플레이 중에만 적용", EditorStyles.boldLabel);
            using SerializedObject settings = new(village);
            bool roads = Toggle(settings, "_showPaths", "자동 도로");

            using (new EditorGUI.DisabledScope(!roads))
            {
                Toggle(settings, "_showStreetLamps", "가로등");
                Toggle(settings, "_showJunctionSigns", "갈림길 이정표");
            }

            Toggle(settings, "_showDecorations", "건물 주변 자동 장식");
            Toggle(settings, "_coordinateNeighbours", "인접 건물 조정 · 공유 목책");
            Toggle(settings, "_showCommons", "정착지 공용 생활공간");
            Toggle(settings, "_showGreenery", "길가와 빈터 식생");
            settings.ApplyModifiedProperties();
        }
    }
}
