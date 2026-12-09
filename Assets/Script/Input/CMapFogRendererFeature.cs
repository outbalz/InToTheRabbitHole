using UnityEngine;
using UnityEngine.Rendering.Universal;

public sealed class CMapFogRendererFeature : FullScreenPassRendererFeature
{
    [SerializeField] private Shader _fogShader;

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        Camera camera = renderingData.cameraData.camera;

        if (_fogShader == null || renderingData.cameraData.renderType != CameraRenderType.Base ||
            camera.cameraType != CameraType.Game ||
            !camera.TryGetComponent(out CMapFog fog) || !fog.isActiveAndEnabled)
        {
            return;
        }

        passMaterial = fog.GetMaterial(_fogShader);
        injectionPoint = InjectionPoint.BeforeRenderingPostProcessing;
        requirements = ScriptableRenderPassInput.Depth;
        fetchColorBuffer = false;
        bindDepthStencilAttachment = false;
        base.AddRenderPasses(renderer, ref renderingData);
        passMaterial = null;
    }
}
