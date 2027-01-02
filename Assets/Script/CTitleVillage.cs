using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Only visual data crosses scene boundaries. No unit, economy or simulation state.
[Serializable]
internal sealed class CTitleVillageData
{
    internal static string FileName => Path.Combine(Application.persistentDataPath, "TitleVillage.json");

    [Serializable]
    internal struct SBuilding
    {
        public int Kind, Level;
        public Vector3 Position;
        public Quaternion Rotation;
        public Color Roof;
    }

    [Serializable]
    internal struct SProp
    {
        public string Id;
        public Vector3 Position, Scale;
        public Quaternion Rotation;
    }

    public int Version = 1;
    public float Scale, Lod;
    public List<SBuilding> Buildings = new();
    public List<SProp> Props = new();
    public int Style;
    public bool Roads, Yards;
    public Vector4 Map;
    public string Mask;
}

public sealed partial class CVillageConstruction
{
    internal bool SaveTitleVillage()
    {
        if (_built.Count == 0)
        {
            return false;
        }

        try
        {
            CTitleVillageData data = new()
            {
                Scale = _buildingScale, Lod = _buildingLodDistance, Style = (int)_groundStyle,
                Roads = _progressivePaving, Yards = _paveYards
            };

            foreach (CRecruitmentBuilding building in _built)
            {
                if (building != null)
                {
                    data.Buildings.Add(new CTitleVillageData.SBuilding
                    {
                        Kind = building.TypeIndex, Level = building.Level, Roof = RoofTint(building),
                        Position = building.transform.position, Rotation = building.transform.rotation
                    });
                }
            }

            if (data.Buildings.Count == 0)
            {
                return false;
            }

            if (_decorRoot != null)
            {
                foreach (Transform child in _decorRoot)
                {
                    if (child.name.StartsWith("Court · ", StringComparison.Ordinal))
                    {
                        foreach (Transform part in child)
                        {
                            SaveProp(part, data);
                        }
                    }
                    else
                    {
                        SaveProp(child, data);
                    }
                }
            }

            if (_groundPaint != null && Shader.GetGlobalTexture(VillageMask) == _groundPaint.Mask)
            {
                data.Map = Shader.GetGlobalVector(VillageMap);
                data.Mask = Convert.ToBase64String(_groundPaint.Mask.EncodeToPNG());
            }

            string path = CTitleVillageData.FileName;
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(data));

            if (File.Exists(path))
            {
                File.Replace(temp, path, null);
            }
            else
            {
                File.Move(temp, path);
            }

            return true;
        }
        catch (Exception error)
        {
            Debug.LogWarning($"타이틀 마을 저장 실패 · {error.Message}");
            return false;
        }
    }

    private static void SaveProp(Transform item, CTitleVillageData data)
    {
        if (!item.gameObject.activeInHierarchy || item.name.StartsWith("Verge · ", StringComparison.Ordinal))
        {
            return;
        }

        string id = item.name == "Shared fence" ? "Fence" : item.name.Replace("(Clone)", "");
        data.Props.Add(new CTitleVillageData.SProp
        {
            Id = id, Position = item.position, Rotation = item.rotation, Scale = item.lossyScale
        });
    }

    internal static void ShowTitleGround(CTitleVillageData data, Texture2D mask)
    {
        Shader.SetGlobalFloat(GroundStyle, data?.Style ?? 0);
        Shader.SetGlobalFloat(ProgressivePaving, data?.Roads == true ? 1f : 0f);
        Shader.SetGlobalFloat(YardPaving, data?.Yards == true ? 1f : 0f);
        Shader.SetGlobalTexture(VillageMask, mask != null ? mask : Texture2D.blackTexture);
        Shader.SetGlobalVector(VillageMap, mask != null ? data.Map : Vector4.zero);
    }
}

[DisallowMultipleComponent]
public sealed partial class CTitleVillage : MonoBehaviour
{
    [SerializeField] private SOBuildingProgression[] _models;
    [SerializeField] private Transform _shrine;
    private Texture2D _mask;

