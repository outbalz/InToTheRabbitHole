using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

public sealed class CStudyPointer : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
    [System.Serializable]
    private sealed class CAppearance
    {
        [InspectorName("배경 스프라이트"), Tooltip("비우면 이 모양의 기본 스프라이트를 사용합니다.")]
        public Sprite Override;
        [InspectorName("테두리 스프라이트"), Tooltip("가운데가 투명한 이미지를 사용합니다. 비우면 모양별 기본 테두리를 사용합니다.")]
        public Sprite BorderSprite;
        [InspectorName("배경")] public Color Fill;
        [InspectorName("아이콘")] public Color Icon;
        [InspectorName("테두리")] public Color Border;
        [InspectorName("기본 선 두께 (스프라이트가 없을 때)"), Range(0, 4)] public float Thickness;

        public CAppearance(Color fill, Color icon, Color border, float thickness)
        {
            Fill = fill;
            Icon = icon;
            Border = border;
            Thickness = thickness;
        }
    }

    [System.Serializable]
    private sealed class CShape
    {
        private static readonly Color Ink = new(.06f, .14f, .23f);
        [InspectorName("기본 배경 스프라이트"), Tooltip("비우면 루트 Image의 Source Image를 사용합니다. 사각형은 45도 회전됩니다.")]
        public Sprite DefaultSprite;
        [InspectorName("기본 테두리 스프라이트"), Tooltip("비우면 지정한 두께로 속이 빈 테두리를 그립니다.")]
        public Sprite DefaultBorder;
        [InspectorName("연구됨")] public CAppearance Researched = new(Color.white, Ink, Color.white, 1);
        [InspectorName("선택됨")] public CAppearance Selected = new(new Color(1, .84f, .52f), Ink, new Color(1, .94f, .73f), 2);
        [InspectorName("연구 가능")] public CAppearance Available = new(new Color(.05f, .42f, .66f), Color.white, new Color(.53f, .91f, 1), 2);
        [InspectorName("선행 연구 필요")] public CAppearance Locked = new(new Color(.07f, .12f, .19f), new Color(.52f, .6f, .69f), new Color(.29f, .37f, .47f), 1);
    }

    [SerializeField, InspectorName("원형 버튼")] private CShape _circle = new();
    [SerializeField, InspectorName("사각형 버튼")] private CShape _square = new();

    [SerializeField, InspectorName("테두리 이미지")] private CStudyBorder _border;

    internal void Paint(Image background, TMP_Text icon, bool square, bool selected, bool researched, bool ready)
    {
        CShape shape = square ? _square : _circle;
        CAppearance state = selected ? shape.Selected : researched ? shape.Researched :
            ready ? shape.Available : shape.Locked;
        background.overrideSprite = state.Override != null ? state.Override : shape.DefaultSprite;
        background.color = state.Fill;
        icon.color = state.Icon;

        Sprite border = state.BorderSprite != null ? state.BorderSprite : shape.DefaultBorder;
        _border.Show(border, state.Border, square, state.Thickness);
    }

    internal System.Action Enter, Exit, Right, DoubleClick;
    public void OnPointerEnter(PointerEventData data) => Enter?.Invoke();
    public void OnPointerExit(PointerEventData data) => Exit?.Invoke();

    public void OnPointerClick(PointerEventData data)
    {
        if (data.button == PointerEventData.InputButton.Left && data.clickCount > 0 && data.clickCount % 2 == 0)
        {
            DoubleClick?.Invoke();
        }
        else if (data.button == PointerEventData.InputButton.Right)
        {
            Right?.Invoke();
        }
    }
}
