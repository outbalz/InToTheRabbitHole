using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed class CMenuHighlight : MonoBehaviour
{
    public RectTransform Band;
    public Button[] Buttons;
    public bool Horizontal;
    [Min(0.01f)] public float SmoothTime = 0.085f;
    private InputAction _pointer;
    private float _velocity;

    private void OnEnable()
    {
        _velocity = 0;

        if (Horizontal && Buttons.Length > 0)
        {
            Band.anchoredPosition = ((RectTransform)Buttons[0].transform).anchoredPosition;
        }
    }

    private void Start()
    {
        CInputDispatcher.Instance.TryGetAction("MousePosition", out _pointer);
    }

    private void LateUpdate()
    {
        if (_pointer == null || !Buttons[0].IsInteractable())
        {
            return;
        }

        Vector2 point = _pointer.ReadValue<Vector2>();
        RectTransform target = (RectTransform)Buttons[0].transform;

        foreach (Button button in Buttons)
        {
            RectTransform rect = (RectTransform)button.transform;

            if (button.IsInteractable() && RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, point, null, out Vector2 local)
                && Mathf.Abs(local.x) <= rect.rect.width * 0.5f && Mathf.Abs(local.y) <= rect.rect.height * 0.5f + 6f)
            {
                target = rect;
                break;
            }
        }

        Vector2 position = Band.anchoredPosition;
        int axis = Horizontal ? 0 : 1;
        position[axis] = Mathf.SmoothDamp(position[axis], target.anchoredPosition[axis], ref _velocity,
            SmoothTime, Mathf.Infinity, Time.unscaledDeltaTime);
        Band.anchoredPosition = position;
    }
}
