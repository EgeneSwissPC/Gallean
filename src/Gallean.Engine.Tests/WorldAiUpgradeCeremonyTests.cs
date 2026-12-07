using Gallean.Common;

namespace Gallean.Engine.Tests;

/// <summary>
/// Gallean Upgrade, upgrade ceremony phase 2 (docs/upgrade-ceremony.md, "AI use"): when very rich, our AIs hold an
/// upgrade ceremony next to an idle army on their own land, with the strongest summon the army beats without losing a
/// unit, and attack the neutral. Classic never does.
/// </summary>
[NonParallelizable]
public sealed class WorldAiUpgradeCeremonyTests
{
    private static readonly WorldPlayerId AiId = new(1);
    private static readonly WorldPlayerId EnemyId = new(2);
    private static readonly WorldPlayerId NeutralId = new(3);
    private static readonly WorldSpellDefinitionId WeakSpellId = new("weak");
    private static readonly WorldSpellDefinitionId StrongSpellId = new("strong");
    private static readonly WorldSpellDefinitionId HugeSpellId = new("huge");
    private static readonly WorldResourceSet CastingCost = new(0, 40, 0, 0, 0, 0);
    private static readonly WorldPosition ArmyPosition = new(100, 100);

    private static UnitDefinition SummonUnit(string id, int hitpoints, int damage, int experienceKilled)
    {
        return TestHelpers.SimpleUnitDefinition(id, maxHitpoints: hitpoints, initiative: 10, damage: damage) with
        {
            Category = UnitCategory.Summon,
            Leadership = 1,
            MovementPoints = 20,
            Lifetime = 1,
            ExperienceKilled = experienceKilled
        };
    }

    private static WorldAiProfile Profile(string id)
    {
        return id == AiBrainRegistry.ClassicId ? WorldAiProfile.Classic : ((ProfileWorldAiBrain)AiBrainRegistry.ResolveWorld(id)).Profile;
    }

    // AI player 1 (Undead, warrior lord) owns the whole 256 map ('U') with one strong army; it knows three summons:
    // weak (10 XP), strong (50 XP, still an easy win) and huge (500 XP, would kill the army).
    private static (GameSession Session, IEngineContext Context) Build(int deathMana, int mapSize = 256, WorldPosition? enemyAt = null, char terrain = 'U')
    {
        WorldMap map = TestHelpers.SimpleMap(mapSize, mapSize, terrain);
        WorldPlayer ai = TestHelpers.SimplePlayer(AiId, WorldRace.Undead, map) with
        {
            IsAi = true,
            Resources = WorldResourceSet.Empty with { DeathMana = deathMana },
            Spellbook = new WorldPlayerSpellbook([], [WeakSpellId, StrongSpellId, HugeSpellId])
        };
        WorldPlayer enemy = TestHelpers.SimplePlayer(EnemyId, WorldRace.Heretic, map);
        WorldPlayer neutral = TestHelpers.SimplePlayer(NeutralId, WorldRace.Neutral, map);
        UnitDefinition leader = TestHelpers.SimpleLeaderDefinition(
            TestHelpers.SimpleUnitDefinition("leader", maxHitpoints: 300, initiative: 90, damage: 100), movementPoints: 20, leadership: 3);
        UnitDefinition weak = SummonUnit("weakunit", hitpoints: 20, damage: 1, experienceKilled: 10);
        UnitDefinition strong = SummonUnit("strongunit", hitpoints: 90, damage: 1, experienceKilled: 50);
        UnitDefinition huge = SummonUnit("hugeunit", hitpoints: 5000, damage: 400, experienceKilled: 500);

        TestWorldEngineBuilder builder = new TestWorldEngineBuilder()
            .WithMap(map)
            .WithDefinition(leader)
            .WithDefinition(weak)
            .WithDefinition(strong)
            .WithDefinition(huge)
            .WithDefinition(TestHelpers.SimpleSpellDefinition(WeakSpellId, new WorldSummonStackSpellEffect(weak.Id)) with { CastingCost = CastingCost })
            .WithDefinition(TestHelpers.SimpleSpellDefinition(StrongSpellId, new WorldSummonStackSpellEffect(strong.Id)) with { CastingCost = CastingCost })
            .WithDefinition(TestHelpers.SimpleSpellDefinition(HugeSpellId, new WorldSummonStackSpellEffect(huge.Id)) with { CastingCost = CastingCost })
            .WithDefinition(TestHelpers.SimpleLord(ai.LordId, ai.Race, LordCategory.Warrior))
            .WithPlayer(ai)
            .WithDefinition(TestHelpers.SimpleLord(enemy.LordId, enemy.Race, LordCategory.Warrior))
            .WithPlayer(enemy)
            .WithDefinition(TestHelpers.SimpleLord(neutral.LordId, neutral.Race, LordCategory.Warrior))
            .WithPlayer(neutral)
            .WithSubrace(TestHelpers.NeutralSubrace)
            .WithSubrace(new WorldSubrace(new WorldSubraceId("neutrals"), NeutralId, WorldSubraceType.Neutral, BannerVariant: new WorldObjectVariant(4)))
            .WithTurnInfo(new WorldTurnInfo(1, AiId))
            .WithStack(TestHelpers.SimpleStack(new WorldStackId("army"), AiId, ArmyPosition,
                TestHelpers.SingleUnitGrid(new WorldUnitId("leader"), leader), movementPoints: 20));

        if (enemyAt is { } position)
        {
            builder = builder.WithStack(TestHelpers.SimpleStack(new WorldStackId("enemy"), EnemyId, position,
                TestHelpers.SingleUnitGrid(new WorldUnitId("enemyleader"), leader), movementPoints: 20));
        }

        return builder.BuildSession();
    }

