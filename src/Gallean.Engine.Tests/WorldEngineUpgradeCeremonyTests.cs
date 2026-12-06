using Gallean.Common;

namespace Gallean.Engine.Tests;

/// <summary>
/// Gallean Upgrade (docs/upgrade-ceremony.md): on large maps a summon spell can be cast as an upgrade ceremony on the
/// caster's own land. It costs 4x the casting cost once, uses up one cast of the spell, and the army is a plain neutral.
/// </summary>
public sealed class WorldEngineUpgradeCeremonyTests
{
    private static readonly WorldSpellDefinitionId SummonSpellId = new("summon");
    private static readonly WorldSpellDefinitionId FogSpellId = new("fog");
    private static readonly WorldResourceSet CastingCost = new(0, 40, 0, 0, 0, 0);
    private static readonly WorldPosition OwnTile = new(10, 10);
    private static readonly WorldPosition ForeignTile = new(50, 50);
    private static readonly WorldPosition PlainTile = new(80, 80);

    private static UnitDefinition SpellUnit()
    {
        return TestHelpers.SimpleUnitDefinition("spellunit", maxHitpoints: 100, initiative: 50, damage: 10) with
        {
            Category = UnitCategory.Summon,
            Leadership = 1,
            MovementPoints = 20,
            Lifetime = 1
        };
    }

    private static WorldMap Map(int size)
    {
        char[][] rows = new char[size][];

        for (int y = 0; y < size; y++)
        {
            rows[y] = new string('.', size).ToCharArray();
        }

        for (int x = 10; x <= 13; x++)
        {
            rows[10][x] = 'U';
        }

        rows[ForeignTile.Y][ForeignTile.X] = 'H';

        return TestHelpers.BuildMap(rows.Select(row => new string(row)));
    }

    private static (WorldEngine Engine, WorldPlayer Player1) CreateEngine(
        int mapSize,
        WorldResourceSet resources,
        LordCategory lordCategory = LordCategory.Warrior)
    {
        WorldMap map = Map(mapSize);
        UnitDefinition unit = SpellUnit();

        WorldPlayer player1 = TestHelpers.SimplePlayer(new WorldPlayerId(1), WorldRace.Undead, map) with
        {
            Resources = resources,
            Spellbook = new WorldPlayerSpellbook([], [SummonSpellId, FogSpellId])
        };

        WorldPlayer player2 = TestHelpers.SimplePlayer(new WorldPlayerId(2), WorldRace.Heretic, map);
        WorldPlayer neutral = TestHelpers.SimplePlayer(new WorldPlayerId(3), WorldRace.Neutral, map);

        WorldEngine engine = new TestWorldEngineBuilder()
            .WithMap(map)
            .WithDefinition(unit)
            .WithDefinition(TestHelpers.SimpleSpellDefinition(SummonSpellId, new WorldSummonStackSpellEffect(unit.Id)) with { CastingCost = CastingCost })
            .WithDefinition(TestHelpers.SimpleSpellDefinition(FogSpellId, new WorldFogSpellEffect()) with { CastingCost = CastingCost })
            .WithDefinition(TestHelpers.SimpleLord(player1.LordId, player1.Race, lordCategory))
            .WithPlayer(player1)
            .WithDefinition(TestHelpers.SimpleLord(player2.LordId, player2.Race, LordCategory.Warrior))
            .WithPlayer(player2)
            .WithDefinition(TestHelpers.SimpleLord(neutral.LordId, neutral.Race, LordCategory.Warrior))
            .WithPlayer(neutral)
            .WithSubrace(TestHelpers.NeutralSubrace)
            .WithSubrace(new WorldSubrace(new WorldSubraceId("neutrals"), neutral.Id, WorldSubraceType.Neutral, BannerVariant: new WorldObjectVariant(4)))
            .Build();

        return (engine, player1);
    }

    private static ICommandResult<WorldCommandError, WorldEvent, Empty> Ceremony(WorldEngine engine, WorldPosition position, WorldSpellDefinitionId? spellId = null)
    {
        WorldCastSpellCommand command = new(spellId ?? SummonSpellId, new WorldSpellTarget(position, Radius: 0)) { IsUpgradeCeremony = true };

        return engine.DispatchCommand(command, dryRun: false);
    }

