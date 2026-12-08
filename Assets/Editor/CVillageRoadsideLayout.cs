using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

internal static class CVillageRoadsideLayout
{
    private const float ApproachSetback = 1.9f;
    private const float VillageRoadSetback = 1.5f;
    private const float RadialRoadAllowance = 0.28f;
    private const float PositionTolerance = 0.001f;
    private const float QuadrantAngle = 90f;

    private static readonly float[] RowRadii = { 10.7f, 14.75f, 18.55f };

    // The template lists buildings by growth order. Each index below is a permanent lot from left to right.
    private static readonly int[][] LotByGrowthOrder =
    {
        new[] { 2, 4, 0, 3, 1 },
        new[] { 2, 0, 5, 1, 4, 3 },
        new[] { 3, 1, 5, 2, 4, 0, 6 }
    };

    internal enum EArcLayout
    {
        CentralRoadAligned,
        RoadOffsetArc,
        PlazaRadial
    }

    public static int Apply(Transform village)
    {
        return ApplyVariant(village, EArcLayout.PlazaRadial);
    }

    internal static int ApplyVariant(Transform village, EArcLayout layout)
    {
        float setback = village.gameObject.scene.path.StartsWith("Assets/Scenes/OuterMapShowcase/", StringComparison.Ordinal)
            ? ApproachSetback : VillageRoadSetback;
        int changed = 0;

        foreach (Transform district in village)
        {
            List<Transform>[] rows = { new List<Transform>(), new List<Transform>(), new List<Transform>() };

            foreach (Transform building in district)
            {
                Vector3 position = village.InverseTransformPoint(building.position);
                float radius = new Vector2(position.x, position.z).magnitude;
                int row = radius < (RowRadii[0] + RowRadii[1]) * 0.5f ? 0
                    : radius < (RowRadii[1] + RowRadii[2]) * 0.5f ? 1 : 2;
                rows[row].Add(building);
            }

            for (int i = 0; i < rows.Length; i++)
            {
                SBuildingLot[] lots = CreateLots(district.GetSiblingIndex(), i, setback, layout);
                changed += PlaceRow(village, rows[i], lots, LotByGrowthOrder[i]);
            }
        }

        return changed;
    }

    private static int PlaceRow(Transform village, List<Transform> buildings, SBuildingLot[] lots, int[] growthOrder)
    {
        int changed = 0;

        for (int i = 0; i < buildings.Count; i++)
        {
            Transform building = buildings[i];
            SBuildingLot lot = lots[growthOrder[i]];
            Bounds foundation = MeasureFoundation(building);
            Vector3 currentPosition = village.InverseTransformPoint(building.position);
            Matrix4x4 toVillage = village.worldToLocalMatrix * building.localToWorldMatrix;
            Vector3 centerOffset = new Vector3(
                foundation.center.x * toVillage.MultiplyVector(Vector3.right).magnitude,
                0f,
                foundation.center.z * toVillage.MultiplyVector(Vector3.forward).magnitude);
            Quaternion localRotation = Quaternion.Euler(0f, lot.Yaw, 0f);
            Vector3 localCenter = new Vector3(lot.Center.x, currentPosition.y, lot.Center.y);
            Vector3 position = village.TransformPoint(localCenter - localRotation * centerOffset);
            Quaternion rotation = village.rotation * localRotation;

            if (Vector3.SqrMagnitude(building.position - position) <= PositionTolerance * PositionTolerance
                && Quaternion.Angle(building.rotation, rotation) <= 0.01f)
            {
                continue;
            }

            building.SetPositionAndRotation(position, rotation);
            PrefabUtility.RecordPrefabInstancePropertyModifications(building);
            changed++;
        }

        return changed;
    }

