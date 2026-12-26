using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

internal sealed partial class CGameplayStats
{
    private sealed class CMedicReport
    {
        internal string Name;
        internal int Initial, Refills, Lost, BossHits, SquadHits, Hits, SquadLost, BossLost, Lost20, SquadLost20;
        internal double First = -1, FirstDeath = -1, Deployed, Alive, Slots, Formed, Distance, MaxDistance;
        internal double Moving, Gap, Longest, Current, Empty, Far, Mixed, Full, Waiting, Wounded, Uncovered;
        internal double BossDamage, SquadDamage, Damage, BossHeal, SquadHeal, WaitingHeal;
        internal CRegroup Return;
    }

    private sealed class CRegroup
    {
        internal string Name;
        internal double Fall, Wake = -1, Joined = -1, Watched, Covered, Heal;
        internal int Retained, Near, Fresh, Lost;
        internal readonly List<(CUnitManager unit, int version)> Original = new();
    }

    private readonly Dictionary<CRecruitmentBuilding, CMedicReport> _medicReports = new();
    private readonly List<CRegroup> _regroups = new();

    private CMedicReport MedicReport(CRecruitmentBuilding hall)
    {
        if (!_medicReports.TryGetValue(hall, out CMedicReport row))
        {
            row = new CMedicReport { Name = Cell(hall.Settlement.Name) + "," + Cell(hall.BossName) };
            _medicReports.Add(hall, row);
        }

        return row;
    }

    internal void MedicSpawn(CRecruitmentBuilding hall, bool refill)
    {
        CMedicReport row = MedicReport(hall);
        row.Initial += refill ? 0 : 1;
        row.Refills += refill ? 1 : 0;
        Record(refill ? "의무병 무료 충원" : "의무병 배치", hall.BossName);
    }

    internal void MedicStandDown(CRecruitmentBuilding hall)
    {
        if (_medicReports.TryGetValue(hall, out CMedicReport row))
        {
            row.Return = null;
            row.Current = 0;
        }
    }

    private void MedicHit(CUnitManager unit, float loss)
    {
        if (unit.Role == EUnitNavigationRole.Enemy)
        {
            return;
        }

        CRecruitmentBuilding hall = CRecruitmentBuilding.MedicOwner(unit);

        if (hall == null || !hall.HasMedicDetail || !_medicReports.TryGetValue(hall, out CMedicReport row))
        {
            return;
        }

        if (row.First < 0)
        {
            row.First = Now;
        }

        int death = unit.Health.IsAlive ? 0 : 1;

        if (unit.IsMedic)
        {
            row.Hits++;
            row.Damage += loss;
            row.Lost += death;
            row.Lost20 += Now - row.First < 20 ? death : 0;

            if (death > 0 && row.FirstDeath < 0)
            {
                row.FirstDeath = Now - row.First;
            }

            if (row.Return != null && row.Return.Wake < 0)
            {
                row.Return.Lost += death;
            }
        }
        else if (unit.Role == EUnitNavigationRole.Leader)
        {
            row.BossHits++;
            row.BossDamage += loss;
            row.BossLost += death;

            if (death > 0)
            {
                row.Return = new CRegroup { Name = row.Name, Fall = Now };
                hall.MedicSnapshot(row.Return.Original, null, out _, out _, out _);
                _regroups.Add(row.Return);
            }
        }
        else
        {
            row.SquadHits++;
            row.SquadDamage += loss;
            row.SquadLost += death;
            row.SquadLost20 += Now - row.First < 20 ? death : 0;
        }
    }

    internal void MedicHeal(CRecruitmentBuilding hall, CUnitManager unit, float gain, float dt, int near)
    {
        CMedicReport row = MedicReport(hall);
        row.Wounded += dt;
        row.Uncovered += near == 0 ? dt : 0;

        if (unit.Role == EUnitNavigationRole.Leader)
        {
            row.BossHeal += gain;
        }
        else
        {
            row.SquadHeal += gain;
        }

        if (unit.WaitingHall != null && row.Return != null && row.Return.Wake < 0)
        {
            row.WaitingHeal += gain;
            row.Return.Heal += gain;
        }
    }

