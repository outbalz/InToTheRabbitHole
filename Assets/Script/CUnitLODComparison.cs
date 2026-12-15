using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class CUnitLODComparison : MonoBehaviour
{
    public Animator[] Models;
    public Camera View;
    public Canvas Labels;
    public TMP_Text Status;

    private int _mode;
    private bool _paused;
    private float _clock;
    private float _yaw;
    private Vector3 _home;
    private float _size;
    private int _last = -1;

    private void Start()
    {
        _home = View.transform.position;
        _size = View.orthographicSize;

        foreach (Animator model in Models)
        {
            model.speed = 0f;
        }

    }

    private void Update()
    {
        Keyboard keys = Keyboard.current;

        if (keys != null)
        {

            if (keys.digit0Key.wasPressedThisFrame || keys.digit1Key.wasPressedThisFrame ||
                keys.digit2Key.wasPressedThisFrame || keys.digit3Key.wasPressedThisFrame)
            {
                _mode = keys.digit1Key.wasPressedThisFrame ? 1 : keys.digit2Key.wasPressedThisFrame ? 2 :
                    keys.digit3Key.wasPressedThisFrame ? 3 : 0;
                _clock = 0f;
                _last = -1;
            }

            if (keys.spaceKey.wasPressedThisFrame)
            {
                _paused = !_paused;
                _last = -1;
            }

            if (keys.rightArrowKey.wasPressedThisFrame)
            {
                _paused = true;
                _clock += 1f / 30f;
                _last = -1;
            }

            if (keys.hKey.wasPressedThisFrame)
            {
                Labels.enabled = !Labels.enabled;
            }

            if (keys.rKey.wasPressedThisFrame)
            {
                _yaw = 0f;
                View.transform.position = _home;
                View.orthographicSize = _size;
                Labels.enabled = true;
            }

        }

        Mouse mouse = Mouse.current;

        if (mouse != null)
        {
            Vector2 delta = mouse.delta.ReadValue();

            if (mouse.leftButton.isPressed)
            {
                _yaw -= delta.x * 0.4f;
            }

            if (mouse.rightButton.isPressed)
            {
                View.transform.position -= (Vector3)delta * (2f * View.orthographicSize / Screen.height);
            }

            float wheel = mouse.scroll.ReadValue().y;

            if (wheel != 0f)
            {
                Vector3 point = mouse.position.ReadValue();
                Vector3 before = View.ScreenToWorldPoint(point);
                View.orthographicSize = Mathf.Clamp(View.orthographicSize *
                    (wheel > 0f ? 0.86f : 1f / 0.86f), 0.2f, _size * 1.5f);
                View.transform.position += before - View.ScreenToWorldPoint(point);
            }

        }

        if (!_paused)
        {
            _clock += Time.unscaledDeltaTime;
        }

        int motion = _mode == 0 ? 1 + (int)(_clock / 4f) % 3 : _mode;

        if (_last != motion)
        {
            _last = motion;
            string name = motion == 1 ? "대기" : motion == 2 ? "달리기" : "공격";
            Status.text = (_mode == 0 ? "자동   /   " : "") + name + (_paused ? "   ·   일시 정지" : "");
        }

        Sample(motion, _mode == 0 ? _clock % 4f : _clock, _yaw);
    }

    public void Sample(int motion, float seconds, float yaw)
    {
        bool run = motion == 2;

        foreach (Animator model in Models)
        {
            model.transform.rotation = Quaternion.Euler(0f, 180f + yaw, 0f);
            model.SetFloat("Speed", run ? 1f : 0f);
            model.SetLayerWeight(1, run ? 0.65f : 1f);
            model.SetLayerWeight(2, run ? 0.55f : 0f);
            model.PlayInFixedTime(run ? "Base Layer.Move" : "Base Layer.Idle", 0, seconds);
            model.PlayInFixedTime(motion == 3 ? "Weapon.Attack" : "Weapon.Hold", 1, motion == 3 ? seconds % 1.15f : seconds);
            model.Update(0f);
        }

    }
}
