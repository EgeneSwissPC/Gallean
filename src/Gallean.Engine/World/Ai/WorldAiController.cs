using Gallean.Common;

namespace Gallean.Engine;

internal sealed class WorldAiController(IEngineContext engine, WorldAiProfile? profile = null)
{
    private const int MaxActionsPerTurn = 100;

    public WorldAiActionPlan DecideAction(WorldState state, WorldAiMemory memory, IWorldAiTrace? trace = null)
    {
        // Gallean Upgrade (docs/ai-cluster-turns.md): our AIs play their armies in clusters on large maps.
        if (WorldAiClusterTurns.AppliesTo(profile, state))
        {
            return DecideClustered(state, memory, trace);
        }

        memory = memory.ReconcileWith(state);

        if (memory.Turn.ActionsChosen < MaxActionsPerTurn)
        {
            WorldPlan plan = WorldPlan.For(state);
            WorldAiPlanner planner = new(new WorldAiContext(engine, trace ?? NullWorldAiTrace.Instance, profile));
            WorldPlayerId playerId = state.TurnInfo.CurrentPlayerId;
            WorldPlayer player = state.Players[playerId];

            if (WorldHelpers.IsRacePlayable(player.Race) && !plan.IsPlayerDefeated(playerId))
            {
                memory = DecideStackOrders(planner, state, playerId, memory);

                WorldAiActionPlan? economyPlan = planner.DecideEconomyAction(state, playerId, memory);

                if (economyPlan is not null)
                {
                    return FinalizePlan(economyPlan.Value);
                }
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

    // Rounds: the economy until it has nothing to do, then the queued commands of every army cluster (planned in
    // parallel by WorldAiClusterTurns), then the economy again, until a round queues nothing.
    private WorldAiActionPlan DecideClustered(WorldState state, WorldAiMemory memory, IWorldAiTrace? trace)
    {
        memory = memory.ReconcileWith(state);
        WorldPlayerId playerId = state.TurnInfo.CurrentPlayerId;
        WorldAiClusterTurns turns = WorldAiClusterTurns.For(engine);
        turns.Sync(state, playerId, profile);

        if (memory.Turn.ActionsChosen >= MaxActionsPerTurn)
        {
            return WorldAiActionPlan.EndTurn(memory);
        }

        WorldPlan plan = WorldPlan.For(state);
        WorldAiPlanner planner = new(new WorldAiContext(engine, trace ?? NullWorldAiTrace.Instance, profile));
        bool playable = WorldHelpers.IsRacePlayable(state.Players[playerId].Race) && !plan.IsPlayerDefeated(playerId);

        if (playable)
        {
            memory = DecideStackOrders(planner, state, playerId, memory);
        }

        if (turns.TryTake(state, memory, out WorldAiActionPlan queued))
        {
            return FinalizePlan(queued);
        }

        if (playable)
        {
            WorldAiActionPlan? economyPlan = planner.DecideEconomyAction(state, playerId, memory);

            if (economyPlan is not null)
            {
                return FinalizePlan(economyPlan.Value);
            }
        }

        memory = turns.PlanRound(state, memory, profile, trace, MaxActionsPerTurn - memory.Turn.ActionsChosen, playable);

        if (turns.TryTake(state, memory, out queued))
        {
            return FinalizePlan(queued);
        }

        return WorldAiActionPlan.EndTurn(memory);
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
