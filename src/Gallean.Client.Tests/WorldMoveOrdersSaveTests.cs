using Gallean.Entities.GameData;
using Gallean.Common;
using Gallean.Configuration;
using Gallean.Engine;
using Gallean.Engine.Tests;
using Gallean.Tests.Common;

namespace Gallean.Client.Tests;

// Gallean Upgrade: planned moves kept across save and load (docs/move-orders-save.md).
public sealed class WorldMoveOrdersSaveTests
{
    private static readonly UnitDefinition Leader = TestHelpers.SimpleLeaderDefinition(
        TestHelpers.SimpleUnitDefinition("Leader", maxHitpoints: 100, initiative: 50, damage: 10),
        movementPoints: 4, leadership: 6);

    private static readonly WorldStackId First = new("Stack1");
    private static readonly WorldStackId Second = new("Stack2");
    private static readonly WorldStackId Enemy = new("Enemy");

    // The tutorial: one human player and neutrals.
    private const string ScenarioId = "S107SC0000";

    private sealed record Setup(GameModel GameModel, GameViewModel GameViewModel, WorldScreenViewModel World);

    // A 12x2 strip: Stack1 at (0,0), Stack2 at (0,1), 4 move points (2 tiles a turn); player 2's army
    // at (11,1) (a computer player, or a second human in hot-seat); player 1 hasn't seen (11,0).
    private static Setup CreateWorld(GameSaveStore? saveStore = null, bool hotSeat = false)
    {
        WorldMap map = TestHelpers.SimpleMap(12, 2);
        WorldPlayer player = TestHelpers.SimplePlayer(new WorldPlayerId(1), WorldRace.Undead, map) with
        {
            FogOfWar = TestHelpers.BuildFogOfWar([
                "...........?",
                "............"
            ])
        };
        WorldPlayer enemyPlayer = TestHelpers.SimplePlayer(new WorldPlayerId(2), WorldRace.Heretic, map) with { IsAi = !hotSeat };

        IGameDefinitionProvider stackDefinitions = new TestGameDefinitionProviderBuilder()
            .AddUnit(Leader)
            .Build();

        WorldSubrace ownSubrace = new(new WorldSubraceId("own"), player.Id, WorldSubraceType.Undead, new WorldObjectVariant(1));

        WorldStack MakeStack(WorldStackId id, WorldPlayerId ownerId, WorldPosition position, string unitId, int movementPoints) => TestHelpers.SimpleStack(
            id,
            ownerId,
            position,
            TestHelpers.StackUnitGrid(
                stackDefinitions,
                [(new WorldUnit(new WorldUnitId(unitId), Leader.Id, 100, 0, 1, [], null, false), GridPosition.FrontBottom)]),
            movementPoints: movementPoints);

        TestWorldEngineBuilder builder = new TestWorldEngineBuilder()
            .WithMap(map)
            .WithDefinition(Leader)
            .WithDefinition(TestHelpers.SimpleLord(player.LordId, player.Race, LordCategory.Warrior))
            .WithDefinition(TestHelpers.SimpleLord(enemyPlayer.LordId, enemyPlayer.Race, LordCategory.Warrior))
            .WithPlayer(player)
            .WithPlayer(enemyPlayer)
            .WithStack(MakeStack(First, player.Id, new WorldPosition(0, 0), "leader1", 4) with { SubraceId = ownSubrace.Id })
            .WithStack(MakeStack(Second, player.Id, new WorldPosition(0, 1), "leader2", 4) with { SubraceId = ownSubrace.Id })
            .WithStack(MakeStack(Enemy, enemyPlayer.Id, new WorldPosition(11, 1), "enemy", 0))
            .WithSubrace(TestHelpers.NeutralSubrace)
            .WithSubrace(ownSubrace)
            .WithScenarioId(new ScenarioId("scenario-1"));

        (GameSession session, _) = builder.BuildSession();

        GameModel gameModel = new(session, TestGameTextProvider.Instance, NullLog.Instance, SynchronousTaskScheduler.Instance);
        TestGameViewModelBuilder viewModelBuilder = new TestGameViewModelBuilder()
            .WithSettings(GameSettings.Default with { ShowPathOnHover = true });

        if (saveStore is not null)
        {
            viewModelBuilder = viewModelBuilder.WithSaveStore(saveStore);
        }

        GameViewModel gameViewModel = viewModelBuilder.Build();
        WorldScreenViewModel world = new(gameModel, gameViewModel, new RandomProvider(0));
        gameViewModel.ShowScreen(world);
        world.CompleteGameStart();

        return new Setup(gameModel, gameViewModel, world);
    }

