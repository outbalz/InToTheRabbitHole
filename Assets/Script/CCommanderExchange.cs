using System.Collections.Generic;
using UnityEngine;

public sealed partial class CRecruitmentBuilding
{
    internal bool ExchangeTarget => _village != null && _village.IsExchangeTarget(this);
    private float _exchangeReady;
    private Vector3? _orderAtExchange;
    internal int ExchangeSeconds => Mathf.CeilToInt(Mathf.Max(0, _exchangeReady - Time.time));

    internal string ExchangeBlock()
    {
        if (!isActiveAndEnabled || HallSettings == null || Settlement == null ||
            LiveBoss == null || !LiveBoss.CanBeSelected || !LiveBoss.IsRegistered)
        {
            return "대장이 복귀한 뒤 교환할 수 있습니다.";
        }

        if (ExchangeSeconds > 0)
        {
            return $"재교환까지 {ExchangeSeconds}초";
        }

        return null;
    }

    internal bool CanExchange(CRecruitmentBuilding other) =>
        other != null && other != this && other._village == _village && other._teamId == _teamId &&
        other.Settlement != Settlement && other.HallSettings != null && ExchangeBlock() == null && other.ExchangeBlock() == null;

    internal bool ExchangeWith(CRecruitmentBuilding other)
    {
        if (!CanExchange(other))
        {
            return false;
        }

        CExchangeSide left = new(this);
        CExchangeSide right = new(other);
        left.Plan(right);
        right.Plan(left);
        string record = $"{BossName} ({Settlement.Name}) ↔ {other.BossName} ({other.Settlement.Name})";
        left.Release();
        right.Release();
        for (int i = 0; i < Mathf.Max(left.Keep, right.Keep); i++)
        {
            SwapResidents(left.Place(i), right.Place(i));
        }

        ExchangeMedics(other);
        TransferPromotions(other);
        other.TransferPromotions(this);
        (_definition, other._definition) = (other._definition, _definition);
        (BossName, other.BossName) = (other.BossName, BossName);
        (_recruits[0], other._recruits[0]) = (other._recruits[0], _recruits[0]);
        (_ranks, other._ranks) = (other._ranks, _ranks);
        (_credits, other._credits) = (other._credits, _credits);
        (Goal, other.Goal) = (other.Goal, Goal);
        (Order, other.Order) = (other.Order, Order);
        (Completed, other.Completed) = (other.Completed, Completed);
        (_paidStudies, other._paidStudies) = (other._paidStudies, _paidStudies);
        (ActingUntil, other.ActingUntil) = (other.ActingUntil, ActingUntil);
        (Graduate, other.Graduate) = (other.Graduate, Graduate);
        _exchangeReady = other._exchangeReady = Time.time + Mathf.Max(0, HallSettings.ExchangeCooldown);

        ReceiveCommander(right.Boss);
        other.ReceiveCommander(left.Boss);
        left.Reassign();
        right.Reassign();
        _village.InspectTowns();
        _village.RefreshServices();
        _village.RefreshCommandRoofs(Settlement);
        _village.RefreshCommandRoofs(other.Settlement);
        int refund = left.Refund + right.Refund;
        if (refund > 0)
        {
            _wallet.Grant(refund, "호위대 승급비 환불");
        }

        CSoundManager.Bank?.Appoint.Play();
        CGameplayStats.Active?.Record("대장 교환", record);
        return true;
    }

    // Both sides release their places in the same transaction. A transfer reserves both endpoints.
    private sealed class CExchangeSide
    {
        internal readonly CRecruitmentBuilding Hall;
        internal readonly CUnitManager Boss;
        internal readonly List<CRecruit> Members = new();
        internal readonly List<CRecruit> Vacant = new();
        internal readonly List<CUnitManager> Detached = new();
        internal readonly bool KeepGuests;
        internal int Keep, Demoted, Refund, Medics;

