using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class CVillageConstruction
{
    [Serializable]
    private struct SRenderModel
    {
        public GameObject Source;
        public GameObject Model;
    }

    // Populated on the processed scene only. Placement previews use the authoring prefab.
    [SerializeField, HideInInspector] private List<SRenderModel> _renderModels = new();

    internal GameObject RenderModel(GameObject source)
    {

        foreach (SRenderModel entry in _renderModels)
        {

            if (entry.Source == source && entry.Model != null)
            {
                return entry.Model;
            }

        }

        return source;
    }

#if UNITY_EDITOR
    public void BakeRenderModels(Func<GameObject, bool> bake)
    {

        if (_renderModels.Count > 0)
        {
            return;
        }

        GameObject library = new GameObject("Building render models");
        library.SetActive(false);
        library.transform.SetParent(transform, false);

        foreach (CBuildingOption option in _options)
        {

            for (int level = 1; level <= 5; level++)
            {
                GameObject source = level == 1 ? option.Prefab : option.Progression?.Step(level)?.Model;

                if (source == null || RenderModel(source) != source)
                {
                    continue;
                }

                GameObject model = Instantiate(source, library.transform, false);

                if (!bake(model))
                {
                    DestroyImmediate(model);
                    continue;
                }

                model.name = source.name;
                _renderModels.Add(new SRenderModel { Source = source, Model = model });
            }

        }

    }
#endif
}
