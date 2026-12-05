using Gallean.Common;
using Gallean.Engine;
using Gallean.Engine.Tests;
using Gallean.Tests.Common;

namespace Gallean.Client.Tests;

// Gallean Upgrade: the army bar sorts by leader type, then level (high first), then experience (high first).
public sealed class WorldStackBarSortTests
{
    [Test]
    public void LeaderTypeLevelExperienceOrderTest()
    {
        WorldMap map = TestHelpers.SimpleMap(12, 12);
        WorldPlayer player = TestHelpers.SimplePlayer(new WorldPlayerId(1), WorldRace.Human, map);

        UnitDefinition Leader(string id, UnitLeaderCategory category) =>
            TestHelpers.SimpleLeaderDefinition(
                TestHelpers.SimpleUnitDefinition(id, maxHitpoints: 100, initiative: 50, damage: 10),
                movementPoints: 20, leadership: 3) with
            {
                LeaderCategory = category
            };

        UnitDefinition fighter = Leader("fighter", UnitLeaderCategory.Fighter);
        UnitDefinition explorer = Leader("explorer", UnitLeaderCategory.Explorer);
        UnitDefinition mage = Leader("mage", UnitLeaderCategory.Mage);
        UnitDefinition rod = Leader("rod", UnitLeaderCategory.Rod);
        UnitDefinition thief = Leader("thief", UnitLeaderCategory.Thief);
        IGameDefinitionProvider stackDefinitions = new TestGameDefinitionProviderBuilder()
            .AddUnit(fighter).AddUnit(explorer).AddUnit(mage).AddUnit(rod).AddUnit(thief)
            .Build();

        // Stack IDs are chosen so that the old order (level, then ID) would differ from the new one.
        (string Id, UnitDefinition Definition, int Level, int Experience)[] armies =
        [
            ("A", thief, 9, 0),
            ("B", mage, 2, 10),
            ("C", fighter, 3, 5),
            ("D", rod, 1, 0),
            ("E", fighter, 3, 40),
            ("F", explorer, 4, 0),
            ("G", mage, 2, 90),
            ("H", fighter, 7, 0),
            ("I", mage, 5, 0)
        ];

        TestWorldEngineBuilder builder = new TestWorldEngineBuilder()
            .WithMap(map)
            .WithDefinition(fighter).WithDefinition(explorer).WithDefinition(mage).WithDefinition(rod).WithDefinition(thief)
            .WithDefinition(TestHelpers.SimpleLord(player.LordId, player.Race, LordCategory.Warrior))
            .WithPlayer(player)
            .WithSubrace(TestHelpers.NeutralSubrace);

        foreach (UnitDefinition definition in new[] { fighter, explorer, mage, rod, thief })
        {
            builder = builder.WithUnitDynamicUpgrade(new UnitDynamicUpgradeDefinition(
                definition.Id,
                UpgradeChangeLevel: 10,
                UnitDynamicUpgrade.Empty,
                UnitDynamicUpgrade.Empty));
        }

        int x = 1;

        foreach ((string id, UnitDefinition definition, int level, int experience) in armies)
        {
            WorldUnit leader = new(new WorldUnitId($"leader-{id}"), definition.Id, 100, experience, level, [], null, false);
            builder = builder.WithStack(TestHelpers.SimpleStack(
                new WorldStackId(id),
                player.Id,
                new WorldPosition(x, 5),
                TestHelpers.StackUnitGrid(stackDefinitions, [(leader, GridPosition.FrontBottom)]),
                movementPoints: 20));
            x++;
        }

        (GameSession session, _) = builder.BuildSession();

        GameModel gameModel = new(session, TestGameTextProvider.Instance, NullLog.Instance, SynchronousTaskScheduler.Instance);
        GameViewModel gameViewModel = new TestGameViewModelBuilder().Build();
        WorldScreenViewModel world = new(gameModel, gameViewModel, new RandomProvider(0));
        gameViewModel.ShowScreen(world);
        world.CompleteGameStart();

        // Fighters (H 7, E 3/40xp, C 3/5xp), explorer F, mages (I 5, G 2/90xp, B 2/10xp), rod D, thief A.
        Assert.That(
            world.StackItems.Select(item => item.StackId.Value),
            Is.EqualTo(new[] { "H", "E", "C", "F", "I", "G", "B", "D", "A" }));
    }
}
