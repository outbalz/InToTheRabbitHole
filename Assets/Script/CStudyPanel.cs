using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

public sealed class CStudyPanel : MonoBehaviour
{
    internal static readonly string[] Branches = { "생존력", "패시브", "자동시전" };
    public Button[] Nodes, Leaders;
    public Image[] Paths;
    public Image PassiveBranch;
    [SerializeField] private Vector2 _escortBend = new(-50, -75);
    [SerializeField] private Vector2 _survivalBend = new(-105, 55);
    public int[] From, To;
    public Button Buy, Close, Reserve;
    public TMP_Text Name, Title, Body, Price, DetailIcon, Hint, Goal;
    public Button Choose;
    public GameObject Menu;
    public TMP_Text[] LeaderNames;
    public RawImage Head;
    public Button Dismiss;
    public RawImage Portrait;
    public ScrollRect Scroll;
    private readonly List<CRecruitmentBuilding> _halls = new();
    private CRecruitmentBuilding _hall;
    private CCarrotWallet _wallet;
    private int _selected, _hovered = -1;
    private System.Action _close;
    private static readonly Color Gold = new(1, 1f, 1f, .4f), Ink = new(0f, 0f, 0f, .7f);

    private CKeywordTooltips _keywords;

    internal void Setup(System.Action close, CKeywordTooltips keywords)
    {
        _keywords = keywords;
        _close = close;
        CMenuSound.Bind(Close, Choose, Reserve);
        CMenuSound.Bind(Leaders);
        CMenuSound.HoverOnly(Buy);
        Close.onClick.AddListener(close.Invoke);
        Choose.onClick.AddListener(() => Menu.SetActive(!Menu.activeSelf));
        Dismiss.onClick.AddListener(() => Menu.SetActive(false));
        Buy.onClick.AddListener(() =>
        {
            _hall.BuyStudy(_selected);
            Paint();
        });
        Reserve.onClick.AddListener(() => Toggle(_selected));

        for (int i = 0; i < Nodes.Length; i++)
        {
            int index = i;
            CMenuSound.HoverOnly(Nodes[i]);
            Nodes[i].onClick.AddListener(() => Select(index));
            CStudyPointer pointer = Nodes[i].GetComponent<CStudyPointer>();
            pointer.DoubleClick = () =>
            {
                if (_hall != null && Nodes[index].IsInteractable() && _hall.BuyStudy(index))
                {
                    Paint();
                }
            };
            pointer.Right = () => Toggle(index);
            pointer.Enter = () => Hover(index);
            pointer.Exit = () =>
            {
                if (_hovered == index)
                {
                    Hover(-1);
                }
            };
        }

        for (int i = 0; i < Leaders.Length; i++)
        {
            int index = i;
            Leaders[i].onClick.AddListener(() =>
            {
                Menu.SetActive(false);
                _hall = _halls[index];
                Select(_selected);
            });
        }
    }

    private void Hover(int index)
    {
        if (_hovered >= 0)
        {
            Nodes[_hovered].transform.Find("Name").GetComponent<TMP_Text>().text = "";
        }

        _hovered = index;

        if (index >= 0)
        {
            Nodes[index].transform.Find("Name").GetComponent<TMP_Text>().text = _hall.Node(index).title;
            Nodes[index].transform.SetAsLastSibling();
        }
    }

    private void Guide() => Hint.text = "좌클릭 정보  ·  더블클릭 연구  ·  우클릭 예약 / 취소  ·  Esc 닫기";

    private void Toggle(int index)
    {
        _hall.ReserveStudy(index);
        Select(index);
    }

    private void Select(int index)
    {
        _selected = index;
        Paint();
        Scroll.verticalNormalizedPosition = 1;
    }

    private void OnRectTransformDimensionsChange()
    {
        if (transform.childCount == 0)
        {
            return;
        }

        Rect rect = ((RectTransform)transform).rect;
        Transform frame = transform.GetChild(0);

        if (frame.childCount > 0)
        {
            frame.GetChild(0).localScale = Vector3.one * Mathf.Min(rect.width / 1536f, rect.height / 850f);
        }
    }

