using System.Collections.Generic;
using UnityEngine;

internal sealed class CUnitCorpseRegistry
{
    private readonly LinkedList<CUnitHealth> _oldestFirst = new LinkedList<CUnitHealth>();
    private readonly Dictionary<Vector2Int, LinkedListNode<CUnitHealth>> _byCell =
        new Dictionary<Vector2Int, LinkedListNode<CUnitHealth>>();

    internal void Add(CUnitHealth corpse, Vector2Int cell, int limit)
    {

        if (_byCell.TryGetValue(cell, out LinkedListNode<CUnitHealth> previous))
        {
            previous.Value.BeginSinking();
        }

        LinkedListNode<CUnitHealth> node = _oldestFirst.AddLast(corpse);
        _byCell.Add(cell, node);
        corpse.TrackCorpse(this, cell);

        while (_oldestFirst.Count > Mathf.Max(0, limit))
        {
            _oldestFirst.First.Value.BeginSinking();
        }

    }

    internal void Remove(Vector2Int cell)
    {

        if (_byCell.Remove(cell, out LinkedListNode<CUnitHealth> node))
        {
            _oldestFirst.Remove(node);
        }

    }
}
