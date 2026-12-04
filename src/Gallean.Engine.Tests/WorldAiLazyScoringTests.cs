using Gallean.Common;

namespace Gallean.Engine.Tests;

// Gallean Upgrade (AI speed): move targets are ranked by their score with the battle estimate flags assumed passing, and
// the estimates run only in rank order (WorldAiPlanner.MoveAction.LazyScoring.cs). The ranking must equal upstream's
// eager "score all, drop zeros, stable sort" on every input, ties included.
[NonParallelizable]
public sealed class WorldAiLazyScoringTests
{
    private sealed record Item(int Index, int Score, bool First, bool Passes);

    [Test]
    public void RankEqualsEagerOnRandomFixturesTest()
    {
        Random random = new(12345);

        for (int fixture = 0; fixture < 2000; fixture++)
        {
            int count = random.Next(0, 30);
            int scoreRange = random.Next(1, 6); // few distinct scores = many ties
            List<Item> items = [];

            for (int index = 0; index < count; index++)
            {
                items.Add(new Item(index, random.Next(1, scoreRange + 1) * 100, random.Next(4) == 0, random.Next(3) != 0));
            }

            foreach (bool committed in new[] { false, true })
            {
                Func<Item, bool>? first = committed ? item => item.First : null;
                List<Item> eager = committed
                    ? [.. items.Where(item => item.Passes).OrderByDescending(item => item.First).ThenByDescending(item => item.Score)]
                    : [.. items.Where(item => item.Passes).OrderByDescending(item => item.Score)];
                List<Item> lazy = [.. WorldAiLazyRanking.Rank(items, item => item.Score, first, item => item.Passes)];

                Assert.That(lazy, Is.EqualTo(eager), $"fixture {fixture}, committed {committed}");
            }
        }
    }

    [Test]
    public void RankChecksOnlyUntilConsumerStopsTest()
    {
        // Scores 300, 500, 500, 100: rank order is 1, 2, 0, 3. Item 1 fails, item 2 passes: taking the first result
        // checks exactly items 1 and 2.
        List<Item> items = [new(0, 300, false, true), new(1, 500, false, false), new(2, 500, false, true), new(3, 100, false, true)];
        List<int> checkedItems = [];

        Item? best = WorldAiLazyRanking.Rank(items, item => item.Score, null, item =>
        {
            checkedItems.Add(item.Index);
            return item.Passes;
        }).FirstOrDefault();

        Assert.That(best?.Index, Is.EqualTo(2));
        Assert.That(checkedItems, Is.EqualTo([1, 2]));
    }

    [TestCase(WorldDifficulty.Hard, false, 6, 11, 0)]
    [TestCase(WorldDifficulty.Hard, false, 6, 2, 10)]
    [TestCase(WorldDifficulty.Hard, true, 6, 2, 10)]
    [TestCase(WorldDifficulty.Average, false, 6, 2, 10)]
    [TestCase(WorldDifficulty.VeryHard, true, 8, 11, 0)]
    public void LazyScoringMatchesEagerInGameTest(WorldDifficulty difficulty, bool berserk, int start, int strongAt, int weakAt)
    {
        // A strong and a weak neutral army (the battle estimate refuses the strong one), plus two equal weak armies at
        // the same distance (a tie): every scoring during the turn is checked against upstream's eager scoring.
        long before = WorldAiPlanner.LazyTargetScoringChecks;
        bool saved = WorldAiPlanner.VerifyLazyTargetScoring;
        IReadOnlyList<string> verified;

        try
        {
            WorldAiPlanner.VerifyLazyTargetScoring = true;
            verified = PlayTurns(difficulty, berserk, start, strongAt, weakAt);
        }
        finally
        {
            WorldAiPlanner.VerifyLazyTargetScoring = saved;
        }

        Assert.That(WorldAiPlanner.LazyTargetScoringChecks, Is.GreaterThan(before));
        Assert.That(verified, Is.EqualTo(PlayTurns(difficulty, berserk, start, strongAt, weakAt)));
    }

    private static List<string> PlayTurns(WorldDifficulty difficulty, bool berserk, int start, int strongAt, int weakAt)
    {
        WorldMap map = TestHelpers.SimpleMap(12, 3);

        UnitDefinition main = TestHelpers.SimpleLeaderDefinition(
            TestHelpers.SimpleUnitDefinition("main", maxHitpoints: 100, initiative: 50, damage: 5), movementPoints: 6, leadership: 6);
        UnitDefinition strong = TestHelpers.SimpleLeaderDefinition(
            TestHelpers.SimpleUnitDefinition("strong", maxHitpoints: 60, initiative: 60, damage: 10), movementPoints: 6, leadership: 6);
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
            .WithStack(Stack("Main", player.Id, new WorldPosition(start, 1), main, 100, 6) with { Order = order })
            .WithStack(Stack("Strong", neutral.Id, new WorldPosition(strongAt, 1), strong, 60, 0) with { Order = WorldStackOrder.Stand.Instance })
            .WithStack(Stack("Weak", neutral.Id, new WorldPosition(weakAt, 1), weak, 10, 0) with { Order = WorldStackOrder.Stand.Instance })
            .WithStack(Stack("TieA", neutral.Id, new WorldPosition(start - 3, 0), weak, 10, 0) with { Order = WorldStackOrder.Stand.Instance })
            .WithStack(Stack("TieB", neutral.Id, new WorldPosition(start - 3, 2), weak, 10, 0) with { Order = WorldStackOrder.Stand.Instance })
            .BuildSession();

        _ = session.World.DispatchCommand(new WorldStartGameCommand());

        TestWorldAiRunner runner = new(session, engine);
        List<string> trace = [];

        for (int turn = 0; turn < 4; turn++)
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
