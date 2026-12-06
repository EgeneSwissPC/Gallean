using Gallean.Common;

namespace Gallean.Engine.Tests;

// Gallean Upgrade (docs/finances-overview.md): the rows and totals of the finances list.
public sealed class WorldGetFinancesOverviewCommandTests
{
    private static readonly WorldPlayerId Viewer = new(1);
    private static readonly WorldPlayerId Rival = new(2);

    // Own (Undead land): level 3 idle, level 2 upgrading, level 1 with a captured (paused) upgrade.
    private static readonly WorldPosition IdlePosition = new(10, 10);
    private static readonly WorldPosition UpgradingPosition = new(12, 10);
    private static readonly WorldPosition PausedPosition = new(14, 10);

    // Others: a rival mine (Heretic land) idle at level 4, a rival mine being upgraded, an unowned crystal (neutral land),
    // and a rival mine on a tile the viewer hasn't explored.
    private static readonly WorldPosition RivalPosition = new(20, 20);
    private static readonly WorldPosition RivalUpgradingPosition = new(22, 20);
    private static readonly WorldPosition UnownedPosition = new(30, 30);
    private static readonly WorldPosition HiddenPosition = new(40, 40);

    private static WorldEngine Build(int mapSize = 256, WorldDifficulty difficulty = WorldDifficulty.Average, int? gold = null)
    {
        WorldMap map = TestHelpers.SimpleMap(mapSize, mapSize, 'U');

        foreach (WorldPosition position in new[] { RivalPosition, RivalUpgradingPosition, HiddenPosition })
        {
            map = map.UpdateCellAt(position, cell => cell with { Terrain = WorldMapTerrain.Heretic });
        }

        map = map.UpdateCellAt(UnownedPosition, cell => cell with { Terrain = WorldMapTerrain.Neutral });

        ImmutableBitmap.Builder fog = new(ImmutableBitmap.Create(map.Width, map.Height, initialValue: true));
        fog.Clear(HiddenPosition.X, HiddenPosition.Y);

        WorldPlayer viewer = TestHelpers.SimplePlayer(Viewer, WorldRace.Undead, map) with { FogOfWar = fog.ToImmutable() };

        if (gold is { } amount)
        {
            viewer = viewer with { Resources = viewer.Resources with { Gold = amount } };
        }
        WorldPlayer rival = TestHelpers.SimplePlayer(Rival, WorldRace.Heretic, map);

        return new TestWorldEngineBuilder()
            .WithMap(map)
            .WithDifficulty(difficulty)
            .WithDefinition(TestHelpers.SimpleLord(viewer.LordId, viewer.Race, LordCategory.Warrior))
            .WithDefinition(TestHelpers.SimpleLord(rival.LordId, rival.Race, LordCategory.Warrior))
            .WithPlayer(viewer)
            .WithPlayer(rival)
            .WithResourceNode(Node("idle", IdlePosition, WorldResourceType.Gold, 3))
            .WithResourceNode(Node("upgrading", UpgradingPosition, WorldResourceType.Gold, 2, new WorldResourceNodeUpgrade(Viewer, 3, 1, 3, Paused: false)))
            .WithResourceNode(Node("paused", PausedPosition, WorldResourceType.LifeMana, 1, new WorldResourceNodeUpgrade(Rival, 2, 1, 2, Paused: false)))
            .WithResourceNode(Node("rival", RivalPosition, WorldResourceType.Gold, 4))
            .WithResourceNode(Node("rival-upgrading", RivalUpgradingPosition, WorldResourceType.InfernalMana, 1, new WorldResourceNodeUpgrade(Rival, 2, 0, 2, Paused: false)))
            .WithResourceNode(Node("unowned", UnownedPosition, WorldResourceType.RuneMana, 2))
            .WithResourceNode(Node("hidden", HiddenPosition, WorldResourceType.Gold, 1))
            .Build();
    }

    private static WorldResourceNode Node(string id, WorldPosition position, WorldResourceType type, int level, WorldResourceNodeUpgrade? upgrade = null)
    {
        return new WorldResourceNode(new WorldResourceNodeId(id), position, type, AiPriority: 1) { Level = level, Upgrade = upgrade };
    }

    private static Dictionary<string, WorldGetFinancesOverviewCommand.Mine> Rows(WorldGetFinancesOverviewCommand.Result result)
    {
        return result.Mines.ToDictionary(mine => mine.NodeId.Value);
    }

