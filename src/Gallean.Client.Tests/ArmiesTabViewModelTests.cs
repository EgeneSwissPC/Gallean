using Avalonia.Input;
using Gallean.Common;
using Gallean.Configuration;
using Gallean.Engine;
using Gallean.Engine.Tests;
using Gallean.Tests.Common;

namespace Gallean.Client.Tests;

// Gallean Upgrade (docs/armies-overview.md): the Armies list (rows, unit line, sorting, Show units, K key, row click).
public sealed class ArmiesTabViewModelTests
{
    private static readonly WorldPlayerId Viewer = new(1);
    private static readonly WorldPlayerId Rival = new(2);

    private static readonly ItemDefinition Potion = Item("potion", ItemCategory.PotionHeal, new WorldResourceSet(100, 0, 0, 0, 0, 0));
    private static readonly ItemDefinition Talisman = Item("talisman", ItemCategory.Valuable, new WorldResourceSet(30, 0, 0, 20, 0, 0));
    private static readonly ItemDefinition Artifact = Item("artifact", ItemCategory.Jewel, new WorldResourceSet(250, 0, 50, 0, 0, 0));

    private sealed record Setup(GameSession Session, GameModel Model, GameViewModel Game, WorldScreenViewModel World);

    [SetUp]
    public void ResetStatics()
    {
        ArmiesTabViewModel.LastSortOrder = ArmiesTabViewModel.DefaultSortOrder;
        ArmiesTabViewModel.LastShowUnits = ArmiesTabViewModel.DefaultShowUnits;
    }

    private static UnitDefinition Leader(string id, string name, UnitLeaderCategory category, int movementPoints, int leadership)
    {
        return TestHelpers.SimpleLeaderDefinition(
            TestHelpers.SimpleUnitDefinition(id, maxHitpoints: 100, initiative: 50, damage: 10),
            movementPoints,
            leadership) with
        {
            NameTextId = new GlobalTextId(name),
            LeaderCategory = category
        };
    }

    private static ItemDefinition Item(string id, ItemCategory category, WorldResourceSet value)
    {
        return new ItemDefinition(
            new ItemDefinitionId(id),
            new GlobalTextId("name"),
            new GlobalTextId("desc"),
            category,
            value,
            EquipmentModifierId: null,
            EquipmentAttackId: null,
            Effect: null,
            AnimationUnitId: null);
    }

    private static WorldUnit Unit(string id, UnitDefinition definition, int hitpoints, int level = 1, int experience = 0)
    {
        return new WorldUnit(new WorldUnitId(id), definition.Id, hitpoints, experience, level, [], null, false);
    }

