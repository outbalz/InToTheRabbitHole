using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

[BurstCompile]
internal struct SObjectiveFlowJob : IJob
{
    [ReadOnly] public NativeArray<int> Regions;
    public NativeArray<int> Flow;
    public NativeArray<int> Frontier;
    public int Width, Height;
    public float2 Center;
    public float Radius;

    public void Execute()
    {

        for (int i = 0; i < Flow.Length; i++)
        {
            Flow[i] = -1;
        }

        int tail = 0;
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
                    Frontier[tail++] = cell;
                }

            }

        }

        if (tail == 0)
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
                Frontier[tail++] = nearest;
            }

        }

        for (int head = 0; head < tail; head++)
        {
            int cell = Frontier[head];

            for (int d = 0; d < 8; d++)
            {
                int next = CGridSteps.Neighbor(cell, d, Width, Height);

                if (next < 0 || Regions[next] < 0 || Flow[next] >= 0 || !CGridSteps.CanStep(cell, next, Width, Regions))
                {
                    continue;
                }

                Flow[next] = cell;
                Frontier[tail++] = next;
            }

        }

    }
}
