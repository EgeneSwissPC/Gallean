using Avalonia.Input;
using Gallean.Common;
using Gallean.Engine;
using Gallean.Engine.Tests;
using Gallean.Tests.Common;

namespace Gallean.Client.Tests;

// Gallean Upgrade (docs/armies-overview.md, phase 2): the Garrisons tab of the Armies screen (rows incl. an empty
// garrison, unit portraits, sorting, row click opens the city, Q / E tab switching, K opens the Armies tab).
public sealed class GarrisonsTabViewModelTests
{
    private static readonly WorldPlayerId Viewer = new(1);
    private static readonly WorldPlayerId Rival = new(2);

    private static readonly WorldCityDefinition Level1 = TestHelpers.SimpleCityDefinition(new WorldCityDefinitionId(WorldRace.Human, 1), new WorldResourceSet(150, 0, 0, 0, 0, 0));
    private static readonly WorldCityDefinition Level2 = TestHelpers.SimpleCityDefinition(new WorldCityDefinitionId(WorldRace.Human, 2), new WorldResourceSet(250, 0, 0, 0, 0, 0));
    private static readonly WorldCityDefinition Level3 = TestHelpers.SimpleCityDefinition(new WorldCityDefinitionId(WorldRace.Human, 3), new WorldResourceSet(500, 0, 0, 0, 0, 0));
    private static readonly WorldCityDefinition Level4 = TestHelpers.SimpleCityDefinition(new WorldCityDefinitionId(WorldRace.Human, 4), new WorldResourceSet(750, 0, 0, 0, 0, 0));
    private static readonly WorldCityDefinition Level5 = TestHelpers.SimpleCityDefinition(new WorldCityDefinitionId(WorldRace.Human, 5), WorldResourceSet.Empty);

    private sealed record Setup(GameSession Session, IEngineContext Context, GameViewModel Game, WorldScreenViewModel World);

    [SetUp]
    public void ResetStatics()
    {
        GarrisonsTabViewModel.LastSortOrder = GarrisonsTabViewModel.DefaultSortOrder;
        ArmiesTabViewModel.LastSortOrder = ArmiesTabViewModel.DefaultSortOrder;
        ArmiesTabViewModel.LastShowUnits = ArmiesTabViewModel.DefaultShowUnits;
    }

    private static WorldUnit Unit(string id, UnitDefinition definition, int hitpoints, int level = 1)
    {
        return new WorldUnit(new WorldUnitId(id), definition.Id, hitpoints, 0, level, [], null, false);
    }

    private static UnitGrid<WorldUnit> Garrison(params (WorldUnit Unit, GridPosition Position)[] units)
    {
        UnitGrid<WorldUnit>.Builder builder = new();

        foreach ((WorldUnit unit, GridPosition position) in units)
        {
            builder.Place(unit, position, unit.DefinitionId.Value == "giant");
        }

        return builder.Build();
    }

