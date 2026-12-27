using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

// A delayed effect retains its originating research and rank, never a pooled character.
internal readonly struct SStudyTag
{
    internal readonly string Leader, Id, Title;
    internal readonly int Rank;

    internal SStudyTag(CRecruitmentBuilding hall, int index)
    {
        Leader = hall.BossDefinition.DisplayName;
        CLeaderStudy node = hall.Node(index);
        Id = node.id;
        Title = node.title;
        Rank = hall.Rank(index);
    }

    internal SStudyTag(string leader, string group)
    {
        Leader = leader;
        Id = "복합";
        Title = group;
        Rank = 0;
    }
}

public sealed partial class CUnitStats
{
    private static SStudyTag Tag(CRecruitmentBuilding hall, int index)
    {
        return CGameplayStats.Active != null && hall != null && hall.BossDefinition != null && hall.Rank(index) > 0
            ? new SStudyTag(hall, index) : default;
    }

    private SStudyTag Tag(int index) => Tag(_hall, index);
    private SStudyTag Combined(string group) => _hall != null && _hall.BossDefinition != null && CGameplayStats.Active != null
        ? new SStudyTag(_hall.BossDefinition.DisplayName, group) : default;

    private SStudyTag[] _shieldTags;
    private SStudyTag _bandageTag, _arrivalTag, _lessonTag, _overloadTag, _coverTag;
}

internal sealed partial class CGameplayStats
{
    private sealed class CInvestment
    {
        internal int Count, Free;
        internal long Total, Common, Passive, Auto;
    }

    private sealed class CFirepower
    {
        internal int Level, Hits, Kills, Losses, Falls, Seconds, LastSecond = -1;
        internal double Leader, Squad, Boss, ShotBonus, Incoming;
        internal long Paid;
        internal double Contact, Until;

        // Union of two-second intervals after dealing or taking damage.
        internal void Touch(double now)
        {
            Contact += Math.Min(2, now + 2 - Until);
            Until = now + 2;
        }

        internal double Duration(double now) => Contact - Math.Max(0, Until - now);
    }

    private sealed class CContribution
    {
        internal int Level, Hits, Heals, Shields, Saves;
        internal double Damage, Boss, Healing, Excess, Granted, Used, Mitigated;
    }

    private readonly StringBuilder _purchases = new("게임초,실제초,방문,신단레벨,대장,정착지,대장관저레벨,방식,갈래,연구ID,연구명,완료단계,정가,적립사용,할인액,실결제,대장누적투자,결제후잔액,예약목표ID,방문내구매전부대피해,방문내구매전처치,방문내구매전교전초\r\n");
    private readonly Dictionary<string, CInvestment> _investments = new();
    private readonly Dictionary<(int visit, string leader), CFirepower> _firepower = new();
    private readonly Dictionary<(int visit, string leader, string id, string title, int rank), CContribution> _effects = new();

    private CInvestment Investment(string leader)
    {
        if (!_investments.TryGetValue(leader, out CInvestment row))
        {
            _investments.Add(leader, row = new CInvestment());
        }

        return row;
    }

    private CFirepower Firepower(string leader)
    {
        (int, string) key = (_visit, leader);

        if (!_firepower.TryGetValue(key, out CFirepower row))
        {
            _firepower.Add(key, row = new CFirepower { Level = _level });
        }

        return row;
    }

    internal void Purchased(CRecruitmentBuilding hall, int index, int paid, string mode)
    {
        string leader = hall.BossDefinition.DisplayName;
        CLeaderStudy node = hall.Node(index);
        CInvestment row = Investment(leader);
        row.Total += paid;
        row.Count++;
        row.Free += paid == 0 ? 1 : 0;
        int branch = index / 18;
        row.Common += branch == 0 ? paid : 0;
        row.Passive += branch == 1 ? paid : 0;
        row.Auto += branch == 2 ? paid : 0;
        CFirepower squad = Firepower(leader);
        squad.Paid += paid;
        int price = hall.Price(index);
        int credit = hall.Credit(index);
        _purchases.AppendFormat(Culture,
            "{0:F3},{1:F3},{2},{3},{4},{5},{6},{7},{8},{9},{10},{11},{12},{13},{14},{15},{16},{17},{18},{19:F3},{20},{21:F3}\r\n",
            Now, _realClock.Elapsed.TotalSeconds, _visit, _level, Cell(leader), Cell(hall.Settlement?.Name),
            hall.Level, Cell(mode), branch == 0 ? "공용" : branch == 1 ? "패시브" : "자동시전",
            Cell(node.id), Cell(node.title), hall.Rank(index) + 1, price, credit, price - credit - paid,
            paid, row.Total, _wallet.Balance, Cell(hall.Goal >= 0 ? hall.Node(hall.Goal).id : ""),
            squad.Leader + squad.Squad, squad.Kills, squad.Duration(Now));
    }

    private CContribution Effect(SStudyTag tag)
    {
        (int, string, string, string, int) key = (_visit, tag.Leader, tag.Id, tag.Title, tag.Rank);

        if (!_effects.TryGetValue(key, out CContribution row))
        {
            _effects.Add(key, row = new CContribution { Level = _level });
        }

        return row;
    }

    internal void StudyHealing(SStudyTag tag, float amount, float actual)
    {
        if (tag.Leader == null)
        {
            return;
        }

        CContribution row = Effect(tag);
        row.Heals++;
        row.Healing += actual;
        row.Excess += Math.Max(0, amount - actual);
    }

