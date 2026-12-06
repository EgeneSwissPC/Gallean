using CommunityToolkit.Mvvm.Input;

namespace Gallean.Client;

// Gallean Upgrade (docs/finances-overview.md): the Finances button (F) opens the list of the player's mines and mana
// sources.
internal sealed partial class WorldScreenViewModel
{
    [RelayCommand(CanExecute = nameof(CanOpenFinances))]
    private void OpenFinances()
    {
        ClearSelectedAction();
        Game.OpenScreen(ManagementScreenViewModel.CreateForFinances(GameModel, Game));
    }

    private bool CanOpenFinances()
    {
        return !IsBusy && WorldState.TurnInfo.CurrentPlayerId == ViewPlayerId;
    }
}
