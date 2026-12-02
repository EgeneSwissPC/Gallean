using Gallean.Common;

namespace Gallean.Engine;

internal sealed class WorldAiController(IEngineContext engine, WorldAiProfile? profile = null)
{
    private const int MaxActionsPerTurn = 100;

    public WorldAiActionPlan DecideAction(WorldState state, WorldAiMemory memory, IWorldAiTrace? trace = null)
    {
        memory = memory.ReconcileWith(state);

        if (memory.Turn.ActionsChosen < MaxActionsPerTurn)
        {
            WorldPlan plan = WorldPlan.For(state);
            WorldAiPlanner planner = new(new WorldAiContext(engine, trace ?? NullWorldAiTrace.Instance, profile));
            WorldPlayerId playerId = state.TurnInfo.CurrentPlayerId;
            WorldPlayer player = state.Players[playerId];
            // Gallean Upgrade (parallel army planning): only on large maps, where an army's path search is costly;
            // on the original maps (144x144 at most) the threads cost more than they save, so they play as before.
            bool parallel = profile is { ParallelPlanRadius: > 0 } && LargeMapRules.AppliesTo(state.Map);

            if (WorldHelpers.IsRacePlayable(player.Race) && !plan.IsPlayerDefeated(playerId))
            {
                memory = parallel
                    ? DecideStackOrdersInParallel(state, playerId, memory, trace ?? NullWorldAiTrace.Instance)
                    : DecideStackOrders(planner, state, playerId, memory);

                WorldAiActionPlan? economyPlan = planner.DecideEconomyAction(state, playerId, memory);

                if (economyPlan is not null)
                {
                    return FinalizePlan(economyPlan.Value);
                }
            }

            // Gallean Upgrade (parallel army planning): our AIs take kept plans made for all armies at once.
            if (parallel)
            {
                return DecideStackActionInParallel(state, plan, playerId, memory, trace ?? NullWorldAiTrace.Instance);
            }

            foreach (WorldStack stack in state.Stacks.Values)
            {
                if (stack.OwnerId != playerId)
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
                        return FinalizePlan(stackPlan.Value);
                    }

                    memory = memory with { Turn = memory.Turn.WithStackExhausted(stack.Id) };
                }
            }
        }

        return WorldAiActionPlan.EndTurn(memory);
    }

    // Same walk as above: the first army in Classic's order with a plan acts; armies without one are done this turn.
    private WorldAiActionPlan DecideStackActionInParallel(WorldState state, WorldPlan plan, WorldPlayerId playerId, WorldAiMemory memory, IWorldAiTrace trace)
    {
        List<WorldStack> candidates = [];

        foreach (WorldStack stack in state.Stacks.Values)
        {
            if (stack.OwnerId != playerId || memory.Turn.IsStackExhausted(stack.Id))
            {
                continue;
            }

            WorldFortification? fortification = plan.GetFortificationAt(stack.Position);

            if (fortification is not null && FortificationCalculator.IsRioting(fortification))
            {
                continue;
            }

            candidates.Add(stack);
        }

        WorldAiParallelPlanning planning = WorldAiParallelPlanning.For(engine);

        lock (planning)
        {
            WorldAiActionPlan? stackPlan = planning.DecideStackAction(state, candidates, ref memory, profile!, trace);

            if (stackPlan is not null)
            {
                return FinalizePlan(stackPlan.Value);
            }
        }

        return WorldAiActionPlan.EndTurn(memory);
    }

    // Orders only depend on the state and the army's own memory entry, so they are worked out on all cores and
    // applied in Classic's army order.
    private WorldAiMemory DecideStackOrdersInParallel(WorldState state, WorldPlayerId playerId, WorldAiMemory memory, IWorldAiTrace trace)
    {
        WorldStack[] stacks = state.Stacks.Values.Where(s => s.OwnerId == playerId).ToArray();
        WorldAiMemory[] decided = new WorldAiMemory[stacks.Length];
        IEngineContext planningEngine = WorldAiParallelPlanning.For(engine).PlanningEngine;

        void DecideOne(int index)
        {
            WorldAiPlanner planner = new(new WorldAiContext(planningEngine, trace, profile));
            decided[index] = planner.DecideStackOrder(state, stacks[index], memory);
        }

        if (trace is NullWorldAiTrace && stacks.Length > 1)
        {
            Parallel.For(0, stacks.Length, DecideOne);
        }
        else
        {
            for (int i = 0; i < stacks.Length; i++)
            {
                DecideOne(i);
            }
        }

        for (int i = 0; i < stacks.Length; i++)
        {
            if (decided[i].Stacks.TryGetValue(stacks[i].Id, out WorldAiStackMemory? stackMemory) &&
                !Equals(memory.Stacks.GetValueOrDefault(stacks[i].Id), stackMemory))
            {
                memory = memory.WithStackMemory(stacks[i].Id, stackMemory);
            }
        }

        return memory;
    }

    private static WorldAiMemory DecideStackOrders(WorldAiPlanner planner, WorldState state, WorldPlayerId playerId, WorldAiMemory memory)
    {
        foreach (WorldStack stack in state.Stacks.Values)
        {
            if (stack.OwnerId != playerId)
            {
                continue;
            }

            memory = planner.DecideStackOrder(state, stack, memory);
        }

        return memory;
    }

    private static WorldAiActionPlan FinalizePlan(WorldAiActionPlan plan)
    {
        return plan with
        {
            Memory = plan.Memory with { Turn = plan.Memory.Turn.WithAction(plan.Command) }
        };
    }
}
