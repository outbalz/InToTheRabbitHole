using System.Collections.Generic;
using UnityEngine;
using CTier = SOSettlementRules.CTier;

public sealed partial class CVillageConstruction
{
    [SerializeField] private SOSettlementRules _settlementRules;
    internal SOSettlementRules Ruleset => _settlementRules;
    internal readonly List<CSettlement> Towns = new();
    internal readonly int[] NewTown = new int[7];
    internal readonly int[] Tiers = new int[6];
    internal readonly bool[] Automatic = new bool[6];
    internal readonly float[] Ready = new float[6], Ends = new float[6];
    internal readonly int[] CastTier = new int[6];
    internal readonly string[] Result = new string[6];
    internal int Reserve;
    internal bool PolicyOpen;
    internal int PlannedExpense;
    private readonly float[] _giftPower = new float[6];
    private readonly List<SZone> _policyZones = new();
    private CRecruitmentBuilding _protectedPost;
    private float _nextPolicyScan, _lastPolicyScan;
    private double _owed;
    private bool _suspended, _zoneEffects;
    [SerializeField, Min(0), InspectorName("전초기지 교전 시 대장 탐색 거리 (m)")]
    private float _alertRange = 24f;
    private bool _defenseAlert, _spatialPolicies;
    private int _alliedTeam;
    private readonly int[] _offeredFrame = new int[6];

    private void InitializePolicies()
    {
        Towns.Add(_central);

        foreach (CBuildingOption option in _options)
        {
            if (option is CBossHallOption)
            {
                _alliedTeam = option.TeamId;
                break;
            }
        }

        System.Array.Fill(_offeredFrame, -1);
        Reserve = Ruleset != null ? Ruleset.Reserve : 0;
        _lastPolicyScan = Time.time;
    }

    private CSettlement FoundTown()
    {
        CSettlement town = new(++_outpostSerial);
        NewTown.CopyTo(town.Budget, 0);
        Towns.Add(town);
        return town;
    }

    internal float Blessing(int i) => Time.time < Ends[i] ? _giftPower[i] : 0;

    internal float TowerBlessing(CRecruitmentBuilding post) => post == _protectedPost ? Blessing(2) : 0;

    internal void InspectTowns()
    {
        foreach (CSettlement town in Towns)
        {
            town.Hall = null;
            town.Services = (1 << 0) | (1 << 1) | (1 << 6);
        }

        foreach (CRecruitmentBuilding b in _built)
        {
            if (b == null || !b.isActiveAndEnabled)
            {
                continue;
            }

            CSettlement town = b.Settlement;

            if (b.IsHouse)
            {
                town.Services |= 1 << 2;
            }
            else if (b.IsOutpost && !b.IsRuined)
            {
                town.Services |= (1 << 3) | (1 << 5);
            }
            else if (b.Service is CClinicOption)
            {
                town.Services |= 1 << 4;
            }
            else if (b.BossDefinition != null)
            {
                town.Hall = b.BossDefinition;
            }
        }
    }

    internal int Expense(CSettlement town, int[] budget)
    {
        int amount = 0;

        for (int i = 0; i < 7; i++)
        {
            if (town.Allows(i))
            {
                amount += Mathf.Clamp(budget[i], 0, Ruleset.Policy(i).Max);
            }
        }

        return amount;
    }

    internal void RefreshPolicies()
    {
        if (Ruleset == null)
        {
            return;
        }

        InspectTowns();
        PlannedExpense = 0;

        foreach (CSettlement town in Towns)
        {
            PlannedExpense += Expense(town, town.Budget);
        }

        // 잔액이 바닥나면 한 초분을 확보한 뒤 재개해 매 프레임 꺼졌다 켜지는 일을 막는다.
        int needed = _suspended ? PlannedExpense : Mathf.Max(1, (int)_owed);
        _suspended = PlannedExpense > 0 && _wallet.Balance < needed;
        _wallet.SetExpense(_suspended ? 0 : PlannedExpense);
        CGameplayStats.Active?.ClearRates();
        bool spatial = false;

        foreach (CSettlement town in Towns)
        {
            for (int i = 0; i < 7; i++)
            {
                int amount = !_suspended && town.Allows(i) ? town.Budget[i] : 0;
                CGameplayStats.Active?.Rate(i, Mathf.Clamp(amount, 0, Ruleset.Policy(i).Max));
                town.Policy[i] = Ruleset.Policy(i).At(amount);

                if (i == 1)
                {
                    town.Regen = Ruleset.Regen(amount);
                }
            }

            spatial |= town.Policy[0] + town.Policy[1] + town.Policy[6] + town.Regen > 0;
        }

        _spatialPolicies = spatial;
        _defenseAlert = false;

        foreach (CSettlement town in Towns)
        {
            if (town.Outpost != null && town.Outpost.InCombat)
            {
                _defenseAlert = true;
                break;
            }
        }

        _policyZones.Clear();

        if (spatial || _defenseAlert || CGameplayStats.Active != null || NeedsTownRewards)
        {
            CollectTownZones(_policyZones);
        }
    }

