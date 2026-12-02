using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Gallean.Common;

namespace Gallean.Engine;

// Gallean Upgrade (parallel army planning, docs/ai-parallel-planning.md): our AIs plan every army of the player at
// once on all cores and keep each army's plan across actions until something near it changes. Actions still run one
// by one in Classic's army order. Classic (radius 0) never comes here.
//
// Determinism: an army's plan only depends on the state, the army and its own memory entry. Stack planning runs on
// an engine context with a fixed random provider (dry runs of moves may trigger random rules), so the game's random
// stream is never touched from worker threads and thread timing can't change a decision.
internal sealed class WorldAiParallelPlanning
{
    // Tiles around an army, its move target and its remembered target within which any change (an army or object
    // added, removed or changed, a newly explored tile) makes its plan stale.
    public const int DefaultRadius = 10;

    private static readonly ConditionalWeakTable<IEngineContext, WorldAiParallelPlanning> Caches = [];

    // Armies planned ahead on other cores while this thread plans the army the walk needs now. A constant, not the core
    // count, so a game plays the same on every computer (3 = the four cores of the user's i7-4790K).
    public const int PlanAheadCount = 3;

    private readonly Dictionary<WorldStackId, Task<Entry>> entries = [];
    private readonly IEngineContext planningEngine;
    private CacheKey? key;

    private WorldAiParallelPlanning(IEngineContext engine)
    {
        planningEngine = new EngineContext(new FixedRandomProvider(), engine.Definitions, engine.UnitStats, engine.Scenario, engine.Globals);
    }

    private readonly record struct CacheKey(int TurnNumber, WorldPlayerId PlayerId, WorldAiProfile Profile);

    private sealed record Entry(
        WorldState State,
        WorldStack Stack,
        WorldAiStackMemory? MemoryBefore,
        WorldAiActionPlan? Plan,
        ImmutableArray<WorldPosition> Anchors,
        ImmutableArray<WorldPosition> PathCells);

    public static WorldAiParallelPlanning For(IEngineContext engine)
    {
        return Caches.GetValue(engine, static e => new WorldAiParallelPlanning(e));
    }

    public IEngineContext PlanningEngine => planningEngine;

    // Picks the action of the first candidate army (Classic's army order) that has one, marking armies without one as
    // done this turn. Kept plans are reused while nothing changed near the army. While the army the walk needs now is
    // planned on this thread, the next armies without a plan are planned ahead on other cores against the same state.
    // The walk only ever waits for those plans (never peeks whether they are done), so thread timing can't change a
    // decision.
    public WorldAiActionPlan? DecideStackAction(
        WorldState state,
        IReadOnlyList<WorldStack> candidates,
        ref WorldAiMemory memory,
        WorldAiProfile profile,
        IWorldAiTrace trace)
    {
        CacheKey current = new(state.TurnInfo.TurnNumber, state.TurnInfo.CurrentPlayerId, profile);

        if (key is not { } last || last.TurnNumber != current.TurnNumber || last.PlayerId != current.PlayerId || !IsSameProfile(last.Profile, profile))
        {
            entries.Clear();
            key = current;
        }

        int radius = profile.ParallelPlanRadius;
        Dictionary<WorldState, List<WorldPosition>> changes = new(ReferenceEqualityComparer.Instance);

        for (int i = 0; i < candidates.Count; i++)
        {
            WorldStack stack = candidates[i];
            Entry? entry = null;

            if (entries.TryGetValue(stack.Id, out Task<Entry>? task))
            {
                entry = task.Result;

                if (!IsValid(entry, state, stack, memory, radius, changes))
                {
                    entry = null;
                }
            }

            PlanAhead(state, candidates, i + 1, memory, profile, trace);

            if (entry is null)
            {
                entry = Plan(state, stack, memory, profile, trace);
                entries[stack.Id] = Task.FromResult(entry);
            }

            // A kept plan's command must still be possible (gold spent meanwhile, the target cell taken).
            if (entry.Plan is { } kept && !ReferenceEquals(entry.State, state) && kept.Command.Execute(state, planningEngine).Failed)
            {
                entry = Plan(state, stack, memory, profile, trace);
                entries[stack.Id] = Task.FromResult(entry);
            }

            if (entry.Plan is { } plan)
            {
                // The army that acts always plans again against the state its action leaves.
                entries.Remove(stack.Id);

                WorldAiMemory result = plan.Memory.Stacks.TryGetValue(stack.Id, out WorldAiStackMemory? after)
                    ? memory.WithStackMemory(stack.Id, after)
                    : memory with { Stacks = memory.Stacks.Remove(stack.Id) };

                return plan with { Memory = result };
            }

            memory = memory with { Turn = memory.Turn.WithStackExhausted(stack.Id) };
        }

        return null;
    }