    // A fresh world screen on the same game, like the one a load creates: it starts without orders.
    private static WorldScreenViewModel Reload(Setup setup)
    {
        WorldScreenViewModel world = new(setup.GameModel, setup.GameViewModel, new RandomProvider(0));
        setup.GameViewModel.ShowScreen(world);
        world.CompleteGameStart();

        return world;
    }

    // Selects Stack1 and orders it to (x,0) with the hover path: it walks to (2,0) this turn.
    private static async Task OrderFirstAsync(Setup setup, int x = 6)
    {
        WorldScreenViewModel world = setup.World;

        world.SelectStackItemCommand.Execute(First);
        world.UpdateHover(new WorldPosition(x, 0), null);
        await world.HandleMapClickAsync(new WorldPosition(x, 0), null, 1);
        world.CompleteAnimation();
        world.CompleteAnimation();
    }

    private static async Task PressEndTurnAsync(WorldScreenViewModel world)
    {
        Task task = world.EndTurnCommand.ExecuteAsync(null);

        for (int i = 0; i < 200 && !task.IsCompleted; i++)
        {
            world.CompleteAnimation();
        }

        Assert.That(task.IsCompleted, Is.True, "End turn didn't finish");
        await task;
    }

    [Test]
    public async Task MoveOrderSavedTest()
    {
        Setup setup = CreateWorld();

        Assert.That(setup.World.GetSavedMoveOrders(), Is.Empty);

        await OrderFirstAsync(setup);

        Assert.That(
            setup.World.GetSavedMoveOrders(),
            Is.EqualTo([new GameSaveMoveOrder("Stack1", 6, 0, AvoidBattles: false, AutoExplore: false, AutoRod: false)]));
    }

    // Loaded orders behave like the player's own: card flag, turns label, and End turn walks them on.
    [Test]
    public async Task MoveOrderRestoredTest()
    {
        Setup setup = CreateWorld();

        await OrderFirstAsync(setup);

        // Saved at the start of the next turn, with move points again.
        await setup.GameModel.World.DispatchCommandAsync(new WorldEndTurnCommand());
        await setup.GameModel.World.DispatchCommandAsync(new WorldEndTurnCommand());
        setup.World.CompleteAnimation();
        setup.World.CompleteAnimation();

        IReadOnlyList<GameSaveMoveOrder> saved = setup.World.GetSavedMoveOrders();
        WorldScreenViewModel world = Reload(setup);

        Assert.That(world.HasMoveOrder(First), Is.False);

        world.RestoreMoveOrders(saved);

        Assert.That(world.HasMoveOrder(First), Is.True);
        Assert.That(world.HasMoveOrder(Second), Is.False);
        Assert.That(world.StackItems.Single(item => item.StackId == First).OrderTurns, Is.EqualTo(2));
        Assert.That(setup.GameModel.Snapshot.WorldState.Stacks[First].Position, Is.EqualTo(new WorldPosition(2, 0)));
        Assert.That(world.GetSavedMoveOrders(), Is.EqualTo(saved));

        await PressEndTurnAsync(world);

        Assert.That(setup.GameModel.Snapshot.WorldState.Stacks[First].Position, Is.EqualTo(new WorldPosition(4, 0)));
        Assert.That(world.HasMoveOrder(First), Is.True);
    }

    [Test]
    public void ExploreAndRodRestoredTest()
    {
        Setup setup = CreateWorld();
        GameSaveMoveOrder[] orders =
        [
            new("Stack1", null, null, AvoidBattles: false, AutoExplore: true, AutoRod: false),
            new("Stack2", null, null, AvoidBattles: false, AutoExplore: false, AutoRod: true),
        ];

        setup.World.RestoreMoveOrders(orders);

        Assert.That(setup.World.IsExploring(First), Is.True);
        Assert.That(setup.World.IsAutoRodding(First), Is.False);
        Assert.That(setup.World.IsExploring(Second), Is.True);
        Assert.That(setup.World.IsAutoRodding(Second), Is.True);
        Assert.That(setup.World.GetSavedMoveOrders(), Is.EqualTo(orders));
    }

