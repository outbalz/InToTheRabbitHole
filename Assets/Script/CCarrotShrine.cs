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
    [SerializeField, Min(1)] private int _perAttack = 25;
    [SerializeField, Min(0.2f)] private float _attackInterval = 2f;
    [SerializeField, Min(5f)] private float _respite = 12f;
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
    private readonly Dictionary<CUnitManager, float> _attacks = new();
    private readonly List<CRule> _offers = new();
    private readonly Dictionary<CRule, int> _picks = new();
    private float _earnedIncome;
    private float _earnedEfficiency;
    private float _nextScan;
    private float _resumeAt;
    private int _highest = 1;

    public int Level { get; private set; } = 1;
    public int Progress { get; private set; }
    public int Required => _required;
    public bool AtMaximum => Level >= _maxLevel;
    public bool BossActive => _waves != null && _waves.BossActive;
    internal CEnemyWaveSpawner AssaultSource => _waves;
    public bool Cleared { get; private set; }
    public bool Ready => !AtMaximum && Progress >= Required && !Choosing && !BossActive && !Cleared;
    public bool Choosing => _offers.Count > 0;
    public bool FirstVisit => Level >= _highest;
    public float IncomeBonus => (Level - 1) * _baseBonus + _earnedIncome;
    public float GreenhouseMultiplier => 1f + (Level - 1) * _greenhouseBonus + _earnedEfficiency;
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
        DebugBuildingsUnlocked = enabled;
        Changed?.Invoke();
    }

    public void DebugFillProgress()
    {
        if (!Cleared && !Choosing && !AtMaximum)
        {
            Progress = Required;
            Changed?.Invoke();
        }
    }

    public void DebugGrantCarrots(int amount)
    {
        CCarrotWallet wallet = GetComponent<CCarrotWallet>();
        wallet.Grant(Mathf.Clamp(amount, 0, int.MaxValue - wallet.Balance));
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

    private void OnKill(CUnitManager unit)
    {
        _attacks.Remove(unit);

        if (unit.gameObject.scene != gameObject.scene || unit.Retreating || Cleared)
        {
            return;
        }

        bool boss = _waves != null && _waves.RecordDefeat(unit);

        if (boss)
        {
            Cleared = AtMaximum && !BossActive;
            Notice?.Invoke($"{unit.Definition.DisplayName} 처치");
        }
        else if (Progress >= Required)
        {
            return;
        }

        Progress = Mathf.Min(Required, Progress + _perKill);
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

        Level++;
        _waves?.CheckMilestone();
        Progress = AtMaximum ? Required : 0;

        if (Level > _highest)
        {
            _highest = Level;
            DrawRewards();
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
        if (type is 2 or 4 or 5)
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

        foreach (CRecruitmentBuilding hall in FindObjectsByType<CRecruitmentBuilding>(FindObjectsSortMode.None))
        {
            if (hall.gameObject.scene != gameObject.scene || !hall.isActiveAndEnabled)
            {
                continue;
            }

            RecordFacility(hall.TypeIndex);

            if (hall.IsOutpost)
            {
                highestTower = Mathf.Max(highestTower, hall.Level);
            }

            if (hall.TypeIndex == 0 && hall.BossDefinition?.BossSkill != null)
            {
                Values.Collect(hall, _owned, pool);
            }
        }

        foreach (SOShrineRewards.EBuilding type in _builtTypes)
        {
            FacilityValues.Collect(type, highestTower, _facilities, pool);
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

    private void Update()
    {
        if (Cleared || Choosing || Time.time < _nextScan || Respite > 0 || !CPathableGridHandler.HasInstance)
        {
            return;
        }

        _nextScan = Time.time + 0.2f;
        CNavigationScheduler map = CPathableGridHandler.Instance.Navigation;

        if (map == null)
        {
            return;
        }

        _enemies.Clear();

        foreach (CUnitManager unit in map.RegisteredUnits)
        {
            if (unit.Role == EUnitNavigationRole.Enemy && unit.IsAlive && !unit.Retreating)
            {
                _enemies.Add(unit);
            }
        }

        foreach (CUnitManager enemy in _enemies)
        {
            int cell = enemy.Navigation.OccupiedCell;

            if (cell < 0 || enemy.Rallying || !enemy.Navigation.IsSettled || enemy.Combat?.CanAdvanceObjective == false ||
                map.ObjectiveStep(cell) != cell)
            {
                _attacks.Remove(enemy);
                continue;
            }

            if (!_attacks.TryGetValue(enemy, out float next))
            {
                _attacks[enemy] = Time.time + _attackInterval;
                continue;
            }

            if (Time.time >= next)
            {
                _attacks[enemy] = Time.time + _attackInterval;
                TakeHit();

                if (Respite > 0)
                {
                    break;
                }
            }
        }
    }

    private void TakeHit()
    {
        CVillageConstruction village = GetComponent<CVillageConstruction>();
        village?.RitualEvent(EOfferingTrigger.Shrine);
        int damage = Mathf.RoundToInt(_perAttack * Mathf.Clamp01(1 - (village?.Blessing(4) ?? 0) * 0.01f));

        if (damage == 0)
        {
            return;
        }

        Progress = Mathf.Max(0, Progress - damage);

        if (Progress == 0)
        {
            bool demoted = Level > 1;

            if (demoted)
            {
                Level--;
                Progress = Mathf.RoundToInt(Required * _afterDemotion);
            }

            _attacks.Clear();
            _resumeAt = Time.time + _respite;
            if (_waves != null)
            {
                _waves.DelayUntil(_resumeAt);
            }

            foreach (CUnitManager enemy in _enemies)
            {
                StartCoroutine(Retreat(enemy));
            }

            Notice?.Invoke(demoted ? $"신단 Lv. {Level} 강등 · 적이 물러납니다" : "적이 당근을 들고 물러납니다");
        }
        else
        {
            Notice?.Invoke($"신단 피격  −{damage}");
        }

        Changed?.Invoke();
    }

    private IEnumerator Retreat(CUnitManager unit)
    {
        int version = unit.SpawnVersion;
        unit.Retreating = true;

        if (unit.Combat != null)
        {
            unit.Combat.enabled = false;
        }

        unit.Navigation.RequestMove(unit.SpawnPoint);
        GameObject loot = CarryCarrot(unit);
        float end = Time.time + Mathf.Min(6, _respite - 1);

        while (unit != null && unit.SpawnVersion == version && unit.isActiveAndEnabled && Time.time < end)
        {
            if (CNavigationScheduler.PlanarDistanceSquared(unit.transform.position, unit.SpawnPoint) < 1f)
            {
                break;
            }

            yield return null;
        }

        Destroy(loot);

        if (unit != null && unit.isActiveAndEnabled && unit.SpawnVersion == version &&
            (!CUnitObjectPool.HasInstance || !CUnitObjectPool.Instance.TryReturnToPool(unit)))
        {
            Destroy(unit.gameObject);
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