    private static List<WorldCastSpellCommand> Ceremonies(IReadOnlyList<TestWorldAiRunner.Trace> traces)
    {
        return [.. traces.Select(trace => trace.Plan.Command).OfType<WorldCastSpellCommand>().Where(command => command.IsUpgradeCeremony)];
    }

    [Test]
    public void ProfilesTest()
    {
        Assert.That(WorldAiProfile.Classic.HoldUpgradeCeremonies, Is.False);

        foreach (string id in new[] { AiPersonalities.ClassicPlusId, AiPersonalities.AggressiveId, AiPersonalities.BuilderId, AiPersonalities.ExpansionistId })
        {
            Assert.That(Profile(id).HoldUpgradeCeremonies, Is.True, id);
        }

        DesignedWorldStage stage = DesignedWorldAi.FromClassic("custom:test", "Test").Stages[0];
        Assert.That(DesignedStageEvaluator.ToProfile(stage).HoldUpgradeCeremonies, Is.True);
    }

    [Test]
    public void RichAiTrainsArmyTest()
    {
        (GameSession session, IEngineContext context) = Build(deathMana: 20000);

        IReadOnlyList<TestWorldAiRunner.Trace> traces = new TestWorldAiRunner(session, context, Profile(AiPersonalities.ClassicPlusId)).PlayTurn();

        List<WorldCastSpellCommand> ceremonies = Ceremonies(traces);
        // The strongest summon the army beats without a loss first, never the huge one. A warrior casts each spell once
        // a turn, so after that fight the army trains again with the weak spell.
        Assert.That(ceremonies.Select(command => command.SpellId), Is.EqualTo(new[] { StrongSpellId, WeakSpellId }));
        Assert.That(ceremonies[0].Target!.Center.GetDistance(ArmyPosition), Is.EqualTo(1));

        // The army then fights the neutral and wins.
        TestWorldAiRunner.BattleTrace? battle = traces.Select(trace => trace.Battle).FirstOrDefault(trace => trace is not null);
        Assert.That(battle, Is.Not.Null);
        Assert.That(battle!.AttackerStackId, Is.EqualTo(new WorldStackId("army")));
        Assert.That(battle.Outcome.WinningSide, Is.EqualTo(BattleSide.Attacker));
        WorldState state = session.World.State;
        Assert.That(state.Stacks.Values.Any(stack => stack.OwnerId == NeutralId), Is.False, "neutral killed");
        Assert.That(state.Stacks[new WorldStackId("army")].Units.GetUnits().Single().Unit.Experience, Is.GreaterThan(0));
        Assert.That(state.Players[AiId].Resources.DeathMana, Is.EqualTo(20000 - 2 * 160));
    }

    [Test]
    public void ClassicNeverHoldsCeremonyTest()
    {
        (GameSession session, IEngineContext context) = Build(deathMana: 20000);

        Assert.That(Ceremonies(new TestWorldAiRunner(session, context, WorldAiProfile.Classic).PlayTurn()), Is.Empty);
    }

    // 4 x 40 = 160 death mana; at least 9999 must stay.
    [TestCase(10158, false)]
    [TestCase(10159, true)]
    public void OnlyWhenVeryRichTest(int deathMana, bool expected)
    {
        (GameSession session, IEngineContext context) = Build(deathMana);

        List<WorldCastSpellCommand> ceremonies = Ceremonies(new TestWorldAiRunner(session, context, Profile(AiPersonalities.ClassicPlusId)).PlayTurn());

        Assert.That(ceremonies.Count > 0, Is.EqualTo(expected));
    }

    [Test]
    public void EnemyInReachTest()
    {
        (GameSession session, IEngineContext context) = Build(deathMana: 20000, enemyAt: new WorldPosition(110, 100));
        WorldPlan plan = WorldPlan.For(session.World.State);
        Assert.That(plan.GetStackAt(new WorldPosition(110, 100)), Is.Not.Null);

        WorldAiActionPlan first = new WorldAiController(context, Profile(AiPersonalities.ClassicPlusId)).DecideAction(session.World.State, WorldAiMemory.Empty);

        Assert.That(first.Command is WorldCastSpellCommand { IsUpgradeCeremony: true }, Is.False);
    }

    [Test]
    public void NotOnSmallMapOrForeignLandTest()
    {
        (GameSession small, IEngineContext smallContext) = Build(deathMana: 20000, mapSize: LargeMapRules.MaxClassicMapSize);
        Assert.That(Ceremonies(new TestWorldAiRunner(small, smallContext, Profile(AiPersonalities.ClassicPlusId)).PlayTurn()), Is.Empty);

        (GameSession foreign, IEngineContext foreignContext) = Build(deathMana: 20000, terrain: 'H');
        Assert.That(Ceremonies(new TestWorldAiRunner(foreign, foreignContext, Profile(AiPersonalities.ClassicPlusId)).PlayTurn()), Is.Empty);
    }
}