    internal void MedicFrame(CRecruitmentBuilding hall, CUnitManager leader, int capacity, int alive,
        int near, int formed, float distances, float farthest, float dt)
    {
        CMedicReport row = MedicReport(hall);
        CRegroup back = row.Return;

        if (leader == null)
        {
            row.Waiting += dt;
            row.Current = 0;
            return;
        }

        if (back != null)
        {
            if (back.Wake < 0)
            {
                back.Wake = Now;
                hall.MedicSnapshot(back.Original, leader, out back.Retained, out back.Near, out back.Fresh);
            }

            if (near > 0 && back.Joined < 0)
            {
                back.Joined = Now - back.Wake;
            }

            double watch = System.Math.Max(0, System.Math.Min(dt, 5 - (Now - back.Wake)));
            back.Watched += watch;
            back.Covered += near > 0 ? watch : 0;
        }

        row.Deployed += dt;
        row.Alive += alive * dt;
        row.Slots += capacity * dt;
        row.Formed += formed * dt;
        row.Distance += distances * dt;
        row.MaxDistance = System.Math.Max(row.MaxDistance, farthest);
        row.Full += near == capacity ? dt : 0;
        bool moving = leader.Movement.IsMoving;
        row.Moving += moving ? dt : 0;

        if (!moving || near > 0)
        {
            row.Current = 0;
            return;
        }

        row.Gap += dt;
        row.Current += dt;
        row.Longest = System.Math.Max(row.Longest, row.Current);
        row.Empty += alive == 0 ? dt : 0;
        row.Far += alive == capacity ? dt : 0;
        row.Mixed += alive > 0 && alive < capacity ? dt : 0;
    }

    private void SaveMedics()
    {
        StringBuilder rows = new("정착지,대장,최초배치,무료충원,의무병전사,첫피격후첫의무병전사초,첫20초의무병전사,첫20초부하전사,대장전사,부하전사,대장피격,부하피격,의무병피격,대장손실체력,부하손실체력,의무병손실체력,대장실회복,부하실회복,대기중실회복,대장생존초,부활대기초,정원인초,생존인초,대열유지인초,평균거리m,최대거리m,전원범위내초,이동초,이동공백초,최장공백초,전원부재초,전원거리이탈초,결원과거리이탈초,부상인초,부상범위밖인초\r\n");

        foreach (CMedicReport r in _medicReports.Values)
        {
            rows.Append(r.Name);
            AppendMedicValues(rows, r.Initial, r.Refills, r.Lost, r.FirstDeath, r.Lost20, r.SquadLost20,
                r.BossLost, r.SquadLost, r.BossHits, r.SquadHits, r.Hits, r.BossDamage, r.SquadDamage, r.Damage,
                r.BossHeal, r.SquadHeal, r.WaitingHeal, r.Deployed, r.Waiting, r.Slots, r.Alive, r.Formed,
                r.Alive > 0 ? r.Distance / r.Alive : 0, r.MaxDistance, r.Full, r.Moving, r.Gap, r.Longest,
                r.Empty, r.Far, r.Mixed, r.Wounded, r.Uncovered);
        }

        File.WriteAllText(Path.Combine(Folder, "medic_squads.csv"), rows.ToString(), Utf8);
        rows.Clear().Append("정착지,대장,전사시각,부활시각,전사시의무병수,기존생존,기존범위내,신규범위내,재합류초,부활후5초관측,부활후5초지원,대기중의무병전사,대기중실회복\r\n");

        foreach (CRegroup r in _regroups)
        {
            rows.Append(r.Name);
            AppendMedicValues(rows, r.Fall, r.Wake, r.Original.Count, r.Retained, r.Near, r.Fresh,
                r.Joined, r.Watched, r.Covered, r.Lost, r.Heal);
        }

        File.WriteAllText(Path.Combine(Folder, "medic_regroups.csv"), rows.ToString(), Utf8);
    }

    private static void AppendMedicValues(StringBuilder rows, params double[] values)
    {
        foreach (double value in values)
        {
            rows.Append(',').Append(value.ToString("0.###", Culture));
        }

        rows.Append("\r\n");
    }
}
