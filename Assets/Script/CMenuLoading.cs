using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class CMenuLoading : MonoBehaviour
{
    [Header("플레이 팁")]
    [Min(0), Tooltip("씬 로딩이 시작된 뒤 팁이 나타나기까지의 시간(초)")]
    public float TipDelay = 2f;
    [TextArea(2, 4)] public string[] Tips;
    [Header("화면 구성")]
    public CanvasGroup Content;
    public TMP_Text Heading, Status, Tip;
    public RectTransform Compass;
    public RawImage Flag;
    public Graphic[] Gems;

    private double _origin;
    private double _tipAt;
    private bool _waiting;
    internal float TipOpacity { get; private set; }

    internal string ChooseTip()
    {
        string chosen = "";
        int count = 0;
        System.Random random = new();

        foreach (string candidate in Tips)
        {
            if (!string.IsNullOrWhiteSpace(candidate) && random.Next(++count) == 0)
            {
                chosen = candidate;
            }
        }

        return chosen;
    }

    internal void Show(bool home, double origin, string tip, double tipAt, bool waiting, float opacity = 0)
    {
        Heading.text = home ? "원정을 마치고" : "당근 신단으로";
        Status.text = home ? "타이틀로 돌아가는 중" : "원정 준비 중";
        Tip.text = tip;
        _origin = origin;
        _tipAt = tipAt;
        _waiting = waiting;
        TipOpacity = opacity;
        Update();
    }

    private void Update()
    {
        double now = Time.realtimeSinceStartupAsDouble;
        RectTransform layout = (RectTransform)Compass.parent;
        Rect bounds = ((RectTransform)layout.parent).rect;
        float fit = Mathf.Min(bounds.width / layout.rect.width, bounds.height / layout.rect.height);
        layout.localScale = Vector3.one * fit;
        float t = (float)(now - _origin);
        Compass.localRotation = Quaternion.Euler(0, 0, -9 * t);
        Flag.canvasRenderer.SetAlpha(.92f + .08f * Mathf.Cos(t * 2));

        for (int i = 0; i < Gems.Length; i++)
        {
            Gems[i].canvasRenderer.SetAlpha(.62f + .38f * Mathf.Cos(t * 5 - i * 1.65f));
        }

        if (_waiting)
        {
            TipOpacity = Mathf.SmoothStep(0, 1, (float)(now - _tipAt) * 4);
        }

        Tip.alpha = TipOpacity;
    }
}
