using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Gallean.Common;

namespace Gallean.Engine;

// Gallean Upgrade (AI speed, docs/ai-cluster-turns.md): clustered army turns for our AIs (WorldAiProfile.ClusterTurns).
// The turn runs in rounds. The economy runs serially until it has nothing to do (WorldAiController); then the player's
// armies are split into clusters that can't interact this round (WorldAiClusters) and every cluster plays its whole
// sequence (act, plan again, act, ...) like the serial walk restricted to its armies, on its own thread, against its own
// copy of the state and with a FixedRandomProvider engine, so the game's random stream is never touched off the calling
// thread. The commands are queued in a fixed order (clusters by their first army, each cluster's commands in its order)
// and handed out one per DecideAction call, so the game executes them through the normal path (battles, events, random).
// Before a command is handed out it is dry-run against the real state; if it fails, or an earlier command of its cluster
// ended differently than in the cluster's own run, the rest of that cluster is dropped and its armies plan again in the
// next round. A cluster's sequence ends after a command that starts a battle or a scenario event (the cluster's copy
// can't resolve those). Nothing depends on thread timing or the number of cores: the partition, each cluster's run and
// the merge order are fixed functions of the state.
internal sealed class WorldAiClusterTurns
{
    private static readonly ConditionalWeakTable<IEngineContext, WorldAiClusterTurns> Caches = [];

    // Tests: run the clusters one after another on the calling thread (a traced run always does).
    internal static bool RunSerially { get; set; }

    // Tests and the bench: how many rounds and clusters this engine context planned, and how many clusters had
    // queued commands dropped.
    public long RoundsPlanned { get; private set; }
    public long ClustersPlanned { get; private set; }
    public long ClustersDropped { get; private set; }

    // Tests: the commands still queued, and a callback after every planned round.
    internal sealed record QueuedCommand(int Cluster, IWorldCommand<Empty> Command, WorldStackId Actor, bool EndedSequence, bool IsLast);

    internal IReadOnlyList<QueuedCommand> Queued => [.. queue.Select(item => new QueuedCommand(item.Cluster, item.Plan.Command, item.Actor, item.EndedSequence, item.IsLast))];

    internal Action<IReadOnlyList<QueuedCommand>>? RoundPlanned { get; set; }

    internal int? LastTakenCluster => lastTaken?.Cluster;

    private readonly IEngineContext simulationEngine;
    private readonly Queue<Item> queue = new();
    private readonly HashSet<int> droppedClusters = [];
    private Item? lastTaken;
    private (int Turn, WorldPlayerId Player, WorldAiProfile? Profile)? key;

    private WorldAiClusterTurns(IEngineContext engine)
    {
        simulationEngine = new EngineContext(new FixedRandomProvider(), engine.Definitions, engine.UnitStats, engine.Scenario, engine.Globals);
    }

    private sealed record Item(
        int Cluster,
        WorldAiActionPlan Plan,
        ImmutableArray<WorldStackId> ClusterStacks,
        WorldStackId Actor,
        WorldStack? ExpectedActor,
        ImmutableSortedSet<WorldStackId> ExhaustedAfter,
        bool IsLast,
        bool EndedSequence = false);

    public static bool AppliesTo(WorldAiProfile? profile, WorldState state)
    {
        return profile is { ClusterTurns: true } && LargeMapRules.AppliesTo(state.Map);
    }

    public static WorldAiClusterTurns For(IEngineContext engine)
    {
        return Caches.GetValue(engine, static e => new WorldAiClusterTurns(e));
    }

    // Forgets queued commands from another turn, player or profile.
    public void Sync(WorldState state, WorldPlayerId playerId, WorldAiProfile? profile)
    {
        var current = (state.TurnInfo.TurnNumber, playerId, profile);

        if (key is not { } previous || previous.Turn != current.TurnNumber || previous.Player != current.playerId || !Equals(previous.Profile, current.profile))
        {
            key = current;
            queue.Clear();
            droppedClusters.Clear();
            lastTaken = null;
        }
    }

