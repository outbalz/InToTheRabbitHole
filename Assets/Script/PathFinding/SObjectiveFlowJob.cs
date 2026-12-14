using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

[BurstCompile]
internal struct SObjectiveFlowJob : IJob
{
    [ReadOnly] public NativeArray<int> Regions;
    public NativeArray<int> Flow;
    public NativeArray<SSearchNode> Nodes;
    public NativeArray<int> Heap;
    public int Width, Height;
    public float2 Center;
    public float Radius;

    public void Execute()
    {

        for (int i = 0; i < Flow.Length; i++)
        {
            Flow[i] = -1;
        }

        const long searchStamp = 1;
        SNavigationHeap open = new SNavigationHeap(Nodes, Heap);
        int2 first = math.max(0, (int2)math.ceil(Center - Radius));
        int2 last = math.min(new int2(Width - 1, Height - 1), (int2)math.floor(Center + Radius));
        float radiusSquared = Radius * Radius;

        for (int y = first.y; y <= last.y; y++)
        {

            for (int x = first.x; x <= last.x; x++)
            {
                int cell = x + y * Width;

                if (Regions[cell] >= 0 && math.distancesq(new float2(x, y), Center) <= radiusSquared)
                {
                    Flow[cell] = cell;
                    open.Relax(cell, cell, 0, 0, searchStamp);
                }

            }

        }

        if (open.Count == 0)
        {
            int nearest = -1;
            float best = float.PositiveInfinity;

            for (int cell = 0; cell < Flow.Length; cell++)
            {
                float distance = math.distancesq(new float2(cell % Width, cell / Width), Center);

                if (Regions[cell] >= 0 && distance < best)
                {
                    nearest = cell;
                    best = distance;
                }

            }

            if (nearest >= 0)
            {
                Flow[nearest] = nearest;
                open.Relax(nearest, nearest, 0, 0, searchStamp);
            }

        }

        while (open.Count > 0)
        {
            int cell = open.Pop();
            int baseCost = Nodes[cell].Cost;

            for (int d = 0; d < 8; d++)
            {
                int next = CGridSteps.Neighbor(cell, d, Width, Height);

                if (!CGridSteps.CanStep(cell, next, Width, Regions))
                {
                    continue;
                }

                int cost = baseCost + CGridSteps.Distance(cell, next, Width);

                if (open.Relax(next, cell, cost, 0, searchStamp) ||
                    (cost == Nodes[next].Cost && PointsMoreDirectlyAtObjective(next, cell, Flow[next])))
                {
                    Flow[next] = cell;
                }
            }

        }

    }
    private bool PointsMoreDirectlyAtObjective(int from, int candidate, int previous)
    {
        float2 start = new float2(from % Width, from / Width);
        float2 towardCenter = Center - start;
        float2 candidateDirection = new float2(candidate % Width, candidate / Width) - start;
        float2 previousDirection = new float2(previous % Width, previous / Width) - start;
        return math.dot(math.normalize(candidateDirection), towardCenter) >
            math.dot(math.normalize(previousDirection), towardCenter);
    }
}
