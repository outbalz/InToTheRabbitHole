using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class CMenuSound : MonoBehaviour, IPointerEnterHandler
{
    private Selectable _target;

    // 일반 메뉴 버튼만 명시적으로 등록한다. 전용 효과음이 있는 동작에는 클릭음을 붙이지 않는다.
    internal static void Bind(params Button[] buttons)
    {
        foreach (Button button in buttons)
        {
            HoverOnly(button);
            button.onClick.RemoveListener(Click);
            button.onClick.AddListener(Click);
        }
    }

    internal static void HoverOnly(Selectable target)
    {
        if (!target.TryGetComponent(out CMenuSound sound))
        {
            sound = target.gameObject.AddComponent<CMenuSound>();
        }

        sound._target = target;
    }

    internal static void Click() => CSoundManager.Bank?.Click.Play();

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (_target.isActiveAndEnabled && _target.IsInteractable() && !eventData.dragging)
        {
            CSoundManager.Bank?.Hover.Play();
        }
    }
}
