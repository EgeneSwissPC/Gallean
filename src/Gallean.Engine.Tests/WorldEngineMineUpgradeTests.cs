using System.Text;
using Gallean.Common;

namespace Gallean.Engine.Tests;

/// <summary>
/// Gallean Upgrade, large-map economy phase 1 (docs/large-map-economy.md): no 9999 cap on large maps, overflow-safe
/// sums, and mine upgrades (levels 1-5, upgrade cost and turns, no income meanwhile, capture pauses, paid resume).
/// </summary>
public sealed class WorldEngineMineUpgradeTests
{
    private static readonly WorldPlayerId Player1 = new(1);
    private static readonly WorldPlayerId Player2 = new(2);
    private static readonly WorldResourceNodeId MineId = new("mine");
    private static readonly WorldPosition MinePosition = new(5, 5);

    // Base race income of the test players per turn start (no mine): 100 gold.
    private const int BaseGold = 100;

    private static WorldResourceNode Mine(int level = 1, WorldResourceNodeUpgrade? upgrade = null)
    {
        return new WorldResourceNode(MineId, MinePosition, WorldResourceType.Gold, AiPriority: 1) { Level = level, Upgrade = upgrade };
    }

    // Player 1 (Undead) owns the whole map; the mine's tile can be given to player 2 (Heretic) instead.
    private static (WorldEngine Engine, IEngineContext Context) CreateEngine(
        int mapSize = LargeMapRules.MinMapSize,
        int gold1 = 0,
        int gold2 = 0,
        WorldResourceNode? mine = null,
        bool mineOnPlayer2Land = false,
        Func<ScenarioDefinition, ScenarioDefinition>? rules = null)
    {
        WorldMap map = TestHelpers.SimpleMap(mapSize, mapSize, 'U');

        if (mineOnPlayer2Land)
        {
            map = SetMineLand(map, WorldMapTerrain.Heretic);
        }

        WorldPlayer player1 = TestHelpers.SimplePlayer(Player1, WorldRace.Undead, map) with { Resources = WorldResourceSet.Empty with { Gold = gold1 } };
        WorldPlayer player2 = TestHelpers.SimplePlayer(Player2, WorldRace.Heretic, map) with { Resources = WorldResourceSet.Empty with { Gold = gold2 } };

        TestWorldEngineBuilder builder = new TestWorldEngineBuilder()
            .WithMap(map)
            .WithDefinition(TestHelpers.SimpleLord(player1.LordId, player1.Race, LordCategory.Warrior))
            .WithPlayer(player1)
            .WithDefinition(TestHelpers.SimpleLord(player2.LordId, player2.Race, LordCategory.Warrior))
            .WithPlayer(player2)
            .WithResourceNode(mine ?? Mine());

        if (rules is not null)
        {
            builder = builder.WithScenarioRules(rules);
        }

        return builder.BuildEngineWithContext();
    }

    private static WorldMap SetMineLand(WorldMap map, WorldMapTerrain terrain)
    {
        return map.UpdateCellAt(MinePosition, cell => cell with { Terrain = terrain });
    }

    // The land under the mine changes owner (capture), keeping everything else.
    private static WorldEngine ChangeLand(WorldEngine engine, IEngineContext context, WorldMapTerrain terrain)
    {
        return new WorldEngine(context, engine.State with { Map = SetMineLand(engine.State.Map, terrain) });
    }

    private static List<WorldEvent> EndTurn(WorldEngine engine)
    {
        ICommandResult<WorldCommandError, WorldEvent, Empty> result = engine.DispatchCommand(new WorldEndTurnCommand(), dryRun: false);
        Assert.That(result.Error, Is.Null);

        return [.. result.Events];
    }

    // Ends player 1's and player 2's turns, so player 1's next turn starts.
    private static List<WorldEvent> PlayRound(WorldEngine engine)
    {
        return [.. EndTurn(engine), .. EndTurn(engine)];
    }

    private static List<WorldEvent> Upgrade(WorldEngine engine)
    {
        ICommandResult<WorldCommandError, WorldEvent, Empty> result = engine.DispatchCommand(new WorldUpgradeResourceNodeCommand(MineId), dryRun: false);
        Assert.That(result.Error, Is.Null);

        return [.. result.Events];
    }

    private static int Gold(WorldEngine engine, WorldPlayerId playerId) => engine.State.Players[playerId].Resources.Gold;

