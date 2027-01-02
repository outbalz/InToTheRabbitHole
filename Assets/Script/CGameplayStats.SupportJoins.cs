using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

internal sealed partial class CGameplayStats
{
    private sealed class CSupportJoin
    {
        internal WeakReference<CUnitManager> Unit;
        internal int Id, Version, Visit, Level;
        internal string From, To, Request, Squad = "";
        internal double Received, Assigned = -1;
        internal float Radius;
        internal double Broken = -1;
        internal CGuardDuty Duty;
        internal Vector3 Position;
    }

    private readonly Dictionary<(int, int), CSupportJoin> _joiningSupports = new();
    private readonly List<(int, int)> _finishedJoins = new();
    private readonly StringBuilder _joinRows = new("번호,방문,레벨,출발,목적지,요청,배정부대,소속변경시각,첫배정시각,결과,결과시각,합류소요초,합류전쓰러짐소요초,X,Z,판정거리m,주둔첫사격소요초,주둔중가한피해,합류전기지파손시각,주둔번호,주둔기여판정,합류전주둔사격횟수,합류전주둔전투참여초\r\n");
    private int _joinSerial;

    private sealed class CGuardWatch
    {
        internal WeakReference<CUnitManager> Unit;
        internal string Post, Assignment = "", Result = "관찰 중";
        internal double Start, Assigned = -1;
        internal int Join;
    }

    private readonly Dictionary<(int, int), CGuardWatch> _released = new();
    private readonly StringBuilder _guardRows = new("전초기지,지원번호,파손시각,첫재배정,재배정초,결과,파손후관찰초\r\n");

    // A support's journey ends on arrival. Its garrison duty can continue until release.
    private sealed class CGuardDuty
    {
        internal int Id, Join, Visit, Level, Shots;
        internal string Town, Post;
        internal double Start, Damage, FirstShot = -1, End = -1;
        private double _elapsed, _lastAction = -1;

        internal void Engage(double now)
        {
            _elapsed = CombatSeconds(now);
            _lastAction = now;
        }

        internal double CombatSeconds(double now)
        {
            double until = End < 0 ? now : End;
            return _elapsed + (_lastAction < 0 ? 0 : Math.Clamp(until - _lastAction, 0d, 2d));
        }
    }

    private int _dutySerial;
    private readonly Dictionary<(int, int), CGuardDuty> _guardDuties = new();
    private readonly StringBuilder _dutyRows = new("주둔번호,지원번호,시작방문,시작레벨,정착지,전초기지,시작시각,관찰종료시각,결과,주둔초,사격횟수,첫사격소요초,누적실피해,전투참여초\r\n");

    internal void BeginGuardDuty(CUnitManager unit, CRecruitmentBuilding post)
    {
        (int, int) key = (unit.GetInstanceID(), unit.SpawnVersion);
        CGuardDuty duty = new CGuardDuty
        {
            Id = ++_dutySerial, Visit = _visit, Level = _level, Start = Now,
            Town = post.Settlement.Name, Post = post.PostStats?.Name ?? post.Settlement.Name
        };
        _guardDuties.Add(key, duty);

        if (_joiningSupports.TryGetValue(key, out CSupportJoin row) && row.Duty == null)
        {
            row.Duty = duty;
            duty.Join = row.Id;
        }
    }

    internal void GuardShot(CUnitManager unit)
    {
        if (_guardDuties.TryGetValue((unit.GetInstanceID(), unit.SpawnVersion), out CGuardDuty duty))
        {
            double now = Now;

            if (duty.Shots++ == 0)
            {
                duty.FirstShot = now;
            }

            duty.Engage(now);
        }
    }

    private void GuardDamage(CUnitManager unit, float damage)
    {
        if (_guardDuties.TryGetValue((unit.GetInstanceID(), unit.SpawnVersion), out CGuardDuty duty))
        {
            duty.Damage += damage;
            duty.Engage(Now);
        }
    }

    internal void EndGuardDuty(CUnitManager unit, string result)
    {
        if (_guardDuties.Remove((unit.GetInstanceID(), unit.SpawnVersion), out CGuardDuty duty))
        {
            duty.End = Now;
            WriteDuty(_dutyRows, duty, result, duty.End);
        }
    }

    private static void WriteDuty(StringBuilder rows, CGuardDuty duty, string result, double now)
    {
        rows.AppendFormat(Culture, "{0},{1},{2},{3},{4},{5},{6:F3},{7:F3},{8},{9:F3},{10},{11},{12:F2},{13:F3}\r\n",
            duty.Id, duty.Join, duty.Visit, duty.Level, Cell(duty.Town), Cell(duty.Post), duty.Start, now, result,
            now - duty.Start, duty.Shots, Stamp(duty.FirstShot - duty.Start), duty.Damage, duty.CombatSeconds(now));
    }