    // Five armies of the viewer, one per leader type (numbers chosen so every column sorts differently; A and E tie on
    // movement points left so the maximum decides between them):
    // A  Fighter  "Cyril" lvl 3  MP 15/20  leader + wounded soldier + soldier   3/3 lead.  3/3 alive  potion 100       no order    XP 200/1000
    // B  Mage     "Ada"   lvl 5  MP 20/20  leader alone                         1/4        1/1        nothing          move order  XP 300/1000
    // C  Explorer "Bob"   lvl 2  MP 5/24   leader + 2 dead soldiers + soldier   4/4        2/4        talisman 30+20   exploring   XP 900/1000
    // D  Rod      "Dora"  lvl 1  MP 0/16   leader + soldier                     2/3        2/2        artifact 250+50  auto rod    XP 0/1000
    // E  Thief    "Eve"   lvl 4  MP 15/15  leader alone                         1/1        1/1        nothing          no order    XP 500/1000
    // Plus a rival army that isn't listed.
    private static Setup Build()
    {
        WorldMap map = TestHelpers.SimpleMap(24, 24);
        WorldPlayer viewer = TestHelpers.SimplePlayer(Viewer, WorldRace.Undead, map);
        WorldPlayer rival = TestHelpers.SimplePlayer(Rival, WorldRace.Heretic, map);

        UnitDefinition fighter = Leader("fighter", "Cyril", UnitLeaderCategory.Fighter, 20, 3);
        UnitDefinition mage = Leader("mage", "Ada", UnitLeaderCategory.Mage, 20, 4);
        UnitDefinition explorer = Leader("explorer", "Bob", UnitLeaderCategory.Explorer, 24, 4);
        UnitDefinition rod = Leader("rod", "Dora", UnitLeaderCategory.Rod, 16, 3);
        UnitDefinition thief = Leader("thief", "Eve", UnitLeaderCategory.Thief, 15, 1);
        UnitDefinition soldier = TestHelpers.SimpleUnitDefinition("soldier", maxHitpoints: 50, initiative: 40, damage: 10) with { NameTextId = new GlobalTextId("Soldier") };
        UnitDefinition[] definitions = [fighter, mage, explorer, rod, thief, soldier];
        IGameDefinitionProvider stackDefinitions = definitions.Aggregate(new TestGameDefinitionProviderBuilder(), (builder, definition) => builder.AddUnit(definition)).Build();

        WorldStack Army(string id, int x, int movementPoints, params (WorldUnit Unit, GridPosition Position)[] units)
        {
            return TestHelpers.SimpleStack(new WorldStackId(id), Viewer, new WorldPosition(x, 4), TestHelpers.StackUnitGrid(stackDefinitions, units), movementPoints);
        }

        WorldStack a = Army("A", 2, 15,
            (Unit("A-leader", fighter, 100, level: 3, experience: 200), GridPosition.BackCenter),
            (Unit("A-wounded", soldier, 30), GridPosition.FrontTop),
            (Unit("A-soldier", soldier, 50), GridPosition.FrontCenter)) with
        {
            Inventory = new WorldInventory([new WorldItem(new WorldItemId("potion"), Potion.Id, Charges: null)])
        };
        WorldStack b = Army("B", 6, 20, (Unit("B-leader", mage, 100, level: 5, experience: 300), GridPosition.BackCenter));
        WorldStack c = Army("C", 10, 5,
            (Unit("C-leader", explorer, 100, level: 2, experience: 900), GridPosition.BackCenter),
            (Unit("C-dead1", soldier, 0), GridPosition.FrontTop),
            (Unit("C-dead2", soldier, 0), GridPosition.FrontBottom),
            (Unit("C-soldier", soldier, 50), GridPosition.FrontCenter)) with
        {
            Inventory = new WorldInventory([new WorldItem(new WorldItemId("talisman"), Talisman.Id, Charges: 3)])
        };
        WorldStack d = Army("D", 14, 0,
            (Unit("D-leader", rod, 100), GridPosition.BackCenter),
            (Unit("D-soldier", soldier, 50), GridPosition.FrontCenter)) with
        {
            Equipment = LeaderEquipment.Empty.With(LeaderEquipmentSlot.Artifact1, new WorldItem(new WorldItemId("artifact"), Artifact.Id, Charges: null))
        };
        WorldStack e = Army("E", 18, 15, (Unit("E-leader", thief, 100, level: 4, experience: 500), GridPosition.BackCenter));
        WorldStack foreign = TestHelpers.SimpleStack(
            new WorldStackId("Foreign"),
            Rival,
            new WorldPosition(20, 20),
            TestHelpers.StackUnitGrid(stackDefinitions, [(Unit("F-leader", fighter, 100), GridPosition.BackCenter)]),
            movementPoints: 20);

        TestWorldEngineBuilder engine = new TestWorldEngineBuilder()
            .WithMap(map)
            .WithDefinition(TestHelpers.SimpleLord(viewer.LordId, viewer.Race, LordCategory.Warrior))
            .WithDefinition(TestHelpers.SimpleLord(rival.LordId, rival.Race, LordCategory.Warrior))
            .WithDefinition(Potion)
            .WithDefinition(Talisman)
            .WithDefinition(Artifact)
            .WithPlayer(viewer)
            .WithPlayer(rival)
            .WithStack(a)
            .WithStack(b)
            .WithStack(c)
            .WithStack(d)
            .WithStack(e)
            .WithStack(foreign)
            .WithSubrace(TestHelpers.NeutralSubrace);

        foreach (UnitDefinition definition in definitions)
        {
            engine = engine
                .WithDefinition(definition)
                .WithUnitDynamicUpgrade(new UnitDynamicUpgradeDefinition(definition.Id, UpgradeChangeLevel: 10, UnitDynamicUpgrade.Empty, UnitDynamicUpgrade.Empty));
        }

        (GameSession session, _) = engine.BuildSession();

        GameModel gameModel = new(session, TestGameTextProvider.Instance, NullLog.Instance, SynchronousTaskScheduler.Instance);
        GameViewModel gameViewModel = new TestGameViewModelBuilder().Build();
        WorldScreenViewModel world = new(gameModel, gameViewModel, new RandomProvider(0));
        gameViewModel.ShowScreen(world);
        world.CompleteGameStart();

        // B walks a move order, C explores, D plants rods (client-side states, as after loading a save).
        world.RestoreMoveOrders(
        [
            new GameSaveMoveOrder("B", 6, 20, AvoidBattles: false, AutoExplore: false, AutoRod: false),
            new GameSaveMoveOrder("C", null, null, AvoidBattles: false, AutoExplore: true, AutoRod: false),
            new GameSaveMoveOrder("D", null, null, AvoidBattles: false, AutoExplore: false, AutoRod: true)
        ]);

        return new Setup(session, gameModel, gameViewModel, world);
    }

