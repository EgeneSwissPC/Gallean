using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Gallean.Common;
using Gallean.Configuration;
using Gallean.Engine;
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

        (GameViewModel gameViewModel, GameView window, GameModel model, WorldScreenViewModel world) = await StartLargeMapAsync(sb, state =>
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
                Resources = new WorldResourceSet(9999, 9999, 9999, 9999, 9999, 9999)
            };

            return withMines with { Players = withMines.Players.SetItem(human.Id, seeing) };
        });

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
}