    [Test]
    public void CeremonyCreatesPlainNeutralTest()
    {
        (WorldEngine engine, WorldPlayer player1) = CreateEngine(256, new WorldResourceSet(0, 200, 0, 0, 0, 0));

        ICommandResult<WorldCommandError, WorldEvent, Empty> result = Ceremony(engine, OwnTile);

        Assert.That(result.Error, Is.Null);
        WorldStack stack = engine.State.Stacks.Values.Single();
        Assert.That(stack.OwnerId, Is.EqualTo(new WorldPlayerId(3)));
        Assert.That(stack.Position, Is.EqualTo(OwnTile));
        Assert.That(stack.SummonUpkeep, Is.Null);
        Assert.That(stack.ExpirationTurn, Is.Null);
        Assert.That(stack.Order, Is.EqualTo(WorldStackOrder.Stand.Instance));
        // 4 x 40 death mana, paid once.
        Assert.That(engine.State.Players[player1.Id].Resources.DeathMana, Is.EqualTo(200 - 160));
        Assert.That(engine.State.Players[player1.Id].TurnActions.SpellCasts[SummonSpellId], Is.EqualTo(1));
    }

    [Test]
    public void CeremonyNeutralStaysWithoutUpkeepTest()
    {
        (WorldEngine engine, WorldPlayer player1) = CreateEngine(256, new WorldResourceSet(0, 200, 0, 0, 0, 0));
        Assert.That(Ceremony(engine, OwnTile).Error, Is.Null);
        WorldStackId stackId = engine.State.Stacks.Keys.Single();
        int manaAfterCeremony = engine.State.Players[player1.Id].Resources.DeathMana;

        for (int round = 1; round <= 3; round++)
        {
            List<WorldEvent> events = [];

            // Ends the turns of player 1, player 2 and the neutral player.
            for (int i = 0; i < 3; i++)
            {
                ICommandResult<WorldCommandError, WorldEvent, Empty> endTurn = engine.DispatchCommand(new WorldEndTurnCommand(), dryRun: false);
                Assert.That(endTurn.Error, Is.Null);
                events.AddRange(endTurn.Events);
            }

            Assert.That(events.OfType<WorldSummonUpkeepPaidEvent>(), Is.Empty);
            Assert.That(engine.State.Stacks.ContainsKey(stackId), Is.True);
            Assert.That(engine.State.Stacks[stackId].Position, Is.EqualTo(OwnTile));
        }

        // Only income changed the mana: no upkeep was taken.
        Assert.That(engine.State.Players[player1.Id].Resources.DeathMana, Is.GreaterThanOrEqualTo(manaAfterCeremony));
    }

    [Test]
    public void CeremonyUsesUpCastOfSpellTest()
    {
        (WorldEngine engine, _) = CreateEngine(256, new WorldResourceSet(0, 1000, 0, 0, 0, 0));

        Assert.That(Ceremony(engine, OwnTile).Error, Is.Null);
        // A warrior lord casts each spell once per turn: neither a second ceremony nor a normal cast is allowed.
        Assert.That(Ceremony(engine, new WorldPosition(12, 10)).Error, Is.EqualTo(WorldCommandError.SpellAlreadyCastThisTurn));
        ICommandResult<WorldCommandError, WorldEvent, Empty> normal = engine.DispatchCommand(
            new WorldCastSpellCommand(SummonSpellId, new WorldSpellTarget(new WorldPosition(12, 10), Radius: 0)),
            dryRun: false);
        Assert.That(normal.Error, Is.EqualTo(WorldCommandError.SpellAlreadyCastThisTurn));
    }

    [Test]
    public void MageHoldsTwoCeremoniesPerTurnTest()
    {
        (WorldEngine engine, _) = CreateEngine(256, new WorldResourceSet(0, 1000, 0, 0, 0, 0), LordCategory.Mage);

        Assert.That(Ceremony(engine, OwnTile).Error, Is.Null);
        Assert.That(Ceremony(engine, new WorldPosition(12, 10)).Error, Is.Null);
        Assert.That(Ceremony(engine, new WorldPosition(13, 10)).Error, Is.EqualTo(WorldCommandError.SpellAlreadyCastThisTurn));
        Assert.That(engine.State.Stacks.Values.Count(stack => stack.OwnerId == new WorldPlayerId(3)), Is.EqualTo(2));
    }