    // The next queued command that still fits the real state, with the player's memory merged in; false when the
    // queue is empty (the round is over).
    public bool TryTake(WorldState state, WorldAiMemory memory, out WorldAiActionPlan plan)
    {
        if (lastTaken is { IsLast: false } last && !Matches(state, last))
        {
            DropCluster(last.Cluster);
        }

        lastTaken = null;

        while (queue.TryDequeue(out Item? item))
        {
            if (droppedClusters.Contains(item.Cluster))
            {
                continue;
            }

            if (item.Plan.Command.Execute(state, simulationEngine).Failed)
            {
                DropCluster(item.Cluster);
                continue;
            }

            lastTaken = item;
            plan = item.Plan with { Memory = Merge(memory, item) };
            return true;
        }

        plan = default;
        return false;
    }

    // Partitions the armies, runs every cluster and queues the commands. Returns the memory with the armies of
    // clusters that have nothing to do marked as done for the turn.
    public WorldAiMemory PlanRound(WorldState state, WorldAiMemory memory, WorldAiProfile? profile, IWorldAiTrace? trace, int actionsLeft, bool decideOrders)
    {
        WorldPlayerId playerId = state.TurnInfo.CurrentPlayerId;
        WorldAiMemory roundMemory = memory;
        List<List<WorldStackId>> clusters = WorldAiClusters.Partition(state, playerId, roundMemory, simulationEngine);
        ClusterRun[] runs = new ClusterRun[clusters.Count];

        RoundsPlanned++;
        ClustersPlanned += clusters.Count;

        if (trace is not null || RunSerially || clusters.Count < 2)
        {
            for (int index = 0; index < clusters.Count; index++)
            {
                runs[index] = Simulate(state, roundMemory, clusters[index], index, profile, trace, actionsLeft, decideOrders);
            }
        }
        else
        {
            Parallel.For(0, clusters.Count, index =>
            {
                runs[index] = Simulate(state, roundMemory, clusters[index], index, profile, null, actionsLeft, decideOrders);
            });
        }

        droppedClusters.Clear();
        lastTaken = null;
        queue.Clear();
        WorldAiTurnMemory turn = memory.Turn;

        foreach (ClusterRun run in runs)
        {
            if (run.Items.Count == 0)
            {
                foreach (WorldStackId id in run.Exhausted)
                {
                    turn = turn.WithStackExhausted(id);
                }
            }

            foreach (Item item in run.Items)
            {
                queue.Enqueue(item);
            }
        }

        RoundPlanned?.Invoke(Queued);
        return memory with { Turn = turn };
    }

    private sealed record ClusterRun(List<Item> Items, ImmutableSortedSet<WorldStackId> Exhausted);