    private void Update()
    {
        if (_hall == null || !_hall.isActiveAndEnabled || CInputDispatcher.Pressed("Escape"))
        {
            _close();
        }
    }

    private static void SetFace(RawImage face, SOUnitDefinition unit)
    {
        face.texture = unit.Portrait;
        face.uvRect = unit.PortraitUV;
    }

    internal void Show(CVillageConstruction village, CCarrotWallet wallet, CRecruitmentBuilding hall, int index)
    {
        _wallet = wallet;
        _hall = hall;
        _halls.Clear();

        foreach (CRecruitmentBuilding item in village.Buildings)
        {
            if (item != null && item.isActiveAndEnabled && item.HallSettings != null && item.BossDefinition?.BossSkill != null)
            {
                _halls.Add(item);
            }
        }

        for (int i = 0; i < Leaders.Length; i++)
        {
            Leaders[i].gameObject.SetActive(i < _halls.Count);

            if (i < _halls.Count)
            {
                LeaderNames[i].text = _halls[i].BossDefinition.DisplayName;
                SetFace(Leaders[i].GetComponentInChildren<RawImage>(true), _halls[i].BossDefinition);
            }
        }

        Menu.SetActive(false);
        gameObject.SetActive(true);
        OnRectTransformDimensionsChange();
        transform.SetAsLastSibling();
        Select(index);
    }

    private readonly List<GameObject> _hiddenHud = new();

    internal void HideHudBranch(Component control)
    {
        if (control == null)
        {
            return;
        }

        Transform branch = control.transform;
        while (branch != null && branch.parent != transform.parent)
        {
            branch = branch.parent;
        }

        if (branch != null && branch != transform && branch.gameObject.activeSelf)
        {
            _hiddenHud.Add(branch.gameObject);
            branch.gameObject.SetActive(false);
        }
    }

    private void OnDisable()
    {
        Hover(-1);
        _restoreHud?.Invoke();
        _restoreHud = null;
        foreach (GameObject item in _hiddenHud)
        {
            if (item != null)
            {
                item.SetActive(true);
            }
        }

        _hiddenHud.Clear();
    }

    private System.Action _restoreHud;

    internal void RaiseBalance(Transform balance)
    {
        int order = balance.GetSiblingIndex();
        balance.SetAsLastSibling();
        _restoreHud = () =>
        {
            if (balance != null)
            {
                balance.SetSiblingIndex(order);
            }
        };
    }

    private static string Effect(CLeaderStudy node, int rank)
    {
        string value = node.fx;

        if (node.cost.Length == 3)
        {
            value = Regex.Replace(value.Split("Ⅳ부터")[0], @"\d+(?:\.\d+)?/\d+(?:\.\d+)?/\d+(?:\.\d+)?", m => m.Value.Split('/')[Mathf.Min(2, rank - 1)]);

            if (rank > 3)
            {
                value += $"\n{node.extension} × {rank - 3}";
            }
        }

        return value.Replace("[사거리]", "[StudyRange|사거리]")
            .Replace("[추가 피해]", "[StudyDamage|추가 피해]");
    }

    private static bool Square(int i) => i % 18 is 0 or 13 or 14;

    // All links and nodes share the graph's local coordinate system.
    private float EdgeDistance(int index, Vector2 direction)
    {
        RectTransform node = (RectTransform)Nodes[index].transform;
        Vector2 local = Quaternion.Inverse(node.localRotation) * direction;
        Vector2 size = node.rect.size;
        float x = 2 * Mathf.Abs(local.x) / Mathf.Max(.001f, Mathf.Abs(size.x * node.localScale.x));
        float y = 2 * Mathf.Abs(local.y) / Mathf.Max(.001f, Mathf.Abs(size.y * node.localScale.y));
        return 1 / (Square(index) ? Mathf.Max(x, y) : Mathf.Sqrt(x * x + y * y));
    }

