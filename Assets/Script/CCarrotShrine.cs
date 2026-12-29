using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using CRule = SOShrineRewards.CRule;
using EReward = SOShrineRewards.EReward;

[DisallowMultipleComponent]
public sealed class CCarrotShrine : MonoBehaviour
{
    [SerializeField, Min(2)] private int _maxLevel = 20;
    [SerializeField, Min(1)] private int _required = 100;
    [SerializeField, Min(1)] private int _perKill = 16;
    [SerializeField, Min(0), InspectorName("신단 진척도 피해 배율")] private float _damageScale = 1f;
    [SerializeField, Min(5f)] private float _respite = 45f;
    [SerializeField, Range(0, 1)] private float _afterDemotion = 0.5f;
    [SerializeField, Min(0)] private float _baseBonus = 0.5f;
    [SerializeField, Min(0)] private float _greenhouseBonus = 0.1f;
    [SerializeField] private GameObject _carrot;
    [SerializeField] private CEnemyWaveSpawner _waves;
    [SerializeField, Tooltip("최종 보스를 모두 처치하고 전투가 멈춘 뒤 호출됩니다. 엔딩 연출을 연결하세요.")]
    private UnityEngine.Events.UnityEvent _onCleared = new();
    [Header("건물별 전체 건설 상한")]
    [SerializeField] private SOShrineRewards _rewardSettings;
    [SerializeField, Range(1, 9)] private int _startingHalls = 9;
    [SerializeField, Min(1)] private int _startingOutposts = 8;
    [SerializeField, Min(1)] private int _startingGreenhouses = 8;
    [SerializeField, Min(1)] private int _startingClinics = 8;
    [SerializeField, Min(1)] private int _startingArmories = 8;

    private readonly List<CUnitManager> _enemies = new();
    private int _returning;
    public bool Withdrawing => _returning > 0;
    public const string WithdrawalText = "적이 거대 당근의 조각을 들고 도망갑니다!";
    private readonly List<CRule> _offers = new();
    private readonly Dictionary<CRule, int> _picks = new();
    private float _earnedIncome;
    private float _earnedEfficiency;
    [SerializeField, Range(0, 100), InspectorName("신단 순간 피해 한도 (%)")]
    [Tooltip("필요 진척도 대비 한 번에 잃을 수 있는 최대 비율입니다. 0이면 제한하지 않습니다.")]
    private float _burstPercent = 35f;
    [SerializeField, Range(1, 100), InspectorName("신단 피해 한도 초당 회복 (%)")]
    [Tooltip("초당 다시 받을 수 있는 피해량입니다. 진척도 자체는 회복하지 않습니다.")]
    private float _burstRecovery = 20f;
    private double _damageBudget, _lastImpact;
    private int _budgetLevel;
    private float _nextNotice;
    private float _resumeAt;
    private int _highest = 1;

    public int Level { get; private set; } = 1;
    public int Progress { get; private set; }
    private CEnemyWaveSpawner.CLevelWave Pace => _waves != null ? _waves.SettingsAt(Level) : null;
    public int Required => Pace is { RequiredProgress: > 0 } pace ? pace.RequiredProgress : Mathf.Max(1, _required);
    public int WavesStarted { get; private set; }
    internal int TotalWaves { get; private set; }
    internal int Demotions { get; private set; }
    internal int BossesDefeated { get; private set; }

    internal void WaveStarted(int level)
    {
        if (level != Level)
        {
            return;
        }

        WavesStarted++;
        TotalWaves++;
        Changed?.Invoke();
    }

    public bool AtMaximum => Level >= _maxLevel;
    public bool BossActive => _waves != null && _waves.BossActive;
    internal CEnemyWaveSpawner AssaultSource => _waves;
    public bool Cleared { get; private set; }
    public bool Ready => !Withdrawing && !AtMaximum && Progress >= Required && !Choosing && !BossActive && !Cleared;
    public bool Choosing => _offers.Count > 0;
    public bool FirstVisit => Level >= _highest;
    public float IncomeBonus => (Level - 1) * _baseBonus + _earnedIncome;
    public float GreenhouseMultiplier => 1f + (Level - 1) * _greenhouseBonus + _earnedEfficiency;
    internal float IncomeStep => _baseBonus;
    internal float GreenhouseStep => _greenhouseBonus;
    public float Respite => Mathf.Max(0, _resumeAt - Time.time);
    public event Action Changed;
    public event Action<string> Notice;

