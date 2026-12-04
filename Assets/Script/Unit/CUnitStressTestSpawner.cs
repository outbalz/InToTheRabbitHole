using Unity.Profiling;
using UnityEngine;

[DisallowMultipleComponent]
public class CUnitStressTestSpawner : MonoBehaviour
{
    [SerializeField] private int LeaderCount = 5;
    [SerializeField] private int SupportsPerLeader = 20;
    private static readonly ProfilerMarker SpawnMarker = new ProfilerMarker("UnitStressTest.Spawn105Units");

    [SerializeField] private CUnitFactory _factory;
    [SerializeField] private SOUnitDefinition _leaderDefinition;
    [SerializeField] private SOUnitDefinition _supportDefinition;

    private void Start()
    {

        if (!Debug.isDebugBuild)
        {
            return;
        }

        if (_factory == null || _leaderDefinition == null || _supportDefinition == null ||
            _leaderDefinition.Role != EUnitNavigationRole.Leader ||
            _supportDefinition.Role != EUnitNavigationRole.Support || !CPathableGridHandler.HasInstance)
        {
            Debug.LogError("Assign a unit factory, leader and support definitions, and a navigation grid.", this);
            return;
        }

        CGrid<bool> grid = CPathableGridHandler.Grid;
        int leaders = 0;
        int supports = 0;
        int spawnRow = Mathf.RoundToInt((grid.Height - 1) * 0.4f);

        using (SpawnMarker.Auto())
        {

            for (int squad = 0; squad < LeaderCount; squad++)
            {
                int x = Mathf.FloorToInt((squad + 0.5f) * grid.Width / LeaderCount);
                CUnitManager leader = _factory.Spawn(_leaderDefinition, grid.GetWorldPosition(x, spawnRow),
                    Quaternion.identity);

                if (leader == null)
                {
                    continue;
                }

                leaders++;

                for (int slot = 0; slot < SupportsPerLeader; slot++)
                {
                    int columnOffset = (slot % 5 - 2) * 2;
                    int rowOffset = (slot / 5 + 1) * 2;
                    int supportX = Mathf.Clamp(x + columnOffset, 0, grid.Width - 1);
                    int supportY = Mathf.Clamp(spawnRow - rowOffset, 0, grid.Height - 1);
                    CUnitManager support = _factory.Spawn(_supportDefinition,
                        grid.GetWorldPosition(supportX, supportY), Quaternion.identity, leader);

                    if (support != null)
                    {
                        supports++;
                    }

                }

            }

        }

        string summary = $"[Unit stress test] Spawned {leaders}/{LeaderCount} leaders and " +
            $"{supports}/{LeaderCount * SupportsPerLeader} supports.";

        if (leaders == LeaderCount && supports == LeaderCount * SupportsPerLeader)
        {
            Debug.Log(summary, this);
        }

        else
        {
            Debug.LogError(summary, this);
        }

    }
}
