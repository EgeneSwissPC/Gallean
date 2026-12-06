using Avalonia.Input;
using Gallean.Common;
using Gallean.Engine;
using Gallean.Engine.Tests;
using Gallean.Tests.Common;

namespace Gallean.Client.Tests;

// Gallean Upgrade (docs/finances-overview.md): the finances list (rows, sorting, Show all visible mines, F key).
public sealed class FinancesTabViewModelTests
{
    private static readonly WorldPlayerId Viewer = new(1);
    private static readonly WorldPlayerId Rival = new(2);

    private sealed record Setup(GameSession Session, GameModel Model, GameViewModel Game, WorldScreenViewModel World);

    [SetUp]
    public void ResetStatics()
    {
        FinancesTabViewModel.LastSortOrder = FinancesTabViewModel.DefaultSortOrder;
        FinancesTabViewModel.LastShowAllVisible = false;
    }

    private static WorldResourceNode Node(string id, int x, int y, WorldResourceType type, int level, WorldResourceNodeUpgrade? upgrade = null)
    {
        return new WorldResourceNode(new WorldResourceNodeId(id), new WorldPosition(x, y), type, AiPriority: 1) { Level = level, Upgrade = upgrade };
    }

    // Own mines (Undead land): "max" gold level 5 (250), "idle" gold level 3 (150), "upgrading" gold level 2 (0),
    // "paused" life mana level 1 with the rival's captured upgrade (50). Rival mine "rival" gold level 4 (200) on Heretic
    // land, "unowned" rune mana level 2 (100) on neutral land.
    private static Setup Build(int mapSize = 256)
    {
        WorldMap map = TestHelpers.SimpleMap(mapSize, mapSize, 'U')
            .UpdateCellAt(new WorldPosition(20, 20), cell => cell with { Terrain = WorldMapTerrain.Heretic })
            .UpdateCellAt(new WorldPosition(30, 30), cell => cell with { Terrain = WorldMapTerrain.Neutral });
        WorldPlayer viewer = TestHelpers.SimplePlayer(Viewer, WorldRace.Undead, map);
        WorldPlayer rival = TestHelpers.SimplePlayer(Rival, WorldRace.Heretic, map);

        (GameSession session, _) = new TestWorldEngineBuilder()
            .WithMap(map)
            .WithDefinition(TestHelpers.SimpleLord(viewer.LordId, viewer.Race, LordCategory.Warrior))
            .WithDefinition(TestHelpers.SimpleLord(rival.LordId, rival.Race, LordCategory.Warrior))
            .WithPlayer(viewer)
            .WithPlayer(rival)
            .WithResourceNode(Node("max", 10, 10, WorldResourceType.Gold, 5))
            .WithResourceNode(Node("idle", 12, 10, WorldResourceType.Gold, 3))
            .WithResourceNode(Node("upgrading", 14, 10, WorldResourceType.Gold, 2, new WorldResourceNodeUpgrade(Viewer, 3, 1, 3, Paused: false)))
            .WithResourceNode(Node("paused", 16, 10, WorldResourceType.LifeMana, 1, new WorldResourceNodeUpgrade(Rival, 2, 1, 2, Paused: false)))
            .WithResourceNode(Node("rival", 20, 20, WorldResourceType.Gold, 4))
            .WithResourceNode(Node("unowned", 30, 30, WorldResourceType.RuneMana, 2))
            .WithSubrace(TestHelpers.NeutralSubrace)
            .BuildSession();

        GameModel gameModel = new(session, TestGameTextProvider.Instance, NullLog.Instance, SynchronousTaskScheduler.Instance);
        GameViewModel gameViewModel = new TestGameViewModelBuilder().Build();
        WorldScreenViewModel world = new(gameModel, gameViewModel, new RandomProvider(0));
        gameViewModel.ShowScreen(world);
        world.CompleteGameStart();

        return new Setup(session, gameModel, gameViewModel, world);
    }

    private static FinancesTabViewModel Open(Setup setup)
    {
        Assert.That(setup.World.OpenFinancesCommand.CanExecute(null), Is.True);

        setup.World.OpenFinancesCommand.Execute(null);

        ManagementScreenViewModel screen = Assert.IsOfType<ManagementScreenViewModel>(setup.Game.TopScreen);

        return Assert.IsOfType<FinancesTabViewModel>(screen.SelectedTab);
    }