    [Test]
    public void CeremonyNeedsFourTimesCostTest()
    {
        // 159 death mana pays a normal cast (40) but not a ceremony (160).
        (WorldEngine engine, WorldPlayer player1) = CreateEngine(256, new WorldResourceSet(0, 159, 0, 0, 0, 0));

        Assert.That(Ceremony(engine, OwnTile).Error, Is.EqualTo(WorldCommandError.InsufficientResources));
        Assert.That(engine.State.Stacks, Is.Empty);
        Assert.That(engine.State.Players[player1.Id].Resources.DeathMana, Is.EqualTo(159));
    }

    [Test]
    public void CeremonyNeedsOwnLandTest()
    {
        (WorldEngine engine, _) = CreateEngine(256, new WorldResourceSet(0, 1000, 0, 0, 0, 0));

        Assert.That(Ceremony(engine, ForeignTile).Error, Is.EqualTo(WorldCommandError.CeremonyNotOwnLand));
        Assert.That(Ceremony(engine, PlainTile).Error, Is.EqualTo(WorldCommandError.CeremonyNotOwnLand));
        Assert.That(engine.State.Stacks, Is.Empty);
    }

    [Test]
    public void CeremonyNotOnSmallMapTest()
    {
        (WorldEngine engine, _) = CreateEngine(LargeMapRules.MaxClassicMapSize, new WorldResourceSet(0, 1000, 0, 0, 0, 0));

        Assert.That(Ceremony(engine, OwnTile).Error, Is.EqualTo(WorldCommandError.CeremonyNotAvailable));
        Assert.That(engine.State.Stacks, Is.Empty);
    }

    [Test]
    public void CeremonyOnlyForSummonSpellsTest()
    {
        (WorldEngine engine, _) = CreateEngine(256, new WorldResourceSet(0, 1000, 0, 0, 0, 0));

        Assert.That(Ceremony(engine, OwnTile, FogSpellId).Error, Is.EqualTo(WorldCommandError.CeremonyNotAvailable));
        Assert.That(Ceremony(engine, OwnTile, new WorldSpellDefinitionId("unknown")).Error, Is.EqualTo(WorldCommandError.SpellNotKnown));
    }

    [Test]
    public void SpellbookInfoShowsCeremonyTest()
    {
        (WorldEngine engine, WorldPlayer player1) = CreateEngine(256, new WorldResourceSet(0, 100, 0, 0, 0, 0));

        WorldGetSpellbookInfoCommand.Result info = engine.DispatchCommand(new WorldGetSpellbookInfoCommand(player1.Id), dryRun: true).Data!;

        WorldGetSpellbookInfoCommand.Cast summon = info.Acquired.Single(cast => cast.SpellId == SummonSpellId);
        Assert.That(summon.HasCeremony, Is.True);
        Assert.That(summon.CeremonyCost, Is.EqualTo(new WorldResourceSet(0, 160, 0, 0, 0, 0)));
        Assert.That(summon.CeremonyError, Is.EqualTo(WorldCommandError.InsufficientResources));
        Assert.That(summon.Error, Is.Null);
        Assert.That(info.Acquired.Single(cast => cast.SpellId == FogSpellId).HasCeremony, Is.False);
    }

    [Test]
    public void SpellbookInfoHasNoCeremonyOnSmallMapTest()
    {
        (WorldEngine engine, WorldPlayer player1) = CreateEngine(LargeMapRules.MaxClassicMapSize, new WorldResourceSet(0, 1000, 0, 0, 0, 0));

        WorldGetSpellbookInfoCommand.Result info = engine.DispatchCommand(new WorldGetSpellbookInfoCommand(player1.Id), dryRun: true).Data!;

        Assert.That(info.Acquired.All(cast => !cast.HasCeremony), Is.True);
    }
}
