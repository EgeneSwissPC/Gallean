using Avalonia.Input;
using CommunityToolkit.Mvvm.Input;
using Gallean.Common;
using Gallean.Configuration;
using Gallean.Engine;
using Gallean.Engine.Tests;
using Gallean.Tests.Common;

namespace Gallean.Client.Tests;

// Gallean Upgrade (v0.21.0 merge, decision Q3): X / L / R run our command or upstream's army action, whichever applies
// to the selected army, and the Alt hints only show a letter on the button it activates. I stays Cities; Scrolls and
// staffs is Shift+I.
public sealed class WorldContextKeyTests
{
    private static readonly WorldStackId Planter = new("Planter");
    private static readonly WorldStackId Other = new("Other");
    private static readonly WorldPlayerId Me = new(1);

    private sealed record Setup(GameModel GameModel, GameViewModel GameViewModel, WorldScreenViewModel World);

    // Plain land 16 x 3, seen up to x = 9 (so there is land to explore). Planter (a rod planter) at (0,1) next to a plain army at (0,0), so both can exchange.
    private static Setup CreateWorld(int gold = 150, int otherPendingUpgrades = 0, int otherX = 0)
    {
        const int width = 16;
        UnitDefinition leader = TestHelpers.SimpleLeaderDefinition(
            TestHelpers.SimpleUnitDefinition("Leader", maxHitpoints: 100, initiative: 50, damage: 10),
            movementPoints: 20, leadership: 6);
        UnitDefinition planter = leader with
        {
            Id = new UnitDefinitionId("Planter"),
            LeaderCategory = UnitLeaderCategory.Rod,
            LeaderAbilities = LeaderAbility.Rod
        };
        WorldMap map = TestHelpers.SimpleMap(width, 3);
        ImmutableBitmap.Builder fog = ImmutableBitmap.Create(width, 3).ToBuilder();

        for (int y = 0; y < 3; y++)
        {
            for (int x = 0; x < 10; x++)
            {
                fog.Set(x, y);
            }
        }

        WorldPlayer player = TestHelpers.SimplePlayer(Me, WorldRace.Undead, map) with
        {
            FogOfWar = fog.ToImmutable(),
            Resources = new WorldResourceSet(gold, 0, 0, 0, 0, 0)
        };
        WorldPlayer enemyPlayer = TestHelpers.SimplePlayer(new WorldPlayerId(2), WorldRace.Heretic, map) with { IsAi = true };
        IGameDefinitionProvider stackDefinitions = new TestGameDefinitionProviderBuilder().AddUnit(leader).AddUnit(planter).Build();
        WorldSubrace ownSubrace = new(new WorldSubraceId("own"), player.Id, WorldSubraceType.Undead, new WorldObjectVariant(1));

        WorldStack MakeStack(WorldStackId id, WorldPosition position, UnitDefinition definition, string unitId) => TestHelpers.SimpleStack(
            id,
            player.Id,
            position,
            TestHelpers.StackUnitGrid(stackDefinitions, [(new WorldUnit(new WorldUnitId(unitId), definition.Id, 100, 0, 1, [], null, false), GridPosition.FrontBottom)]),
            movementPoints: 20) with { SubraceId = ownSubrace.Id };

        (GameSession session, _) = new TestWorldEngineBuilder()
            .WithMap(map)
            .WithDefinition(leader)
            .WithDefinition(planter)
            .WithDefinition(TestHelpers.SimpleLord(player.LordId, player.Race, LordCategory.Warrior))
            .WithPlayer(player)
            .WithDefinition(TestHelpers.SimpleLord(enemyPlayer.LordId, enemyPlayer.Race, LordCategory.Warrior))
            .WithPlayer(enemyPlayer)
            .WithStack(MakeStack(Planter, new WorldPosition(0, 1), planter, "planter"))
            .WithStack(MakeStack(Other, new WorldPosition(otherX, 0), leader, "other") with { PendingLeaderUpgrades = otherPendingUpgrades })
            .WithSubrace(TestHelpers.NeutralSubrace)
            .WithSubrace(ownSubrace)
            .BuildSession();

        GameModel gameModel = new(session, TestGameTextProvider.Instance, NullLog.Instance, SynchronousTaskScheduler.Instance);
        GameViewModel gameViewModel = new TestGameViewModelBuilder().Build();
        WorldScreenViewModel world = new(gameModel, gameViewModel, new RandomProvider(0));
        gameViewModel.ShowScreen(world);
        world.CompleteGameStart();

        for (int i = 0; i < 10; i++)
        {
            world.CompleteAnimation();
        }

        Assert.That(gameViewModel.TopScreen, Is.SameAs(world));

        return new Setup(gameModel, gameViewModel, world);
    }

    private static IRelayCommand? Press(Setup setup, Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        return WorldVisual.ResolveHotkeyCommand(WorldVisual.GetHotkeyCommands(setup.World, key, modifiers));
    }

    private static WorldStackActionItemViewModel? Action<T>(Setup setup) where T : WorldStackAction
    {
        return setup.World.StackActions?.Items.SingleOrDefault(item => item.Action is T);
    }

    private static WorldStackItemViewModel Card(Setup setup, WorldStackId id)
    {
        return setup.World.StackItems.Single(item => item.StackId == id);
    }

