using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using CTier = SOSettlementRules.CTier;

public sealed class CSettlementHud : MonoBehaviour
{
    [Serializable]
    public sealed class CAllocation
    {
        public TMP_Text Name, Effect, Amount;
        public Slider Slider;
        public Button Copy;
    }

    [Serializable]
    public sealed class COffering
    {
        public TMP_Text Name, Condition, Status;
        public Button Select;
        public Button[] Levels;
        public Toggle Auto;
        public RectTransform ActiveSlot;
        public GameObject Selection;
        public GameObject[] LevelLights;
        public TMP_Text Timer;
        [NonSerialized] internal int LastSeconds;
    }

    public CVillageConstruction Village;
    internal CKeywordTooltips Keywords { get; set; }

    private void SetKeywords(TMP_Text label, string text, object section = null)
    {
        RectTransform anchor = (RectTransform)(Offerings.activeSelf ? Offerings : Policies).transform;
        label.text = Keywords?.Format(label, anchor, text,
            kind: Offerings.activeSelf ? SOKeywordCatalog.EPanel.Offering : SOKeywordCatalog.EPanel.Policy,
            section: Offerings.activeSelf ? Offerings : section) ?? text;
    }
    public GameObject Nav, Overlay, Policies, Offerings;
    public Button PolicyTab, OfferingTab, Close, Previous, Next, Clear, Apply, Less, More, Offer;
    [TextArea] public string PolicyTip = "운영 정책\n정착지별로 초당 배급량을 정해 병력과 시설을 강화합니다.";
    [TextArea] public string OfferingTip = "신단 봉헌\n가호의 단계를 정하고 직접 봉헌하거나 자동 발동을 설정합니다.";
    public Toggle All, Future;
    public TMP_Text Title, Town, Captain, Ledger, Feedback, GiftTitle, Description, Result, Reserve, Cost, OfferText;
    public RawImage Portrait;
    public Button[] TownButtons;
    public GameObject[] TownHighlights;
    public CAllocation[] Allocations;
    public COffering[] Gifts;
    private readonly List<int[]> _draft = new();
    private readonly TMP_Text[] _townNames = new TMP_Text[9];
    private readonly TMP_Text[,] _diamonds = new TMP_Text[6,5];
    private CCarrotWallet _wallet;
    private int _town, _selected;
    private float _refresh;
    private const string Root = CResourceText.Carrot;
    private const string Gold = "#FFDA92";
    private static readonly string[] Names = { "봉헌 안 함", "소박한 봉헌", "정성스러운 봉헌", "성대한 봉헌", "대제례" };
    private static readonly string[] Scope = { "구역 내 아군", "구역 내 아군", "주택", "전초기지", "의료소", "전초기지", "구역 내 대장" };
    private SOSettlementRules Rules => Village.Ruleset;

    private void Start()
    {
        _wallet = Village.GetComponent<CCarrotWallet>();
        PolicyTab.onClick.AddListener(() => Show(false));
        OfferingTab.onClick.AddListener(() => Show(true));
        Close.onClick.AddListener(Hide);
        Previous.onClick.AddListener(() => Move(-1));
        Next.onClick.AddListener(() => Move(1));
        All.onValueChanged.AddListener(value => Changed());
        Future.onValueChanged.AddListener(value => Changed());
        Clear.onClick.AddListener(() =>
        {
            Array.Clear(_draft[_town], 0, 7);
            Changed();
        });
        Apply.onClick.AddListener(Commit);
        Less.onClick.AddListener(() => ChangeReserve(-1));
        More.onClick.AddListener(() => ChangeReserve(1));
        Offer.onClick.AddListener(() =>
        {
            Village.Offer(_selected, false);
            RefreshGifts();
        });

        for (int i = 0; i < TownButtons.Length; i++)
        {
            int index = i;
            _townNames[i] = TownButtons[i].GetComponentInChildren<TMP_Text>(true);
            TownButtons[i].onClick.AddListener(() => Move(index - _town % TownButtons.Length));
        }

        for (int i = 0; i < Allocations.Length; i++)
        {
            int index = i;
            Allocations[i].Slider.onValueChanged.AddListener(value =>
            {
                _draft[_town][index] = Mathf.RoundToInt(value);
                Changed();
            });
            Allocations[i].Copy.onClick.AddListener(() =>
            {
                foreach (int[] values in _draft)
                {
                    values[index] = _draft[_town][index];
                }

                Changed();
                Feedback.text = Rules.Policy(index).Name + " · 전체 복사 대기";
            });
        }

        for (int i = 0; i < Gifts.Length; i++)
        {
            int index = i;
            Gifts[i].Select.onClick.AddListener(() => Select(index, Village.Tiers[index]));
            Gifts[i].Auto.onValueChanged.AddListener(value =>
            {
                Village.Automatic[index] = value;
                Select(index, value ? Mathf.Max(1, Village.Tiers[index]) : Village.Tiers[index]);
            });

            for (int j = 0; j < 5; j++)
            {
                int level = j;
                _diamonds[i,j] = Gifts[i].Levels[j].GetComponentInChildren<TMP_Text>(true);
                Gifts[i].Levels[j].onClick.AddListener(() => Select(index, level));
            }
        }
    }

