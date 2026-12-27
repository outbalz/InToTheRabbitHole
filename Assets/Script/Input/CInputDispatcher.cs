using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[Serializable]
public class CInputActionData
{
    [SerializeField] private InputActionReference _reference;
    [SerializeField] private string _actionName;

    public InputActionReference Reference => _reference;
    public string ActionName => _actionName;
    internal InputAction RuntimeAction { get; set; }
    public event Action OnPerformedAction;
    public event Action OnStartedAction;
    public event Action OnCanceledAction;

    public virtual void OnStarted(InputAction.CallbackContext context)
    {
        OnStartedAction?.Invoke();
    }

    public virtual void OnPerformed(InputAction.CallbackContext context)
    {
        OnPerformedAction?.Invoke();
    }

    public virtual void OnCanceled(InputAction.CallbackContext context)
    {
        OnCanceledAction?.Invoke();
    }
}

[Serializable]
public class CInputVectorActionData : CInputActionData
{
    public Vector2 Value => RuntimeAction?.ReadValue<Vector2>() ?? Vector2.zero;
}

[Serializable]
public class CInputFloatActionData : CInputActionData
{
    public float Value => RuntimeAction?.ReadValue<float>() ?? 0f;
}

[DefaultExecutionOrder(-10)]
public class CInputDispatcher : CSingletonDontDstroyAtLoad<CInputDispatcher>
{
    [SerializeReference, SubclassSelector]
    private List<CInputActionData> _inputActions = new List<CInputActionData>();

    private readonly Dictionary<string, CInputActionData> _actionMap = new Dictionary<string, CInputActionData>();
    private bool _ownsActions;

    protected override void Awake()
    {
        base.Awake();

        if (Instance != this)
        {
            return;
        }

        _ownsActions = true;
        HashSet<InputAction> references = new HashSet<InputAction>();

        foreach (CInputActionData data in _inputActions ?? new List<CInputActionData>())
        {
            InputAction source = data?.Reference != null ? data.Reference.action : null;

            if (source == null || string.IsNullOrWhiteSpace(data.ActionName))
            {
                Debug.LogWarning("Input action requires a valid reference and a name.", this);
                continue;
            }

            if (_actionMap.ContainsKey(data.ActionName) || !references.Add(source))
            {
                Debug.LogWarning($"Duplicate input action '{data.ActionName}'.", this);
                continue;
            }

            // The project asset can also be used by the EventSystem.
            data.RuntimeAction = source.Clone();
            _actionMap.Add(data.ActionName, data);
        }

    }

    private void OnEnable()
    {

        if (!_ownsActions)
        {
            return;
        }

        foreach (CInputActionData data in _actionMap.Values)
        {
            InputAction action = data.RuntimeAction;
            action.started += data.OnStarted;
            action.performed += data.OnPerformed;
            action.canceled += data.OnCanceled;
            action.Enable();
        }

    }

    private void OnDisable()
    {

        foreach (CInputActionData data in _actionMap.Values)
        {
            InputAction action = data.RuntimeAction;
            action.started -= data.OnStarted;
            action.performed -= data.OnPerformed;
            action.canceled -= data.OnCanceled;
            action.Disable();
        }

    }

    protected override void OnDestroy()
    {

        foreach (CInputActionData data in _actionMap.Values)
        {
            data.RuntimeAction.Dispose();
            data.RuntimeAction = null;
        }

        _actionMap.Clear();
        base.OnDestroy();
    }

    public bool TryGetActionData(string actionName, out CInputActionData data) =>
        _actionMap.TryGetValue(actionName ?? string.Empty, out data);

    public bool TryGetAction(string actionName, out InputAction action)
    {
        TryGetActionData(actionName, out CInputActionData data);
        action = data?.RuntimeAction;
        return action != null;
    }

    public static bool Pressed(string name) =>
        HasInstance && Instance.TryGetAction(name, out InputAction action) && action.WasPressedThisFrame();

    public static bool Held(string name) =>
        HasInstance && Instance.TryGetAction(name, out InputAction action) && action.IsPressed();

    public void ToggleAction(string actionName, bool enable)
    {

        if (!isActiveAndEnabled || !TryGetAction(actionName, out InputAction action))
        {
            return;
        }

        if (enable)
        {
            action.Enable();
        }

        else
        {
            action.Disable();
        }

    }
}