    internal static int TypeOf(CBuildingOption option) => option switch
    {
        CBossHallOption => 0,
        CRecruitHouseOption => 1,
        COutpostOption => 2,
        CGreenhouseOption => 3,
        CClinicOption => 4,
        CArmoryOption => 5,
        _ => throw new System.ArgumentException(nameof(option))
    };

    internal int Limit(CBuildingOption option) => option switch
    {
        CBossHallOption => _startingHalls,
        CRecruitHouseOption when option.Progression != null && option.Progression.Settings is SOBuildingProgression.CHouse house => house.Limit,
        COutpostOption => _startingOutposts,
        CGreenhouseOption => _startingGreenhouses,
        CClinicOption => _startingClinics,
        CArmoryOption => _startingArmories,
        _ => 0
    };

    internal int RequiredShrineLevel(int buildingLevel) => _rewardSettings.RequiredShrineLevel(buildingLevel);
    internal bool CanReachBuildingLevel(int buildingLevel)
    {
#if UNITY_EDITOR
        if (DebugBuildingsUnlocked)
        {
            return true;
        }
#endif
        return _highest >= RequiredShrineLevel(buildingLevel);
    }

#if UNITY_EDITOR
    public bool DebugBuildingsUnlocked { get; private set; }

    public void DebugSetBuildingUnlock(bool enabled)
    {
        CGameplayStats.Active?.Record("디버그", "건물 상한", enabled ? 1 : 0);
        DebugBuildingsUnlocked = enabled;
        Changed?.Invoke();
    }

    public void DebugFillProgress()
    {
        if (!Cleared && !Choosing && !AtMaximum)
        {
            CGameplayStats.Active?.Record("디버그", "진척도");
            Progress = Required;
            Changed?.Invoke();
        }
    }

    public void DebugGrantCarrots(int amount)
    {
        CCarrotWallet wallet = GetComponent<CCarrotWallet>();
        wallet.Grant(Mathf.Clamp(amount, 0, int.MaxValue - wallet.Balance), "디버그");
    }
#endif

    private void OnEnable()
    {
        CUnitHealth.EnemyDefeated += OnKill;
    }

    private void OnDisable()
    {
        CUnitHealth.EnemyDefeated -= OnKill;
    }

    internal event System.Action BossKilled;

    private void OnKill(CUnitManager unit)
    {


        if (unit.gameObject.scene != gameObject.scene || unit.Retreating || Cleared)
        {
            return;
        }

        bool boss = _waves != null && _waves.RecordDefeat(unit);

        if (boss)
        {
            BossesDefeated++;
            BossKilled?.Invoke();
            CGameplayStats.Active?.Record("보스 처치", unit.Definition.DisplayName);
            Cleared = AtMaximum && !BossActive;
            if (!Cleared)
            {
                CSoundManager.Bank?.BossDefeat.Play();
            }

            Notice?.Invoke($"{unit.Definition.DisplayName} 처치");
        }
        else if (Progress >= Required)
        {
            return;
        }

        int previous = Progress;
        Progress = Mathf.Min(Required, Progress + _perKill);
        CGameplayStats.Active?.ShrineGain(unit, Progress - previous);
        if (Cleared)
        {
            BeginWithdrawal(null);
        }

        Changed?.Invoke();

        if (Cleared)
        {
            _onCleared.Invoke();
        }

    }

    public void Upgrade()
    {
        if (!Ready)
        {
            return;
        }

        CGameplayStats.Active?.Leave("승급");
        Level++;
        CSoundManager.Bank?.ShrineUp.Play();
        WavesStarted = 0;
        _waves?.CheckMilestone();
        Progress = AtMaximum ? Required : 0;
        CGameplayStats.Active?.Enter();

        if (Level > _highest)
        {
            _highest = Level;
            DrawRewards();

            foreach (CRule rule in _offers)
            {
                CGameplayStats.Active?.Record("보상 제시", rule.Title);
            }
        }
        else
        {
            Notice?.Invoke($"신단 Lv. {Level} 복귀 · 기존 보상 유지");
        }

        Changed?.Invoke();
    }