    // Capital "Castle" (2 healthy units, one level 3) and four cities (numbers chosen so every column sorts differently,
    // with ties on units alive and on slots used so the second key decides):
    // Alpha  level 1  no garrison                         0 / 0 alive  0 wounded  slots 0 / 1
    // Bree   level 2  2 wounded soldiers                   2 / 2        2          2 / 2
    // Delta  level 4  1 soldier + 1 dead soldier           1 / 2        0          2 / 4
    // Erech  level 5  1 giant (a large unit: 2 slots)      1 / 1        0          2 / 5
    // Zeta   level 3  wounded + dead + healthy soldier     2 / 3        1          3 / 3
    // Plus a rival city that isn't listed.
    private static Setup Build()
    {
        WorldMap map = TestHelpers.SimpleMap(40, 40);
        WorldPlayer viewer = TestHelpers.SimplePlayer(Viewer, WorldRace.Human, map);
        WorldPlayer rival = TestHelpers.SimplePlayer(Rival, WorldRace.Undead, map);

        UnitDefinition leader = TestHelpers.SimpleLeaderDefinition(TestHelpers.SimpleUnitDefinition("leader", maxHitpoints: 100, initiative: 50, damage: 10), 20, 3);
        UnitDefinition soldier = TestHelpers.SimpleUnitDefinition("soldier", maxHitpoints: 50, initiative: 40, damage: 10) with { NameTextId = new GlobalTextId("Soldier") };
        UnitDefinition knight = TestHelpers.SimpleUnitDefinition("knight", maxHitpoints: 80, initiative: 40, damage: 20) with { NameTextId = new GlobalTextId("Knight") };
        UnitDefinition giant = TestHelpers.SimpleUnitDefinition("giant", maxHitpoints: 200, initiative: 30, damage: 40) with { NameTextId = new GlobalTextId("Giant"), IsLarge = true };
        UnitDefinition[] definitions = [leader, soldier, knight, giant];

        WorldCapital castle = TestHelpers.SimpleCapital(new WorldFortificationId("castle"), Viewer, new WorldPosition(6, 6), Garrison(
            (Unit("castle-knight", knight, 80, level: 3), GridPosition.FrontCenter),
            (Unit("castle-soldier", soldier, 50), GridPosition.FrontTop))) with
        {
            NameTextId = new ScenarioTextId("Castle")
        };
        WorldCity alpha = TestHelpers.SimpleCity(new WorldFortificationId("alpha"), Level1, Viewer, new WorldPosition(14, 6), UnitGrid<WorldUnit>.Empty) with
        {
            NameTextId = new ScenarioTextId("Alpha")
        };
        WorldCity bree = TestHelpers.SimpleCity(new WorldFortificationId("bree"), Level2, Viewer, new WorldPosition(22, 6), Garrison(
            (Unit("bree-1", soldier, 20), GridPosition.FrontTop),
            (Unit("bree-2", soldier, 40), GridPosition.FrontBottom))) with
        {
            NameTextId = new ScenarioTextId("Bree")
        };
        WorldCity delta = TestHelpers.SimpleCity(new WorldFortificationId("delta"), Level4, Viewer, new WorldPosition(6, 16), Garrison(
            (Unit("delta-soldier", soldier, 50, level: 2), GridPosition.FrontCenter),
            (Unit("delta-dead", soldier, 0), GridPosition.BackCenter))) with
        {
            NameTextId = new ScenarioTextId("Delta")
        };
        WorldCity erech = TestHelpers.SimpleCity(new WorldFortificationId("erech"), Level5, Viewer, new WorldPosition(22, 16), Garrison(
            (Unit("erech-giant", giant, 200), GridPosition.FrontCenter))) with
        {
            NameTextId = new ScenarioTextId("Erech")
        };
        WorldCity zeta = TestHelpers.SimpleCity(new WorldFortificationId("zeta"), Level3, Viewer, new WorldPosition(14, 16), Garrison(
            (Unit("zeta-wounded", soldier, 30), GridPosition.FrontTop),
            (Unit("zeta-dead", soldier, 0), GridPosition.FrontCenter),
            (Unit("zeta-healthy", soldier, 50), GridPosition.FrontBottom))) with
        {
            NameTextId = new ScenarioTextId("Zeta")
        };
        WorldCity foreign = TestHelpers.SimpleCity(new WorldFortificationId("foreign"), Level1, Rival, new WorldPosition(34, 34), UnitGrid<WorldUnit>.Empty) with
        {
            NameTextId = new ScenarioTextId("Foreign")
        };

        TestWorldEngineBuilder engine = new TestWorldEngineBuilder()
            .WithMap(map)
            .WithDefinition(TestHelpers.SimpleLord(viewer.LordId, viewer.Race, LordCategory.Warrior))
            .WithDefinition(TestHelpers.SimpleLord(rival.LordId, rival.Race, LordCategory.Warrior))
            .WithPlayer(viewer)
            .WithPlayer(rival)
            .WithDefinition(Level1)
            .WithDefinition(Level2)
            .WithDefinition(Level3)
            .WithDefinition(Level4)
            .WithDefinition(Level5)
            .WithCapital(castle)
            .WithCity(alpha)
            .WithCity(bree)
            .WithCity(delta)
            .WithCity(erech)
            .WithCity(zeta)
            .WithCity(foreign)
            .WithSubrace(TestHelpers.NeutralSubrace);

        foreach (UnitDefinition definition in definitions)
        {
            engine = engine
                .WithDefinition(definition)
                .WithUnitDynamicUpgrade(new UnitDynamicUpgradeDefinition(definition.Id, UpgradeChangeLevel: 10, UnitDynamicUpgrade.Empty, UnitDynamicUpgrade.Empty));
        }

        (GameSession session, IEngineContext context) = engine.BuildSession();

        // No WorldStartGameCommand: its turn start would let the cities heal the wounded units.
        GameModel gameModel = new(session, TestGameTextProvider.Instance, NullLog.Instance, SynchronousTaskScheduler.Instance);
        GameViewModel gameViewModel = new TestGameViewModelBuilder().Build();
        WorldScreenViewModel world = new(gameModel, gameViewModel, new RandomProvider(0));
        gameViewModel.ShowScreen(world);
        world.CompleteGameStart();

        return new Setup(session, context, gameViewModel, world);
    }