    private static WorldResourceNode Node(WorldEngine engine) => engine.State.ResourceNodes[MineId];

    [Test]
    public void LargeMapHasNoResourceCapTest()
    {
        (WorldEngine large, _) = CreateEngine(gold1: 9990);
        (WorldEngine small, _) = CreateEngine(mapSize: LargeMapRules.MinMapSize - 1, gold1: 9990);

        PlayRound(large);
        PlayRound(small);

        Assert.That(Gold(large, Player1), Is.EqualTo(9990 + BaseGold + 50));
        Assert.That(Gold(small, Player1), Is.EqualTo(9999));
    }

    [Test]
    public void IncomeNearIntMaxStopsThereTest()
    {
        (WorldEngine engine, _) = CreateEngine(gold1: int.MaxValue - 10);

        PlayRound(engine);
        PlayRound(engine);

        Assert.That(Gold(engine, Player1), Is.EqualTo(int.MaxValue));
    }

    [Test]
    public void AddIsOverflowSafeTest()
    {
        WorldResourceSet nearMax = new(int.MaxValue - 1, int.MaxValue, 5, int.MaxValue, 0, int.MaxValue - 100);
        WorldResourceSet sum = ResourceSetCalculator.Add(nearMax, new WorldResourceSet(50, 1, 5, int.MaxValue, 0, 99));

        Assert.That(sum, Is.EqualTo(new WorldResourceSet(int.MaxValue, int.MaxValue, 10, int.MaxValue, 0, int.MaxValue - 1)));
        Assert.That(ResourceSetCalculator.ScalePercent(new WorldResourceSet(int.MaxValue, 0, 0, 0, 0, 0), 150).Gold, Is.EqualTo(int.MaxValue));
    }

    [Test]
    public void StartPaysFullCostTest()
    {
        (WorldEngine engine, _) = CreateEngine(gold1: 600);

        List<WorldEvent> events = Upgrade(engine);

        Assert.That(events, Is.EqualTo(new WorldEvent[] { new WorldResourceNodeUpgradeStartedEvent(Player1, MineId, WorldResourceSet.Empty with { Gold = 500 }, TargetLevel: 2, TotalTurns: 2) }));
        Assert.That(Gold(engine, Player1), Is.EqualTo(100));
        Assert.That(Node(engine).Upgrade, Is.EqualTo(new WorldResourceNodeUpgrade(Player1, TargetLevel: 2, TurnsDone: 0, TotalTurns: 2, Paused: false)));
    }

    [Test]
    public void NoIncomeWhileUpgradingThenHigherIncomeTest()
    {
        (WorldEngine engine, _) = CreateEngine(gold1: 500);
        Upgrade(engine);

        PlayRound(engine);
        Assert.That(Gold(engine, Player1), Is.EqualTo(BaseGold), "Turn 1 of 2: the mine produces nothing.");
        Assert.That(Node(engine).Upgrade!.TurnsDone, Is.EqualTo(1));

        List<WorldEvent> events = PlayRound(engine);
        Assert.That(events, Does.Contain(new WorldResourceNodeUpgradeCompletedEvent(Player1, MineId, Level: 2)));
        Assert.That(Gold(engine, Player1), Is.EqualTo(2 * BaseGold), "Completion turn: still nothing.");
        Assert.That((Node(engine).Level, Node(engine).Upgrade), Is.EqualTo((2, (WorldResourceNodeUpgrade?)null)));

        PlayRound(engine);
        Assert.That(Gold(engine, Player1), Is.EqualTo(3 * BaseGold + 100), "Level 2 brings 100.");
    }

    [TestCase(1, 500, 2)]
    [TestCase(2, 1000, 3)]
    [TestCase(3, 2000, 4)]
    [TestCase(4, 4000, 5)]
    public void CostsRiseWithLevelTest(int level, int cost, int turns)
    {
        (WorldEngine engine, _) = CreateEngine(gold1: 5000, mine: Mine(level));

        Upgrade(engine);

        Assert.That(Gold(engine, Player1), Is.EqualTo(5000 - cost));
        Assert.That(Node(engine).Upgrade, Is.EqualTo(new WorldResourceNodeUpgrade(Player1, level + 1, 0, turns, false)));
    }

