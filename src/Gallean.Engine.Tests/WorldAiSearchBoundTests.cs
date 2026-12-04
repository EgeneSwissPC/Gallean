using Gallean.Common;

namespace Gallean.Engine.Tests;

// Gallean Upgrade (AI speed): decisions whose path search stops early (the cheapest fortification that reinforces, the
// cheapest target of an ordered move) or whose explore frontier is ranked by cost before the full checks must be the
// ones a full search and a scan of every cell give.
public sealed class WorldAiSearchBoundTests
{
    private static readonly UnitDefinition LeaderDefinition = TestHelpers.SimpleLeaderDefinition(
        TestHelpers.SimpleUnitDefinition("leader", maxHitpoints: 100, initiative: 50, damage: 10),
        movementPoints: 6, leadership: 3);

    private static readonly UnitDefinition SoldierDefinition = TestHelpers.SimpleUnitDefinition("soldier", maxHitpoints: 100, initiative: 40, damage: 10);

    private static readonly UnitDefinition MonsterDefinition = TestHelpers.SimpleLeaderDefinition(
        TestHelpers.SimpleUnitDefinition("monster", maxHitpoints: 5000, initiative: 90, damage: 500),
        movementPoints: 6, leadership: 3);

    [Test]
    public void ReinforceSkipsNearerFortificationsTest()
    {
        // The nearest fortification has nobody to give, the next one is taken by another army, so the third one is the
        // cheapest that reinforces, ahead of a fourth even farther away.
        (WorldState State, IEngineContext Context) world = BuildReinforceState(
            ("near", new WorldPosition(8, 6), Soldiers: 0),
            ("occupied", new WorldPosition(16, 6), Soldiers: 1),
            ("far", new WorldPosition(24, 6), Soldiers: 1),
            ("farthest", new WorldPosition(32, 6), Soldiers: 1));

        WorldStackOrder order = DecideOrder(world);

        Assert.That(order, Is.EqualTo(new WorldStackOrder.Reinforce(new WorldFortificationId("far"))));
    }

    [Test]
    public void ReinforceNearestOfSeveralTest()
    {
        // With several fortifications that reinforce, the cheapest one wins (the search stops there).
        (WorldState State, IEngineContext Context) world = BuildReinforceState(
            ("near", new WorldPosition(8, 6), Soldiers: 1),
            ("far", new WorldPosition(24, 6), Soldiers: 1));

        Assert.That(DecideOrder(world), Is.EqualTo(new WorldStackOrder.Reinforce(new WorldFortificationId("near"))));
    }

    [Test]
    public void ReinforceFallbackTest()
    {
        // No fortification reinforces: the army keeps the Normal order, or reinforces where it stands when that is its own.
        (WorldState State, IEngineContext Context) world = BuildReinforceState(
            ("near", new WorldPosition(8, 6), Soldiers: 0),
            ("far", new WorldPosition(24, 6), Soldiers: 0));

        Assert.That(DecideOrder(world), Is.EqualTo(WorldStackOrder.Normal.Instance));

        WorldStack stack = world.State.Stacks[new WorldStackId("Stack1")];
        WorldState inFortification = world.State with
        {
            Stacks = world.State.Stacks.SetItem(stack.Id, stack with { Position = new WorldPosition(8, 6) })
        };

        Assert.That(DecideOrder((inFortification, world.Context)), Is.EqualTo(new WorldStackOrder.Reinforce(new WorldFortificationId("near"))));
    }

    [Test]
    public void ExploreFrontierTieTest()
    {
        // Columns 0-9 are explored. (9,1), (9,2) and (9,3) see three hidden cells at the same cost: the first in row
        // order is the frontier, as with a scan of every cell.
        (WorldState state, IEngineContext context) = BuildExploreState(enemyAt: null);

        Assert.That(DecideExploreTarget(state, context), Is.EqualTo(new WorldPosition(9, 1)));
    }

