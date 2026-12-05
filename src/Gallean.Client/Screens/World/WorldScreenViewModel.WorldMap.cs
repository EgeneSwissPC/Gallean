using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Gallean.Client;

// Gallean Upgrade: the full-screen world map overlay (docs/world-map-overlay.md). M opens and closes it, Esc closes
// it, a left click on the map closes it and moves the camera there. It opens at any time, also during other players'
// turns and animations: it only reads the snapshot and moves the camera.
internal sealed partial class WorldScreenViewModel
{
    [ObservableProperty]
    public partial bool IsWorldMapOpen { get; private set; }

    [RelayCommand]
    private void ToggleWorldMap()
    {
        IsWorldMapOpen = !IsWorldMapOpen;
    }

    public void CloseWorldMap()
    {
        IsWorldMapOpen = false;
    }

    // A left click on the overlay's map: close it and centre the camera on that tile.
    public void JumpFromWorldMap(WorldPosition position)
    {
        IsWorldMapOpen = false;
        FocusCamera(position, TimeSpan.Zero);
    }

    // Esc closes the map before anything else (cancelling a move, the game menu).
    private bool TryCloseWorldMap()
    {
        if (!IsWorldMapOpen)
        {
            return false;
        }

        IsWorldMapOpen = false;

        return true;
    }
}