    [Test]
    public void OwnedOnlyTest()
    {
        WorldGetFinancesOverviewCommand.Result result = Build().CheckCommand(new WorldGetFinancesOverviewCommand(), []);
        Dictionary<string, WorldGetFinancesOverviewCommand.Mine> rows = Rows(result);

        Assert.That(rows.Keys, Is.EquivalentTo(new[] { "idle", "upgrading", "paused" }));
        Assert.That(result.HasLevels, Is.True);
        Assert.That(rows["idle"], Is.EqualTo(new WorldGetFinancesOverviewCommand.Mine(
            new WorldResourceNodeId("idle"), IdlePosition, WorldResourceType.Gold, Viewer, Level: 3, MaxLevel: 5, Income: 150) { IsOwn = true }
            with { NextUpgradeCost = rows["idle"].NextUpgradeCost, NextUpgradeTurns = rows["idle"].NextUpgradeTurns, UpgradeError = rows["idle"].UpgradeError }));
    }

    [Test]
    public void UpgradingEarnsNothingTest()
    {
        WorldGetFinancesOverviewCommand.Mine row = Rows(Build().CheckCommand(new WorldGetFinancesOverviewCommand(), []))["upgrading"];

        Assert.That(row.Level, Is.EqualTo(2));
        Assert.That(row.Income, Is.EqualTo(0));
        Assert.That(row.Upgrade, Is.EqualTo(new WorldResourceNodeUpgrade(Viewer, 3, 1, 3, Paused: false)));
        Assert.That(row.ResumeCost, Is.Null);
    }

    [Test]
    public void CapturedUpgradeIsPausedTest()
    {
        WorldGetFinancesOverviewCommand.Mine row = Rows(Build().CheckCommand(new WorldGetFinancesOverviewCommand(), []))["paused"];

        // The rival paid for it, the land is ours now: paused, the mine works at level 1, half of 500 gold resumes it.
        Assert.That(row.Upgrade, Is.EqualTo(new WorldResourceNodeUpgrade(Rival, 2, 1, 2, Paused: true)));
        Assert.That(row.Income, Is.EqualTo(50));
        Assert.That(row.ResumeCost, Is.EqualTo(250));
    }

    [Test]
    public void IncludeVisibleTest()
    {
        WorldGetFinancesOverviewCommand.Result result = Build().CheckCommand(new WorldGetFinancesOverviewCommand { IncludeVisible = true }, []);
        Dictionary<string, WorldGetFinancesOverviewCommand.Mine> rows = Rows(result);

        Assert.That(rows.Keys, Is.EquivalentTo(new[] { "idle", "upgrading", "paused", "rival", "rival-upgrading", "unowned" }), "The mine on the unexplored tile stays out.");
        Assert.That(rows["rival"], Is.EqualTo(new WorldGetFinancesOverviewCommand.Mine(
            new WorldResourceNodeId("rival"), RivalPosition, WorldResourceType.Gold, Rival, Level: 4, MaxLevel: 5, Income: 200)));
        Assert.That(rows["rival-upgrading"].Upgrade, Is.Null, "Other players' upgrades stay hidden.");
        Assert.That(rows["rival-upgrading"].IsOwn, Is.False);
        Assert.That(rows["unowned"], Is.EqualTo(new WorldGetFinancesOverviewCommand.Mine(
            new WorldResourceNodeId("unowned"), UnownedPosition, WorldResourceType.RuneMana, null, Level: 2, MaxLevel: 5, Income: 100)));
    }

    [Test]
    public void TotalsCountOwnMinesOnlyTest()
    {
        WorldEngine engine = Build();
        WorldGetFinancesOverviewCommand.Result owned = engine.CheckCommand(new WorldGetFinancesOverviewCommand(), []);
        WorldGetFinancesOverviewCommand.Result all = engine.CheckCommand(new WorldGetFinancesOverviewCommand { IncludeVisible = true }, []);
        WorldGetPlayerInfoCommand.Result income = engine.CheckCommand(new WorldGetPlayerInfoCommand(Viewer), []);

        Assert.That(owned.Totals, Is.EqualTo(new WorldResourceSet(150, 0, 0, 50, 0, 0)));
        Assert.That(all.Totals, Is.EqualTo(owned.Totals));
        Assert.That(owned.Totals, Is.EqualTo(income.ResourceNodesIncome), "Same numbers as the income screen's mine column.");
    }

    [Test]
    public void DifficultyScalesRowsAndTotalsTest()
    {
        WorldEngine engine = Build(difficulty: WorldDifficulty.Easy);
        WorldGetFinancesOverviewCommand.Result result = engine.CheckCommand(new WorldGetFinancesOverviewCommand(), []);
        WorldGetPlayerInfoCommand.Result income = engine.CheckCommand(new WorldGetPlayerInfoCommand(Viewer), []);

        Assert.That(Rows(result)["idle"].Income, Is.EqualTo(195));
        Assert.That(result.Totals, Is.EqualTo(income.ResourceNodesIncome));
        Assert.That(result.Totals.Gold, Is.EqualTo(Rows(result).Values.Where(row => row.ResourceType == WorldResourceType.Gold).Sum(row => row.Income)));
    }

