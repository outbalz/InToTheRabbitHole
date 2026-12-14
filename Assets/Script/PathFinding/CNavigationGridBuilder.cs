using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class CNavigationGridBuilder
{
    public static CGrid<bool> Build(Scene scene, Vector3 fallbackOrigin, int width, int height, float size,
        bool drawDebug, LayerMask obstacleLayers, Collider[] explicitGround, out List<CNavigationGroundSurface> surfaces)
    {
        Physics.SyncTransforms();
        Collider[] colliders = UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsSortMode.None);
        surfaces = FindGround(scene, size, obstacleLayers, explicitGround, colliders);
        Vector3 origin = fallbackOrigin;
        float[,] heights = null;

        if (surfaces.Count > 0)
        {
            Bounds bounds = surfaces[0].Bounds;

            for (int i = 1; i < surfaces.Count; i++)
            {
                bounds.Encapsulate(surfaces[i].Bounds);
            }

            width = Mathf.Max(1, Mathf.CeilToInt(bounds.size.x / size));
            height = Mathf.Max(1, Mathf.CeilToInt(bounds.size.z / size));
            origin = new Vector3(bounds.min.x + size * 0.5f, bounds.min.y, bounds.min.z + size * 0.5f);
            heights = new float[width, height];
        }

        CGrid<bool> grid = new CGrid<bool>(width, height, size, origin, drawDebug, heights);

        for (int z = 0; z < height; z++)
        {
            float worldZ = origin.z + z * size;

            for (int x = 0; x < width; x++)
            {
                bool walkable = surfaces.Count == 0;
                float surfaceHeight = origin.y;

                foreach (CNavigationGroundSurface surface in surfaces)
                {

                    if (surface.TryGetHeight(origin.x + x * size, worldZ, out float sample) &&
                        (!walkable || sample > surfaceHeight))
                    {
                        walkable = true;
                        surfaceHeight = sample;
                    }

                }

                if (heights != null)
                {
                    heights[x, z] = walkable ? surfaceHeight : float.NaN;
                }

                grid[x, z] = walkable;
            }

        }

        ApplyStaticObstacles(grid, scene, obstacleLayers, colliders, surfaces);
        return grid;
    }

    private static List<CNavigationGroundSurface> FindGround(Scene scene, float size, LayerMask obstacleLayers,
        Collider[] explicitGround, Collider[] colliders)
    {
        List<CNavigationGroundSurface> surfaces = new List<CNavigationGroundSurface>();

        foreach (Terrain terrain in Terrain.activeTerrains)
        {

            if (terrain.gameObject.scene == scene && terrain.terrainData != null)
            {
                surfaces.Add(new CNavigationGroundSurface(terrain));
            }

        }

        if (explicitGround != null && explicitGround.Length > 0)
        {

            foreach (Collider ground in explicitGround)
            {

                if (ground != null && ground.enabled && ground.gameObject.activeInHierarchy && ground is not TerrainCollider)
                {
                    surfaces.Add(new CNavigationGroundSurface(ground));
                }

            }

        }

        else if (surfaces.Count == 0)
        {

            foreach (Collider ground in colliders)
            {

                if (IsAutomaticGround(ground, scene, size, obstacleLayers))
                {
                    surfaces.Add(new CNavigationGroundSurface(ground));
                }

            }

        }

        return surfaces;
    }

    private static bool IsAutomaticGround(Collider ground, Scene scene, float cellSize, LayerMask obstacleLayers)
    {

        if (!ground.enabled || ground.isTrigger || ground.gameObject.scene != scene || ground is TerrainCollider ||
            InLayers(ground, obstacleLayers) || ground.GetComponentInParent<CBuildingGridFootprint>() != null)
        {
            return false;
        }

        string name = ground.name;
        Vector3 size = ground.bounds.size;
        return Mathf.Min(size.x, size.z) >= cellSize * 2f &&
            (name.Equals("Plane", StringComparison.OrdinalIgnoreCase) ||
             name.Contains("ground", StringComparison.OrdinalIgnoreCase) ||
             name.StartsWith("floor", StringComparison.OrdinalIgnoreCase) ||
             (ground is MeshCollider && size.y < 0.01f));
    }

    private static bool InLayers(Collider collider, LayerMask layers) => (layers.value & (1 << collider.gameObject.layer)) != 0;

    private static void ApplyStaticObstacles(CGrid<bool> grid, Scene scene, LayerMask layers,
        Collider[] colliders, List<CNavigationGroundSurface> surfaces)
    {
        Vector3 half = Vector3.one * (grid.CellSize * 0.5f);
        HashSet<Collider> blockers = new HashSet<Collider>();

        foreach (Collider obstacle in colliders)
        {

            if (obstacle.enabled && !obstacle.isTrigger && InLayers(obstacle, layers) && obstacle is not TerrainCollider &&
                obstacle.gameObject.scene == scene && obstacle.GetComponentInParent<CBuildingGridFootprint>() == null &&
                !surfaces.Exists(surface => surface.UsesCollider(obstacle)))
            {
                blockers.Add(obstacle);
            }

        }

        Collider[] hits = new Collider[colliders.Length];

        foreach (Collider obstacle in blockers)
        {
            Bounds bounds = obstacle.bounds;
            grid.GetXY(bounds.min - half, out int minX, out int minZ);
            grid.GetXY(bounds.max + half, out int maxX, out int maxZ);
            int lastX = Mathf.Min(grid.Width - 1, maxX);
            int lastZ = Mathf.Min(grid.Height - 1, maxZ);

            for (int z = Mathf.Max(0, minZ); z <= lastZ; z++)
            {

                for (int x = Mathf.Max(0, minX); x <= lastX; x++)
                {

                    if (!grid[x, z])
                    {
                        continue;
                    }

                    int count = Physics.OverlapBoxNonAlloc(grid.GetWorldPosition(x, z), half, hits, Quaternion.identity,
                        layers, QueryTriggerInteraction.Ignore);

                    for (int i = 0; i < count; i++)
                    {

                        if (blockers.Contains(hits[i]))
                        {
                            grid[x, z] = false;
                            break;
                        }

                    }

                }

            }

        }

    }
}
