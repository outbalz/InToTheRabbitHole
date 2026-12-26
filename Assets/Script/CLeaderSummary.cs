using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class CLeaderSummary : MonoBehaviour
{
    public TMP_Text Name, Squad, Health, Attack, Passive, PassiveBody, Skill, SkillBody;
    public Image Gauge;
    public RectTransform Rect => (RectTransform)transform;

    public Vector2 Fit()
    {
        LayoutRebuilder.ForceRebuildLayoutImmediate(Rect);
        Rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, LayoutUtility.GetPreferredHeight(Rect));
        return Rect.rect.size;
    }
}
