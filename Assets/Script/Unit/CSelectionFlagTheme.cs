using UnityEngine;

[RequireComponent(typeof(MeshRenderer))]
public sealed class CSelectionFlagTheme : MonoBehaviour
{
    private static readonly int ClothTint = Shader.PropertyToID("_ClothTint");
    private static readonly int Opacity = Shader.PropertyToID("_FlagOpacity");
    private static readonly int Ground = Shader.PropertyToID("_GroundOverride");
    private CUnitManager _owner;
    private SOUnitDefinition _definition;
    private MeshRenderer _marker;
    private MaterialPropertyBlock _properties;
    private CUnitSelectionManager _manager;
    private GameObject _light;
    private float _alpha;
    private int _ground;
    internal bool Selected { get; set; }
    internal bool Hovered { get; set; }
    internal CUnitManager Owner => _owner;
    private float _height;
    private float _speed;

    // Match the view-facing quad and the visible cloth area in SelectionPreview.shader.
    internal bool HitTest(Camera camera, Vector2 pointer, out float depth)
    {
        Vector3 head = transform.position + Vector3.up * 1.76f;
        Vector3 screen = camera.WorldToScreenPoint(head);
        depth = screen.z;

        if (depth < camera.nearClipPlane || depth > camera.farClipPlane || !_marker.enabled)
        {
            return false;
        }

        float scale = Mathf.Clamp(depth * .062f, 1f, 2.3f);
        float pixels = camera.pixelHeight * camera.projectionMatrix.m11 * .5f /
            (camera.orthographic ? 1f : depth);
        float bob = .042f * Mathf.Sin(Time.time * _speed * 3f);
        float center = screen.y + pixels * (_height - 1.76f + .09f + .29f * (scale - 1f) + bob);
        float half = .37f * scale * pixels;
        float y = (pointer.y - center) / half;
        float width = Mathf.Lerp(.04f, .62f, Mathf.InverseLerp(-.84f, -.53f, y));

        return Mathf.Abs(y) <= .84f + 2f / half && Mathf.Abs(pointer.x - screen.x) <= width * half + 2f;
    }

    internal void Bind(CUnitSelectionManager manager)
    {
        _manager = manager;

        if (isActiveAndEnabled)
        {
            _manager.RegisterFlag(this);
        }

        Selected = false;
        _definition = null;
    }

    private void OnEnable()
    {
        _marker = GetComponent<MeshRenderer>();
        _height = _marker.sharedMaterial.GetFloat("_Height");
        _speed = _marker.sharedMaterial.GetFloat("_Speed");

        if (_manager != null)
        {
            _manager.RegisterFlag(this);
        }

        _properties ??= new MaterialPropertyBlock();
        OnTransformParentChanged();
    }

    private void OnDisable()
    {
        Hovered = false;

        if (_manager != null)
        {
            _manager.UnregisterFlag(this);
        }
    }

    private void OnTransformParentChanged()
    {
        _owner = GetComponentInParent<CUnitManager>();
        _definition = null;

        if (isActiveAndEnabled && _marker != null)
        {
            _marker.SetPropertyBlock(null);
            LateUpdate();
        }
    }

    private void LateUpdate()
    {
        SOUnitDefinition current = _owner != null ? _owner.Definition : null;
        bool visible = _manager == null || (_owner != null && _owner.IsAlive && _owner.isActiveAndEnabled);
        bool selected = visible && (Selected || _owner != null && _owner.Stats.Home != null && _owner.Stats.Home.ExchangeTarget);
        float alpha = _manager == null || selected ? 1f : Hovered ? _manager.HoverFlagAlpha : _manager.IdleFlagAlpha;
        int ground = _manager == null ? -1 : selected ? (int)_manager.GroundStyle : 0;
        bool showLight = ground == (int)ELeaderGroundStyle.TacticalLight;

        if (showLight && _light == null && _manager.LightPrefab != null)
        {
            _light = Instantiate(_manager.LightPrefab, transform, false);
        }

        if (_light != null && _light.activeSelf != showLight)
        {
            _light.SetActive(showLight);
        }

        if (showLight && _light != null)
        {
            ground = 0;
        }

        bool render = visible && alpha > 0f;

        if (_marker.enabled != render)
        {
            _marker.enabled = render;
        }

        if (current == null || (current == _definition && alpha == _alpha && ground == _ground))
        {
            return;
        }

        _definition = current;
        _alpha = alpha;
        _ground = ground;
        _properties.SetColor(ClothTint, current.PortraitTheme);
        _properties.SetFloat(Opacity, alpha);
        _properties.SetFloat(Ground, ground);
        _marker.SetPropertyBlock(_properties);
    }
}
