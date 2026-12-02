using Gallean.Common;

namespace Gallean.Engine;

/// <summary>
/// Gallean Upgrade, mine upgrades on large maps (docs/large-map-economy.md): the current player starts the upgrade
/// of a mine on their land to the next level (paying the full cost), or resumes a paused upgrade there by paying the
/// remaining share. Several mines may upgrade at once; the city one-building rule doesn't apply.
/// </summary>
public sealed record WorldUpgradeResourceNodeCommand(WorldResourceNodeId NodeId) : IWorldCommand<Empty>
{
    public WorldCommandResult Execute(WorldState state, IEngineContext context)
    {
        WorldPlayerId playerId = state.TurnInfo.CurrentPlayerId;

        if (!state.ResourceNodes.TryGetValue(NodeId, out WorldResourceNode? node))
        {
            return WorldCommandResult.Fail(WorldCommandError.ResourceNodeNotFound);
        }

        WorldCommandError? error = GetError(state, context, playerId, node, out WorldResourceSet cost);

        if (error is not null)
        {
            return WorldCommandResult.Fail(error.Value);
        }

        if (node.Upgrade is not null)
        {
            return WorldCommandResult.Success(Empty.Value, [new WorldResourceNodeUpgradeResumedEvent(playerId, NodeId, cost)]);
        }

        int targetLevel = node.Level + 1;

        return WorldCommandResult.Success(Empty.Value,
            [new WorldResourceNodeUpgradeStartedEvent(playerId, NodeId, cost, targetLevel, MineUpgradeCalculator.GetUpgradeTurns(targetLevel, context.Scenario.Definition))]);
    }

    // Why the player can't start/resume an upgrade of this mine now (null = they can), and the gold it costs.
    internal static WorldCommandError? GetError(WorldState state, IEngineContext context, WorldPlayerId playerId, WorldResourceNode node, out WorldResourceSet cost)
    {
        cost = WorldResourceSet.Empty;

        if (!MineUpgradeCalculator.AppliesTo(state))
        {
            return WorldCommandError.ResourceNodeUpgradeNotAvailable;
        }

        WorldPlayerId? landOwner = WorldPlan.For(state).GetLandOwner(node.Position);

        if (landOwner != playerId)
        {
            return WorldCommandError.ResourceNodeNotOwned;
        }

        ScenarioDefinition scenario = context.Scenario.Definition;

        if (node.Upgrade is { } upgrade)
        {
            if (MineUpgradeCalculator.IsActive(upgrade, landOwner))
            {
                return WorldCommandError.ResourceNodeAlreadyUpgrading;
            }

            cost = WorldResourceSet.Empty with { Gold = MineUpgradeCalculator.GetResumeCost(upgrade, scenario) };
        }
        else if (node.Level >= MineUpgradeCalculator.MaxLevel)
        {
            return WorldCommandError.ResourceNodeFullyUpgraded;
        }
        else
        {
            cost = WorldResourceSet.Empty with { Gold = MineUpgradeCalculator.GetUpgradeCost(node.Level + 1, scenario) };
        }

        if (!ResourceSetCalculator.CanAfford(state.Players[playerId].Resources, cost))
        {
            return WorldCommandError.InsufficientResources;
        }

        return null;
    }
}
