using System.Collections.Generic;
using UnityEngine;

public sealed partial class CVillageConstruction
{
    private sealed partial class CVillageGround
    {
        private readonly Dictionary<string, (Transform source, Vector3 half)> _pieces = new();
        private readonly List<int> _rim = new();
        private readonly List<int> _inner = new();

        private bool Furnish(CVillageConstruction village, CCommonSite site)
        {
            Vector2 origin = Position(site.Center);
            Vector3 center = new(origin.x, 0, origin.y);
            center.y = _grid.GetSurfaceHeight(center);
            Vector2 forward = site.Access.Count > 0
                ? (origin - Position(site.Access[Mathf.Max(0, site.Access.Count - 5)])).normalized
                : (origin - _shrine).normalized;
            float yaw = Mathf.Atan2(forward.x, forward.y) * Mathf.Rad2Deg;
            site.Used = 0;
            _rim.Clear();
            _inner.Clear();

            foreach (int cell in site.Cells)
            {
                bool edge = false;

                for (int i = 0; i < 4; i++)
                {
                    edge |= !site.Interior.Contains(Neighbour(cell, i));
                }

                (edge ? _rim : _inner).Add(cell);
            }

            if (site.View == null)
            {
                site.View = new GameObject("Court · " + site.Kind).transform;
                site.View.SetParent(village._decorRoot, true);
                site.View.position = center;
            }

            string main = site.Kind switch
            {
                ECommon.Well => "Well",
                ECommon.Laundry => "Laundry",
                ECommon.Park => "Bench",
                ECommon.Patch => "Bed",
                ECommon.Storage => "Crate",
                ECommon.Line => "Basket",
                ECommon.Dining => "Dining",
                ECommon.Workshop => "Smith",
                ECommon.Supply => "Supply",
                ECommon.Herbs => "Bed",
                ECommon.Market => "Market",
                _ => "Rock"
            };
            int primary = -1;
            float scale = site.Kind switch
            {
                ECommon.Storage => .8f,
                ECommon.Line => .46f,
                ECommon.Market => .9f,
                _ => 1f
            };

            foreach (int cell in _inner)
            {
                if (TryPiece(village, site, main, cell, yaw, scale))
                {
                    primary = cell;
                    break;
                }

                if (TryPiece(village, site, main, cell, yaw + 90, scale))
                {
                    primary = cell;
                    yaw += 90;
                    break;
                }
            }

            if (primary < 0)
            {
                if (!village._commons.Contains(site))
                {
                    site.View.gameObject.SetActive(false);
                    Destroy(site.View.gameObject);
                }

                return false;
            }

            site.View.name = "Court · " + site.Kind;

            foreach (int cell in site.Access)
            {
                _entrances.Add(cell);

                for (int i = 0; i < 4; i++)
                {
                    _entrances.Add(Neighbour(cell, i));
                }
            }

            int budget = Mathf.Clamp(Mathf.RoundToInt(site.Cells.Count * _step * _step * .20f * village._lotDensity), 3, 8);
            int seed = LotHash(site.Center, 42);

            if (site.Kind is ECommon.Patch or ECommon.Herbs)
            {
                PlantRow(village, site, primary, yaw);

                foreach (int cell in _inner)
                {
                    if (site.Used >= budget + 3)
                    {
                        break;
                    }

                    if (TryPiece(village, site, "Bed", cell, yaw, 1f))
                    {
                        PlantRow(village, site, cell, yaw);
                    }
                }
            }

            DressNewSpace(village, site, primary, yaw);

            // Cluster supplies by the main fixture and greenery along one side.
            string[] choices = CourtContents[(int)site.Kind];
            int placed = 0;
            int groups = budget >= 6 ? 2 : 1;

            for (int group = 0; group < groups; group++)
            {
                int anchor = group == 0 ? primary : _inner[_inner.Count - 1 - seed % Mathf.Max(1, _inner.Count / 3)];
                Vector2 p = Position(anchor);
                float angle = yaw + ((seed & 1) == 0 ? 84 : -84);
                Quaternion turn = Quaternion.Euler(0, angle, 0);
                Vector3 axis = turn * Vector3.forward;
                float gap = group != 0 ? 0f : site.Kind is ECommon.Well or ECommon.Park or ECommon.Laundry
                    or ECommon.Dining or ECommon.Supply or ECommon.Market ? 1.32f : .86f;
                Vector2 focus = p + new Vector2(axis.x, axis.z) * gap;
                int quota = budget * (group + 1) / groups;

                for (int i = 0; i < 24 && placed < quota; i++)
                {
                    int roll = LotHash(seed, i + 37 * group);
                    float spin = i * 2.4f + angle * Mathf.Deg2Rad;
                    Vector2 target = focus + new Vector2(Mathf.Cos(spin), Mathf.Sin(spin)) * (.24f * Mathf.Sqrt(i));
                    string id = choices[placed % choices.Length];
                    float size = id switch
                    {
                        "Herb" or "Wildflower" => .78f + roll % 25 * .01f,
                        "Cap" => .64f + roll % 43 * .01f,
                        "Crate" => .71f,
                        "Rock" or "Bush" => .56f + roll % 26 * .01f,
                        "Tuft" => .53f,
                        _ => .34f + roll % 14 * .01f
                    };
                    float facing = yaw + roll % 27 - 13;

                    if (TryAt(village, site, id, target, facing, size))
                    {
                        placed++;

                        if (id == "Crate" && (roll & 1) == 0)
                        {
                            Transform crate = site.Parts[site.Used - 1].item;
                            Put(site, id, Piece(village, id).source, crate.position + Vector3.up * (size * .41f),
                                Quaternion.Euler(0, facing + 6, 0), size * .77f);
                        }
                    }
                }
            }

            if (village._lotBorders)
            {
                DressEdge(village, site, forward, budget);
            }

            while (site.Parts.Count > site.Used)
            {
                int last = site.Parts.Count - 1;
                Transform unused = site.Parts[last].item;
                unused.gameObject.SetActive(false);
                Destroy(unused.gameObject);
                site.Parts.RemoveAt(last);
            }

            return true;
        }

