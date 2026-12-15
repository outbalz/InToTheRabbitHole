using UnityEngine;
using System.Collections.Generic;

[DisallowMultipleComponent]
public sealed class CEnemyWaveSpawner : MonoBehaviour
{
    [System.Serializable]
    public sealed class CEnemyGroup
    {
        public SOUnitDefinition Enemy;
        [Min(0), Tooltip("모든 진입로에 나누어 배치할 이 종류의 총수")] public int Count = 1;
    }

    [System.Serializable]
    public sealed class CLevelWave
    {
        [Min(1), Tooltip("이 웨이브에 동시에 사용하는 진입로 수")] public int Directions = 1;
        [Tooltip("끄면 Entries 순서대로 진입로를 사용합니다.")] public bool RandomizeEntries;
        public CEnemyGroup[] Groups;
    }

    [SerializeField] private CUnitFactory _factory;
    [SerializeField] private CCarrotShrine _shrine;
    [SerializeField, HideInInspector] private SOUnitDefinition _enemy;
    [SerializeField] private Transform[] _entries;
    [SerializeField, Min(0f)] private float _initialDelay = 20f;
    [SerializeField, Min(0.1f)] private float _waveInterval = 15f;
    [SerializeField, HideInInspector] private int _enemiesPerEntry = 1;
    [SerializeField, Tooltip("첫 항목은 신단 1레벨입니다. 설정 범위를 넘으면 마지막 구성을 반복합니다.")]
    private CLevelWave[] _levels;

    private readonly List<Transform> _available = new();
    private double _nextWaveAt;

    internal void DelayUntil(double time) => _nextWaveAt = System.Math.Max(_nextWaveAt, time);

    private void OnEnable()
    {
        _nextWaveAt = Time.timeAsDouble + _initialDelay;
    }

    private void Update()
    {
        double now = Time.timeAsDouble;

        if (now < _nextWaveAt || _factory == null || _entries == null || (_shrine != null && _shrine.Respite > 0))
        {
            return;
        }

        _nextWaveAt = now + Mathf.Max(0.1f, _waveInterval);
        SpawnWave(_shrine != null ? _shrine.Level : 1);
    }

    private void SpawnWave(int level)
    {
        _available.Clear();

        foreach (Transform entry in _entries)
        {
            if (entry != null && entry.gameObject.activeInHierarchy && !_available.Contains(entry))
            {
                _available.Add(entry);
            }
        }

        if (_available.Count == 0)
        {
            return;
        }

        // Preserve the original per-entry setup in scenes without a shrine wave table.
        if (_levels == null || _levels.Length == 0)
        {
            SpawnGroup(_enemy, _enemiesPerEntry * _available.Count, _available.Count, 0);
            return;
        }

        CLevelWave wave = _levels[Mathf.Clamp(level - 1, 0, _levels.Length - 1)];

        if (wave?.Groups == null)
        {
            return;
        }

        int directions = Mathf.Clamp(wave.Directions, 1, _available.Count);

        if (wave.RandomizeEntries)
        {
            for (int i = 0; i < directions; i++)
            {
                int other = Random.Range(i, _available.Count);
                (_available[i], _available[other]) = (_available[other], _available[i]);
            }
        }

        int spawned = 0;

        foreach (CEnemyGroup group in wave.Groups)
        {
            if (group != null)
            {
                spawned += SpawnGroup(group.Enemy, group.Count, directions, spawned);
            }
        }
    }

    private int SpawnGroup(SOUnitDefinition enemy, int count, int directions, int offset)
    {
        if (enemy == null || enemy.Role != EUnitNavigationRole.Enemy || enemy.Prefab == null)
        {
            return 0;
        }

        for (int i = 0; i < count; i++)
        {
            int index = offset + i;
            Transform entry = _available[index % directions];
            int slot = index / directions;
            int side = slot % 2 == 0 ? -1 : 1;
            Vector3 position = entry.position + entry.right * (side * ((slot + 1) / 2) * 1.5f);
            position.y = entry.position.y;

            if (_factory.Spawn(enemy, position, entry.rotation) == null)
            {
                return i;
            }
        }

        return count;
    }
}
