using UnityEngine;

internal sealed class CNavigationGroundSurface
{
    private readonly TerrainData _terrain;
    private readonly Collider _collider;
    private readonly Vector3 _terrainOrigin;
    private readonly bool[,] _holes;
    private readonly bool _flatTerrain;
    private readonly float _flatHeight;

    public Bounds Bounds { get; }

    public CNavigationGroundSurface(Terrain terrain)
    {
        _terrain = terrain.terrainData;
        _terrainOrigin = terrain.transform.position;
        Bounds = new Bounds(_terrainOrigin + _terrain.size * 0.5f, _terrain.size);
        _collider = terrain.GetComponent<TerrainCollider>();
        _flatTerrain = HasCollider && _collider.bounds.size.y < 0.0001f && _collider.bounds.size.x > 0f;
        _flatHeight = _terrainOrigin.y + _terrain.GetHeight(0, 0);
        _holes = _terrain.GetHoles(0, 0, _terrain.holesResolution, _terrain.holesResolution);
    }

    public CNavigationGroundSurface(Collider collider)
    {
        _collider = collider;
        Bounds = collider.bounds;
    }

    public bool HasCollider => _collider != null && _collider.enabled && _collider.gameObject.activeInHierarchy;
    public bool Raycast(Ray ray, float maxDistance, out RaycastHit hit) => _collider.Raycast(ray, out hit, maxDistance);
    public bool UsesCollider(Collider collider) => _collider == collider;

    public bool TryGetHeight(float x, float z, out float height)
    {
        height = 0f;

        if (x < Bounds.min.x || x > Bounds.max.x || z < Bounds.min.z || z > Bounds.max.z)
        {
            return false;
        }

        if (_terrain != null)
        {
            float u = (x - _terrainOrigin.x) / Bounds.size.x;
            float v = (z - _terrainOrigin.z) / Bounds.size.z;
            int last = _holes.GetLength(0) - 1;

            if (!_holes[Mathf.Min((int)(v * (last + 1)), last), Mathf.Min((int)(u * (last + 1)), last)])
            {
                return false;
            }

            height = _flatTerrain ? _flatHeight : _terrainOrigin.y + _terrain.GetInterpolatedHeight(u, v);
            return true;
        }

        Ray ray = new Ray(new Vector3(x, Bounds.max.y + 0.1f, z), Vector3.down);

        if (_collider.Raycast(ray, out RaycastHit hit, Bounds.size.y + 0.2f))
        {
            height = hit.point.y;
            return true;
        }

        return false;
    }
}