        private static readonly string[][] CourtContents =
        {
            new[] { "Pail", "Pot", "Tuft", "Basket", "Flower" },
            new[] { "Cloth", "Basket", "Pail", "Stool", "Tuft" },
            new[] { "Bush", "Flower", "Cap", "Tuft", "Rock" },
            new[] { "Crate", "Sack", "Logs", "Crate", "Boards" },
            new[] { "Can", "Basket", "Carrots", "Tuft" },
            new[] { "Cap", "Rock", "Tuft", "Cap", "Flower" },
            new[] { "Cloth", "Basket", "Pail", "Tuft" },
            new[] { "Pot", "Stool", "Carrots", "Basket" },
            new[] { "Iron", "Parts", "Boards", "Grinder" },
            new[] { "Ammo", "Roll", "Crate", "Rope" },
            new[] { "Wildflower", "Pot", "Herb", "Can" },
            new[] { "Lettuce", "Carrots", "Crate", "Sack" }
        };

        private void DressEdge(CVillageConstruction village, CCommonSite site, Vector2 back, int budget)
        {
            int strips = budget >= 6 ? 2 : 1;
            int seed = LotHash(site.Center, 62);
            int used = 0;
            Vector2 first = default;

            for (int i = 0; i < _rim.Count && used < strips; i++)
            {
                int cell = _rim[(seed % _rim.Count + i) % _rim.Count];
                Vector2 edge = Position(cell);
                Vector2 delta = edge - Position(site.Center);

                if (Vector2.Dot(delta.normalized, back) < -.18f || _entrances.Contains(cell) ||
                    used > 0 && (first - edge).sqrMagnitude < 7f)
                {
                    continue;
                }

                Vector2 normal = default;

                for (int j = 0; j < 8; j++)
                {
                    int next = Neighbour(cell, j);

                    if (!site.Interior.Contains(next))
                    {
                        normal += Position(next) - edge;
                    }
                }

                normal.Normalize();
                Vector2 tangent = new(-normal.y, normal.x);
                bool timber = used == 0 && site.Kind is ECommon.Patch or ECommon.Laundry or ECommon.Storage or ECommon.Workshop or ECommon.Supply;
                int roll = LotHash(cell, 734);
                string id = timber ? "Fence" : site.Kind == ECommon.Grotto || roll % 3 != 0 ? "Bush" : "Hedge";
                float yaw = Mathf.Atan2(normal.x, normal.y) * Mathf.Rad2Deg;
                float scale = timber ? 1.15f : .67f + roll % 50 * .01f;
                Vector2 start = edge - normal * (timber ? .18f : scale * .56f);
                float facing = timber ? yaw + 90 : yaw + (id == "Bush" ? roll % 180 : roll % 23 - 11);

                if (!TryAt(village, site, id, start, facing, scale))
                {
                    continue;
                }

                first = start;
                used++;

                for (int side = -1; side <= 1; side += 2)
                {
                    int branch = LotHash(cell, side + 94);
                    float size = timber ? scale : scale * (.52f + branch % 44 * .01f);
                    float interval = timber ? 1.23f : .57f * (scale + size) + branch % 17 * .01f;
                    Vector2 next = start + tangent * (interval * side);

                    if (!timber)
                    {
                        next -= normal * (branch % 53 * .01f - .13f);
                    }

                    bool extended = TryAt(village, site, timber ? id : "Bush", next, timber ? facing : branch % 180, size);

                    if (branch % 4 != 0)
                    {
                        Vector2 tip = (extended ? next : start) + tangent * (side * (timber ? 1.04f : .48f + size * .5f));
                        TryAt(village, site, "Bush", tip - normal * (.14f + branch % 29 * .01f), branch % 360, .41f + branch % 31 * .01f);
                    }
                }
            }
        }

