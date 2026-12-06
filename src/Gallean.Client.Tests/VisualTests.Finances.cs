using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Gallean.Common;
using Gallean.Configuration;
using Gallean.Engine;
using Avalonia.VisualTree;
using Gallean.Tests.Common;

namespace Gallean.Client.Tests;

// Gallean Upgrade, finances overview phase 1 (docs/finances-overview.md): the Finances pill and list on a real 256x256
// custom map with the real pack, mines in every state, opened with the F key, in English and Russian.
public sealed partial class VisualTests
{
    [AvaloniaTest]
    public async Task FinancesListTest()
    {
        using Sandbox sb = Sandbox.Create();

        (GameViewModel gameViewModel, GameView window, GameModel model, WorldScreenViewModel world) = await StartLargeMapAsync(sb, state => FinancesState(state, 9999));

        WorldPlan plan = WorldPlan.For(model.Snapshot.WorldState);
        TestContext.Out.WriteLine(string.Join(", ", model.Snapshot.WorldState.ResourceNodes.Values.Select(node => $"{node.Id.Value}@{node.Position} owner={plan.GetLandOwner(node.Position)?.Value}")));
        await CaptureAsync(window, "1-world");

        for (int i = 0; i < 100 && !world.OpenFinancesCommand.CanExecute(null); i++)
        {
            await SkipFramesAsync(10);
        }

        window.KeyPress(Key.F, RawInputModifiers.None, PhysicalKey.F, "f");
        window.KeyRelease(Key.F, RawInputModifiers.None, PhysicalKey.F, "f");
        await SkipFramesAsync(20);

        ManagementScreenViewModel screen = Assert.IsOfType<ManagementScreenViewModel>(gameViewModel.TopScreen);
        FinancesTabViewModel finances = Assert.IsOfType<FinancesTabViewModel>(screen.SelectedTab);
        WorldGetPlayerInfoCommand.Result income = model.World.DryRunCommand(new WorldGetPlayerInfoCommand(model.Snapshot.ViewPlayerId)).Data;

        TestContext.Out.WriteLine($"rows={finances.Rows.Count}: {string.Join(" | ", finances.Rows.Select(row => $"{row.Name} {row.LevelText} {row.StatusText} {row.IncomeText}"))}");
        TestContext.Out.WriteLine($"totals={finances.Totals.Resources} income screen={income.ResourceNodesIncome}");
        Assert.That(finances.Rows, Has.Count.EqualTo(5), "Own mines only: the map's mine and four added on Empire land.");
        Assert.That(finances.Totals.Resources, Is.EqualTo(income.ResourceNodesIncome));
        await CaptureAsync(window, "2-list");

        finances.ShowAllVisible = true;
        finances.SortByCommand.Execute(FinanceSortColumn.Status);
        await SkipFramesAsync(10);
        Assert.That(finances.Rows, Has.Count.EqualTo(7));
        await CaptureAsync(window, "3-all-status");

        gameViewModel.CloseScreen(screen);
        SettingsScreenViewModel settings = new(gameViewModel) { InterfaceLanguage = Language.Russian };
        await SkipFramesAsync(20);
        await CaptureAsync(window, "4-world-ru");

        world.OpenFinancesCommand.Execute(null);
        await SkipFramesAsync(20);
        await CaptureAsync(window, "5-list-ru");

        settings.InterfaceLanguage = Language.English;
        FinancesTabViewModel.LastSortOrder = FinancesTabViewModel.DefaultSortOrder;
        FinancesTabViewModel.LastShowAllVisible = false;
    }

