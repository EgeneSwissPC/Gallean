using Avalonia.Input;
using Gallean.Common;
using Gallean.Configuration;
using Gallean.Engine;
using Gallean.Entities.GameData;
using Gallean.Tests.Common;

namespace Gallean.Client.Tests;

// The map editor shows upstream's map grid when Settings > Map grid is on; Ctrl+G flips that saved setting.
public sealed class MapEditorMapGridTests
{
    [Test]
    public async Task CtrlGTogglesTheSavedGridTest()
    {
        using Sandbox sb = Sandbox.Create();
        GameLoader loader = new(new RandomProvider(0), GameDataCommon.Path, mod: null, sb.GetPath("maps"));
        using GameViewModel game = new TestGameViewModelBuilder()
            .WithGameLoader(loader)
            .WithSaveStore(new GameSaveStore(sb.GetPath("saves"), 10))
            .WithSettingsStore(new GameSettingsStore(sb.GetPath("config")))
            .WithSettings(GameSettings.Default with { MapGrid = true })
            .Build();

        game.ShowMapEditorCommand.Execute(null);
        MapEditorMenuScreenViewModel menu = Assert.IsOfType<MapEditorMenuScreenViewModel>(game.RootScreen);
        menu.Name = "Grid";
        menu.SelectedSize = menu.Sizes.Single(size => size.Value == 48);

        foreach (MapEditorRaceOption race in menu.Races)
        {
            race.IsSelected = race.Race is WorldRace.Human or WorldRace.Dwarf;
        }

        await menu.CreateCommand.ExecuteAsync(null);
        MapEditorScreenViewModel editor = Assert.IsOfType<MapEditorScreenViewModel>(game.RootScreen);

        Assert.That(editor.RenderRequest.MapGridEnabled, Is.True, "The editor follows the game's setting.");
        Assert.That(MapEditorVisual.GetControlKeyCommand(editor, Key.G), Is.SameAs(editor.ToggleMapGridCommand));
        Assert.That(MapEditorVisual.GetControlKeyCommand(editor, Key.Z), Is.SameAs(editor.UndoCommand));
        Assert.That(MapEditorVisual.GetControlKeyCommand(editor, Key.S), Is.SameAs(editor.SaveCommand));

        MapEditorVisual.GetControlKeyCommand(editor, Key.G)!.Execute(null);

        Assert.That(game.Settings.MapGrid, Is.False);
        Assert.That(editor.RenderRequest.MapGridEnabled, Is.False);
        Assert.That((await new GameSettingsStore(sb.GetPath("config")).TryLoadAsync())?.MapGrid, Is.False, "Saved, so the game shows the same.");

        editor.ToggleMapGridCommand.Execute(null);

        Assert.That(game.Settings.MapGrid, Is.True);
        Assert.That(editor.RenderRequest.MapGridEnabled, Is.True);
    }
}
