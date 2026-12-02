using Gallean.Common;

namespace Gallean.Engine.Tests;

/// <summary>
/// Gallean Upgrade, large-map economy phase 3 (docs/large-map-economy.md, decision 4): our AIs upgrade mines on their
/// own land when the payback is short and no enemy army can reach them; Classic never does.
/// </summary>
[NonParallelizable]
public sealed class WorldAiMineUpgradeTests
{
    private static readonly WorldPlayerId AiId = new(1);
    private static readonly WorldPlayerId EnemyId = new(2);
    private static readonly WorldResourceNodeId MineId = new("mine");
    private static readonly WorldPosition MinePosition = new(100, 100);

    // AI player 1 (Undead) owns the whole map with one gold mine; player 2 (Heretic, human) may have an army.
    private static WorldEngine Build(int gold, int level = 1, WorldResourceNodeUpgrade? upgrade = null, int mapSize = LargeMapRules.MinMapSize, WorldPosition? enemyAt = null, WorldCanonicalStackOrder? enemyOrder = null, int turn = 1)
    {
        WorldMap map = TestHelpers.SimpleMap(mapSize, mapSize, 'U');
        WorldPlayer ai = TestHelpers.SimplePlayer(AiId, WorldRace.Undead, map) with { IsAi = true, Resources = WorldResourceSet.Empty with { Gold = gold } };
        WorldPlayer enemy = TestHelpers.SimplePlayer(EnemyId, WorldRace.Heretic, map);
        UnitDefinition leader = TestHelpers.SimpleLeaderDefinition(
            TestHelpers.SimpleUnitDefinition("leader", maxHitpoints: 100, initiative: 50, damage: 10), movementPoints: 6, leadership: 3);

        TestWorldEngineBuilder builder = new TestWorldEngineBuilder()
            .WithMap(map)
            .WithDefinition(leader)
            .WithDefinition(TestHelpers.SimpleLord(ai.LordId, ai.Race, LordCategory.Warrior))
            .WithPlayer(ai)
            .WithDefinition(TestHelpers.SimpleLord(enemy.LordId, enemy.Race, LordCategory.Warrior))
            .WithPlayer(enemy)
            .WithTurnInfo(new WorldTurnInfo(turn, AiId))
            .WithResourceNode(new WorldResourceNode(MineId, MinePosition, WorldResourceType.Gold, AiPriority: 1) { Level = level, Upgrade = upgrade });

        if (enemyAt is { } position)
        {
            builder = builder.WithStack(TestHelpers.SimpleStack(new WorldStackId("enemy"), EnemyId, position,
                new UnitGrid<WorldUnit>.Builder().Place(TestHelpers.SimpleUnit(new WorldUnitId("leader"), leader), GridPosition.BackBottom, false).Build(),
                movementPoints: 6) with { Order = enemyOrder ?? WorldStackOrder.Normal.Instance });
        }

        return builder.Build();
    }

    private static IReadOnlyList<WorldEvent> FirstAction(WorldEngine engine, string brainId)
    {
        WorldCommandResult result = engine.DispatchCommand(new WorldAiActionCommand { BrainId = brainId }, dryRun: true);
        Assert.That(result.Error, Is.Null);

        return result.Events;
    }

    private static bool Starts(WorldEngine engine, string brainId)
    {
        return FirstAction(engine, brainId).OfType<WorldResourceNodeUpgradeStartedEvent>().Any(ev => ev.NodeId == MineId);
    }

    [Test]
    public void ProfilesTest()
    {
        Assert.That((WorldAiProfile.Classic.UpgradeMines, WorldAiProfile.Classic.MinePaybackTurns), Is.EqualTo((false, 0)));

        foreach (string id in new[] { AiPersonalities.ClassicPlusId, AiPersonalities.AggressiveId, AiPersonalities.BuilderId, AiPersonalities.ExpansionistId })
        {
            WorldAiProfile profile = ((ProfileWorldAiBrain)AiBrainRegistry.ResolveWorld(id)).Profile;
            Assert.That((profile.UpgradeMines, profile.MinePaybackTurns), Is.EqualTo((true, WorldAiSpending.DefaultMinePaybackTurns)), id);
        }

        DesignedWorldStage stage = DesignedWorldAi.FromClassic("custom:test", "Test").Stages[0];
        WorldAiProfile designed = DesignedStageEvaluator.ToProfile(stage);
        Assert.That((designed.UpgradeMines, designed.MinePaybackTurns), Is.EqualTo((true, WorldAiSpending.DefaultMinePaybackTurns)), "no block: on, 30 turns");
        WorldAiProfile tuned = DesignedStageEvaluator.ToProfile(stage with { Rules = new DesignedWorldRules(MinePaybackTurns: 35) });
        Assert.That((tuned.UpgradeMines, tuned.MinePaybackTurns), Is.EqualTo((true, 35)));
    }