    [TestCase(1, 50)]
    [TestCase(3, 150)]
    [TestCase(5, 250)]
    public void IncomePerLevelTest(int level, int income)
    {
        (WorldEngine engine, _) = CreateEngine(mine: Mine(level));

        PlayRound(engine);

        Assert.That(Gold(engine, Player1), Is.EqualTo(BaseGold + income));
    }

    [Test]
    public void RefusedTest()
    {
        (WorldEngine small, _) = CreateEngine(mapSize: LargeMapRules.MinMapSize - 1, gold1: 5000);
        small.CheckCommandError(new WorldUpgradeResourceNodeCommand(MineId), WorldCommandError.ResourceNodeUpgradeNotAvailable);

        (WorldEngine foreign, _) = CreateEngine(gold1: 5000, mineOnPlayer2Land: true);
        foreign.CheckCommandError(new WorldUpgradeResourceNodeCommand(MineId), WorldCommandError.ResourceNodeNotOwned);

        (WorldEngine poor, _) = CreateEngine(gold1: 499);
        poor.CheckCommandError(new WorldUpgradeResourceNodeCommand(MineId), WorldCommandError.InsufficientResources);

        (WorldEngine top, _) = CreateEngine(gold1: 5000, mine: Mine(MineUpgradeCalculator.MaxLevel));
        top.CheckCommandError(new WorldUpgradeResourceNodeCommand(MineId), WorldCommandError.ResourceNodeFullyUpgraded);

        (WorldEngine busy, _) = CreateEngine(gold1: 5000);
        Upgrade(busy);
        busy.CheckCommandError(new WorldUpgradeResourceNodeCommand(MineId), WorldCommandError.ResourceNodeAlreadyUpgrading);

        (WorldEngine missing, _) = CreateEngine(gold1: 5000);
        missing.CheckCommandError(new WorldUpgradeResourceNodeCommand(new WorldResourceNodeId("none")), WorldCommandError.ResourceNodeNotFound);
    }

    // Level 2 -> 3 costs 1000 and takes 3 turns. Player 1 runs it for 2 turns, then player 2 takes the land.
    private static (WorldEngine Engine, IEngineContext Context) CaptureAfterTwoTurns(int gold2)
    {
        (WorldEngine engine, IEngineContext context) = CreateEngine(gold1: 1000, gold2: gold2, mine: Mine(2));
        Upgrade(engine);
        PlayRound(engine);
        PlayRound(engine);
        Assert.That(Node(engine).Upgrade!.TurnsDone, Is.EqualTo(2));

        engine = ChangeLand(engine, context, WorldMapTerrain.Heretic);
        List<WorldEvent> events = EndTurn(engine);
        Assert.That(events, Does.Contain(new WorldResourceNodeUpgradePausedEvent(MineId)), "Noticed at player 2's turn start.");
        Assert.That(Node(engine).Upgrade, Is.EqualTo(new WorldResourceNodeUpgrade(Player1, 3, 2, 3, Paused: true)));

        return (engine, context);
    }

    [Test]
    public void CapturePausesAndNewOwnerPaysRemainingShareTest()
    {
        (WorldEngine engine, _) = CaptureAfterTwoTurns(gold2: 1000);

        WorldGetResourceNodeInfoCommand.Result info = engine.CheckCommand(new WorldGetResourceNodeInfoCommand(Player2, MinePosition), []);
        Assert.That((info.ResumeCost, info.UpgradeError, info.Income.Gold), Is.EqualTo(((int?)330, (WorldCommandError?)null, 100)), "Paused: works at level 2.");

        int goldBefore = Gold(engine, Player2);
        List<WorldEvent> events = Upgrade(engine);
        Assert.That(events, Is.EqualTo(new WorldEvent[] { new WorldResourceNodeUpgradeResumedEvent(Player2, MineId, WorldResourceSet.Empty with { Gold = 330 }) }));
        Assert.That(Gold(engine, Player2), Is.EqualTo(goldBefore - 330));
        Assert.That(Node(engine).Upgrade, Is.EqualTo(new WorldResourceNodeUpgrade(Player2, 3, 2, 3, Paused: false)));

        // Player 1's turn start: not theirs any more, nothing happens; player 2's turn start: the last turn completes it.
        EndTurn(engine);
        Assert.That(Node(engine).Upgrade!.TurnsDone, Is.EqualTo(2));
        List<WorldEvent> completed = EndTurn(engine);
        Assert.That(completed, Does.Contain(new WorldResourceNodeUpgradeCompletedEvent(Player2, MineId, 3)));
        Assert.That(Node(engine).Level, Is.EqualTo(3));
    }