    private readonly HashSet<ELeaderReward> _owned = new();
    internal bool Has(ELeaderReward id) => _owned.Contains(id);
    private readonly Dictionary<EBossSkill, string> _rewardNames = new();
    internal string RewardNames(EBossSkill kind) => _rewardNames.TryGetValue(kind, out string names) ? names : "";
    internal CLeaderRewards Values => _rewardSettings.Leaders;

    private readonly HashSet<EFacilityReward> _facilities = new();
    private readonly HashSet<SOShrineRewards.EBuilding> _builtTypes = new();
    internal CFacilityRewards FacilityValues => _rewardSettings.Facilities;
    internal bool Granted(EFacilityReward id) => _facilities.Contains(id);

    internal void RecordFacility(int type)
    {
        if (type is 0 or 1 or 2 or 4 or 5)
        {
            _builtTypes.Add((SOShrineRewards.EBuilding)type);
        }
    }

    private void DrawRewards()
    {
        List<CRule> pool = new();

        foreach (CRule rule in _rewardSettings.Rules)
        {
            _picks.TryGetValue(rule, out int taken);

            if (rule.Weight <= 0 || rule.Amount <= 0 || Level < rule.MinLevel || Level > rule.MaxLevel ||
                (rule.MaxPicks > 0 && taken >= rule.MaxPicks) ||
                rule.Effect is not (EReward.Carrots or EReward.Income or EReward.Greenhouse))
            {
                continue;
            }

            pool.Add(rule);
        }

        int highestTower = 0;
        int leaders = 0;
        bool garrison = false;

        foreach (CRecruitmentBuilding hall in FindObjectsByType<CRecruitmentBuilding>(FindObjectsSortMode.None))
        {
            if (hall.gameObject.scene != gameObject.scene || !hall.isActiveAndEnabled)
            {
                continue;
            }

            RecordFacility(hall.TypeIndex);

            if (hall.BossDefinition != null)
            {
                leaders++;
            }

            garrison |= hall.IsOutpost && hall.GuardCapacity > 0;

            if (hall.IsOutpost)
            {
                highestTower = Mathf.Max(highestTower, hall.Level);
            }

        }

        foreach (SOShrineRewards.EBuilding type in _builtTypes)
        {
            FacilityValues.Collect(type, highestTower, _facilities, pool, leaders, garrison);
        }

        while (pool.Count > 0 && _offers.Count < 3)
        {
            float total = 0;

            foreach (CRule rule in pool)
            {
                total += rule.Weight;
            }

            float roll = UnityEngine.Random.value * total;
            int index = 0;

            while (index < pool.Count - 1 && roll >= pool[index].Weight)
            {
                roll -= pool[index++].Weight;
            }

            CRule pick = pool[index];
            _offers.Add(pick);
            pool.RemoveAll(r => r == pick || (!pick.Unique && !r.Unique && r.Effect == pick.Effect));
        }

        AddReserve(EReward.Carrots, "당근 보급", _rewardSettings.ReserveCarrots);
        AddReserve(EReward.Income, "기본 수입 증가", _rewardSettings.ReserveIncome);
        AddReserve(EReward.Greenhouse, "온실 효율 증가", _rewardSettings.ReserveGreenhousePercent);
    }

    private void AddReserve(EReward effect, string title, float amount)
    {
        if (_offers.Count < 3 && !_offers.Exists(rule => !rule.Unique && rule.Effect == effect))
        {
            _offers.Add(new CRule { Effect = effect, Title = title, Amount = amount });
        }
    }

    internal CRule Reward(int index) => _offers[index];

    private static int Units(CRule rule) => Mathf.Max(1, Mathf.RoundToInt(rule.Amount));

    public string Offer(int index)
    {
        CRule reward = _offers[index];
        if (reward.LeaderReward.HasValue)
        {
            return reward.Captain;
        }

        if (reward.FacilityReward.HasValue)
        {
            return reward.Building switch
            {
                SOShrineRewards.EBuilding.BossHall => "대장 관저",
                SOShrineRewards.EBuilding.House => "주택",
                SOShrineRewards.EBuilding.Outpost => "전초기지",
                SOShrineRewards.EBuilding.Clinic => "의료소",
                _ => "무기고"
            };
        }

        return reward.Effect switch
        {
            EReward.Carrots => $"{CResourceText.Carrot} +{Units(reward)}개",
            EReward.Income => $"초당 {CResourceText.Carrot} +{reward.Amount:0.##}",
            _ => $"온실 효율 +{reward.Amount:0.##}%p"
        };
    }