    [Test]
    public void ExploreFrontierSkipsBattleTest()
    {
        // An enemy army stands on the best-ranked frontier cell (9,1). Its cell and the cell next to it (9,2) end in a
        // battle. Since upstream 0.20 the AI first plans with battle-avoiding paths, which reach (9,3) around the army,
        // so (9,3) is the frontier (before, its direct path passed beside the army and (9,4) won).
        (WorldState state, IEngineContext context) = BuildExploreState(enemyAt: new WorldPosition(9, 1));

        Assert.That(DecideExploreTarget(state, context), Is.EqualTo(new WorldPosition(9, 3)));
    }

    private static WorldStackOrder DecideOrder((WorldState State, IEngineContext Context) world)
    {
        (WorldState state, IEngineContext context) = world;
        WorldAiOrderPlanner planner = new(new WorldAiContext(context, NullWorldAiTrace.Instance));

        return planner.Decide(state, state.Stacks[new WorldStackId("Stack1")], WorldStackOrder.Normal.Instance);
    }

    private static (WorldState State, IEngineContext Context) BuildReinforceState(params (string Id, WorldPosition Position, int Soldiers)[] fortifications)
    {
        WorldMap map = TestHelpers.SimpleMap(40, 10);
        WorldPlayer aiPlayer = TestHelpers.SimplePlayer(new WorldPlayerId(1), WorldRace.Undead, map) with { IsAi = true };
        WorldPlayer humanPlayer = TestHelpers.SimplePlayer(new WorldPlayerId(2), WorldRace.Heretic, map);

        TestWorldEngineBuilder builder = new TestWorldEngineBuilder()
            .WithSubrace(TestHelpers.NeutralSubrace)
            .WithMap(map)
            .WithDefinition(LeaderDefinition)
            .WithDefinition(SoldierDefinition)
            .WithDefinition(TestHelpers.SimpleLord(aiPlayer.LordId, aiPlayer.Race, LordCategory.Warrior))
            .WithPlayer(aiPlayer)
            .WithDefinition(TestHelpers.SimpleLord(humanPlayer.LordId, humanPlayer.Race, LordCategory.Warrior))
            .WithPlayer(humanPlayer)
            .WithStack(LeaderStack("Stack1", aiPlayer.Id, new WorldPosition(0, 8)));

        foreach ((string id, WorldPosition position, int soldiers) in fortifications)
        {
            UnitGrid<WorldUnit>.Builder garrison = new();

            if (soldiers > 0)
            {
                garrison.Place(TestHelpers.SimpleUnit(new WorldUnitId($"{id}-soldier"), SoldierDefinition), GridPosition.FrontBottom, false);
            }

            builder.WithCapital(TestHelpers.SimpleCapital(new WorldFortificationId(id), aiPlayer.Id, position, garrison.Build()));

            if (id == "occupied")
            {
                builder.WithStack(LeaderStack("Guest", aiPlayer.Id, position));
            }
        }

        (WorldEngine engine, IEngineContext context) = builder.BuildEngineWithContext();

        return (engine.State, context);
    }

    private static WorldStack LeaderStack(string id, WorldPlayerId ownerId, WorldPosition position)
    {
        return TestHelpers.SimpleStack(
            new WorldStackId(id),
            ownerId,
            position,
            new UnitGrid<WorldUnit>.Builder()
                .Place(TestHelpers.SimpleUnit(new WorldUnitId($"{id}-leader"), LeaderDefinition), GridPosition.FrontBottom, false)
                .Build(),
            movementPoints: 6);
    }

