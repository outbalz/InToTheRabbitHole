using System;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class CCarrotWallet : MonoBehaviour
{
    [SerializeField, Min(0)] private int _startingCarrots = 180;
    [SerializeField, Min(0f)] private float _carrotsPerSecond = 5f;
    private double _fraction;
    [SerializeField, InspectorName("게임플레이 통계 기록")] private bool _recordGameplay = true;
    private CGameplayStats _stats;
    public string StatsFolder => _stats?.Folder;
    public void SaveStats() => _stats?.Save();

    private void LateUpdate()
    {
        if (_stats != null && CGameplayStats.Active == _stats)
        {
            _stats.Tick();
        }
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused)
        {
            SaveStats();
        }
    }

    private void OnDisable()
    {
        _stats?.Finish(Shrine != null && Shrine.Cleared ? "클리어" : "종료");
    }

    public int Expense { get; private set; }
    public float NetIncome => CarrotsPerSecond - Expense;

    internal void SetExpense(int value)
    {
        if (Expense != value)
        {
            Expense = value;
            Changed?.Invoke();
        }
    }

    public int Balance { get; private set; }
    [SerializeField, Min(0)] private float _greenhouseIncome;
    public CCarrotShrine Shrine { get; private set; }
    public float SunpatchIncome { get; private set; }
    public float CarrotsPerSecond => _carrotsPerSecond + SunpatchIncome + (Shrine != null ?
        Shrine.IncomeBonus + _greenhouseIncome * Shrine.GreenhouseMultiplier : _greenhouseIncome);
    public event Action Changed;

    internal void SetSunpatchIncome(float income)
    {
        if (!Mathf.Approximately(SunpatchIncome, income))
        {
            SunpatchIncome = income;
            Changed?.Invoke();
        }
    }

    internal void SetGreenhouseIncome(float income)
    {
        if (!Mathf.Approximately(_greenhouseIncome, income))
        {
            _greenhouseIncome = income;
            Changed?.Invoke();
        }
    }

    private void Awake()
    {
        Shrine = GetComponent<CCarrotShrine>();
        Balance = _startingCarrots;

        if (_recordGameplay && Shrine != null)
        {
            _stats = new CGameplayStats(this);
        }
    }

    private void Update()
    {
        if (Shrine != null && Shrine.Cleared)
        {
            return;
        }

        _fraction += (double)Time.deltaTime * CarrotsPerSecond;
        int gained = (int)_fraction;
        _fraction -= gained;

        if (gained > 0)
        {
            Balance += gained;
            CGameplayStats.Active?.Money(gained, "생산");
            Changed?.Invoke();
        }
    }

    internal void Grant(int amount, string reason = "보상")
    {
        Balance += Mathf.Max(0, amount);
        CGameplayStats.Active?.Money(Mathf.Max(0, amount), reason);
        Changed?.Invoke();
    }

    internal bool TrySpend(int amount, string reason = "기타")
    {
        if (amount < 0 || Balance < amount)
        {
            return false;
        }

        Balance -= amount;

        if (amount > 0)
        {
            CGameplayStats.Active?.Money(-amount, reason);
        }

        Changed?.Invoke();
        return true;
    }
}
