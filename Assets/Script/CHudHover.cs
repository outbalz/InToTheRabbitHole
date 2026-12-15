using System;
using UnityEngine;
using UnityEngine.EventSystems;

public sealed class CHudHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    internal Action<bool> Hover;
    internal Action DoubleClick;

    public void OnPointerClick(PointerEventData data)
    {
        if (data.button == PointerEventData.InputButton.Left && data.clickCount == 2)
        {
            DoubleClick?.Invoke();
        }
    }

    public void OnPointerEnter(PointerEventData data) => Hover?.Invoke(true);
    public void OnPointerExit(PointerEventData data) => Hover?.Invoke(false);
    private void OnDisable() => Hover?.Invoke(false);
}
