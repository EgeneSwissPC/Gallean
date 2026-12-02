namespace Gallean.Engine;

// Gallean Upgrade: mine upgrades on large maps (docs/large-map-economy.md).
internal partial class WorldEngine
{
    WorldState IWorldEventVisitor<WorldState, WorldState>.Visit(WorldResourceNodeUpgradeStartedEvent ev, WorldState state)
    {
        WorldResourceNode node = state.ResourceNodes[ev.NodeId] with
        {
            Upgrade = new WorldResourceNodeUpgrade(ev.PlayerId, ev.TargetLevel, TurnsDone: 0, ev.TotalTurns, Paused: false)
        };

        return Pay(state, ev.PlayerId, ev.Cost) with { ResourceNodes = state.ResourceNodes.SetItem(ev.NodeId, node) };
    }

    WorldState IWorldEventVisitor<WorldState, WorldState>.Visit(WorldResourceNodeUpgradeResumedEvent ev, WorldState state)
    {
        WorldResourceNode node = state.ResourceNodes[ev.NodeId];
        node = node with { Upgrade = node.Upgrade! with { PlayerId = ev.PlayerId, Paused = false } };

        return Pay(state, ev.PlayerId, ev.Cost) with { ResourceNodes = state.ResourceNodes.SetItem(ev.NodeId, node) };
    }

    WorldState IWorldEventVisitor<WorldState, WorldState>.Visit(WorldResourceNodeUpgradeProgressedEvent ev, WorldState state)
    {
        WorldResourceNode node = state.ResourceNodes[ev.NodeId];
        node = node with { Upgrade = node.Upgrade! with { TurnsDone = ev.TurnsDone } };

        return state with { ResourceNodes = state.ResourceNodes.SetItem(ev.NodeId, node) };
    }

    WorldState IWorldEventVisitor<WorldState, WorldState>.Visit(WorldResourceNodeUpgradePausedEvent ev, WorldState state)
    {
        WorldResourceNode node = state.ResourceNodes[ev.NodeId];
        node = node with { Upgrade = node.Upgrade! with { Paused = true } };

        return state with { ResourceNodes = state.ResourceNodes.SetItem(ev.NodeId, node) };
    }

    WorldState IWorldEventVisitor<WorldState, WorldState>.Visit(WorldResourceNodeUpgradeCompletedEvent ev, WorldState state)
    {
        WorldResourceNode node = state.ResourceNodes[ev.NodeId] with { Level = ev.Level, Upgrade = null };

        return state with { ResourceNodes = state.ResourceNodes.SetItem(ev.NodeId, node) };
    }

    private static WorldState Pay(WorldState state, WorldPlayerId playerId, WorldResourceSet cost)
    {
        WorldPlayer player = state.Players[playerId];

        return state with { Players = state.Players.SetItem(playerId, player with { Resources = ResourceSetCalculator.Subtract(player.Resources, cost) }) };
    }
}