    // Starts plans for the next PlanAheadCount armies of the walk that have none yet. Trace objects aren't
    // thread-safe, so a traced run makes the same plans one after another on this thread (same decisions).
    private void PlanAhead(WorldState state, IReadOnlyList<WorldStack> candidates, int from, WorldAiMemory memory, WorldAiProfile profile, IWorldAiTrace trace)
    {
        for (int j = from; j < candidates.Count && j < from + PlanAheadCount; j++)
        {
            WorldStack next = candidates[j];

            if (!entries.ContainsKey(next.Id))
            {
                entries[next.Id] = trace is NullWorldAiTrace
                    ? Task.Run(() => Plan(state, next, memory, profile, trace))
                    : Task.FromResult(Plan(state, next, memory, profile, trace));
            }
        }
    }

    private Entry Plan(WorldState state, WorldStack stack, WorldAiMemory memory, WorldAiProfile profile, IWorldAiTrace trace)
    {
        WorldAiPlanner planner = new(new WorldAiContext(planningEngine, trace, profile));
        WorldAiActionPlan? plan = planner.DecideStackAction(state, stack.Id, memory);
        ImmutableArray<WorldPosition> pathCells = [];

        // Keep the move's path with the plan: if nothing changes along it, the move later needs no new search.
        if (plan is { Command: WorldAiMoveStackCommand move } movePlan && move.FindPath(state, planningEngine) is { } path)
        {
            plan = movePlan with { Command = move with { KeptPath = path } };
            pathCells = path.Positions;
        }

        return new Entry(state, stack, memory.Stacks.GetValueOrDefault(stack.Id), plan, GetAnchors(state, stack, plan), pathCells);
    }

    // A designed AI builds a new profile (and priority dictionary) on every decision: compare the values.
    private static bool IsSameProfile(WorldAiProfile left, WorldAiProfile right)
    {
        if (left with { Priorities = null } != right with { Priorities = null })
        {
            return false;
        }

        if (left.Priorities is null || right.Priorities is null)
        {
            return left.Priorities is null && right.Priorities is null;
        }

        return left.Priorities.Count == right.Priorities.Count &&
               left.Priorities.All(pair => right.Priorities.TryGetValue(pair.Key, out int value) && value == pair.Value);
    }

