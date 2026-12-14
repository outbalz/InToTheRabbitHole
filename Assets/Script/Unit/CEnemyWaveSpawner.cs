using UnityEngine;

[DisallowMultipleComponent]
public sealed class CEnemyWaveSpawner : MonoBehaviour
{
    [SerializeField] private CUnitFactory _factory;
    [SerializeField] private SOUnitDefinition _enemy;
    [SerializeField] private Transform[] _entries;
    [SerializeField, Min(0f)] private float _initialDelay = 20f;
    [SerializeField, Min(0.1f)] private float _waveInterval = 15f;
    [SerializeField, Min(1)] private int _enemiesPerEntry = 1;

    private double _nextWaveAt;

    private void OnEnable()
    {
        _nextWaveAt = Time.timeAsDouble + _initialDelay;
    }

    private void Update()
    {
        double now = Time.timeAsDouble;

        if (now < _nextWaveAt || _factory == null || _enemy == null || _enemy.Role != EUnitNavigationRole.Enemy || _entries == null)
        {
            return;
        }

        _nextWaveAt = now + Mathf.Max(0.1f, _waveInterval);

        foreach (Transform entry in _entries)
        {

            if (entry == null || !entry.gameObject.activeInHierarchy)
            {
                continue;
            }

            for (int i = 0; i < _enemiesPerEntry; i++)
            {

                if (_factory.Spawn(_enemy, entry.position, entry.rotation) == null)
                {
                    break;
                }

            }

        }

    }
}
