using System.Collections.Generic;
using UnityEngine;

public class CPathFinder
{
    private CPathNodeGrid _grid;
    public CPathFinder(CPathNodeGrid grid)
    {
        _grid = grid;
    }

    public Stack<CPathNode> FindPath(Vector3 startWorldPosition, Vector3 endWorldPosition)
    {
        _grid.GetXY(startWorldPosition, out int startX, out int startY);
        _grid.GetXY(endWorldPosition, out int endX, out int endY);

        CPathNode startNode = _grid.GetValue(startX, startY);
        CPathNode endNode = _grid.GetValue(endX, endY);

        List<CPathNode> openList = new List<CPathNode> { startNode };
        HashSet<CPathNode> closedList = new HashSet<CPathNode>();

        while (openList.Count > 0)
        {
            CPathNode currentNode = openList[0];
            for (int i = 1; i < openList.Count; i++)
            {
                if (openList[i]._fCost < currentNode._fCost ||
                    (openList[i]._fCost == currentNode._fCost && openList[i]._hCost < currentNode._hCost))
                {
                    currentNode = openList[i];
                }
            }

            openList.Remove(currentNode);
            closedList.Add(currentNode);

            if (currentNode == endNode)
            {
                return RetracePath(startNode, endNode);
            }

            foreach (CPathNode neighbor in GetNeighbors(currentNode))
            {
                if (!neighbor._isWalkable || closedList.Contains(neighbor))
                {
                    continue;
                }

                int newMovementCostToNeighbor = currentNode._gCost + GetDistance(currentNode, neighbor);
                if (newMovementCostToNeighbor < neighbor._gCost || !openList.Contains(neighbor))
                {
                    neighbor._gCost = newMovementCostToNeighbor;
                    neighbor._hCost = GetDistance(neighbor, endNode);
                    neighbor._fCost = neighbor._gCost + neighbor._hCost;
                    neighbor._cameFromNode = currentNode;

                    if (!openList.Contains(neighbor))
                    {
                        openList.Add(neighbor);
                    }
                }
            }
        }
        
        Debug.LogWarning("No path found from " + startWorldPosition + " to " + endWorldPosition);
        return null; // No path found
    }

    /*
    private List<CPathNode> RetracePath(CPathNode startNode, CPathNode endNode)
    {
        List<CPathNode> path = new List<CPathNode>();
        CPathNode currentNode = endNode;

        while (currentNode != startNode)
        {
            path.Add(currentNode);
            currentNode = currentNode._cameFromNode;
        }

        path.Reverse();

        return path;
    }*/

    private Stack<CPathNode> RetracePath(CPathNode startNode, CPathNode endNode)
    {
        Stack<CPathNode> path = new Stack<CPathNode>();
        CPathNode currentNode = endNode;

        while (currentNode != startNode)
        {
            path.Push(currentNode);
            currentNode = currentNode._cameFromNode;
        }

        return path;
    }

    private List<CPathNode> GetNeighbors(CPathNode node)
    {
        List<CPathNode> neighbors = new List<CPathNode>();
        for (int x = -1; x <= 1; x++)
        {
            for (int y = -1; y <= 1; y++)
            {
                if (x == 0 && y == 0)
                {
                    continue;
                }

                int checkX = node.X + x;
                int checkY = node.Y + y;

                if (checkX >= 0 && checkX < _grid.Width && checkY >= 0 && checkY < _grid.Height)
                {
                    neighbors.Add(_grid.GetValue(checkX, checkY));
                }
            }
        }

        return neighbors;
    }

    private int GetDistance(CPathNode nodeA, CPathNode nodeB)
    {
        int dstX = Mathf.Abs(nodeA.X - nodeB.X);
        int dstY = Mathf.Abs(nodeA.Y - nodeB.Y);

        if (dstX > dstY)
        {
            return 14 * dstY + 10 * (dstX - dstY);
        }
            
        return 14 * dstX + 10 * (dstY - dstX);
    }

    public void SetWalkable(int x, int y, bool isWalkable)
    {
        CPathNode node = _grid.GetValue(x, y);
        if (node != null)
        {
            node._isWalkable = isWalkable;
        }
    }

    public bool IsWalkable(int x, int y)
    {
        CPathNode node = _grid.GetValue(x, y);
        return node != null && node._isWalkable;
    }

    public CPathNodeGrid GetGrid()
    {
        return _grid;
    }

    public void SetGrid(CPathNodeGrid grid)
    {
        _grid = grid;
    }

    public void SetGrid(CGrid<bool> grid)
    {
        _grid = new CPathNodeGrid(grid);
    }

    public void SetGrid(CGrid<CPathNode> grid)
    {
        _grid = new CPathNodeGrid(grid.Width, grid.Height, grid.CellSize, grid.OriginPosition);
        for (int i = 0; i < grid.Width; i++)
        {
            for (int j = 0; j < grid.Height; j++)
            {
                _grid.SetValue(i, j, grid.GetValue(i, j));
            }
        }
    }

    public void UpdateGrid(CGrid<bool> grid)
    {
        for (int i = 0; i < grid.Width; i++)
        {
            for (int j = 0; j < grid.Height; j++)
            {
                bool isWalkable = grid.GetValue(i, j);
                CPathNode pathNode = _grid.GetValue(i, j);

                if (pathNode != null)
                {
                    pathNode._isWalkable = isWalkable;
                }
            }
        }
    }
}

public class CPathNodeGrid : CGrid<CPathNode>
{
    public CPathNodeGrid(int width, int height, float cellSize, Vector3 originPosition, bool showDebugLine = false) 
        : base(width, height, cellSize, originPosition, showDebugLine)
    {
    }

    public CPathNodeGrid(CGrid<bool> grid, bool showDebugLine = false) 
        : base(grid.Width, grid.Height, grid.CellSize, grid.OriginPosition, showDebugLine)
    {
        for (int i = 0; i < grid.Width; i++)
        {
            for (int j = 0; j < grid.Height; j++)
            {
                bool isWalkable = grid.GetValue(i, j);
                CPathNode pathNode = new CPathNode(this, i, j, isWalkable);
                SetValue(i, j, pathNode);
            }
        }
    }
}

public class CPathNode
{
    private CPathNodeGrid _grid;
    private int _x;
    private int _y;

    public int _gCost;
    public int _hCost;
    public int _fCost;

    public int X => _x;
    public int Y => _y;

    public CPathNode _cameFromNode;

    public bool _isWalkable;

    public CPathNode(CPathNodeGrid grid, int x, int y, bool isWalkable = true)
    {
        _grid = grid;
        _x = x;
        _y = y;
        _isWalkable = isWalkable;
    }
}