    private void CollectTownZones(List<SZone> zones)
    {
        zones.Add(new SZone(ShrineCenter, _shrineBuildRadius, _central));
        foreach (CRecruitmentBuilding b in _built)
        {
            if (b == null || !b.isActiveAndEnabled || b.Settlement == _central || !b.ExpansionEnabled)
            {
                continue;
            }

            float radius = b.IsOutpost ? _outpostBuildRadius : Expansion(b.TypeIndex);
            if (radius > 0)
            {
                zones.Add(new SZone(b, radius, Vector2.zero));
            }
        }
    }

    internal bool InsideCentralTown(Vector3 world) =>
        CNavigationScheduler.PlanarDistanceSquared(world, ShrineCenter) <= _shrineBuildRadius * _shrineBuildRadius;

    internal CSettlement TownAt(Vector3 world)
    {
        Vector2 point = new(world.x, world.z);
        CSettlement result = null;
        float best = float.PositiveInfinity;

        foreach (SZone zone in _policyZones)
        {
            float score = zone.Priority(point, default);

            if (score < best)
            {
                best = score;
                result = zone.Owner;

                if (result == _central)
                {
                    break;
                }
            }
        }

        return result;
    }

    private void TickPolicies()
    {
        if (Ruleset == null || Time.deltaTime <= 0 || _wallet.Shrine.Cleared)
        {
            return;
        }

        CGameplayStats.Active?.Operations(Ruleset, Time.deltaTime);
        CGameplayStats.Active?.DistrictOperations(Towns, _suspended, Time.deltaTime);
        _owed += _wallet.Expense * (double)Time.deltaTime;
        int due = (int)_owed;

        if (due > 0 && _wallet.TrySpend(due, "정책"))
        {
            _owed -= due;
        }
        else if (due > 0 && !_suspended)
        {
            RefreshPolicies();
        }

        if (Time.time < _nextPolicyScan || !CPathableGridHandler.HasInstance)
        {
            return;
        }

        _nextPolicyScan = Time.time + 0.2f;
        float elapsed = Mathf.Min(0.3f, Time.time - _lastPolicyScan);
        _lastPolicyScan = Time.time;
        RefreshPolicies();
        CNavigationScheduler map = CPathableGridHandler.Instance.Navigation;

        if (map == null)
        {
            return;
        }

        TickTownRewards(map, elapsed);
        int total = 0, wounded = 0, positions = 0, missing = 0;
        bool monitor = false;

        for (int i = 0; i < 6; i++)
        {
            monitor |= Automatic[i] && Tiers[i] > 0;
        }

        if (monitor)
        {
            foreach (CUnitManager unit in map.RegisteredUnits)
            {
                if (IsAlly(unit))
                {
                    total++;
                    wounded += unit.Health.CurrentHealth < unit.Health.MaximumHealth ? 1 : 0;
                }
            }

            foreach (CRecruitmentBuilding b in _built)
            {
                if (b != null && b.IsHouse)
                {
                    positions += b.Capacity;
                    missing += b.Vacancies;
                }
            }

            for (int i = 0; i < 6; i++)
            {
                CTier tier = Ruleset.Gift(i).At(Tiers[i]);

                if (!Automatic[i] || tier == null || Time.time < Ready[i])
                {
                    continue;
                }

                bool trigger = tier.Trigger switch
                {
                    EOfferingTrigger.Wounded => wounded > 0 && wounded * 100f >= total * tier.Threshold,
                    EOfferingTrigger.Vacancy => missing > 0 && missing * 100f >= positions * tier.Threshold,
                    EOfferingTrigger.Tower => WeakestPost(tier.Threshold) != null,
                    _ => false
                };

                if (trigger)
                {
                    Offer(i, true);
                }
            }
        }

        if (_defenseAlert)
        {
            foreach (CUnitManager leader in map.RegisteredUnits)
            {
                if (leader.Role == EUnitNavigationRole.Leader && IsAlly(leader) && leader.Combat != null)
                {
                    leader.Combat.Alert(TownAt(leader.transform.position)?.Outpost, _alertRange);
                }
            }
        }

        bool apply = _spatialPolicies || Blessing(0) > 0 || Blessing(1) > 0;

        if (apply || _zoneEffects)
        {
            foreach (CUnitManager unit in map.RegisteredUnits)
            {
                if (!IsAlly(unit))
                {
                    continue;
                }

                CSettlement town = TownAt(unit.transform.position);
                unit.Stats.SetDistrict((town?.Policy[0] ?? 0) + Blessing(0), town?.Policy[1] ?? 0,
                    unit.Role == EUnitNavigationRole.Leader ? town?.Policy[6] ?? 0 : 0);
                float heal = (town?.Regen ?? 0) + Blessing(1);

                if (heal > 0 && unit.Health.CurrentHealth < unit.Health.MaximumHealth)
                {
                    unit.Health.Heal(heal * elapsed);
                }
            }
        }

        _zoneEffects = apply;
    }