    internal static SBuildingLot[] CreateLots(int district, int row, float setback, EArcLayout layout)
    {
        SBuildingLot[] lots = new SBuildingLot[LotByGrowthOrder[row].Length];
        float start = district * QuadrantAngle;
        float radius = RowRadii[row];
        Vector2 center = Vector2.zero;

        if (layout == EArcLayout.RoadOffsetArc)
        {
            // The inset street edges meet on the quadrant bisector. Keep the midpoint of the row on its original ring.
            float offset = setback * Mathf.Sqrt(2f);
            center = Direction(start + QuadrantAngle * 0.5f) * offset;
            radius -= offset;
        }

        float reserve = layout == EArcLayout.PlazaRadial ? setback + RadialRoadAllowance : setback;
        float roadAngle = layout == EArcLayout.RoadOffsetArc ? 0f : Mathf.Asin(reserve / radius) * Mathf.Rad2Deg;
        float step = (QuadrantAngle - 2f * roadAngle) / lots.Length;

        for (int i = 0; i < lots.Length; i++)
        {
            float heading = start + roadAngle + (i + 0.5f) * step;
            Vector2 position = center + Direction(heading) * radius;
            float yaw = heading;

            if (layout != EArcLayout.PlazaRadial && (i == 0 || i == lots.Length - 1))
            {
                yaw = i == 0 ? start : start + QuadrantAngle;
            }

            lots[i] = new SBuildingLot(position, yaw);
        }

        return lots;
    }

    private static Vector2 Direction(float heading)
    {
        float radians = heading * Mathf.Deg2Rad;
        return new Vector2(Mathf.Sin(radians), Mathf.Cos(radians));
    }

    internal static Bounds MeasureFootprint(Transform village, Transform building)
    {
        return ProjectFoundation(village.worldToLocalMatrix * building.localToWorldMatrix, MeasureFoundation(building));
    }

    private static Bounds MeasureFoundation(Transform building)
    {
        // The decorated prefab wraps a nested Building prefab and a separate Decorations branch.
        foreach (Transform part in building)
        {
            GameObject source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(part.gameObject);

            if (!source || !AssetDatabase.GetAssetPath(source).StartsWith("Assets/Prefab/Building/", StringComparison.Ordinal))
            {
                continue;
            }

            bool steppedFoundation = source.name.StartsWith("house_", StringComparison.Ordinal)
                || source.name.StartsWith("Clinic_", StringComparison.Ordinal);
            string foundationPiece = steppedFoundation ? "building-steps-narrow-windows" : "floor";
            Bounds? footprint = null;

            foreach (MeshFilter mesh in source.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mesh.sharedMesh || (mesh.name != foundationPiece
                    && !mesh.name.StartsWith(foundationPiece + " (", StringComparison.Ordinal)))
                {
                    continue;
                }

                Matrix4x4 meshToSource = source.transform.worldToLocalMatrix * mesh.transform.localToWorldMatrix;
                Bounds groundPart = ProjectBounds(meshToSource, mesh.sharedMesh.bounds);

                if (Mathf.Abs(groundPart.min.y) > 0.02f)
                {
                    continue;
                }

                Bounds plane = ProjectFoundation(building.worldToLocalMatrix * part.localToWorldMatrix, groundPart);

                if (footprint.HasValue)
                {
                    plane.Encapsulate(footprint.Value);
                }

                footprint = plane;
            }

            if (footprint.HasValue)
            {
                return footprint.Value;
            }
        }

        throw new InvalidOperationException("Missing ground foundation in " + building.name);
    }

    private static Bounds ProjectFoundation(Matrix4x4 transform, Bounds foundation)
    {
        Vector3 min = foundation.min;
        Vector3 max = foundation.max;
        Bounds result = new Bounds(transform.MultiplyPoint3x4(new Vector3(min.x, 0f, min.z)), Vector3.zero);
        result.Encapsulate(transform.MultiplyPoint3x4(new Vector3(min.x, 0f, max.z)));
        result.Encapsulate(transform.MultiplyPoint3x4(new Vector3(max.x, 0f, min.z)));
        result.Encapsulate(transform.MultiplyPoint3x4(new Vector3(max.x, 0f, max.z)));
        return result;
    }

    private static Bounds ProjectBounds(Matrix4x4 transform, Bounds bounds)
    {
        Bounds projected = new Bounds(transform.MultiplyPoint3x4(bounds.center), Vector3.zero);

        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 point = new Vector3(
                (corner & 1) == 0 ? bounds.min.x : bounds.max.x,
                (corner & 2) == 0 ? bounds.min.y : bounds.max.y,
                (corner & 4) == 0 ? bounds.min.z : bounds.max.z);
            projected.Encapsulate(transform.MultiplyPoint3x4(point));
        }

        return projected;
    }

    internal readonly struct SBuildingLot
    {
        public readonly Vector2 Center;
        public readonly float Yaw;

        public SBuildingLot(Vector2 center, float yaw)
        {
            Center = center;
            Yaw = yaw;
        }
    }
}
