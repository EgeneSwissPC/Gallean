namespace Gallean.Client;

// Ctrl+G in the map editor flips the saved map grid setting (Settings > Map grid), so the editor and the game show the
// same choice and it survives a restart.
internal sealed partial class GameViewModel
{
    public void ToggleMapGrid()
    {
        UpdateSettings(Settings with { MapGrid = !Settings.MapGrid });
    }
}
