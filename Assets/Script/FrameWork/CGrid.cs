using UnityEngine;

public class CGrid<T>
{
    private int _width;
    private int _height;
    private float _cellSize;
    private Vector3 _originPosition;
    private T[,] _gridArray;
    private readonly float[,] _surfaceHeights;

    public int Width => _width;
    public int Height => _height;
    public float CellSize => _cellSize;
    public Vector3 OriginPosition => _originPosition;

    public T this[int x, int y]
    {
        get { return GetValue(x, y); }
        set { SetValue(x, y, value); }
    }

    public CGrid(int width, int height, float cellSize, Vector3 originPosition, bool showDebugLine = false,
        float[,] surfaceHeights = null)
    {
        _width = width;
        _height = height;
        _cellSize = cellSize;
        _originPosition = originPosition;
        _gridArray = new T[width, height];
        _surfaceHeights = surfaceHeights;

        if (showDebugLine)
        {

            Vector3 corner = _originPosition - new Vector3(_cellSize, 0f, _cellSize) * 0.5f;

            for (int x = 0; x <= _width; x++)
            {
                Vector3 start = corner + Vector3.right * (x * _cellSize);
                Debug.DrawLine(start, start + Vector3.forward * (_height * _cellSize), Color.white, 100f);
            }

            for (int y = 0; y <= _height; y++)
            {
                Vector3 start = corner + Vector3.forward * (y * _cellSize);
                Debug.DrawLine(start, start + Vector3.right * (_width * _cellSize), Color.white, 100f);
            }

        }

    }

    public Vector3 GetWorldPosition(int x, int y)
    {
        Vector3 position = new Vector3(x, 0f, y) * _cellSize + _originPosition;

        if (_surfaceHeights != null && x >= 0 && x < _width && y >= 0 && y < _height)
        {
            position.y = _surfaceHeights[x, y];
        }

        return position;
    }

    public float GetSurfaceHeight(Vector3 position)
    {

        if (_surfaceHeights == null)
        {
            return _originPosition.y;
        }

        float x = Mathf.Clamp((position.x - _originPosition.x) / _cellSize, 0f, _width - 1);
        float y = Mathf.Clamp((position.z - _originPosition.z) / _cellSize, 0f, _height - 1);
        int left = (int)x;
        int bottom = (int)y;
        int right = Mathf.Min(left + 1, _width - 1);
        int top = Mathf.Min(bottom + 1, _height - 1);
        return Mathf.Lerp(Mathf.Lerp(_surfaceHeights[left, bottom], _surfaceHeights[right, bottom], x - left),
            Mathf.Lerp(_surfaceHeights[left, top], _surfaceHeights[right, top], x - left), y - bottom);
    }

    public void GetXY(Vector3 worldPosition, out int x, out int y)
    {
        x = Mathf.FloorToInt((worldPosition.x - _originPosition.x) / _cellSize + 0.5f);
        y = Mathf.FloorToInt((worldPosition.z - _originPosition.z) / _cellSize + 0.5f);
    }

    public void SetValue(int x, int y, T value)
    {

        if (x >= 0 && y >= 0 && x < _width && y < _height)
        {
            _gridArray[x, y] = value;
        }

    }

    public T GetValue(int x, int y)
    {

        if (x >= 0 && y >= 0 && x < _width && y < _height)
        {
            return _gridArray[x, y];
        }

        else
        {
            return default(T);
        }

    }

    public T GetValue(Vector3 worldPosition)
    {
        GetXY(worldPosition, out int x, out int y);
        return GetValue(x, y);
    }

}
