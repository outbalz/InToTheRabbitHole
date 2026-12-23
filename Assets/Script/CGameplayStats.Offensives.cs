using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

internal sealed partial class CGameplayStats
{
    private sealed class CContact
    {
        internal double Hit = -1, Fire = -1;
        internal string Target;
        internal int Count, Deaths, PeakFocus, Targets, Attackers;
        internal double ContactAt = -1, Loss, Five, Ten;

        internal void RecordLoss(double now, float loss, bool killed)
        {
            ContactAt = ContactAt < 0 ? now : ContactAt;
            Loss += loss;
            Deaths += killed ? 1 : 0;
            Five += now - ContactAt < 5 ? loss : 0;
            Ten += now - ContactAt < 10 ? loss : 0;
        }

    }

    private sealed class COffensive
    {
        internal int Level, Count, Alive, Peak, MapPeak;
        internal double Start, Damage;
        internal string Routes;
        internal readonly Dictionary<string, CContact> Contacts = new();
    }

    private sealed class CBattle
    {
        internal int Id;
        internal string Name, Direction, Result;
        internal double Start, First = -1, End, Fire = -1, Released = -1;
        internal double LastTime, Distance, Stalled, Still, PostDamage, LeaderDamage, SupportDamage, TowerDamage, OtherDamage;
        internal double LastHit = -1, Gap;
        internal int Samples, RegularPeak, RegularTotal;
        internal Vector3 LastPosition;
        internal string Target;
        internal readonly HashSet<string> Leaders = new();
    }

    private sealed class CDistrict
    {
        internal int Episodes;
        internal double First, Last, Fighting, Rest;
    }

    private readonly List<COffensive> _offensives = new();
    private readonly List<CBattle> _battles = new();
    private readonly Dictionary<(int, int), CBattle> _bossLog = new();
    private readonly Dictionary<string, CDistrict> _districts = new();
    private int _aliveEnemies;

    internal void BeginOffensive(int level, List<Transform> entries, int count)
    {
        List<string> routes = new();

        for (int i = 0; i < count; i++)
        {
            routes.Add(CEnemyWaveSpawner.Direction(entries[i]));
        }

        _offensives.Add(new COffensive
        {
            Level = level, Start = Now, Routes = string.Join(" · ", routes), MapPeak = _aliveEnemies
        });
    }

    internal void TrackEnemy(CUnitManager unit, string direction, bool boss = false)
    {
        if (_offensives.Count == 0)
        {
            return;
        }

        unit.OffensiveId = _offensives.Count;
        COffensive wave = _offensives[unit.OffensiveId - 1];
        wave.Count++;
        wave.Peak = Math.Max(wave.Peak, ++wave.Alive);
        wave.MapPeak = Math.Max(wave.MapPeak, ++_aliveEnemies);

        unit.OffensiveRoute = direction;

        if (!wave.Contacts.TryGetValue(direction, out CContact contact))
        {
            contact = new CContact();
            wave.Contacts.Add(direction, contact);
        }

        if (!boss)
        {
            contact.Count++;
        }
        else
        {
            CBattle battle = new()
            {
                Id = unit.OffensiveId, Name = unit.Definition.DisplayName, Start = Now, Direction = direction
            };
            _bossLog[(unit.GetInstanceID(), unit.SpawnVersion)] = battle;
            _battles.Add(battle);
        }
    }

    private CContact Route(CUnitManager unit)
    {
        if (unit.OffensiveId <= 0 || unit.OffensiveId > _offensives.Count || unit.OffensiveRoute == null)
        {
            return null;
        }

        _offensives[unit.OffensiveId - 1].Contacts.TryGetValue(unit.OffensiveRoute, out CContact contact);
        return contact;
    }

    internal void FirstAttack(CUnitManager unit, string target)
    {
        if (_bossLog.TryGetValue((unit.GetInstanceID(), unit.SpawnVersion), out CBattle boss))
        {
            boss.Fire = Now;
            boss.Target = target;
        }
        else if (Route(unit) is CContact contact && contact.Fire < 0)
        {
            contact.Fire = Now;
            contact.Target = target;
        }
    }

