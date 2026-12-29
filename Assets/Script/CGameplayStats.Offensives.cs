using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

internal sealed partial class CGameplayStats
{
    private sealed class CContact
    {
        internal int AllyShots, BossShots, CloserShots, RepeatShots, UnitChanges, GuardChanges, TowerChanges;
        internal readonly CParticipationTotals Participation = new();
        internal double Hit = -1, Fire = -1;
        internal string Target;
        internal int Count, Deaths, PeakFocus, Targets, Attackers;
        internal double ContactAt = -1, Loss, Five, Ten;

        internal int Paid, Needed;
        internal double TopLoss, PostLoss;
        internal CRouteClock Clock;
        private readonly Dictionary<(int, int), double> _byTarget = new();

        internal void RecordLoss(CUnitManager unit, double now, float loss, bool killed)
        {
            Clock.Touch(now);
            var key = (unit.GetInstanceID(), unit.SpawnVersion);
            _byTarget.TryGetValue(key, out double previous);
            _byTarget[key] = previous + loss;
            TopLoss = Math.Max(TopLoss, previous + loss);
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
        internal float WestWidth;
        internal readonly Dictionary<string, CContact> Contacts = new();
    }

    private sealed class CBattle
    {
        internal CContact Front;
        internal int Shots, CloserShots, RepeatShots;
        internal readonly HashSet<(int, int)> Shooters = new();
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

    // One non-overlapping observation per supplying settlement, even on simultaneous fronts.
    private sealed class CRefillFront
    {
        internal const double Window = 8;
        internal int Visit, Level, Lost, Needed, Paid, Lost8, Needed8, Paid8;
        internal string Town;
        internal double Start, Last;
        internal double Until => Math.Max(Start + Window, Last + 2);

        internal void Loss(double now, int cost)
        {
            Lost++;
            Needed += cost;

            if (now < Start + Window)
            {
                Lost8++;
                Needed8 += cost;
            }
        }

        internal void Payment(double now, int cost)
        {
            Paid += cost;

            if (now < Start + Window)
            {
                Paid8 += cost;
            }
        }
    }

    private readonly List<CRefillFront> _refillHistory = new();
    private readonly Dictionary<string, CRefillFront> _refillFronts = new();

    private CRefillFront RefillContact(string district)
    {
        double now = Now;

        if (!_refillFronts.TryGetValue(district, out CRefillFront front) || now >= front.Until)
        {
            front = new CRefillFront { Visit = _visit, Level = _level, Town = district, Start = now };
            _refillHistory.Add(front);
            _refillFronts[district] = front;
        }

        front.Last = now;
        return front;
    }

    private void SaveRefills()
    {
        double now = Now;
        StringBuilder rows = new("시작방문,시작레벨,소속정착지,시작초,관측초,8초완료,첫8초전사,첫8초충원필요액,첫8초실제충원비,첫8초초당필요액,첫8초초당실지출,전사,충원필요액,실제충원비,초당충원필요액,초당실제충원비,관측종료\r\n");

        foreach (CRefillFront front in _refillHistory)
        {
            double seconds = Math.Min(now, front.Until) - front.Start;
            bool complete = seconds >= CRefillFront.Window;
            rows.AppendFormat(Culture, "{0},{1},{2},{3:F3},{4:F3},{5},{6},{7},{8},{9},{10},{11},{12},{13},{14},{15},{16}\r\n",
                front.Visit, front.Level, Cell(front.Town), front.Start, seconds, complete ? 1 : 0,
                front.Lost8, front.Needed8, front.Paid8,
                complete ? Stamp(front.Needed8 / CRefillFront.Window) : "",
                complete ? Stamp(front.Paid8 / CRefillFront.Window) : "",
                front.Lost, front.Needed, front.Paid,
                seconds > 0 ? Stamp(front.Needed / seconds) : "",
                seconds > 0 ? Stamp(front.Paid / seconds) : "", now >= front.Until ? 1 : 0);
        }

        File.WriteAllText(Path.Combine(Folder, "refills.csv"), rows.ToString(), Utf8);
    }

    private readonly List<COffensive> _offensives = new();
    private readonly List<CBattle> _battles = new();
    private readonly Dictionary<(int, int), CBattle> _bossLog = new();
    private readonly Dictionary<string, CDistrict> _districts = new();
    private int _aliveEnemies;

    internal void BeginOffensive(int level, List<Transform> entries, int count, float westWidth)
    {
        List<string> routes = new();

        for (int i = 0; i < count; i++)
        {
            routes.Add(CEnemyWaveSpawner.Direction(entries[i]));
        }

        _offensives.Add(new COffensive
        {
            Level = level, WestWidth = westWidth, Start = Now, Routes = string.Join(" · ", routes), MapPeak = _aliveEnemies
        });
    }

