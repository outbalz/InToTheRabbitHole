using TMPro;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Button), typeof(CHudHover))]
public sealed class CLeaderPortrait : MonoBehaviour
{
    [SerializeField] internal RawImage Face, Halo, Flash;
    [SerializeField] internal CPortraitGauge Bar;
    [SerializeField] internal TMP_Text Name, Health, Countdown, Followers;
    [SerializeField] internal CSkillClock Cooldown;

    internal RectTransform Root => (RectTransform)transform;
    internal CUnitManager Unit;
    internal int Version;
    internal CRecruitmentBuilding Hall;
    internal float FlashStart = -1f;
}