    internal void SampleMarch(CUnitManager unit)
    {
        if (unit.Rallying || !_bossLog.TryGetValue((unit.GetInstanceID(), unit.SpawnVersion), out CBattle boss))
        {
            return;
        }

        double now = Now;
        Vector3 position = unit.transform.position;

        if (boss.Released < 0)
        {
            boss.Released = boss.LastTime = now;
            boss.LastPosition = position;
            return;
        }

        double dt = now - boss.LastTime;

        if (dt <= 0)
        {
            return;
        }

        double step = Math.Sqrt(CNavigationScheduler.PlanarDistanceSquared(position, boss.LastPosition));
        boss.Distance += step;
        boss.LastPosition = position;
        boss.LastTime = now;

        // Count continuous near-stops of at least half a second, only before first contact.
        if (boss.Fire < 0 && boss.First < 0 && step < dt * .1)
        {
            double previous = boss.Still;
            boss.Still += dt;

            if (boss.Still >= .5)
            {
                boss.Stalled += previous < .5 ? boss.Still : dt;
            }
        }
        else
        {
            boss.Still = 0;
        }
    }

    internal void EnemyGone(CUnitManager unit)
    {
        if (unit.OffensiveId > 0 && unit.OffensiveId <= _offensives.Count)
        {
            _offensives[unit.OffensiveId - 1].Alive--;
            _aliveEnemies--;
            unit.OffensiveId = 0;
        }
    }

    internal void EndBoss(CUnitManager unit, int version, string result)
    {
        if (unit != null && _bossLog.Remove((unit.GetInstanceID(), version), out CBattle battle))
        {
            battle.End = Now;
            battle.Result = result;
        }
    }

    internal void PostHit(CSettlement town, CUnitManager attacker, float damage)
    {
        Combat(town?.Name);

        if (attacker != null && attacker.OffensiveId > 0 && attacker.OffensiveId <= _offensives.Count)
        {
            _offensives[attacker.OffensiveId - 1].Damage += damage;

            if (_bossLog.TryGetValue((attacker.GetInstanceID(), attacker.SpawnVersion), out CBattle boss))
            {
                boss.PostDamage += damage;
            }
        }
    }

    private void TrackHit(CUnitManager unit, CUnitManager source, CSettlement town, float loss, bool post)
    {
        CUnitManager ally = unit.Role == EUnitNavigationRole.Enemy ? source : unit;
        if (town == null && _village != null && ally != null)
        {
            town = _village.TownAt(ally.transform.position);
        }

        if (town == null && _village != null && ally != unit)
        {
            town = _village.TownAt(unit.transform.position);
        }

        Combat(town?.Name);

        if (unit.Role == EUnitNavigationRole.Enemy &&
            _bossLog.TryGetValue((unit.GetInstanceID(), unit.SpawnVersion), out CBattle battle))
        {
            if (battle.First < 0)
            {
                battle.First = Now;
            }

            battle.Gap = Math.Max(battle.Gap, Now - Math.Max(battle.LastHit, battle.First));
            battle.LastHit = Now;

            if (source != null && source.Role == EUnitNavigationRole.Leader)
            {
                battle.Leaders.Add(source.Definition.DisplayName);
                battle.LeaderDamage += loss;
            }
            else if (post)
            {
                battle.TowerDamage += loss;
            }
            else if (source != null && source.Role == EUnitNavigationRole.Support)
            {
                battle.SupportDamage += loss;
            }
            else
            {
                battle.OtherDamage += loss;
            }
        }
        else if (unit.Role == EUnitNavigationRole.Enemy && Route(unit) is CContact contact && contact.Hit < 0)
        {
            contact.Hit = Now;
        }
    }

