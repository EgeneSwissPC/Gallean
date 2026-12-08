using Gallean.Common;

namespace Gallean.Engine;

// Gallean Upgrade (AI speed, docs/ai-cluster-turns.md): splits one player's armies into clusters that cannot interact
// during one round of army actions. Two armies are in one cluster when their reach areas touch (current movement points,
// counted as tiles since the cheapest step costs 1, plus vision radius, plus a small margin for attacks next to a tile),
// or when they remember the same target. The rule only reads the state and the memory, so the partition is the same on
// every computer. Clusters are ordered by their first army in state.Stacks order; armies keep that order inside.
internal static class WorldAiClusters
{
    public const int InteractionMargin = 2;

    public static List<List<WorldStackId>> Partition(WorldState state, WorldPlayerId playerId, WorldAiMemory memory, IEngineContext context)
    {
        // Armies already done for the turn don't act, so they don't join clusters.
        List<WorldStack> stacks = [.. state.Stacks.Values.Where(stack => stack.OwnerId == playerId && !memory.Turn.IsStackExhausted(stack.Id))];
        int count = stacks.Count;
        int[] parent = new int[count];
        int[] reach = new int[count];

        for (int i = 0; i < count; i++)
        {
            parent[i] = i;
            reach[i] = GetReach(stacks[i], context);
        }

        for (int i = 0; i < count; i++)
        {
            for (int j = i + 1; j < count; j++)
            {
                int distance = Math.Max(Math.Abs(stacks[i].Position.X - stacks[j].Position.X), Math.Abs(stacks[i].Position.Y - stacks[j].Position.Y));

                if (distance <= reach[i] + reach[j] + InteractionMargin)
                {
                    Union(parent, i, j);
                }
            }
        }

        Dictionary<WorldAiTarget, int> byTarget = [];

        for (int i = 0; i < count; i++)
        {
            if (memory.Stacks.TryGetValue(stacks[i].Id, out WorldAiStackMemory? stackMemory) && stackMemory.Target is { } target)
            {
                if (byTarget.TryGetValue(target, out int other))
                {
                    Union(parent, i, other);
                }
                else
                {
                    byTarget[target] = i;
                }
            }
        }

        List<List<WorldStackId>> clusters = [];
        Dictionary<int, List<WorldStackId>> byRoot = [];

        for (int i = 0; i < count; i++)
        {
            int root = Find(parent, i);

            if (!byRoot.TryGetValue(root, out List<WorldStackId>? cluster))
            {
                cluster = [];
                byRoot[root] = cluster;
                clusters.Add(cluster);
            }

            cluster.Add(stacks[i].Id);
        }

        return clusters;
    }

    public static int GetReach(WorldStack stack, IEngineContext context)
    {
        StackStats stats = context.UnitStats.GetWorldStackStats(stack);

        return Math.Max(0, stack.MovementPoints) + stats.VisionRadius;
    }

    private static int Find(int[] parent, int i)
    {
        while (parent[i] != i)
        {
            parent[i] = parent[parent[i]];
            i = parent[i];
        }

        return i;
    }

    private static void Union(int[] parent, int a, int b)
    {
        int rootA = Find(parent, a);
        int rootB = Find(parent, b);

        if (rootA != rootB)
        {
            // The smaller index stays the root, so the result doesn't depend on the union order.
            parent[Math.Max(rootA, rootB)] = Math.Min(rootA, rootB);
        }
    }
}
