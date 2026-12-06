using Gallean.Common;

namespace Gallean.Engine.Tests;

// Gallean Upgrade, courier leader phase 2b (docs/courier-leader.md): our AIs play a Courier army as a scout
// (WorldAiCourierScout): near-certain wins only, every stronger hostile army is a threat it pulls back from.
// Classic (MaxCouriers 0) and every other leader keep the Normal order's old choices.
public sealed class CourierScoutTests
{
    private static readonly WorldPlayerId AiId = new(1);
    private static readonly WorldPlayerId EnemyId = new(2);
    private static readonly WorldPlayerId NeutralId = new(3);
    private static readonly WorldStackId ScoutId = new("Scout");
    private static readonly WorldStackId EnemyStackId = new("Enemy");
    private static readonly WorldPosition ScoutAt = new(5, 2);

    private static UnitDefinition Leader(UnitLeaderCategory category) =>
        TestHelpers.SimpleLeaderDefinition(
            TestHelpers.SimpleUnitDefinition("scout", maxHitpoints: 120, initiative: 60, damage: 40),
            movementPoints: 20, leadership: 3) with { LeaderCategory = category };

    private static readonly UnitDefinition Rival = TestHelpers.SimpleLeaderDefinition(
        TestHelpers.SimpleUnitDefinition("rival", maxHitpoints: 120, initiative: 60, damage: 40), movementPoints: 20, leadership: 3);

    private static readonly UnitDefinition Brute = TestHelpers.SimpleLeaderDefinition(
        TestHelpers.SimpleUnitDefinition("brute", maxHitpoints: 400, initiative: 70, damage: 100), movementPoints: 20, leadership: 3);

    private static readonly UnitDefinition Page = TestHelpers.SimpleUnitDefinition("page", maxHitpoints: 5, initiative: 1, damage: 1);

    private sealed record Setup(UnitDefinition? EnemyUnit = null, bool EnemyIsAi = false, bool EmptyVillage = false, bool OwnCity = false, bool WithPage = false);

    private static WorldEngine Build(UnitLeaderCategory category, Setup setup)
    {
        WorldMap map = TestHelpers.SimpleMap(14, 6);
        UnitDefinition leader = Leader(category);
        WorldPlayer ai = TestHelpers.SimplePlayer(AiId, WorldRace.Undead, map) with { IsAi = true };
        WorldPlayer enemy = TestHelpers.SimplePlayer(EnemyId, WorldRace.Heretic, map) with { IsAi = setup.EnemyIsAi };
        WorldPlayer neutral = TestHelpers.SimplePlayer(NeutralId, WorldRace.Neutral, map) with { IsAi = true };
        WorldCityDefinition cityDefinition = TestHelpers.SimpleCityDefinition(new WorldCityDefinitionId(WorldRace.Neutral, 1), WorldResourceSet.Empty);

        TestWorldEngineBuilder builder = new TestWorldEngineBuilder()
            .WithMap(map)
            .WithSubrace(TestHelpers.NeutralSubrace)
            .WithDefinition(leader)
            .WithDefinition(Rival)
            .WithDefinition(Brute)
            .WithDefinition(Page)
            .WithDefinition(TestHelpers.SimpleThiefDefinition())
            .WithDefinition(cityDefinition)
            .WithDefinition(TestHelpers.SimpleLord(ai.LordId, ai.Race, LordCategory.Warrior))
            .WithPlayer(ai)
            .WithDefinition(TestHelpers.SimpleLord(enemy.LordId, enemy.Race, LordCategory.Warrior))
            .WithPlayer(enemy)
            .WithDefinition(TestHelpers.SimpleLord(neutral.LordId, neutral.Race, LordCategory.Warrior))
            .WithPlayer(neutral)
            .WithTurnInfo(new WorldTurnInfo(1, AiId))
            .WithStack(TestHelpers.SimpleStack(ScoutId, AiId, ScoutAt, ScoutUnits(leader, setup.WithPage), movementPoints: 20));

        if (setup.EnemyUnit is { } enemyUnit)
        {
            builder = builder.WithStack(TestHelpers.SimpleStack(EnemyStackId, EnemyId, new WorldPosition(9, 2),
                TestHelpers.SingleUnitGrid(new WorldUnitId("enemy"), enemyUnit), movementPoints: 20));
        }

        if (setup.EnemyIsAi)
        {
            // A human seat somewhere, so the game goes on.
            WorldPlayer human = TestHelpers.SimplePlayer(new WorldPlayerId(4), WorldRace.Human, map);
            builder = builder.WithDefinition(TestHelpers.SimpleLord(human.LordId, human.Race, LordCategory.Warrior)).WithPlayer(human);
        }

        if (setup.EmptyVillage)
        {
            builder = builder.WithCity(TestHelpers.SimpleCity(new WorldFortificationId("village"), cityDefinition, NeutralId, new WorldPosition(10, 4), UnitGrid<WorldUnit>.Empty));
        }

        if (setup.OwnCity)
        {
            builder = builder.WithCity(TestHelpers.SimpleCity(new WorldFortificationId("home"), cityDefinition, AiId, new WorldPosition(3, 4), UnitGrid<WorldUnit>.Empty));
        }

        return builder.Build();
    }

    private static UnitGrid<WorldUnit> ScoutUnits(UnitDefinition leader, bool withPage)
    {
        UnitGrid<WorldUnit>.Builder units = new UnitGrid<WorldUnit>.Builder()
            .Place(TestHelpers.SimpleUnit(new WorldUnitId("scout"), leader), withPage ? GridPosition.BackBottom : GridPosition.FrontBottom, false);

        return (withPage ? units.Place(TestHelpers.SimpleUnit(new WorldUnitId("page"), Page), GridPosition.FrontBottom, false) : units).Build();
    }