    private bool Available => !Village.HasPendingBossChoice && !_wallet.Shrine.Choosing && !_wallet.Shrine.Cleared && Rules != null;

    private void Update()
    {
        bool available = Available;
        RefreshActiveGifts(available);

        if (Nav.activeSelf != available)
        {
            Nav.SetActive(available);
        }

        if (!Overlay.activeSelf)
        {
            return;
        }

        if (!available || UnityEngine.InputSystem.Keyboard.current?.escapeKey.wasPressedThisFrame == true)
        {
            Hide();
            return;
        }

        if (Time.unscaledTime >= _refresh)
        {
            _refresh = Time.unscaledTime + 0.25f;

            if (Policies.activeSelf)
            {
                RefreshTown();
            }
            else
            {
                RefreshGifts();
            }
        }
    }

    private void OnDisable()
    {
        if (Village != null && Overlay != null && Overlay.activeSelf)
        {
            Hide();
        }
    }

    private void Hide()
    {
        Overlay.SetActive(false);
        Village.PolicyOpen = false;
        _draft.Clear();
    }

    private void Show(bool gifts)
    {
        if (!Available)
        {
            return;
        }

        if (Overlay.activeSelf && Offerings.activeSelf == gifts)
        {
            Hide();
            return;
        }

        if (!Overlay.activeSelf)
        {
            Village.Cancel();
            All.SetIsOnWithoutNotify(false);
            Future.SetIsOnWithoutNotify(false);
            Feedback.text = "";
        }

        Village.PolicyOpen = true;
        Overlay.SetActive(true);
        Policies.SetActive(!gifts);
        Offerings.SetActive(gifts);
        Title.text = gifts ? "신단 봉헌" : "정착지 운영 정책";

        if (gifts)
        {
            RefreshGifts();
        }
        else
        {
            RefreshTown();
        }
    }

    private void Move(int offset)
    {
        if (All.isOn)
        {
            foreach (int[] values in _draft)
            {
                _draft[_town].CopyTo(values, 0);
            }
        }

        _town = (_town + offset + _draft.Count) % _draft.Count;
        Changed();
    }

    private void Changed()
    {
        Feedback.text = "";
        RefreshTown();
    }

    private void Commit()
    {
        for (int i = 0; i < _draft.Count; i++)
        {
            int[] budget = _draft[All.isOn ? _town : i];
            budget.CopyTo(Village.Towns[i].Budget, 0);
            budget.CopyTo(_draft[i], 0);
        }

        if (Future.isOn)
        {
            _draft[_town].CopyTo(Village.NewTown, 0);
        }

        Feedback.text = (All.isOn ? "전체 적용 완료" : "정책 적용 완료") + (Future.isOn ? " · 기본값 저장" : "");
        All.SetIsOnWithoutNotify(false);
        Future.SetIsOnWithoutNotify(false);
        Village.RefreshPolicies();
        RefreshTown();
    }