    internal void StudyShield(SStudyTag tag, float amount, bool used)
    {
        if (tag.Leader == null || amount <= 0)
        {
            return;
        }

        CContribution row = Effect(tag);

        if (used)
        {
            row.Used += amount;
        }
        else
        {
            row.Shields++;
            row.Granted += amount;
        }
    }

    internal void StudyReduced(SStudyTag tag, float amount)
    {
        if (tag.Leader != null && amount > 0)
        {
            Effect(tag).Mitigated += amount;
        }
    }

    internal void StudySaved(SStudyTag tag)
    {
        if (tag.Leader != null)
        {
            Effect(tag).Saves++;
        }
    }

    internal void SquadHit(CUnitManager target, CUnitManager source, float loss, SStudyTag tag, float shotShare)
    {
        bool enemy = target.Role == EUnitNavigationRole.Enemy;
        CUnitManager actor = enemy ? source : target;

        if (enemy && tag.Leader != null)
        {
            CContribution effect = Effect(tag);
            effect.Hits++;
            effect.Damage += loss;
            effect.Boss += target.Stats.Milestone ? loss : 0;
        }

        if (actor == null || actor.Role == EUnitNavigationRole.Enemy || actor.IsMedic)
        {
            return;
        }

        bool chief = actor.Role == EUnitNavigationRole.Leader;
        CUnitManager leader = chief ? actor : actor.Leader;

        if (leader == null || leader.Definition == null)
        {
            return;
        }

        CFirepower row = Firepower(leader.Definition.DisplayName);
        row.Touch(Now);

        if (!enemy)
        {
            row.Incoming += loss;
            row.Losses += !chief && !target.Health.IsAlive ? 1 : 0;
            row.Falls += chief && !target.Health.IsAlive ? 1 : 0;
            return;
        }

        row.Hits++;
        row.Kills += target.Health.IsAlive ? 0 : 1;
        row.Leader += chief ? loss : 0;
        row.Squad += chief ? 0 : loss;
        row.Boss += target.Stats.Milestone ? loss : 0;
        row.ShotBonus += loss * shotShare;
        int second = (int)Now;

        if (row.LastSecond != second)
        {
            row.Seconds++;
            row.LastSecond = second;
        }
    }

    private void CloseFirepowerVisit()
    {
        foreach (var pair in _firepower)
        {
            if (pair.Key.visit == _visit)
            {
                CFirepower row = pair.Value;
                row.Contact = row.Duration(Now);
                row.Until = 0;
            }
        }
    }

    private void SaveResearch()
    {
        File.WriteAllText(Path.Combine(Folder, "study_purchases.csv"), _purchases.ToString(), Utf8);
        StringBuilder rows = new("대장,완료횟수,무료완료,공용투자,패시브투자,자동시전투자,총투자\r\n");

        foreach (KeyValuePair<string, CInvestment> pair in _investments)
        {
            CInvestment r = pair.Value;
            rows.AppendFormat(Culture, "{0},{1},{2},{3},{4},{5},{6}\r\n", Cell(pair.Key), r.Count, r.Free,
                r.Common, r.Passive, r.Auto, r.Total);
        }

        File.WriteAllText(Path.Combine(Folder, "leader_investment.csv"), rows.ToString(), Utf8);
        rows.Clear().Append("방문,신단레벨,대장,투자액,대장실피해,직속부하실피해,합계,적보스대상피해,일반공격연구보정분추정,유효타,처치,피해발생초구간수,피해발생초당화력,받은피해,부하손실,대장쓰러짐,교전초,교전초당화력\r\n");

        foreach (KeyValuePair<(int visit, string leader), CFirepower> pair in _firepower)
        {
            CFirepower r = pair.Value;
            double total = r.Leader + r.Squad;
            double seconds = r.Duration(Now);
            rows.AppendFormat(Culture, "{0},{1},{2},{3},{4:F3},{5:F3},{6:F3},{7:F3},{8:F3},{9},{10},{11},{12:F3},{13:F3},{14},{15},{16:F3},{17:F3}\r\n",
                pair.Key.visit, r.Level, Cell(pair.Key.leader), r.Paid, r.Leader, r.Squad, total, r.Boss, r.ShotBonus,
                r.Hits, r.Kills, r.Seconds, total / Math.Max(1, r.Seconds), r.Incoming, r.Losses, r.Falls, seconds, seconds > 0 ? total / seconds : 0);
        }

        File.WriteAllText(Path.Combine(Folder, "squad_firepower.csv"), rows.ToString(), Utf8);
        rows.Clear().Append("방문,신단레벨,대장,연구ID,연구명,단계,직접피해횟수,직접실피해,적보스대상피해,회복판정수,실회복,초과회복,보호막부여횟수,보호막부여량,실제흡수량,판정단계경감량,위기방지횟수\r\n");

        foreach (KeyValuePair<(int visit, string leader, string id, string title, int rank), CContribution> pair in _effects)
        {
            CContribution r = pair.Value;
            rows.AppendFormat(Culture, "{0},{1},{2},{3},{4},{5},{6},{7:F3},{8:F3},{9},{10:F3},{11:F3},{12},{13:F3},{14:F3},{15:F3},{16}\r\n",
                pair.Key.visit, r.Level, Cell(pair.Key.leader), Cell(pair.Key.id), Cell(pair.Key.title), pair.Key.rank,
                r.Hits, r.Damage, r.Boss, r.Heals, r.Healing, r.Excess, r.Shields, r.Granted, r.Used, r.Mitigated, r.Saves);
        }

        File.WriteAllText(Path.Combine(Folder, "study_effects.csv"), rows.ToString(), Utf8);
    }
}