    // The first action the brain picks (a dry run), as the scout's move target, or null when it does something else.
    private static WorldPosition? ScoutMove(UnitLeaderCategory category, Setup setup, string brainId)
    {
        WorldEngine engine = Build(category, setup);
        WorldCommandResult result = engine.DispatchCommand(new WorldAiActionCommand { BrainId = brainId }, dryRun: true);
        Assert.That(result.Error, Is.Null);
        WorldAiActionPlan plan = result.Events.OfType<WorldAiActionStartedEvent>().Single().Plan;

        return plan.Command is WorldAiMoveStackCommand move && move.StackId == ScoutId ? move.TargetPosition : null;
    }

    private static WorldState State(UnitLeaderCategory category, Setup setup) => Build(category, setup).State;

    [Test]
    public void RoleOnlyForCouriersWithTheKnobTest()
    {
        WorldAiProfile ours = ((ProfileWorldAiBrain)AiBrainRegistry.ResolveWorld(AiPersonalities.ClassicPlusId)).Profile;
        WorldState courier = State(UnitLeaderCategory.Courier, new Setup());
        WorldState fighter = State(UnitLeaderCategory.Fighter, new Setup());
        IGameDefinitionProvider definitions = new TestGameDefinitionProviderBuilder().AddUnit(Leader(UnitLeaderCategory.Courier)).Build();
        IGameDefinitionProvider fighterDefinitions = new TestGameDefinitionProviderBuilder().AddUnit(Leader(UnitLeaderCategory.Fighter)).Build();

        Assert.That(WorldAiCourierScout.IsScout(ours, courier, courier.Stacks[ScoutId], definitions), Is.True, "our AI, Courier");
        Assert.That(WorldAiCourierScout.IsScout(WorldAiProfile.Classic, courier, courier.Stacks[ScoutId], definitions), Is.False, "Classic");
        Assert.That(WorldAiCourierScout.IsScout(ours, fighter, fighter.Stacks[ScoutId], fighterDefinitions), Is.False, "fighter leader");
        WorldStack standing = courier.Stacks[ScoutId] with { Order = WorldStackOrder.Stand.Instance };
        Assert.That(WorldAiCourierScout.IsScout(ours, courier, standing, definitions), Is.False, "scenario order");
    }

    // An enemy army as strong as the scout: Classic's 80 % power rule attacks it, so does our AI with a fighter;
    // the Courier scout of our AI does not.
    [Test]
    public void SkipsEvenArmyItWouldHaveAttackedTest()
    {
        Setup setup = new(EnemyUnit: Rival);
        WorldPosition enemyAt = new(9, 2);

        Assert.That(ScoutMove(UnitLeaderCategory.Courier, setup, AiBrainRegistry.ClassicId), Is.EqualTo(enemyAt), "Classic with a Courier (control)");
        Assert.That(ScoutMove(UnitLeaderCategory.Fighter, setup, AiPersonalities.ClassicPlusId), Is.EqualTo(enemyAt), "Classic+ with a fighter (control)");
        Assert.That(ScoutMove(UnitLeaderCategory.Courier, setup, AiPersonalities.ClassicPlusId), Is.Not.EqualTo(enemyAt), "Classic+ Courier scout");
    }

    [Test]
    public void AttacksEnemyThiefTest()
    {
        Setup setup = new(EnemyUnit: TestHelpers.SimpleThiefDefinition());

        Assert.That(ScoutMove(UnitLeaderCategory.Courier, setup, AiPersonalities.ClassicPlusId), Is.EqualTo(new WorldPosition(9, 2)));
    }

    // Far stronger than the thief, but the auto-resolve estimate loses the page in front: no near-certain win.
    [Test]
    public void SkipsWinThatCostsAUnitTest()
    {
        Setup setup = new(EnemyUnit: TestHelpers.SimpleThiefDefinition(), WithPage: true);

        Assert.That(ScoutMove(UnitLeaderCategory.Courier, setup, AiBrainRegistry.ClassicId), Is.EqualTo(new WorldPosition(9, 2)), "Classic (control)");
        Assert.That(ScoutMove(UnitLeaderCategory.Courier, setup, AiPersonalities.ClassicPlusId), Is.Not.EqualTo(new WorldPosition(9, 2)));
    }

    [Test]
    public void TakesUndefendedVillageTest()
    {
        WorldEngine engine = Build(UnitLeaderCategory.Courier, new Setup(EmptyVillage: true));
        WorldPosition entrance = ((WorldCity)engine.State.Fortifications[new WorldFortificationId("village")]).Entrance;

        Assert.That(ScoutMove(UnitLeaderCategory.Courier, new Setup(EmptyVillage: true), AiPersonalities.ClassicPlusId), Is.EqualTo(entrance));
    }

    // A much stronger computer-player army can reach the scout everywhere: Classic's threat map only counts human
    // armies, so Classic has nothing to do; the scout has no safe move left and pulls back to its own city.
    [Test]
    public void PullsBackFromStrongerComputerArmyTest()
    {
        Setup setup = new(EnemyUnit: Brute, EnemyIsAi: true, OwnCity: true);
        WorldEngine engine = Build(UnitLeaderCategory.Courier, setup);
        WorldPosition home = ((WorldCity)engine.State.Fortifications[new WorldFortificationId("home")]).Entrance;

        Assert.That(ScoutMove(UnitLeaderCategory.Courier, setup, AiBrainRegistry.ClassicId), Is.Null, "Classic (control)");
        Assert.That(ScoutMove(UnitLeaderCategory.Courier, setup, AiPersonalities.ClassicPlusId), Is.EqualTo(home), "Classic+ Courier scout");
    }
}
