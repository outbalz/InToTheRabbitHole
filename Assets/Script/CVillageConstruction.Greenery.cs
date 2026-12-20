using System.Collections.Generic;
using UnityEngine;

public sealed partial class CVillageConstruction
{
    [Header("길가와 빈터 식생")]
    [SerializeField, InspectorName("풀과 들꽃 자동 배치")] private bool _showGreenery = true;
    [SerializeField, Range(0f, 2f), InspectorName("생활공간 식생 밀도")] private float _courtGrowth = 1f;
    [SerializeField, Range(0f, 2f), InspectorName("길가 식생 밀도")] private float _roadGrowth = 1f;
    [SerializeField, Range(0f, 1f), InspectorName("꽃 무리 비율")] private float _bloomChance = .31f;

    private readonly CVergeBatch _grassBatch = new("Grass");
    private readonly CVergeBatch _flowerBatch = new("Wildflower");

    // Combine the small plants when the village changes, without per-blade GameObjects.
    private sealed class CVergeBatch
    {
        private readonly string _id;
        private readonly List<CombineInstance> _parts = new();
        private Mesh _source;
        private Mesh _mesh;
        private MeshRenderer _renderer;

        internal CVergeBatch(string id)
        {
            _id = id;
        }

        internal void Add(Transform root, Vector3 position, float yaw, Vector3 scale)
        {
            if (_mesh == null)
            {
                GameObject asset = Resources.Load<GameObject>("CourtProps/" + _id);
                _source = asset.GetComponent<MeshFilter>().sharedMesh;
                GameObject obj = new("Verge · " + _id);
                obj.transform.SetParent(root, false);
                _mesh = new Mesh { name = obj.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                obj.AddComponent<MeshFilter>().sharedMesh = _mesh;
                _renderer = obj.AddComponent<MeshRenderer>();
                _renderer.sharedMaterial = asset.GetComponent<MeshRenderer>().sharedMaterial;
                _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            _parts.Add(new CombineInstance
            {
                mesh = _source,
                transform = root.worldToLocalMatrix * Matrix4x4.TRS(position, Quaternion.Euler(0, yaw, 0), scale)
            });
        }

        internal void Commit()
        {
            if (_mesh != null)
            {
                _renderer.enabled = _parts.Count > 0;
                _mesh.Clear();

                if (_parts.Count > 0)
                {
                    _mesh.CombineMeshes(_parts.ToArray());
                }
            }

            _parts.Clear();
        }

        internal void Release()
        {
            if (_mesh != null)
            {
                Destroy(_mesh);
                _mesh = null;
            }

            _parts.Clear();
        }
    }

    private sealed partial class CVillageGround
    {
        private readonly HashSet<int> _sprouts = new();

        private void RefreshGreenery(CVillageConstruction village, bool enabled)
        {
            _sprouts.Clear();

            if (enabled)
            {
                foreach (CCommonSite site in village._commons)
                {
                    foreach (int cell in site.Cells)
                    {
                        int roll = LotHash(cell, 352);

                        if (roll % 1000 >= village._courtGrowth * 155f)
                        {
                            continue;
                        }

                        for (int i = 0; i < 4; i++)
                        {
                            if (!site.Interior.Contains(Neighbour(cell, i)))
                            {
                                Sow(village, Position(cell), roll);
                                break;
                            }
                        }
                    }

                    if (village._courtGrowth > 0)
                    {
                        foreach ((string id, Transform item) in site.Parts)
                        {
                            if (id is not ("Bush" or "Hedge" or "Fence" or "Rock"))
                            {
                                continue;
                            }

                            Vector3 p = item.position;
                            _grid.GetXY(p, out int x, out int y);
                            int roll = LotHash(x + y * _width, 389);

                            if (roll % 100 < village._courtGrowth * 78f)
                            {
                                Vector2 center = new(p.x, p.z);
                                Sow(village, center + (Position(site.Center) - center).normalized * .59f, roll);
                            }
                        }
                    }

                    if (site.Access.Count > 0)
                    {
                        SeedShoulders(village, site.Access, _radius * village._spurWidth);
                    }
                }

                if (_radius > 0 && village._roadGrowth > 0)
                {
                    foreach (int[] lane in _lanes.Values)
                    {
                        SeedShoulders(village, lane, _radius);
                    }
                }
            }

            village._grassBatch.Commit();
            village._flowerBatch.Commit();
        }

        private void SeedShoulders(CVillageConstruction village, IReadOnlyList<int> lane, float radius)
        {
            for (int i = 1; i < lane.Count - 1; i++)
            {
                int cell = lane[i];
                int roll = LotHash(cell, 167);

                float growth = village._growDistricts ? Development(cell) : 0f;

                if (roll % 1000 >= village._roadGrowth * (230f + growth * 160f))
                {
                    continue;
                }

                Vector2 p = Position(cell);
                Vector2 tangent = (Position(lane[i + 1]) - Position(lane[i - 1])).normalized;
                Vector2 side = new(-tangent.y, tangent.x);
                float distance = radius + _roadGain * growth + .53f + roll / 1000 % 53 * .01f;
                Sow(village, p + side * ((roll & 1) == 0 ? distance : -distance), roll, growth);
            }
        }

        private void Sow(CVillageConstruction village, Vector2 center, int seed, float growth = 0f)
        {
            bool flowers = LotHash(seed, 290) % 1000 < village._bloomChance * (1000f + growth * 650f);
            int count = 4 + seed % 6;

            for (int i = 0; i < count; i++)
            {
                int roll = LotHash(seed, i);
                float angle = roll % 360 * Mathf.Deg2Rad;
                float spread = .28f * Mathf.Sqrt(i);
                Vector2 p = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * spread;
                Vector3 point = new(p.x, 0, p.y);
                _grid.GetXY(point, out int x, out int y);
                int cell = y * _width + x;

                float rim = ShrineRim + .7f;

                if (!Walkable(x, y) || _pixels[cell].g > 30 || _pixels[cell].r > 175 ||
                    (p - _shrine).sqrMagnitude < rim * rim || !ClearOfGates(p) || !_sprouts.Add(cell))
                {
                    continue;
                }

                bool flower = flowers && i % 3 == 1;
                float size = (.62f + roll / 360 % 47 * .01f) * (1f - .36f * i / count);
                point.y = _grid.GetSurfaceHeight(point) - .025f;
                Vector3 scale = flower ? new Vector3(1.26f, .85f, 1.26f) : new Vector3(1f, .68f, 1f);
                CVergeBatch batch = flower ? village._flowerBatch : village._grassBatch;
                batch.Add(village._decorRoot, point, roll % 360, scale * size);
            }
        }
    }
}