        private void PlantRow(CVillageConstruction village, CCommonSite site, int cell, float yaw)
        {
            Vector2 p = Position(cell);
            Quaternion rotation = Quaternion.Euler(0, yaw, 0);
            Vector3 position = new(p.x, 0, p.y);
            position.y = _grid.GetSurfaceHeight(position);

            for (int i = -1; i <= 1; i++)
            {
                string crop = site.Kind == ECommon.Herbs ? "Herb" : "Carrot";
                Put(site, crop, Piece(village, crop).source, position + rotation * Vector3.right * (.47f * i),
                    rotation * Quaternion.Euler(0, 47f * i, 0), .9f);
            }
        }

        private (Transform source, Vector3 half) Piece(CVillageConstruction village, string id)
        {
            if (!_pieces.TryGetValue(id, out (Transform source, Vector3 half) piece))
            {
                piece.source = village._decorLibrary.transform.Find(id);

                if (piece.source == null)
                {
                    piece.source = Resources.Load<GameObject>("CourtProps/" + id).transform;
                }

                Bounds bounds = new();

                foreach (MeshFilter part in piece.source.GetComponentsInChildren<MeshFilter>())
                {
                    bounds.Encapsulate(part.sharedMesh.bounds);
                }

                piece.half = bounds.extents;
                _pieces.Add(id, piece);
            }

            return piece;
        }

        private bool TryPiece(CVillageConstruction village, CCommonSite site, string id, int cell, float yaw, float scale)
        {
            return TryAt(village, site, id, Position(cell), yaw, scale);
        }

        private bool TryAt(CVillageConstruction village, CCommonSite site, string id, Vector2 p, float yaw, float scale)
        {
            Vector3 pos = new(p.x, 0, p.y);
            _grid.GetXY(pos, out int cx, out int cy);
            int cell = cy * _width + cx;

            if (_entrances.Contains(cell) || !site.Interior.Contains(cell))
            {
                return false;
            }

            (Transform source, Vector3 half) = Piece(village, id);
            half *= scale;
            Quaternion rotation = Quaternion.Euler(0, yaw, 0);
            pos.y = _grid.GetSurfaceHeight(pos);

            for (int i = 0; i < 4; i++)
            {
                Vector3 corner = pos + rotation * new Vector3((i & 1) == 0 ? -half.x : half.x, 0, (i & 2) == 0 ? -half.z : half.z);
                _grid.GetXY(corner, out int x, out int y);
                int index = y * _width + x;

                if (_entrances.Contains(index) || !site.Interior.Contains(index) && (id != "Tuft" || _claimed.Contains(index)))
                {
                    return false;
                }
            }

            if (!village.ReserveDecoration(pos, rotation, half))
            {
                return false;
            }

            Put(site, id, source, pos, rotation, scale);
            return true;
        }

        private static void Put(CCommonSite site, string id, Transform source, Vector3 position, Quaternion rotation, float scale)
        {
            int index = site.Used++;

            for (int i = index; i < site.Parts.Count; i++)
            {
                if (site.Parts[i].id == id)
                {
                    (site.Parts[index], site.Parts[i]) = (site.Parts[i], site.Parts[index]);
                    break;
                }
            }

            if (index == site.Parts.Count || site.Parts[index].id != id)
            {
                site.Parts.Insert(index, (id, Instantiate(source, site.View)));
            }

            Transform item = site.Parts[index].item;
            item.localScale = Vector3.one * scale;

            if (id is "Bush" or "Hedge")
            {
                int variation = LotHash(Mathf.RoundToInt(position.x * 100), Mathf.RoundToInt(position.z * 100));
                item.localScale = new Vector3(1, .68f + variation % 67 * .01f, .76f + variation % 25 * .01f) * scale;
            }

            item.SetPositionAndRotation(position, rotation);
        }
    }
}
