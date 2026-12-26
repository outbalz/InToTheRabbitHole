using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

public sealed class CStudyPanel : MonoBehaviour
{
    internal static readonly string[] Branches = { "공용 생존", "고유 패시브", "자동시전" };
    public Button[] Nodes, Leaders;
    public Image[] Paths;
    public int[] From, To;
    public Button Buy, Close, Reserve;
    public TMP_Text Name, Title, Body, Price, Balance, Hint, Goal;
    public RawImage Portrait;
    public ScrollRect Scroll;
    private readonly List<CRecruitmentBuilding> _halls = new();
    private CRecruitmentBuilding _hall;
    private CCarrotWallet _wallet;
    private int _selected;
    private System.Action _close;
    private static readonly Color Gold = new(1, .84f, .52f), Ink = new(.08f,.17f,.27f), Muted = new(.54f,.67f,.8f);

    internal void Setup(System.Action close)
    {
        _close = close;
        Close.onClick.AddListener(close.Invoke);
        Buy.onClick.AddListener(() =>
        {
            _hall.BuyStudy(_selected);
            Paint();
        });
        Reserve.onClick.AddListener(() => Toggle(_selected));

        for (int i = 0; i < Nodes.Length; i++)
        {
            int index = i;
            Nodes[i].onClick.AddListener(() => Select(index));
            CStudyPointer pointer = Nodes[i].GetComponent<CStudyPointer>();
            pointer.Right = () => Toggle(index);
            pointer.Enter = () => Hint.text = _hall.Node(index).id + "   " + _hall.Node(index).title;
            pointer.Exit = Guide;
        }

        for (int i = 0; i < Leaders.Length; i++)
        {
            int index = i;
            Leaders[i].onClick.AddListener(() =>
            {
                _hall = _halls[index];
                Select(_selected);
            });
        }
    }

    private void Guide() => Hint.text = "좌클릭   연구 정보      ·      우클릭   예약 / 취소      ·      Esc   닫기";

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
        if (_hall == null || !_hall.isActiveAndEnabled || Keyboard.current?.escapeKey.wasPressedThisFrame == true)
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
                SetFace(Leaders[i].GetComponentInChildren<RawImage>(true), _halls[i].BossDefinition);
            }
        }

        gameObject.SetActive(true);
        OnRectTransformDimensionsChange();
        transform.SetAsLastSibling();
        Select(index);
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

        return Regex.Replace(value, @"\[([^\]]+)\]", "<color=#98DFFF>$1</color>");
    }

    private void Paint()
    {
        Guide();
        int next = _hall.Goal >= 0 ? _hall.NextStudy() : -1;
        Name.text = _hall.BossDefinition.DisplayName;
        Balance.text = CResourceText.Carrot + "  " + _wallet.Balance.ToString("N0");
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
                Vector2 start = ((RectTransform)Nodes[a].transform).anchoredPosition;
                Vector2 end = ((RectTransform)Nodes[b].transform).anchoredPosition;
                RectTransform link = Paths[i].rectTransform;
                link.anchoredPosition = (start + end) * .5f;
                link.sizeDelta = new Vector2((end - start).magnitude, link.sizeDelta.y);
                link.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(end.y - start.y, end.x - start.x) * Mathf.Rad2Deg);
            }

            Paths[i].color = b % 18 == 17 ? Gold : _hall.Rank(b) > 0 && (a < 0 || _hall.Rank(a) > 0) ?
                Color.white : new Color(.7f,.84f,1,.32f);
        }

        for (int i = 0; i < Nodes.Length; i++)
        {
            Button button = Nodes[i];
            CLeaderStudy node = _hall.Node(i);
            int rank = _hall.Rank(i);
            bool bright = i == _selected || rank > 0;
            button.image.color = i == _selected ? Gold : rank > 0 ? Color.white : Ink;
            TMP_Text icon = button.transform.GetChild(0).GetComponent<TMP_Text>();
            icon.text = node.icon;
            icon.color = bright ? Ink : _hall.Ready(i) ? Color.white : Muted;
            button.transform.GetChild(1).GetComponent<TMP_Text>().text = _hall.Goal == i ? "예약" : i == next ? "●" :
                _hall.Infinite(i) ? "∞" : node.cost.Length > 1 ? new[] { "Ⅰ", "Ⅰ", "Ⅱ", "Ⅲ" }[rank] : node.temp ? "●" : "";
            button.transform.GetChild(2).GetComponent<TMP_Text>().text = i % 18 is 0 or 17 ? node.title : "";
            button.GetComponent<Outline>().effectColor = i == _selected || i % 18 == 17 || _hall.Goal == i ? Gold :
                _hall.Ready(i) ? Color.white : Muted;
        }

        int k = _selected, level = _hall.Rank(k);
        bool done = _hall.Done(k);
        CLeaderStudy selected = _hall.Node(k);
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

        Body.text = description + "\n<color=#FFE29D>상세 판정</color>\n" + Regex.Replace(selected.detail, @"\[([^\]]+)\]", "<color=#98DFFF>$1</color>");
        int cost = done ? 0 : _hall.StudyCost(k);
        Price.text = done ? "연구 완료" : $"비용  {CResourceText.Carrot} {cost:N0}    {(_wallet.Balance < cost ? "부족" : "잔액")}  {CResourceText.Carrot} {Mathf.Abs(_wallet.Balance - cost):N0}";
        Buy.interactable = !done && _hall.Ready(k) && _wallet.Balance >= cost;
        Buy.GetComponentInChildren<TMP_Text>().text = done ? "연구 완료" : !_hall.Ready(k) ? "선행 연구 필요" : _wallet.Balance < cost ? "자원 부족" : "연구";
        Reserve.interactable = !done;
        Reserve.GetComponentInChildren<TMP_Text>().text = _hall.Goal == k ? "예약 취소" : "연구 예약";
        if (next < 0)
        {
            Goal.text = _hall.FieldStudy ? "현장 학습  ·  가장 저렴한 연구에 자동 적립" : "예약 없음";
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
        if (hall.BossDefinition?.BossSkill == null || _construction.StudiesOpen)
        {
            return;
        }

        if (_studies == null)
        {
            _studies = Instantiate(Resources.Load<CStudyPanel>("LeaderStudiesPanel"), transform, false);
            _studies.Setup(CloseStudies);
        }

        _keywords?.Hide();
        _construction.StudiesOpen = true;
        PauseForReward(true);
        _studies.Show(_construction, _wallet, hall, index);
    }

    private void CloseStudies()
    {
        _construction.StudiesOpen = false;
        _studies.gameObject.SetActive(false);
        PauseForReward(_shrine.Choosing || _shrine.Cleared);
    }
}
