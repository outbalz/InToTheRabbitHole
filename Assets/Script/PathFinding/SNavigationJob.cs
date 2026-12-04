using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

internal enum ENavigationSearch { LeaderPath, FlowField }

internal struct SSearchNode
{
    public long Stamp;
    public int Cost, Priority, Parent, HeapIndex;
}

[BurstCompile]
internal struct SNavigationJob : IJob
{
    public int Width, Height, ClusterSize, Start, Goal;
    public long Stamp;
    public ENavigationSearch Mode;
    [ReadOnly] public NativeArray<int> Regions, RegionCells, EdgeStarts, Neighbors;
    public NativeArray<SSearchNode> Nodes;
    public NativeArray<int> Heap;
    public NativeArray<long> Corridor;
    public NativeArray<int> Flow;
    private int _count;

    public void Execute()
    {

        if (Mode == ENavigationSearch.FlowField)
        {

            for (int i = 0; i < Flow.Length; i++)
            {
                Flow[i] = -1;
            }

            SearchCells(Goal, true);
            return;
        }

        if (TryDirectPath())
        {
            return;
        }

        int source = Regions[Start];
        int destination = Regions[Goal];
        Relax(source, -1, 0, 0, Stamp);

        while (_count > 0)
        {
            int region = Pop();

            if (region == destination)
            {

                for (int r = region; r >= 0; r = Nodes[r].Parent)
                {
                    Corridor[r] = Stamp;
                }

                _count = 0;
                SearchCells(Start, false);
                return;
            }

            for (int e = EdgeStarts[region]; e < EdgeStarts[region + 1]; e++)
            {
                int next = Neighbors[e];
                int a = RegionCells[next], b = RegionCells[destination];
                int dx = math.abs(a % Width / ClusterSize - b % Width / ClusterSize);
                int dy = math.abs(a / Width / ClusterSize - b / Width / ClusterSize);
                Relax(next, region, Nodes[region].Cost + 1, math.max(dx, dy), Stamp);
            }

        }

    }

    private bool TryDirectPath()
    {
        int x = Start % Width;
        int y = Start / Width;
        int dx = Goal % Width - x;
        int dy = Goal / Width - y;
        int steps = math.max(math.abs(dx), math.abs(dy));
        int previous = Start;

        for (int i = 1; i <= steps; i++)
        {
            int nextX = x + (int)math.round(dx * (i / (float)steps));
            int nextY = y + (int)math.round(dy * (i / (float)steps));
            int cell = nextX + nextY * Width;

            if (!CGridSteps.CanStep(previous, cell, Width, Regions))
            {
                return false;
            }

            Heap[i - 1] = cell;
            previous = cell;
        }

        Nodes[Start] = new SSearchNode { Stamp = -Stamp, Parent = -1 };
        previous = Start;

        for (int i = 0; i < steps; i++)
        {
            int cell = Heap[i];
            Nodes[cell] = new SSearchNode { Stamp = -Stamp, Parent = previous };
            previous = cell;
        }

        return true;
    }

    private void SearchCells(int seed, bool flow)
    {
        // Negative stamps distinguish tile state from region state in the same slot.
        Relax(seed, -1, 0, 0, -Stamp);

        while (_count > 0)
        {
            int cell = Pop();

            if (flow)
            {
                Flow[cell] = Nodes[cell].Parent;
            }

            else if (cell == Goal)
            {
                return;
            }

            for (int d = 0; d < 8; d++)
            {
                int next = CGridSteps.Neighbor(cell, d, Width, Height);

                if (!CGridSteps.CanStep(cell, next, Width, Regions))
                {
                    continue;
                }

                if (!flow && Corridor[Regions[next]] != Stamp)
                {
                    continue;
                }

                int cost = Nodes[cell].Cost + CGridSteps.Distance(cell, next, Width);
                int heuristic = flow ? 0 : CGridSteps.Distance(next, Goal, Width);
                Relax(next, cell, cost, heuristic, -Stamp);
            }

        }

    }

    // Indexed binary min-heap. A lower cost only needs a sift toward the root.
    private void Relax(int id, int parent, int cost, int heuristic, long stamp)
    {
        SSearchNode node = Nodes[id];

        if (node.Stamp == stamp && cost >= node.Cost)
        {
            return;
        }

        int slot = node.Stamp == stamp ? node.HeapIndex : _count++;
        node.Stamp = stamp;
        node.Cost = cost;
        node.Parent = parent;
        node.Priority = cost + heuristic;

        while (slot > 0)
        {
            int above = (slot - 1) / 2;
            int other = Heap[above];

            if (Nodes[other].Priority <= node.Priority)
            {
                break;
            }

            Place(other, slot);
            slot = above;
        }

        node.HeapIndex = slot;
        Nodes[id] = node;
        Heap[slot] = id;
    }

    private void Place(int id, int slot)
    {
        Heap[slot] = id;
        SSearchNode node = Nodes[id];
        node.HeapIndex = slot;
        Nodes[id] = node;
    }

    private int Pop()
    {
        int result = Heap[0];
        int last = Heap[--_count];

        if (_count == 0)
        {
            return result;
        }

        int slot = 0;

        while (slot * 2 + 1 < _count)
        {
            int child = slot * 2 + 1;

            if (child + 1 < _count && Nodes[Heap[child + 1]].Priority < Nodes[Heap[child]].Priority)
            {
                child++;
            }

            if (Nodes[last].Priority <= Nodes[Heap[child]].Priority)
            {
                break;
            }

            Place(Heap[child], slot);
            slot = child;
        }

        Place(last, slot);
        return result;
    }
}
