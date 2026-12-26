using System;
using UnityEngine;

[CreateAssetMenu(menuName = "UI/Keyword Catalog")]
public sealed class SOKeywordCatalog : ScriptableObject
{
    public enum EPanel { General, Appointment, Portrait, Construction, Upgrade, Building, Reward, Policy, Offering }

    [Serializable]
    public sealed class CLimit
    {
        [InspectorName("최대 표시 개수"), Min(0)] public int Count = 1;
        [InspectorName("화면 높이 상한 (%)"), Range(0, 100)] public int HeightPercent = 45;
    }

    public enum EImportance
    {
        [InspectorName("상세 보기 전용")] Detail,
        [InspectorName("일반")] Normal,
        [InspectorName("중요")] Important,
        [InspectorName("핵심")] Essential
    }

    public enum EStyle
    {
        [InspectorName("수치형")] Number,
        [InspectorName("설명형")] Explanation,
        [InspectorName("참조형")] Reference,
        [InspectorName("표시 안 함")] Hidden
    }

    [Serializable]
    public sealed class CEntry
    {
        public string Title;
        [Tooltip("본문에서 참조하는 고정 번호")] public string Id;
        public EStyle Style;
        [InspectorName("중요도")] public EImportance Importance = EImportance.Normal;
        [Tooltip("대장 임명과 초상화 본문에서 이미 설명하는 효과입니다. Alt 상세 보기에서만 카드를 표시합니다.")]
        public bool ExplainedInProfile;
        [Tooltip("대괄호 없이 본문에 제목이 등장할 때도 자동 연결합니다.")]
        public bool AutoLink;
        public bool ShowInGroup = true;
        public string Subtitle;
        [TextArea(2, 6), Tooltip("수치형 변수는 {현재}, {연구 후}입니다.")]
        public string Description;
    }

    public CKeywordCard Prefab;
    public RectTransform GroupFrame;
    public CKeywordCard GroupRow;
    public CLeaderSummary PortraitSummary;
    public RectTransform DetailHint;
    public Color NumberColor = new Color32(135, 238, 199, 255);
    public Color ExplanationColor = new Color32(144, 209, 255, 255);
    public Color ReferenceColor = new Color32(255, 215, 140, 255);
    [Min(0)] public float Gap = 8;
    [Min(0)] public float Margin = 12;
    [Header("패널별 기본 표시 제한 · Alt로 전체 보기")]
    [InspectorName("대장 임명")] public CLimit Appointment = new() { Count = 2 };
    [InspectorName("대장 초상화")] public CLimit Portrait = new();
    [InspectorName("건설 메뉴")] public CLimit Construction = new();
    [InspectorName("업그레이드")] public CLimit Upgrade = new();
    [InspectorName("건물 정보 및 연구")] public CLimit Building = new();
    [InspectorName("신단 보상")] public CLimit Reward = new();
    [InspectorName("운영 정책")] public CLimit Policy = new();
    [InspectorName("신단 봉헌")] public CLimit Offering = new();
    [InspectorName("기타")] public CLimit General = new();
    [Header("키워드 사전")]
    public CEntry[] Entries = System.Array.Empty<CEntry>();

    public CLimit Limit(EPanel panel) => panel switch
    {
        EPanel.Appointment => Appointment,
        EPanel.Portrait => Portrait,
        EPanel.Construction => Construction,
        EPanel.Upgrade => Upgrade,
        EPanel.Building => Building,
        EPanel.Reward => Reward,
        EPanel.Policy => Policy,
        EPanel.Offering => Offering,
        _ => General
    };

    public Color Accent(EStyle style) => style switch
    {
        EStyle.Number => NumberColor,
        EStyle.Reference => ReferenceColor,
        _ => ExplanationColor
    };
}
