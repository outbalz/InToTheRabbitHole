using System;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class CCarrotWallet : MonoBehaviour
{
    [SerializeField, Min(0)] private int _startingCarrots = 180;
    [SerializeField, Min(0f)] private float _carrotsPerSecond = 5f;
    private double _fraction;

    public int Balance { get; private set; }
    public float CarrotsPerSecond => _carrotsPerSecond;
    public event Action Changed;

    private void Awake() => Balance = _startingCarrots;

    private void Update()
    {
        _fraction += (double)Time.deltaTime * _carrotsPerSecond;
        int gained = (int)_fraction;
        _fraction -= gained;

        if (gained > 0)
        {
            Balance += gained;
            Changed?.Invoke();
        }
    }

    internal bool TrySpend(int amount)
    {
        if (amount < 0 || Balance < amount)
        {
            return false;
        }

        Balance -= amount;
        Changed?.Invoke();
        return true;
    }
}
