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
    // Shop restock rules (docs/large-map-shop-restock.md, phase 2): the Shops block of the economy panel, its defaults,
    // an edited state and the Russian text.
    [AvaloniaTest]
    public async Task MapEditorShopRestockTest()
    {
        using Sandbox sb = Sandbox.Create();

        (GameViewModel gameViewModel, GameView window, GameLoader loader) = InitializeMapEditor(sb);
        CustomMapStore store = Assert.NotNull(loader.CreateMapStore());

        await gameViewModel.OpenMapEditorAsync(store, _ => CreateSampleMap("S600SC0000", "Two kingdoms"));
        MapEditorScreenViewModel editor = Assert.IsOfType<MapEditorScreenViewModel>(gameViewModel.RootScreen);
        MapEditorScreenView view = await WaitForMapEditorAsync(window);
        editor.ToggleEconomyCommand.Execute(null);
        await SkipFramesAsync(10);

        async Task ScrollToShopsAsync()
        {
            Avalonia.Controls.ItemsControl weights = view.GetVisualDescendants().OfType<Avalonia.Controls.ItemsControl>().First(control => control.Name == "ShopWeightsList");
            Avalonia.Controls.ScrollViewer economyScroll = weights.FindAncestorOfType<Avalonia.Controls.ScrollViewer>()!;
            economyScroll.Offset = new Vector(0, Math.Max(0, weights.TranslatePoint(default, (Avalonia.Visual)economyScroll.Content!)!.Value.Y - 200));
            await SkipFramesAsync(10);
        }

        await ScrollToShopsAsync();
        Assert.That(editor.ShopWeightFields.Select(field => field.Text), Is.EqualTo(new[] { "50", "25", "15", "7", "3" }));
        await CaptureAsync(window, "1-defaults");

        editor.ShopRestockInterval = 3;
        editor.ShopWeightFields[4].Text = "20";
        await SkipFramesAsync(10);
        Assert.That((editor.Map.ShopRestockInterval, editor.Map.ShopRestockWeights[4]), Is.EqualTo((3, 20)));
        await CaptureAsync(window, "2-edited");

        SettingsScreenViewModel settings = new(gameViewModel);
        settings.InterfaceLanguage = Language.Russian;
        // Re-show the panel's rule fields so the view model texts come in Russian too.
        editor.SelectedBankRace = editor.BankRaces[1];
        editor.SelectedBankRace = editor.BankRaces[0];
        await ScrollToShopsAsync();
        await CaptureAsync(window, "3-russian");
        settings.InterfaceLanguage = Language.English;
    }
}