    private void Awake()
    {
#if UNITY_EDITOR
        if (_film)
        {
            return;
        }
#endif
        string path = CTitleVillageData.FileName;

        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            CTitleVillageData data = JsonUtility.FromJson<CTitleVillageData>(File.ReadAllText(path));

            if (data == null || data.Version != 1 || data.Buildings == null || data.Buildings.Count == 0 ||
                data.Scale <= 0 || data.Buildings.Count > 512 || data.Props == null || data.Props.Count > 20000)
            {
                return;
            }

            Restore(data);
        }
        catch (Exception error)
        {
            Debug.LogWarning($"타이틀 마을 불러오기 실패 · {error.Message}");
        }
    }

    // Use the authored title shot before the scene transition starts moving the camera.
    private Plane[] ForegroundPlanes()
    {
        Camera view = Camera.main;

        if (view == null || _shrine == null)
        {
            return null;
        }

        Vector3 towardCamera = Vector3.ProjectOnPlane(view.transform.position - _shrine.position, Vector3.up).normalized;
        Plane[] planes = GeometryUtility.CalculateFrustumPlanes(view);
        // Limit the sight line to the shrine and the two rabbits. Keep houses on the flanks.
        planes[5] = new Plane(towardCamera, _shrine.position);
        Vector3 side = Vector3.Cross(Vector3.up, towardCamera);
        const float halfWidth = 3.5f;
        Array.Resize(ref planes, 8);
        planes[6] = new Plane(side, _shrine.position - side * halfWidth);
        planes[7] = new Plane(-side, _shrine.position + side * halfWidth);
        return planes;
    }

    private static bool BlocksTitle(GameObject view, Plane[] planes)
    {
        if (planes == null)
        {
            return false;
        }

        // The village parent is still inactive. Test each mesh in local space so rotated
        // roof corners and the invisible placement footprint don't inflate the bounds.
        foreach (MeshRenderer part in view.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!part.enabled || !part.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null)
            {
                continue;
            }

            Bounds mesh = filter.sharedMesh.bounds;
            Matrix4x4 matrix = part.transform.localToWorldMatrix;
            Vector3 center = matrix.MultiplyPoint3x4(mesh.center);
            Matrix4x4 transpose = matrix.transpose;
            bool visible = true;

            foreach (Plane plane in planes)
            {
                Vector3 axis = transpose.MultiplyVector(plane.normal);
                float radius = Mathf.Abs(axis.x) * mesh.extents.x + Mathf.Abs(axis.y) * mesh.extents.y +
                    Mathf.Abs(axis.z) * mesh.extents.z;

                if (plane.GetDistanceToPoint(center) < -radius)
                {
                    visible = false;
                    break;
                }
            }

            if (visible)
            {
                return true;
            }
        }

        return false;
    }

    private void Restore(CTitleVillageData data)
    {
        GameObject root = new("Saved village");
        root.SetActive(false);
        root.transform.SetParent(transform, false);
        MaterialPropertyBlock tint = new();
        Plane[] foreground = ForegroundPlanes();

        foreach (CTitleVillageData.SBuilding lot in data.Buildings)
        {
            SOBuildingProgression source = Array.Find(_models, model => model != null && (int)model.Facility == lot.Kind);

            if (source == null || lot.Level < 1 || lot.Level > 5)
            {
                continue;
            }

            GameObject prefab = lot.Level == 1 ? source.Level1 : source.Step(lot.Level)?.Model;

            if (prefab == null)
            {
                continue;
            }

            GameObject view = Place(prefab, root.transform, lot.Position, lot.Rotation, prefab.transform.localScale * data.Scale);
#if UNITY_EDITOR
            if (_film)
            {
                RegisterPlot(view, lot);
            }
#endif

            if (BlocksTitle(view, foreground))
            {
                view.SetActive(false);
                continue;
            }

            foreach (LODGroup group in view.GetComponentsInChildren<LODGroup>(true))
            {
                group.size *= data.Lod;
            }

            if (lot.Roof.a > 0)
            {
                tint.SetColor("_Color", lot.Roof);

                foreach (MeshRenderer renderer in view.GetComponentsInChildren<MeshRenderer>(true))
                {
                    Material[] slots = renderer.sharedMaterials;

                    for (int i = 0; i < slots.Length; i++)
                    {
                        if (slots[i] != null && CVillageConstruction.IsRoofMaterial(slots[i].name))
                        {
                            renderer.SetPropertyBlock(tint, i);
                        }
                    }
                }
            }
        }

        GameObject library = Resources.Load<GameObject>("VillageDecor");
        Dictionary<string, GameObject> props = new();

        foreach (CTitleVillageData.SProp item in data.Props)
        {
            if (string.IsNullOrEmpty(item.Id) || item.Id.Contains("/") || item.Id.Contains("\\"))
            {
                continue;
            }

            if (!props.TryGetValue(item.Id, out GameObject prefab))
            {
                Transform part = library != null ? library.transform.Find(item.Id) : null;
                prefab = part != null ? part.gameObject : Resources.Load<GameObject>(
                    item.Id == "StreetLamp" ? item.Id : "CourtProps/" + item.Id);
                props.Add(item.Id, prefab);
            }

            if (prefab != null)
            {
                Place(prefab, root.transform, item.Position, item.Rotation, item.Scale);
            }
        }

        root.SetActive(true);

        if (!string.IsNullOrEmpty(data.Mask))
        {
            _mask = new Texture2D(2, 2, TextureFormat.RGBA32, false, true)
            {
                name = "Title village paths", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };

            if (!_mask.LoadImage(Convert.FromBase64String(data.Mask), true))
            {
                Destroy(_mask);
                _mask = null;
            }
        }

        CVillageConstruction.ShowTitleGround(data, _mask);
    }

    private static GameObject Place(GameObject prefab, Transform parent, Vector3 position, Quaternion rotation, Vector3 scale)
    {
        GameObject view = Instantiate(prefab, position, rotation, parent);
        view.transform.localScale = scale;

        // Parent stays inactive until all footprint and gameplay components are disabled.
        foreach (Collider collider in view.GetComponentsInChildren<Collider>(true))
        {
            collider.enabled = false;

            if (collider.name == "PlacementFootprint")
            {
                collider.gameObject.SetActive(false);
            }
        }

        foreach (MonoBehaviour behaviour in view.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (behaviour != null)
            {
                behaviour.enabled = false;
            }
        }

        return view;
    }

    private void OnDestroy()
    {
        CVillageConstruction.ShowTitleGround(null, null);

        if (_mask != null)
        {
            Destroy(_mask);
        }
    }
}
