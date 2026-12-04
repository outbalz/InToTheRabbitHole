using UnityEngine;

[DefaultExecutionOrder(-100)]
public class CPathableGridHandler : CSingleton<CPathableGridHandler>
{
    #region inspector
    [SerializeField] private LayerMask _pathBlockLayerMask;
    [SerializeField] private int _gridWidth = 10;
    [SerializeField] private int _gridHeight = 10;
    [SerializeField] private bool _drawDebug = true;
    [SerializeField, Min(0.1f)] private float _cellSize = 1f;
    [SerializeField, Min(1)] private int _clusterSize = 8;
    [SerializeField, Min(1)] private int _maxConcurrentJobs = 4;
    internal CNavigationScheduler Navigation { get; private set; }
    #endregion

    #region private var
    private CGrid<bool> _grid;
    #endregion

    #region property
    public static CGrid<bool> Grid => Instance._grid;
    #endregion

    protected override void Awake()
    {
        base.Awake();

        if (Instance != this)
        {
            return;
        }

        _grid = new CGrid<bool>(_gridWidth, _gridHeight, _cellSize, transform.position, _drawDebug);

        for (int i = 0; i < _grid.Width; i++)
        {

            for (int j = 0; j < _grid.Height; j++)
            {
                Vector3 pos = _grid.GetWorldPosition(i, j);

                if (Physics.CheckBox(pos, new Vector3(_grid.CellSize, _grid.CellSize, _grid.CellSize) * 0.5f, Quaternion.identity, _pathBlockLayerMask))
                {
                    _grid.SetValue(i, j, false);
                }

                else
                {
                    _grid.SetValue(i, j, true);
                }

            }

        }

        Navigation = new CNavigationScheduler(_grid, Mathf.Max(1, _clusterSize), Mathf.Max(1, _maxConcurrentJobs));
    }

    private void LateUpdate() => Navigation?.Tick();

    protected override void OnDestroy()
    {
        Navigation?.Dispose();
        Navigation = null;
        base.OnDestroy();
    }

}
