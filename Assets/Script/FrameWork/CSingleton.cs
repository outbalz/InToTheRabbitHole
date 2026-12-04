using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public abstract class CSingleton<T> : MonoBehaviour where T : MonoBehaviour
{
    private static T _instance = null;

    public static T Instance
    {
        get
        {
            if (_instance == null)
            {
                GameObject go = new GameObject(typeof(T).ToString());
                _instance = go.AddComponent<T>();
                Debug.Log($"[CSingleton] no {typeof(T).ToString()} instance was found, new instance was created.");
            }

            return _instance;
        }
    }

    public static bool HasInstance => _instance != null;

    public static T Create()
    {
        return CSingleton<T>.Instance;
    }

    protected virtual void Awake()
    {
        if (_instance == null && _instance != this)
        {
            _instance = this as T;
        }

        else if(_instance != this)
        {
            if (gameObject.GetComponentCount() > 2)
            {
                Destroy(this);
            }

            else
            {
                Destroy(gameObject);
            }
        }
    }

    protected virtual void OnDestroy()
    {
        if(_instance == this)
        {
            _instance = null;
        }
    }
}