    public void Choose(int index)
    {
        if (index < 0 || index >= _offers.Count)
        {
            return;
        }

        CRule reward = _offers[index];
        string label = $"{reward.Title} · {Offer(index)}";
        CSoundManager.Bank?.Reward.Play();
        CGameplayStats.Active?.Record("보상 선택", reward.Title);
        _offers.Clear();

        if (reward.FacilityReward is EFacilityReward facility)
        {
            if (_facilities.Add(facility))
            {
                GetComponent<CVillageConstruction>()?.ApplyFacilityReward(facility);
            }

            Notice?.Invoke(label);
            Changed?.Invoke();
            return;
        }

        if (reward.LeaderReward is ELeaderReward id)
        {
            _owned.Add(id);
            EBossSkill kind = CLeaderRewards.OwnerOf(id);
            string names = RewardNames(kind);
            _rewardNames[kind] = string.IsNullOrEmpty(names) ? reward.Title : names + " · " + reward.Title;
            Notice?.Invoke(label);
            Changed?.Invoke();
            return;
        }

        _picks.TryGetValue(reward, out int taken);
        _picks[reward] = taken + 1;

        switch (reward.Effect)
        {
            case EReward.Carrots:
                GetComponent<CCarrotWallet>().Grant(Units(reward));
                break;
            case EReward.Income:
                _earnedIncome += reward.Amount;
                break;
            case EReward.Greenhouse:
                _earnedEfficiency += reward.Amount * 0.01f;
                break;
        }

        Notice?.Invoke(label);
        Changed?.Invoke();
    }

    internal bool InAttackRange(CUnitManager unit, float range, out Vector3 point)
    {
        point = default;

        if (Cleared || Choosing || Withdrawing || Respite > 0 || !CPathableGridHandler.HasInstance ||
            unit.Retreating || unit.Rallying || !unit.IsAlive)
        {
            return false;
        }

        CEnemyMarchObjective objective = CPathableGridHandler.Instance.Navigation?.Objective;

        if (objective == null || !objective.isActiveAndEnabled)
        {
            return false;
        }

        point = objective.Position;
        float reach = objective.ArrivalRadius + range;
        return CNavigationScheduler.PlanarDistanceSquared(unit.transform.position, point) <= reach * reach;
    }

    // Share the budget between all attackers. Preserve fractional recovery during rapid hits.
    private int LimitBurst(int damage, double now)
    {
        if (_burstPercent <= 0 || damage <= 0)
        {
            return damage;
        }

        double limit = Mathf.Max(1, Mathf.RoundToInt(Required * _burstPercent * .01f));
        _damageBudget = _budgetLevel != Level ? limit :
            System.Math.Min(limit, _damageBudget + (now - _lastImpact) * Required * _burstRecovery * .01d);
        _budgetLevel = Level;
        _lastImpact = now;
        int applied = Mathf.Min(damage, (int)_damageBudget);
        _damageBudget -= applied;
        return applied;
    }

    internal void TakeHit(float power, CUnitManager attacker)
    {
        if (Cleared || Choosing || Withdrawing || Respite > 0 || power <= 0)
        {
            return;
        }

        CVillageConstruction village = GetComponent<CVillageConstruction>();
        village?.RitualEvent(EOfferingTrigger.Shrine);
        int damage = Mathf.RoundToInt(power * _damageScale * Mathf.Clamp01(1 - (village?.Blessing(4) ?? 0) * 0.01f));

        damage = LimitBurst(damage, Time.timeAsDouble);
        if (damage <= 0)
        {
            return;
        }

        CGameplayStats.Active?.Combat("중앙");
        CGameplayStats.Active?.EnemyImpact(attacker, Mathf.Min(Progress, damage), shrine: true);
        CSoundManager.Bank?.ShrineHit.Play();
        CGameplayStats.Active?.Record("신단 피격", "", damage);
        Progress = Mathf.Max(0, Progress - damage);

        if (Progress == 0)
        {
            if (Level > 1)
            {
                CGameplayStats.Active?.Leave("강등");
                Demotions++;
                Level--;
                CSoundManager.Bank?.Demotion.Play();
                WavesStarted = 0;
                Progress = Mathf.RoundToInt(Required * _afterDemotion);
                CGameplayStats.Active?.Enter();
            }

            _budgetLevel = 0;
            BeginWithdrawal(village);
        }
        else if (Time.time >= _nextNotice)
        {
            _nextNotice = Time.time + .35f;
            Notice?.Invoke($"신단 피격  −{damage}");
        }

        Changed?.Invoke();
    }

