using UnityEngine;

public class CPathableGridHandler : CSingleton<CPathableGridHandler>
{
    [SerializeField] private LayerMask _pathBlockLayerMask;
    [SerializeField] private int _gridWidth = 10;
    [SerializeField] private int _gridHeight = 10;
    [SerializeField] private bool _drawDebug = true;

    private CGrid<bool> _grid;

    void Start()
    {
        _grid = new CGrid<bool>(_gridWidth, _gridHeight, 1f, transform.position, _drawDebug);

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
    }

}
