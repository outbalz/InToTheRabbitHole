using System.Collections.Generic;
using UnityEngine;

public sealed partial class CVillageConstruction
{
    [SerializeField, Range(3f, 9f), InspectorName("빨랫줄 최대 주택 중심 간격 (m)")]
    private float _lineHouseDistance = 5.5f;

    private sealed partial class CVillageGround
    {
        private readonly List<CRecruitmentBuilding> _lineHomes = new();

        private bool FindClothesline(CVillageConstruction village, CSettlement town, Vector2 center,
            out CRecruitmentBuilding first, out CRecruitmentBuilding second)
        {
            first = null;
            second = null;
            _lineHomes.Clear();
            float maxSpanSquared = village._lineHouseDistance * village._lineHouseDistance;
            float best = 3.6f * 3.6f;

            foreach (CRecruitmentBuilding home in village._built)
            {
                if (home == null || !home.isActiveAndEnabled || !home.IsHouse || home.Settlement != town ||
                    (home.Plot.Center - center).sqrMagnitude > 49f)
                {
                    continue;
                }

                bool busy = false;

                foreach (CCommonSite site in village._retained)
                {
                    if (site.LineA == home || site.LineB == home)
                    {
                        busy = true;
                        break;
                    }
                }

                if (busy)
                {
                    continue;
                }

                foreach (CRecruitmentBuilding other in _lineHomes)
                {
                    Vector2 a = home.Plot.Center;
                    Vector2 b = other.Plot.Center;
                    Vector2 mid = (a + b) * .5f;
                    float distance = (mid - center).sqrMagnitude;

                    if (distance >= best || (a - b).sqrMagnitude > maxSpanSquared)
                    {
                        continue;
                    }

                    _grid.GetXY(new Vector3(mid.x, 0, mid.y), out int x, out int y);

                    if (!_probe.Interior.Contains(y * _width + x))
                    {
                        continue;
                    }

                    first = home;
                    second = other;
                    best = distance;
                }

                _lineHomes.Add(home);
            }

            return first != null;
        }

        private static Vector3 Hook(CRecruitmentBuilding house, Vector2 toward)
        {
            Vector2 point = Vector2.MoveTowards(house.Plot.Center, toward, .25f);
            float floor = house.transform.position.y;
            float height = Mathf.Clamp((house.InformationAnchor.y - floor) * .78f, .85f, 1.65f);
            return new Vector3(point.x, floor + height, point.y);
        }

        private void DressNewSpace(CVillageConstruction village, CCommonSite site, int primary, float yaw)
        {
            if (site.Kind == ECommon.Line)
            {
                Vector3 a = Hook(site.LineA, site.LineB.Plot.Center);
                Vector3 b = Hook(site.LineB, site.LineA.Plot.Center);
                Vector3 span = b - a;
                Put(site, "Line", Piece(village, "Line").source, (a + b) * .5f,
                    Quaternion.FromToRotation(Vector3.right, span.normalized), 1f);
                site.Parts[site.Used - 1].item.localScale = new Vector3(span.magnitude, .76f, 1);
                return;
            }

            Vector2 center = Position(primary);

            if (site.Kind == ECommon.Dining)
            {
                for (int i = -1; i <= 1; i++)
                {
                    float angle = yaw + i * 94f;
                    Vector3 offset = Quaternion.Euler(0, angle, 0) * Vector3.forward;
                    TryAt(village, site, "Stool", center + new Vector2(offset.x, offset.z) * 1.07f, angle, .45f);
                }
            }
            else if (site.Kind is ECommon.Market or ECommon.Workshop or ECommon.Supply)
            {
                if (site.Kind == ECommon.Market)
                {
                    Transform stall = site.Parts[0].item;

                    for (int i = -1; i <= 1; i++)
                    {
                        string id = i == 0 ? "Basket" : i < 0 ? "Carrots" : "Lettuce";
                        Vector3 counter = stall.TransformPoint(new Vector3(.11f, .63f, i * .47f));
                        Put(site, id, Piece(village, id).source, counter, stall.rotation, .32f);
                    }
                }

                string extra = site.Kind switch
                {
                    ECommon.Workshop => "Grinder",
                    ECommon.Market => "Barrow",
                    _ => "Ammo"
                };
                float gap = site.Kind == ECommon.Workshop ? 1.06f : 1.58f;
                Vector3 side = Quaternion.Euler(0, yaw, 0) * Vector3.right;
                Vector2 offset = new Vector2(side.x, side.z) * gap;

                if (!TryAt(village, site, extra, center + offset, yaw + 14, .62f))
                {
                    TryAt(village, site, extra, center - offset, yaw - 14, .62f);
                }
            }
        }
    }
}
