using UnityEngine;

public sealed partial class CRecruitmentBuilding
{
    private GameObject _highlightedModel;
    private Renderer[] _litRenderers;
    private MaterialPropertyBlock[] _originalColors;
    private bool _charred;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly Color Burnt = new(0.13f, 0.1f, 0.09f);
    private readonly System.Collections.Generic.List<SScorch> _scorch = new();

    private struct SScorch
    {
        internal Renderer Part;
        internal int Slot;
        internal MaterialPropertyBlock Original, Tint;
        internal Color BaseColor, Color;
    }

    private void CacheScorch(Renderer part)
    {
        Material[] materials = part.sharedMaterials;

        for (int i = 0; i < materials.Length; i++)
        {
            Material material = materials[i];

            if (material == null)
            {
                continue;
            }

            MaterialPropertyBlock original = new();
            MaterialPropertyBlock tint = new();
            part.GetPropertyBlock(original, i);

            if (original.isEmpty)
            {
                part.GetPropertyBlock(tint);
            }
            else
            {
                part.GetPropertyBlock(tint, i);
            }

            Color Read(int id) => tint.HasColor(id) ? tint.GetColor(id) :
                material.HasColor(id) ? material.GetColor(id) : Color.white;
            _scorch.Add(new SScorch
            {
                Part = part, Slot = i, Original = original.isEmpty ? null : original, Tint = tint,
                BaseColor = Read(BaseColorId), Color = Read(ColorId)
            });
        }
    }

    private void UpdateScorch()
    {
        float fraction = Durability / MaxDurability;

        foreach (SScorch entry in _scorch)
        {
            entry.Tint.SetColor(BaseColorId, Color.Lerp(Burnt, entry.BaseColor, fraction));
            entry.Tint.SetColor(ColorId, Color.Lerp(Burnt, entry.Color, fraction));
            entry.Part.SetPropertyBlock(entry.Tint, entry.Slot);
        }
    }

    internal float HighlightRadius
    {
        get
        {
            Transform marker = _clickVolume.transform;
            Vector3 diagonal = marker.TransformVector(new Vector3(_plotSize.x, 0, _plotSize.z));
            return diagonal.magnitude * 0.5f + 0.2f;
        }
    }

    private bool _highlightShortfall;

    internal void Highlight(bool enabled, bool shortfall = false)
    {
        bool charred = IsOutpost && ConstructionLocked;
        enabled |= charred;

        if (_highlightedModel == (enabled ? _model : null) && _charred == charred && _highlightShortfall == shortfall)
        {
            return;
        }

        foreach (SScorch entry in _scorch)
        {
            if (entry.Part != null)
            {
                entry.Part.SetPropertyBlock(entry.Original, entry.Slot);
            }
        }

        _scorch.Clear();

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

        _highlightShortfall = shortfall;
        _charred = charred;
        _highlightedModel = enabled ? _model : null;
        _litRenderers = null;
        _originalColors = null;

        if (!enabled)
        {
            return;
        }

        if (charred)
        {
            foreach (MeshRenderer part in _model.GetComponentsInChildren<MeshRenderer>(true))
            {
                CacheScorch(part);
            }

            UpdateScorch();
            return;
        }

        _litRenderers = _model.GetComponentsInChildren<MeshRenderer>(true);
        _originalColors = new MaterialPropertyBlock[_litRenderers.Length];
        MaterialPropertyBlock tint = new();
        Color color = shortfall ? new Color(1.95f, 1.52f, 0.14f) : _village.Tool == EBuildingTool.Demolish
            ? new Color(1.8f, 0.42f, 0.32f)
            : new Color(0.38f, 1.8f, 1.12f);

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
