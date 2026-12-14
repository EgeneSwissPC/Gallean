using CommunityToolkit.Mvvm.Input;

namespace Gallean.Client;

// Gallean Upgrade (v0.21.0 merge, decision Q5): Ctrl+G toggles the map grid setting (plain G stays Continue). The
// render request follows the setting through OnGamePropertyChanged.
internal sealed partial class WorldScreenViewModel
{
    [RelayCommand]
    private void ToggleMapGrid()
    {
        Game.ToggleMapGrid();
    }
}
