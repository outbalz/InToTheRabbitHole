using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class CMapRenderQuality : MonoBehaviour
{
    private enum EZoomTier
    {
        Near,
        Mid,
        Far
    }

    [SerializeField] private Terrain _terrain;
    [Header("Zoom-out thresholds (mid / far)")]
    [SerializeField] private Vector2 _orthographicThresholds = new Vector2(26f, 42f);
    [SerializeField] private Vector2 _perspectiveThresholds = new Vector2(62f, 64f);
    [Header("Terrain detail and shadow distances")]
    [SerializeField, Min(0f)] private float _midDetailDistance = 90f;
    [SerializeField, Min(0f)] private float _midShadowDistance = 40f;
    [SerializeField, Min(0f)] private float _farDetailDistance = 55f;
    [SerializeField, Min(0f)] private float _farShadowDistance = 35f;

    private Camera _camera;
    private CRTSCameraController _controller;
    private EZoomTier _tier;
    private Terrain _managedTerrain;
    private float _originalDetailDistance;
    private UniversalRenderPipelineAsset _renderingPipeline;
    private float _originalShadowDistance;

    private void OnEnable()
    {
        if (!_terrain)
        {
            return;
        }

        _camera = GetComponent<Camera>();
        _controller = GetComponent<CRTSCameraController>();
        _managedTerrain = _terrain;
        _originalDetailDistance = _terrain.detailObjectDistance;
        _tier = EZoomTier.Near;
        UpdateZoomTier();
        RenderPipelineManager.beginCameraRendering += BeginCameraRendering;
        RenderPipelineManager.endCameraRendering += EndCameraRendering;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= BeginCameraRendering;
        RenderPipelineManager.endCameraRendering -= EndCameraRendering;
        RestoreShadowDistance();

        if (_managedTerrain)
        {
            _managedTerrain.detailObjectDistance = _originalDetailDistance;
        }

        _managedTerrain = null;
    }

    private void UpdateZoomTier()
    {
        bool orthographic = _camera.orthographic;
        float coverage = _controller != null && _controller.isActiveAndEnabled ? _controller.PerspectiveCoverage : 0f;
        float zoom = orthographic ? _camera.orthographicSize : coverage > 0f ? coverage : _camera.fieldOfView;
        Vector2 thresholds = orthographic ? _orthographicThresholds : _perspectiveThresholds;
        float hysteresis = orthographic ? 2f : .5f;
        float midThreshold = thresholds.x - (_tier == EZoomTier.Near ? 0f : hysteresis);
        float farThreshold = thresholds.y - (_tier == EZoomTier.Far ? hysteresis : 0f);
        EZoomTier nextTier = zoom >= farThreshold ? EZoomTier.Far :
            zoom >= midThreshold ? EZoomTier.Mid : EZoomTier.Near;

        if (nextTier == _tier)
        {
            return;
        }

        _tier = nextTier;
        float distance = _tier switch
        {
            EZoomTier.Mid => _midDetailDistance,
            EZoomTier.Far => _farDetailDistance,
            _ => _originalDetailDistance
        };
        _managedTerrain.detailObjectDistance = Mathf.Min(distance, _originalDetailDistance);
    }

    private void BeginCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        if (camera != _camera || !_managedTerrain)
        {
            return;
        }

        UpdateZoomTier();

        if (_tier == EZoomTier.Near || _renderingPipeline ||
            GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset pipeline)
        {
            return;
        }

        float distance = _tier == EZoomTier.Far ? _farShadowDistance : _midShadowDistance;

        if (distance >= pipeline.shadowDistance)
        {
            return;
        }

        // URP reads this setting when it prepares the camera for culling.
        _renderingPipeline = pipeline;
        _originalShadowDistance = pipeline.shadowDistance;
        pipeline.shadowDistance = distance;
    }

    private void EndCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        if (camera == _camera)
        {
            RestoreShadowDistance();
        }
    }

    private void RestoreShadowDistance()
    {
        if (_renderingPipeline)
        {
            _renderingPipeline.shadowDistance = _originalShadowDistance;
        }

        _renderingPipeline = null;
    }
}