    private bool IsValid(Entry entry, WorldState state, WorldStack stack, WorldAiMemory memory, int radius, Dictionary<WorldState, List<WorldPosition>> changes)
    {
        if (!ReferenceEquals(stack, entry.Stack) && !stack.Equals(entry.Stack))
        {
            return false;
        }

        if (!Equals(memory.Stacks.GetValueOrDefault(stack.Id), entry.MemoryBefore))
        {
            return false;
        }

        if (ReferenceEquals(entry.State, state))
        {
            return true;
        }

        // Land changed (a rod planted, a city taken): movement costs may differ anywhere.
        if (!ReferenceEquals(entry.State.Map, state.Map))
        {
            return false;
        }

        // Diplomacy changed: who is hostile may differ anywhere.
        if (!ReferenceEquals(entry.State.Relations, state.Relations))
        {
            return false;
        }

        if (!changes.TryGetValue(entry.State, out List<WorldPosition>? changed))
        {
            changed = GetChangedPositions(entry.State, state, stack.OwnerId);
            changes.Add(entry.State, changed);
        }

        foreach (WorldPosition position in changed)
        {
            foreach (WorldPosition anchor in entry.Anchors)
            {
                if (Math.Abs(position.X - anchor.X) <= radius && Math.Abs(position.Y - anchor.Y) <= radius)
                {
                    return false;
                }
            }

            // Anything next to the kept path could block it or start an encounter on the way.
            foreach (WorldPosition cell in entry.PathCells)
            {
                if (Math.Abs(position.X - cell.X) <= 1 && Math.Abs(position.Y - cell.Y) <= 1)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static ImmutableArray<WorldPosition> GetAnchors(WorldState state, WorldStack stack, WorldAiActionPlan? plan)
    {
        ImmutableArray<WorldPosition>.Builder anchors = ImmutableArray.CreateBuilder<WorldPosition>(3);
        anchors.Add(stack.Position);

        if (plan is { } p)
        {
            if (p.Command is WorldAiMoveStackCommand move)
            {
                anchors.Add(move.TargetPosition);
            }

            if (p.Memory.Stacks.TryGetValue(stack.Id, out WorldAiStackMemory? stackMemory) &&
                stackMemory.Target?.Accept(WorldAiTargetPositionVisitor.Instance, state) is WorldPosition target)
            {
                anchors.Add(target);
            }
        }

        return anchors.ToImmutable();
    }

    // Every position where something the plans could look at differs between the two states: armies, fortifications,
    // bags, rods, resource nodes, sites, and tiles the player explored or lost sight of.
    internal static List<WorldPosition> GetChangedPositions(WorldState before, WorldState after, WorldPlayerId playerId)
    {
        List<WorldPosition> result = [];

        AddChanged(before.Stacks, after.Stacks, static s => s.Position, result);
        AddChanged(before.Fortifications, after.Fortifications, static f => f.Entrance, result);
        AddChanged(before.Bags, after.Bags, static b => b.Position, result);
        AddChanged(before.Rods, after.Rods, static r => r.Position, result);
        AddChanged(before.ResourceNodes, after.ResourceNodes, static n => n.Position, result);
        AddChanged(before.Sites, after.Sites, static s => s.Entrance, result);

        if (before.Players.TryGetValue(playerId, out WorldPlayer? playerBefore) &&
            after.Players.TryGetValue(playerId, out WorldPlayer? playerAfter) &&
            !ReferenceEquals(playerBefore.FogOfWar, playerAfter.FogOfWar))
        {
            AddChangedCells(playerBefore.FogOfWar, playerAfter.FogOfWar, result);
        }

        return result;
    }

    private static void AddChanged<TKey, TValue>(
        ImmutableSortedDictionary<TKey, TValue> before,
        ImmutableSortedDictionary<TKey, TValue> after,
        Func<TValue, WorldPosition> getPosition,
        List<WorldPosition> result)
        where TKey : notnull
        where TValue : class
    {
        if (ReferenceEquals(before, after))
        {
            return;
        }

        foreach ((TKey id, TValue value) in after)
        {
            if (!before.TryGetValue(id, out TValue? old))
            {
                result.Add(getPosition(value));
            }
            else if (!ReferenceEquals(old, value) && !old.Equals(value))
            {
                result.Add(getPosition(old));
                result.Add(getPosition(value));
            }
        }

        foreach ((TKey id, TValue value) in before)
        {
            if (!after.ContainsKey(id))
            {
                result.Add(getPosition(value));
            }
        }
    }

    private static void AddChangedCells(ImmutableBitmap before, ImmutableBitmap after, List<WorldPosition> result)
    {
        if (before.Width != after.Width || before.Height != after.Height)
        {
            return;
        }

        ReadOnlySpan<ulong> left = before.GetWords();
        ReadOnlySpan<ulong> right = after.GetWords();
        int width = before.Width;

        for (int i = 0; i < left.Length; i++)
        {
            ulong diff = left[i] ^ right[i];

            while (diff != 0)
            {
                int bit = System.Numerics.BitOperations.TrailingZeroCount(diff);
                int index = i * 64 + bit;
                result.Add(new WorldPosition(index % width, index / width));
                diff &= diff - 1;
            }
        }
    }
}
