using System.Collections.Generic;
using UnityEngine;

public sealed partial class CRecruitmentBuilding
{
    // A transfer owns both slots. Only the sending house applies bonuses until arrival.
    private sealed class CTransfer
    {
        internal CRecruit From, To;
        internal CRecruitmentBuilding Home, Receiver, Target;
        internal Vector3 Destination, Previous;
        internal float CheckAt;

        internal void Cancel(string reason)
        {
            CGameplayStats.Active?.Record("예비대 지원 취소", reason);
            To.FailedDonor = From.Unit;
            ReleaseSlots();
        }

        private void ReleaseSlots()
        {
            CGameplayStats.Active?.EndSupport(From.Unit, From.Version);
            From.Transfer = To.Transfer = null;
            To.RetrySupportAt = Time.time + 5f;

            if (From.Idle)
            {
                From.Unit.Navigation.EndReserveMove();
            }

        }

        private string CancellationReason(CNavigationScheduler map)
        {
            if (!From.Alive)
            {
                return "지원병 전사 또는 이탈";
            }

            if (!From.Idle)
            {
                return "지원병 재배정";
            }

            if (Home == null || Receiver == null || Target == null ||
                !Home.isActiveAndEnabled || !Receiver.isActiveAndEnabled || !Target.isActiveAndEnabled)
            {
                return "관련 건물 소실";
            }

            if (To.Alive)
            {
                return "수용 주택 충원 완료";
            }

            if (Target.IsHouse)
            {
                return Receiver.Settlement.Disabled ? null : "정착지 복구 완료";
            }

            if (Target.IsOutpost && Target.ConstructionLocked)
            {
                return "전초기지 비활성";
            }

            return Target.FreePlaces(map) <= 0 ? "부대 결원 해소" : null;
        }

        internal bool Advance(CNavigationScheduler map)
        {

            if (From.Transfer != this)
            {
                return false;
            }

            string reason = CancellationReason(map);

            if (reason != null)
            {
                Cancel(reason);
                return false;
            }

            CUnitManager unit = From.Unit;
            Vector3 position = unit.transform.position;

            if (Receiver.Settlement.Disabled && Receiver.Settlement.Rear is Vector3 rear)
            {
                if (!map.CanReach(position, rear))
                {
                    Cancel("후방 경로 단절");
                    return false;
                }

                Destination = rear;
            }

            if (CNavigationScheduler.PlanarDistanceSquared(position, Destination) <= 9f &&
                map.CanReach(position, Destination))
            {
                ReleaseSlots();
                From.Vacancy = To.Vacancy;
                To.Vacancy = default;
                To.Unit = unit;
                To.Version = From.Version;
                To.Spawned = true;
                To.ReadyAt = -1;
                To.RetrySupportAt = 0;
                To.FailedDonor = null;
                To.NextAttempt = 0;
                From.Unit = null;
                From.ReadyAt = -1;
                From.NextAttempt = 0;
                Receiver.ApplyProduction(unit);
                unit.Stats.ExternalTransfer();
                CGameplayStats.Active?.SupportReceived(unit, Home.Settlement, Receiver, Target);

                if (Target.IsHouse)
                {
                    // This vacancy was not tied to a particular squad. Let local dispatch assign it.
                    CGameplayStats.Active?.Record("예비대 도착", Receiver.Settlement.Name);
                    return false;
                }

                if (Target.IsOutpost)
                {
                    unit.Guard(Target);
                }
                else if (Target.LiveBoss is CUnitManager leader)
                {
                    unit.Follow(leader);
                }
                else
                {
                    unit.WaitForLeader(Target);
                    Target._waitingSquad.Add((unit, unit.SpawnVersion));
                    CGameplayStats.Active?.Record("예비대 부활 대기 합류", Receiver.Settlement.Name);
                }

                unit.Navigation.BeginJoin(Receiver.FrontLine);
                CGameplayStats.Active?.Record("예비대 도착", Receiver.Settlement.Name);
                return false;
            }

            // Only a real shot or movement renews the transfer. A stale target cannot hold both slots.
            if (CNavigationScheduler.PlanarDistanceSquared(position, Previous) >= 0.25f)
            {
                Previous = position;
                CheckAt = Time.time + 10f;
            }
            else if (Time.time >= CheckAt)
            {
                float lastShot = unit.Combat != null ? unit.Combat.LastShotAt : float.NegativeInfinity;

                if (Time.time - lastShot >= 10f)
                {
                    Cancel("10초 이동 정체");
                    return false;
                }

                CheckAt = lastShot + 10f;
            }

            unit.Navigation.ReserveMove(Destination);
            return true;
        }
    }

