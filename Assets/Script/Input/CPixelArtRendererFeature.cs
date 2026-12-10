using UnityEngine;
using UnityEngine.Rendering.Universal;

public sealed class CPixelArtRendererFeature : FullScreenPassRendererFeature
{
    [SerializeField] private Shader _pixelArtShader;

    public override void Create()
    {
        injectionPoint = InjectionPoint.AfterRenderingPostProcessing;
        requirements = ScriptableRenderPassInput.None;
        fetchColorBuffer = true;
        bindDepthStencilAttachment = false;
        passIndex = 0;
        base.Create();
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        Camera camera = renderingData.cameraData.camera;

        if (_pixelArtShader == null || renderingData.cameraData.renderType != CameraRenderType.Base ||
            camera.cameraType != CameraType.Game ||
            !camera.TryGetComponent(out CPixelArtPreview preview) || !preview.isActiveAndEnabled)
        {
            return;
        }

        RenderTextureDescriptor target = renderingData.cameraData.cameraTargetDescriptor;
        passMaterial = preview.GetMaterial(_pixelArtShader, target.width, target.height);
        base.AddRenderPasses(renderer, ref renderingData);
        passMaterial = null;
    }
}
