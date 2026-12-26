using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(CUnitObjectPool))]
public class CUnitFactory : CMultiObjectPoolFactory<CUnitFactory, CUnitObjectPool, CUnitManager, SOUnitDefinition>
{
    [SerializeField, Min(0), Tooltip("초과 관통력 전환 효율(%). 100이면 관통력 110%에서 해당 공격 위력의 10%를 추가합니다.")]
    private float _overflowEfficiency = 100f;
    internal static float OverflowFactor => HasInstance ? Mathf.Max(0f, Instance._overflowEfficiency) * 0.01f : 1f;

    protected override void PoolCheck()
    {

        if (_pool == null)
        {
            _pool = GetComponent<CUnitObjectPool>();
        }

        base.PoolCheck();
    }

    internal bool TryPrepareEnemy(SOUnitDefinition definition, int target) =>
        isActiveAndEnabled && _pool != null && _pool.TryPrewarmOne(definition, target);

    public CUnitManager Spawn(SOUnitDefinition definition, Vector3 position,
        Quaternion rotation, CUnitManager leader = null, Transform parent = null) =>
        SpawnInternal(definition, position, rotation, leader, parent, false);

    internal CUnitManager SpawnFromBuilding(SOUnitDefinition definition, Vector3 position, Quaternion rotation,
        CUnitManager leader) => SpawnInternal(definition, position, rotation, leader, null, true);

    private CUnitManager SpawnInternal(SOUnitDefinition definition, Vector3 position,
        Quaternion rotation, CUnitManager leader, Transform parent, bool allowReserve)
    {

        if (!isActiveAndEnabled || _pool == null || definition == null || definition.Prefab == null ||
            !CPathableGridHandler.HasInstance || CPathableGridHandler.Instance.Navigation == null)
        {
            return null;
        }

        if (definition.Role == EUnitNavigationRole.Support &&
            (leader == null ? !allowReserve : !leader.CanBeSelected || !leader.IsRegistered))
        {
            Debug.LogWarning("Spawning a support requires an active leader registered on the grid.", this);
            return null;
        }

        Transform spawnParent = parent != null ? parent : transform;

        if (!spawnParent.gameObject.activeInHierarchy)
        {
            return null;
        }

        CUnitManager unit = _pool.GetFromPool(definition);

        if (unit == null)
        {
            return null;
        }

        unit.transform.SetParent(spawnParent, false);
        unit.transform.SetPositionAndRotation(position, rotation);

        if (unit.InitializeSpawn(definition, leader))
        {
            unit.gameObject.SetActive(true);

            if (unit.isActiveAndEnabled && unit.IsRegistered)
            {
                return unit;
            }

        }

        _pool.TryReturnToPool(unit);
        return null;
    }

    public bool Despawn(CUnitManager unit) => _pool != null && _pool.TryReturnToPool(unit);

    public override CUnitManager Creat()
    {
        Debug.LogWarning("A unit definition is required.", this);
        return null;
    }

    public override CUnitManager Creat(Transform tr) => Creat();

    public override CUnitManager Creat(SOUnitDefinition so) =>
        Spawn(so, transform.position, transform.rotation);

    public override CUnitManager Creat(SOUnitDefinition so, Transform tr) =>
        tr != null ? Spawn(so, tr.position, tr.rotation, parent: tr) : Creat(so);
}