    internal bool HasGatheredReserve(CNavigationScheduler map)
    {
        if (LiveBoss == null || FreePlaces(map) > 0)
        {
            return false;
        }

        foreach (CRecruitmentBuilding house in _village.Buildings)
        {
            if (house == null || !house.IsHouse || house.Settlement != Settlement)
            {
                continue;
            }

            foreach (CRecruit slot in house._recruits)
            {
                if (slot.Transfer == null && slot.Idle && slot.Unit.Leader == null &&
                    slot.Unit.Navigation != null && slot.Unit.Navigation.AtReservePoint)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private int FreePlaces(CNavigationScheduler map)
    {

        if (IsOutpost)
        {
            return ConstructionLocked ? 0 : GuardCapacity - AssignedGuards;
        }

        if (LiveBoss is CUnitManager leader)
        {
            return FreeSupportSlots(map, leader);
        }

        // Include units already waiting for a fallen leader.
        int remaining = LeaderCapacity;

        foreach ((CUnitManager unit, int version) in _waitingSquad)
        {
            if (unit != null && unit.SpawnVersion == version && unit.isActiveAndEnabled &&
                unit.IsAlive && unit.WaitingHall == this)
            {
                remaining--;
            }
        }

        return remaining;
    }

    internal int Transfers(bool incoming)
    {
        int count = 0;

        foreach (CRecruit slot in _recruits)
        {

            if (slot.Transfer != null && (slot.Transfer.To == slot) == incoming)
            {
                count++;
            }

        }

        return count;
    }

    internal sealed class CReserveDispatch
    {
        private sealed class CTown
        {
            internal readonly List<CRecruit> Available = new();
            internal readonly List<CRecruit> Empty = new();
            internal Vector3 Rear;
            internal float Distance;
        }

        private readonly Dictionary<CSettlement, CTown> _towns = new();
        private readonly List<CTransfer> _moving = new();
#if UNITY_EDITOR
        internal void FilmTransfers(CFilmingOverlay overlay)
        {
            foreach (CTransfer transfer in _moving)
            {
                if (transfer.From.Unit != null && transfer.Home != null && transfer.Receiver != null)
                {
                    overlay.Transfer(transfer.From.Unit, transfer.Destination,
                        transfer.Home.Settlement?.Name, transfer.Receiver.Settlement?.Name);
                }
            }
        }
#endif
        private float _next;

        internal static bool Safe(CNavigationScheduler map, Vector3 point, int team)
        {
            foreach (CUnitManager unit in map.RegisteredUnits)
            {
                if (unit.TeamId != team && unit.IsAlive && unit.isActiveAndEnabled &&
                    CNavigationScheduler.PlanarDistanceSquared(point, unit.transform.position) < 64f)
                {
                    return false;
                }
            }

            return true;
        }

        // A rally point is a movement destination, never a spawn location.
        private static Vector3 FindRear(CNavigationScheduler map, CSettlement town, Vector3 shrine)
        {
            CRecruitmentBuilding post = town.Outpost;
            Vector3 axis = post.transform.position - shrine;
            axis.y = 0;
            float start = Mathf.Max(8f, axis.magnitude - 12f);
            axis = axis.sqrMagnitude > 0.01f ? axis.normalized : Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, axis);
            Vector3 fallback = shrine + axis * 8f;
            int anchor = -1;

            for (int i = 0; i < 24; i++)
            {
                Vector3 point = shrine + Quaternion.AngleAxis((i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * 15f, Vector3.up) * axis * 8f;
                int cell = map.Cell(point);

                if (cell >= 0 && map.CanReach(cell, cell))
                {
                    fallback = map.Position(cell);
                    anchor = cell;
                    break;
                }
            }

            if (town.Rear is Vector3 previous && map.CanReach(anchor, map.Cell(previous)) &&
                Safe(map, previous, post.DefenseTeam))
            {
                return previous;
            }

            for (float distance = start; distance > 8f; distance -= 4f)
            {
                for (int i = -1; i <= 1; i++)
                {
                    int cell = map.Cell(shrine + axis * distance + side * (i * 3f));

                    if (map.CanReach(anchor, cell) && Safe(map, map.Position(cell), post.DefenseTeam))
                    {
                        return map.Position(cell);
                    }
                }
            }

            // If the entire line has fallen, prefer a clear side of the shrine.
            for (int i = 0; i < 16; i++)
            {
                int cell = map.Cell(shrine + Quaternion.AngleAxis(i * 22.5f, Vector3.up) * axis * 8f);

                if (map.CanReach(anchor, cell) && Safe(map, map.Position(cell), post.DefenseTeam))
                {
                    return map.Position(cell);
                }
            }

            return fallback;
        }

        internal void RequestRefresh() => _next = 0f;

        internal void Tick(CVillageConstruction village)
        {

            if (Time.timeScale <= 0 || Time.time < _next || !CPathableGridHandler.HasInstance ||
                CPathableGridHandler.Instance.Navigation is not CNavigationScheduler map)
            {
                return;
            }

            _next = Time.time + 0.35f;

            foreach (CSettlement site in village.Towns)
            {
                if (site.Disabled)
                {
                    site.Rear = FindRear(map, site, village.ShrineCenter);
                }
            }

            for (int i = _moving.Count - 1; i >= 0; i--)
            {

                if (!_moving[i].Advance(map))
                {
                    _moving.RemoveAt(i);
                }

            }

            foreach (CTown town in _towns.Values)
            {
                town.Available.Clear();
                town.Empty.Clear();
                town.Distance = float.PositiveInfinity;
            }

            Vector3 shrine = village.ShrineCenter;

            foreach (CRecruitmentBuilding building in village.Buildings)
            {

                if (building == null || !building.isActiveAndEnabled || building.Settlement == null)
                {
                    continue;
                }

                if (!_towns.TryGetValue(building.Settlement, out CTown town))
                {
                    town = new CTown { Distance = float.PositiveInfinity };
                    _towns.Add(building.Settlement, town);
                }

                Vector3 center = building.transform.position;
                float distance = CNavigationScheduler.PlanarDistanceSquared(center, shrine);

                if (distance < town.Distance)
                {
                    town.Distance = distance;
                    Vector3 direction = shrine - center;
                    direction.y = 0;
                    town.Rear = center + direction.normalized * Mathf.Min(building.Plot.Reach + 1.5f,
                        Mathf.Max(0f, direction.magnitude - 8f));
                }

                if (building.Settlement.Disabled)
                {
                    town.Rear = building.Settlement.Rear.Value;
                }

                if (!building.IsHouse)
                {
                    continue;
                }

                foreach (CRecruit slot in building._recruits)
                {
                    slot.House = building;

                    if (slot.Transfer != null)
                    {
                        continue;
                    }

                    if (slot.Idle)
                    {
                        town.Available.Add(slot);

                    }
                    else if (!slot.Alive)
                    {
                        slot.ReviewedVersion = -1;

                        if (village.Unhoused.Count == 0 && (building.Settlement.Disabled || Time.time >= slot.RetrySupportAt))
                        {
                            town.Empty.Add(slot);
                        }
                    }

                }

            }

            FillLocal(village, map, false);
            FillLocal(village, map, true);
            FillVacancies(village, map, true);
            // Even a full squad can have a vacant house. Only release the slot for
            // paid recruitment after the dispatch pass has actually checked for donors.
            int keep = Mathf.Max(0, village.Ruleset?.ReserveMinimum ?? 1);
            foreach (var entry in _towns)
            {
                if (!entry.Key.Disabled)
                {
                    continue;
                }

                foreach (CRecruit slot in entry.Value.Empty)
                {
                    if (!Dispatch(map, slot.House, slot, keep))
                    {
                        slot.ReviewedVersion = entry.Key.ExpansionVersion;
                    }
                }
            }

            FillVacancies(village, map, false);

            foreach (CTown town in _towns.Values)
            {
                foreach (CRecruit slot in town.Available)
                {
                    slot.Unit.Navigation.ReserveMove(town.Rear);
                }
            }

            CGameplayStats.Active?.SampleReleasedGuards();
        }

        private void FillLocal(CVillageConstruction village, CNavigationScheduler map, bool survival)
        {
            // Use local reserves before borrowing, independent of house creation order.
            foreach (CRecruitmentBuilding target in village.Buildings)
            {
                if (target == null || target.Settlement == null || !_towns.TryGetValue(target.Settlement, out CTown town) ||
                    town.Available.Count == 0 || (!target.IsOutpost && target.LiveBoss == null))
                {
                    continue;
                }

                CUnitManager leader = target.LiveBoss;
                bool fallback = leader != null && leader.Definition.BossSkill != null &&
                    leader.Definition.BossSkill.Kind == EBossSkill.Survival;

                if (fallback != survival || (leader != null && (!leader.CanBeSelected || !leader.IsRegistered)))
                {
                    continue;
                }

                int free = target.FreePlaces(map);
                Vector3 goal = target.LiveBoss != null ? target.LiveBoss.transform.position : target.transform.position;

                while (free > 0 && town.Available.Count > 0)
                {
                    int index = Nearest(town, goal, target, map);

                    if (index < 0)
                    {
                        break;
                    }

                    CRecruit slot = town.Available[index];
                    if (target.IsOutpost)
                    {
                        slot.Unit.Guard(target);
                    }
                    else
                    {
                        slot.Unit.Follow(leader);
                    }

                    if (slot.Idle)
                    {
                        break;
                    }

                    slot.Unit.Navigation.BeginJoin(target.FrontLine);
                    town.Available.RemoveAt(index);
                    free = target.FreePlaces(map);
                }
            }
        }

        private static int Nearest(CTown town, Vector3 goal, CRecruitmentBuilding target, CNavigationScheduler map)
        {
            int best = -1;
            float distance = float.PositiveInfinity;

            for (int i = 0; i < town.Available.Count; i++)
            {
                CUnitManager unit = town.Available[i].Unit;
                Vector3 start = unit.transform.position;
                float d = CNavigationScheduler.PlanarDistanceSquared(start, goal);

                if (d < distance && unit.TeamId == target.DefenseTeam &&
                    (target.IsOutpost ? target.FindGuardCell(map, map.Cell(start), 0, unit) >= 0 : map.CanReach(start, goal)))
                {
                    distance = d;
                    best = i;
                }
            }

            return best;
        }

        private void FillVacancies(CVillageConstruction village, CNavigationScheduler map, bool fallen)
        {
            foreach (CRecruitmentBuilding target in village.Buildings)
            {

                if (target == null || !target.isActiveAndEnabled || target.Settlement == null || target.Settlement.Disabled != fallen ||
                    (!target.IsOutpost && target.LiveBoss == null && !((fallen || target.DefensePost != null) && target.BossDefinition != null && target.HasSpawned)) ||
                    !_towns.TryGetValue(target.Settlement, out CTown town))
                {
                    continue;
                }

                if (!target.IsOutpost && target.LiveBoss == null && town.Available.Count > 0)
                {
                    int waiting = target.FreePlaces(map);

                    while (waiting > 0 && town.Available.Count > 0)
                    {
                        Vector3 goal = target.DefensePost != null ? target.DefensePost.transform.position : target.AssemblyPoint;
                        int index = Nearest(town, goal, target.DefensePost ?? target, map);

                        if (index < 0)
                        {
                            break;
                        }

                        CUnitManager unit = town.Available[index].Unit;
                        town.Available.RemoveAt(index);
                        unit.WaitForLeader(target);
                        unit.Navigation.BeginJoin(target.FrontLine);
                        target._waitingSquad.Add((unit, unit.SpawnVersion));
                        waiting--;
                    }
                }

                if (town.Empty.Count == 0 || town.Available.Count > 0)
                {
                    continue;
                }

                int capacity = target.IsOutpost ? target.GuardCapacity : target.LiveBoss?.SupportCapacity ?? target.LeaderCapacity;
                int free = target.FreePlaces(map);

                if (free <= 0 || (!fallen && free * 100 < capacity * (village.Ruleset?.ReinforcementVacancy ?? 50)))
                {
                    continue;
                }

                foreach (CTransfer transfer in _moving)
                {
                    free -= transfer.Target == target ? 1 : 0;
                }

                int keep = Mathf.Max(0, village.Ruleset?.ReserveMinimum ?? 1);

                while (free-- > 0 && town.Empty.Count > 0)
                {
                    int last = town.Empty.Count - 1;
                    CRecruit slot = town.Empty[last];

                    if (!Dispatch(map, target, slot, keep))
                    {
                        break;
                    }

                    town.Empty.RemoveAt(last);
                }

            }


        }

        private bool Dispatch(CNavigationScheduler map, CRecruitmentBuilding target, CRecruit slot, int keep)
        {
            CRecruit donor = null;
            CTown origin = null;
            float best = float.PositiveInfinity;
            Vector3 destination = target.Settlement.Rear ?? slot.House.SpawnFront(false);

            foreach (KeyValuePair<CSettlement, CTown> entry in _towns)
            {

                if (entry.Key.Disabled || entry.Key == target.Settlement || entry.Value.Available.Count <= keep)
                {
                    continue;
                }

                foreach (CRecruit candidate in entry.Value.Available)
                {
                    if (Time.time < slot.RetrySupportAt && candidate.Unit == slot.FailedDonor)
                    {
                        continue;
                    }
                    Vector3 start = candidate.Unit.transform.position;
                    float distance = CNavigationScheduler.PlanarDistanceSquared(start, destination);

                    if (distance < best && candidate.Unit.TeamId == slot.House._teamId && map.CanReach(start, destination))
                    {
                        best = distance;
                        donor = candidate;
                        origin = entry.Value;
                    }

                }

            }

            if (donor == null)
            {
                return false;
            }

            origin.Available.Remove(donor);
            CTransfer transfer = new()
            {
                Home = donor.House, Receiver = slot.House, Target = target, From = donor, To = slot,
                Destination = destination, Previous = donor.Unit.transform.position, CheckAt = Time.time + 10f
            };
            donor.Transfer = slot.Transfer = transfer;
            _moving.Add(transfer);
            CGameplayStats.Active?.BeginSupport(donor.Unit, donor.House.Settlement, target.Settlement);
            donor.Unit.Navigation.ReserveMove(destination);
            if (!target.IsHouse)
            {
                donor.Unit.Navigation.BeginJoin(target.FrontLine, destination);
            }
            CGameplayStats.Active?.Record("예비대 출발", donor.House.Settlement.Name + " → " + target.Settlement.Name);
            return true;
        }
    }
}
