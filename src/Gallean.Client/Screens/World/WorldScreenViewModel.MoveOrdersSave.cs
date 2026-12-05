using Gallean.Configuration;
using Gallean.Engine;

namespace Gallean.Client;

// Gallean Upgrade: planned moves kept across save and load (docs/move-orders-save.md). The save
// itself is unchanged: GameViewModel writes these to the save's sidecar file (save-N.moves.json)
// and hands them back after loading. Move orders store their destination (the path is
// recalculated); explorers and rod planters store only their flag and re-pick their target.
internal sealed partial class WorldScreenViewModel
{
    // Planned moves of every human player's armies (hot-seat: all of them; the client keeps one set).
    public IReadOnlyList<GameSaveMoveOrder> GetSavedMoveOrders()
    {
        List<GameSaveMoveOrder> orders = [];

        foreach (WorldStack stack in WorldState.Stacks.Values)
        {
            if (!IsHumanOwned(stack))
            {
                continue;
            }

            bool exploring = IsExploring(stack.Id);
            bool rodding = IsAutoRodding(stack.Id);

            if (exploring || rodding)
            {
                orders.Add(new GameSaveMoveOrder(stack.Id.Value, null, null, AvoidBattles: false, AutoExplore: !rodding, AutoRod: rodding));
            }
            else if (HasMoveOrder(stack) && stackDestinations.TryGetValue(stack.Id, out WorldPathDestination? destination))
            {
                orders.Add(new GameSaveMoveOrder(stack.Id.Value, destination.Position.X, destination.Position.Y, destination.AvoidBattles, AutoExplore: false, AutoRod: false));
            }
        }

        orders.Sort((left, right) => string.CompareOrdinal(left.StackId, right.StackId));

        return orders;
    }

    // Puts loaded planned moves back. Invalid ones are dropped silently: the army is gone, isn't a
    // human player's, or (for the player whose turn it is) its destination can't be reached.
    // Other hot-seat players' destinations are checked by their own walk, like any order that
    // became blocked during play.
    public void RestoreMoveOrders(IReadOnlyList<GameSaveMoveOrder> orders)
    {
        foreach (GameSaveMoveOrder order in orders)
        {
            WorldStackId stackId = new(order.StackId);

            if (!WorldState.Stacks.TryGetValue(stackId, out WorldStack? stack) || !IsHumanOwned(stack))
            {
                continue;
            }

            if (order.AutoRod || order.AutoExplore)
            {
                exploringStacks.Add(stackId);

                if (order.AutoRod)
                {
                    roddingStacks.Add(stackId);
                }

                continue;
            }

            if (order is not { X: int x, Y: int y })
            {
                continue;
            }

            WorldPosition position = new(x, y);

            if (!WorldState.Map.IsValidPosition(position) || position == stack.Position)
            {
                continue;
            }

            if (stack.OwnerId == WorldState.TurnInfo.CurrentPlayerId &&
                GameModel.World.DryRunCommand(new WorldGetPathCommand(stackId, position, order.AvoidBattles)).Failed)
            {
                continue;
            }

            stackDestinations = stackDestinations.SetItem(stackId, new WorldPathDestination(position, order.AvoidBattles));
            confirmedOrders.Add(stackId);
        }

        orderTurnsState = null;
        UpdateSelectedPath();
        NotifyMoveOrderCommandsChanged();
        RefreshAutoExploreState();
    }

    private bool IsHumanOwned(WorldStack stack)
    {
        return WorldState.Players.TryGetValue(stack.OwnerId, out WorldPlayer? player) && !player.IsAi;
    }
}
