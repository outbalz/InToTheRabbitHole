using UnityEngine;

[DisallowMultipleComponent]
public class CEnemyMarchObjective : MonoBehaviour
{
    [SerializeField] private Transform _destination;
    [SerializeField, Min(0.1f)] private float _arrivalRadius = 4.5f;

    internal Vector3 Position => _destination != null ? _destination.position : transform.position;
    internal float ArrivalRadius => Mathf.Max(0.1f, _arrivalRadius);

    private void OnEnable() => RefreshObjective();
    private void OnDisable() => RefreshObjective();

    private void RefreshObjective()
    {

        if (CPathableGridHandler.HasInstance)
        {
            CPathableGridHandler.Instance.InvalidateEnemyObjective();
        }

    }
}