    private void FitPath(RectTransform link, int a, int b)
    {
        Vector2 start = a < 0 ? Portrait.rectTransform.anchoredPosition + Vector2.up * 23 :
            ((RectTransform)Nodes[a].transform).anchoredPosition;
        Vector2 end = ((RectTransform)Nodes[b].transform).anchoredPosition;
        // These two alternate P18 prerequisites would cross P07 and P10.
        if (b == 35)
        {
            bool turn = a is 20 or 22;
            PassiveBranch.gameObject.SetActive(turn);

            if (turn)
            {
                Vector2 corner = a == 20 ? _escortBend : _survivalBend;
                FitSegment(PassiveBranch.rectTransform, start, corner, a, -1);
                PassiveBranch.color = Gold;
                start = corner;
                a = -1;
            }
        }

        FitSegment(link, start, end, a, b);
    }

    private void FitSegment(RectTransform link, Vector2 start, Vector2 end, int a, int b)
    {
        Vector2 delta = end - start;
        float length = delta.magnitude;

        if (length > .001f)
        {
            Vector2 direction = delta / length;
            float inset = a < 0 ? 0 : EdgeDistance(a, direction);
            length = Mathf.Max(0, length - inset - (b < 0 ? 0 : EdgeDistance(b, direction)));
            link.anchoredPosition = start + direction * (inset + length * .5f);
            link.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
        }

        link.sizeDelta = new Vector2(length, link.sizeDelta.y);
    }

    private void Paint()
    {
        Guide();
        int next = _hall.Goal >= 0 ? _hall.NextStudy() : -1;
        Name.text = _hall.BossDefinition.DisplayName;
        SetFace(Head, _hall.BossDefinition);
        SetFace(Portrait, _hall.BossDefinition);

        for (int i = 0; i < _halls.Count && i < Leaders.Length; i++)
        {
            Leaders[i].image.color = _hall == _halls[i] ? Gold : Ink;
        }

        for (int i = 0; i < Paths.Length; i++)
        {
            int a = From[i], b = To[i];
            if (b % 18 == 17)
            {
                a = _hall.Node(b).need[0];
            }

            FitPath(Paths[i].rectTransform, a, b);
            Paths[i].color = b % 18 == 17 ? Gold : _hall.Rank(b) > 0 && (a < 0 || _hall.Rank(a) > 0) ?
                Color.white : new Color(.7f,.84f,1,.32f);
        }

        for (int i = 0; i < Nodes.Length; i++)
        {
            Button button = Nodes[i];
            CLeaderStudy node = _hall.Node(i);
            int rank = _hall.Rank(i);
            TMP_Text icon = button.transform.Find("Icon").GetComponent<TMP_Text>();
            icon.text = node.icon;
            button.GetComponent<CStudyPointer>().Paint(button.image, icon, Square(i), i == _selected, rank > 0, _hall.Ready(i));
            button.transform.Find("Rank").GetComponent<TMP_Text>().text = _hall.Goal == i ? "예약" : i == next ? "●" :
                _hall.Infinite(i) ? "∞" : node.cost.Length > 1 ? new[] { "Ⅰ", "Ⅰ", "Ⅱ", "Ⅲ" }[rank] : node.temp ? "●" : "";
            button.transform.Find("Name").GetComponent<TMP_Text>().text = i == _hovered ? node.title : "";
        }

        int k = _selected, level = _hall.Rank(k);
        bool done = _hall.Done(k);
        CLeaderStudy selected = _hall.Node(k);
        DetailIcon.text = selected.icon;
        Title.text = selected.title;
        string requirement = string.Join(selected.any ? " 또는 " : " + ", System.Array.ConvertAll(selected.need, j => _hall.Node(j).title));
        string description = $"<color=#FFE29D>{Branches[k / 18]}   {selected.id}   ·   {level}단계</color>\n선행   {(requirement.Length == 0 ? "대장 영입" : requirement)}\n";

        if (level > 0 && selected.cost.Length > 1)
        {
            description += $"\n<color=#FFE29D>현재</color>\n{Effect(selected, level)}\n";
        }

        if (!done || selected.cost.Length == 1)
        {
            description += $"\n<color=#FFE29D>{(done ? "적용 효과" : selected.infinite && selected.cost.Length == 1 ? "단계당 효과" : "연구 후")}</color>\n{Effect(selected, level + 1)}\n";
        }

        Body.text = _keywords.Format(Body, Scroll.viewport, description.TrimEnd(), kind: SOKeywordCatalog.EPanel.General);
        int cost = done ? 0 : _hall.StudyCost(k);
        string costLabel = !done && _hall.ExchangeDue && _hall.Price(k) > _hall.Credit(k) ? "연구 교류" : "비용";
        Price.text = done ? "연구 완료" : $"{costLabel}  {CResourceText.Carrot} {cost:N0}    {(_wallet.Balance < cost ? "부족" : "잔액")}  {CResourceText.Carrot} {Mathf.Abs(_wallet.Balance - cost):N0}";
        Buy.interactable = !done && _hall.Ready(k) && _wallet.Balance >= cost;
        Buy.GetComponentInChildren<TMP_Text>().text = done ? "연구 완료" : !_hall.Ready(k) ? "선행 연구 필요" : _wallet.Balance < cost ? "자원 부족" : "연구";
        Reserve.interactable = !done;
        Reserve.GetComponentInChildren<TMP_Text>().text = _hall.Goal == k ? "예약 취소" : "연구 예약";
        if (next < 0)
        {
            Goal.text = _hall.FieldStudy ? "현장 학습  ·  가장 저렴한 연구에 자동 적립" : "";
        }
        else
        {
            int goal = _hall.Goal;
            string mode = _hall.FieldStudy ? "무료 적립" : "자동 결제";
            string end = _hall.Infinite(goal) ? "취소까지 반복" : "완료까지";
            string price = _hall.FieldStudy ? $"{_hall.Credit(next):N0} / {_hall.Price(next):N0}" : $"{CResourceText.Carrot} {_hall.StudyCost(next):N0}";
            Goal.text = $"{mode}  ·  {_hall.Node(goal).title}  ·  {end}\n다음   {_hall.Node(next).title}   {price}";
        }
        LayoutRebuilder.ForceRebuildLayoutImmediate(Scroll.content);
    }
}