        internal CExchangeSide(CRecruitmentBuilding hall)
        {
            Hall = hall;
            Boss = hall.LiveBoss;
            KeepGuests = Boss.Stats.Has(ELeaderReward.Everyone);
            foreach (CRecruitmentBuilding house in hall._village.Buildings)
            {
                if (house == null || !house.isActiveAndEnabled || !house.IsHouse ||
                    house.Settlement != hall.Settlement || house._teamId != hall._teamId)
                {
                    continue;
                }

                foreach (CRecruit slot in house._recruits)
                {
                    if (slot.Transfer != null)
                    {
                        continue;
                    }

                    if (!slot.Alive)
                    {
                        Vacant.Add(slot);
                    }
                    else if (slot.Unit.Leader == Boss)
                    {
                        Members.Add(slot);
                    }
                }
            }

            // A demolished house can leave live followers waiting for rehousing.
            if (Members.Count != Boss.LivingSquad())
            {
                List<(CUnitManager Unit, int Version)> squad = new();
                Boss.CollectSquad(squad);
                foreach ((CUnitManager unit, int version) in squad)
                {
                    if (!Members.Exists(slot => slot.Unit == unit))
                    {
                        Detached.Add(unit);
                    }
                }
            }

            Members.Sort((a, b) => Priority(a).CompareTo(Priority(b)));
            foreach (CRecruit slot in hall._medics)
            {
                if (slot.Alive)
                {
                    Medics++;
                }
            }
        }

        private int Priority(CRecruit slot) => slot.Unit.Stats.PromotionPrice(Hall) >= 0 ? 0 :
            slot.Unit.Navigation.Joining ? 2 : 1;

        internal void Plan(CExchangeSide other)
        {
            Keep = Mathf.Min(Mathf.Min(Members.Count, other.Hall.LeaderCapacity),
                Mathf.Min(other.Members.Count, Hall.LeaderCapacity) + other.Vacant.Count);
            for (int i = Keep; i < Members.Count; i++)
            {
                Detached.Add(Members[i].Unit);
            }

            if (!KeepGuests)
            {
                foreach (CUnitManager unit in Detached)
                {
                    int price = unit.Stats.PromotionPrice(Hall);
                    if (price >= 0)
                    {
                        Demoted++;
                        Refund += price;
                    }
                }
            }
        }

        internal string Preview(CExchangeSide other) =>
            $"{Hall.BossName} → {other.Hall.Settlement.Name}\n부하 {Keep + Detached.Count} → {Keep}명 · 의무병 {Medics} → {Mathf.Min(Medics, other.Hall._medics.Count)}명 동행";

        internal void Release()
        {
            foreach (CUnitManager unit in Detached)
            {
                if (!KeepGuests)
                {
                    unit.Stats.EndPromotion(Hall);
                }
                unit.Follow(null);
            }
        }

        internal void Reassign()
        {
            foreach (CUnitManager unit in Detached)
            {
                CRecruitmentBuilding home = unit.Stats.Home;
                if (home == null)
                {
                    continue;
                }

                CUnitManager next = home.Settlement == Hall.Settlement ? Hall.LiveBoss : null;
                if (next == null || next.LivingSquad() >= next.SupportCapacity)
                {
                    next = null;
                    foreach (CRecruitmentBuilding candidate in Hall._village.Buildings)
                    {
                        if (candidate != null && candidate.isActiveAndEnabled && candidate.HallSettings != null &&
                            candidate.Settlement == home.Settlement && candidate._teamId == Hall._teamId &&
                            candidate.LiveBoss is CUnitManager leader && leader.CanBeSelected &&
                            leader.LivingSquad() < leader.SupportCapacity)
                        {
                            next = leader;
                            break;
                        }
                    }
                }

                if (next != null)
                {
                    unit.Follow(next);
                    unit.Navigation.BeginJoin(home.FrontLine);
                }
            }
        }

        internal CRecruit Place(int index) => index < Keep ? Members[index] : Vacant[index - Keep];
    }