    private static string[] Ids(FinancesTabViewModel finances)
    {
        return [.. finances.Rows.Select(row => row.Id.Value)];
    }

    [Test]
    public void RowsTest()
    {
        FinancesTabViewModel finances = Open(Build());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(finances.TabHeader, Is.EqualTo("Finances"));
            Assert.That(finances.HasLevels, Is.True);
            Assert.That(Ids(finances), Is.EqualTo(["max", "idle", "upgrading", "paused"]), "Default: gold first, then income high first.");
            Assert.That(finances.Rows.Select(row => row.Name), Is.EqualTo(["Gold mine", "Gold mine", "Gold mine", "Life mana crystal"]));
            Assert.That(finances.Rows.Select(row => row.LevelText), Is.EqualTo(["5 / 5", "3 / 5", "2 / 5", "1 / 5"]));
            Assert.That(finances.Rows.Select(row => row.StatusText), Is.EqualTo(["Max level", "Idle", "Upgrading to 3: 1 / 3 turns", "Paused (captured), resume 250 gold"]));
            Assert.That(finances.Rows.Select(row => row.IsStatusWarning), Is.EqualTo([false, false, false, true]));
            Assert.That(finances.Rows.Select(row => row.IncomeText), Is.EqualTo(["+250", "+150", "+0", "+50"]));
            Assert.That(finances.Rows.Select(row => row.OwnerText), Is.All.EqualTo("You"));
            Assert.That(finances.CountText, Is.EqualTo("4 mines"));
            Assert.That(finances.Totals.Resources, Is.EqualTo(new WorldResourceSet(400, 0, 0, 50, 0, 0)));
        }
    }

    [Test]
    public void TotalsMatchIncomeScreenTest()
    {
        Setup setup = Build();
        FinancesTabViewModel finances = Open(setup);
        WorldGetPlayerInfoCommand.Result income = setup.Model.World.DryRunCommand(new WorldGetPlayerInfoCommand(Viewer)).Data;

        Assert.That(finances.Totals.Resources, Is.EqualTo(income.ResourceNodesIncome));
    }

    [TestCase((int)FinanceSortColumn.Resource, new[] { "max", "idle", "upgrading", "paused" }, new[] { "paused", "max", "idle", "upgrading" })]
    [TestCase((int)FinanceSortColumn.Level, new[] { "max", "idle", "upgrading", "paused" }, new[] { "paused", "upgrading", "idle", "max" })]
    [TestCase((int)FinanceSortColumn.Status, new[] { "upgrading", "paused", "idle", "max" }, new[] { "max", "idle", "paused", "upgrading" })]
    [TestCase((int)FinanceSortColumn.Income, new[] { "max", "idle", "paused", "upgrading" }, new[] { "upgrading", "paused", "idle", "max" })]
    public void SortTest(int columnValue, string[] first, string[] second)
    {
        FinanceSortColumn column = (FinanceSortColumn)columnValue;
        FinancesTabViewModel finances = Open(Build());

        if (column != FinanceSortColumn.Resource)
        {
            finances.SortByCommand.Execute(column);
        }
        else
        {
            // Resource is the default: one click on it reverses, a second restores.
            finances.SortByCommand.Execute(column);
            finances.SortByCommand.Execute(column);
        }

        Assert.That(Ids(finances), Is.EqualTo(first));
        Assert.That(finances.SortOrder, Is.EqualTo(new FinanceSortOrder(column, Reversed: false)));

        finances.SortByCommand.Execute(column);

        Assert.That(Ids(finances), Is.EqualTo(second), "A second click reverses the order.");
        Assert.That(FinancesTabViewModel.LastSortOrder, Is.EqualTo(new FinanceSortOrder(column, Reversed: true)));
    }

    [Test]
    public void OwnerSortTest()
    {
        FinancesTabViewModel finances = Open(Build());
        finances.ShowAllVisible = true;

        finances.SortByCommand.Execute(FinanceSortColumn.Owner);
        Assert.That(Ids(finances), Is.EqualTo(["max", "idle", "upgrading", "paused", "rival", "unowned"]));

        finances.SortByCommand.Execute(FinanceSortColumn.Owner);
        Assert.That(Ids(finances), Is.EqualTo(["unowned", "rival", "max", "idle", "upgrading", "paused"]));
    }

    [Test]
    public void SortOrderIsRememberedTest()
    {
        Setup setup = Build();
        FinancesTabViewModel finances = Open(setup);

        finances.SortByCommand.Execute(FinanceSortColumn.Income);
        finances.SortByCommand.Execute(FinanceSortColumn.Income);
        Assert.That(finances.IncomeArrow, Is.EqualTo("↑"));
        Assert.That(finances.ResourceArrow, Is.Empty);
        setup.Game.CloseScreen(setup.Game.TopScreen!);

        FinancesTabViewModel reopened = Open(setup);

        Assert.That(reopened.SortOrder, Is.EqualTo(new FinanceSortOrder(FinanceSortColumn.Income, Reversed: true)));
        Assert.That(Ids(reopened), Is.EqualTo(["upgrading", "paused", "idle", "max"]));
    }

    [Test]
    public void ShowAllVisibleTest()
    {
        Setup setup = Build();
        FinancesTabViewModel finances = Open(setup);

        Assert.That(finances.ShowAllVisible, Is.False, "Off at start.");

        finances.ShowAllVisible = true;

        FinanceRowViewModel rival = finances.Rows.Single(row => row.Id.Value == "rival");
        FinanceRowViewModel unowned = finances.Rows.Single(row => row.Id.Value == "unowned");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Ids(finances), Is.EqualTo(["max", "rival", "idle", "upgrading", "unowned", "paused"]), "Rune mana sorts before life mana (resource type order).");
            Assert.That((rival.OwnerText, rival.LevelText, rival.IncomeText, rival.StatusText), Is.EqualTo(("Player2", "4 / 5", "+200", string.Empty)));
            Assert.That((unowned.OwnerText, unowned.LevelText, unowned.IncomeText), Is.EqualTo(("Unowned", "2 / 5", "+100")));
            Assert.That(finances.CountText, Is.EqualTo("4 mines"), "Counts own mines only.");
            Assert.That(finances.Totals.Resources, Is.EqualTo(new WorldResourceSet(400, 0, 0, 50, 0, 0)), "Totals count own mines only.");
        }

        setup.Game.CloseScreen(setup.Game.TopScreen!);

        FinancesTabViewModel reopened = Open(setup);

        Assert.That(reopened.ShowAllVisible, Is.True, "Remembered while the game runs.");
        Assert.That(reopened.Rows, Has.Count.EqualTo(6));
    }

    [Test]
    public void ClassicMapTest()
    {
        FinancesTabViewModel finances = Open(Build(mapSize: 192));

        Assert.That(finances.HasLevels, Is.False);
        Assert.That(finances.Rows.Select(row => row.IncomeText), Is.All.EqualTo("+50"));
        Assert.That(finances.Totals.Resources, Is.EqualTo(new WorldResourceSet(150, 0, 0, 50, 0, 0)));
    }

    [Test]
    public void HotkeyTest()
    {
        Setup setup = Build();

        CommunityToolkit.Mvvm.Input.IRelayCommand[] commands = WorldVisual.GetHotkeyCommands(setup.World, Key.F, KeyModifiers.None);

        Assert.That(commands, Is.EqualTo(new object[] { setup.World.OpenFinancesCommand }));
        Assert.That(setup.World.OpenFinancesCommand.CanExecute(null), Is.True);
        Assert.That(WorldVisual.GetHotkeyCommands(setup.World, Key.E, KeyModifiers.None), Is.Empty, "No E binding.");

        commands[0].Execute(null);

        ManagementScreenViewModel screen = Assert.IsOfType<ManagementScreenViewModel>(setup.Game.TopScreen);
        Assert.That(screen.SelectedTab, Is.InstanceOf<FinancesTabViewModel>());
    }

    [Test]
    public void ClosedDuringOtherTurnTest()
    {
        Setup setup = Build();

        setup.Session.World.DispatchCommand(new WorldEndTurnCommand());
        setup.World.CompleteAnimation();

        Assert.That(setup.World.OpenFinancesCommand.CanExecute(null), Is.False);
    }
}
