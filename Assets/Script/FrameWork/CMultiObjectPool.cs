using System.Collections.Generic;
using UnityEngine;

public interface IPoolabeSO<T> where T : MonoBehaviour
{
    T Prefab { get; }
}

public class CMultiObjectPool<TPool, TReuslt, TSO> : CSingleton<TPool>
    where TPool : MonoBehaviour where TReuslt : MonoBehaviour where TSO : IPoolabeSO<TReuslt>
{
    [SerializeField] protected TSO[] _so;
    [SerializeField, Min(0)] protected int _prewarmCount;
    [SerializeField] protected Transform _poolRoot;

    protected readonly Dictionary<TSO, Queue<TReuslt>> _pool = new Dictionary<TSO, Queue<TReuslt>>();
    protected readonly Dictionary<TSO, List<TReuslt>> _liveList = new Dictionary<TSO, List<TReuslt>>();
    private readonly Dictionary<TReuslt, TSO> _rented = new Dictionary<TReuslt, TSO>();
    private Transform _inactiveRoot;

    protected override void Awake()
    {
        base.Awake();

        if ((MonoBehaviour)Instance == this)
        {
            PrefabCheck();
            Prewarm();
        }

    }

    protected virtual void PrefabCheck()
    {
        // The definitions assigned in the Inspector are optional prewarm entries.
    }

    public void CreatePoolRoot()
    {

        if (_inactiveRoot != null)
        {
            return;
        }

        GameObject root = new GameObject("Inactive " + typeof(TReuslt).Name + " Pool");
        root.SetActive(false);
        _inactiveRoot = root.transform;
        _inactiveRoot.SetParent(_poolRoot != null ? _poolRoot : transform, false);
    }

    public void Prewarm()
    {

        if (_so == null)
        {
            return;
        }

        foreach (TSO definition in _so)
        {

            if (!HasPrefab(definition))
            {
                continue;
            }

            Queue<TReuslt> available = GetQueue(definition);

            for (int i = available.Count + _liveList[definition].Count; i < _prewarmCount; i++)
            {
                available.Enqueue(CreateInactive(definition));
            }

        }

    }

    // Prepare a single inactive instance without renting it or activating its hierarchy.
    internal bool TryPrewarmOne(TSO definition, int target)
    {

        if (!HasPrefab(definition) || target <= 0)
        {
            return false;
        }

        Queue<TReuslt> available = GetQueue(definition);

        if (available.Count >= target)
        {
            return false;
        }

        available.Enqueue(CreateInactive(definition));
        return true;
    }

    public TReuslt GetFromPool(TSO so)
    {

        if (!HasPrefab(so))
        {
            return null;
        }

        Queue<TReuslt> available = GetQueue(so);
        TReuslt obj = null;

        while (obj == null && available.Count > 0)
        {
            obj = available.Dequeue();
        }

        if (obj == null)
        {
            obj = CreateInactive(so);
        }

        obj.transform.SetParent(_poolRoot, false);
        _rented.Add(obj, so);
        _liveList[so].Add(obj);
        return obj;
    }

    public void ReturnToPool(TReuslt obj, TSO so)
    {

        if (obj != null && _rented.TryGetValue(obj, out TSO rentedFrom) &&
            EqualityComparer<TSO>.Default.Equals(rentedFrom, so))
        {
            TryReturnToPool(obj);
        }

    }

    public bool TryReturnToPool(TReuslt obj)
    {

        if (obj == null || !_rented.TryGetValue(obj, out TSO definition))
        {
            return false;
        }

        _rented.Remove(obj);
        _liveList[definition].Remove(obj);
        obj.gameObject.SetActive(false);
        CreatePoolRoot();
        obj.transform.SetParent(_inactiveRoot, false);
        _pool[definition].Enqueue(obj);
        return true;
    }

    public List<TReuslt> GetAliveList(TSO so) => _liveList[so];

    private static bool HasPrefab(TSO definition) =>
        definition != null && (definition is not Object asset || asset != null) && definition.Prefab != null;

    private Queue<TReuslt> GetQueue(TSO definition)
    {

        if (!_pool.TryGetValue(definition, out Queue<TReuslt> available))
        {
            available = new Queue<TReuslt>();
            _pool.Add(definition, available);
            _liveList.Add(definition, new List<TReuslt>());
        }

        return available;
    }

    private TReuslt CreateInactive(TSO definition)
    {
        CreatePoolRoot();
        TReuslt obj = Instantiate(definition.Prefab, _inactiveRoot, false);
        obj.gameObject.SetActive(false);
        return obj;
    }

    protected override void OnDestroy()
    {

        foreach (TReuslt obj in _rented.Keys)
        {

            if (obj != null)
            {
                Destroy(obj.gameObject);
            }

        }

        if (_inactiveRoot != null)
        {
            Destroy(_inactiveRoot.gameObject);
        }

        base.OnDestroy();
    }
}