    private static (ManagementScreenViewModel Screen, GarrisonsTabViewModel Garrisons) Open(Setup setup)
    {
        Assert.That(setup.World.OpenArmiesCommand.CanExecute(null), Is.True);

        setup.World.OpenArmiesCommand.Execute(null);

        ManagementScreenViewModel screen = Assert.IsOfType<ManagementScreenViewModel>(setup.Game.TopScreen);
        Assert.That(screen.SelectedTab, Is.InstanceOf<ArmiesTabViewModel>(), "K opens the Armies tab.");

        screen.SelectNextTabCommand.Execute(null);

        return (screen, Assert.IsOfType<GarrisonsTabViewModel>(screen.SelectedTab));
    }

    private static string[] Names(GarrisonsTabViewModel garrisons)
    {
        return [.. garrisons.Rows.Select(row => row.Name)];
    }

    private static GarrisonRowViewModel Row(GarrisonsTabViewModel garrisons, string name)
    {
        return garrisons.Rows.Single(row => row.Name == name);
    }

    [Test]
    public void RowsTest()
    {
        Setup setup = Build();
        (_, GarrisonsTabViewModel garrisons) = Open(setup);
        int capitalSlots = setup.Context.Globals.CapitalCityLevel;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(garrisons.TabHeader, Is.EqualTo("Garrisons"));
            Assert.That(garrisons.CountText, Is.EqualTo("6 garrisons"), "The rival's city isn't listed.");
            Assert.That(Names(garrisons), Is.EqualTo(["Castle", "Alpha", "Bree", "Delta", "Erech", "Zeta"]), "Capital first, then by name.");
            Assert.That(garrisons.Rows.Select(row => row.LevelText), Is.EqualTo(["Capital", "1", "2", "4", "5", "3"]));
            Assert.That(garrisons.Rows.Select(row => row.UnitsText), Is.EqualTo(["2 / 2", "0 / 0", "2 / 2", "1 / 2", "1 / 1", "2 / 3"]));
            Assert.That(garrisons.Rows.Select(row => row.HasDeadUnits), Is.EqualTo([false, false, false, true, false, true]));
            Assert.That(garrisons.Rows.Select(row => row.WoundedText), Is.EqualTo(["0", "0", "2", "0", "0", "1"]));
            Assert.That(garrisons.Rows.Select(row => row.HasWounded), Is.EqualTo([false, false, true, false, false, true]));
            Assert.That(garrisons.Rows.Select(row => row.SlotsText), Is.EqualTo([$"2 / {capitalSlots}", "0 / 1", "2 / 2", "2 / 4", "2 / 5", "3 / 3"]));
            Assert.That(garrisons.Rows.Select(row => row.IsEmpty), Is.EqualTo([false, true, false, false, false, false]), "An empty garrison is listed (\"No garrison\").");
            Assert.That(Row(garrisons, "Alpha").Units, Is.Empty);
        }
    }

    [Test]
    public void UnitPortraitsTest()
    {
        Setup setup = Build();
        (_, GarrisonsTabViewModel garrisons) = Open(setup);

        GarrisonRowViewModel castle = Row(garrisons, "Castle");
        GarrisonRowViewModel zeta = Row(garrisons, "Zeta");
        ArmyUnitViewModel knight = castle.Units.Single(unit => unit.UnitId.Value == "castle-knight");
        ArmyUnitViewModel wounded = zeta.Units.Single(unit => unit.UnitId.Value == "zeta-wounded");
        ArmyUnitViewModel dead = zeta.Units.Single(unit => unit.UnitId.Value == "zeta-dead");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(zeta.Units.Select(unit => unit.UnitId.Value), Is.EquivalentTo(new[] { "zeta-wounded", "zeta-dead", "zeta-healthy" }), "Dead units stay in the line.");
            Assert.That((knight.LevelText, knight.FaceKey), Is.EqualTo(("3", new AssetSpriteKey.UnitFace(new UnitDefinitionId("knight")) { ModId = null })));
            Assert.That((wounded.Hitpoints, wounded.MaxHitpoints, wounded.IsWounded, wounded.IsAlive), Is.EqualTo((30, 50, true, true)));
            Assert.That((dead.IsAlive, dead.IsWounded), Is.EqualTo((false, false)), "Dead is greyed, not wounded.");
            Assert.That(wounded.ToolTip, Is.EqualTo("Soldier, level 1: 30 / 50 hit points"));
        }
    }

    [TestCase((int)GarrisonSortColumn.City, new[] { "Alpha", "Bree", "Delta", "Erech", "Zeta" }, new[] { "Zeta", "Erech", "Delta", "Bree", "Alpha" })]
    [TestCase((int)GarrisonSortColumn.Level, new[] { "Erech", "Delta", "Zeta", "Bree", "Alpha" }, new[] { "Alpha", "Bree", "Zeta", "Delta", "Erech" })]
    [TestCase((int)GarrisonSortColumn.Units, new[] { "Zeta", "Bree", "Delta", "Erech", "Alpha" }, new[] { "Alpha", "Erech", "Delta", "Bree", "Zeta" })]
    [TestCase((int)GarrisonSortColumn.Wounded, new[] { "Bree", "Zeta", "Alpha", "Delta", "Erech" }, new[] { "Alpha", "Delta", "Erech", "Zeta", "Bree" })]
    [TestCase((int)GarrisonSortColumn.Slots, new[] { "Zeta", "Erech", "Delta", "Bree", "Alpha" }, new[] { "Alpha", "Bree", "Delta", "Erech", "Zeta" })]
    public void SortTest(int columnValue, string[] first, string[] second)
    {
        GarrisonSortColumn column = (GarrisonSortColumn)columnValue;
        (_, GarrisonsTabViewModel garrisons) = Open(Build());

        garrisons.SortByCommand.Execute(column);

        if (column == GarrisonSortColumn.City)
        {
            // City is the default: one click on it reverses, a second restores.
            garrisons.SortByCommand.Execute(column);
        }

        Assert.That(Names(garrisons), Is.EqualTo(new[] { "Castle" }.Concat(first)), "The capital stays first.");
        Assert.That(garrisons.SortOrder, Is.EqualTo(new GarrisonSortOrder(column, Reversed: false)));

        garrisons.SortByCommand.Execute(column);

        Assert.That(Names(garrisons), Is.EqualTo(new[] { "Castle" }.Concat(second)), "A second click reverses the order; the capital stays first.");
        Assert.That(GarrisonsTabViewModel.LastSortOrder, Is.EqualTo(new GarrisonSortOrder(column, Reversed: true)));
    }

    [Test]
    public void SortOrderIsRememberedTest()
    {
        Setup setup = Build();
        (ManagementScreenViewModel screen, GarrisonsTabViewModel garrisons) = Open(setup);

        garrisons.SortByCommand.Execute(GarrisonSortColumn.Wounded);
        Assert.That(garrisons.WoundedArrow, Is.EqualTo("↓"));
        Assert.That(garrisons.CityArrow, Is.Empty);
        setup.Game.CloseScreen(screen);

        (_, GarrisonsTabViewModel reopened) = Open(setup);

        Assert.That(reopened.SortOrder, Is.EqualTo(new GarrisonSortOrder(GarrisonSortColumn.Wounded, Reversed: false)));
        Assert.That(Names(reopened), Is.EqualTo(["Castle", "Bree", "Zeta", "Alpha", "Delta", "Erech"]));
    }

    [Test]
    public void RowClickOpensCityTest()
    {
        Setup setup = Build();
        (ManagementScreenViewModel screen, GarrisonsTabViewModel garrisons) = Open(setup);
        GarrisonRowViewModel alpha = Row(garrisons, "Alpha");

        Assert.That(garrisons.EnterCityCommand.CanExecute(alpha), Is.True);

        garrisons.EnterCityCommand.Execute(alpha);

        ManagementScreenViewModel city = Assert.IsOfType<ManagementScreenViewModel>(setup.Game.TopScreen);
        CityTabViewModel cityTab = Assert.IsOfType<CityTabViewModel>(city.SelectedTab);
        Assert.That(cityTab.CityTitle, Is.EqualTo("Alpha"), "The empty garrison's city opens too.");

        // Esc (the screen's close) goes back to the list, still on the Garrisons tab.
        city.CloseCommand.Execute(null);

        Assert.That(setup.Game.TopScreen, Is.SameAs(screen));
        Assert.That(screen.SelectedTab, Is.SameAs(garrisons));
    }

    [Test]
    public void TabSwitchingTest()
    {
        Setup setup = Build();

        CommunityToolkit.Mvvm.Input.IRelayCommand[] commands = WorldVisual.GetHotkeyCommands(setup.World, Key.K, KeyModifiers.None);
        Assert.That(commands, Is.EqualTo(new object[] { setup.World.OpenArmiesCommand }));
        commands[0].Execute(null);

        ManagementScreenViewModel screen = Assert.IsOfType<ManagementScreenViewModel>(setup.Game.TopScreen);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(screen.Tabs.Select(tab => tab.TabHeader), Is.EqualTo(["Armies on the map", "Garrisons"]));
            Assert.That(screen.SelectedTab, Is.InstanceOf<ArmiesTabViewModel>(), "K opens the Armies tab.");
            Assert.That(screen.SelectNextTabCommand.CanExecute(null), Is.True, "E switches with two tabs.");
            Assert.That(screen.SelectPreviousTabCommand.CanExecute(null), Is.True, "Q switches with two tabs.");
        }

        screen.SelectNextTabCommand.Execute(null);
        Assert.That(screen.SelectedTab, Is.InstanceOf<GarrisonsTabViewModel>(), "E: Armies -> Garrisons.");

        screen.SelectNextTabCommand.Execute(null);
        Assert.That(screen.SelectedTab, Is.InstanceOf<ArmiesTabViewModel>(), "E wraps around.");

        screen.SelectPreviousTabCommand.Execute(null);
        Assert.That(screen.SelectedTab, Is.InstanceOf<GarrisonsTabViewModel>(), "Q: Armies -> Garrisons (wraps).");

        screen.SelectTabCommand.Execute(screen.Tabs[0]);
        Assert.That(screen.SelectedTab, Is.InstanceOf<ArmiesTabViewModel>(), "A click on the tab.");

        // Show units belongs to the Armies tab; the garrison portraits don't depend on it.
        ((ArmiesTabViewModel)screen.Tabs[0]).ShowUnits = false;
        Assert.That(((GarrisonsTabViewModel)screen.Tabs[1]).Rows.Single(row => row.Name == "Zeta").Units, Has.Count.EqualTo(3));

        // Closed and reopened with K: the Armies tab again.
        screen.SelectNextTabCommand.Execute(null);
        setup.Game.CloseScreen(screen);
        setup.World.OpenArmiesCommand.Execute(null);
        Assert.That(Assert.IsOfType<ManagementScreenViewModel>(setup.Game.TopScreen).SelectedTab, Is.InstanceOf<ArmiesTabViewModel>());
    }
}