    // Phase 2: rows with Upgrade / Resume buttons, the confirmation opened by a real click on a row's button (the row
    // itself must not jump), the row after the upgrade (gold drops, the other upgrade now red), and the world after a
    // real click on a row (camera on the mine), in English and Russian. 2600 gold: one 2000 upgrade, then too little.
    [AvaloniaTest]
    public async Task FinancesRowActionsTest()
    {
        using Sandbox sb = Sandbox.Create();

        (GameViewModel gameViewModel, GameView window, GameModel model, WorldScreenViewModel world) = await StartLargeMapAsync(sb, state => FinancesState(state, 2600));

        for (int i = 0; i < 100 && !world.OpenFinancesCommand.CanExecute(null); i++)
        {
            await SkipFramesAsync(10);
        }

        WorldPlayerId viewer = model.Snapshot.ViewPlayerId;

        async Task<(ManagementScreenViewModel, FinancesTabViewModel)> OpenAsync()
        {
            window.KeyPress(Key.F, RawInputModifiers.None, PhysicalKey.F, "f");
            window.KeyRelease(Key.F, RawInputModifiers.None, PhysicalKey.F, "f");
            await SkipFramesAsync(20);

            ManagementScreenViewModel opened = Assert.IsOfType<ManagementScreenViewModel>(gameViewModel.TopScreen);

            return (opened, Assert.IsOfType<FinancesTabViewModel>(opened.SelectedTab));
        }

        void Click(Control control)
        {
            Point point = Assert.NotNull(control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window));

            window.MouseMove(point);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
        }

        Control UpgradeButton(WorldPosition position) => window.GetVisualDescendants().OfType<PriceButton>()
            .Single(button => button.DataContext is FinanceRowViewModel row && row.Position == position && button.IsVisible);

        Control RowButton(WorldPosition position) => window.GetVisualDescendants().OfType<Button>()
            .Single(button => button.Classes.Contains("row-button") && button.DataContext is FinanceRowViewModel row && row.Position == position);

        WorldPosition mapMine = LargeMapMine;
        WorldPosition pausedMine = new(24, 25);
        WorldPosition rivalMine = new(205, 200);

        (ManagementScreenViewModel screen, FinancesTabViewModel finances) = await OpenAsync();
        TestContext.Out.WriteLine($"rows: {string.Join(" | ", finances.Rows.Select(row => $"{row.Name} {row.Position} {row.StatusText} upgrade={row.Upgrade?.Label}/{row.Upgrade?.Cost}/{row.Upgrade?.CanUpgrade}"))}");
        Assert.That(finances.Rows.Count(row => row.HasUpgrade), Is.EqualTo(3), "Map mine and life mana (Upgrade), paused crystal (Resume).");
        await CaptureAsync(window, "1-rows");

        Click(UpgradeButton(mapMine));
        await SkipFramesAsync(10);

        // The button opens the confirmation; the row behind it doesn't jump.
        ConfirmPromptViewModel prompt = Assert.IsOfType<ConfirmPromptViewModel>(gameViewModel.TopScreen);
        Assert.That(world.CameraFocus, Is.Not.EqualTo(mapMine));
        TestContext.Out.WriteLine($"prompt: {prompt.Title.Text} / {prompt.Message.Text}");
        await CaptureAsync(window, "2-confirm");

        int goldBefore = model.Snapshot.WorldState.Players[viewer].Resources.Gold;

        await prompt.ConfirmCommand.ExecuteAsync(null);
        await SkipFramesAsync(20);

        FinanceRowViewModel upgraded = finances.Rows.Single(row => row.Position == mapMine);
        Assert.That(gameViewModel.TopScreen, Is.SameAs(screen));
        Assert.That(model.Snapshot.WorldState.Players[viewer].Resources.Gold, Is.EqualTo(goldBefore - 2000));
        Assert.That((upgraded.StatusText, upgraded.IncomeText, upgraded.HasUpgrade), Is.EqualTo(("Upgrading to 4: 0 / 4 turns", "+0", false)));
        Assert.That(finances.Rows.Single(row => row.Name == "Life mana crystal" && row.Level == 3).Upgrade!.Reason, Is.EqualTo("Not enough resources"));
        await CaptureAsync(window, "3-after-upgrade");

        finances.ShowAllVisible = true;
        await SkipFramesAsync(10);
        Click(RowButton(rivalMine));
        await SkipFramesAsync(30);

