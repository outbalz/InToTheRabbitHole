using UnityEngine;
using UnityEngine.EventSystems;

public sealed class CStudyPointer : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
    internal System.Action Enter, Exit, Right;
    public void OnPointerEnter(PointerEventData data) => Enter?.Invoke();
    public void OnPointerExit(PointerEventData data) => Exit?.Invoke();

    public void OnPointerClick(PointerEventData data)
    {
        if (data.button == PointerEventData.InputButton.Right)
        {
            Right?.Invoke();
        }
    }
}
