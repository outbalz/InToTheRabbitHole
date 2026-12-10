using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
[AddComponentMenu("Rendering/Pixel Art Preview")]
public sealed class CPixelArtPreview : MonoBehaviour
{
    private static readonly int PixelGridId = Shader.PropertyToID("_PixelGrid");
    private static readonly int ColorStepsId = Shader.PropertyToID("_ColorSteps");
    private static readonly int PaletteStrengthId = Shader.PropertyToID("_PaletteStrength");

    [Tooltip("Number of pixel rows in the image. Lower values make the pixels larger.")]
    [SerializeField, Range(90, 720)] private int _pixelHeight = 240;
    [Tooltip("Number of levels per color channel at full palette strength.")]
    [SerializeField, Range(4, 64)] private int _colorSteps = 16;
    [Tooltip("How strongly the colors are reduced. Set to zero for pixelation only.")]
    [SerializeField, Range(0f, 1f)] private float _paletteStrength = 0.75f;

    private Material _material;

    internal Material GetMaterial(Shader shader, int targetWidth, int targetHeight)
    {
        if (_material == null)
        {
            _material = CoreUtils.CreateEngineMaterial(shader);
        }

        int rows = Mathf.Clamp(_pixelHeight, 1, targetHeight);
        int columns = Mathf.Clamp(Mathf.RoundToInt(rows * (targetWidth / (float)targetHeight)), 1, targetWidth);
        _material.SetVector(PixelGridId, new Vector4(columns, rows, 0f, 0f));
        _material.SetFloat(ColorStepsId, _colorSteps);
        _material.SetFloat(PaletteStrengthId, _paletteStrength);
        return _material;
    }

    private void OnDisable()
    {
        CoreUtils.Destroy(_material);
        _material = null;
    }
}