        Assert.That(gameViewModel.TopScreen, Is.SameAs(world));
        Assert.That(world.CameraFocus, Is.EqualTo(rivalMine));
        await CaptureAsync(window, "4-world-after-row-click");

        SettingsScreenViewModel settings = new(gameViewModel) { InterfaceLanguage = Language.Russian };
        await SkipFramesAsync(20);

        (_, FinancesTabViewModel russian) = await OpenAsync();
        russian.ShowAllVisible = false;
        await SkipFramesAsync(10);
        await CaptureAsync(window, "5-rows-ru");

        Click(UpgradeButton(pausedMine));
        await SkipFramesAsync(10);

        ConfirmPromptViewModel resume = Assert.IsOfType<ConfirmPromptViewModel>(gameViewModel.TopScreen);
        TestContext.Out.WriteLine($"prompt ru: {resume.Title.Text} / {resume.Message.Text}");
        await CaptureAsync(window, "6-confirm-ru");

        gameViewModel.CloseScreen(resume);
        await SkipFramesAsync(10);
        Assert.That(model.Snapshot.WorldState.Players[viewer].Resources.Gold, Is.EqualTo(goldBefore - 2000), "Cancel spends nothing.");

        Click(RowButton(mapMine));
        await SkipFramesAsync(30);
        Assert.That(world.CameraFocus, Is.EqualTo(mapMine));
        await CaptureAsync(window, "7-world-ru");

        settings.InterfaceLanguage = Language.English;
        FinancesTabViewModel.LastSortOrder = FinancesTabViewModel.DefaultSortOrder;
        FinancesTabViewModel.LastShowAllVisible = false;
    }

    // Mines in every state on the Empire's land (the map's mine at (26, 21) level 3, level 5, upgrading, paused, idle
    // level 3 life mana) plus a rival and an unowned one; every tile explored; the Empire gets the given gold.
    private static WorldState FinancesState(WorldState state, int gold)
    {
        WorldPlayer human = state.Players.Values.Single(player => player.Race == WorldRace.Human);
        WorldPlayer undead = state.Players.Values.Single(player => player.Race == WorldRace.Undead);
        WorldResourceNode Node(string id, int x, int y, WorldResourceType type, int level, WorldResourceNodeUpgrade? upgrade = null) =>
            new(new WorldResourceNodeId(id), new WorldPosition(x, y), type, AiPriority: 1) { Level = level, Upgrade = upgrade };

        var nodes = state.ResourceNodes;

        foreach (WorldResourceNode node in new[]
                 {
                     Node("FIN0000001", 25, 16, WorldResourceType.Gold, 5),
                     Node("FIN0000002", 16, 25, WorldResourceType.Gold, 2, new WorldResourceNodeUpgrade(human.Id, 3, 1, 3, Paused: false)),
                     Node("FIN0000003", 24, 25, WorldResourceType.LifeMana, 1, new WorldResourceNodeUpgrade(undead.Id, 2, 1, 2, Paused: false)),
                     Node("FIN0000004", 15, 17, WorldResourceType.LifeMana, 3),
                     Node("FIN0000005", 205, 200, WorldResourceType.Gold, 4),
                     Node("FIN0000006", 60, 60, WorldResourceType.RuneMana, 2)
                 })
        {
            nodes = nodes.SetItem(node.Id, node);
        }

        // The mine placed by the map (26, 21) becomes level 3; every tile explored so the other mines are visible.
        WorldState withMines = WithMine(state with { ResourceNodes = nodes }, node => node with { Level = 3 });
        WorldPlayer seeing = human with
        {
            FogOfWar = ImmutableBitmap.Create(state.Map.Width, state.Map.Height, initialValue: true),
            Resources = new WorldResourceSet(gold, 9999, 9999, 9999, 9999, 9999)
        };

        return withMines with { Players = withMines.Players.SetItem(human.Id, seeing) };
    }
}
