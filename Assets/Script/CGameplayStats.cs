using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

// One recorder per battle wallet. No Unity objects are retained for individual units.
internal sealed partial class CGameplayStats
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    private static readonly UTF8Encoding Utf8 = new(true);
    private readonly CCarrotWallet _wallet;
    private readonly CCarrotShrine _shrine;
    private readonly StringBuilder _events = new();
    private readonly Dictionary<(string metric, string subject), double> _counts = new();
    private readonly StringBuilder _levels = new("방문,레벨,시작초,체류초,첫강화가능초,강화가능누적초,보스잠금초,잔액0초,운영중단초,시작잔액,생산,보상,환불,디버그,지출,종료잔액,최대잔액,진척도,필요량,적처치,부하전사,대장전사,결과\r\n");
    private readonly StringBuilder _totals = new("방문,레벨,지표,대상,값\r\n");
    private double _start, _entered, _last, _nextSave, _ready, _locked, _empty, _suspended, _firstReady = -1;
    private int _visit, _level, _initial, _peak, _killed, _lost, _fallen;
    private long _production, _reward, _refund, _debug, _spent;
    private bool _header = true;
    private readonly CVillageConstruction _village;
    private readonly System.Diagnostics.Stopwatch _realClock = System.Diagnostics.Stopwatch.StartNew();
    private bool _assisted;
    internal static CGameplayStats Active { get; private set; }
    internal string Folder { get; private set; }
    // The Editor resets Time before OnDisable when leaving play mode.
    internal double Now => Math.Max(_last, Time.timeAsDouble - _start);
    private double _combatUntil;
    private readonly int[] _rates = new int[7];

    internal void ClearRates() => Array.Clear(_rates, 0, _rates.Length);
    internal void Rate(int index, int amount) => _rates[index] += amount;

    internal void Operations(SOSettlementRules rules, double dt)
    {
        for (int i = 0; i < _rates.Length; i++)
        {
            if (_rates[i] > 0)
            {
                Add("정책 발생비용", rules.Policy(i).Name, _rates[i] * dt);
            }
        }
    }



    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        Active = null;
    }

    internal CGameplayStats(CCarrotWallet wallet)
    {
        _wallet = wallet;
        _shrine = wallet.Shrine;
        _village = wallet.GetComponent<CVillageConstruction>();
        _start = Time.timeAsDouble;
        _events.Append("게임초,실제초,방문,레벨,사건,대상,수량,잔액,진척도\r\n");
        try
        {
            Folder = Path.Combine(Application.persistentDataPath, "GameplayStats",
                DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", Culture) + "_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(Folder);
            Active = this;
            Begin();
            Record("시작", Application.version);
            Save();
            Debug.Log("[GameplayStats] " + Folder);
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    private void Begin()
    {
        _visit++;
        _level = _shrine.Level;
        _initial = _peak = _wallet.Balance;
        _entered = _last = Now;
        _ready = _locked = _empty = _suspended = 0;
        _firstReady = -1;
        _production = _reward = _refund = _debug = _spent = 0;
        _killed = _lost = _fallen = 0;
        _counts.Clear();
        _lastSample = _entered;
        _paidRefills = _replacementValue = _occupiedSeconds = _capacitySeconds = 0;
        _firstSquadContact.Clear();
    }

    internal void Tick()
    {
        double now = Now;
        SamplePressure(now);
        SampleLeaders(now);
        double dt = Math.Max(0, now - _last);
        if (_combatUntil > _last)
        {
            Add("교전초", "피해 후 2초", Math.Min(now, _combatUntil) - _last);
        }

        _last = now;

        if (_shrine.Ready)
        {
            _ready += dt;

            if (_firstReady < 0)
            {
                _firstReady = now;
                Record("강화 가능");
            }
        }

        if (_shrine.BossActive)
        {
            _locked += dt;
        }

        if (_wallet.Balance == 0)
        {
            _empty += dt;
        }

        if (_village != null && _village.PlannedExpense > 0 && _wallet.Expense == 0)
        {
            _suspended += dt;
        }

        if (_shrine.Cleared)
        {
            Finish("클리어");
        }
        else if (Time.unscaledTimeAsDouble >= _nextSave)
        {
            Save();
        }
    }

    private static string Cell(string value)
    {
        return "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";
    }

    internal void Record(string kind, string subject = "", int amount = 1)
    {
        if (kind == "디버그" || subject == "디버그")
        {
            _assisted = true;
        }

        _events.AppendFormat(Culture, "{0:F3},{8:F3},{1},{2},{3},{4},{5},{6},{7}\r\n",
            Now, _visit, _level, Cell(kind), Cell(subject), amount, _wallet.Balance, _shrine.Progress, _realClock.Elapsed.TotalSeconds);
        Add(kind, subject, 1);
    }

    internal void Add(string metric, string subject, double value)
    {
        (string, string) key = (metric, subject);
        _counts.TryGetValue(key, out double previous);
        _counts[key] = previous + value;
    }

    internal void Money(int delta, string kind)
    {
        _peak = Math.Max(_peak, _wallet.Balance);

        if (delta < 0)
        {
            _spent -= delta;
            Add("지출", kind, -delta);
        }
        else if (kind == "생산")
        {
            _production += delta;
        }
        else if (kind == "보상")
        {
            _reward += delta;
        }
        else if (kind == "디버그")
        {
            _debug += delta;
        }
        else
        {
            _refund += delta;
        }

        if (kind != "생산" && kind != "정책")
        {
            Record("잔액 변동", kind, delta);
        }
    }

    internal void Hit(CUnitManager unit, CUnitManager source, float loss, bool post, CSettlement town, CUnitManager sharedSource = null)
    {
        if (unit.Role == EUnitNavigationRole.Leader && source != null && source.Role == EUnitNavigationRole.Enemy)
        {
            LeaderContact(unit);
        }

        if (loss > 0)
        {
            TrackHit(unit, source, town, loss, post);

            if (unit.Role != EUnitNavigationRole.Enemy && (source ?? sharedSource) is CUnitManager origin &&
                Route(origin) is CContact contact)
            {
                contact.RecordLoss(Now, loss, !unit.Health.IsAlive);
            }

        }
        if (unit.Role == EUnitNavigationRole.Leader && unit.Definition != null)
        {
            bool inside = CRecruitmentBuilding.InClinic(unit);
            Add(inside ? "의료소 안 피해" : "의료소 밖 피해", unit.Definition.DisplayName, loss);

            if (!unit.Health.IsAlive && unit.Stats.Home is CRecruitmentBuilding hall)
            {
                Add(inside ? "의료소 안 전사" : "의료소 밖 전사", unit.Definition.DisplayName, 1);
                LeaderFell(unit, hall, inside);
            }
        }

        string victim = unit.Definition != null ? unit.Definition.DisplayName : "기타";
        string attacker = post ? "전초기지" : source != null && source.Definition != null ? source.Definition.DisplayName : "기타·분담";
        Add("받은 피해", victim, loss);
        Add("가한 피해", attacker, loss);

        if (unit.Health.IsAlive)
        {
            return;
        }

        if (unit.Role == EUnitNavigationRole.Enemy)
        {
            EnemyGone(unit);
            _killed++;
            Add("적 처치", attacker, 1);
            Add("적 사망", victim, 1);
        }
        else if (unit.Role == EUnitNavigationRole.Leader)
        {
            _fallen++;
            Record("대장 전사", victim);
        }
        else
        {
            _lost++;

            if (unit.Stats.Home is CRecruitmentBuilding home && home.IsHouse)
            {
                _replacementValue += home.RefillCost;
            }

            Add("부하 전사", victim, 1);
        }
    }

    internal void Leave(string result)
    {
        Tick();
        Record(result);
        _levels.Append(Row(result));
        AppendCounts(_totals);
    }

    internal void Enter()
    {
        Begin();
        Record("진입");
        Save();
    }

    private string Row(string result)
    {
        return string.Format(Culture, "{0},{1},{2:F3},{3:F3},{4:F3},{5:F3},{6:F3},{7:F3},{8:F3},{9},{10},{11},{12},{13},{14},{15},{16},{17},{18},{19},{20},{21},{22}\r\n",
            _visit, _level, _entered, Now - _entered, _firstReady, _ready, _locked, _empty, _suspended, _initial,
            _production, _reward, _refund, _debug, _spent, _wallet.Balance, _peak, _shrine.Progress, _shrine.Required,
            _killed, _lost, _fallen, result);
    }

    private void AppendCounts(StringBuilder rows)
    {
        // Save may run repeatedly during a visit. Derived rates must not accumulate.
        double seconds = Now - _entered;

        if (seconds > 0)
        {
            _counts[("초당 실제 충원비", "레벨 체류")] = _paidRefills / seconds;
            _counts[("분당 부하 전사", "레벨 체류")] = 60 * _lost / seconds;
            _counts[("초당 전사자 환산 비용", "전사 시 소속 주택")] = _replacementValue / seconds;
        }

        if (_killed > 0)
        {
            _counts[("적 처치당 충원비", "레벨 체류")] = _paidRefills / _killed;
        }

        if (_capacitySeconds > 0)
        {
            _counts[("교전 정원 충족률 (%)", "대장 부대")] = 100 * _occupiedSeconds / _capacitySeconds;
        }

        foreach (KeyValuePair<(string metric, string subject), double> item in _counts)
        {
            rows.AppendFormat(Culture, "{0},{1},{2},{3},{4:F3}\r\n", _visit, _level, Cell(item.Key.metric), Cell(item.Key.subject), item.Value);
        }
    }

    private readonly Dictionary<(int id, int version), (string from, string to)> _supports = new();
    private readonly StringBuilder _supportDeaths = new("게임초,방문,레벨,출발,목적지,X,Z\r\n");

    internal void BeginSupport(CUnitManager unit, CSettlement from, CSettlement to)
    {
        _supports[(unit.GetInstanceID(), unit.SpawnVersion)] = (from.Name, to.Name);
    }

    internal void EndSupport(CUnitManager unit, int version)
    {
        if (unit != null)
        {
            _supports.Remove((unit.GetInstanceID(), version));
        }
    }

    internal void Recruit(CUnitManager unit, CSettlement town, bool refill, int cost)
    {
        unit.Health.PaidSlotReplacement = refill;
        Add(refill ? "정착지 재충원" : "정착지 첫 입주", town.Name, 1);

        if (refill)
        {
            _paidRefills += cost;
            Add("정착지 충원비", town.Name, cost);

            if (town.Disabled)
            {
                Add("파손 중 재충원", town.Name, 1);
                Add("파손 중 충원비", town.Name, cost);
            }
        }
    }

    internal void SupportDeath(CUnitManager unit, double age, bool refill)
    {
        string name = unit.Stats.Home != null ? unit.Stats.Home.Settlement.Name : "무주택";
        Add("정착지 부하 전사", name, 1);

        if (refill && age <= 10)
        {
            Add("재충원 10초 이내 전사", name, 1);

            if (age <= 5)
            {
                Add("재충원 5초 이내 전사", name, 1);
            }
        }

        (int, int) key = (unit.GetInstanceID(), unit.SpawnVersion);

        if (_supports.TryGetValue(key, out (string from, string to) route))
        {
            _supports.Remove(key);
            Vector3 point = unit.transform.position;
            Add("지원 이동 중 전사", route.to, 1);
            _supportDeaths.AppendFormat(Culture, "{0:F3},{1},{2},{3},{4},{5:F2},{6:F2}\r\n",
                Now, _visit, _level, Cell(route.from), Cell(route.to), point.x, point.z);
        }
    }

    internal void DistrictOperations(List<CSettlement> towns, bool suspended, double dt)
    {
        foreach (CSettlement town in towns)
        {
            if (town.LostIncomeRate > 0)
            {
                Add("자생지 생산 손실", town.Name, town.LostIncomeRate * dt);
            }

            bool ruined = false, missing = false, poor = false;

            for (int i = 0; i < town.Budget.Length; i++)
            {
                if (town.Budget[i] <= 0)
                {
                    continue;
                }

                if (town.Allows(i))
                {
                    poor |= suspended;
                }
                else if (town.Disabled && (i == 3 || i == 5))
                {
                    ruined = true;
                }
                else
                {
                    missing = true;
                }
            }

            // Count each reason once per town per tick, even with multiple stopped policies.
            if (ruined || missing || poor)
            {
                Add("일부 정책 중단초", town.Name, dt);
            }

            if (ruined)
            {
                Add("정책 중단초 · 탑 파손", town.Name, dt);
            }

            if (missing)
            {
                Add("정책 중단초 · 시설 없음", town.Name, dt);
            }

            if (poor)
            {
                Add("정책 중단초 · 잔액 부족", town.Name, dt);
            }
        }
    }

    private sealed class CFall
    {
        internal string Name, Town;
        internal int Visit, Level, Squad, Capacity, Ready, Incoming, Joining, ReturnSquad;
        internal bool Covered, PostActive;
        internal double Death, Broken = -1, Return = -1, Contact = -1;
    }

    private readonly List<CFall> _falls = new();
    private readonly Dictionary<int, CFall> _latest = new();
    private readonly Dictionary<(int, int), double> _leaderCombat = new();
    private double _lastSample;
    private double _paidRefills, _replacementValue, _occupiedSeconds, _capacitySeconds;
    private readonly Dictionary<(int id, int version), double> _firstSquadContact = new();

    private void LeaderFell(CUnitManager leader, CRecruitmentBuilding hall, bool inside)
    {
        hall.CountReserves(out int ready, out int incoming, out int joining);
        CFall fall = new()
        {
            Name = leader.Definition.DisplayName, Town = hall.Settlement.Name,
            Visit = _visit, Level = _level, Death = Now, Covered = inside,
            Squad = leader.LivingSquad(), Capacity = leader.SupportCapacity,
            Ready = ready, Incoming = incoming, Joining = joining,
            PostActive = hall.Settlement.Outpost != null && !hall.Settlement.Disabled
        };
        _falls.Add(fall);
        _latest[hall.GetInstanceID()] = fall;
        _leaderCombat.Remove((leader.GetInstanceID(), leader.SpawnVersion));
    }

    internal void PostLost(CRecruitmentBuilding post)
    {
        foreach (CFall fall in _latest.Values)
        {
            if (fall.Town == post.Settlement.Name && fall.PostActive && fall.Broken < 0 && fall.Return < 0)
            {
                fall.Broken = Now;
            }
        }
    }

    internal void LeaderReturned(CUnitManager leader)
    {
        if (leader.Stats.Home != null && _latest.TryGetValue(leader.Stats.Home.GetInstanceID(), out CFall fall))
        {
            fall.Return = Now;
        }
    }

    internal void LeaderContact(CUnitManager leader)
    {
        _leaderCombat[(leader.GetInstanceID(), leader.SpawnVersion)] = Now + 2;

        if (leader.Stats.Home != null && _latest.TryGetValue(leader.Stats.Home.GetInstanceID(), out CFall fall) &&
            fall.Return >= 0 && fall.Contact < 0)
        {
            fall.Contact = Now;
            fall.ReturnSquad = leader.LivingSquad();
        }
    }

    private void SampleLeaders(double now)
    {
        if (_village == null || now - _lastSample < .25)
        {
            return;
        }

        double elapsed = now - _lastSample;
        _lastSample = now;

        foreach (CRecruitmentBuilding hall in _village.Buildings)
        {
            if (hall != null && hall.LiveBoss is CUnitManager leader &&
                _leaderCombat.TryGetValue((leader.GetInstanceID(), leader.SpawnVersion), out double until) && now <= until)
            {
                int living = leader.LivingSquad();
                _occupiedSeconds += living * elapsed;
                _capacitySeconds += leader.SupportCapacity * elapsed;
                (int id, int version) key = (leader.GetInstanceID(), leader.SpawnVersion);

                if (living > 0 && !_firstSquadContact.ContainsKey(key))
                {
                    _firstSquadContact[key] = now;
                }
                else if (living == 0 && _firstSquadContact.TryGetValue(key, out double first) && first >= 0)
                {
                    Record("첫 교전 후 부하 전멸(ms)", leader.Definition.DisplayName, (int)Math.Round((now - first) * 1000));
                    _firstSquadContact[key] = -1;
                }

                Add(CRecruitmentBuilding.InClinic(leader) ? "의료소 안 교전초" : "의료소 밖 교전초",
                    leader.Definition.DisplayName, elapsed);
            }
        }
    }

    private void SaveLine()
    {
        StringBuilder rows = new("전사초,방문,레벨,대장,정착지,의료소안,부대인원,정원,가용예비대,외부지원이동,지역합류중,전초기지활성,부활전파손까지초,부활초,부활후재교전까지초,재교전인원\r\n");

        foreach (CFall fall in _falls)
        {
            rows.AppendFormat(Culture, "{0:F3},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10},{11},{12},{13},{14},{15}\r\n",
                fall.Death, fall.Visit, fall.Level, Cell(fall.Name), Cell(fall.Town), fall.Covered ? 1 : 0,
                fall.Squad, fall.Capacity, fall.Ready, fall.Incoming, fall.Joining, fall.PostActive ? 1 : 0,
                Stamp(fall.Broken - fall.Death), Stamp(fall.Return), fall.Contact < 0 ? "" : Stamp(fall.Contact - fall.Return),
                fall.Contact < 0 ? "" : fall.ReturnSquad.ToString(Culture));
        }

        File.WriteAllText(Path.Combine(Folder, "leader_falls.csv"), rows.ToString(), Utf8);
    }

    private readonly List<CPostStats> _posts = new();

    internal sealed class CPostStats
    {
        internal string Name, Direction;
        internal float X, Z;
        internal int Ruins, Completed, RapidLosses, Cancelled;
        internal double CombatRepair, PeaceRepair, HitRepair, EmergencyRepair;
        internal double DownSince = -1, LastRestore = -1, Downtime, UnsafeWait, PoorWait;

        internal void Ruined(double now)
        {
            Ruins++;
            DownSince = now;

            if (LastRestore >= 0 && now - LastRestore <= 30)
            {
                RapidLosses++;
            }
        }

        internal void Restored(double now)
        {
            Completed++;
            Downtime += now - DownSince;
            DownSince = -1;
            LastRestore = now;
        }
    }

    internal CPostStats RegisterPost(CSettlement town, Vector3 point)
    {
        Vector3 offset = point - _village.ShrineCenter;
        string direction = Mathf.Abs(offset.x) > Mathf.Abs(offset.z)
            ? (offset.x < 0 ? "동쪽" : "서쪽") : (offset.z < 0 ? "북쪽" : "남쪽");
        CPostStats post = new() { Name = $"{town.Name} #{town.Posts.Count}", X = point.x, Z = point.z, Direction = direction };
        _posts.Add(post);
        return post;
    }

    private void SavePosts()
    {
        StringBuilder rows = new("전초기지,파손횟수,복구완료,복구취소,복구후30초내재파손,파손지속초,복구조건미충족초,적근접대기초,잔액부족대기초,교전중수리량,교전중직접피격수리량,비전투수리량,긴급보수량,X,Z,신단기준방위\r\n");
        double now = Now;

        foreach (CPostStats post in _posts)
        {
            double down = post.Downtime + (post.DownSince >= 0 ? now - post.DownSince : 0);
            rows.AppendFormat(Culture, "{0},{1},{2},{3},{4},{5:F3},{6:F3},{7:F3},{8:F3},{9:F3},{10:F3},{11:F3},{12:F3},{13:F2},{14:F2},{15}\r\n",
                Cell(post.Name), post.Ruins, post.Completed, post.Cancelled, post.RapidLosses,
                down, post.UnsafeWait + post.PoorWait, post.UnsafeWait, post.PoorWait,
                post.CombatRepair, post.HitRepair, post.PeaceRepair, post.EmergencyRepair, post.X, post.Z, post.Direction);
        }

        File.WriteAllText(Path.Combine(Folder, "outposts.csv"), rows.ToString(), Utf8);
    }

    internal void Save(string result = "진행")
    {
        if (Active != this)
        {
            return;
        }

        try
        {
            SaveOffensives(result);
            SavePosts();
            SaveLine();
            File.WriteAllText(Path.Combine(Folder, "support_deaths.csv"), _supportDeaths.ToString(), Utf8);
            string events = Path.Combine(Folder, "events.csv");

            if (_header)
            {
                File.WriteAllText(events, _events.ToString(), Utf8);
                _header = false;
            }
            else if (_events.Length > 0)
            {
                File.AppendAllText(events, _events.ToString(), Utf8);
            }

            _events.Clear();
            StringBuilder rows = new(_totals.ToString());
            AppendCounts(rows);
            File.WriteAllText(Path.Combine(Folder, "metrics.csv"), rows.ToString(), Utf8);
            File.WriteAllText(Path.Combine(Folder, "levels.csv"), _levels.ToString() + Row(result), Utf8);
            string summary = string.Format(Culture, "게임초,실제초,방문수,현재레벨,디버그사용,결과\r\n{0:F3},{1:F3},{2},{3},{4},{5}\r\n",
                Now, _realClock.Elapsed.TotalSeconds, _visit, _level, _assisted ? 1 : 0, result);
            File.WriteAllText(Path.Combine(Folder, "session.csv"), summary, Utf8);
            _nextSave = Time.unscaledTimeAsDouble + 15;
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    internal void Finish(string result)
    {
        if (Active == this)
        {
            Record(result);
            Save(result);
            Active = null;
        }
    }

    private void Fail(Exception ex)
    {
        Active = null;
        Debug.LogWarning("[GameplayStats] 기록 중단 " + ex.Message);
    }
}