    // Gone, computer-owned, unreachable (never seen), already there: dropped without a message.
    [Test]
    public void InvalidOrdersDroppedTest()
    {
        Setup setup = CreateWorld();

        setup.World.RestoreMoveOrders(
        [
            new("Missing", 5, 0, AvoidBattles: false, AutoExplore: false, AutoRod: false),
            new("Enemy", 5, 1, AvoidBattles: false, AutoExplore: true, AutoRod: false),
            new("Stack1", 11, 0, AvoidBattles: false, AutoExplore: false, AutoRod: false),
            new("Stack2", 0, 1, AvoidBattles: false, AutoExplore: false, AutoRod: false),
        ]);

        Assert.That(setup.World.HasMoveOrder(First), Is.False);
        Assert.That(setup.World.HasMoveOrder(Second), Is.False);
        Assert.That(setup.World.IsExploring(Enemy), Is.False);
        Assert.That(setup.World.GetSavedMoveOrders(), Is.Empty);
        Assert.That(setup.GameViewModel.Alert.Current, Is.Null);
    }

    // The battle-avoiding path option comes back with the destination.
    [Test]
    public void AvoidBattlesKeptTest()
    {
        Setup setup = CreateWorld();
        GameSaveMoveOrder[] orders = [new("Stack1", 6, 0, AvoidBattles: true, AutoExplore: false, AutoRod: false)];

        setup.World.RestoreMoveOrders(orders);

        Assert.That(setup.World.HasMoveOrder(First), Is.True);
        Assert.That(setup.World.GetSavedMoveOrders(), Is.EqualTo(orders));
    }

    // Hot-seat: the other human's orders are saved and restored too; theirs are checked against the map
    // (their path is checked by their own walk, as during play).
    [Test]
    public void HotSeatOrdersTest()
    {
        Setup setup = CreateWorld(hotSeat: true);

        setup.World.RestoreMoveOrders(
        [
            new("Enemy", 5, 1, AvoidBattles: false, AutoExplore: false, AutoRod: false),
            new("Stack1", 6, 0, AvoidBattles: false, AutoExplore: false, AutoRod: false),
        ]);

        Assert.That(setup.World.HasMoveOrder(Enemy), Is.True);
        Assert.That(setup.World.HasMoveOrder(First), Is.True);
        Assert.That(setup.World.GetSavedMoveOrders().Select(order => order.StackId), Is.EqualTo(["Enemy", "Stack1"]));

        Setup offMap = CreateWorld(hotSeat: true);

        offMap.World.RestoreMoveOrders([new("Enemy", 40, 1, AvoidBattles: false, AutoExplore: false, AutoRod: false)]);

        Assert.That(offMap.World.HasMoveOrder(Enemy), Is.False);
    }

    // Saving from the game menu writes the sidecar next to the save.
    [Test]
    public async Task SaveWritesSidecarTest()
    {
        using Sandbox sb = Sandbox.Create();

        GameSaveStore saveStore = new(sb.GetPath("saves"), 10);
        Setup setup = CreateWorld(saveStore);

        await OrderFirstAsync(setup);

        GameSaveEntry? entry = await setup.GameViewModel.SaveGameAsync(setup.GameModel, new GameSaveId(1), "My save");

        Assert.That(entry, Is.Not.Null);
        Assert.That(sb.GetTree(), Is.EquivalentTo(["saves/", "saves/save-1.json.gz", "saves/save-1.moves.json"]));
        Assert.That(
            await saveStore.TryLoadMoveOrdersAsync(new GameSaveId(1), setup.GameModel.Snapshot.WorldState.TurnInfo.TurnNumber),
            Is.EqualTo([new GameSaveMoveOrder("Stack1", 6, 0, AvoidBattles: false, AutoExplore: false, AutoRod: false)]));
    }

    // Full path on a real scenario (the tutorial): save with a sidecar, Load game, the order is back on the
    // loaded world screen; a computer player's army in the sidecar is ignored.
    [Test]
    public async Task LoadRestoresOrderTest()
    {
        using Sandbox sb = Sandbox.Create();

        GameLoader gameLoader = new(new RandomProvider(0), GameDataCommon.Path, mod: null);
        (GameSession session, _) = gameLoader.LoadScenario(ScenarioId, customScenario: null, worldState: null, Language.English);
        using GameModel probe = new(session, TestGameTextProvider.Instance, NullLog.Instance, SynchronousTaskScheduler.Instance);

        await probe.World.DispatchCommandAsync(new WorldStartGameCommand());

        WorldState savedState = probe.Snapshot.WorldState;
        WorldPlayerId humanId = savedState.TurnInfo.CurrentPlayerId;
        (WorldStack stack, WorldPosition target) = FindOrder(probe, humanId);
        WorldStack aiStack = savedState.Stacks.Values.First(other => savedState.Players[other.OwnerId].IsAi);

        GameSaveMetadata metadata = new("Saved game", GameSaveType.Manual, ScenarioId, "Tutorial", savedState.TurnInfo.TurnNumber, new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), "0.1.0+2d40300");
        GameSaveStore saveStore = new(sb.GetPath("saves"), 10);