    private void RefreshTown()
    {
        Village.InspectTowns();

        while (_draft.Count < Village.Towns.Count)
        {
            _draft.Add((int[])Village.Towns[_draft.Count].Budget.Clone());
        }

        CSettlement site = Village.Towns[_town];
        SetKeywords(Town, site.Name + (site.Disabled ? " · 전초기지 파손" : " 정착지"));
        Previous.interactable = Next.interactable = _draft.Count > 1;
        Portrait.texture = site.Hall?.Portrait;
        Portrait.enabled = Portrait.texture != null;

        if (Portrait.enabled)
        {
            Portrait.uvRect = site.Hall.PortraitUV;
        }

        Captain.text = site.Hall != null ? site.Hall.DisplayName : "대장 미임명";
        int expense = 0;
        int start = _town / TownButtons.Length * TownButtons.Length;

        for (int i = 0; i < TownButtons.Length; i++)
        {
            TownButtons[i].gameObject.SetActive(start + i < _draft.Count);
            TownHighlights[i].SetActive(start + i == _town);
        }

        for (int i = 0; i < _draft.Count; i++)
        {
            int amount = Village.Expense(Village.Towns[i], _draft[All.isOn ? _town : i]);
            expense += amount;

            if (i >= start && i < start + TownButtons.Length)
            {
                string item = (i == 0 ? "중앙" : $"외곽{i}") + $"\n{amount}";
                _townNames[i - start].text = i == _town ? $"<color={Gold}>{item}</color>" : item;
            }
        }

        for (int i = 0; i < Allocations.Length; i++)
        {
            CAllocation row = Allocations[i];
            SOSettlementRules.CPolicy rule = Rules.Policy(i);
            int value = Mathf.Clamp(_draft[_town][i], 0, rule.Max);
            string scope = i is 0 or 1 or 6 && Keywords != null ? $"[K55|{Scope[i]}]" : Scope[i];
            SetKeywords(row.Name, $"{rule.Name}   <size=75%><color=#ABE3D5>{scope}</color></size>", row);
            if (row.Slider.maxValue != rule.Max)
            {
                row.Slider.SetValueWithoutNotify(value);
                row.Slider.maxValue = rule.Max;
            }

            row.Slider.SetValueWithoutNotify(value);
            row.Amount.text = value.ToString();
            float power = rule.At(value);
            SetKeywords(row.Effect, value == 0 ? "비활성화" : !site.Allows(i) ? "대상 없음 · 지출 중지" : i switch
            {
                0 or 3 => $"공격력 +{power:0.##}%",
                1 => $"최대 체력 +{power:0.##}% · 체력 재생 +{Rules.Regen(value):0.##}/초",
                2 => $"충원 대기시간 −{power:0.##}%",
                4 => $"체력 회복량 +{power:0.##}%",
                5 => $"받는 피해 −{power:0.##}%",
                _ => $"재사용 대기시간 −{power:0.##}%"
            }, row);
        }

        float after = _wallet.CarrotsPerSecond - expense;
        Ledger.text = $"총생산량   {Root} +{_wallet.CarrotsPerSecond:0.##}/초\n전체 운영비   {Root} {Village.PlannedExpense} → {expense}/초\n" +
            $"<color={(after < 0 ? "#FFAA90" : "#ACEACD")}>예상 순수입   {Root} {_wallet.NetIncome:+0.##;-0.##;0} → {after:+0.##;-0.##;0}/초</color>";

        if (_wallet.Expense < Village.PlannedExpense)
        {
            Feedback.text = "잔액 부족 · 운영 일시 중단";
        }
        else if (Feedback.text == "잔액 부족 · 운영 일시 중단")
        {
            Feedback.text = "";
        }
    }

    private void Select(int index, int tier)
    {
        _selected = index;
        Village.Tiers[index] = tier;
        Village.Automatic[index] &= tier > 0;
        Village.Result[index] = null;
        RefreshGifts();
    }

    private void ChangeReserve(int direction)
    {
        Village.Reserve = (int)Math.Clamp((long)Village.Reserve + direction * (long)Rules.ReserveStep, 0L, int.MaxValue);
        RefreshGifts();
    }

    private static string Condition(CTier tier) => tier.Trigger switch
    {
        EOfferingTrigger.Boss => "적 보스 등장",
        EOfferingTrigger.Wounded => $"부상자 비율 {tier.Threshold:0.#}% 이상",
        EOfferingTrigger.Tower => $"전초기지 체력 {tier.Threshold:0.#}% 이하",
        EOfferingTrigger.Death => "대장이 쓰러졌을 때",
        EOfferingTrigger.Shrine => "신단 피격",
        _ => $"부하 결원 {tier.Threshold:0.#}% 이상"
    };

