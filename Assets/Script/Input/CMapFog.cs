using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
[AddComponentMenu("Rendering/Map Fog")]
public sealed class CMapFog : MonoBehaviour
{
    private static readonly int MapCenterRadiusId = Shader.PropertyToID("_MapCenterRadius");
    private static readonly int WorldColorId = Shader.PropertyToID("_WorldFogColor");
    private static readonly int WorldSettingsId = Shader.PropertyToID("_WorldFogSettings");
    private static readonly int ScreenColorId = Shader.PropertyToID("_ScreenFogColor");
    private static readonly int ScreenSettingsId = Shader.PropertyToID("_ScreenFogSettings");

    [Header("World Fog")]
    [SerializeField] private Terrain _terrain;
    [SerializeField] private Color _worldColor = new Color(0.84f, 0.80f, 0.71f);
    [SerializeField, Range(0f, 1f)] private float _worldDensity = 1f;
    [Tooltip("Radius where fog begins, as a fraction of the distance to the closest terrain edge.")]
    [SerializeField, Range(0f, 0.98f)] private float _worldStart = 0.62f;
    [Tooltip("Radius where fog reaches full density, as a fraction of the distance to the closest terrain edge.")]
    [SerializeField, Range(0.01f, 1f)] private float _worldEnd = 0.94f;
    [SerializeField, Range(0f, 1f)] private float _horizonDensity = 1f;

    [Header("Screen Edge Fog")]
    [SerializeField] private Color _screenColor = new Color(0.90f, 0.86f, 0.78f);
    [SerializeField, Range(0f, 1f)] private float _screenDensity = 0.15f;
    [Tooltip("How far the radial fade extends inward, as a fraction of the screen at each edge midpoint.")]
    [SerializeField, Range(0.01f, 0.5f)] private float _screenWidth = 0.17f;

    private Material _material;

    internal Material GetMaterial(Shader shader)
    {
        TerrainData terrainData = _terrain != null ? _terrain.terrainData : null;
        float worldDensity = terrainData != null ? _worldDensity : 0f;

        if (worldDensity <= 0f && _screenDensity <= 0f)
        {
            return null;
        }

        if (_material == null || _material.shader != shader)
        {
            ReleaseMaterial();
            _material = CoreUtils.CreateEngineMaterial(shader);
        }

        if (terrainData != null)
        {
            Vector3 halfSize = terrainData.size * 0.5f;
            Vector3 center = _terrain.transform.position + halfSize;
            float inverseRadius = 1f / Mathf.Min(halfSize.x, halfSize.z);
            _material.SetVector(MapCenterRadiusId, new Vector4(center.x, center.z, inverseRadius, 0f));
        }

        float worldEnd = Mathf.Max(_worldStart + 0.01f, _worldEnd);
        _material.SetColor(WorldColorId, _worldColor);
        _material.SetVector(WorldSettingsId, new Vector4(_worldStart, worldEnd, worldDensity, _horizonDensity));
        _material.SetColor(ScreenColorId, _screenColor);
        _material.SetVector(ScreenSettingsId, new Vector4(_screenWidth, _screenDensity, 0f, 0f));
        return _material;
    }

    private void OnDisable()
    {
        ReleaseMaterial();
    }

    private void ReleaseMaterial()
    {
        CoreUtils.Destroy(_material);
        _material = null;
    }
}
