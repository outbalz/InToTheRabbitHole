using UnityEngine;

public class CUnitSpawner : MonoBehaviour
{
    [SerializeField] private CUnitFactory _factory;
    [SerializeField] private SOUnitDefinition _definition;
    [SerializeField] private Transform _spawnPoint;
    [SerializeField] private CUnitManager _leader;
    [SerializeField] private bool _spawnOnStart;

    private void Start()
    {

        if (_spawnOnStart)
        {
            Spawn();
        }

    }

    public CUnitManager Spawn() => Spawn(_leader);

    public CUnitManager Spawn(CUnitManager leader)
    {

        if (_factory == null || _definition == null)
        {
            Debug.LogWarning("Assign a unit factory and unit definition to the spawner.", this);
            return null;
        }

        Transform point = _spawnPoint != null ? _spawnPoint : transform;
        return _factory.Spawn(_definition, point.position, point.rotation, leader);
    }

    public bool Despawn(CUnitManager unit) => _factory != null && _factory.Despawn(unit);

    [ContextMenu("Spawn Unit")]
    private void SpawnFromInspector()
    {

        if (Application.isPlaying)
        {
            Spawn();
        }

    }
}
