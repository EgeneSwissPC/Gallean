using System.Collections.Immutable;

namespace Gallean.Engine.Tests;

// Gallean Upgrade (AI speed): the threat estimate searches a human army's reach only up to its movement range
// (WorldAiEstimator.EnumerateReach, WorldPlan.GetMaxStepCost) instead of the whole map. The reachable cells must be
// exactly the ones the full search gives.
[NonParallelizable]
public sealed class WorldAiThreatSpeedupTests
{
    [Test]
    public void BoundedReachEqualsFullSearchTest()
    {
        Random random = new(8765);
        int nonTrivial = 0;

        for (int fixture = 0; fixture < 250; fixture++)
        {
            int width = random.Next(6, 40);
            int height = random.Next(3, 20);
            WorldMap map = RandomMap(random, width, height);
            WorldPosition start = new(random.Next(width), random.Next(height));
            map = map.UpdateCellAt(start, cell => cell with { Feature = WorldMapFeature.None });
            int movementPoints = random.Next(0, 31);

            UnitDefinition leader = TestHelpers.SimpleLeaderDefinition(
                TestHelpers.SimpleUnitDefinition("foe", maxHitpoints: 100, initiative: 50, damage: 50),
                movementPoints: movementPoints, leadership: 6);

            WorldPlayer ai = TestHelpers.SimplePlayer(new WorldPlayerId(1), WorldRace.Undead, map) with { IsAi = true };
            WorldPlayer human = TestHelpers.SimplePlayer(new WorldPlayerId(2), WorldRace.Heretic, map);
            WorldStack foe = TestHelpers.SimpleStack(
                new WorldStackId("Foe"),
                human.Id,
                start,
                new UnitGrid<WorldUnit>.Builder().Place(TestHelpers.SimpleUnit(new WorldUnitId("foeLeader"), leader), GridPosition.FrontBottom, false).Build(),
                movementPoints: movementPoints);

            (GameSession session, IEngineContext engine) = new TestWorldEngineBuilder()
                .WithMap(map)
                .WithDefinition(leader)
                .WithDefinition(TestHelpers.SimpleLord(ai.LordId, ai.Race, LordCategory.Warrior))
                .WithPlayer(ai)
                .WithDefinition(TestHelpers.SimpleLord(human.LordId, human.Race, LordCategory.Warrior))
                .WithPlayer(human)
                .WithSubrace(TestHelpers.NeutralSubrace)
                .WithStack(foe)
                .BuildSession();

            WorldState state = session.World.State;
            WorldStack stack = state.Stacks[foe.Id];
            WorldPlan plan = WorldPlan.For(state);
            WorldMovementCalculator.MovementProfile profile = WorldMovementCalculator.GetMovementProfile(stack, engine.Definitions);
            int maxMovementPoints = engine.UnitStats.GetWorldStackStats(stack).MaxMovementPoints;
            int maxCost = WorldAiEstimator.GetReachMaxCost(plan, profile, new GlobalVariables(), maxMovementPoints);

            ImmutableArray<WorldPosition> expected = plan.CalculatePathMapUncached(stack.Position, null, profile, null, new GlobalVariables())?.GetReachablePositions(maxMovementPoints) ?? [];
            ImmutableArray<WorldPosition> actual = plan.GetPathMap(stack.Position, null, profile, null, new GlobalVariables(), maxCost)?.GetReachablePositions(maxMovementPoints) ?? [];

            Assert.That(actual.ToHashSet().SetEquals(expected), Is.True, $"fixture {fixture}: {width}x{height}, start {start}, MP {maxMovementPoints}");
            Assert.That(actual.Length, Is.EqualTo(expected.Length), $"fixture {fixture}");

            if (expected.Length > 0 && expected.Length < width * height - 1)
            {
                nonTrivial++;
            }
        }

        // Most fixtures must reach some but not all cells, or the bound was never tested.
        Assert.That(nonTrivial, Is.GreaterThan(150));
    }

    [Test]
    public void GameTurnsWithVerificationTest()
    {
        // AI armies with the Normal order next to stronger human armies on mixed terrain: every threat estimate during
        // the turns also runs the full search (verify switch), and the turns play the same with the switch off.
        long before = WorldAiSpeedupVerification.Checks;
        bool saved = WorldAiSpeedupVerification.Enabled;
        List<string> verified;

        try
        {
            WorldAiSpeedupVerification.Enabled = true;
            verified = PlayTurns();
        }
        finally
        {
            WorldAiSpeedupVerification.Enabled = saved;
        }

        Assert.That(WorldAiSpeedupVerification.Checks, Is.GreaterThan(before));
        Assert.That(verified, Is.EqualTo(PlayTurns()));
    }