        await saveStore.SaveAsync(
            new GameSaveId(1),
            metadata,
            savedState,
            [
                new GameSaveMoveOrder(stack.Id.Value, target.X, target.Y, AvoidBattles: false, AutoExplore: false, AutoRod: false),
                new GameSaveMoveOrder(aiStack.Id.Value, null, null, AvoidBattles: false, AutoExplore: true, AutoRod: false),
            ]);

        using GameViewModel gameViewModel = new TestGameViewModelBuilder().WithGameLoader(gameLoader).WithSaveStore(saveStore).Build();
        await gameViewModel.ShowMainMenuCommand.ExecuteAsync(null);

        await gameViewModel.LoadGameCommand.ExecuteAsync(new GameSaveEntry(new GameSaveId(1), Result<GameSaveMetadata>.FromValue(metadata)));

        WorldScreenViewModel world = Assert.IsOfType<WorldScreenViewModel>(gameViewModel.RootScreen);
        world.CompleteGameStart();

        Assert.That(world.HasMoveOrder(stack.Id), Is.True);
        Assert.That(world.IsExploring(aiStack.Id), Is.False);
        Assert.That(
            world.GetSavedMoveOrders(),
            Is.EqualTo([new GameSaveMoveOrder(stack.Id.Value, target.X, target.Y, AvoidBattles: false, AutoExplore: false, AutoRod: false)]));
    }

    // Without a sidecar (a save from before this feature) loading works as before: no orders.
    [Test]
    public async Task LoadWithoutSidecarTest()
    {
        using Sandbox sb = Sandbox.Create();

        GameLoader gameLoader = new(new RandomProvider(0), GameDataCommon.Path, mod: null);
        (GameSession initial, _) = gameLoader.LoadScenario(ScenarioId, customScenario: null, worldState: null, Language.English);
        WorldState savedState = initial.World.State;
        GameSaveMetadata metadata = new("Saved game", GameSaveType.Manual, ScenarioId, "Tutorial", savedState.TurnInfo.TurnNumber, new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), "0.1.0+2d40300");
        GameSaveStore saveStore = new(sb.GetPath("saves"), 10);

        await saveStore.SaveAsync(new GameSaveId(1), metadata, savedState);

        using GameViewModel gameViewModel = new TestGameViewModelBuilder().WithGameLoader(gameLoader).WithSaveStore(saveStore).Build();
        await gameViewModel.ShowMainMenuCommand.ExecuteAsync(null);

        await gameViewModel.LoadGameCommand.ExecuteAsync(new GameSaveEntry(new GameSaveId(1), Result<GameSaveMetadata>.FromValue(metadata)));

        WorldScreenViewModel world = Assert.IsOfType<WorldScreenViewModel>(gameViewModel.RootScreen);
        world.CompleteGameStart();

        Assert.That(world.GetSavedMoveOrders(), Is.Empty);
    }

    private static (WorldStack Stack, WorldPosition Target) FindOrder(GameModel gameModel, WorldPlayerId playerId)
    {
        WorldState state = gameModel.Snapshot.WorldState;

        foreach (WorldStack stack in state.Stacks.Values.Where(stack => stack.OwnerId == playerId).OrderBy(stack => stack.Id.Value, StringComparer.Ordinal))
        {
            for (int dy = -6; dy <= 6; dy++)
            {
                for (int dx = -6; dx <= 6; dx++)
                {
                    WorldPosition target = new(stack.Position.X + dx, stack.Position.Y + dy);

                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) < 3 || !state.Map.IsValidPosition(target))
                    {
                        continue;
                    }

                    var result = gameModel.World.DryRunCommand(new WorldGetPathCommand(stack.Id, target, false));

                    if (!result.Failed && result.Data is { Encounter: null })
                    {
                        return (stack, target);
                    }
                }
            }
        }

        throw new InvalidOperationException("No reachable target found.");
    }
}
