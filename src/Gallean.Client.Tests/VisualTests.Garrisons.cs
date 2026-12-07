using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Gallean.Common;
using Gallean.Configuration;
using Gallean.Engine;
using Gallean.Tests.Common;

namespace Gallean.Client.Tests;

// Gallean Upgrade, armies overview phase 2 (docs/armies-overview.md): the Garrisons tab on S107 with the real pack: the
// capital and every city of the map given to the player (one with an empty garrison, wounded and dead units in
// others), reached with K then E; a header click, a real row click into the city and Esc back, Q back to the Armies
// tab, then the same tab in Russian.
public sealed partial class VisualTests
{
    [AvaloniaTest]
    public async Task GarrisonsListTest()
    {
        using Sandbox sb = Sandbox.Create();

        GarrisonsTabViewModel.LastSortOrder = GarrisonsTabViewModel.DefaultSortOrder;
        ArmiesTabViewModel.LastSortOrder = ArmiesTabViewModel.DefaultSortOrder;
        ArmiesTabViewModel.LastShowUnits = true;

        GameModel gameModel = LoadGarrisonsScenario();
        (GameViewModel gameViewModel, GameView window) = Initialize(sb, BaseWidth, BaseHeight);
        SettingsScreenViewModel? settings = null;

        try
        {
            WorldScreenViewModel world = new(gameModel, gameViewModel, new RandomProvider(0));
            gameViewModel.ShowScreen(world);
            await WaitForWorldAsync(window);

            for (int i = 0; i < 100 && !world.OpenArmiesCommand.CanExecute(null); i++)
            {
                await SkipFramesAsync(10);
            }

            ArmiesTabViewModel armies = await OpenArmiesWithKeyAsync(window, gameViewModel);
            ManagementScreenViewModel screen = Assert.IsOfType<ManagementScreenViewModel>(gameViewModel.TopScreen);
            Assert.That(screen.Tabs, Has.Count.EqualTo(2));
            await CaptureAsync(window, "0-armies-tab");

            GarrisonsTabViewModel garrisons = await PressTabKeyAsync<GarrisonsTabViewModel>(window, screen, Key.E, PhysicalKey.E, "e");
            await TestContext.Out.WriteLineAsync(string.Join(Environment.NewLine, garrisons.Rows.Select(row =>
                $"{row.Name} | {row.LevelText} | {row.UnitsText} | {row.WoundedText} | {row.SlotsText} | units: " +
                string.Join(", ", row.Units.Select(unit => $"{unit.Level}{(unit.IsWounded ? " wounded" : string.Empty)}{(unit.IsAlive ? string.Empty : " dead")}")))));

            Assert.That(garrisons.Rows, Has.Count.GreaterThanOrEqualTo(4));
            Assert.That(garrisons.Rows[0].IsCapital, Is.True);
            Assert.That(garrisons.Rows.Any(row => row.IsEmpty), Is.True);
            Assert.That(garrisons.Rows.SelectMany(row => row.Units).Any(unit => unit.IsWounded), Is.True);
            Assert.That(garrisons.Rows.SelectMany(row => row.Units).Any(unit => !unit.IsAlive), Is.True);
            Assert.That(window.GetVisualDescendants().OfType<CheckBox>().Any(box => box.IsEffectivelyVisible), Is.False, "Show units is on the Armies tab only.");
            await CaptureAsync(window, "1-garrisons");

            // Sort by a header click (Wounded).
            Button woundedHeader = window.GetVisualDescendants().OfType<Button>()
                .Single(button => button.Classes.Contains("column-sort") && button.CommandParameter is GarrisonSortColumn.Wounded);
            await ClickControlAsync(window, woundedHeader);
            Assert.That(garrisons.SortOrder, Is.EqualTo(new GarrisonSortOrder(GarrisonSortColumn.Wounded, Reversed: false)));
            await CaptureAsync(window, "2-sorted-wounded");

            // A real click on the second row opens that city; Esc returns to the Garrisons tab.
            ScrollViewer scroll = window.GetVisualDescendants().OfType<ScrollViewer>().Single(viewer => viewer.Name == "RowsScroll" && viewer.IsEffectivelyVisible);
            Button[] rows = [.. scroll.GetVisualDescendants().OfType<Button>().Where(button => button.Classes.Contains("row-button"))];
            GarrisonRowViewModel second = (GarrisonRowViewModel)rows[1].DataContext!;
            await ClickControlAsync(window, rows[1]);
            await SkipFramesAsync(30);
            ManagementScreenViewModel city = Assert.IsOfType<ManagementScreenViewModel>(gameViewModel.TopScreen);
            Assert.That(Assert.IsOfType<CityTabViewModel>(city.SelectedTab).CityTitle, Is.EqualTo(second.Name));
            await CaptureAsync(window, "3-city");

            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            await SkipFramesAsync(30);
            Assert.That(gameViewModel.TopScreen, Is.SameAs(screen), "Esc goes back to the list.");
            Assert.That(screen.SelectedTab, Is.SameAs(garrisons));
            await CaptureAsync(window, "4-back");

            // Q back to the Armies tab.
            Assert.That(await PressTabKeyAsync<ArmiesTabViewModel>(window, screen, Key.Q, PhysicalKey.Q, "q"), Is.SameAs(armies));

            // Russian (the language changes in the settings, so the list is opened again with K, then E).
            gameViewModel.CloseScreen(screen);
            settings = new(gameViewModel) { InterfaceLanguage = Language.Russian };
            await SkipFramesAsync(20);
            await OpenArmiesWithKeyAsync(window, gameViewModel);
            ManagementScreenViewModel russianScreen = Assert.IsOfType<ManagementScreenViewModel>(gameViewModel.TopScreen);
            await CaptureAsync(window, "5-armies-tab-ru");
            GarrisonsTabViewModel russian = await PressTabKeyAsync<GarrisonsTabViewModel>(window, russianScreen, Key.E, PhysicalKey.E, "e");
            Assert.That(russian.SortOrder, Is.EqualTo(new GarrisonSortOrder(GarrisonSortColumn.Wounded, Reversed: false)), "Remembered from the last opening.");
            await CaptureAsync(window, "6-garrisons-ru");
            russian.SortByCommand.Execute(GarrisonSortColumn.City);
            await SkipFramesAsync(10);
            await CaptureAsync(window, "7-garrisons-ru-by-city");
        }
        finally
        {
            if (settings is not null)
            {
                settings.InterfaceLanguage = Language.English;
            }

            GarrisonsTabViewModel.LastSortOrder = GarrisonsTabViewModel.DefaultSortOrder;
            ArmiesTabViewModel.LastSortOrder = ArmiesTabViewModel.DefaultSortOrder;
            ArmiesTabViewModel.LastShowUnits = true;
        }
    }

