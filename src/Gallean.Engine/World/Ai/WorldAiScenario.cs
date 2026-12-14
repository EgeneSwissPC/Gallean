using System.Collections.Immutable;

namespace Gallean.Engine;

internal sealed class WorldAiScenario(IEngineContext engine)
{
    // Gallean Upgrade (AI speed): one AI decision asks for these once per army, all on the same state, and they only
    // depend on the state and the player (the blocked set minus an AttackStack order's target, removed per army below).
    // Building them per army scanned every scenario event and bag each time (~12 % of AI time on 1024 maps).
    // Only the last state's sets are kept (compared by reference: WorldState's record equality is a deep compare).
    private readonly Dictionary<WorldPlayerId, ImmutableHashSet<WorldAiTarget>> objectiveTargets = [];
    private readonly Dictionary<WorldPlayerId, ImmutableHashSet<WorldAiTarget>> blockedTargets = [];
    private WorldState? cachedState;

    public ImmutableHashSet<WorldAiTarget> GetObjectiveTargets(WorldState state, WorldPlayerId playerId)
    {
        UseState(state);

        if (!objectiveTargets.TryGetValue(playerId, out ImmutableHashSet<WorldAiTarget>? targets))
        {
            targets = BuildObjectiveTargets(state, playerId);
            objectiveTargets[playerId] = targets;
        }

        if (WorldAiSpeedupVerification.Enabled)
        {
            WorldAiSpeedupVerification.Check(BuildObjectiveTargets(state, playerId).SequenceEqual(targets), $"objective targets of {playerId}");
        }

        return targets;
    }

    private void UseState(WorldState state)
    {
        if (!ReferenceEquals(cachedState, state))
        {
            cachedState = state;
            objectiveTargets.Clear();
            blockedTargets.Clear();
        }
    }

    private ImmutableHashSet<WorldAiTarget> BuildObjectiveTargets(WorldState state, WorldPlayerId playerId)
    {
        WorldPlayer player = state.Players[playerId];

        ImmutableHashSet<WorldAiTarget>.Builder targets = ImmutableHashSet.CreateBuilder<WorldAiTarget>();

        foreach (ScenarioEventDefinition definition in GetEvents(state, player))
        {
            foreach (ScenarioEventCondition condition in definition.Conditions)
            {
                targets.UnionWith(GetConditionTargets(condition, state));
            }
        }

        return targets.ToImmutable();
    }

    public ImmutableHashSet<WorldAiTarget> GetBlockedTargets(WorldState state, WorldStack stack)
    {
        UseState(state);

        if (!blockedTargets.TryGetValue(stack.OwnerId, out ImmutableHashSet<WorldAiTarget>? targets))
        {
            targets = BuildBlockedTargets(state, stack.OwnerId);
            blockedTargets[stack.OwnerId] = targets;
        }

        if (stack.Order is WorldStackOrder.AttackStack order)
        {
            targets = targets.Remove(new WorldAiTarget.Stack(order.TargetId));
        }

        if (WorldAiSpeedupVerification.Enabled)
        {
            ImmutableHashSet<WorldAiTarget>.Builder fresh = BuildBlockedTargets(state, stack.OwnerId).ToBuilder();

            if (stack.Order is WorldStackOrder.AttackStack attackOrder)
            {
                fresh.Remove(new WorldAiTarget.Stack(attackOrder.TargetId));
            }

            WorldAiSpeedupVerification.Check(fresh.ToImmutable().SequenceEqual(targets), $"blocked targets of {stack.Id}");
        }

        return targets;
    }

    private ImmutableHashSet<WorldAiTarget> BuildBlockedTargets(WorldState state, WorldPlayerId playerId)
    {
        WorldPlayer player = state.Players[playerId];
        ImmutableHashSet<ItemDefinitionId> items = GetItems(state);
        ImmutableHashSet<WorldAiTarget>.Builder targets = ImmutableHashSet.CreateBuilder<WorldAiTarget>();

        foreach (WorldBag bag in state.Bags.Values)
        {
            if (bag.Inventory.Items.Any(item => items.Contains(item.DefinitionId)))
            {
                targets.Add(new WorldAiTarget.Bag(bag.Id));
            }
        }

        foreach (ScenarioLocationDefinition zone in GetDefeatZones(state, player))
        {
            foreach (WorldPosition position in ScenarioLocationCalculator.EnumerateTiles(zone, state.Map))
            {
                targets.Add(new WorldAiTarget.Location(position));
            }
        }

        targets.UnionWith(GetBlockedStacks(state, player));

        return targets.ToImmutable();
    }