    private static (WorldState State, IEngineContext Context) BuildExploreState(WorldPosition? enemyAt)
    {
        WorldMap map = TestHelpers.SimpleMap(20, 5);
        string explored = "..........??????????";
        WorldPlayer aiPlayer = TestHelpers.SimplePlayer(new WorldPlayerId(1), WorldRace.Undead, map) with
        {
            IsAi = true,
            FogOfWar = TestHelpers.BuildFogOfWar([explored, explored, explored, explored, explored])
        };
        WorldPlayer humanPlayer = TestHelpers.SimplePlayer(new WorldPlayerId(2), WorldRace.Heretic, map);

        TestWorldEngineBuilder builder = new TestWorldEngineBuilder()
            .WithSubrace(TestHelpers.NeutralSubrace)
            .WithMap(map)
            .WithDefinition(LeaderDefinition)
            .WithDefinition(MonsterDefinition)
            .WithDefinition(TestHelpers.SimpleLord(aiPlayer.LordId, aiPlayer.Race, LordCategory.Warrior))
            .WithPlayer(aiPlayer)
            .WithDefinition(TestHelpers.SimpleLord(humanPlayer.LordId, humanPlayer.Race, LordCategory.Warrior))
            .WithPlayer(humanPlayer)
            // An explicit explore order: since upstream 0.20 an army on a Normal order also weighs the threat of enemy
            // armies (upstream skips a frontier the enemy could reach); these tests check the frontier ranking only.
            .WithStack(LeaderStack("Stack1", aiPlayer.Id, new WorldPosition(0, 2)) with { Order = WorldStackOrder.Explore.Instance });

        if (enemyAt is not null)
        {
            builder.WithStack(TestHelpers.SimpleStack(
                new WorldStackId("Enemy"),
                humanPlayer.Id,
                enemyAt.Value,
                new UnitGrid<WorldUnit>.Builder()
                    .Place(TestHelpers.SimpleUnit(new WorldUnitId("monster"), MonsterDefinition), GridPosition.FrontBottom, false)
                    .Build(),
                movementPoints: 0));
        }

        (WorldEngine engine, IEngineContext context) = builder.BuildEngineWithContext();

        return (engine.State, context);
    }

    private static WorldPosition? DecideExploreTarget(WorldState state, IEngineContext context)
    {
        WorldStackId stackId = new("Stack1");
        WorldAiMemory memory = new WorldAiMemory(new WorldAiTurnMemory(1, new WorldPlayerId(1), 0, 0, 0, []))
            .WithStackMemory(stackId, new WorldAiStackMemory(WorldStackOrder.Explore.Instance, null));
        MovePlanTrace trace = new();
        WorldAiPlanner planner = new(new WorldAiContext(context, trace));

        planner.DecideStackAction(state, stackId, memory);

        WorldAiActionPlan plan = trace.MovePlan ?? throw new AssertionException("The move action made no plan.");

        return (plan.Memory.GetStackMemory(state.Stacks[stackId]).Target as WorldAiTarget.Location)?.Position;
    }

    private sealed class MovePlanTrace : IWorldAiTrace
    {
        public WorldAiActionPlan? MovePlan { get; private set; }

        public void EvaluateEconomyAction(WorldPlayerId playerId, WorldAiPlanner.AbstractAction action, WorldAiActionPlan? plan)
        {
        }

        public void EvaluateStackAction(WorldStack stack, WorldAiPlanner.AbstractAction action, WorldAiActionPlan? plan)
        {
            if (action.GetType().Name == "MoveAction")
            {
                MovePlan = plan;
            }
        }

        public void SelectEconomyAction(WorldPlayerId playerId, WorldAiPlanner.AbstractAction action, WorldAiActionPlan plan)
        {
        }

        public void SelectStackAction(WorldStack stack, WorldAiPlanner.AbstractAction action, WorldAiActionPlan plan)
        {
        }

        public void EstimateStackBattle(WorldStack stack, WorldPosition targetPosition, WorldPosition battlePosition, WorldAiEstimator.BattleEstimate battleEstimate, int score)
        {
        }

        public void SkipStackBattle(WorldStack stack, WorldPosition targetPosition, WorldPosition battlePosition, WorldAiEstimator.PowerEstimate powerEstimate)
        {
        }
    }
}
