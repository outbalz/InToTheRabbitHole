using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using Unity.Collections;
using Unity.Mathematics;

// One region per connected component inside each square cluster.
internal sealed class CNavigationMap : IDisposable
{
    public readonly int Width, Height, ClusterSize;
    public readonly NativeArray<int> Regions, EdgeStarts, Neighbors, RegionCells;
    private readonly int[] _connectivity;

    // Allocate on the main thread. Only the initial map has a worker, which owns
    // Regions exclusively until Finish returns. Rebuilds during play stay synchronous.
    internal sealed class CBuild : IDisposable
    {
        internal readonly int Width, Height, ClusterSize;
        internal NativeArray<int> Regions;
        internal int[] Connectivity, Seeds, Starts, Links;
        private System.Threading.Tasks.Task _work;
        internal bool IsPending => _work != null && !_work.IsCompleted;

        internal CBuild(CGrid<bool> grid, int clusterSize, bool parallel)
        {
            Width = grid.Width;
            Height = grid.Height;
            ClusterSize = clusterSize;
            Regions = new NativeArray<int>(Width * Height, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);

            for (int i = 0; i < Regions.Length; i++)
            {
                Regions[i] = grid[i % Width, i / Width] ? -2 : -1;
            }

            if (parallel)
            {
                // No player-loop callback: an early consumer may need to join immediately.
                _work = UniTask.RunOnThreadPool(Connect, configureAwait: false).AsTask();
            }
            else
            {
                Connect();
            }
        }

        internal void Finish()
        {
            _work?.GetAwaiter().GetResult();
            _work = null;
        }

        public void Dispose()
        {
            try
            {
                Finish();
            }
            finally
            {
                if (Regions.IsCreated)
                {
                    Regions.Dispose();
                }
            }
        }

        private void Connect()
        {
            NativeArray<int> regions = Regions;
            List<int> seeds = new List<int>();
            Queue<int> frontier = new Queue<int>();

            for (int seed = 0; seed < regions.Length; seed++)
            {

                if (regions[seed] != -2)
                {
                    continue;
                }

                int region = seeds.Count;
                seeds.Add(seed);
                regions[seed] = region;
                frontier.Enqueue(seed);

                while (frontier.Count > 0)
                {
                    int cell = frontier.Dequeue();

                    for (int d = 0; d < 8; d++)
                    {
                        int next = CGridSteps.Neighbor(cell, d, Width, Height);

                        if (!CGridSteps.CanStep(cell, next, Width, regions) ||
                            regions[next] != -2 || !SameCluster(seed, next))
                        {
                            continue;
                        }

                        regions[next] = region;
                        frontier.Enqueue(next);
                    }

                }

            }

            HashSet<int>[] edges = new HashSet<int>[seeds.Count];

            for (int i = 0; i < edges.Length; i++)
            {
                edges[i] = new HashSet<int>();
            }

            for (int cell = 0; cell < regions.Length; cell++)
            {
                int region = regions[cell];

                if (region < 0)
                {
                    continue;
                }

                for (int d = 0; d < 8; d++)
                {
                    int next = CGridSteps.Neighbor(cell, d, Width, Height);

                    if (CGridSteps.CanStep(cell, next, Width, regions) && regions[next] != region)
                    {
                        edges[region].Add(regions[next]);
                    }

                }

            }

            int[] starts = new int[edges.Length + 1];
            List<int> neighbors = new List<int>();

            for (int i = 0; i < edges.Length; i++)
            {
                neighbors.AddRange(edges[i]);
                starts[i + 1] = neighbors.Count;
            }

            Connectivity = new int[edges.Length];
            Array.Fill(Connectivity, -1);

            for (int i = 0; i < edges.Length; i++)
            {

                if (Connectivity[i] >= 0)
                {
                    continue;
                }

                Connectivity[i] = i;
                frontier.Enqueue(i);

                while (frontier.Count > 0)
                {

                    foreach (int neighbor in edges[frontier.Dequeue()])
                    {

                        if (Connectivity[neighbor] < 0)
                        {
                            Connectivity[neighbor] = i;
                            frontier.Enqueue(neighbor);
                        }

                    }

                }

            }
            Seeds = seeds.ToArray();
            Starts = starts;
            Links = neighbors.ToArray();
        }

        private bool SameCluster(int a, int b) =>
            a % Width / ClusterSize == b % Width / ClusterSize &&
            a / Width / ClusterSize == b / Width / ClusterSize;
    }

    public CNavigationMap(CBuild build)
    {
        build.Finish();
        Width = build.Width;
        Height = build.Height;
        ClusterSize = build.ClusterSize;
        _connectivity = build.Connectivity;
        RegionCells = new NativeArray<int>(build.Seeds, Allocator.Persistent);
        EdgeStarts = new NativeArray<int>(build.Starts, Allocator.Persistent);
        Neighbors = new NativeArray<int>(build.Links, Allocator.Persistent);
        Regions = build.Regions;
        build.Regions = default;
    }

    public bool AreConnected(int from, int to) =>
        Regions[to] >= 0 && _connectivity[Regions[from]] == _connectivity[Regions[to]];

    public void Dispose()
    {
        Regions.Dispose();
        RegionCells.Dispose();
        EdgeStarts.Dispose();
        Neighbors.Dispose();
    }
}

internal static class CGridSteps
{
    public static int Neighbor(int cell, int direction, int width, int height)
    {
        // Enumerate the surrounding 3x3 square, skipping its center.
        int slot = direction < 4 ? direction : direction + 1;
        int x = cell % width + slot % 3 - 1;
        int y = cell / width + slot / 3 - 1;
        return x >= 0 && x < width && y >= 0 && y < height ? x + y * width : -1;
    }

    public static bool CanStep(int from, int to, int width, NativeArray<int> regions)
    {

        if (to < 0 || to >= regions.Length || regions[to] == -1)
        {
            return false;
        }

        int dx = to % width - from % width;
        int dy = to / width - from / width;

        if (math.abs(dx) > 1 || math.abs(dy) > 1 || from == to)
        {
            return false;
        }

        // Both side cells of a diagonal must be open, even across cluster boundaries.
        return dx == 0 || dy == 0 || (regions[from + dx] != -1 && regions[to - dx] != -1);
    }

    public static int Distance(int a, int b, int width)
    {
        int dx = math.abs(a % width - b % width);
        int dy = math.abs(a / width - b / width);
        return 10 * math.max(dx, dy) + 4 * math.min(dx, dy);
    }
}