    [Test]
    public void XCancelsTheOrderElseExchangesTest()
    {
        Setup setup = CreateWorld();
        setup.World.SelectStackItemCommand.Execute(Other);

        Assert.That(Press(setup, Key.X), Is.SameAs(setup.World.ExchangeByKeyCommand), "No order: X = Exchange.");
        Assert.That(Action<WorldStackAction.Exchange>(setup)?.Hotkey, Is.EqualTo("X"));

        setup.World.RestoreMoveOrders([new GameSaveMoveOrder("Other", 8, 0, AvoidBattles: false, AutoExplore: false, AutoRod: false)]);
        setup.World.SelectStackItemCommand.Execute(Other);
        Assert.That(Card(setup, Other).HasMoveOrder, Is.True);

        Assert.That(Press(setup, Key.X), Is.SameAs(setup.World.CancelMoveOrderCommand), "With an order: X = cancel it.");
        Assert.That(Action<WorldStackAction.Exchange>(setup)?.Hotkey, Is.Empty, "Exchange shows no key while X cancels.");

        Press(setup, Key.X)!.Execute(null);

        Assert.That(Card(setup, Other).HasMoveOrder, Is.False);
        Assert.That(Press(setup, Key.X), Is.SameAs(setup.World.ExchangeByKeyCommand), "Order gone: X = Exchange again.");
        Assert.That(Action<WorldStackAction.Exchange>(setup)?.Hotkey, Is.EqualTo("X"));
    }

    [Test]
    public void XWithoutOrderOrNeighbourDoesNothingTest()
    {
        Setup setup = CreateWorld(otherX: 5);
        setup.World.SelectStackItemCommand.Execute(Other);

        Assert.That(Action<WorldStackAction.Exchange>(setup), Is.Null, "No army next to it.");
        Assert.That(WorldVisual.GetHotkeyCommands(setup.World, Key.X, KeyModifiers.None), Is.Not.Empty, "X stays taken.");
        Assert.That(Press(setup, Key.X), Is.Null);
    }

    [Test]
    public void LLearnsWhileLitElseExploresTest()
    {
        Setup setup = CreateWorld(otherPendingUpgrades: 1);

        setup.World.SelectStackItemCommand.Execute(Other);
        Assert.That(Action<WorldStackAction.LearnAbility>(setup)?.Hotkey, Is.EqualTo("L"));
        Assert.That(Press(setup, Key.L), Is.SameAs(setup.World.LearnAbilityByKeyCommand), "A new ability to learn: L = Learn.");
        Assert.That(setup.World.ExploreHotkey, Is.Empty, "Explore shows no key while L learns.");

        setup.World.SelectStackItemCommand.Execute(Planter);
        Assert.That(Action<WorldStackAction.LearnAbility>(setup), Is.Null);
        Assert.That(Press(setup, Key.L), Is.SameAs(setup.World.ToggleAutoExploreCommand), "Nothing to learn: L = auto explore.");
        Assert.That(setup.World.ExploreHotkey, Is.EqualTo("L"));
    }

    [Test]
    public void RPlantsWhenPossibleElseAutoRodTest()
    {
        Setup rich = CreateWorld(gold: 150);
        rich.World.SelectStackItemCommand.Execute(Planter);

        Assert.That(Action<WorldStackAction.CreateRod>(rich) is { IsAvailable: true, Hotkey: "R" }, Is.True, "Planting is possible here.");
        Assert.That(Press(rich, Key.R), Is.SameAs(rich.World.CreateRodByKeyCommand), "R = Plant rod.");
        Assert.That(rich.World.AutoRodHotkey, Is.Empty, "Auto rod shows no key while R plants.");
        Assert.That(WorldVisual.GetHotkeyCommands(rich.World, Key.R, KeyModifiers.Shift), Is.EqualTo(new object[] { rich.World.DestroyRodByKeyCommand }));

        Setup poor = CreateWorld(gold: 0);
        poor.World.SelectStackItemCommand.Execute(Planter);

        Assert.That(Action<WorldStackAction.CreateRod>(poor) is { IsAvailable: false, Hotkey: "" }, Is.True, "No gold: Plant rod unlit, no key.");
        Assert.That(Press(poor, Key.R), Is.SameAs(poor.World.ToggleAutoRodCommand), "R = auto rod.");
        Assert.That(poor.World.AutoRodHotkey, Is.EqualTo("R"));

        poor.World.SelectStackItemCommand.Execute(Other);
        Assert.That(Press(poor, Key.R), Is.Null, "Not a rod planter: R does nothing.");
    }

    [Test]
    public void ICitiesShiftIScrollsAndStaffsTest()
    {
        Setup setup = CreateWorld();
        setup.World.SelectStackItemCommand.Execute(Other);
        WorldStack stack = setup.GameModel.Snapshot.WorldState.Stacks[Other];
        WorldStackActionsViewModel actions = WorldStackActionsViewModel.Create(setup.GameModel.Snapshot.WorldState, stack, setup.GameModel.Definitions, setup.GameModel.Stats, rodInfo: null, canUseSpellItems: true);

        Assert.That(WorldVisual.GetHotkeyCommands(setup.World, Key.I, KeyModifiers.None), Is.EqualTo(new object[] { setup.World.OpenCitiesCommand }));
        Assert.That(WorldVisual.GetHotkeyCommands(setup.World, Key.I, KeyModifiers.Shift), Is.EqualTo(new object[] { setup.World.SpellItemsByKeyCommand }));
        Assert.That(actions.Items.Single(item => item.Action is WorldStackAction.SpellItems).Hotkey, Is.EqualTo("Shift+I"));
        Assert.That(Action<WorldStackAction.SpellItems>(setup), Is.Null, "No scrolls or staffs here.");
        Assert.That(Press(setup, Key.I, KeyModifiers.Shift), Is.Null);
    }
}