    [Test]
    public void OriginalOwnerRecaptureAlsoPaysShareTest()
    {
        (WorldEngine engine, IEngineContext context) = CaptureAfterTwoTurns(gold2: 0);

        engine = ChangeLand(engine, context, WorldMapTerrain.Undead);
        EndTurn(engine);
        Assert.That(Node(engine).Upgrade, Is.EqualTo(new WorldResourceNodeUpgrade(Player1, 3, 2, 3, Paused: true)), "No free resume.");

        int goldBefore = Gold(engine, Player1);
        Upgrade(engine);

        Assert.That(Gold(engine, Player1), Is.EqualTo(goldBefore - 330));
        Assert.That(Node(engine).Upgrade, Is.EqualTo(new WorldResourceNodeUpgrade(Player1, 3, 2, 3, Paused: false)));
    }

    [Test]
    public void CompletedLevelStaysOnCaptureTest()
    {
        (WorldEngine engine, IEngineContext context) = CreateEngine(mine: Mine(4));
        engine = ChangeLand(engine, context, WorldMapTerrain.Heretic);

        EndTurn(engine);

        Assert.That(Gold(engine, Player2), Is.EqualTo(BaseGold + 200));
        WorldGetResourceNodeInfoCommand.Result info = engine.CheckCommand(new WorldGetResourceNodeInfoCommand(Player2, MinePosition), []);
        Assert.That((info.Level, info.NextUpgradeCost, info.NextUpgradeTurns, info.NextLevelIncome?.Gold), Is.EqualTo((4, (int?)4000, (int?)5, (int?)250)));
    }

    [Test]
    public void SeveralMinesUpgradeAtOnceTest()
    {
        WorldMap map = TestHelpers.SimpleMap(LargeMapRules.MinMapSize, LargeMapRules.MinMapSize, 'U');
        WorldPlayer player1 = TestHelpers.SimplePlayer(Player1, WorldRace.Undead, map) with { Resources = WorldResourceSet.Empty with { Gold = 1000 } };
        WorldEngine engine = new TestWorldEngineBuilder()
            .WithMap(map)
            .WithDefinition(TestHelpers.SimpleLord(player1.LordId, player1.Race, LordCategory.Warrior))
            .WithPlayer(player1)
            .WithResourceNode(Mine())
            .WithResourceNode(new WorldResourceNode(new WorldResourceNodeId("crystal"), new WorldPosition(9, 9), WorldResourceType.DeathMana, AiPriority: 1))
            .Build();

        engine.CheckCommand(new WorldUpgradeResourceNodeCommand(MineId), [new WorldResourceNodeUpgradeStartedEvent(Player1, MineId, WorldResourceSet.Empty with { Gold = 500 }, 2, 2)]);
        Assert.That(engine.DispatchCommand(new WorldUpgradeResourceNodeCommand(new WorldResourceNodeId("crystal")), dryRun: false).Error, Is.Null);

        Assert.That(engine.State.ResourceNodes.Values.Count(node => node.Upgrade is not null), Is.EqualTo(2));
        Assert.That(Gold(engine, Player1), Is.EqualTo(0));
    }

    [Test]
    public void InfoOnSmallMapIsUnchangedTest()
    {
        (WorldEngine engine, _) = CreateEngine(mapSize: 16);

        WorldGetResourceNodeInfoCommand.Result info = engine.CheckCommand(new WorldGetResourceNodeInfoCommand(Player1, MinePosition), []);

        Assert.That(info, Is.EqualTo(new WorldGetResourceNodeInfoCommand.Result(new WorldResourceSet(50, 0, 0, 0, 0, 0))));
        Assert.That(info.CanBeUpgraded, Is.False);
    }

    [Test]
    public void InfoWhileUpgradingTest()
    {
        (WorldEngine engine, _) = CreateEngine(gold1: 500);
        Upgrade(engine);

        WorldGetResourceNodeInfoCommand.Result info = engine.CheckCommand(new WorldGetResourceNodeInfoCommand(Player1, MinePosition), []);

        Assert.That(info.Income, Is.EqualTo(WorldResourceSet.Empty));
        Assert.That(info.Upgrade, Is.EqualTo(new WorldResourceNodeUpgrade(Player1, 2, 0, 2, false)));
        Assert.That((info.Level, info.MaxLevel, info.CanBeUpgraded, info.NextLevelIncome?.Gold, info.ResumeCost, info.UpgradeError),
            Is.EqualTo((1, 5, true, (int?)100, (int?)null, (WorldCommandError?)WorldCommandError.ResourceNodeAlreadyUpgrading)));
    }

