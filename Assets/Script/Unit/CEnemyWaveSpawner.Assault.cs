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
            _shrine.GetComponent<CVillageConstruction>()?.RitualEvent(EOfferingTrigger.Boss);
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
    }
}