    internal void TrackEnemy(CUnitManager unit, string direction, bool boss = false)
    {
        if (_offensives.Count == 0)
        {
            return;
        }

        unit.SpawnShrineLevel = _shrine.Level;
        unit.OffensiveId = _offensives.Count;
        COffensive wave = _offensives[unit.OffensiveId - 1];
        wave.Count++;
        wave.Peak = Math.Max(wave.Peak, ++wave.Alive);
        wave.MapPeak = Math.Max(wave.MapPeak, ++_aliveEnemies);

        unit.OffensiveRoute = direction;

        if (!wave.Contacts.TryGetValue(direction, out CContact contact))
        {
            if (!_routeClocks.TryGetValue(direction, out CRouteClock clock))
            {
                clock = new CRouteClock();
                _routeClocks.Add(direction, clock);
            }
            contact = new CContact { Clock = clock };
            wave.Contacts.Add(direction, contact);
        }

        if (!boss)
        {
            contact.Count++;
            StartParticipation(unit, wave.Level, contact.Participation);
        }
        else
        {
            CBattle battle = new()
            {
                Id = unit.OffensiveId, Name = unit.Definition.DisplayName, Start = Now, Direction = direction, Front = contact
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

    internal enum ERetarget { Unit, Guards, Tower }

    internal void Retarget(CUnitManager previous, ERetarget kind)
    {
        if (Route(previous) is not CContact front)
        {
            return;
        }

        switch (kind)
        {
            case ERetarget.Unit: front.UnitChanges++; break;
            case ERetarget.Guards: front.GuardChanges++; break;
            case ERetarget.Tower: front.TowerChanges++; break;
        }
    }

    internal void AllyAttack(CUnitManager shooter, CUnitManager target)
    {
        if (Route(target) is not CContact front)
        {
            return;
        }

        front.AllyShots++;

        if (!_bossLog.TryGetValue((target.GetInstanceID(), target.SpawnVersion), out CBattle boss))
        {
            return;
        }

        front.BossShots++;
        boss.Shots++;
        bool repeat = !boss.Shooters.Add((shooter.GetInstanceID(), shooter.SpawnVersion));
        Vector3 origin = shooter.transform.position;
        float squared = CNavigationScheduler.PlanarDistanceSquared(origin, target.transform.position);

        if (!CPathableGridHandler.HasInstance ||
            CPathableGridHandler.Instance.Navigation?.CombatSearch.FindCloser(origin, target.TeamId, squared, squared, 0, true) == null)
        {
            return;
        }

        front.CloserShots++;
        boss.CloserShots++;

        if (repeat)
        {
            front.RepeatShots++;
            boss.RepeatShots++;
        }
    }

    internal void FirstAttack(CUnitManager unit, string target)
    {
        if (Participant(unit) is CParticipation row && row.Attack < 0)
        {
            row.Attack = Now;
            row.Totals.AllAttacked++;
            if (row.Melee)
            {
                row.Totals.Attacked++;
            }
        }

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
        if (_participants.Remove((unit.GetInstanceID(), unit.SpawnVersion), out CParticipation row))
        {
            if (row.Melee && !unit.IsAlive)
            {
                row.Totals.BeforeAttack += row.Attack < 0 ? 1 : 0;
                if (row.Entry >= 0)
                {
                    row.Totals.EnteredDeaths++;
                    row.Totals.Exposure += Now - row.Entry;
                }
            }

            WriteParticipation(_finishedEnemies, row, Now, unit.IsAlive ? "이탈" : "전사");
        }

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
        EnemyImpact(attacker, damage, post: true);
        Combat(town?.Name);

        if (town != null && damage > 0)
        {
            RefillContact(town.Name);
        }

        if (attacker != null && attacker.OffensiveId > 0 && attacker.OffensiveId <= _offensives.Count)
        {
            _offensives[attacker.OffensiveId - 1].Damage += damage;
            if (damage > 0 && Route(attacker) is CContact front)
            {
                front.PostLoss += damage;
                front.Clock.Touch(Now);
            }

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

        CRecruitmentBuilding home = ally != null ? ally.Stats.Home : null;
        CSettlement supply = home != null ? home.Settlement : town;

        if (supply != null)
        {
            RefillContact(supply.Name);
        }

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

    private int _unassignedRefills;

    // Count overlapping waves on one approach only once. Each hit opens a two-second window.
    private sealed class CRouteClock
    {
        private double _until, _duration;

        internal void Touch(double now)
        {
            _duration += now + 2 - Math.Max(now, _until);
            _until = now + 2;
        }

        internal double Seconds(double now) => Math.Max(0, _duration - Math.Max(0, _until - now));
    }

    private readonly Dictionary<string, CRouteClock> _routeClocks = new();

    private sealed class CRouteSummary
    {
        internal int Waves, Count, Fired, Effective, Melee, MeleeFired, MeleeEffective;
        internal int Paid, Needed, Attackers, Targets, Peak;
        internal double Loss, Top, Posts;

        internal void Include(CContact front)
        {
            CParticipationTotals p = front.Participation;
            Waves++;
            Count += front.Count;
            Fired += p.AllAttacked;
            Effective += p.AllEffective;
            Melee += p.Melee;
            MeleeFired += p.Attacked;
            MeleeEffective += p.Effective;
            Paid += front.Paid;
            Needed += front.Needed;
            Loss += front.Loss;
            Top += front.TopLoss;
            Posts += front.PostLoss;
            Attackers += front.Attackers;
            Targets += front.Targets;
            Peak = Math.Max(Peak, front.PeakFocus);
        }
    }

    private void SaveDirections(double now)
    {
        Dictionary<string, CRouteSummary> totals = new();
        foreach (COffensive wave in _offensives)
        {
            foreach (var pair in wave.Contacts)
            {
                if (!totals.TryGetValue(pair.Key, out CRouteSummary total))
                {
                    total = new CRouteSummary();
                    totals.Add(pair.Key, total);
                }
                total.Include(pair.Value);
            }
        }
        if (_unassignedRefills > 0)
        {
            totals["미귀속"] = new CRouteSummary { Paid = _unassignedRefills };
        }

        StringBuilder rows = new("방면,공세수,일반적수,공격실행인원,공격참여율,유효타인원,유효타비율,근접수,근접공격참여율,근접유효타비율,원거리수,원거리공격참여율,원거리유효타비율,아군유닛피해,공세별최대피해대상합,피해집중도,전초기지피해,동시조준평균,동시조준최대,충원필요액,실제충원비,게임초,게임분당충원비,피격관측초,피격분당충원비\r\n");
        foreach (var pair in totals)
        {
            CRouteSummary t = pair.Value;
            int ranged = t.Count - t.Melee;
            double seconds = _routeClocks.TryGetValue(pair.Key, out CRouteClock clock) ? clock.Seconds(now) : 0;
            rows.AppendFormat(Culture, "{0},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10},{11},{12},",
                Cell(pair.Key), t.Waves, t.Count, t.Fired, Average(t.Fired, t.Count), t.Effective, Average(t.Effective, t.Count),
                t.Melee, Average(t.MeleeFired, t.Melee), Average(t.MeleeEffective, t.Melee), ranged,
                Average(t.Fired - t.MeleeFired, ranged), Average(t.Effective - t.MeleeEffective, ranged));
            rows.AppendFormat(Culture, "{0:F3},{1:F3},{2},{3:F3},{4},{5},{6},{7},{8:F3},{9},{10:F3},{11}\r\n",
                t.Loss, t.Top, t.Loss > 0 ? Stamp(t.Top / t.Loss) : "", t.Posts, Average(t.Attackers, t.Targets), t.Peak,
                t.Needed, t.Paid, now, now > 0 ? Stamp(60d * t.Paid / now) : "", seconds,
                seconds > 0 ? Stamp(60d * t.Paid / seconds) : "");
        }
        File.WriteAllText(Path.Combine(Folder, "directions.csv"), rows.ToString(), Utf8);
    }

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
        rows.Clear().Append("공세,레벨,방면,공세시작초,일반적수,일반첫피격시각초,일반첫공격시각초,첫공격대상,아군유닛피해,아군전사,아군첫피해시각초,첫피해후5초DPS,첫피해후10초DPS,동시조준평균,동시조준최대,표적표본수,근접수,근접공격실행수,근접유효타인원,근접유효타비율,근접공격전전사,근접진입후전사수,근접진입후평균전사초,근접받은실피해,원거리받은실피해,근접준실피해,원거리준실피해,아군유닛공격수,보스공격수,보스공격비율,근접적이더가까운보스공격수,근접적이더가까운보스공격비율,근접적이더가까운보스재공격수,유닛표적전환,주둔병공유표적전환,전초기지표적전환,공격실행인원,공격참여율,유효타인원,유효타비율,원거리공격참여율,원거리유효타비율,최대단일대상피해,피해집중도,전초기지피해,충원필요액,실제충원비,서쪽설정폭m\r\n");

        for (int i = 0; i < _offensives.Count; i++)
        {
            COffensive wave = _offensives[i];

            foreach (KeyValuePair<string, CContact> route in wave.Contacts)
            {
                CContact c = route.Value;
                rows.AppendFormat(Culture, "{0},{1},{2},{3:F3},{4},{5},{6},{7},{8:F3},{9},{10},{11},{12},{13},{14},{15}",
                    i + 1, wave.Level, Cell(route.Key), wave.Start, c.Count, Stamp(c.Hit), Stamp(c.Fire), Cell(c.Target),
                    c.Loss, c.Deaths, Stamp(c.ContactAt),
                    c.ContactAt >= 0 && now - c.ContactAt >= 5 ? Stamp(c.Five / 5) : "",
                    c.ContactAt >= 0 && now - c.ContactAt >= 10 ? Stamp(c.Ten / 10) : "",
                    Average(c.Attackers, c.Targets), c.PeakFocus, c.Targets);
                c.Participation.AppendTo(rows);
                rows.AppendFormat(Culture, ",{0},{1},{2},{3},{4},{5},{6},{7},{8}",
                    c.AllyShots, c.BossShots, Average(c.BossShots, c.AllyShots), c.CloserShots,
                    Average(c.CloserShots, c.BossShots), c.RepeatShots, c.UnitChanges, c.GuardChanges, c.TowerChanges);
                CParticipationTotals p = c.Participation;
                int ranged = c.Count - p.Melee;
                rows.AppendFormat(Culture, ",{0},{1},{2},{3},{4},{5},{6:F3},{7},{8:F3},{9},{10},{11}\r\n",
                    p.AllAttacked, Average(p.AllAttacked, c.Count), p.AllEffective, Average(p.AllEffective, c.Count),
                    Average(p.AllAttacked - p.Attacked, ranged), Average(p.AllEffective - p.Effective, ranged),
                    c.TopLoss, c.Loss > 0 ? Stamp(c.TopLoss / c.Loss) : "", c.PostLoss, c.Needed, c.Paid,
                    route.Key == "서쪽" ? Stamp(wave.WestWidth) : "");
            }
        }

        File.WriteAllText(Path.Combine(Folder, "fronts.csv"), rows.ToString(), Utf8);
        SaveDirections(now);
        rows.Clear().Append("공세,보스,방면,등장초,첫피격까지초,첫피격부터처치초,직접피해대장수,대장,결과,출발시각초,첫피격시각초,첫공격시각초,첫공격대상,이동거리m,접촉전정체초,대장피해,부하피해,전초기지피해기여,기타피해,전초기지에준피해,최장무피격초,동일방면생존일반적평균,동일방면생존일반적최대,표본수,동일공세방면아군유닛공격수,보스공격수,보스공격비율,근접적이더가까운보스공격수,근접적이더가까운보스공격비율,근접적이더가까운보스재공격수,선공포함교전초\r\n");

        foreach (CBattle boss in _battles)
        {
            string wait = boss.First < 0 ? "" : (boss.First - boss.Start).ToString("F3", Culture);
            string duration = boss.First < 0 || boss.Result != "처치" ? "" : (boss.End - boss.First).ToString("F3", Culture);
            rows.AppendFormat(Culture, "{0},{1},{2},{3:F3},{4},{5},{6},{7},{8},{9},{10},{11},{12},{13:F3},{14:F3},{15:F3},{16:F3},{17:F3},{18:F3},{19:F3},{20},{21},{22},{23}",
                boss.Id, Cell(boss.Name), Cell(boss.Direction), boss.Start, wait, duration, boss.Leaders.Count,
                Cell(string.Join(" · ", boss.Leaders)), boss.Result ?? result,
                Stamp(boss.Released), Stamp(boss.First), Stamp(boss.Fire), Cell(boss.Target), boss.Distance, boss.Stalled,
                boss.LeaderDamage, boss.SupportDamage, boss.TowerDamage, boss.OtherDamage, boss.PostDamage,
                boss.LastHit < 0 ? "" : Stamp(Math.Max(boss.Gap, (boss.Result == null ? now : boss.End) - boss.LastHit)),
                Average(boss.RegularTotal, boss.Samples), boss.RegularPeak, boss.Samples);
            double contact = boss.Fire < 0 ? boss.First : boss.First < 0 ? boss.Fire : Math.Min(boss.Fire, boss.First);
            rows.AppendFormat(Culture, ",{0},{1},{2},{3},{4},{5},{6}\r\n",
                boss.Front.AllyShots, boss.Shots, Average(boss.Shots, boss.Front.AllyShots), boss.CloserShots,
                Average(boss.CloserShots, boss.Shots), boss.RepeatShots,
                contact >= 0 && boss.Result == "처치" ? Stamp(boss.End - contact) : "");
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