    [Test]
    public void MapRulesOverrideDefaultsTest()
    {
        (WorldEngine engine, _) = CreateEngine(gold1: 150, rules: definition => definition with
        {
            MineIncome = [10, 20, 30, 40, 50],
            MineUpgradeCost = [100, 200, 300, 400],
            MineUpgradeTurns = [1, 1, 2, 2]
        });

        WorldGetResourceNodeInfoCommand.Result info = engine.CheckCommand(new WorldGetResourceNodeInfoCommand(Player1, MinePosition), []);
        Assert.That((info.Income.Gold, info.NextUpgradeCost, info.NextUpgradeTurns, info.NextLevelIncome?.Gold), Is.EqualTo((10, (int?)100, (int?)1, (int?)20)));

        Upgrade(engine);
        Assert.That(Gold(engine, Player1), Is.EqualTo(50));
        PlayRound(engine);
        Assert.That(Node(engine).Level, Is.EqualTo(2), "One turn.");
        PlayRound(engine);
        Assert.That(Gold(engine, Player1), Is.EqualTo(50 + 2 * BaseGold + 20));
    }

    [Test]
    public void ResumeCostTest()
    {
        ScenarioDefinition scenario = ScenarioDefinition.Empty;

        Assert.That(MineUpgradeCalculator.GetResumeCost(new WorldResourceNodeUpgrade(Player1, 3, 2, 3, true), scenario), Is.EqualTo(330));
        Assert.That(MineUpgradeCalculator.GetResumeCost(new WorldResourceNodeUpgrade(Player1, 3, 1, 3, true), scenario), Is.EqualTo(660));
        Assert.That(MineUpgradeCalculator.GetResumeCost(new WorldResourceNodeUpgrade(Player1, 2, 1, 2, true), scenario), Is.EqualTo(250));
        Assert.That(MineUpgradeCalculator.GetResumeCost(new WorldResourceNodeUpgrade(Player1, 5, 0, 5, true), scenario), Is.EqualTo(4000));
        Assert.That(MineUpgradeCalculator.GetResumeCost(new WorldResourceNodeUpgrade(Player1, 4, 3, 4, true) , scenario with { MineUpgradeCost = [500, 1000, 2001, 4000] }), Is.EqualTo(501), "Rounded up.");
    }

    [Test]
    public async Task MineStateSurvivesSaveTest()
    {
        WorldResourceNodeUpgrade upgrade = new(Player2, 4, 1, 4, Paused: true);
        (WorldEngine engine, _) = CreateEngine(mapSize: 8, mine: Mine(3, upgrade));
        using MemoryStream stream = new();

        await WorldStateJsonSerializer.SerializeAsync(stream, engine.State);
        string text = Encoding.UTF8.GetString(stream.ToArray());
        stream.Position = 0;
        WorldState actual = await WorldStateJsonSerializer.DeserializeAsync(stream);

        Assert.That(actual.ResourceNodes[MineId].Level, Is.EqualTo(3));
        Assert.That(actual.ResourceNodes[MineId].Upgrade, Is.EqualTo(upgrade));
        Assert.That(actual, Is.EqualTo(engine.State));
        Assert.That(actual, Is.Not.EqualTo(engine.State with { ResourceNodes = engine.State.ResourceNodes.SetItem(MineId, Mine(3)) }), "Upgrade takes part in equality.");
        Assert.That(text, Does.Contain("\"turnsDone\":1"));
    }

    [Test]
    public void ParseRulesTest()
    {
        Assert.That(MineUpgradeCalculator.Parse(null, 4, "x"), Is.Empty);
        Assert.That(MineUpgradeCalculator.Parse("1, 2,3,4", 4, "x"), Is.EqualTo(new[] { 1, 2, 3, 4 }));
        Assert.Throws<InvalidDataException>(() => MineUpgradeCalculator.Parse("1,2", 4, "x"));
        Assert.That(MineUpgradeCalculator.Format([500, 1000, 2000, 4000]), Is.EqualTo("500,1000,2000,4000"));
        Assert.That(MineUpgradeCalculator.Format([]), Is.Null);
    }
}