    public bool IsStackVital(WorldState state, WorldStack stack)
    {
        WorldPlayer owner = state.Players[stack.OwnerId];

        if (WorldHelpers.IsRacePlayable(owner.Race))
        {
            foreach (ScenarioEventDefinition definition in engine.Scenario.Events)
            {
                if (ScenarioEventCalculator.IsEnabled(state.ScenarioState, definition) && definition.Effects is [.., ScenarioEventWinEffect])
                {
                    foreach (ScenarioEventCondition condition in definition.Conditions)
                    {
                        ImmutableArray<WorldAiTarget> targets = GetConditionTargets(condition, state);

                        if (targets.Contains(new WorldAiTarget.Stack(stack.Id)))
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }
        else
        {
            return false;
        }
    }

    private ImmutableArray<ScenarioEventDefinition> GetEvents(WorldState state, WorldPlayer player)
    {
        ImmutableArray<ScenarioEventDefinition>.Builder victoryEvents = ImmutableArray.CreateBuilder<ScenarioEventDefinition>();
        ImmutableArray<ScenarioEventDefinition>.Builder defeatEvents = ImmutableArray.CreateBuilder<ScenarioEventDefinition>();

        foreach (ScenarioEventDefinition definition in engine.Scenario.Events)
        {
            ScenarioEventWinEffect? effect = CheckWinScenarioEffect(definition, state, player);

            if (effect is not null)
            {
                if (effect.WinnerId is { } winnerId)
                {
                    if (state.Players.TryGetValue(winnerId, out WorldPlayer? winnerPlayer) &&
                        winnerPlayer.Race == player.Race)
                    {
                        victoryEvents.Add(definition);
                    }
                }
                else
                {
                    defeatEvents.Add(definition);
                }
            }
        }

        if (victoryEvents.Count > 0)
        {
            return victoryEvents.ToImmutable();
        }
        else
        {
            return defeatEvents.ToImmutable();
        }
    }

    private ImmutableArray<ScenarioLocationDefinition> GetDefeatZones(WorldState state, WorldPlayer player)
    {
        ImmutableArray<ScenarioLocationDefinition>.Builder zones = ImmutableArray.CreateBuilder<ScenarioLocationDefinition>();

        foreach (ScenarioEventDefinition definition in engine.Scenario.Events)
        {
            ScenarioEventWinEffect? effect = CheckWinScenarioEffect(definition, state, player);

            if (effect is not null && effect.WinnerId is null)
            {
                foreach (ScenarioEventCondition condition in definition.Conditions)
                {
                    if (condition is ScenarioEventEnteringZoneCondition zoneCondition)
                    {
                        zones.Add(engine.Scenario.GetLocation(zoneCondition.Zone));
                    }
                }
            }
        }

        return zones.ToImmutable();
    }

    private ImmutableHashSet<WorldAiTarget> GetBlockedStacks(WorldState state, WorldPlayer player)
    {
        ImmutableHashSet<WorldAiTarget>.Builder blockedStacks = ImmutableHashSet.CreateBuilder<WorldAiTarget>();
        ImmutableHashSet<WorldAiTarget>.Builder allowedStacks = ImmutableHashSet.CreateBuilder<WorldAiTarget>();

        foreach (ScenarioEventDefinition definition in engine.Scenario.Events)
        {
            if (ScenarioEventCalculator.IsEnabled(state.ScenarioState, definition))
            {
                foreach (ScenarioEventCondition condition in definition.Conditions)
                {
                    if (condition is ScenarioEventDestroyingStackCondition destroyingStack)
                    {
                        ImmutableArray<WorldAiTarget> stacks = ForStacks(destroyingStack.Stack, state);

                        if (definition.AffectedRaces.Contains(player.Race))
                        {
                            allowedStacks.UnionWith(stacks);
                        }
                        else
                        {
                            blockedStacks.UnionWith(stacks);
                        }
                    }
                }
            }
        }

        blockedStacks.ExceptWith(allowedStacks);

        return blockedStacks.ToImmutable();
    }

    private static ScenarioEventWinEffect? CheckWinScenarioEffect(ScenarioEventDefinition definition, WorldState state, WorldPlayer player)
    {
        if (ScenarioEventCalculator.IsEnabled(state.ScenarioState, definition) &&
            definition.AffectedRaces.Contains(player.Race) &&
            definition.Effects is [.., ScenarioEventWinEffect effect])
        {
            return effect;
        }
        else
        {
            return null;
        }
    }

    private ImmutableHashSet<ItemDefinitionId> GetItems(WorldState state)
    {
        ImmutableHashSet<ItemDefinitionId>.Builder items = ImmutableHashSet.CreateBuilder<ItemDefinitionId>();

        foreach (ScenarioEventDefinition definition in engine.Scenario.Events)
        {
            if (ScenarioEventCalculator.IsEnabled(state.ScenarioState, definition))
            {
                foreach (ScenarioEventCondition condition in definition.Conditions)
                {
                    items.UnionWith(GetConditionItems(condition));
                }
            }
        }

        return items.ToImmutable();
    }

    private static ImmutableArray<ItemDefinitionId> GetConditionItems(ScenarioEventCondition condition)
    {
        return condition switch
        {
            ScenarioEventFrequencyCondition => [],
            ScenarioEventEnteringZoneCondition => [],
            ScenarioEventEnteringCityCondition => [],
            ScenarioEventOwningCityCondition => [],
            ScenarioEventDestroyingStackCondition => [],
            ScenarioEventOwningItemCondition owningItem => [owningItem.Item],
            ScenarioEventLeaderOwningItemCondition leaderOwningItem => [leaderOwningItem.Item],
            ScenarioEventDiplomacyRelationsCondition => [],
            ScenarioEventAllianceCondition => [],
            ScenarioEventLootingRuinCondition => [],
            ScenarioEventTransformingLandCondition => [],
            ScenarioEventVisitingSiteCondition => [],
            ScenarioEventStackToLocationCondition => [],
            ScenarioEventStackToCityCondition => [],
            ScenarioEventItemToLocationCondition itemToLocation => [itemToLocation.Item],
            ScenarioEventStackExistenceCondition => [],
            ScenarioEventVariableInRangeCondition => [],
            ScenarioEventOwningResourceCondition => [],
            ScenarioEventGameModeCondition => [],
            ScenarioEventPlayerTypeCondition => [],
            ScenarioEventVariableComparisonCondition => [],
            ScenarioEventScriptCondition => []
        };
    }

    private static ImmutableArray<WorldAiTarget> GetConditionTargets(ScenarioEventCondition condition, WorldState state)
    {
        return condition switch
        {
            ScenarioEventFrequencyCondition => [],
            ScenarioEventEnteringZoneCondition => [],
            ScenarioEventEnteringCityCondition enteringCity => ForFortification(enteringCity.Fortification, state),
            ScenarioEventOwningCityCondition owningCity => ForFortification(owningCity.Fortification, state),
            ScenarioEventDestroyingStackCondition destroyingStack => ForStacks(destroyingStack.Stack, state),
            ScenarioEventOwningItemCondition owningItem => ForItem(owningItem.Item, state),
            ScenarioEventLeaderOwningItemCondition leaderOwningItem => [.. ForStacks(leaderOwningItem.Stack, state), .. ForItem(leaderOwningItem.Item, state)],
            ScenarioEventDiplomacyRelationsCondition => [],
            ScenarioEventAllianceCondition => [],
            ScenarioEventLootingRuinCondition lootingRuin => ForFortification(lootingRuin.Ruin, state),
            ScenarioEventTransformingLandCondition => [],
            ScenarioEventVisitingSiteCondition => [],
            ScenarioEventStackToLocationCondition stackToLocation => ForStacks(stackToLocation.Stack, state),
            ScenarioEventStackToCityCondition stackToCity => [.. ForStacks(stackToCity.Stack, state), .. ForFortification(stackToCity.Fortification, state)],
            ScenarioEventItemToLocationCondition itemToLocation => ForItem(itemToLocation.Item, state),
            ScenarioEventStackExistenceCondition stackExistence => ForStacks(stackExistence.Stack, state),
            ScenarioEventVariableInRangeCondition => [],
            ScenarioEventOwningResourceCondition => [],
            ScenarioEventGameModeCondition => [],
            ScenarioEventPlayerTypeCondition => [],
            ScenarioEventVariableComparisonCondition => [],
            ScenarioEventScriptCondition => []
        };
    }

    private static ImmutableArray<WorldAiTarget> ForFortification(WorldFortificationId id, WorldState state)
    {
        if (state.Fortifications.ContainsKey(id))
        {
            return [new WorldAiTarget.Fortification(id)];
        }
        else
        {
            return [];
        }
    }

    private static ImmutableArray<WorldAiTarget> ForStacks(ScenarioStackReference reference, WorldState state)
    {
        ImmutableArray<WorldAiTarget>.Builder result = ImmutableArray.CreateBuilder<WorldAiTarget>();

        foreach (WorldStackId stackId in ScenarioStackReferenceCalculator.GetLiveInstances(reference, state))
        {
            result.Add(new WorldAiTarget.Stack(stackId));
        }

        return result.ToImmutable();
    }

    private static ImmutableArray<WorldAiTarget> ForItem(ItemDefinitionId id, WorldState state)
    {
        ImmutableArray<WorldAiTarget>.Builder result = ImmutableArray.CreateBuilder<WorldAiTarget>();

        foreach (WorldFortification fortification in state.Fortifications.Values)
        {
            if (ContainsItem(fortification, id))
            {
                result.Add(new WorldAiTarget.Fortification(fortification.Id));
            }
        }

        return result.ToImmutable();
    }

    private static bool ContainsItem(WorldFortification fortification, ItemDefinitionId id)
    {
        foreach (WorldItem item in fortification.Inventory.Items)
        {
            if (item.DefinitionId == id)
            {
                return true;
            }
        }

        return false;
    }
}