    private void BeginWithdrawal(CVillageConstruction village)
    {
        _waves?.DelayUntil(Time.timeAsDouble);
        _enemies.Clear();

        // Include newly spawned units that have not acquired a grid cell yet.
        if (Cleared)
        {
            foreach (CUnitManager unit in FindObjectsByType<CUnitManager>(FindObjectsSortMode.None))
            {
                if (unit.gameObject.scene != gameObject.scene || !unit.isActiveAndEnabled || !unit.IsAlive)
                {
                    continue;
                }

                unit.EndBattle();

                if (unit.Role == EUnitNavigationRole.Enemy && !unit.Retreating)
                {
                    _enemies.Add(unit);
                }
            }
        }
        else
        {
            foreach (CUnitManager unit in CPathableGridHandler.Instance.Navigation.RegisteredUnits)
            {
                if (unit.Role == EUnitNavigationRole.Enemy && unit.IsAlive && !unit.Retreating)
                {
                    _enemies.Add(unit);
                }
            }

            _returning = _enemies.Count;
            Notice?.Invoke(WithdrawalText);
            CGameplayStats.Active?.Record("퇴각 시작", "", _returning);
        }

        foreach (CUnitManager unit in _enemies)
        {
            bool carry = village != null && village.InsideCentralTown(unit.transform.position);
            unit.Rallying = false;
            unit.Retreating = true;

            if (unit.Combat != null)
            {
                unit.Combat.enabled = false;
            }

            unit.Animation?.PlayWeaponState(EUnitCombatState.Hold, immediate: true);
            StartCoroutine(Retreat(unit, carry));
        }

        if (!Cleared && _enemies.Count == 0)
        {
            StartRespite();
        }
    }

    private void StartRespite()
    {
        _resumeAt = Time.time + _respite;
        _waves?.DelayUntil(Time.timeAsDouble + _respite);
        CGameplayStats.Active?.Record("재정비");
        Changed?.Invoke();
    }

    private IEnumerator Retreat(CUnitManager unit, bool carry)
    {
        int version = unit.SpawnVersion;
        GameObject loot = carry ? CarryCarrot(unit) : null;
        Vector3 exit = unit.EntryPoint;
        float checkAt = Time.time + 1f;
        unit.Navigation.RequestMove(exit);
        yield return null;

        while (unit != null && unit.SpawnVersion == version && unit.isActiveAndEnabled && unit.IsAlive)
        {
            Vector3 position = unit.transform.position;

            if (CNavigationScheduler.PlanarDistanceSquared(position, exit) <= 2.5f * 2.5f)
            {
                break;
            }

            if (Time.time >= checkAt)
            {
                checkAt = Time.time + 1f;

                if (unit.Navigation.IsSettled)
                {
                    unit.Navigation.RequestMove(exit);
                }
            }

            yield return null;
        }

        if (loot != null)
        {
            loot.SetActive(false);
            Destroy(loot);
        }

        // Death already started the corpse animation and pool return.
        if (unit != null && unit.isActiveAndEnabled && unit.IsAlive && unit.SpawnVersion == version &&
            (!CUnitObjectPool.HasInstance || !CUnitObjectPool.Instance.TryReturnToPool(unit)))
        {
            Destroy(unit.gameObject);
        }

        if (!Cleared && --_returning == 0)
        {
            StartRespite();
        }
    }

    private GameObject CarryCarrot(CUnitManager unit)
    {
        if (_carrot == null)
        {
            return null;
        }

        Animator animator = unit.GetComponentInChildren<Animator>();
        Transform head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
        GameObject loot = Instantiate(_carrot, unit.transform);
        Renderer model = loot.GetComponentInChildren<Renderer>();
        loot.transform.localScale *= 0.64f / Mathf.Max(0.01f, model.bounds.size.y);
        loot.transform.rotation = unit.transform.rotation * Quaternion.Euler(0, 0, 79);
        Vector3 position = head != null ? head.position + Vector3.up * 0.29f : unit.transform.position + Vector3.up;
        loot.transform.position += position - model.bounds.center;

        if (head != null)
        {
            loot.transform.SetParent(head, true);
        }

        return loot;
    }
}
