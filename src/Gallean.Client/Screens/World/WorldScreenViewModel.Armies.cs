using CommunityToolkit.Mvvm.Input;
using Gallean.Engine;

namespace Gallean.Client;

// What an army of the player is doing on its own (client-side states: move orders, auto explore, auto rod).
internal enum ArmyOrderKind
{
    MoveOrder,
    Exploring,
    AutoRod,
    None
}

internal readonly record struct ArmyOrderStatus(ArmyOrderKind Kind, int? Turns);

// Gallean Upgrade (docs/armies-overview.md): the Armies button (K) opens the list of the player's armies; a row click
// closes it and selects the army like a click on its card in the army bar.
internal sealed partial class WorldScreenViewModel
{
    [RelayCommand(CanExecute = nameof(CanOpenArmies))]
    private void OpenArmies()
    {
        ClearSelectedAction();
        Game.OpenScreen(ManagementScreenViewModel.CreateForArmies(GameModel, Game));
    }

    private bool CanOpenArmies()
    {
        return !IsBusy && WorldState.TurnInfo.CurrentPlayerId == ViewPlayerId;
    }

    // The army's order as the army bar card shows it: auto rod and explore win over the move order they walk with.
    internal ArmyOrderStatus GetArmyOrderStatus(WorldStackId stackId)
    {
        if (!WorldState.Stacks.TryGetValue(stackId, out WorldStack? stack))
        {
            return new ArmyOrderStatus(ArmyOrderKind.None, null);
        }
        else if (IsAutoRodding(stackId))
        {
            return new ArmyOrderStatus(ArmyOrderKind.AutoRod, null);
        }
        else if (IsExploring(stackId))
        {
            return new ArmyOrderStatus(ArmyOrderKind.Exploring, null);
        }
        else if (HasMoveOrder(stack))
        {
            return new ArmyOrderStatus(ArmyOrderKind.MoveOrder, GetOrderTurns(stack));
        }
        else
        {
            return new ArmyOrderStatus(ArmyOrderKind.None, null);
        }
    }

    // A row of the Armies list: the same as a click on the army's card in the army bar (select + centre the camera).
    internal void SelectArmyFromList(WorldStackId stackId)
    {
        if (SelectStackItemCommand.CanExecute(stackId))
        {
            SelectStackItemCommand.Execute(stackId);
        }
    }
}
