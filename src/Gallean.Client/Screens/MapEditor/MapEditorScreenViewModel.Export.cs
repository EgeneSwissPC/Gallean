using CommunityToolkit.Mvvm.Input;
using Gallean.Configuration;
using Gallean.Engine;

namespace Gallean.Client;

// Gallean Upgrade (map editor "Export as .sg"): saves the map, then writes it as an original-format scenario file
// (<data folder>/Exports/<map name>.sg) that the game's custom scenario import loads. The .sg format has no place for
// the map rules, the editor's event extras or translations: the result says so, and the editor map keeps them.
internal sealed partial class MapEditorScreenViewModel
{
    // Tests point this at a sandbox.
    public string ExportsDirectory { get; set; } = AppDirectories.Exports;

    [RelayCommand]
    private void ExportSg()
    {
        if (!TrySave())
        {
            return;
        }

        string path;

        try
        {
            path = CustomMapSgExporter.ExportToFile(store.MapsDirectory, map.Id, map.Name, ExportsDirectory);
        }
        catch (Exception ex)
        {
            Game.ShowError(Tr("Failed to export map: {0}", ex.Message));
            return;
        }

        Status = Tr("Exported to {0}", path);
        Game.ShowInfo(IconMoniker.SaveGame, Tr("Exported as .sg"), Tr("Saved as {0}. Map rules, event extras and translations don't fit the .sg format and stay with the editor map.", path));
    }
}