    private static async Task<T> PressTabKeyAsync<T>(GameView window, ManagementScreenViewModel screen, Key key, PhysicalKey physical, string text)
        where T : ManagementTabViewModel
    {
        window.KeyPress(key, RawInputModifiers.None, physical, text);
        window.KeyRelease(key, RawInputModifiers.None, physical, text);
        await SkipFramesAsync(20);

        return Assert.IsOfType<T>(screen.SelectedTab);
    }

    // S107 after the game start; every city of the map becomes the player's, with garrisons of the race's soldiers at
    // levels 1-5: the second city empty, some units wounded or dead; the capital gets three units, one wounded.
    private GameModel LoadGarrisonsScenario()
    {
        GameModel started = LoadScenario(null);
        started.World.DispatchCommandAsync(new WorldStartGameCommand()).GetAwaiter().GetResult();
        WorldState state = started.World.State;
        WorldPlayerId viewer = started.Snapshot.ViewPlayerId;
        IGameDefinitionProvider definitions = started.Definitions;
        WorldRaceDefinition race = definitions.GetRace(state.Players[viewer].Race);
        UnitDefinitionId[] soldiers = [.. race.Units.Where(id => !definitions.GetUnit(id).IsLarge)];
        GridPosition[] slots = [GridPosition.FrontCenter, GridPosition.FrontTop, GridPosition.FrontBottom, GridPosition.BackCenter, GridPosition.BackTop, GridPosition.BackBottom];
        int counter = 0;

        UnitGrid<WorldUnit> Garrison(int count, int seed)
        {
            UnitGrid<WorldUnit>.Builder builder = new();

            for (int i = 0; i < count; i++)
            {
                UnitDefinitionId id = soldiers[(seed + i) % soldiers.Length];
                int level = definitions.GetUnit(id).Level + (seed + i) % 5;
                WorldUnit unit = new(new WorldUnitId($"Garrison{counter++:D3}"), id, 1, 0, level, [], null, false);
                int max = started.Stats.GetWorldUnitStats(unit).MaxHitpoints;
                int hitpoints = (seed + i) % 4 == 1 ? max / 3 : (seed + i) % 5 == 3 ? 0 : max;
                builder.Place(unit with { Hitpoints = hitpoints }, slots[i], false);
            }

            return builder.Build();
        }

        Dictionary<WorldFortificationId, WorldFortification> changed = [];
        int index = 0;

        foreach (WorldFortification fortification in state.Fortifications.Values.OrderBy(value => value.Id.Value, StringComparer.Ordinal))
        {
            if (fortification is WorldCapital capital && capital.OwnerId == viewer)
            {
                changed[capital.Id] = capital with { Garrison = Garrison(3, 0) };
            }
            else if (fortification is WorldCity town)
            {
                int capacity = town.DefinitionId.Level;
                int count = index == 1 ? 0 : Math.Max(1, capacity - index % 2);
                changed[town.Id] = town with { OwnerId = viewer, Garrison = Garrison(count, index + 1) };
                index++;
            }
        }

        Assert.That(index, Is.GreaterThanOrEqualTo(3), "S107 needs at least three cities");

        return LoadScenario(state with { Fortifications = state.Fortifications.SetItems(changed) });
    }
}