    internal void GuardReleased(CUnitManager unit, CRecruitmentBuilding post)
    {
        (int, int) key = (unit.GetInstanceID(), unit.SpawnVersion);
        EndGuardWatch(unit, "다시 파손");
        CGuardWatch watch = new CGuardWatch
        {
            Unit = new WeakReference<CUnitManager>(unit), Post = post.PostStats?.Name ?? post.Settlement.Name, Start = Now
        };
        _released.Add(key, watch);

        if (_joiningSupports.TryGetValue(key, out CSupportJoin row) && row.Broken < 0)
        {
            row.Broken = Now;
            watch.Join = row.Id;
        }
    }

    internal void SampleReleasedGuards()
    {
        foreach (KeyValuePair<(int, int), CGuardWatch> pair in _released)
        {
            CGuardWatch watch = pair.Value;

            if (!watch.Unit.TryGetTarget(out CUnitManager unit) || unit == null ||
                unit.SpawnVersion != pair.Key.Item2 || !unit.isActiveAndEnabled)
            {
                watch.Result = "이탈";
                WriteGuard(_guardRows, watch);
                _finishedJoins.Add(pair.Key);
            }
            else if (watch.Assigned < 0)
            {
                watch.Assignment = unit.Leader != null ? "대장 부대" : unit.WaitingHall != null ? "대장 부활 대기" :
                    unit.AssignedOutpost == null ? "예비대" : unit.AssignedOutpost.IsRuined ? "파손 기지 잔류" : "주둔대";
                watch.Assigned = Now;
            }
        }

        foreach ((int, int) key in _finishedJoins)
        {
            _released.Remove(key);
        }

        _finishedJoins.Clear();
    }

    private void EndGuardWatch(CUnitManager unit, string result)
    {
        if (_released.Remove((unit.GetInstanceID(), unit.SpawnVersion), out CGuardWatch watch))
        {
            watch.Result = result;
            WriteGuard(_guardRows, watch);
        }
    }

    private void WriteGuard(StringBuilder rows, CGuardWatch watch)
    {
        rows.AppendFormat(Culture, "{0},{1},{2:F3},{3},{4},{5},{6:F3}\r\n", Cell(watch.Post),
            watch.Join, watch.Start, watch.Assignment, Stamp(watch.Assigned - watch.Start), watch.Result, Now - watch.Start);
    }

    internal void SupportReceived(CUnitManager unit, CSettlement from, CRecruitmentBuilding receiver, CRecruitmentBuilding target)
    {
        // Capture the handover before local dispatch can give a vacant house a squad.
        double now = Now;
        _joiningSupports[(unit.GetInstanceID(), unit.SpawnVersion)] = new CSupportJoin
        {
            Unit = new WeakReference<CUnitManager>(unit),
            Id = ++_joinSerial, Version = unit.SpawnVersion, Visit = _visit, Level = _level,
            From = from.Name, To = receiver.Settlement.Name,
            Request = target.IsHouse ? "주택 공석" : target.IsOutpost ? "주둔대" : "대장 부대",
            Assigned = target.IsHouse ? -1 : now, Received = now,
            Position = unit.transform.position, Radius = receiver.FrontLine?.Arrival ?? 5f
        };
    }

    private void SampleSupportJoins()
    {
        if (_joiningSupports.Count == 0)
        {
            return;
        }

        foreach (KeyValuePair<(int, int), CSupportJoin> pair in _joiningSupports)
        {
            CSupportJoin row = pair.Value;

            if (!row.Unit.TryGetTarget(out CUnitManager unit) || unit == null ||
                unit.SpawnVersion != row.Version || !unit.isActiveAndEnabled)
            {
                WriteJoin(_joinRows, row, "이탈", Now);
            }
            else if (!CheckArrival(row, unit))
            {
                continue;
            }

            _finishedJoins.Add(pair.Key);
        }

        foreach ((int, int) key in _finishedJoins)
        {
            _joiningSupports.Remove(key);
        }

        _finishedJoins.Clear();
    }

