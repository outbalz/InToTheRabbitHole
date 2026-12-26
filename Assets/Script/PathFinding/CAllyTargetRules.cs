using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
internal sealed class CAllyTargetRules
{
    [InspectorName("재선택 사용")] public bool Enabled = true;
    [InspectorName("검토 간격 (초)"), Min(0.05f)] public float Interval = 0.5f;
    [InspectorName("최소 표적 유지시간 (초)"), Min(0)] public float Hold = 1f;
    [InspectorName("유닛·주둔병 거리 단축률 (%)"), Range(0, 100)] public float Closer = 30f;
    [InspectorName("전초기지 거리 단축률 (%)"), Range(0, 100)] public float TowerCloser = 40f;
    [InspectorName("긴급 근접 거리 (m)"), Min(0), Tooltip("0이면 긴급 전환을 끕니다. 더 가까운 근접 적에게만 적용합니다.")]
    public float Emergency = 2.5f;
    [InspectorName("재장전 중 전환 허용")] public bool Reload = true;
    [InspectorName("주둔병 공유 표적 재선택")] public bool Guards = true;
    [InspectorName("전초기지 자체 표적 재선택")] public bool Tower = true;
}

internal struct STargetReview
{
    private CUnitManager _tracked;
    private int _version;
    private float _next;

    internal CUnitManager Pick(Vector3 origin, CUnitManager current, float radius, bool ready,
        CPathableGridHandler grid, bool tower = false)
    {
        CAllyTargetRules rules = grid.AllyTargets;

        if (!rules.Enabled || current == null || !current.IsAlive || grid.Navigation == null)
        {
            _tracked = null;
            return null;
        }

        float now = Time.time;

        if (_tracked != current || _version != current.SpawnVersion)
        {
            _tracked = current;
            _version = current.SpawnVersion;
            _next = now + rules.Hold;
        }

        if (!ready || now < _next || Time.timeScale <= 0)
        {
            return null;
        }

        _next = now + Mathf.Max(0.05f, rules.Interval);
        float distance = CNavigationScheduler.PlanarDistanceSquared(origin, current.transform.position);
        float ratio = 1f - (tower ? rules.TowerCloser : rules.Closer) * 0.01f;
        float emergency = rules.Emergency * rules.Emergency;

        if (distance <= emergency && current.Definition.Weapon.Type == EUnitWeaponType.Melee)
        {
            emergency = 0;
        }

        return grid.Navigation.CombatSearch.FindCloser(origin, current.TeamId, Mathf.Min(radius * radius, distance),
            distance * ratio * ratio, emergency);
    }
}

internal sealed partial class CCombatTargetSearch
{
    // Synchronous queries must not read the native snapshot while the target job is running.
    private readonly List<CUnitManager>[] _enemyBuckets;

    private int Bucket(int cell) => cell % _grid.Width / CellsPerBucket + cell / _grid.Width / CellsPerBucket * _columns;

    private void UpdateEnemyBucket(CUnitManager unit, int cell)
    {
        if (unit.Role != EUnitNavigationRole.Enemy)
        {
            return;
        }

        int previous = _cells.TryGetValue(unit, out int old) ? Bucket(old) : -1;
        int next = cell < 0 ? -1 : Bucket(cell);

        if (previous == next)
        {
            return;
        }

        if (previous >= 0)
        {
            _enemyBuckets[previous].Remove(unit);
        }

        if (next >= 0)
        {
            (_enemyBuckets[next] ??= new List<CUnitManager>()).Add(unit);
        }
    }

    internal CUnitManager FindCloser(Vector3 origin, int team, float best, float threshold, float emergency,
        bool meleeOnly = false)
    {
        Vector3 point = origin - _grid.OriginPosition;
        float size = _grid.CellSize * CellsPerBucket;
        float reach = Mathf.Sqrt(Mathf.Min(best, Mathf.Max(threshold, emergency)));
        // Include the neighbouring cell while a moving unit crosses a cell boundary.
        int left = Mathf.Max(0, Mathf.FloorToInt((point.x - reach - _grid.CellSize) / size));
        int bottom = Mathf.Max(0, Mathf.FloorToInt((point.z - reach - _grid.CellSize) / size));
        int right = Mathf.Min(_columns - 1, Mathf.FloorToInt((point.x + reach + _grid.CellSize) / size));
        int top = Mathf.Min(_rows - 1, Mathf.FloorToInt((point.z + reach + _grid.CellSize) / size));
        CUnitManager nearest = null;

        for (int y = bottom; y <= top; y++)
        {
            for (int x = left; x <= right; x++)
            {
                List<CUnitManager> bucket = _enemyBuckets[x + y * _columns];

                if (bucket == null)
                {
                    continue;
                }

                foreach (CUnitManager enemy in bucket)
                {
                    if (enemy == null || !enemy.IsAlive || !enemy.isActiveAndEnabled || !enemy.IsRegistered ||
                        enemy.TeamId != team || enemy.Rallying)
                    {
                        continue;
                    }

                    float distance = CNavigationScheduler.PlanarDistanceSquared(origin, enemy.transform.position);

                    if (distance >= best)
                    {
                        continue;
                    }

                    if (meleeOnly)
                    {
                        if (!enemy.Stats.Milestone && enemy.Definition.Weapon.Type == EUnitWeaponType.Melee)
                        {
                            return enemy;
                        }

                        continue;
                    }

                    if (distance <= threshold || (distance <= emergency && enemy.Definition.Weapon.Type == EUnitWeaponType.Melee))
                    {
                        nearest = enemy;
                        best = distance;
                    }
                }
            }
        }

        return nearest;
    }
}
