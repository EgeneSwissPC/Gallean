using Gallean.Entities.GameData;

namespace Gallean.Engine.Tests;

// Gallean Upgrade: parallel army planning (docs/ai-parallel-planning.md).
public sealed class WorldAiParallelPlanningTests
{
    private static readonly WorldAiProfile Parallel = WorldAiProfile.Classic with { ParallelPlanRadius = WorldAiParallelPlanning.DefaultRadius };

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
        mapsDirectory = Path.Combine(Path.GetTempPath(), "gallean-parallel-plan-" + Guid.NewGuid().ToString("N"));
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(mapsDirectory))
        {
            Directory.Delete(mapsDirectory, recursive: true);
        }
    }

    [Test]
    public void ProfilesTest()
    {
        Assert.That(WorldAiProfile.Classic.ParallelPlanRadius, Is.Zero);

        foreach (string id in new[] { AiPersonalities.ClassicPlusId, AiPersonalities.AggressiveId, AiPersonalities.BuilderId, AiPersonalities.ExpansionistId })
        {
            Assert.That(((ProfileWorldAiBrain)AiBrainRegistry.ResolveWorld(id)).Profile.ParallelPlanRadius, Is.EqualTo(WorldAiParallelPlanning.DefaultRadius), id);
        }

        DesignedWorldStage stage = DesignedWorldAi.FromClassic("custom:test", "Test").Stages[0];
        Assert.That(DesignedStageEvaluator.ToProfile(stage).ParallelPlanRadius, Is.EqualTo(WorldAiParallelPlanning.DefaultRadius));
    }

    // On the original maps (smaller than LargeMapRules.MinMapSize) the knob changes nothing.
    [Test]
    public void SmallMapPlaysLikeBeforeTest()
    {
        List<string> classic = Play(WorldAiProfile.Classic, turns: 8, armies: true, size: 48);
        List<string> parallel = Play(Parallel, turns: 8, armies: true, size: 48, onMove: move => Assert.That(move.KeptPath, Is.Null));

        Assert.That(parallel, Is.EqualTo(classic));
    }

    // One army per side: the army that acts always plans again, so kept plans never come into play and the moves
    // are exactly Classic's. Every chosen command must also execute (TestWorldAiRunner asserts no error).
    [Test]
    public void OneArmyPlaysLikeClassicTest()
    {
        List<string> classic = Play(WorldAiProfile.Classic, turns: 12, armies: false, fixedRandom: true);
        List<string> parallel = Play(Parallel, turns: 12, armies: false, fixedRandom: true);

        Assert.That(classic.Count(c => c.StartsWith("Move", StringComparison.Ordinal)), Is.GreaterThan(3));
        Assert.That(parallel, Is.EqualTo(classic));
    }

    // Several armies: the knob really plans ahead and keeps plans (moves carry the kept path), every command it
    // picks executes, and Classic never does any of it.
    [Test]
    public void ArmiesUseKeptPlansTest()
    {
        int classicKept = 0;
        List<string> classic = Play(WorldAiProfile.Classic, turns: 12, armies: true, onMove: move => classicKept += move.KeptPath is null ? 0 : 1);
        int parallelKept = 0;
        List<string> parallel = Play(Parallel, turns: 12, armies: true, onMove: move => parallelKept += move.KeptPath is null ? 0 : 1);

        Assert.That(classicKept, Is.Zero);
        Assert.That(parallelKept, Is.GreaterThan(3));
        Assert.That(parallel.Count(c => c.StartsWith("Move", StringComparison.Ordinal)), Is.GreaterThan(3));
        Assert.That(classic.Count(c => c.StartsWith("Move", StringComparison.Ordinal)), Is.GreaterThan(3));
    }

    // Plans made on other threads must not make the game depend on thread timing.
    [Test]
    public void DeterministicTest()
    {
        List<string> first = Play(Parallel, turns: 12, armies: true);
        List<string> second = Play(Parallel, turns: 12, armies: true);
        // A traced run plans everything on one thread.
        List<string> traced = Play(Parallel, turns: 12, armies: true, traced: true);

        Assert.That(first.Count, Is.GreaterThan(20));
        Assert.That(second, Is.EqualTo(first));
        Assert.That(traced, Is.EqualTo(first));
    }

    [Test]
    public void ChangedPositionsTest()
    {
        (GameSession session, _) = CreateGame(armies: true);
        WorldState before = session.World.State;
        WorldStack stack = before.Stacks.Values.First();
        WorldPosition moved = new(stack.Position.X + 1, stack.Position.Y);
        WorldState after = before with { Stacks = before.Stacks.SetItem(stack.Id, stack with { Position = moved }) };

        Assert.That(WorldAiParallelPlanning.GetChangedPositions(before, before, stack.OwnerId), Is.Empty);
        Assert.That(WorldAiParallelPlanning.GetChangedPositions(before, after, stack.OwnerId), Is.EquivalentTo(new[] { stack.Position, moved }));
    }

    private List<string> Play(WorldAiProfile profile, int turns, bool armies, Action<WorldAiMoveStackCommand>? onMove = null, bool traced = false, bool fixedRandom = false, int size = LargeMapRules.MinMapSize)
    {
        (GameSession session, IEngineContext context) = CreateGame(armies, fixedRandom, size);
        WorldAiController controller = new(context, profile);
        WorldAiMemory memory = WorldAiMemory.Empty;
        List<string> commands = [];
        int startTurn = session.World.State.TurnInfo.TurnNumber;
        IWorldAiTrace? trace = traced ? new CountingTrace() : null;

        while (session.World.State.TurnInfo.TurnNumber < startTurn + turns && !session.World.State.ScenarioState.IsEnded)
        {
            WorldAiActionPlan plan = controller.DecideAction(session.World.State, memory, trace);
            memory = plan.Memory;

            if (plan.Command is WorldAiMoveStackCommand move)
            {
                onMove?.Invoke(move);
                commands.Add($"Move {move.StackId.Value} {move.TargetPosition}");
            }
            else
            {
                commands.Add(plan.Command.GetType().Name);
            }

            WorldCommandResult result = session.World.DispatchCommand(plan.Command);
            Assert.That(result.Error, Is.Null, commands[^1]);

            while (session.Battle is not null)
            {
                Assert.That(session.Battle.DispatchCommand(new BattleAutoResolveCommand()).Error, Is.Null);
            }
        }

        return commands;
    }

    private (GameSession Session, IEngineContext Context) CreateGame(bool armies, bool fixedRandom = false, int size = LargeMapRules.MinMapSize)
    {
        // Parallel planning only plays on large maps (LargeMapRules); the armies stay in one 48x48 corner.
        CustomMap map = CustomMap.Create("S600SC0000", "Test map", size, WorldMapTerrain.Neutral, [WorldRace.Human, WorldRace.Elf]);
        Random random = new(1);
        map.Paint(new WorldPosition(24, 24), 4, CustomMapBrush.Water, WorldMapTerrain.Neutral, random);
        map.Paint(new WorldPosition(10, 30), 2, CustomMapBrush.Forest, WorldMapTerrain.Neutral, random);
        Assert.That(map.PlaceCapital(WorldRace.Human, new WorldPosition(4, 4)), Is.Null);
        Assert.That(map.PlaceCapital(WorldRace.Elf, new WorldPosition(38, 4)), Is.Null);

        if (armies)
        {
            CustomMapUnit humanLeader = FindUnit(unit => unit is { Category: UnitCategory.Leader, Race: WorldRace.Human, IsLarge: false });
            CustomMapUnit elfLeader = FindUnit(unit => unit is { Category: UnitCategory.Leader, Race: WorldRace.Elf, IsLarge: false });
            CustomMapUnit neutralLeader = FindUnit(unit => unit is { Category: UnitCategory.Leader, Race: WorldRace.Neutral, IsLarge: false, Leadership: >= 4 });

            foreach (WorldPosition position in new WorldPosition[] { new(12, 10), new(6, 20), new(16, 16), new(20, 6) })
            {
                Assert.That(map.PlaceStack(position, WorldRace.Human, Slots(humanLeader)).Error, Is.Null);
            }

            foreach (WorldPosition position in new WorldPosition[] { new(34, 12), new(42, 20), new(30, 18), new(28, 6) })
            {
                Assert.That(map.PlaceStack(position, WorldRace.Elf, Slots(elfLeader)).Error, Is.Null);
            }

            Assert.That(map.PlaceStack(new WorldPosition(24, 14), WorldRace.Neutral, Slots(neutralLeader)).Error, Is.Null);
        }

        CustomMapStore store = new(mapsDirectory, globalDb, campaignDb);
        store.Save(map);

        GlobalVariables globals = new();
        Scenario scenario = ScenarioLoader.Load(globalDb, store.LoadDatabase(map.Id), campaignDb, new ScenarioId(map.Id), definitions, globals);
        // Classic's own dry runs draw from the game's random numbers, parallel planning's don't: the one-army
        // comparison uses fixed random numbers so only the decisions are compared.
        EngineContext context = new(fixedRandom ? new FixedRandomProvider() : new Gallean.Common.RandomProvider(7), definitions, new UnitStatsProvider(definitions, globals, scenario.Provider.Definition), scenario.Provider, globals);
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