    // A break of over two seconds closes an engagement. Exclude initial and trailing idle time.
    internal void Combat(string district)
    {
        double now = Now;
        _combatUntil = now + 2;

        if (district == null)
        {
            return;
        }

        if (!_districts.TryGetValue(district, out CDistrict town))
        {
            town = new CDistrict { First = now, Episodes = 1 };
            _districts.Add(district, town);
        }
        else if (now > town.Last + 2)
        {
            town.Fighting += town.Last + 2 - town.First;
            town.Rest += now - town.Last - 2;
            town.Episodes++;
            town.First = now;
        }

        town.Last = now;
    }

    private static string Stamp(double time) => time < 0 ? "" : time.ToString("F3", Culture);

    private double _nextPressure;
    private readonly Dictionary<(CContact Route, int Target), int> _focus = new();
    private readonly Dictionary<string, int> _regulars = new();

    private void SamplePressure(double now)
    {
        if (now < _nextPressure || _aliveEnemies == 0 || !CPathableGridHandler.HasInstance ||
            CPathableGridHandler.Instance.Navigation is not CNavigationScheduler navigation)
        {
            return;
        }

        _nextPressure = now + .25;
        _focus.Clear();
        _regulars.Clear();

        foreach (CUnitManager enemy in navigation.RegisteredUnits)
        {
            if (enemy.Role != EUnitNavigationRole.Enemy || !enemy.IsAlive || enemy.Retreating ||
                Route(enemy) is not CContact contact)
            {
                continue;
            }

            if (!_bossLog.ContainsKey((enemy.GetInstanceID(), enemy.SpawnVersion)))
            {
                _regulars.TryGetValue(enemy.OffensiveRoute, out int count);
                _regulars[enemy.OffensiveRoute] = count + 1;
            }

            CUnitCombatController combat = enemy.Combat;

            if (combat != null && combat.State is EUnitCombatState.Aim or EUnitCombatState.Attack &&
                combat.Target != null && combat.Target.IsAlive)
            {
                (CContact, int) key = (contact, combat.Target.GetInstanceID());
                _focus.TryGetValue(key, out int attackers);
                _focus[key] = attackers + 1;
            }
        }

        foreach (KeyValuePair<(CContact Route, int Target), int> pair in _focus)
        {
            CContact route = pair.Key.Route;
            route.Targets++;
            route.Attackers += pair.Value;
            route.PeakFocus = Math.Max(route.PeakFocus, pair.Value);
        }

        foreach (CBattle battle in _bossLog.Values)
        {
            if (battle.First < 0)
            {
                continue;
            }

            _regulars.TryGetValue(battle.Direction, out int alive);
            battle.Samples++;
            battle.RegularTotal += alive;
            battle.RegularPeak = Math.Max(battle.RegularPeak, alive);
        }
    }

    private static string Average(int total, int samples) =>
        samples == 0 ? "" : ((double)total / samples).ToString("F3", Culture);