    private static ArmiesTabViewModel Open(Setup setup)
    {
        Assert.That(setup.World.OpenArmiesCommand.CanExecute(null), Is.True);

        setup.World.OpenArmiesCommand.Execute(null);

        ManagementScreenViewModel screen = Assert.IsOfType<ManagementScreenViewModel>(setup.Game.TopScreen);

        return Assert.IsOfType<ArmiesTabViewModel>(screen.SelectedTab);
    }

    private static string[] Ids(ArmiesTabViewModel armies)
    {
        return [.. armies.Rows.Select(row => row.StackId.Value)];
    }

    private static ArmyRowViewModel Row(ArmiesTabViewModel armies, string id)
    {
        return armies.Rows.Single(row => row.StackId.Value == id);
    }

    // Gallean Upgrade: the Courier leader type (docs/courier-leader.md) has its own name in the list.
    [Test]
    public void CourierLeaderTypeTest()
    {
        Assert.That(ArmiesTabViewModel.FormatLeaderType(UnitLeaderCategory.Courier), Is.EqualTo("Courier"));
    }

    [Test]
    public void RowsTest()
    {
        ArmiesTabViewModel armies = Open(Build());

        ArmyRowViewModel a = Row(armies, "A");
        ArmyRowViewModel b = Row(armies, "B");
        ArmyRowViewModel c = Row(armies, "C");
        ArmyRowViewModel d = Row(armies, "D");
        ArmyRowViewModel e = Row(armies, "E");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(armies.TabHeader, Is.EqualTo("Armies on the map"));
            Assert.That(armies.CountText, Is.EqualTo("5 armies"), "The rival's army isn't listed.");
            Assert.That(Ids(armies), Is.EqualTo(["A", "C", "B", "D", "E"]), "Default: leader type order like the army bar.");
            Assert.That(armies.Rows.Select(row => row.LeaderName), Is.EqualTo(["Cyril", "Bob", "Ada", "Dora", "Eve"]));
            Assert.That(armies.Rows.Select(row => row.LevelText), Is.EqualTo(["3", "2", "5", "1", "4"]));
            Assert.That(armies.Rows.Select(row => row.LeaderTypeText), Is.EqualTo(["Fighter", "Explorer", "Mage", "Rod planter", "Thief"]));
            Assert.That(armies.Rows.Select(row => row.MovementText), Is.EqualTo(["15 / 20", "5 / 24", "20 / 20", "0 / 16", "15 / 15"]));
            Assert.That(armies.Rows.Select(row => row.LeadershipText), Is.EqualTo(["3 / 3", "4 / 4", "1 / 4", "2 / 3", "1 / 1"]));
            Assert.That(armies.Rows.Select(row => row.UnitsText), Is.EqualTo(["3 / 3", "2 / 4", "1 / 1", "2 / 2", "1 / 1"]));
            Assert.That(armies.Rows.Select(row => row.HasDeadUnits), Is.EqualTo([false, true, false, false, false]));
            Assert.That(a.ItemValue.Resources, Is.EqualTo(new WorldResourceSet(100, 0, 0, 0, 0, 0)));
            Assert.That(c.ItemValue.Resources, Is.EqualTo(new WorldResourceSet(30, 0, 0, 20, 0, 0)));
            Assert.That(d.ItemValue.Resources, Is.EqualTo(new WorldResourceSet(250, 0, 50, 0, 0, 0)), "Equipped items count too.");
            Assert.That(armies.Rows.Select(row => row.HasItems), Is.EqualTo([true, true, false, true, false]));
            Assert.That(armies.Rows.Select(row => row.Order.Kind), Is.EqualTo([ArmyOrderKind.None, ArmyOrderKind.Exploring, ArmyOrderKind.MoveOrder, ArmyOrderKind.AutoRod, ArmyOrderKind.None]));
            Assert.That(b.Order.Turns, Is.GreaterThanOrEqualTo(1));
            Assert.That(b.OrderText, Does.StartWith("Move order, "));
            Assert.That((a.OrderText, c.OrderText, d.OrderText), Is.EqualTo((string.Empty, "Exploring", "Auto rod")));
            Assert.That(armies.Rows.Select(row => row.HasOrder), Is.EqualTo([false, true, true, true, false]), "No order shows a dash.");
            Assert.That(armies.Rows.Select(row => row.ExperienceText), Is.EqualTo(["200 / 1000", "900 / 1000", "300 / 1000", "0 / 1000", "500 / 1000"]));
            Assert.That(e.ExperienceLeft, Is.EqualTo(500));
        }
    }

    [Test]
    public void UnitLineTest()
    {
        ArmiesTabViewModel armies = Open(Build());

        ArmyRowViewModel a = Row(armies, "A");
        ArmyRowViewModel c = Row(armies, "C");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(armies.ShowUnits, Is.True, "On at start.");
            Assert.That(a.Leader.UnitId.Value, Is.EqualTo("A-leader"), "The leader has the big portrait.");
            Assert.That(a.UnitLine.Select(unit => unit.UnitId.Value), Is.EquivalentTo(new[] { "A-wounded", "A-soldier" }), "The line shows the other units.");
            Assert.That(c.UnitLine, Has.Count.EqualTo(3), "Dead units stay in the line.");
            Assert.That(Row(armies, "B").UnitLine, Is.Empty, "A lone leader has an empty line.");

            ArmyUnitViewModel leader = a.Leader;
            ArmyUnitViewModel wounded = a.UnitLine.Single(unit => unit.UnitId.Value == "A-wounded");
            ArmyUnitViewModel dead = c.UnitLine.Single(unit => unit.UnitId.Value == "C-dead1");

            Assert.That((leader.LevelText, leader.IsWounded, leader.IsAlive), Is.EqualTo(("3", false, true)));
            Assert.That((wounded.Hitpoints, wounded.MaxHitpoints, wounded.IsWounded, wounded.IsAlive), Is.EqualTo((30, 50, true, true)));
            Assert.That((dead.IsAlive, dead.IsWounded), Is.EqualTo((false, false)), "Dead is greyed, not wounded.");
            Assert.That(wounded.FaceKey, Is.EqualTo(new AssetSpriteKey.UnitFace(new UnitDefinitionId("soldier")) { ModId = null }));
            Assert.That(wounded.ToolTip, Is.EqualTo("Soldier, level 1: 30 / 50 hit points"));
        }
    }

    [TestCase((int)ArmySortColumn.Leader, new[] { "B", "C", "A", "D", "E" }, new[] { "E", "D", "A", "C", "B" })]
    [TestCase((int)ArmySortColumn.Level, new[] { "B", "E", "A", "C", "D" }, new[] { "D", "C", "A", "E", "B" })]
    [TestCase((int)ArmySortColumn.LeaderType, new[] { "A", "C", "B", "D", "E" }, new[] { "E", "D", "B", "C", "A" })]
    [TestCase((int)ArmySortColumn.Movement, new[] { "B", "A", "E", "C", "D" }, new[] { "D", "C", "E", "A", "B" })]
    [TestCase((int)ArmySortColumn.Leadership, new[] { "C", "A", "D", "B", "E" }, new[] { "E", "B", "D", "A", "C" })]
    [TestCase((int)ArmySortColumn.Units, new[] { "A", "C", "D", "B", "E" }, new[] { "B", "E", "D", "C", "A" })]
    [TestCase((int)ArmySortColumn.Items, new[] { "D", "A", "C", "B", "E" }, new[] { "B", "E", "C", "A", "D" })]
    [TestCase((int)ArmySortColumn.Order, new[] { "B", "C", "D", "A", "E" }, new[] { "A", "E", "D", "C", "B" })]
    [TestCase((int)ArmySortColumn.Experience, new[] { "C", "E", "B", "A", "D" }, new[] { "D", "A", "B", "E", "C" })]
    public void SortTest(int columnValue, string[] first, string[] second)
    {
        ArmySortColumn column = (ArmySortColumn)columnValue;
        ArmiesTabViewModel armies = Open(Build());

        armies.SortByCommand.Execute(column);

        if (column == ArmySortColumn.LeaderType)
        {
            // Leader type is the default: one click on it reverses, a second restores.
            armies.SortByCommand.Execute(column);
        }

        Assert.That(Ids(armies), Is.EqualTo(first));
        Assert.That(armies.SortOrder, Is.EqualTo(new ArmySortOrder(column, Reversed: false)));

        armies.SortByCommand.Execute(column);

        Assert.That(Ids(armies), Is.EqualTo(second), "A second click reverses the order.");
        Assert.That(ArmiesTabViewModel.LastSortOrder, Is.EqualTo(new ArmySortOrder(column, Reversed: true)));
    }

    [Test]
    public void SortOrderIsRememberedTest()
    {
        Setup setup = Build();
        ArmiesTabViewModel armies = Open(setup);

        armies.SortByCommand.Execute(ArmySortColumn.Items);
        armies.SortByCommand.Execute(ArmySortColumn.Items);
        Assert.That(armies.ItemsArrow, Is.EqualTo("↑"));
        Assert.That(armies.LeaderTypeArrow, Is.Empty);
        setup.Game.CloseScreen(setup.Game.TopScreen!);

        ArmiesTabViewModel reopened = Open(setup);

        Assert.That(reopened.SortOrder, Is.EqualTo(new ArmySortOrder(ArmySortColumn.Items, Reversed: true)));
        Assert.That(Ids(reopened), Is.EqualTo(["B", "E", "C", "A", "D"]));
    }

    [Test]
    public void ShowUnitsIsRememberedTest()
    {
        Setup setup = Build();
        ArmiesTabViewModel armies = Open(setup);

        Assert.That(armies.ShowUnits, Is.True, "On at start.");

        armies.ShowUnits = false;
        setup.Game.CloseScreen(setup.Game.TopScreen!);

        ArmiesTabViewModel reopened = Open(setup);
        Assert.That(reopened.ShowUnits, Is.False, "Remembered while the game runs.");
        Assert.That(reopened.Rows, Has.Count.EqualTo(5), "Hiding the unit line keeps every row.");

        reopened.ShowUnits = true;
        setup.Game.CloseScreen(setup.Game.TopScreen!);
        Assert.That(Open(setup).ShowUnits, Is.True);
    }

    [Test]
    public void HotkeyTest()
    {
        Setup setup = Build();

        CommunityToolkit.Mvvm.Input.IRelayCommand[] commands = WorldVisual.GetHotkeyCommands(setup.World, Key.K, KeyModifiers.None);

        Assert.That(commands, Is.EqualTo(new object[] { setup.World.OpenArmiesCommand }));
        Assert.That(setup.World.OpenArmiesCommand.CanExecute(null), Is.True);

        commands[0].Execute(null);

        ManagementScreenViewModel screen = Assert.IsOfType<ManagementScreenViewModel>(setup.Game.TopScreen);
        Assert.That(screen.SelectedTab, Is.InstanceOf<ArmiesTabViewModel>());
        Assert.That(screen.Tabs, Has.Count.EqualTo(2), "Armies and Garrisons; K opens the Armies tab.");
        setup.Game.CloseScreen(screen);

        // U and J still open the quest log.
        Assert.That(WorldVisual.GetHotkeyCommands(setup.World, Key.U, KeyModifiers.None), Is.EqualTo(new object[] { setup.World.OpenQuestCommand }));
        Assert.That(WorldVisual.GetHotkeyCommands(setup.World, Key.J, KeyModifiers.None), Is.EqualTo(new object[] { setup.World.OpenQuestCommand }));
        WorldVisual.GetHotkeyCommands(setup.World, Key.U, KeyModifiers.None)[0].Execute(null);
        ManagementScreenViewModel quest = Assert.IsOfType<ManagementScreenViewModel>(setup.Game.TopScreen);
        Assert.That(quest.SelectedTab, Is.InstanceOf<QuestTabViewModel>());
    }

    [TestCase("A", 2)]
    [TestCase("D", 14)]
    public void RowClickSelectsArmyTest(string id, int x)
    {
        Setup setup = Build();
        ArmiesTabViewModel armies = Open(setup);
        List<WorldPosition> focused = [];
        setup.World.CameraFocusRequested += (position, _) => focused.Add(position);
        ArmyRowViewModel row = Row(armies, id);

        Assert.That(armies.SelectArmyCommand.CanExecute(row), Is.True);

        armies.SelectArmyCommand.Execute(row);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(setup.Game.TopScreen, Is.SameAs(setup.World), "The list closes.");
            Assert.That(setup.World.StackItems.Single(item => item.IsSelected).StackId, Is.EqualTo(new WorldStackId(id)), "The army is selected.");
            Assert.That(setup.World.CameraFocus, Is.EqualTo(new WorldPosition(x, 4)), "The camera centres on it.");
            Assert.That(focused, Is.EqualTo(new[] { new WorldPosition(x, 4) }));
        }
    }

    [Test]
    public void ClosedDuringAnotherPlayersTurnTest()
    {
        Setup setup = Build();

        setup.Session.World.DispatchCommand(new WorldEndTurnCommand());
        setup.World.CompleteAnimation();

        Assert.That(setup.Session.World.State.TurnInfo.CurrentPlayerId, Is.EqualTo(Rival));
        Assert.That(setup.World.OpenArmiesCommand.CanExecute(null), Is.False);
    }
}
