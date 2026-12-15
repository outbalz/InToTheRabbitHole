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
    [Header("Building progression")]
    [SerializeField] private SOShrineRewards _rewardSettings;
    [SerializeField, Range(1, 9)] private int _startingHalls = 2;
    [SerializeField, Min(1)] private int _startingHouses = 6;
    [SerializeField, Min(1)] private int _startingOutposts = 2;
    [SerializeField, Min(1)] private int _startingGreenhouses = 2;
    [SerializeField, Min(1)] private int _startingClinics = 2;
    [SerializeField, Min(1)] private int _startingArmories = 2;

    private readonly List<CUnitManager> _enemies = new();
    private readonly Dictionary<CUnitManager, float> _attacks = new();
    private readonly List<CRule> _offers = new();
    private readonly Dictionary<CRule, int> _picks = new();
    private float _earnedIncome;
    private float _earnedEfficiency;
    private readonly int[] _unlocked = { 1, 1, 1, 1, 1, 1 };
    private int[] _limits;
    private float _nextScan;
    private float _resumeAt;
    private int _highest = 1;

    public int Level { get; private set; } = 1;
    public int Progress { get; private set; }
    public int Required => _required;
    public bool AtMaximum => Level >= _maxLevel;
    public bool Ready => !AtMaximum && Progress >= Required && !Choosing;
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

    internal int Limit(int type) => _limits[type];
    internal int Unlocked(int type) => _unlocked[type];

    private void Awake()
    {
        _limits = new[] { _startingHalls, _startingHouses, _startingOutposts,
            _startingGreenhouses, _startingClinics, _startingArmories };
    }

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

        if (unit.gameObject.scene != gameObject.scene || unit.Retreating || Progress >= Required)
        {
            return;
        }

        Progress = Mathf.Min(Required, Progress + _perKill);
        Changed?.Invoke();
    }

    public void Upgrade()
    {
        if (!Ready)
        {
            return;
        }

        Level++;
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

    private void DrawRewards()
    {
        List<CRule> pool = new();

        foreach (CRule rule in _rewardSettings.Rules)
        {
            int type = (int)rule.Building;
            _picks.TryGetValue(rule, out int taken);

            if (rule.Weight <= 0 || rule.Amount <= 0 || Level < rule.MinLevel || Level > rule.MaxLevel ||
                (rule.MaxPicks > 0 && taken >= rule.MaxPicks) ||
                (rule.Effect == EReward.Unlock && _unlocked[type] >= 5) ||
                (rule.Effect == EReward.Capacity && type == 0 && _limits[type] >= 9))
            {
                continue;
            }

            pool.Add(rule);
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
            pool.RemoveAll(r => r.Effect == pick.Effect &&
                (r.Effect is not (EReward.Unlock or EReward.Capacity) || r.Building == pick.Building));
        }

        AddReserve(EReward.Carrots, "당근 보급", _rewardSettings.ReserveCarrots);
        AddReserve(EReward.Income, "기본 수입 증가", _rewardSettings.ReserveIncome);
        AddReserve(EReward.Greenhouse, "온실 효율 증가", _rewardSettings.ReserveGreenhousePercent);
    }

    private void AddReserve(EReward effect, string title, float amount)
    {
        if (_offers.Count < 3 && !_offers.Exists(rule => rule.Effect == effect))
        {
            _offers.Add(new CRule { Effect = effect, Title = title, Amount = amount });
        }
    }

    internal CRule Reward(int index) => _offers[index];

    private static int Units(CRule rule) => Mathf.Max(1, Mathf.RoundToInt(rule.Amount));

    private int Result(CRule rule)
    {
        int type = (int)rule.Building;
        return rule.Effect == EReward.Unlock ? Mathf.Min(5, _unlocked[type] + Units(rule)) :
            Mathf.Min(type == 0 ? 9 : int.MaxValue, _limits[type] + Units(rule));
    }

    public string Offer(int index)
    {
        CRule reward = _offers[index];
        int type = (int)reward.Building;
        return reward.Effect switch
        {
            EReward.Unlock => $"강화 해금  Lv. {_unlocked[type]} → {Result(reward)}",
            EReward.Capacity => $"건설 상한  {_limits[type]} → {Result(reward)}",
            EReward.Carrots => $"당근 +{Units(reward)}개",
            EReward.Income => $"초당 당근 +{reward.Amount:0.##}",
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
        int type = (int)reward.Building;
        string label = $"{reward.Title} · {Offer(index)}";
        _picks.TryGetValue(reward, out int taken);
        _picks[reward] = taken + 1;
        _offers.Clear();

        switch (reward.Effect)
        {
            case EReward.Unlock:
                _unlocked[type] = Result(reward);
                break;
            case EReward.Capacity:
                _limits[type] = Result(reward);
                break;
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
        if (Choosing || Time.time < _nextScan || Respite > 0 || !CPathableGridHandler.HasInstance)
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

            if (cell < 0 || !enemy.Navigation.IsSettled || enemy.Combat?.CanAdvanceObjective == false ||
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
        Progress = Mathf.Max(0, Progress - _perAttack);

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
            Notice?.Invoke($"신단 피격  −{_perAttack}");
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