    // Level 1 -> 2: 500 gold + 2 turns x 50 lost = 600 for +50 a turn = 12 turns of payback.
    [Test]
    public void GoodPaybackMineIsUpgradedTest()
    {
        Assert.That(Starts(Build(gold: 2000), AiBrainRegistry.ClassicId), Is.False, "Classic never upgrades mines");
        Assert.That(Starts(Build(gold: 2000), AiPersonalities.ClassicPlusId), Is.True);

        // Designed AI with a payback limit below 12 turns skips it.
        DesignedWorldAi design = DesignedWorldAi.FromClassic("custom:mines", "Mines");
        DesignedWorldAi strict = design with { Stages = [design.Stages[0] with { Rules = new DesignedWorldRules(MinePaybackTurns: 11) }] };
        AiBrainRegistry.SetDesignedWorldAis([design with { Id = "custom:mines" }, strict with { Id = "custom:strict" }]);

        try
        {
            Assert.That(Starts(Build(gold: 2000), "custom:mines"), Is.True, "designed AI, default 30 turns");
            Assert.That(Starts(Build(gold: 2000), "custom:strict"), Is.False, "designed AI, 11 turns");
        }
        finally
        {
            AiBrainRegistry.SetDesignedWorldAis([]);
        }
    }

    [Test]
    public void PaybackLimitGrowsOverTheGameTest()
    {
        WorldAiProfile profile = WorldAiProfile.Classic with { UpgradeMines = true, MinePaybackTurns = 30 };
        int[] limits = new[] { 1, 30, 50, 70, 200 }.Select(turn => WorldAiSpending.GetMinePaybackTurns(profile, turn)).ToArray();
        Assert.That(limits, Is.EqualTo(new[] { 20, 20, 25, 30, 30 }));
    }

    // Level 2 -> 3: 1000 gold + 3 turns x 100 lost = 1300 for +50 = 26 turns: too slow early (limit 20, 25 at turn 50),
    // within the full 30 from turn 70.
    // Level 3 -> 4: 2000 gold + 4 turns x 150 lost = 2600 for +50 = 52 turns: too slow, unless gold is above 6999.
    [Test]
    public void SlowPaybackOnlyWhenRichTest()
    {
        Assert.That(Starts(Build(gold: 6000, level: 2), AiPersonalities.ClassicPlusId), Is.False, "26 turns > 20 early");
        Assert.That(Starts(Build(gold: 6000, level: 2, turn: 50), AiPersonalities.ClassicPlusId), Is.False, "26 turns > 25 at turn 50");
        Assert.That(Starts(Build(gold: 6000, level: 2, turn: 70), AiPersonalities.ClassicPlusId), Is.True, "26 turns <= 30 late");
        Assert.That(Starts(Build(gold: 6000, level: 3, turn: 70), AiPersonalities.ClassicPlusId), Is.False, "52 turns > 30");
        Assert.That(Starts(Build(gold: 7000, level: 3), AiPersonalities.ClassicPlusId), Is.True, "above the spending line");
        Assert.That(Starts(Build(gold: 7000, level: 3), AiBrainRegistry.ClassicId), Is.False);
    }

    [Test]
    public void EnemyArmyInReachTest()
    {
        Assert.That(Starts(Build(gold: 2000, enemyAt: new WorldPosition(150, 150)), AiPersonalities.ClassicPlusId), Is.True, "enemy far away");
        Assert.That(Starts(Build(gold: 2000, enemyAt: new WorldPosition(103, 104)), AiPersonalities.ClassicPlusId), Is.False, "enemy 4 tiles away, 6 movement");
        Assert.That(Starts(Build(gold: 2000, enemyAt: new WorldPosition(103, 104), enemyOrder: WorldStackOrder.Stand.Instance), AiPersonalities.ClassicPlusId), Is.True, "a standing guard doesn't move");
    }

    [Test]
    public void SmallMapTest()
    {
        Assert.That(Starts(Build(gold: 2000, mapSize: LargeMapRules.MinMapSize - 1), AiPersonalities.ClassicPlusId), Is.False);
    }

    // Below the spending line it keeps 500 gold.
    [Test]
    public void KeepsGoldTest()
    {
        Assert.That(Starts(Build(gold: 1000), AiPersonalities.ClassicPlusId), Is.True);
        Assert.That(Starts(Build(gold: 999), AiPersonalities.ClassicPlusId), Is.False);
    }

    // A half-done upgrade paused by capture: 1 of 2 turns left = 250 gold + 1 x 50 lost for +50 = 6 turns.
    [Test]
    public void ResumesPausedUpgradeTest()
    {
        WorldResourceNodeUpgrade paused = new(EnemyId, TargetLevel: 2, TurnsDone: 1, TotalTurns: 2, Paused: true);

        Assert.That(FirstAction(Build(gold: 2000, upgrade: paused), AiBrainRegistry.ClassicId).OfType<WorldResourceNodeUpgradeResumedEvent>(), Is.Empty);
        WorldResourceNodeUpgradeResumedEvent resumed = FirstAction(Build(gold: 2000, upgrade: paused), AiPersonalities.ClassicPlusId)
            .OfType<WorldResourceNodeUpgradeResumedEvent>().Single();
        Assert.That((resumed.NodeId, resumed.Cost.Gold), Is.EqualTo((MineId, 250)));
    }
}
