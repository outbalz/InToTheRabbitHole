using UnityEngine;

public class CMultiObjectPoolFactory<TFactoy, TPool, TReuslt, TSO> : CFactory<TFactoy, TReuslt>
    where TFactoy : MonoBehaviour where TReuslt : MonoBehaviour
    where TPool : CMultiObjectPool<TPool, TReuslt, TSO> where TSO : IPoolabeSO<TReuslt>
{
    [SerializeField] protected CMultiObjectPool<TPool, TReuslt, TSO> _pool;

    protected override void PrefabCheck() => PoolCheck();

    protected virtual void PoolCheck()
    {

        if (_pool == null)
        {
            Debug.LogWarning("Object pool is not assigned in the inspector.", this);
            enabled = false;
        }

    }

    public virtual TReuslt Creat(TSO so) => _pool != null ? _pool.GetFromPool(so) : null;

    public virtual TReuslt Creat(TSO so, Transform tr)
    {
        TReuslt obj = Creat(so);

        if (obj != null)
        {
            obj.transform.SetParent(tr);
        }

        return obj;
    }
}
