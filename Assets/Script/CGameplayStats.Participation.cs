using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

internal sealed partial class CGameplayStats
{
    private sealed class CParticipationTotals
    {
        internal int AllAttacked, AllEffective;
        internal int Melee, Attacked, Effective, BeforeAttack, EnteredDeaths;
        internal double Exposure, MeleeReceived, RangedReceived, MeleeDamage, RangedDamage;

        internal void AppendTo(StringBuilder rows)
        {
            rows.AppendFormat(Culture, ",{0},{1},{2},{3},{4},{5},{6},{7:F3},{8:F3},{9:F3},{10:F3}",
                Melee, Attacked, Effective, Average(Effective, Melee), BeforeAttack, EnteredDeaths,
                EnteredDeaths > 0 ? Stamp(Exposure / EnteredDeaths) : "",
                MeleeReceived, RangedReceived, MeleeDamage, RangedDamage);
        }
    }

    private sealed class CParticipation
    {
        internal CParticipationTotals Totals;
        internal bool Melee => Kind == EnemyGroups[0];
        internal int Wave, Level;
        internal string Route, Name, Kind;
        internal double Spawn, Entry = -1, Attack = -1, Hit = -1, Received, Units, Posts, Shrine;
    }

    private readonly Dictionary<(int, int), CParticipation> _participants = new();
    private readonly List<(Vector3 position, float squared)> _coverage = new();
    private readonly StringBuilder _finishedEnemies = new("공세,레벨,방면,유닛,유형,등장초,사거리진입초,첫공격초,첫유효타초,종료초,결과,공격실행,피해성공,공격전전사,진입후전사까지초,받은실피해,유닛피해,전초기지피해,신단피해\r\n");
    private double _nextCoverage;

    private void StartParticipation(CUnitManager enemy, int level, CParticipationTotals totals)
    {
        CParticipation row = new()
        {
            Totals = totals,
            Wave = enemy.OffensiveId, Level = level, Route = enemy.OffensiveRoute, Spawn = Now,
            Name = enemy.Definition.DisplayName, Kind = EnemyGroup(enemy)
        };
        _participants[(enemy.GetInstanceID(), enemy.SpawnVersion)] = row;
        totals.Melee += row.Melee ? 1 : 0;
    }

    private CParticipation Participant(CUnitManager enemy)
    {
        if (enemy == null || enemy.OffensiveId <= 0)
        {
            return null;
        }

        _participants.TryGetValue((enemy.GetInstanceID(), enemy.SpawnVersion), out CParticipation row);
        return row;
    }

    // Sample geometric coverage independently of aim, target choice and projectiles.
    private void SampleCoverage(double now)
    {
        if (_participants.Count == 0 || now < _nextCoverage || !CPathableGridHandler.HasInstance ||
            CPathableGridHandler.Instance.Navigation is not CNavigationScheduler map)
        {
            return;
        }

        _nextCoverage = now + 0.1;
        _coverage.Clear();

        if (_village != null)
        {
            foreach (CRecruitmentBuilding post in _village.Buildings)
            {
                if (post != null && post.IsOutpost && post.isActiveAndEnabled && !post.IsRuined)
                {
                    float radius = post.LookoutRange;
                    _coverage.Add((post.transform.position, radius * radius));
                }
            }
        }

        foreach (CUnitManager ally in map.RegisteredUnits)
        {
            if (ally.Role != EUnitNavigationRole.Enemy && ally.IsAlive && ally.Combat != null)
            {
                float radius = ally.Combat.AttackRadius;
                _coverage.Add((ally.transform.position, radius * radius));
            }
        }

        foreach (CUnitManager enemy in map.RegisteredUnits)
        {
            if (enemy.Role != EUnitNavigationRole.Enemy || enemy.Retreating ||
                Participant(enemy) is not CParticipation row || row.Entry >= 0)
            {
                continue;
            }

            Vector3 point = enemy.transform.position;

            foreach ((Vector3 position, float squared) in _coverage)
            {
                if (squared > 0 && CNavigationScheduler.PlanarDistanceSquared(position, point) <= squared)
                {
                    row.Entry = now;
                    break;
                }
            }
        }
    }

    internal void EnemyImpact(CUnitManager enemy, float amount, bool post = false, bool shrine = false)
    {
        if (amount <= 0 || Participant(enemy) is not CParticipation row)
        {
            return;
        }

        if (row.Hit < 0)
        {
            row.Hit = Now;
            row.Totals.AllEffective++;
            row.Totals.Effective += row.Melee ? 1 : 0;
        }

        if (row.Melee)
        {
            row.Totals.MeleeDamage += amount;
        }
        else
        {
            row.Totals.RangedDamage += amount;
        }

        if (post)
        {
            row.Posts += amount;
        }
        else if (shrine)
        {
            row.Shrine += amount;
        }
        else
        {
            row.Units += amount;
        }
    }

    private static void WriteParticipation(StringBuilder rows, CParticipation row, double end, string result)
    {
        bool dead = result == "전사";
        rows.AppendFormat(Culture, "{0},{1},{2},{3},{4},{5:F3},{6},{7},{8},{9},{10},{11},{12},{13},{14},{15:F3},{16:F3},{17:F3},{18:F3}\r\n",
            row.Wave, row.Level, Cell(row.Route), Cell(row.Name), row.Kind, row.Spawn, Stamp(row.Entry),
            Stamp(row.Attack), Stamp(row.Hit), Stamp(end), result, row.Attack >= 0 ? 1 : 0,
            row.Hit >= 0 ? 1 : 0, dead && row.Attack < 0 ? 1 : 0,
            dead && row.Entry >= 0 ? Stamp(end - row.Entry) : "", row.Received, row.Units, row.Posts, row.Shrine);
    }

    private void SaveParticipation()
    {
        StringBuilder rows = new(_finishedEnemies.ToString());

        foreach (CParticipation row in _participants.Values)
        {
            WriteParticipation(rows, row, -1, "생존");
        }

        File.WriteAllText(Path.Combine(Folder, "participation.csv"), rows.ToString(), Utf8);
    }
}
