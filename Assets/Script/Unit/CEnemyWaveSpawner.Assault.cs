using System.Collections.Generic;
using UnityEngine;

public sealed partial class CEnemyWaveSpawner
{
    [Header("마일스톤 공세")]
    [SerializeField, Min(1)] private float _rallySeconds = 18f;
    [SerializeField, Min(0), InspectorName("호위대 출발 후 보스 지연 (초)")] private float _bossFollowDelay;
    [SerializeField, Min(0), InspectorName("보스 간 출발 간격 (초)")] private float _assaultSpacing;

    private readonly HashSet<(int, SOUnitDefinition)> _defeated = new();
    private readonly List<SOUnitDefinition> _awaiting = new();
    private readonly List<CAssault> _assaults = new();
    internal CUnitManager LastBoss => _awaiting.Count == 0 && _assaults.Count == 1 ? GetAssaultBoss(0, out _) : null;
    internal bool BossActive => _awaiting.Count > 0 || _assaults.Count > 0;
    internal int AssaultCount => _assaults.Count;

    internal CUnitManager GetAssaultBoss(int index, out int seconds)
    {
        CAssault group = _assaults[index];
        // Ignore floating point noise at whole seconds without starting the assault early.
        float remaining = group.MarchAt - Time.time;
        seconds = remaining > 0f ? Mathf.Max(1, Mathf.CeilToInt(remaining - .001f)) : 0;
        return group.Current && group.Boss.IsAlive ? group.Boss : null;
    }

    private sealed class CAssault
    {
        internal Transform Entry;
        internal CUnitManager Boss;
        internal SOUnitDefinition Definition;
        internal int Version;
        internal float MarchAt;
        internal float AttackAt;
        private readonly List<(CUnitManager Unit, int Version, float Departure)> _group = new();
        private readonly List<(CUnitManager Unit, int Version)> _escort = new();
        internal bool Current => Boss != null && Boss.SpawnVersion == Version && Boss.isActiveAndEnabled;

        internal void Gather(CUnitManager unit, float delay)
        {
            int index = _group.Count;
            _group.Add((unit, unit.SpawnVersion, MarchAt + delay));
            unit.Rallying = true;
            Vector3 forward = Vector3.ProjectOnPlane(Entry.forward, Vector3.up).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, forward);
            // Leave the central lane clear for the boss at the bend out of spawn.
            int slot = (index % 6 / 2 + 1) * (index % 2 == 0 ? 1 : -1);
            unit.Navigation.RequestMove(Boss.transform.position - forward * (index / 6) + side * slot);
        }

        internal void FollowFront(Vector3 objective)
        {
            Boss.Movement.MarchMultiplier = 1f;

            if (Boss.Rallying || Boss.Retreating || Boss.Health.CurrentHealth < Boss.Health.MaximumHealth ||
                Boss.Combat.State != EUnitCombatState.Hold || !Boss.Combat.CanAdvanceObjective)
            {
                if (!Boss.Rallying)
                {
                    _escort.Clear();
                }

                return;
            }

            if (_escort.Count == 0)
            {
                return;
            }

            float remaining = Mathf.Sqrt(CNavigationScheduler.PlanarDistanceSquared(Boss.transform.position, objective));
            float gap = 0f;

            foreach ((CUnitManager unit, int version) in _escort)
            {
                if (unit != null && unit.SpawnVersion == version && unit.isActiveAndEnabled && unit.IsAlive && !unit.Retreating)
                {
                    gap = Mathf.Max(gap, remaining - Mathf.Sqrt(CNavigationScheduler.PlanarDistanceSquared(unit.transform.position, objective)));
                }
            }

            Boss.Movement.MarchMultiplier += .25f * Mathf.InverseLerp(2f, 6f, gap);
        }