    private static List<string> PlayTurns()
    {
        WorldMap map = RandomMap(new Random(31), 30, 12);

        foreach (WorldPosition position in new[] { new WorldPosition(2, 2), new WorldPosition(2, 9), new WorldPosition(12, 5), new WorldPosition(20, 3), new WorldPosition(27, 10) })
        {
            map = map.UpdateCellAt(position, cell => cell with { Terrain = WorldMapTerrain.Neutral, Feature = WorldMapFeature.None });
        }

        UnitDefinition own = TestHelpers.SimpleLeaderDefinition(
            TestHelpers.SimpleUnitDefinition("own", maxHitpoints: 20, initiative: 50, damage: 5), movementPoints: 10, leadership: 6);
        UnitDefinition foe = TestHelpers.SimpleLeaderDefinition(
            TestHelpers.SimpleUnitDefinition("foe", maxHitpoints: 100, initiative: 60, damage: 50), movementPoints: 12, leadership: 6);

        WorldPlayer ai = TestHelpers.SimplePlayer(new WorldPlayerId(1), WorldRace.Undead, map) with { IsAi = true };
        WorldPlayer human = TestHelpers.SimplePlayer(new WorldPlayerId(2), WorldRace.Heretic, map);

        (GameSession session, IEngineContext engine) = new TestWorldEngineBuilder()
            .WithMap(map)
            .WithDefinition(own)
            .WithDefinition(foe)
            .WithDefinition(TestHelpers.SimpleLord(ai.LordId, ai.Race, LordCategory.Warrior))
            .WithPlayer(ai)
            .WithDefinition(TestHelpers.SimpleLord(human.LordId, human.Race, LordCategory.Warrior))
            .WithPlayer(human)
            .WithSubrace(TestHelpers.NeutralSubrace)
            .WithStack(Stack("OwnA", ai.Id, new WorldPosition(2, 2), own, 10))
            .WithStack(Stack("OwnB", ai.Id, new WorldPosition(2, 9), own, 10))
            .WithStack(Stack("FoeA", human.Id, new WorldPosition(12, 5), foe, 12))
            .WithStack(Stack("FoeB", human.Id, new WorldPosition(20, 3), foe, 12))
            .WithStack(Stack("FoeC", human.Id, new WorldPosition(27, 10), foe, 12))
            .BuildSession();

        _ = session.World.DispatchCommand(new WorldStartGameCommand());

        TestWorldAiRunner runner = new(session, engine);
        List<string> trace = [];

        for (int turn = 0; turn < 3; turn++)
        {
            trace.AddRange(TestWorldAiTraceFormatter.Format(runner.PlayTurn()));
        }

        trace.Add(string.Join(";", session.World.State.Stacks.Values.OrderBy(stack => stack.Id.Value).Select(stack => $"{stack.Id.Value}@{stack.Position}")));

        return trace;
    }

    private static WorldMap RandomMap(Random random, int width, int height)
    {
        WorldMap map = TestHelpers.SimpleMap(width, height);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int roll = random.Next(10);
                map = map.UpdateCellAt(new WorldPosition(x, y), cell => roll switch
                {
                    0 => cell with { Feature = WorldMapFeature.Mountain },
                    1 or 2 => cell with { Feature = WorldMapFeature.Forest },
                    3 => cell with { Feature = WorldMapFeature.Road },
                    4 => cell with { Terrain = WorldMapTerrain.Water },
                    _ => cell,
                });
            }
        }

        return map;
    }

    private static WorldStack Stack(string id, WorldPlayerId ownerId, WorldPosition position, UnitDefinition unit, int movementPoints)
    {
        return TestHelpers.SimpleStack(
            new WorldStackId(id),
            ownerId,
            position,
            new UnitGrid<WorldUnit>.Builder()
                .Place(TestHelpers.SimpleUnit(new WorldUnitId($"{id}-unit"), unit), GridPosition.FrontBottom, false)
                .Build(),
            movementPoints: movementPoints);
    }
}
