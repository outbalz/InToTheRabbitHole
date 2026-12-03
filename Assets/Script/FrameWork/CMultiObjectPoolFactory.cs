using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CMultiObjectPoolFactory<TFactoy, TPool, TReuslt, TSO> : CFactory<TFactoy, TReuslt> 
    where TFactoy : MonoBehaviour where TReuslt : MonoBehaviour where TPool : CMultiObjectPool<TPool, TReuslt, TSO> where TSO : IPoolabeSO<TReuslt>
{
    #region inspector
    [SerializeField] protected CMultiObjectPool<TPool, TReuslt, TSO> _pool;
    #endregion

    protected override void Awake()
    {
        base.Awake();

        PoolCheck();
    }

    protected virtual void PoolCheck() 
    {
        if(_pool == null)
        {
            Debug.LogWarning("Object pool is not assigned in the inspector.");
            enabled = false;
            return;
        }

        else
        {
            _pool.Prewarm();
        }
    }


    public TReuslt Creat(TSO so)
    {
        return _pool.GetFromPool(so);
    }

    public TReuslt Creat(TSO so, Transform tr)
    {
        TReuslt obj = _pool.GetFromPool(so);

        if (obj == null)
        {
            return null;
        }

        obj.transform.SetParent(tr);

        return obj;
    }
}