    private bool IsAlly(CUnitManager unit) => unit != null && unit.IsAlive && unit.isActiveAndEnabled &&
        unit.TeamId == _alliedTeam && unit.Role != EUnitNavigationRole.Enemy && unit.gameObject.scene == gameObject.scene;

    private CRecruitmentBuilding WeakestPost(float threshold)
    {
        CRecruitmentBuilding best = null;

        foreach (CRecruitmentBuilding b in _built)
        {
            if (b != null && b.IsOutpost && !b.IsRuined && b.Durability < b.MaxDurability)
            {
                float ratio = b.Durability * 100 / b.MaxDurability;

                if (ratio <= threshold)
                {
                    threshold = ratio;
                    best = b;
                }
            }
        }

        return best;
    }

    internal void RitualEvent(EOfferingTrigger trigger, CRecruitmentBuilding hall = null)
    {
        if (Ruleset == null)
        {
            return;
        }

        for (int i = 0; i < 6; i++)
        {
            if (Automatic[i] && Ruleset.Gift(i).At(Tiers[i])?.Trigger == trigger)
            {
                Offer(i, true, hall);
            }
        }
    }

    internal bool Offer(int i, bool automatic, CRecruitmentBuilding targetHall = null)
    {
        CTier tier = Ruleset.Gift(i).At(Tiers[i]);

        if (tier == null || Time.time < Ready[i] || Time.time < Ends[i] || _offeredFrame[i] == Time.frameCount)
        {
            return false;
        }

        CRecruitmentBuilding post = null;

        if (i == 2)
        {
            post = WeakestPost(automatic && tier.Trigger == EOfferingTrigger.Tower ? tier.Threshold : 100);

            if (post == null)
            {
                Result[i] = "피해를 입은 탑이 없습니다";
                return false;
            }
        }

        if (i == 3)
        {
            targetHall ??= _built.Find(b => b != null && b.WaitingBoss);

            if (targetHall == null || !targetHall.WaitingBoss)
            {
                Result[i] = "부활 대기 중인 대장이 없습니다";
                return false;
            }
        }

        if (_wallet.Balance < tier.Cost || (automatic && _wallet.Balance - tier.Cost < Reserve))
        {
            Result[i] = _wallet.Balance < tier.Cost ? "잔액 부족" : "최소 보유량 보호";
            return false;
        }

        if (!_wallet.TrySpend(tier.Cost, "봉헌"))
        {
            return false;
        }

        CGameplayStats.Active?.Record(automatic ? "자동 봉헌" : "수동 봉헌", Ruleset.Gift(i).Name, Tiers[i]);
        CGameplayStats.Active?.Add("봉헌 비용", Ruleset.Gift(i).Name, tier.Cost);
        _offeredFrame[i] = Time.frameCount;
        CastTier[i] = Tiers[i];
        Ends[i] = Time.time + (i == 3 ? 0 : tier.Duration);
        Ready[i] = Time.time + tier.Cooldown;
        _giftPower[i] = tier.Power;
        Result[i] = null;

        if (i == 2)
        {
            _protectedPost = post;
        }
        else if (i == 3)
        {
            targetHall.HastenReturn(tier.Power);
        }

        return true;
    }
}
