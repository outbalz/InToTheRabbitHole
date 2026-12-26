using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class CKeywordCard : MonoBehaviour
{
    public Image Stripe;
    public TMP_Text Title, Subtitle, Body;
    public RectTransform Rect => (RectTransform)transform;

    public void Show(SOKeywordCatalog.CEntry entry, Color accent, string description, string subtitle)
    {
        gameObject.SetActive(true);
        Stripe.color = Title.color = accent;
        Title.text = entry.Title;
        Subtitle.text = subtitle;
        Subtitle.gameObject.SetActive(!string.IsNullOrEmpty(subtitle));
        Body.text = description;
        LayoutRebuilder.ForceRebuildLayoutImmediate(Rect);
        Rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, LayoutUtility.GetPreferredHeight(Rect));
    }
}