    private ClusterRun Simulate(
        WorldState snapshot,
        WorldAiMemory memory,
        List<WorldStackId> stacks,
        int cluster,
        WorldAiProfile? profile,
        IWorldAiTrace? trace,
        int actionsLeft,
        bool decideOrders)
    {
        // A state object of its own: its WorldPlan (path maps and other caches) is not shared with other clusters.
        WorldState state = snapshot with { };
        WorldEngine engine = new(simulationEngine, state);
        WorldAiPlanner planner = new(new WorldAiContext(simulationEngine, trace ?? NullWorldAiTrace.Instance, profile));
        ImmutableArray<WorldStackId> own = [.. stacks];
        HashSet<WorldStackId> ownSet = [.. stacks];
        WorldPlayerId playerId = state.TurnInfo.CurrentPlayerId;
        List<Item> items = [];

        while (items.Count < actionsLeft)
        {
            memory = memory.ReconcileWith(state);
            WorldPlan plan = WorldPlan.For(state);

            if (decideOrders)
            {
                foreach (WorldStack stack in state.Stacks.Values)
                {
                    if (stack.OwnerId == playerId && ownSet.Contains(stack.Id))
                    {
                        memory = planner.DecideStackOrder(state, stack, memory);
                    }
                }
            }

            WorldAiActionPlan? found = null;
            WorldStackId actor = default;

            foreach (WorldStack stack in state.Stacks.Values)
            {
                if (stack.OwnerId != playerId || !ownSet.Contains(stack.Id))
                {
                    continue;
                }

                WorldFortification? fortification = plan.GetFortificationAt(stack.Position);

                if (fortification is not null && FortificationCalculator.IsRioting(fortification))
                {
                    continue;
                }

                if (!memory.Turn.IsStackExhausted(stack.Id))
                {
                    WorldAiActionPlan? stackPlan = planner.DecideStackAction(state, stack.Id, memory);

                    if (stackPlan is not null)
                    {
                        found = stackPlan;
                        actor = stack.Id;
                        break;
                    }

                    memory = memory with { Turn = memory.Turn.WithStackExhausted(stack.Id) };
                }
            }

            if (found is not { } chosen)
            {
                break;
            }

            chosen = chosen with { Memory = chosen.Memory with { Turn = chosen.Memory.Turn.WithAction(chosen.Command) } };
            var result = engine.DispatchCommand(chosen.Command);

            if (result.Failed)
            {
                break;
            }

            WorldState next = engine.State;
            items.Add(new Item(cluster, chosen, own, actor, next.Stacks.GetValueOrDefault(actor), [], IsLast: false));
            memory = chosen.Memory;
            state = next;

            if (result.Events.Any(EndsSequence))
            {
                items[^1] = items[^1] with { EndedSequence = true };
                break;
            }
        }

        ImmutableSortedSet<WorldStackId> exhausted = [.. memory.Turn.ExhaustedStacks.Where(ownSet.Contains)];

        if (items.Count > 0)
        {
            items[^1] = items[^1] with { ExhaustedAfter = exhausted, IsLast = true };
        }

        return new ClusterRun(items, exhausted);
    }

    private static bool EndsSequence(WorldEvent ev)
    {
        return ev is WorldStackBattleStartedEvent or WorldFortificationBattleStartedEvent or WorldScenarioEventTriggeringEvent
            or WorldScenarioEventTriggeredEvent or WorldScenarioPopupEvent or WorldPlayerDefeatedEvent or WorldScenarioEndedEvent;
    }

    // The army that acted ended where its cluster's own run put it (same position and movement points, or gone).
    private static bool Matches(WorldState state, Item item)
    {
        WorldStack? actual = state.Stacks.GetValueOrDefault(item.Actor);

        if (item.ExpectedActor is null || actual is null)
        {
            return item.ExpectedActor is null && actual is null;
        }

        return actual.Position == item.ExpectedActor.Position && actual.MovementPoints == item.ExpectedActor.MovementPoints;
    }

    private void DropCluster(int cluster)
    {
        if (droppedClusters.Add(cluster))
        {
            ClustersDropped++;
        }
    }

    // The real memory with the cluster's own armies' entries from its run (the other armies keep theirs).
    private static WorldAiMemory Merge(WorldAiMemory memory, Item item)
    {
        ImmutableSortedDictionary<WorldStackId, WorldAiStackMemory>.Builder stacks = memory.Stacks.ToBuilder();

        foreach (WorldStackId id in item.ClusterStacks)
        {
            if (item.Plan.Memory.Stacks.TryGetValue(id, out WorldAiStackMemory? entry))
            {
                stacks[id] = entry;
            }
            else
            {
                stacks.Remove(id);
            }
        }

        WorldAiTurnMemory turn = memory.Turn;

        foreach (WorldStackId id in item.ExhaustedAfter)
        {
            turn = turn.WithStackExhausted(id);
        }

        return memory with { Stacks = stacks.ToImmutable(), Turn = turn };
    }
}