    private static string EffectText(int id, float power) => id switch
    {
        0 => $"아군 공격력 +{power:0.##}%",
        1 => $"아군 체력 회복 +{power:0.##}/초",
        2 => $"전초기지가 받는 피해 −{power:0.##}%",
        3 => power >= 100 ? "즉시 부활" : $"남은 부활 시간 −{power:0.##}%",
        4 => $"신단이 받는 피해 −{power:0.##}%",
        _ => $"충원 대기시간 −{power:0.##}%"
    };

    internal string ActiveTip(int index)
    {
        int level = Village.CastTier[index];
        return $"{Rules.Gift(index).Name}의 가호 · {Names[level]}\n{EffectText(index, Village.Blessing(index))}";
    }

    private void RefreshActiveGifts(bool available)
    {
        for (int i = 0; i < Gifts.Length; i++)
        {
            COffering row = Gifts[i];

            if (row.ActiveSlot == null)
            {
                continue;
            }

            int seconds = Mathf.CeilToInt(Village.Ends[i] - Time.time);
            bool active = available && seconds > 0;

            if (active && seconds != row.LastSeconds)
            {
                row.LastSeconds = seconds;
                row.Timer.text = $"{seconds}초";
            }

            if (row.ActiveSlot.gameObject.activeSelf != active)
            {
                row.ActiveSlot.gameObject.SetActive(active);
            }
        }
    }

    private void RefreshGifts()
    {
        for (int i = 0; i < Gifts.Length; i++)
        {
            COffering row = Gifts[i];
            int level = Village.Tiers[i];
            string name = Rules.Gift(i).Name + "의 가호";
            row.Selection.SetActive(i == _selected);
            row.Name.text = i == _selected ? $"<color={Gold}>{name}</color>" : name;
            row.Condition.text = Condition(Rules.Gift(i).At(Mathf.Max(level, 1)));
            row.Auto.SetIsOnWithoutNotify(Village.Automatic[i]);

            for (int j = 0; j < 5; j++)
            {
                string mark = j == 0 ? "×" : j <= level ? "◆" : "◇";
                bool lit = j > 0 && j <= level;
                row.LevelLights[j].SetActive(lit);
                _diamonds[i,j].text = lit || j == level ? $"<color={Gold}>{mark}</color>" : mark;
            }

            int remaining = Mathf.CeilToInt(Village.Ends[i] - Time.time);
            int wait = Mathf.CeilToInt(Village.Ready[i] - Time.time);
            row.Status.text = remaining > 0 ? $"발동 {Village.CastTier[i]}단계 · {remaining}초" :
                wait > 0 ? $"남은 대기시간 {wait}초" : level == 0 ? "비활성" : Village.Automatic[i] ? "자동 대기" : "수동";
        }

        int id = _selected;
        int n = Village.Tiers[id];
        CTier tier = Rules.Gift(id).At(Mathf.Max(n, 1));
        SetKeywords(GiftTitle, $"{Rules.Gift(id).Name}의 가호\n<size=74%><color={Gold}>{Names[n]}</color></size>");
        string power = EffectText(id, tier.Power);
        string duration = id == 3 ? "" : $" · {tier.Duration:0.#}초";
        SetKeywords(Description, n == 0 ? "봉헌 단계를 선택하세요" :
            $"{Condition(tier)} 시\n{power}{duration}\n재사용 대기시간 {tier.Cooldown:0.#}초");
        Reserve.text = $"{Root} {Village.Reserve:N0}";
        Cost.text = $"1회 봉헌 비용   {Root} {(n == 0 ? 0 : tier.Cost):N0}";
        int cooldown = Mathf.CeilToInt(Village.Ready[id] - Time.time);
        Offer.interactable = n > 0 && cooldown <= 0 && Time.time >= Village.Ends[id] && _wallet.Balance >= tier.Cost;
        OfferText.text = cooldown > 0 ? $"남은 대기시간 {cooldown}초" : "지금 봉헌";
        Result.text = n == 0 ? "" : _wallet.Balance < tier.Cost ? "잔액 부족" :
            Village.Automatic[id] && _wallet.Balance - tier.Cost < Village.Reserve ? "최소 보유량 보호 · 자동 봉헌 대기" :
            Village.Result[id] is "잔액 부족" or "최소 보유량 보호" ? "" :
            Village.Result[id] ?? (cooldown > 0 ? "봉헌 완료" : "수동 봉헌은 최소 보유량과 무관합니다");
    }
}