    internal string ExchangePreview(CRecruitmentBuilding other)
    {
        CExchangeSide left = new(this);
        CExchangeSide right = new(other);
        left.Plan(right);
        right.Plan(left);
        int moved = left.Detached.Count + right.Detached.Count;
        int demoted = left.Demoted + right.Demoted;
        int medics = Mathf.Max(0, left.Medics - other._medics.Count) + Mathf.Max(0, right.Medics - _medics.Count);
        return left.Preview(right) + "\n" + right.Preview(left) +
            (moved > 0 ? $"\n부하 {moved}명 재배정" : "") +
            (medics > 0 ? $"\n의무병 {medics}명 기존 거점 잔류" : "") +
            (demoted > 0 ? $"\n호위대 {demoted}명 승급 해제 · {CResourceText.Carrot} {left.Refund + right.Refund} 환불" : "") +
            "\n현재 위치와 명령 유지 · 우클릭 취소";
    }

    private static void SwapResidents(CRecruit a, CRecruit b)
    {
        CRecruitmentBuilding first = a.House;
        CRecruitmentBuilding second = b.House;
        int i = first._recruits.IndexOf(a);
        int j = second._recruits.IndexOf(b);
        first._recruits[i] = b;
        second._recruits[j] = a;
        a.House = second;
        b.House = first;
        foreach (CRecruit slot in new[] { a, b })
        {
            if (slot.Alive)
            {
                slot.House.ApplyProduction(slot.Unit);
            }
            else
            {
                slot.RetrySupportAt = 0;
                slot.FailedDonor = null;
                slot.NextAttempt = Mathf.Max(0, slot.ReadyAt);
            }
        }
    }

    private void ExchangeMedics(CRecruitmentBuilding other)
    {
        // Swap living medics first. Excess medics keep their local slots.
        List<CRecruit> first = _medics.FindAll(slot => slot.Alive);
        List<CRecruit> second = other._medics.FindAll(slot => slot.Alive);
        int count = Mathf.Min(Mathf.Max(first.Count, second.Count), Mathf.Min(_medics.Count, other._medics.Count));
        first.AddRange(_medics.FindAll(slot => !slot.Alive));
        second.AddRange(other._medics.FindAll(slot => !slot.Alive));
        for (int i = 0; i < count; i++)
        {
            int a = _medics.IndexOf(first[i]);
            int b = other._medics.IndexOf(second[i]);
            _medics[a] = second[i];
            other._medics[b] = first[i];
        }

        (_march, other._march) = (other._march, _march);
        (_previousCaptain, other._previousCaptain) = (other._previousCaptain, _previousCaptain);
        (_following, other._following) = (other._following, _following);
        (_deployed, other._deployed) = (other._deployed, _deployed);
    }

    private void TransferPromotions(CRecruitmentBuilding destination)
    {
        if (Kind != EBossSkill.Escort || BossDefinition.BossSkill.Effect == null)
        {
            return;
        }

        foreach (CUnitManager unit in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
        {
            if (unit.IsAlive && unit.TeamId == _teamId && unit.Role == EUnitNavigationRole.Support)
            {
                unit.Stats.TransferPromotion(this, destination);
            }
        }
    }

    private void ReceiveCommander(CUnitManager leader)
    {
        // The inherited field order must not overwrite the new hall’s rally on a fall.
        _orderAtExchange = leader.Navigation.CommandPoint;
        leader.SupportCapacity = LeaderCapacity;
        ApplyProduction(leader);
        leader.Stats.RefreshStudies(false);
    }
}

public sealed partial class CUnitStats
{
    private CEffect PromotionFrom(CRecruitmentBuilding hall)
    {
        if (hall.Kind != EBossSkill.Escort || hall.BossDefinition.BossSkill.Effect == null)
        {
            return null;
        }

        CEffect effect = Find(hall.BossDefinition.BossSkill.Effect, _owner);
        return effect?.PromotionHall == hall ? effect : null;
    }

    internal int PromotionPrice(CRecruitmentBuilding hall) => PromotionFrom(hall)?.PromotionCost ?? -1;