    [Test]
    public void ClassicMapTest()
    {
        WorldEngine engine = Build(mapSize: LargeMapRules.MaxClassicMapSize);
        WorldGetFinancesOverviewCommand.Result result = engine.CheckCommand(new WorldGetFinancesOverviewCommand(), []);
        Dictionary<string, WorldGetFinancesOverviewCommand.Mine> rows = Rows(result);

        Assert.That(result.HasLevels, Is.False);
        Assert.That(rows.Values.Select(row => (row.Level, row.MaxLevel, row.Income, row.Upgrade)), Is.All.EqualTo((1, 1, 50, (WorldResourceNodeUpgrade?)null)),
            "Classic maps: every mine level 1 at the game's base income, no upgrades.");
        Assert.That(result.Totals, Is.EqualTo(engine.CheckCommand(new WorldGetPlayerInfoCommand(Viewer), []).ResourceNodesIncome));
    }

    [Test]
    public void RivalTurnListsRivalMinesTest()
    {
        WorldEngine engine = Build();
        _ = engine.DispatchCommand(new WorldEndTurnCommand(), dryRun: false);

        WorldGetFinancesOverviewCommand.Result result = engine.CheckCommand(new WorldGetFinancesOverviewCommand(), []);

        Assert.That(Rows(result).Keys, Is.EquivalentTo(new[] { "rival", "rival-upgrading", "hidden" }), "The query lists the current player's mines.");
        Assert.That(Rows(result)["rival-upgrading"].Upgrade?.Paused, Is.False);
    }

    // Phase 2 (the row's Upgrade button): next cost, turns and the upgrade error, like the mine popup, own mines only.
    [TestCase(9000, null, null)]
    [TestCase(100, WorldCommandError.InsufficientResources, WorldCommandError.InsufficientResources)]
    public void UpgradeFieldsTest(int gold, WorldCommandError? idleError, WorldCommandError? pausedError)
    {
        WorldEngine engine = Build(gold: gold);
        Dictionary<string, WorldGetFinancesOverviewCommand.Mine> rows = Rows(engine.CheckCommand(new WorldGetFinancesOverviewCommand { IncludeVisible = true }, []));
        WorldGetResourceNodeInfoCommand.Result popup = engine.CheckCommand(new WorldGetResourceNodeInfoCommand(Viewer, IdlePosition), []);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((rows["idle"].NextUpgradeCost, rows["idle"].NextUpgradeTurns, rows["idle"].UpgradeError),
                Is.EqualTo((MineUpgradeCalculator.DefaultUpgradeCost[2], MineUpgradeCalculator.DefaultUpgradeTurns[2], idleError)), "Level 3 -> 4.");
            Assert.That((rows["idle"].NextUpgradeCost, rows["idle"].NextUpgradeTurns, rows["idle"].UpgradeError),
                Is.EqualTo((popup.NextUpgradeCost, popup.NextUpgradeTurns, popup.UpgradeError)), "Same numbers as the mine popup.");
            Assert.That((rows["upgrading"].NextUpgradeCost, rows["upgrading"].UpgradeError), Is.EqualTo(((int?)null, (WorldCommandError?)WorldCommandError.ResourceNodeAlreadyUpgrading)));
            Assert.That((rows["paused"].NextUpgradeCost, rows["paused"].UpgradeError), Is.EqualTo(((int?)null, pausedError)), "Resume 250 gold.");

            foreach (string id in new[] { "rival", "rival-upgrading", "unowned" })
            {
                Assert.That((rows[id].NextUpgradeCost, rows[id].NextUpgradeTurns, rows[id].UpgradeError), Is.EqualTo(((int?)null, (int?)null, (WorldCommandError?)null)), id);
            }
        }
    }

    [Test]
    public void ClassicMapHasNoUpgradeFieldsTest()
    {
        Dictionary<string, WorldGetFinancesOverviewCommand.Mine> classic = Rows(Build(mapSize: LargeMapRules.MaxClassicMapSize, gold: 9000).CheckCommand(new WorldGetFinancesOverviewCommand(), []));

        Assert.That(classic.Values.Select(row => (row.NextUpgradeCost, row.UpgradeError)), Is.All.EqualTo(((int?)null, (WorldCommandError?)null)), "Classic maps: nothing to upgrade.");
    }
}
