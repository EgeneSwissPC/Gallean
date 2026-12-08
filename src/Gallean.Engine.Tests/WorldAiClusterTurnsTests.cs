using Gallean.Entities.GameData;

namespace Gallean.Engine.Tests;

// Gallean Upgrade: clustered army turns (docs/ai-cluster-turns.md).
public sealed class WorldAiClusterTurnsTests
{
    private const int LargeSize = 256;

    private static readonly WorldAiProfile Clustered = WorldAiProfile.Classic with { ClusterTurns = true };

    // Two groups of armies per race, far apart on a large map (more than two armies' reach between the groups).
    private static readonly WorldPosition[] HumanArmies = [new(12, 10), new(16, 16), new(150, 20), new(156, 26)];
    private static readonly WorldPosition[] ElfArmies = [new(30, 150), new(36, 156), new(150, 150), new(156, 144)];

    private GlobalDatabase globalDb = null!;
    private CampaignDatabase campaignDb = null!;
    private IGameDefinitionProvider definitions = null!;
    private string mapsDirectory = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        globalDb = GlobalDatabaseLoader.Load(RiseOfTheElves.GlobalDatabasePath);
        campaignDb = CampaignDatabaseLoader.Load(RiseOfTheElves.CampaignDatabasePath);
        definitions = new GameDefinitionProvider(globalDb);
    }

    [SetUp]
    public void SetUp()
    {
        mapsDirectory = Path.Combine(Path.GetTempPath(), "gallean-cluster-turns-" + Guid.NewGuid().ToString("N"));
    }

    [TearDown]
    public void TearDown()
    {
        WorldAiClusterTurns.RunSerially = false;

        if (Directory.Exists(mapsDirectory))
        {
            Directory.Delete(mapsDirectory, recursive: true);
        }
    }

    [Test]
    public void ProfilesTest()
    {
        Assert.That(WorldAiProfile.Classic.ClusterTurns, Is.False);

        foreach (string id in new[] { AiPersonalities.ClassicPlusId, AiPersonalities.AggressiveId, AiPersonalities.BuilderId, AiPersonalities.ExpansionistId })
        {
            Assert.That(((ProfileWorldAiBrain)AiBrainRegistry.ResolveWorld(id)).Profile.ClusterTurns, Is.True, id);
        }

        DesignedWorldStage stage = DesignedWorldAi.FromClassic("custom:test", "Test").Stages[0];
        Assert.That(DesignedStageEvaluator.ToProfile(stage).ClusterTurns, Is.True);
    }

    // On the original maps (smaller than LargeSize) the knob changes nothing.
    [Test]
    public void SmallMapPlaysLikeBeforeTest()
    {
        List<string> classic = Play(WorldAiProfile.Classic, turns: 8, size: 48, small: true);
        List<string> clustered = Play(Clustered, turns: 8, size: 48, small: true, onEnd: turns => Assert.That(turns.RoundsPlanned, Is.Zero));

        Assert.That(classic.Count, Is.GreaterThan(20));
        Assert.That(clustered, Is.EqualTo(classic));
    }

    // Classic never takes the clustered path, also on large maps.
    [Test]
    public void ClassicDoesNotClusterTest()
    {
        List<string> classic = Play(WorldAiProfile.Classic, turns: 4, onEnd: turns => Assert.That(turns.RoundsPlanned, Is.Zero));

        Assert.That(classic.Count, Is.GreaterThan(10));
    }

    // Large map, armies in far apart groups: rounds are planned with several clusters, the armies move, and every
    // command handed to the game executes (Play asserts no error).
    [Test]
    public void ClustersPlayTest()
    {
        long roundCount = 0;
        long clusterCount = 0;
        List<string> clustered = Play(Clustered, turns: 8, onEnd: turns => (roundCount, clusterCount) = (turns.RoundsPlanned, turns.ClustersPlanned));

        Assert.That(roundCount, Is.GreaterThan(5));
        Assert.That(clusterCount, Is.GreaterThan(roundCount));
        Assert.That(clustered.Count(c => c.StartsWith("Move", StringComparison.Ordinal)), Is.GreaterThan(10));
    }

    // Clusters planned on other threads must not make the game depend on thread timing or the number of cores.
    [Test]
    public void DeterministicTest()
    {
        List<string> first = Play(Clustered, turns: 10);
        List<string> second = Play(Clustered, turns: 10);
        WorldAiClusterTurns.RunSerially = true;
        List<string> serial = Play(Clustered, turns: 10);
        WorldAiClusterTurns.RunSerially = false;
        // A traced run plans every cluster on the calling thread too.
        List<string> traced = Play(Clustered, turns: 10, traced: true);

        Assert.That(first.Count, Is.GreaterThan(20));
        Assert.That(second, Is.EqualTo(first));
        Assert.That(serial, Is.EqualTo(first));
        Assert.That(traced, Is.EqualTo(first));
    }

    // A cluster's run can't resolve battles: its sequence ends at the command that starts one.
    [Test]
    public void BattleEndsClusterSequenceTest()
    {
        int ended = 0;
        Play(Clustered, turns: 12, onStart: turns => turns.RoundPlanned = queued =>
        {
            foreach (WorldAiClusterTurns.QueuedCommand command in queued.Where(command => command.EndedSequence))
            {
                Assert.That(command.IsLast, Is.True);
                Assert.That(queued.SkipWhile(other => other != command).Skip(1).Any(other => other.Cluster == command.Cluster), Is.False);
                ended++;
            }
        });

        Assert.That(ended, Is.GreaterThan(0));
    }

    // When a handed-out command ends differently in the game than in its cluster's run, the rest of that cluster
    // is dropped (its armies plan again next round).
    [Test]
    public void ChangedOutcomeDropsClusterTest()
    {
        (GameSession session, IEngineContext context) = CreateGame();
        WorldAiController controller = new(context, Clustered);
        WorldAiClusterTurns turns = WorldAiClusterTurns.For(context);
        (WorldAiActionPlan plan, WorldAiMemory memory) = PlayUntil(session, controller, turns,
            plan => turns.LastTakenCluster is { } cluster && turns.Queued.FirstOrDefault()?.Cluster == cluster && plan.Command is WorldAiMoveStackCommand);
        int cluster = turns.LastTakenCluster!.Value;
        WorldStackId actor = ((WorldAiMoveStackCommand)plan.Command).StackId;
        Assert.That(session.World.DispatchCommand(plan.Command).Error, Is.Null);
        WorldState state = session.World.State;
        WorldStack stack = state.Stacks[actor];
        // The army ends with other movement points than its cluster expected.
        WorldState changed = state with { Stacks = state.Stacks.SetItem(actor, stack with { MovementPoints = stack.MovementPoints + 1 }) };
        long dropped = turns.ClustersDropped;

        WorldAiActionPlan next = controller.DecideAction(changed, memory);

        Assert.That(turns.ClustersDropped, Is.EqualTo(dropped + 1));
        Assert.That(turns.LastTakenCluster, Is.Not.EqualTo(cluster));
        Assert.That(next.Command.Execute(changed, context).Failed, Is.False);
    }

    // A queued command that no longer works on the real state is not handed out.
    [Test]
    public void FailingCommandIsDroppedTest()
    {
        (GameSession session, IEngineContext context) = CreateGame();
        WorldAiController controller = new(context, Clustered);
        WorldAiClusterTurns turns = WorldAiClusterTurns.For(context);
        (WorldAiActionPlan plan, WorldAiMemory memory) = PlayUntil(session, controller, turns,
            plan => turns.LastTakenCluster is { } cluster && turns.Queued.FirstOrDefault() is { } next && next.Cluster != cluster &&
                    next.Command is WorldAiMoveStackCommand);
        Assert.That(session.World.DispatchCommand(plan.Command).Error, Is.Null);
        WorldState state = session.World.State;
        WorldAiClusterTurns.QueuedCommand queued = turns.Queued[0];
        // The next cluster's army is gone, so its command fails.
        WorldState changed = state with { Stacks = state.Stacks.Remove(queued.Actor) };
        long dropped = turns.ClustersDropped;

        WorldAiActionPlan next = controller.DecideAction(changed, memory);

        Assert.That(turns.ClustersDropped, Is.EqualTo(dropped + 1));
        Assert.That(next.Command, Is.Not.SameAs(queued.Command));
        Assert.That(next.Command.Execute(changed, context).Failed, Is.False);
    }

    // Plays the AI (battles resolved) until the plan it just chose matches; returns that plan (not executed) and the
    // player's memory after it.
    private static (WorldAiActionPlan Plan, WorldAiMemory Memory) PlayUntil(GameSession session, WorldAiController controller, WorldAiClusterTurns turns, Func<WorldAiActionPlan, bool> match)
    {
        Dictionary<WorldPlayerId, WorldAiMemory> memories = [];

        for (int action = 0; action < 2000; action++)
        {
            WorldPlayerId playerId = session.World.State.TurnInfo.CurrentPlayerId;
            WorldAiActionPlan plan = controller.DecideAction(session.World.State, memories.GetValueOrDefault(playerId, WorldAiMemory.Empty));
            memories[playerId] = plan.Memory;

            if (match(plan))
            {
                return (plan, plan.Memory);
            }

            Assert.That(session.World.DispatchCommand(plan.Command).Error, Is.Null);

            while (session.Battle is not null)
            {
                Assert.That(session.Battle.DispatchCommand(new BattleAutoResolveCommand()).Error, Is.Null);
            }
        }

        Assert.Fail("No matching plan.");
        return default;
    }

    [Test]
    public void PartitionFarArmiesTest()
    {
        (GameSession session, IEngineContext context) = CreateGame();
        WorldState state = session.World.State;
        WorldPlayerId human = HumanId(state);
        List<WorldStack> armies = Armies(state, human);

        List<List<WorldStackId>> clusters = WorldAiClusters.Partition(state, human, WorldAiMemory.Empty, context);

        // The two near armies of each group share a cluster; the capital's garrison-free group and the far group don't.
        Assert.That(clusters.SelectMany(c => c), Is.EquivalentTo(armies.Select(a => a.Id)));
        Assert.That(clusters.Count, Is.EqualTo(2));
        Assert.That(clusters[0], Does.Contain(StackAt(armies, HumanArmies[0])).And.Contain(StackAt(armies, HumanArmies[1])));
        Assert.That(clusters[1], Does.Contain(StackAt(armies, HumanArmies[2])).And.Contain(StackAt(armies, HumanArmies[3])));
        // Clusters keep the army order (state.Stacks order) and are ordered by their first army.
        List<WorldStackId> order = [.. armies.Select(a => a.Id)];
        Assert.That(order.IndexOf(clusters[0][0]), Is.LessThan(order.IndexOf(clusters[1][0])));

        foreach (List<WorldStackId> cluster in clusters)
        {
            Assert.That(cluster, Is.EqualTo(cluster.OrderBy(order.IndexOf).ToList()));
        }
    }

    [Test]
    public void PartitionReachTest()
    {
        (GameSession session, IEngineContext context) = CreateGame();
        WorldState state = session.World.State;
        WorldPlayerId human = HumanId(state);
        WorldStack near = state.Stacks[StackAt(Armies(state, human), HumanArmies[0])];
        WorldStack far = state.Stacks[StackAt(Armies(state, human), HumanArmies[2])];
        // Only these two armies of the player, so no third army links them.
        state = state with { Stacks = state.Stacks.RemoveRange(Armies(state, human).Where(stack => stack.Id != near.Id && stack.Id != far.Id).Select(stack => stack.Id)) };
        int reach = WorldAiClusters.GetReach(near, context) + WorldAiClusters.GetReach(far, context) + WorldAiClusters.InteractionMargin;

        // Just within both armies' reach: one cluster; one tile further: two.
        WorldState touching = Move(state, far, new WorldPosition(near.Position.X + reach, near.Position.Y));
        WorldState apart = Move(state, far, new WorldPosition(near.Position.X + reach + 1, near.Position.Y));

        Assert.That(ClusterOf(touching, human, context, near.Id), Does.Contain(far.Id));
        Assert.That(ClusterOf(apart, human, context, near.Id), Does.Not.Contain(far.Id));

        // Without movement points the reach is the vision radius alone.
        WorldStack tired = near with { MovementPoints = 0 };
        Assert.That(WorldAiClusters.GetReach(tired, context), Is.EqualTo(WorldAiClusters.GetReach(near, context) - near.MovementPoints));
    }

    [Test]
    public void PartitionSharedTargetAndExhaustedTest()
    {
        (GameSession session, IEngineContext context) = CreateGame();
        WorldState state = session.World.State;
        WorldPlayerId human = HumanId(state);
        List<WorldStack> armies = Armies(state, human);
        WorldStackId a = StackAt(armies, HumanArmies[0]);
        WorldStackId b = StackAt(armies, HumanArmies[2]);
        WorldAiTarget target = new WorldAiTarget.Location(new WorldPosition(80, 80));
        WorldAiMemory memory = WorldAiMemory.Empty with
        {
            Stacks = WorldAiMemory.Empty.Stacks
                .SetItem(a, WorldAiStackMemory.Empty with { Target = target })
                .SetItem(b, WorldAiStackMemory.Empty with { Target = target })
        };

        // Far apart, but walking to the same target: one cluster.
        List<List<WorldStackId>> clusters = WorldAiClusters.Partition(state, human, memory, context);
        Assert.That(clusters.Count, Is.EqualTo(1));

        // Armies done for the turn are left out.
        WorldAiMemory exhausted = WorldAiMemory.Empty with { Turn = WorldAiMemory.Empty.Turn.WithStackExhausted(a) };
        Assert.That(WorldAiClusters.Partition(state, human, exhausted, context).SelectMany(c => c), Does.Not.Contain(a));
    }

    private static List<WorldStackId> ClusterOf(WorldState state, WorldPlayerId playerId, IEngineContext context, WorldStackId id)
    {
        return WorldAiClusters.Partition(state, playerId, WorldAiMemory.Empty, context).Single(cluster => cluster.Contains(id));
    }

    private static WorldState Move(WorldState state, WorldStack stack, WorldPosition position)
    {
        return state with { Stacks = state.Stacks.SetItem(stack.Id, stack with { Position = position }) };
    }

    private static WorldPlayerId HumanId(WorldState state)
    {
        return state.Players.Values.Single(player => player.Race == WorldRace.Human).Id;
    }

    private static List<WorldStack> Armies(WorldState state, WorldPlayerId playerId)
    {
        return [.. state.Stacks.Values.Where(stack => stack.OwnerId == playerId)];
    }

    private static WorldStackId StackAt(List<WorldStack> armies, WorldPosition position)
    {
        return armies.Single(stack => stack.Position == position).Id;
    }

    private List<string> Play(WorldAiProfile profile, int turns, bool traced = false, int size = LargeSize, bool small = false, Action<WorldAiClusterTurns>? onEnd = null, Action<WorldAiClusterTurns>? onStart = null)
    {
        (GameSession session, IEngineContext context) = CreateGame(size, small);
        WorldAiController controller = new(context, profile);
        onStart?.Invoke(WorldAiClusterTurns.For(context));
        Dictionary<WorldPlayerId, WorldAiMemory> memories = [];
        List<string> commands = [];
        int startTurn = session.World.State.TurnInfo.TurnNumber;
        IWorldAiTrace? trace = traced ? new CountingTrace() : null;

        while (session.World.State.TurnInfo.TurnNumber < startTurn + turns && !session.World.State.ScenarioState.IsEnded)
        {
            WorldPlayerId playerId = session.World.State.TurnInfo.CurrentPlayerId;
            WorldAiActionPlan plan = controller.DecideAction(session.World.State, memories.GetValueOrDefault(playerId, WorldAiMemory.Empty), trace);
            memories[playerId] = plan.Memory;

            commands.Add(plan.Command is WorldAiMoveStackCommand move
                ? $"Move {move.StackId.Value} {move.TargetPosition}"
                : plan.Command.GetType().Name);

            WorldCommandResult result = session.World.DispatchCommand(plan.Command);
            Assert.That(result.Error, Is.Null, commands[^1]);

            while (session.Battle is not null)
            {
                Assert.That(session.Battle.DispatchCommand(new BattleAutoResolveCommand()).Error, Is.Null);
            }
        }

        onEnd?.Invoke(WorldAiClusterTurns.For(context));
        return commands;
    }

    private (GameSession Session, IEngineContext Context) CreateGame(int size = LargeSize, bool small = false)
    {
        CustomMap map = CustomMap.Create("S600SC0000", "Test map", size, WorldMapTerrain.Neutral, [WorldRace.Human, WorldRace.Elf]);
        Random random = new(1);
        map.Paint(new WorldPosition(24, 24), 4, CustomMapBrush.Water, WorldMapTerrain.Neutral, random);
        map.Paint(new WorldPosition(10, 30), 2, CustomMapBrush.Forest, WorldMapTerrain.Neutral, random);
        Assert.That(map.PlaceCapital(WorldRace.Human, new WorldPosition(4, 4)), Is.Null);
        Assert.That(map.PlaceCapital(WorldRace.Elf, new WorldPosition(38, small ? 4 : 140)), Is.Null);

        CustomMapUnit humanLeader = FindUnit(unit => unit is { Category: UnitCategory.Leader, Race: WorldRace.Human, IsLarge: false });
        CustomMapUnit elfLeader = FindUnit(unit => unit is { Category: UnitCategory.Leader, Race: WorldRace.Elf, IsLarge: false });
        CustomMapUnit neutralLeader = FindUnit(unit => unit is { Category: UnitCategory.Leader, Race: WorldRace.Neutral, IsLarge: false, Leadership: >= 4 });

        WorldPosition[] humans = small ? [new(12, 10), new(6, 20), new(16, 16), new(20, 6)] : HumanArmies;
        WorldPosition[] elves = small ? [new(34, 12), new(42, 20), new(30, 18), new(28, 6)] : ElfArmies;

        foreach (WorldPosition position in humans)
        {
            Assert.That(map.PlaceStack(position, WorldRace.Human, Slots(humanLeader)).Error, Is.Null);
        }

        foreach (WorldPosition position in elves)
        {
            Assert.That(map.PlaceStack(position, WorldRace.Elf, Slots(elfLeader)).Error, Is.Null);
        }

        foreach (WorldPosition position in small ? new WorldPosition[] { new(24, 14) } : [new(24, 14), new(152, 60), new(90, 150)])
        {
            Assert.That(map.PlaceStack(position, WorldRace.Neutral, Slots(neutralLeader)).Error, Is.Null);
        }

        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        store.Save(map);

        GlobalVariables globals = new();
        Scenario scenario = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals);
        EngineContext context = new(new Gallean.Common.RandomProvider(7), definitions, new UnitStatsProvider(definitions, globals, scenario.Provider.Definition), scenario.Provider, globals);
        WorldState state = scenario.State with
        {
            Players = scenario.State.Players.SetItems(scenario.State.Players.Select(pair => KeyValuePair.Create(pair.Key, pair.Value with { IsAi = true })))
        };
        GameSession session = new(context, state) { AllowAiOnly = true };
        Assert.That(session.World.DispatchCommand(new WorldStartGameCommand()).Error, Is.Null);

        return (session, context);
    }

    private CustomMapUnit FindUnit(Func<UnitDefinition, bool> predicate)
    {
        IReadOnlyList<UnitDefinition> units = new CustomMapStore(mapsDirectory, globalDb, campaignDb).ListUnits(definitions);

        return CustomMapUnit.From(units.Where(predicate).OrderBy(unit => unit.Id.Value, StringComparer.Ordinal).First());
    }

    private static CustomMapUnit?[] Slots(CustomMapUnit leader)
    {
        CustomMapUnit?[] slots = new CustomMapUnit?[GridPosition.Count];
        slots[GridPosition.FrontCenter.ToIndex()] = leader;

        return slots;
    }

    private sealed class CountingTrace : IWorldAiTrace
    {
        public void EvaluateEconomyAction(WorldPlayerId playerId, WorldAiPlanner.AbstractAction action, WorldAiActionPlan? plan) { }
        public void EvaluateStackAction(WorldStack stack, WorldAiPlanner.AbstractAction action, WorldAiActionPlan? plan) { }
        public void SelectEconomyAction(WorldPlayerId playerId, WorldAiPlanner.AbstractAction action, WorldAiActionPlan plan) { }
        public void SelectStackAction(WorldStack stack, WorldAiPlanner.AbstractAction action, WorldAiActionPlan plan) { }
        public void EstimateStackBattle(WorldStack stack, WorldPosition targetPosition, WorldPosition battlePosition, WorldAiEstimator.BattleEstimate battleEstimate, int score) { }
        public void SkipStackBattle(WorldStack stack, WorldPosition targetPosition, WorldPosition battlePosition, WorldAiEstimator.PowerEstimate powerEstimate) { }
    }
}