        internal void Release(bool force = true)
        {
            int waiting = 0;

            for (int i = 0; i < _group.Count; i++)
            {
                (CUnitManager unit, int version, float departure) = _group[i];

                if (unit == null || unit.SpawnVersion != version || !unit.isActiveAndEnabled || !unit.IsAlive)
                {
                    continue;
                }

                if (!force && Time.time < departure)
                {
                    _group[waiting++] = _group[i];
                    continue;
                }

                unit.Navigation.EndRally();
                _escort.Add((unit, version));
            }

            _group.RemoveRange(waiting, _group.Count - waiting);
        }
    }

    private readonly List<Transform> _routes = new();
    private readonly List<SOUnitDefinition> _forecast = new();
    private int _forecastLevel;
    internal int ForecastCount => _shrine != null && _shrine.Ready && _forecastLevel == _shrine.Level + 1 ?
        _forecast.Count : 0;

    internal SOUnitDefinition ForecastAt(int index, out string direction)
    {
        direction = Direction(_routes[index]);
        return _forecast[index];
    }

    private readonly System.Collections.Generic.List<Transform> _previewEntries = new();

    internal string ExpansionWarning(int level)
    {
        CLevelWave current = SettingsAt(level);
        CLevelWave next = SettingsAt(level + 1);

        if (_entries == null || current == null || next == null || next.Directions <= current.Directions)
        {
            return "";
        }

        // Keep the live reinforcement order and boss forecast untouched.
        CollectEntries(_previewEntries);
        int before = Mathf.Min(_previewEntries.Count, Mathf.Max(1, current.Directions));
        int after = Mathf.Min(_previewEntries.Count, Mathf.Max(1, next.Directions));

        if (before >= after)
        {
            return "";
        }

        if (current.RandomizeEntries || next.RandomizeEntries)
        {
            return $"Lv. {level + 1} 강화 시 공세 확대  {before} → {after}방면";
        }

        string names = Direction(_previewEntries[before]);

        for (int i = before + 1; i < after; i++)
        {
            names += "·" + Direction(_previewEntries[i]);
        }

        return $"Lv. {level + 1} 강화 시 {names} 공세 추가";
    }

    internal static string Direction(Transform entry)
    {
        if (entry == null)
        {
            return "미정";
        }

        string name = entry.name;
        return name.EndsWith("East") ? "동쪽" : name.EndsWith("West") ? "서쪽" :
            name.EndsWith("North") ? "북쪽" : name.EndsWith("South") ? "남쪽" : name;
    }

    private void ClearForecast()
    {
        _forecastLevel = 0;
        _forecast.Clear();
        _routes.Clear();
    }

    private void PlanForecast()
    {
        if (_shrine == null || !_shrine.Ready || _levels == null || _shrine.Level >= _levels.Length ||
            _forecastLevel == _shrine.Level + 1)
        {
            return;
        }

        ClearForecast();
        _forecastLevel = _shrine.Level + 1;
        CLevelWave wave = SettingsAt(_forecastLevel);

        if (wave?.Bosses == null || !wave.Warn)
        {
            return;
        }

        foreach (SOUnitDefinition boss in wave.Bosses)
        {
            if (boss != null && boss.Prefab != null && boss.Role == EUnitNavigationRole.Enemy &&
                !_defeated.Contains((_forecastLevel, boss)) && !_forecast.Contains(boss))
            {
                _forecast.Add(boss);
            }
        }

        if (_forecast.Count == 0)
        {
            return;
        }

        CollectEntries(_routes);

        int count = Mathf.Min(_routes.Count, Mathf.Max(1, wave.Directions));

        if (!wave.RandomizeEntries && count < _routes.Count)
        {
            _routes.RemoveRange(count, _routes.Count - count);
        }

        for (int i = 0; i < count; i++)
        {
            int other = Random.Range(i, _routes.Count);
            (_routes[i], _routes[other]) = (_routes[other], _routes[i]);
        }

        if (_forecast.Count > count)
        {
            _forecast.RemoveRange(count, _forecast.Count - count);
        }

        for (int i = 0; i < _forecast.Count; i++)
        {
            CSoundManager.Bank?.BossWarning.Play();
            CGameplayStats.Active?.Record("보스 예고", _forecast[i].DisplayName + " · " + Direction(_routes[i]));
        }
    }

    internal void CheckMilestone()
    {
        if (_shrine == null || BossActive || _levels == null || _shrine.Level > _levels.Length)
        {
            return;
        }

        SOUnitDefinition[] bosses = _levels[_shrine.Level - 1]?.Bosses;

        if (bosses == null)
        {
            return;
        }

        foreach (SOUnitDefinition boss in bosses)
        {
            if (boss != null && boss.Prefab != null && boss.Role == EUnitNavigationRole.Enemy &&
                !_defeated.Contains((_shrine.Level, boss)) && !_awaiting.Contains(boss))
            {
                _awaiting.Add(boss);
            }

        }

        if (_awaiting.Count > 0)
        {
            if (!_staged)
            {
                _nextWaveAt = Time.timeAsDouble;
            }
            else
            {
                // Finish the preceding column before starting the new level's boss escort.
                _nextWaveAt = System.Math.Max(_nextPart, Time.timeAsDouble);
            }
        }

    }

    private void DeployBosses(CLevelWave wave)
    {
        if (_awaiting.Count == 0 || _available.Count == 0 || wave == null)
        {
            return;
        }

        List<Transform> routes = _available.GetRange(0, _directions);
        routes.RemoveAll(entry => _assaults.Exists(group => group.Entry == entry));

        while (_awaiting.Count > 0 && routes.Count > 0)
        {
            int reserved = _forecastLevel == _waveLevel ? _forecast.IndexOf(_awaiting[0]) : -1;
            int index = reserved >= 0 ? routes.IndexOf(_routes[reserved]) : -1;

            if (index < 0)
            {
                index = Random.Range(0, routes.Count);
            }
            Transform entry = routes[index];
            routes.RemoveAt(index);
            CUnitManager boss = _factory.Spawn(_awaiting[0], entry.position, entry.rotation);

            if (boss == null)
            {
                continue;
            }

            _awaiting.RemoveAt(0);
            boss.EntryPoint = entry.position;
            boss.ShrineTarget = _shrine;
            boss.Stats.Milestone = true;
            boss.Rallying = true;
            float march = Time.time + (_staged ? wave.Rally : _rallySeconds) + _assaults.Count * _assaultSpacing;
            _shrine.GetComponent<CVillageConstruction>()?.RitualEvent(EOfferingTrigger.Boss);
            CSoundManager.Bank?.BossArrival.Play();
            CGameplayStats.Active?.Record("보스 등장", boss.Definition.DisplayName);
            string bossDirection = Direction(entry);
            if (bossDirection == "서쪽")
            {
                // The west trial placed the boss on the first (inner) lane.
                boss.Navigation.SetWestLane(_westFormationWidth, 0);
            }
            CGameplayStats.Active?.TrackEnemy(boss, bossDirection, true);
            _assaults.Add(new CAssault
            {
                Boss = boss, Definition = boss.Definition, Version = boss.SpawnVersion, Entry = entry,
                MarchAt = march, AttackAt = march + _bossFollowDelay
            });
        }

        UpdateAssault();
    }

    private CAssault RallyAt(Transform entry)
    {
        foreach (CAssault group in _assaults)
        {
            if (group.Entry == entry && group.Current && Time.time < group.MarchAt)
            {
                return group;
            }

        }

        return null;
    }

    private void UpdateAssault()
    {
        if (_assaults.Count == 0)
        {
            return;
        }

        for (int i = 0; i < _assaults.Count; i++)
        {
            CAssault group = _assaults[i];

            if (!group.Current)
            {
                CGameplayStats.Active?.EndBoss(group.Boss, group.Version, "이탈");
                group.Release();
                _awaiting.Add(group.Definition);
                _assaults.RemoveAt(i--);
                continue;
            }

            if (Time.time >= group.MarchAt)
            {
                group.Release(false);
                group.Boss.Rallying = Time.time < group.AttackAt;
                group.FollowFront(_shrine.transform.position);
                CGameplayStats.Active?.SampleMarch(group.Boss);
            }

        }

    }

    internal bool RecordDefeat(CUnitManager unit)
    {
        for (int i = 0; i < _assaults.Count; i++)
        {
            CAssault group = _assaults[i];

            if (group.Boss == unit && group.Version == unit.SpawnVersion)
            {
                CGameplayStats.Active?.EndBoss(unit, group.Version, "처치");
                _defeated.Add((_shrine.Level, unit.Definition));
                group.Release();
                _assaults.RemoveAt(i);
                return true;
            }

        }

        return false;
    }

    private void WithdrawBosses()
    {
        foreach (CAssault group in _assaults)
        {
            CGameplayStats.Active?.EndBoss(group.Boss, group.Version, "철수");
            group.Release();

            if (group.Current)
            {
                group.Boss.Movement.MarchMultiplier = 1f;
                group.Boss.Rallying = false;
            }

        }

        _assaults.Clear();
        _awaiting.Clear();
    }
}