    private void SaveOffensives(string result)
    {
        double now = Now;
        StringBuilder rows = new("공세,레벨,시작초,방면,보스포함생성,공세병력최대생존,다음공세전맵최대생존,전초기지피해\r\n");

        for (int i = 0; i < _offensives.Count; i++)
        {
            COffensive wave = _offensives[i];
            rows.AppendFormat(Culture, "{0},{1},{2:F3},{3},{4},{5},{6},{7:F3}\r\n",
                i + 1, wave.Level, wave.Start, Cell(wave.Routes), wave.Count, wave.Peak, wave.MapPeak, wave.Damage);
        }

        File.WriteAllText(Path.Combine(Folder, "assaults.csv"), rows.ToString(), Utf8);
        rows.Clear().Append("공세,레벨,방면,공세시작초,일반적수,일반첫피격시각초,일반첫공격시각초,첫공격대상,아군유닛피해,아군전사,아군첫피해시각초,첫피해후5초DPS,첫피해후10초DPS,동시조준평균,동시조준최대,표적표본수\r\n");

        for (int i = 0; i < _offensives.Count; i++)
        {
            COffensive wave = _offensives[i];

            foreach (KeyValuePair<string, CContact> route in wave.Contacts)
            {
                CContact c = route.Value;
                rows.AppendFormat(Culture, "{0},{1},{2},{3:F3},{4},{5},{6},{7},{8:F3},{9},{10},{11},{12},{13},{14},{15}\r\n",
                    i + 1, wave.Level, Cell(route.Key), wave.Start, c.Count, Stamp(c.Hit), Stamp(c.Fire), Cell(c.Target),
                    c.Loss, c.Deaths, Stamp(c.ContactAt),
                    c.ContactAt >= 0 && now - c.ContactAt >= 5 ? Stamp(c.Five / 5) : "",
                    c.ContactAt >= 0 && now - c.ContactAt >= 10 ? Stamp(c.Ten / 10) : "",
                    Average(c.Attackers, c.Targets), c.PeakFocus, c.Targets);
            }
        }

        File.WriteAllText(Path.Combine(Folder, "fronts.csv"), rows.ToString(), Utf8);
        rows.Clear().Append("공세,보스,방면,등장초,첫피격까지초,첫피격부터처치초,직접피해대장수,대장,결과,출발시각초,첫피격시각초,첫공격시각초,첫공격대상,이동거리m,접촉전정체초,대장피해,부하피해,전초기지피해기여,기타피해,전초기지에준피해,최장무피격초,동일방면생존일반적평균,동일방면생존일반적최대,표본수\r\n");

        foreach (CBattle boss in _battles)
        {
            string wait = boss.First < 0 ? "" : (boss.First - boss.Start).ToString("F3", Culture);
            string duration = boss.First < 0 || boss.Result != "처치" ? "" : (boss.End - boss.First).ToString("F3", Culture);
            rows.AppendFormat(Culture, "{0},{1},{2},{3:F3},{4},{5},{6},{7},{8},{9},{10},{11},{12},{13:F3},{14:F3},{15:F3},{16:F3},{17:F3},{18:F3},{19:F3},{20},{21},{22},{23}\r\n",
                boss.Id, Cell(boss.Name), Cell(boss.Direction), boss.Start, wait, duration, boss.Leaders.Count,
                Cell(string.Join(" · ", boss.Leaders)), boss.Result ?? result,
                Stamp(boss.Released), Stamp(boss.First), Stamp(boss.Fire), Cell(boss.Target), boss.Distance, boss.Stalled,
                boss.LeaderDamage, boss.SupportDamage, boss.TowerDamage, boss.OtherDamage, boss.PostDamage,
                boss.LastHit < 0 ? "" : Stamp(Math.Max(boss.Gap, (boss.Result == null ? now : boss.End) - boss.LastHit)),
                Average(boss.RegularTotal, boss.Samples), boss.RegularPeak, boss.Samples);
        }

        File.WriteAllText(Path.Combine(Folder, "bosses.csv"), rows.ToString(), Utf8);
        rows.Clear().Append("정착지,교전수,평균교전초,교전사이평균비전투초,총교전초\r\n");

        if (_village != null)
        {
            foreach (CSettlement settlement in _village.Towns)
            {
                if (!_districts.TryGetValue(settlement.Name, out CDistrict town))
                {
                    rows.Append(Cell(settlement.Name)).Append(",0,,,0\r\n");
                    continue;
                }

                double total = town.Fighting + Math.Min(now, town.Last + 2) - town.First;
                string rest = town.Episodes > 1 ? (town.Rest / (town.Episodes - 1)).ToString("F3", Culture) : "";
                rows.AppendFormat(Culture, "{0},{1},{2:F3},{3},{4:F3}\r\n",
                    Cell(settlement.Name), town.Episodes, total / town.Episodes, rest, total);
            }
        }

        File.WriteAllText(Path.Combine(Folder, "settlements.csv"), rows.ToString(), Utf8);
    }
}