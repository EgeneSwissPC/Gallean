using Avalonia;
using Avalonia.Headless.NUnit;
using Avalonia.VisualTree;
using Gallean.Common;
using Gallean.Configuration;
using Gallean.Engine;
using Gallean.Tests.Common;

namespace Gallean.Client.Tests;

public sealed partial class VisualTests
{
    // Mage tower restock (docs/large-map-tower-restock.md, phase 2): the tower settings in the Shops block (defaults and
    // edited) and the race tick boxes in the tower screen (idle and ticked), in English and Russian.
    [AvaloniaTest]
    public async Task MapEditorTowerRestockTest()
    {
        using Sandbox sb = Sandbox.Create();

        (GameViewModel gameViewModel, GameView window, GameLoader loader) = InitializeMapEditor(sb);
        CustomMapStore store = Assert.NotNull(loader.CreateMapStore());

        await gameViewModel.OpenMapEditorAsync(store, _ => CreateSampleMap("S600SC0000", "Two kingdoms"));
        MapEditorScreenViewModel editor = Assert.IsOfType<MapEditorScreenViewModel>(gameViewModel.RootScreen);
        MapEditorScreenView view = await WaitForMapEditorAsync(window);
        editor.ToggleEconomyCommand.Execute(null);
        await SkipFramesAsync(10);

        async Task ScrollToTowersAsync()
        {
            Avalonia.Controls.ItemsControl weights = view.GetVisualDescendants().OfType<Avalonia.Controls.ItemsControl>().First(control => control.Name == "TowerWeightsList");
            Avalonia.Controls.ScrollViewer economyScroll = weights.FindAncestorOfType<Avalonia.Controls.ScrollViewer>()!;
            economyScroll.Offset = new Vector(0, Math.Max(0, weights.TranslatePoint(default, (Avalonia.Visual)economyScroll.Content!)!.Value.Y - 300));
            await SkipFramesAsync(10);
        }

        await ScrollToTowersAsync();
        Assert.That(editor.TowerWeightFields.Select(field => field.Text), Is.EqualTo(new[] { "35", "25", "20", "12", "8" }));
        await CaptureAsync(window, "1-defaults");

        editor.TowerRestockInterval = 3;
        editor.TowerWeightFields[4].Text = "30";
        await SkipFramesAsync(10);
        Assert.That((editor.Map.TowerRestockInterval, editor.Map.TowerRestockWeights[4]), Is.EqualTo((3, 30)));
        await CaptureAsync(window, "2-edited");
        editor.ToggleEconomyCommand.Execute(null);

        // A mage tower: idle (no race ticked) and with two races ticked.
        editor.SelectTool(MapEditorTool.Site);
        editor.SelectedSiteType = editor.SiteTypes.Single(option => option.Value == CustomMapSiteType.MageTower);
        WorldPosition tile = new(12, 27);
        editor.BeginStroke(tile);
        Assert.That(editor.Map.Sites.Count(site => site.Type == CustomMapSiteType.MageTower), Is.EqualTo(1), "The tower must be placed.");
        editor.BeginStroke(tile);
        MapEditorSiteScreenViewModel mage = Assert.IsOfType<MapEditorSiteScreenViewModel>(gameViewModel.TopScreen);
        await SkipFramesAsync(10);
        await CaptureAsync(window, "3-tower");

        mage.TowerRaces[0].IsChecked = true;
        mage.TowerRaces[3].IsChecked = true;
        await SkipFramesAsync(10);
        await CaptureAsync(window, "4-tower-ticked");
        mage.ConfirmCommand.Execute(null);
        Assert.That(editor.Map.Sites.Single(site => site.Type == CustomMapSiteType.MageTower).TowerRaces, Is.EqualTo(new[] { WorldRace.Human, WorldRace.Undead }));

        SettingsScreenViewModel settings = new(gameViewModel);
        settings.InterfaceLanguage = Language.Russian;
        editor.BeginStroke(tile);
        Assert.IsOfType<MapEditorSiteScreenViewModel>(gameViewModel.TopScreen);
        await SkipFramesAsync(10);
        await CaptureAsync(window, "5-tower-russian");
        Assert.IsOfType<MapEditorSiteScreenViewModel>(gameViewModel.TopScreen).CloseCommand.Execute(null);

        editor.ToggleEconomyCommand.Execute(null);
        // Re-show the panel's rule fields so the view model texts come in Russian too.
        editor.SelectedBankRace = editor.BankRaces[1];
        editor.SelectedBankRace = editor.BankRaces[0];
        await ScrollToTowersAsync();
        await CaptureAsync(window, "6-russian");
        settings.InterfaceLanguage = Language.English;
    }
}
