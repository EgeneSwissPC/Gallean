using Gallean.Common;
using Gallean.Configuration;
using Gallean.Engine;
using Gallean.Engine.Tests;
using Gallean.Tests.Common;

namespace Gallean.Client.Tests;

// Gallean Upgrade, mine upgrades on large maps, phase 2 (docs/large-map-economy.md): the mine panel and its button.
public sealed class MineScreenViewModelTests
{
    private static readonly WorldPlayerId Me = new(1);
    private static readonly WorldPlayerId Enemy = new(2);
    private static readonly WorldResourceNodeId MineId = new("mine");
    private static readonly WorldPosition MinePosition = new(5, 5);

    private sealed record Setup(GameModel GameModel, GameViewModel GameViewModel, WorldScreenViewModel World);

    // Player 1 (Undead) owns the whole map unless the mine's tile is given to player 2 (Heretic). No armies, so a
    // click on the mine has no army selected.
    private static Setup CreateWorld(
        int mapSize = LargeMapRules.MinMapSize,
        int gold = 1000,
        WorldResourceNodeUpgrade? upgrade = null,
        int level = 1,
        bool enemyLand = false)
    {
        WorldMap map = TestHelpers.SimpleMap(mapSize, mapSize, 'U');

        if (enemyLand)
        {
            map = map.UpdateCellAt(MinePosition, cell => cell with { Terrain = WorldMapTerrain.Heretic });
        }

        WorldPlayer player = TestHelpers.SimplePlayer(Me, WorldRace.Undead, map) with { Resources = WorldResourceSet.Empty with { Gold = gold } };
        WorldPlayer enemy = TestHelpers.SimplePlayer(Enemy, WorldRace.Heretic, map) with { IsAi = true };

        (GameSession session, _) = new TestWorldEngineBuilder()
            .WithMap(map)
            .WithDefinition(TestHelpers.SimpleLord(player.LordId, player.Race, LordCategory.Warrior))
            .WithPlayer(player)
            .WithDefinition(TestHelpers.SimpleLord(enemy.LordId, enemy.Race, LordCategory.Warrior))
            .WithPlayer(enemy)
            .WithResourceNode(new WorldResourceNode(MineId, MinePosition, WorldResourceType.Gold, AiPriority: 1) { Level = level, Upgrade = upgrade })
            .BuildSession();

        GameModel gameModel = new(session, TestGameTextProvider.Instance, NullLog.Instance, SynchronousTaskScheduler.Instance);
        GameViewModel gameViewModel = new TestGameViewModelBuilder().WithSettings(GameSettings.Default).Build();
        WorldScreenViewModel world = new(gameModel, gameViewModel, new RandomProvider(0));
        gameViewModel.ShowScreen(world);
        world.CompleteGameStart();

        return new Setup(gameModel, gameViewModel, world);
    }

    private static async Task<MineScreenViewModel?> ClickMineAsync(Setup setup)
    {
        await setup.World.HandleMapClickAsync(MinePosition, MinePosition, clickCount: 1);

        return setup.GameViewModel.TopScreen as MineScreenViewModel;
    }

    private static WorldResourceNode Node(Setup setup) => setup.GameModel.Snapshot.WorldState.ResourceNodes[MineId];

    private static int Gold(Setup setup) => setup.GameModel.Snapshot.WorldState.Players[Me].Resources.Gold;

    private static string[] Stats(MineScreenViewModel panel) => [.. panel.Stats.Select(row => $"{row.Label}: {row.Value.Text.Text}")];

    [Test]
    public async Task UpgradeButtonStartsUpgradeTest()
    {
        Setup setup = CreateWorld();

        MineScreenViewModel panel = Assert.NotNull(await ClickMineAsync(setup));

        Assert.That(panel.Title, Is.EqualTo("Gold mine"));
        Assert.That(Stats(panel), Is.EqualTo(new[] { "Level: 1 of 5", "Income per turn: +50", "At level 2: +100", "Upgrade time: 2 turns" }));
        Assert.That(panel.ActionLabel, Is.EqualTo("Upgrade to level 2"));
        Assert.That(panel.ActionStatus!.Price!.IsUnaffordable, Is.False);
        Assert.That(panel.UpgradeCommand.CanExecute(null), Is.True);

        await panel.UpgradeCommand.ExecuteAsync(null);

        Assert.That(Node(setup).Upgrade, Is.EqualTo(new WorldResourceNodeUpgrade(Me, TargetLevel: 2, TurnsDone: 0, TotalTurns: 2, Paused: false)));
        Assert.That(Gold(setup), Is.EqualTo(500));
        Assert.That(setup.GameViewModel.TopScreen, Is.SameAs(panel), "the panel stays open and refreshes");
        Assert.That(panel.HasAction, Is.False);
        Assert.That(panel.UpgradeCommand.CanExecute(null), Is.False);
        Assert.That(panel.StatusLines.Select(line => line.Text), Is.EqualTo(new[] { "Upgrading to level 2: 0 of 2 turns", "The mine brings nothing until the upgrade is done." }));
        Assert.That(Stats(panel), Does.Contain("Income per turn: +0"));
    }