    private bool CheckArrival(CSupportJoin row, CUnitManager unit)
    {
        row.Position = unit.transform.position;
        CUnitManager leader = unit.Leader;
        CRecruitmentBuilding post = unit.AssignedOutpost;
        Vector3 goal;

        if (unit.IsSupportOf(leader))
        {
            row.Squad = leader.Definition.DisplayName;
            goal = leader.transform.position;
        }
        else if (post != null && !post.IsRuined)
        {
            row.Squad = "전초기지";
            goal = post.transform.position;
        }
        else
        {
            if (unit.WaitingHall != null)
            {
                row.Squad = "대장 부활 대기";

                if (row.Assigned < 0)
                {
                    row.Assigned = Now;
                }
            }

            return false;
        }

        if (row.Assigned < 0)
        {
            row.Assigned = Now;
        }

        // Sprint expiry and waiting at a hall do not establish physical arrival.
        if (CNavigationScheduler.PlanarDistanceSquared(row.Position, goal) > row.Radius * row.Radius)
        {
            return false;
        }

        double now = Now;
        Add("예비대 본대 합류", row.To, 1);
        Add("예비대 본대 합류초 합계", row.To, now - row.Received);
        WriteJoin(_joinRows, row, "합류", now);
        return true;
    }

    private void EndPendingJoin(CUnitManager unit, string result)
    {
        if (_joiningSupports.Count == 0 ||
            !_joiningSupports.Remove((unit.GetInstanceID(), unit.SpawnVersion), out CSupportJoin row))
        {
            return;
        }

        // A hit can occur between entering the arrival radius and the next LateUpdate.
        if (CheckArrival(row, unit))
        {
            return;
        }

        if (result == "쓰러짐")
        {
            result = row.Assigned < 0 ? "배정 전 쓰러짐" : "합류 전 쓰러짐";
            Add("예비대 " + result, row.To, 1);
        }

        WriteJoin(_joinRows, row, result, Now);
    }

    private static string Contribution(CGuardDuty duty, string result)
    {
        return result switch
        {
            "합류" => "정상 합류",
            "합류 전 쓰러짐" when duty.Damage > 0 => "합류 전 교전 기여 후 쓰러짐",
            "합류 전 쓰러짐" when duty.Shots > 0 => "사격 후 피해 없이 쓰러짐",
            "합류 전 쓰러짐" => "사격 전 쓰러짐",
            "합류 대기" => "합류 진행 중",
            _ => result
        };
    }

    private void WriteJoin(StringBuilder rows, CSupportJoin row, string result, double now)
    {
        rows.AppendFormat(Culture, "{0},{1},{2},{3},{4},{5},{6},{7:F3},{8},{9},{10},{11},{12},{13:F2},{14:F2},{15:F2},{16},{17:F2},{18},{19},{20},{21},{22:F3}\r\n",
            row.Id, row.Visit, row.Level, Cell(row.From), Cell(row.To), Cell(row.Request), Cell(row.Squad),
            row.Received, Stamp(row.Assigned), Cell(result), Stamp(now),
            result == "합류" ? Stamp(now - row.Received) : "",
            result == "합류 전 쓰러짐" ? Stamp(now - row.Received) : "",
            row.Position.x, row.Position.z, row.Radius, Stamp((row.Duty?.FirstShot ?? -1) - row.Received),
            row.Duty?.Damage ?? 0, Stamp(row.Broken), row.Duty?.Id, row.Duty == null ? "" : Contribution(row.Duty, result),
            row.Duty?.Shots, row.Duty?.CombatSeconds(now < 0 ? Now : now));
    }

    private void SaveSupportJoins(string result)
    {
        StringBuilder duties = new StringBuilder(_dutyRows.ToString());
        double now = Now;

        foreach (CGuardDuty duty in _guardDuties.Values)
        {
            WriteDuty(duties, duty, result == "진행" ? "주둔 중" : "관찰 종료", now);
        }

        File.WriteAllText(Path.Combine(Folder, "guard_duties.csv"), duties.ToString(), Utf8);
        StringBuilder guards = new StringBuilder(_guardRows.ToString());

        foreach (CGuardWatch watch in _released.Values)
        {
            WriteGuard(guards, watch);
        }

        File.WriteAllText(Path.Combine(Folder, "guard_reassignments.csv"), guards.ToString(), Utf8);
        StringBuilder rows = new StringBuilder(_joinRows.ToString());

        foreach (CSupportJoin row in _joiningSupports.Values)
        {
            string state = row.Assigned < 0 ? "배정 대기" : "합류 대기";
            WriteJoin(rows, row, result == "진행" ? state : "미합류 종료", result == "진행" ? -1 : Now);
        }

        File.WriteAllText(Path.Combine(Folder, "support_joins.csv"), rows.ToString(), Utf8);
    }
}
