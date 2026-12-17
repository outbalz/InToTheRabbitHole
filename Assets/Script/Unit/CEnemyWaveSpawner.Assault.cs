using System.Collections.Generic;
using UnityEngine;

public sealed partial class CEnemyWaveSpawner
{
    [Header("마일스톤 공세")]
    [SerializeField, Min(1)] private float _rallySeconds = 18f;
    [SerializeField, Min(0)] private float _bossFollowDelay = 1.5f;
    [SerializeField, Min(1)] private float _assaultSpacing = 12f;

    private readonly HashSet<(int, SOUnitDefinition)> _defeated = new();
    private readonly List<SOUnitDefinition> _awaiting = new();
    private readonly List<CAssault> _assaults = new();
    internal bool BossActive => _awaiting.Count > 0 || _assaults.Count > 0;
    internal string Warning { get; private set; }

    private sealed class CAssault
    {
        internal Transform Entry;
        internal CUnitManager Boss;
        internal SOUnitDefinition Definition;
        internal int Version;
        internal float MarchAt;
        internal float AttackAt;
        internal string Direction;
        private readonly List<(CUnitManager Unit, int Version)> _group = new();
        internal bool Current => Boss != null && Boss.SpawnVersion == Version && Boss.isActiveAndEnabled;

        internal void Gather(CUnitManager unit)
        {
            int index = _group.Count;
            _group.Add((unit, unit.SpawnVersion));
            unit.Rallying = true;
            Vector3 forward = Vector3.ProjectOnPlane(Entry.forward, Vector3.up).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, forward);
            int row = index % 7;
            int slot = (row + 1) / 2 * (row % 2 == 0 ? 1 : -1);
            unit.Navigation.RequestMove(Boss.transform.position + forward * (1.5f + index / 7) + side * slot);
        }

        internal void Release()
        {
            foreach ((CUnitManager unit, int version) in _group)
            {
                if (unit != null && unit.SpawnVersion == version && unit.isActiveAndEnabled && unit.IsAlive)
                {
                    unit.Navigation.EndRally();
                }

            }

            _group.Clear();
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
            _nextWaveAt = Time.timeAsDouble;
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
            int index = Random.Range(0, routes.Count);
            Transform entry = routes[index];
            routes.RemoveAt(index);
            CUnitManager boss = _factory.Spawn(_awaiting[0], entry.position, entry.rotation);

            if (boss == null)
            {
                continue;
            }

            _awaiting.RemoveAt(0);
            boss.Stats.Milestone = true;
            boss.Rallying = true;
            float march = Time.time + _rallySeconds + _assaults.Count * _assaultSpacing;
            Vector3 offset = entry.position - _shrine.transform.position;
            string direction = Mathf.Abs(offset.x) > Mathf.Abs(offset.z)
                ? (offset.x > 0 ? "동쪽" : "서쪽") : (offset.z > 0 ? "북쪽" : "남쪽");
            _shrine.GetComponent<CVillageConstruction>()?.RitualEvent(EOfferingTrigger.Boss);
            _assaults.Add(new CAssault
            {
                Boss = boss, Definition = boss.Definition, Version = boss.SpawnVersion, Entry = entry, Direction = direction,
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

    private float _nextWarning;

    private void UpdateAssault()
    {
        if (_assaults.Count == 0)
        {
            return;
        }

        bool refresh = Time.time >= _nextWarning;

        if (refresh)
        {
            Warning = "";
            _nextWarning = Time.time + 0.2f;
        }

        for (int i = 0; i < _assaults.Count; i++)
        {
            CAssault group = _assaults[i];

            if (!group.Current)
            {
                group.Release();
                _awaiting.Add(group.Definition);
                _assaults.RemoveAt(i--);
                continue;
            }

            if (Time.time >= group.MarchAt)
            {
                group.Release();
                group.Boss.Rallying = Time.time < group.AttackAt;
            }

            if (refresh)
            {
                string state = Time.time < group.MarchAt ? $"집결 중  {Mathf.CeilToInt(group.MarchAt - Time.time)}초" : "공세 중";
                Warning += (i == 0 ? "" : "\n") + $"{group.Direction}  ·  {group.Boss.Definition.DisplayName}   {state}";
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
                _defeated.Add((_shrine.Level, unit.Definition));
                group.Release();
                _assaults.RemoveAt(i);
                Warning = "";
                _nextWarning = 0;
                return true;
            }

        }

        return false;
    }

    private void WithdrawBosses()
    {
        foreach (CAssault group in _assaults)
        {
            group.Release();

            if (group.Current)
            {
                group.Boss.Rallying = false;
            }

        }

        _assaults.Clear();
        _awaiting.Clear();
        Warning = "";
        _nextWarning = 0;
    }
}
