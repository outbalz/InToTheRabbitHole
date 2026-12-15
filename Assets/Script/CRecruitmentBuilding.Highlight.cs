using UnityEngine;

public sealed partial class CRecruitmentBuilding
{
    private GameObject _highlightedModel;
    private Renderer[] _litRenderers;
    private MaterialPropertyBlock[] _originalColors;
    private bool _charred;

    internal float HighlightRadius
    {
        get
        {
            Transform marker = _clickVolume.transform;
            Vector3 diagonal = marker.TransformVector(new Vector3(_plotSize.x, 0, _plotSize.z));
            return diagonal.magnitude * 0.5f + 0.2f;
        }
    }

    internal void Highlight(bool enabled)
    {
        bool charred = IsOutpost && ConstructionLocked;
        enabled |= charred;

        if (_highlightedModel == (enabled ? _model : null) && _charred == charred)
        {
            return;
        }

        if (_litRenderers != null)
        {
            for (int i = 0; i < _litRenderers.Length; i++)
            {
                if (_litRenderers[i] != null)
                {
                    _litRenderers[i].SetPropertyBlock(_originalColors[i]);
                }
            }
        }

        _charred = charred;
        _highlightedModel = enabled ? _model : null;
        _litRenderers = null;
        _originalColors = null;

        if (!enabled)
        {
            return;
        }

        _litRenderers = _model.GetComponentsInChildren<MeshRenderer>(true);
        _originalColors = new MaterialPropertyBlock[_litRenderers.Length];
        MaterialPropertyBlock tint = new();
        Color color = charred ? new Color(0.13f, 0.1f, 0.09f) : new Color(0.38f, 1.8f, 1.12f);

        for (int i = 0; i < _litRenderers.Length; i++)
        {
            Renderer mesh = _litRenderers[i];

            if (mesh.HasPropertyBlock())
            {
                _originalColors[i] = new MaterialPropertyBlock();
                mesh.GetPropertyBlock(_originalColors[i]);
            }

            mesh.GetPropertyBlock(tint);
            tint.SetColor("_BaseColor", color);
            tint.SetColor("_Color", color);
            mesh.SetPropertyBlock(tint);
        }
    }
}
