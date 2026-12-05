using Gallean.Common;

namespace Gallean.Engine.Tests;

// Gallean Upgrade (AI speed): the avoid-battles planning shortcuts must give exactly what the code they replace gives
// (WorldAiSpeedupVerification lists them). The in-game tests run whole AI turns with the verify switch on, which
// recomputes every shortcut the original way and throws on a difference.
[NonParallelizable]
public sealed class WorldAiAvoidSpeedupTests
{
    [Test]
    public void NearInterceptingIsTheDilatedBitmapTest()
    {
        Random random = new(4242);

        for (int fixture = 0; fixture < 300; fixture++)
        {
            int width = random.Next(1, 70);
            int height = random.Next(1, 20);
            ImmutableBitmap.Builder builder = ImmutableBitmap.Create(width, height).ToBuilder();
            int count = random.Next(0, 12);

            for (int i = 0; i < count; i++)
            {
                builder.Set(random.Next(width), random.Next(height));
            }

            ImmutableBitmap cells = builder.ToImmutable();
            ImmutableBitmap near = PathMapCalculator.GetNearIntercepting(cells);

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    bool expected = false;

                    for (int dy = -1; dy <= 1; dy++)
                    {
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = x + dx;
                            int ny = y + dy;
                            expected |= nx >= 0 && nx < width && ny >= 0 && ny < height && cells.Get(nx, ny);
                        }
                    }

                    Assert.That(near.Get(x, y), Is.EqualTo(expected), $"fixture {fixture}, cell {x},{y}");
                }
            }

            Assert.That(PathMapCalculator.GetNearIntercepting(cells), Is.SameAs(near));
        }
    }

    [Test]
    public void OpenSetPopsLikePriorityQueueTest()
    {
        Random random = new(777);
        PathMapCalculator.OpenSet openSet = new();

        for (int fixture = 0; fixture < 200; fixture++)
        {
            openSet.Clear();
            PriorityQueue<long, long> expected = new();

            for (int step = 0; step < 3000; step++)
            {
                if (random.Next(3) != 0)
                {
                    long item = ((long)random.Next(0, 50) << 32) + random.Next(0, 40);
                    openSet.Push(item);
                    expected.Enqueue(item, item);
                }
                else
                {
                    bool any = expected.TryDequeue(out long next, out _);
                    Assert.That(openSet.TryPop(out long popped), Is.EqualTo(any));

                    if (any)
                    {
                        Assert.That(popped, Is.EqualTo(next), $"fixture {fixture}, step {step}");
                    }
                }
            }

            while (expected.TryDequeue(out long next, out _))
            {
                Assert.That(openSet.TryPop(out long popped), Is.True);
                Assert.That(popped, Is.EqualTo(next));
            }

            Assert.That(openSet.TryPop(out _), Is.False);
        }
    }

    [TestCase(WorldDifficulty.Hard, false)]
    [TestCase(WorldDifficulty.Average, true)]
    [TestCase(WorldDifficulty.VeryHard, false)]
    public void VerifiedTurnsMatchTest(WorldDifficulty difficulty, bool berserk)
    {
        // Two own armies walking past neutral armies (intercepting cells next to their paths, water and forest for
        // different step costs): every shortcut taken during the turns is checked against the original computation.
        long before = WorldAiSpeedupVerification.Checks;
        bool saved = WorldAiSpeedupVerification.Enabled;
        IReadOnlyList<string> verified;

        try
        {
            WorldAiSpeedupVerification.Enabled = true;
            verified = PlayTurns(difficulty, berserk);
        }
        finally
        {
            WorldAiSpeedupVerification.Enabled = saved;
        }

        Assert.That(WorldAiSpeedupVerification.Checks, Is.GreaterThan(before));
        Assert.That(verified, Is.EqualTo(PlayTurns(difficulty, berserk)));
    }

    private static List<string> PlayTurns(WorldDifficulty difficulty, bool berserk)
    {
        WorldMap map = TestHelpers.SimpleMap(16, 6);
        map = map.UpdateCellAt(new WorldPosition(7, 2), cell => cell with { Feature = WorldMapFeature.Forest });
        map = map.UpdateCellAt(new WorldPosition(8, 3), cell => cell with { Feature = WorldMapFeature.Mountain });
        map = map.UpdateCellAt(new WorldPosition(9, 0), cell => cell with { Terrain = WorldMapTerrain.Water });

        UnitDefinition main = TestHelpers.SimpleLeaderDefinition(
            TestHelpers.SimpleUnitDefinition("main", maxHitpoints: 100, initiative: 50, damage: 5), movementPoints: 8, leadership: 6);
        UnitDefinition strong = TestHelpers.SimpleLeaderDefinition(
            TestHelpers.SimpleUnitDefinition("strong", maxHitpoints: 90, initiative: 60, damage: 30), movementPoints: 6, leadership: 6);
        UnitDefinition weak = TestHelpers.SimpleLeaderDefinition(
            TestHelpers.SimpleUnitDefinition("weak", maxHitpoints: 10, initiative: 10, damage: 1), movementPoints: 6, leadership: 6);

        WorldPlayer player = TestHelpers.SimplePlayer(new WorldPlayerId(1), WorldRace.Undead, map);
        WorldPlayer neutral = TestHelpers.SimplePlayer(new WorldPlayerId(2), WorldRace.Neutral, map);
        WorldCanonicalStackOrder order = berserk ? WorldStackOrder.Berserk.Instance : WorldStackOrder.Normal.Instance;

        (GameSession session, IEngineContext engine) = new TestWorldEngineBuilder()
            .WithMap(map)
            .WithDifficulty(difficulty)
            .WithDefinition(main)
            .WithDefinition(strong)
            .WithDefinition(weak)
            .WithDefinition(TestHelpers.SimpleLord(player.LordId, player.Race, LordCategory.Warrior))
            .WithPlayer(player)
            .WithDefinition(TestHelpers.SimpleLord(neutral.LordId, neutral.Race, LordCategory.Warrior))
            .WithPlayer(neutral)
            .WithSubrace(TestHelpers.NeutralSubrace)
            .WithStack(Stack("MainA", player.Id, new WorldPosition(1, 1), main, 100, 8) with { Order = order })
            .WithStack(Stack("MainB", player.Id, new WorldPosition(1, 4), main, 100, 8) with { Order = order })
            .WithStack(Stack("Strong", neutral.Id, new WorldPosition(6, 2), strong, 90, 0) with { Order = WorldStackOrder.Stand.Instance })
            .WithStack(Stack("StrongB", neutral.Id, new WorldPosition(10, 4), strong, 90, 0) with { Order = WorldStackOrder.Stand.Instance })
            .WithStack(Stack("Weak", neutral.Id, new WorldPosition(13, 1), weak, 10, 0) with { Order = WorldStackOrder.Stand.Instance })
            .WithStack(Stack("WeakB", neutral.Id, new WorldPosition(14, 5), weak, 10, 0) with { Order = WorldStackOrder.Stand.Instance })
            .BuildSession();

        _ = session.World.DispatchCommand(new WorldStartGameCommand());

        TestWorldAiRunner runner = new(session, engine);
        List<string> trace = [];

        for (int turn = 0; turn < 5; turn++)
        {
            trace.AddRange(TestWorldAiTraceFormatter.Format(runner.PlayTurn()));
        }

        trace.Add(string.Join(";", session.World.State.Stacks.Values.OrderBy(stack => stack.Id.Value).Select(stack => $"{stack.Id.Value}@{stack.Position}")));

        return trace;
    }

    private static WorldStack Stack(string id, WorldPlayerId ownerId, WorldPosition position, UnitDefinition unit, int hitpoints, int movementPoints)
    {
        return TestHelpers.SimpleStack(
            new WorldStackId(id),
            ownerId,
            position,
            new UnitGrid<WorldUnit>.Builder()
                .Place(TestHelpers.SimpleUnit(new WorldUnitId($"{id}-unit"), unit) with { Hitpoints = hitpoints }, GridPosition.FrontBottom, false)
                .Build(),
            movementPoints: movementPoints);
    }
}