    [Test]
    public async Task NotEnoughGoldDisablesButtonTest()
    {
        Setup setup = CreateWorld(gold: 499);

        MineScreenViewModel panel = Assert.NotNull(await ClickMineAsync(setup));

        Assert.That(panel.ActionLabel, Is.EqualTo("Upgrade to level 2"));
        Assert.That(panel.ActionStatus!.Price!.IsUnaffordable, Is.True);
        Assert.That(panel.UpgradeCommand.CanExecute(null), Is.False);
        Assert.That(Node(setup).Upgrade, Is.Null);
    }

    [Test]
    public async Task PausedUpgradeShowsResumeTest()
    {
        // Player 2 paid for a 2-turn upgrade and did 1 turn; the land is player 1's now: 50 % of 500 = 250.
        Setup setup = CreateWorld(upgrade: new WorldResourceNodeUpgrade(Enemy, TargetLevel: 2, TurnsDone: 1, TotalTurns: 2, Paused: true));

        MineScreenViewModel panel = Assert.NotNull(await ClickMineAsync(setup));

        Assert.That(panel.ActionLabel, Is.EqualTo("Resume upgrade"));
        Assert.That(panel.ActionStatus!.Price, Is.EqualTo(new OfferPriceViewModel(WorldResourceSet.Empty with { Gold = 250 }, WorldResourceSet.Empty with { Gold = 1000 })));
        Assert.That(panel.StatusLines[0].Text, Is.EqualTo("Upgrade to level 2 paused: 1 of 2 turns done"));
        Assert.That(panel.UpgradeCommand.CanExecute(null), Is.True);

        await panel.UpgradeCommand.ExecuteAsync(null);

        Assert.That(Gold(setup), Is.EqualTo(750));
        Assert.That(Node(setup).Upgrade, Is.EqualTo(new WorldResourceNodeUpgrade(Me, TargetLevel: 2, TurnsDone: 1, TotalTurns: 2, Paused: false)));
        Assert.That(panel.HasAction, Is.False);
    }

    [Test]
    public async Task TopLevelHasNoButtonTest()
    {
        Setup setup = CreateWorld(level: 5);

        MineScreenViewModel panel = Assert.NotNull(await ClickMineAsync(setup));

        Assert.That(panel.HasAction, Is.False);
        Assert.That(panel.StatusLines.Select(line => line.Text), Is.EqualTo(new[] { "The mine is fully upgraded." }));
        Assert.That(Stats(panel), Is.EqualTo(new[] { "Level: 5 of 5", "Income per turn: +250" }));
    }

    [Test]
    public async Task NoPanelOnSmallMapOrEnemyLandTest()
    {
        Assert.That(await ClickMineAsync(CreateWorld(mapSize: LargeMapRules.MinMapSize - 1)), Is.Null);
        Assert.That(await ClickMineAsync(CreateWorld(enemyLand: true)), Is.Null);
    }

    [Test]
    public void TileInfoLinesTest()
    {
        WorldGetResourceNodeInfoCommand.Result small = new(new WorldResourceSet(50, 0, 0, 0, 0, 0));
        WorldGetResourceNodeInfoCommand.Result large = small with
        {
            CanBeUpgraded = true,
            Level = 2,
            MaxLevel = 5,
            Upgrade = new WorldResourceNodeUpgrade(Me, TargetLevel: 3, TurnsDone: 1, TotalTurns: 3, Paused: false)
        };

        Assert.That(WorldTileInfoViewModel.FormatMineLevelLines(small), Is.Empty);
        Assert.That(WorldTileInfoViewModel.FormatMineLevelLines(large).Select(line => line.Text), Is.EqualTo(new[] { "Level: 2 of 5", "Upgrading to level 3: 1 of 3 turns" }));
    }

    [Test]
    public void IncomeTooltipTreasuryColumnTest()
    {
        WorldGetPlayerInfoCommand.Result info = new(new WorldResourceSet(150, 0, 0, 0, 0, 0), new WorldResourceSet(100, 0, 0, 0, 0, 0), new WorldResourceSet(50, 0, 0, 0, 0, 0));

        WorldIncomeViewModel small = new(info) { Treasury = new WorldResourceSet(9999, 9999, 0, 0, 0, 0) };
        WorldIncomeViewModel large = new(info) { Treasury = new WorldResourceSet(int.MaxValue, 0, 0, 1_500_000, 0, 0) };

        Assert.That(small.ShowTreasury, Is.False);
        Assert.That(small.Rows.Select(row => row.Type), Is.EqualTo(new[] { WorldResourceType.Gold }));
        Assert.That(large.ShowTreasury, Is.True);
        Assert.That(large.Rows.Select(row => (row.Type, row.TreasuryText, row.ShowTreasury)), Is.EqualTo(new[]
        {
            (WorldResourceType.Gold, int.MaxValue.ToString(System.Globalization.CultureInfo.CurrentCulture), true),
            (WorldResourceType.LifeMana, 1_500_000.ToString(System.Globalization.CultureInfo.CurrentCulture), true)
        }));
    }
}