    internal void EndPromotion(CRecruitmentBuilding hall)
    {
        CEffect effect = PromotionFrom(hall);
        if (effect != null)
        {
            Remove(effect);
            RefreshStudies(false);
        }
    }

    internal void TransferPromotion(CRecruitmentBuilding origin, CRecruitmentBuilding destination)
    {
        CEffect effect = PromotionFrom(origin);
        if (effect != null)
        {
            effect.PromotionHall = destination;
        }
    }
}

public sealed partial class CVillageConstruction
{
    private CRecruitmentBuilding _exchangeFrom;
    internal CRecruitmentBuilding ExchangeHover { get; private set; }
    internal string ExchangeInfo() => _exchangeFrom != null && _exchangeFrom.CanExchange(ExchangeHover)
        ? _exchangeFrom.ExchangePreview(ExchangeHover) : "";

    private const string ExchangeHint = "교환할 대장 관저 또는 대장 선택 · 우클릭 취소";

    internal bool IsExchangeTarget(CRecruitmentBuilding hall) =>
        Tool == EBuildingTool.Exchange && _exchangeFrom != null && _exchangeFrom.CanExchange(hall);

    internal bool HasExchangeTarget(CRecruitmentBuilding source)
    {
        foreach (CRecruitmentBuilding other in _built)
        {
            if (source.CanExchange(other))
            {
                return true;
            }
        }

        return false;
    }

    internal bool BeginExchange(CRecruitmentBuilding source)
    {
        if (source == null || source.ExchangeBlock() != null || StudiesOpen || PolicyOpen ||
            HasPendingBossChoice || _wallet.Shrine.Choosing || _wallet.Shrine.Cleared)
        {
            return false;
        }

        Cancel();
        _exchangeFrom = source;
        Tool = EBuildingTool.Exchange;
        PlacementMessage = ExchangeHint;
        return true;
    }

    private CRecruitmentBuilding PickExchange(Vector2 pointer)
    {
        Ray ray = _view.ScreenPointToRay(pointer);
        CRecruitmentBuilding result = null;
        float nearest = _view.farClipPlane;

        foreach (CRecruitmentBuilding hall in _built)
        {
            if (hall == null || hall.HallSettings == null || !hall.isActiveAndEnabled)
            {
                continue;
            }

            if (hall.HitBy(ray, out RaycastHit hit) && hit.distance < nearest)
            {
                result = hall;
                nearest = hit.distance;
            }

            CUnitManager leader = hall.LiveBoss;

            if (leader != null && leader.Flag != null && leader.Flag.HitTest(_view, pointer, out float depth) && depth < nearest)
            {
                result = hall;
                nearest = depth;
            }
        }

        if (Physics.Raycast(ray, out RaycastHit body, nearest, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide) &&
            body.collider.GetComponentInParent<CUnitManager>() is CUnitManager unit && unit.CanBeSelected)
        {
            return unit.Stats.Home;
        }

        return result;
    }

    private void UpdateExchange(CRecruitmentBuilding target, bool pressed, bool released)
    {
        if (_exchangeFrom == null || _exchangeFrom.ExchangeBlock() != null || StudiesOpen ||
            PolicyOpen || HasPendingBossChoice || _wallet.Shrine.Choosing || _wallet.Shrine.Cleared)
        {
            Cancel();
            return;
        }

        if (pressed)
        {
            _toolPress = target;
        }

        bool valid = _exchangeFrom.CanExchange(target);
        ExchangeHover = valid ? target : null;
        PlacementMessage = target == null ? ExchangeHint : valid ?
            $"{_exchangeFrom.BossName} ↔ {target.BossName} · 클릭 교환 · 우클릭 취소" :
            target.Settlement == _exchangeFrom.Settlement ? "다른 정착지의 대장을 선택하세요 · 우클릭 취소" :
            target.ExchangeBlock() ?? ExchangeHint;

        if (released)
        {
            if (valid && target == _toolPress && _exchangeFrom.ExchangeWith(target))
            {
                Cancel();
            }

            _toolPress = null;
        }
    }
}