public sealed partial class CConstructionHud
{
    private CStudyPanel _studies;

    private void OpenStudies(CRecruitmentBuilding hall, int index)
    {
        if (hall == null || hall.BossDefinition?.BossSkill == null || _construction.StudiesOpen)
        {
            return;
        }

        if (_studies == null)
        {
            _studies = Instantiate(Resources.Load<CStudyPanel>("LeaderStudiesPanel"), transform, false);
            _studies.Setup(CloseStudies, _keywords);
        }

        HideVillageStudyOverlays();
        _selection?.ClearBuildingSelection();
        _shownBuilding = null;
        _buildingPanel?.SetActive(false);
        _nextBuildingRefresh = 0;
        _construction.StudiesOpen = true;
        PauseForReward(true);
        _studies.Show(_construction, _wallet, hall, index);
        _studies.RaiseBalance(_balance.transform.parent);
        foreach (CLeaderPortrait portrait in _portraits)
        {
            _studies.HideHudBranch(portrait);
        }

        foreach (SBuildButton entry in _buildButtons)
        {
            _studies.HideHudBranch(entry.Button);
        }

        _studies.HideHudBranch(_shrineButton);
        _studies.HideHudBranch(_upgradeTool);
        _studies.HideHudBranch(_pauseButton);
        _studies.HideHudBranch(_studyShortcut);
        _studies.HideHudBranch(_enemyBossHud);
    }

    private void HideVillageStudyOverlays()
    {
        // 연구 중에는 마을 HUD 갱신을 건너뛰므로 진입 시 표시와 캐시를 함께 비운다.
        _keywords?.Hide();
        _hoverTarget = null;
        _hover = null;
        _portraitTip = false;
        _tipPost = null;
        _tip.Panel.gameObject.SetActive(false);
        _leaderTip.Panel.gameObject.SetActive(false);
        _summary?.gameObject.SetActive(false);
        _nextRefresh = 0;
        _hint.text = _lastHint = "";
        _construction.ClearRanges();
    }

    private void CloseStudies()
    {
        _keywords.Hide();
        _construction.StudiesOpen = false;
        _studies.gameObject.SetActive(false);
        PauseForReward(_shrine.Choosing);
    }
}
