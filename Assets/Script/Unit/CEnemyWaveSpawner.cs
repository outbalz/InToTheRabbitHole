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
        [Min(0), InspectorName("필요 진척도"), Tooltip("0이면 신단 기본값을 사용합니다. 마지막 레벨은 방어용 진척도입니다.")]
        public int RequiredProgress;
        [Min(0), InspectorName("최소 웨이브 수"), Tooltip("현재 레벨에서 일반 적이 실제로 출현한 웨이브 기준. 0은 제한 없음.")]
        public int MinimumWaves;
        [Min(0), InspectorName("웨이브 간격 (초)"), Tooltip("0이면 공통 간격을 사용합니다.")]
        public float IntervalSeconds;
        [Min(1), Tooltip("이 웨이브에 동시에 사용하는 진입로 수")] public int Directions = 1;
        [Tooltip("끄면 Entries 순서대로 진입로를 사용합니다.")] public bool RandomizeEntries;
        [Min(0.1f), InspectorName("일반 적 체력 배율")] public float HealthScale = 1f;
        [Min(0.1f), InspectorName("일반 적 공격력 배율")] public float AttackScale = 1f;
        public CEnemyGroup[] Groups;
        [Tooltip("최초 도달 시 한 번만 등장합니다. 배열 순서대로 서로 다른 방면에서 공세를 시작합니다.")]
        public SOUnitDefinition[] Bosses;

        [Header("단계적 증원")]
        [Min(0.1f), InspectorName("공세 간격 (초)")] public float Period = 30;
        [Min(0), InspectorName("최소 공세 수")] public int MinimumAssaults;
        [Min(0), InspectorName("공세 병력 배율"), Tooltip("0은 공세 간격 ÷ 기존 간격으로 자동 환산합니다.")] public float Multiplier;
        [Min(0.1f), InspectorName("증원 간격 (초)")] public float Spacing = 5;
        [Min(0), InspectorName("차수별 병력 비중"), Tooltip("배열 길이가 첫 투입을 포함한 증원 횟수입니다. 예: 1,2,1은 25%,50%,25%.")] public float[] Weights = { 1, 1, 1 };
        [Header("이 레벨의 적 보스")]
        [InspectorName("이전 단계에서 예고")] public bool Warn = true;
        [Min(0), InspectorName("집결 시간 (초)")] public float Rally = 2;
    }

    [SerializeField, InspectorName("단계적 증원 사용"), Tooltip("끄면 기존 간격, 최소 횟수, Groups 수량으로 일괄 출격합니다.")]
    internal bool _staged = true;

    [SerializeField] private CUnitFactory _factory;
    [SerializeField] private CCarrotShrine _shrine;
    [SerializeField, HideInInspector] private SOUnitDefinition _enemy;
    [SerializeField] private Transform[] _entries;
    [SerializeField, Range(0f, 11f), InspectorName("서쪽 공세 대열 폭 (m)")]
    [Tooltip("서쪽 출입구부터 시가지까지 7개 경로의 최대 간격입니다. 좁은 구간은 지형에 맞춰 제한하며 0이면 기본 길찾기를 사용합니다.")]
    private float _westFormationWidth = 8f;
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
    [SerializeField, InspectorName("보스 집결 후 병종별 출발 시차 적용")]
    private bool _staggerMarch = true;

    private readonly List<(SOUnitDefinition Enemy, int Index, int Offset, double At)> _pending = new();
    private readonly CEnemyGroup _legacy = new();
    internal event System.Action<CUnitManager> OpeningSpawned;
    internal bool HoldOpening;
    internal int OpeningWave { get; private set; } = 1;
    internal bool Sending => _pending.Count > 0 || _series != null;
    internal Transform OpeningEntry => _entries is { Length: > 0 } ? _entries[0] : null;

    internal void BeginOpening(float delay)
    {
        HoldOpening = false;
        _nextWaveAt = Time.timeAsDouble + delay;
    }

    private double _nextWaveAt;
    private int _directions;
    private int _scheduled;
    private int _waveLevel;
    private CLevelWave _activeWave;

    internal CLevelWave SettingsAt(int level) =>
        _levels == null || _levels.Length == 0 ? null : _levels[Mathf.Clamp(level - 1, 0, _levels.Length - 1)];

    internal void DelayUntil(double time)
    {
        // A failed defense does not count as the first victory. Track the next attempt.
        if (OpeningSpawned != null && _shrine != null)
        {
            OpeningWave = _shrine.WavesStarted + 1;
        }

        // A shrine retreat also withdraws enemies that have not yet entered the map.
        _pending.Clear();
        _series = null;
        ClearForecast();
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
        _series = null;
    }

    private void Update()
    {

        if (HoldOpening || _factory == null || _entries == null || Time.timeScale <= 0f ||
            (_shrine != null && (_shrine.Withdrawing || _shrine.Respite > 0 || _shrine.Cleared || _shrine.Choosing)))
        {
            return;
        }

        UpdateAssault();
        PlanForecast();

        double now = Time.timeAsDouble;

        if (_series != null && now >= _nextPart)
        {
            QueuePart(now);
            SpawnBatch();
            return;
        }

        if (_pending.Count == 0)
        {
            if (_series != null)
            {
                if (_nextPart - now <= _prewarmSeconds)
                {
                    PrepareNext(_series);
                }

                return;
            }

            if (_nextWaveAt - now > _prewarmSeconds)
            {
                return;
            }

            int level = _shrine != null ? _shrine.Level : 1;
            bool legacy = _levels == null || _levels.Length == 0;
            CLevelWave wave = SettingsAt(level);

            if (now < _nextWaveAt)
            {
                PrepareNext(wave);
                return;
            }

            float interval = wave != null && wave.IntervalSeconds > 0f ? wave.IntervalSeconds : _waveInterval;
            _nextWaveAt = now + Mathf.Max(0.1f, _staged && wave != null ? wave.Period : interval);
            _waveLevel = level;
            _activeWave = wave;
            BeginWave(wave, legacy);
            _recorded = false;
            CGameplayStats.Active?.BeginOffensive(level, _available, _directions, _westFormationWidth);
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

    private void CollectEntries(List<Transform> entries)
    {
        entries.Clear();

        foreach (Transform entry in _entries)
        {

            if (entry != null && entry.gameObject.activeInHierarchy && !entries.Contains(entry))
            {
                entries.Add(entry);
            }

        }

    }

    private void BeginWave(CLevelWave wave, bool legacy)
    {
        CollectEntries(_available);
        _offset = 0;
        _directions = 0;
        _scheduled = 0;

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
                QueueGroup(_legacy.Enemy, _legacy.Count, Time.timeAsDouble);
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

        if (_awaiting.Count > 0 && _forecastLevel == _waveLevel)
        {
            for (int i = 0; i < _routes.Count && i < _directions; i++)
            {
                int index = _available.IndexOf(_routes[i]);

                if (index >= i)
                {
                    (_available[i], _available[index]) = (_available[index], _available[i]);
                }
            }
        }

        if (_staged)
        {
            StartSeries(wave);
            return;
        }

        foreach (CEnemyGroup group in wave.Groups)
        {

            if (Valid(group))
            {
                QueueGroup(group.Enemy, group.Count, Time.timeAsDouble);
            }

        }

    }

    private CLevelWave _series;
    private double _nextPart;
    private int _part;
    private bool _recorded;
    private readonly List<float> _cuts = new();
    private readonly List<CEnemyGroup> _totals = new();
    private readonly Dictionary<SOUnitDefinition, double> _carry = new();
    private int _offset;

    private void StartSeries(CLevelWave wave)
    {
        _series = wave;
        _part = 0;
        _offset = 0;
        _cuts.Clear();
        _totals.Clear();
        float sum = 0;

        if (wave.Weights != null)
        {
            foreach (float weight in wave.Weights)
            {
                sum += Mathf.Max(0, weight);
                _cuts.Add(sum);
            }
        }

        if (sum <= 0)
        {
            _cuts.Clear();
            _cuts.Add(1);
        }
        else
        {
            for (int i = 0; i < _cuts.Count; i++)
            {
                _cuts[i] /= sum;
            }
        }

        float spacing = Mathf.Max(.1f, wave.Spacing);
        float period = Mathf.Max(wave.Period, (_cuts.Count - 1) * spacing + .1f);
        _nextWaveAt = Time.timeAsDouble + period;
        float baseline = wave.IntervalSeconds > 0 ? wave.IntervalSeconds : _waveInterval;
        double scale = wave.Multiplier > 0 ? wave.Multiplier : period / Mathf.Max(.1f, baseline);

        foreach (CEnemyGroup group in wave.Groups)
        {
            if (!Valid(group))
            {
                continue;
            }

            // Keep fractional units between assaults, especially rare enemy types.
            _carry.TryGetValue(group.Enemy, out double remainder);
            double exact = group.Count * scale + remainder;
            int count = (int)System.Math.Floor(exact + .5);
            _carry[group.Enemy] = exact - count;
            _totals.Add(new CEnemyGroup { Enemy = group.Enemy, Count = count });
        }

        QueuePart(Time.timeAsDouble);
    }

    private void QueuePart(double now)
    {
        _offset = (_offset + _scheduled) % _directions;
        _scheduled = 0;
        int total = 0;

        for (int i = 0; i < _totals.Count; i++)
        {
            CEnemyGroup group = _totals[i];
            // Stagger rounding so rare types do not all arrive in the same batch.
            float bias = Mathf.Repeat(.5f + i * .618034f, 1f);
            int before = _part == 0 ? 0 : Mathf.FloorToInt(group.Count * _cuts[_part - 1] + bias);
            int after = Mathf.FloorToInt(group.Count * _cuts[_part] + bias);

            if (after > before)
            {
                QueueGroup(group.Enemy, after - before, now);
                total += after - before;
            }
        }

        _part++;
        CGameplayStats.Active?.Record("증원 계획", $"Lv.{_waveLevel} · {_part}/{_cuts.Count}", total);
        _nextPart = now + Mathf.Max(.1f, _series.Spacing);

        if (_part >= _cuts.Count)
        {
            _series = null;
            _nextWaveAt = System.Math.Max(_nextWaveAt, _awaiting.Count > 0 ? _nextPart : now + .1);
        }
    }

    private void QueueGroup(SOUnitDefinition enemy, int count, double now)
    {
        // Reserve routes and formation slots in wave order before changing arrival order.
        double at = now + enemy.WaveDelay;
        int insert = _pending.Count;

        while (insert > 0 && _pending[insert - 1].At <= at)
        {
            insert--;
        }

        for (int i = 0; i < count; i++)
        {
            int index = _scheduled++;
            _pending.Insert(insert, (enemy, index, _offset, at));
        }
    }

    private void SpawnBatch()
    {
        double started = Time.realtimeSinceStartupAsDouble;

        for (int i = 0; i < Mathf.Max(1, _batchSize) && _pending.Count > 0; i++)
        {
            (SOUnitDefinition Enemy, int Index, int Offset, double At) group = _pending[^1];

            if (Time.timeAsDouble < group.At)
            {
                break;
            }

            int route = (group.Index + group.Offset) % _directions;
            Transform entry = _available[route];

            if (entry == null || !entry.gameObject.activeInHierarchy)
            {
                _available.RemoveAt(route);

                if (--_directions == 0)
                {
                    _pending.Clear();
                    _series = null;
                    return;
                }

                continue;
            }

            _pending.RemoveAt(_pending.Count - 1);
            int slot = group.Index / _directions;
            int side = slot % 2 == 0 ? -1 : 1;
            Vector3 position = entry.position + entry.right * (side * ((slot + 1) / 2) * 1.5f);
            position.y = entry.position.y;
            CAssault rally = RallyAt(entry);

            CUnitManager spawned = _factory.Spawn(group.Enemy, position, entry.rotation);
            bool success = spawned != null;

            if (success)
            {
                if (_activeWave != null)
                {
                    spawned.Stats.ApplyWave(_activeWave.HealthScale, _activeWave.AttackScale);
                }

                spawned.EntryPoint = entry.position;
                spawned.ShrineTarget = _shrine;
                rally?.Gather(spawned, _staggerMarch ? group.Enemy.WaveDelay : 0f);
                string direction = Direction(entry);

                if (direction == "서쪽")
                {
                    spawned.Navigation.SetWestLane(_westFormationWidth, slot);
                }

                if (_shrine != null && _waveLevel == 1 && _shrine.WavesStarted == OpeningWave - (_recorded ? 0 : 1))
                {
                    OpeningSpawned?.Invoke(spawned);
                }

                CGameplayStats.Active?.TrackEnemy(spawned, direction);

                if (!_recorded)
                {
                    CSoundManager.Bank?.Wave.Play();
                    CGameplayStats.Active?.Record("웨이브 시작", "", _waveLevel);
                    _recorded = true;
                    _shrine?.WaveStarted(_waveLevel);
                }

                CGameplayStats.Active?.Add("적 생성", group.Enemy.DisplayName, 1);
            }

            if (_spawnBudgetMs > 0f && (Time.realtimeSinceStartupAsDouble - started) * 1000d >= _spawnBudgetMs)
            {
                break;
            }

        }

    }
}
