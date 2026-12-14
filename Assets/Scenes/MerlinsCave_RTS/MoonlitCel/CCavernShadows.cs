using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(Camera))]
public sealed class CCavernShadows : MonoBehaviour
{
    private Camera view;
    private UniversalRenderPipelineAsset active;
    private float previous;

    private void OnEnable()
    {
        view = GetComponent<Camera>();
        RenderPipelineManager.beginCameraRendering += BeginView;
        RenderPipelineManager.endCameraRendering += EndView;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= BeginView;
        RenderPipelineManager.endCameraRendering -= EndView;
        Restore();
    }

    // URP reads its shadow range when constructing camera data after this event.
    private void BeginView(ScriptableRenderContext context, Camera camera)
    {
        if (camera != view || !camera.orthographic)
        {
            return;
        }

        Restore();
        active = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;

        if (!active)
        {
            return;
        }

        previous = active.shadowDistance;
        float elevation = Mathf.Max(.2f, -view.transform.forward.y);
        float farBank = view.transform.position.y / elevation + view.orthographicSize / elevation + 32f;
        active.shadowDistance = Mathf.Max(previous, Mathf.Min(farBank, view.farClipPlane));
    }

    private void EndView(ScriptableRenderContext context, Camera camera)
    {
        if (camera == view)
        {
            Restore();
        }
    }

    private void Restore()
    {
        if (active)
        {
            active.shadowDistance = previous;
            active = null;
        }
    }
}
