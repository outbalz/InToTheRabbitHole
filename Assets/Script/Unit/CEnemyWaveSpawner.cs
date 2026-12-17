using UnityEngine;
using System.Collections.Generic;

[DisallowMultipleComponent]
public sealed partial class CEnemyWaveSpawner : MonoBehaviour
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
        [Tooltip("최초 도달 시 한 번만 등장합니다. 배열 순서대로 서로 다른 방면에서 공세를 시작합니다.")]
        public SOUnitDefinition[] Bosses;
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

    [SerializeField, Min(0f), Tooltip("웨이브 직전 비활성 적을 프레임당 한 마리씩 준비하는 시간(초). 0이면 생략합니다.")]
    private float _prewarmSeconds = 3f;
    [SerializeField, Min(1), Tooltip("한 프레임에 활성화할 적의 최대 수")]
    private int _batchSize = 10;
    [SerializeField, Min(0f), Tooltip("프레임별 생성 시간 예산(ms). 한 마리를 처리한 뒤 확인하며 0이면 수량만 제한합니다.")]
    private float _spawnBudgetMs = 2f;

    private readonly List<Transform> _available = new();
    private readonly Queue<CEnemyGroup> _pending = new();
    private readonly CEnemyGroup _legacy = new();
    private double _nextWaveAt;
    private int _directions;
    private int _spawned;
    private int _groupIndex;

    internal void DelayUntil(double time)
    {
        // A shrine retreat also withdraws enemies that have not yet entered the map.
        _pending.Clear();
        WithdrawBosses();
        _nextWaveAt = System.Math.Max(_nextWaveAt, time);
    }

    private void OnEnable()
    {
        _nextWaveAt = Time.timeAsDouble + _initialDelay;
        CheckMilestone();
    }

    private void OnDisable()
    {
        _pending.Clear();
        _available.Clear();
    }

    private void Update()
    {

        if (_factory == null || _entries == null || Time.timeScale <= 0f ||
            (_shrine != null && (_shrine.Respite > 0 || _shrine.Cleared || _shrine.Choosing)))
        {
            return;
        }

        UpdateAssault();

        if (_pending.Count == 0)
        {
            double now = Time.timeAsDouble;

            if (_nextWaveAt - now > _prewarmSeconds)
            {
                return;
            }

            int level = _shrine != null ? _shrine.Level : 1;
            bool legacy = _levels == null || _levels.Length == 0;
            CLevelWave wave = legacy ? null : _levels[Mathf.Clamp(level - 1, 0, _levels.Length - 1)];

            if (now < _nextWaveAt)
            {
                PrepareNext(wave);
                return;
            }

            _nextWaveAt = now + Mathf.Max(0.1f, _waveInterval);
            BeginWave(wave, legacy);
            DeployBosses(wave);
        }

        SpawnBatch();
    }

    private static bool Valid(CEnemyGroup group) => group != null && group.Count > 0 &&
        group.Enemy != null && group.Enemy.Role == EUnitNavigationRole.Enemy && group.Enemy.Prefab != null;

    private void PrepareNext(CLevelWave wave)
    {

        if (wave?.Groups == null)
        {
            return;
        }

        for (int i = 0; i < wave.Groups.Length; i++)
        {
            CEnemyGroup group = wave.Groups[i];

            if (!Valid(group))
            {
                continue;
            }

            // Multiple groups may draw from the same definition's pool.
            int target = group.Count;

            for (int j = 0; j < i; j++)
            {
                CEnemyGroup earlier = wave.Groups[j];

                if (earlier != null && earlier.Enemy == group.Enemy && earlier.Count > 0)
                {
                    target += earlier.Count;
                }

            }

            if (_factory.TryPrepareEnemy(group.Enemy, target))
            {
                return;
            }

        }

    }

    private void BeginWave(CLevelWave wave, bool legacy)
    {
        _available.Clear();
        _spawned = 0;
        _groupIndex = 0;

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

        if (legacy)
        {
            _directions = _available.Count;
            _legacy.Enemy = _enemy;
            _legacy.Count = _enemiesPerEntry * _directions;

            if (Valid(_legacy))
            {
                _pending.Enqueue(_legacy);
            }

            return;
        }

        if (wave?.Groups == null)
        {
            return;
        }

        _directions = Mathf.Clamp(wave.Directions, 1, _available.Count);

        if (wave.RandomizeEntries)
        {

            for (int i = 0; i < _directions; i++)
            {
                int other = Random.Range(i, _available.Count);
                (_available[i], _available[other]) = (_available[other], _available[i]);
            }

        }

        foreach (CEnemyGroup group in wave.Groups)
        {

            if (Valid(group))
            {
                _pending.Enqueue(group);
            }

        }

    }

    private void SpawnBatch()
    {
        double started = Time.realtimeSinceStartupAsDouble;

        for (int i = 0; i < Mathf.Max(1, _batchSize) && _pending.Count > 0; i++)
        {
            CEnemyGroup group = _pending.Peek();
            Transform entry = _available[_spawned % _directions];

            if (entry == null || !entry.gameObject.activeInHierarchy)
            {
                _available.RemoveAt(_spawned % _directions);

                if (--_directions == 0)
                {
                    _pending.Clear();
                    return;
                }

                continue;
            }

            int slot = _spawned / _directions;
            int side = slot % 2 == 0 ? -1 : 1;
            Vector3 position = entry.position + entry.right * (side * ((slot + 1) / 2) * 1.5f);
            position.y = entry.position.y;
            CAssault rally = RallyAt(entry);

            CUnitManager spawned = _factory.Spawn(group.Enemy, position, entry.rotation);
            bool success = spawned != null;

            if (success)
            {
                rally?.Gather(spawned);
                _spawned++;
                _groupIndex++;
            }

            if (!success || _groupIndex >= group.Count)
            {
                _pending.Dequeue();
                _groupIndex = 0;
            }

            if (_spawnBudgetMs > 0f && (Time.realtimeSinceStartupAsDouble - started) * 1000d >= _spawnBudgetMs)
            {
                break;
            }

        }

    }
}
