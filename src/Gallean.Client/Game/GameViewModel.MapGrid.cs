namespace Gallean.Client;

// Gallean Upgrade (v0.21.0 merge, decision Q5): Ctrl+G in the world view and in the map editor flips the saved map
// grid setting (Settings > Map grid), so both screens always show the same choice and it survives a restart.
internal sealed partial class GameViewModel
{
    public void ToggleMapGrid()
    {
        UpdateSettings(Settings with { MapGrid = !Settings.MapGrid });
    }
}
