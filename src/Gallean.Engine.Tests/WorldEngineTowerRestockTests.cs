using System.Collections.Immutable;
using Gallean.Common;
using Gallean.Entities.GameData;

namespace Gallean.Engine.Tests;

/// <summary>
/// Gallean Upgrade (docs/large-map-tower-restock.md): on large maps every mage tower gains one spell it doesn't sell yet
/// per restock round, of its type's races, drawn by spell level weights; maps up to 192x192 never restock.
/// </summary>
public sealed class WorldEngineTowerRestockTests
{
    private const int LargeMap = 256;

    // Two spells per race on levels 1 and 5, plus one Human level-3 spell.
    private static readonly WorldSpellDefinition[] Spells =
    [
        Spell("h1", WorldRace.Human, 1),
        Spell("h3", WorldRace.Human, 3),
        Spell("h5", WorldRace.Human, 5),
        Spell("d1", WorldRace.Dwarf, 1),
        Spell("d5", WorldRace.Dwarf, 5),
        Spell("l1", WorldRace.Heretic, 1),
        Spell("l5", WorldRace.Heretic, 5),
        Spell("u1", WorldRace.Undead, 1),
        Spell("u5", WorldRace.Undead, 5),
        Spell("e1", WorldRace.Elf, 1),
        Spell("e5", WorldRace.Elf, 5),
        Spell("n1", WorldRace.Neutral, 1)
    ];

    private static WorldSpellDefinition Spell(string id, WorldRace race, int level)
    {
        return TestHelpers.SimpleSpellDefinition(new WorldSpellDefinitionId(id), new WorldFogSpellEffect()) with { Race = race, Level = level };
    }

    private static WorldMageSite Tower(string id, int x, ImmutableArray<WorldRace> races, params string[] spells)
    {
        return new WorldMageSite(
            new WorldSiteId(id),
            new WorldFootprint(new WorldPosition(x, 2), 3, 3),
            Variant: new WorldObjectVariant(0),
            TitleTextId: new ScenarioTextId("Title"),
            GreetingTextId: new ScenarioTextId("Greeting"),
            [.. spells.Select(spell => new WorldSpellDefinitionId(spell))],
            VisitorIds: [],
            AiPriority: 3)
        {
            TowerRaces = races
        };
    }

    private static WorldEngine CreateEngine(int mapSize, Func<ScenarioDefinition, ScenarioDefinition>? rules, params WorldSite[] sites)
    {
        WorldMap map = TestHelpers.SimpleMap(mapSize, mapSize);
        WorldPlayer player1 = TestHelpers.SimplePlayer(new WorldPlayerId(1), WorldRace.Undead, map);
        WorldPlayer player2 = TestHelpers.SimplePlayer(new WorldPlayerId(2), WorldRace.Heretic, map);

        TestWorldEngineBuilder builder = new TestWorldEngineBuilder()
            .WithMap(map)
            .WithDefinition(TestHelpers.SimpleLord(player1.LordId, player1.Race, LordCategory.Warrior))
            .WithPlayer(player1)
            .WithDefinition(TestHelpers.SimpleLord(player2.LordId, player2.Race, LordCategory.Warrior))
            .WithPlayer(player2);

        foreach (WorldSpellDefinition spell in Spells)
        {
            builder = builder.WithDefinition(spell);
        }

        foreach (WorldSite site in sites)
        {
            builder = builder.WithSite(site);
        }

        if (rules is not null)
        {
            builder = builder.WithScenarioRules(rules);
        }

        return builder.Build();
    }

    // Ends both players' turns: one full round, so one round start.
    private static List<WorldEvent> PlayRound(WorldEngine engine)
    {
        List<WorldEvent> events = [];

        for (int i = 0; i < 2; i++)
        {
            ICommandResult<WorldCommandError, WorldEvent, Empty> result = engine.DispatchCommand(new WorldEndTurnCommand(), dryRun: false);
            Assert.That(result.Error, Is.Null);
            events.AddRange(result.Events);
        }

        return events;
    }

    private static string[] TowerSpells(WorldEngine engine, string siteId)
    {
        return [.. ((WorldMageSite)engine.State.Sites[new WorldSiteId(siteId)]).Spells.Select(spell => spell.Value)];
    }

    [Test]
    public void LargeMapGivesEveryTowerOneNewSpellPerRoundTest()
    {
        WorldEngine engine = CreateEngine(LargeMap, rules: null, Tower("tower1", 2, []), Tower("tower2", 10, [WorldRace.Human], "h1"));

        for (int round = 1; round <= 2; round++)
        {
            WorldMageSpellRestockedEvent[] restocks = [.. PlayRound(engine).OfType<WorldMageSpellRestockedEvent>()];

            Assert.That(restocks.Select(restock => restock.SiteId.Value), Is.EquivalentTo(new[] { "tower1", "tower2" }), $"Round {round}: one spell per tower, not one per player turn.");
            Assert.That(TowerSpells(engine, "tower1"), Has.Length.EqualTo(round));
            Assert.That(TowerSpells(engine, "tower1"), Is.Unique);
            Assert.That(TowerSpells(engine, "tower2"), Has.Length.EqualTo(1 + round));
        }

        Assert.That(TowerSpells(engine, "tower2"), Is.EquivalentTo(new[] { "h1", "h3", "h5" }), "A Human tower only gains Human spells.");
    }

    [Test]
    public void ClassicSizeMapNeverRestocksTest()
    {
        WorldEngine engine = CreateEngine(LargeMapRules.MaxClassicMapSize, rules: null, Tower("tower1", 2, [], "h1"));

        for (int round = 1; round <= 3; round++)
        {
            Assert.That(PlayRound(engine).OfType<WorldMageSpellRestockedEvent>(), Is.Empty);
        }

        Assert.That(TowerSpells(engine, "tower1"), Is.EqualTo(new[] { "h1" }));
    }

    [Test]
    public void IntervalRestocksEveryNthRoundTest()
    {
        WorldEngine engine = CreateEngine(LargeMap, scenario => scenario with { TowerRestockInterval = 3, ShopRestockInterval = 1 }, Tower("tower1", 2, []));
        List<int> restockTurns = [];

        for (int round = 1; round <= 7; round++)
        {
            if (PlayRound(engine).OfType<WorldMageSpellRestockedEvent>().Any())
            {
                restockTurns.Add(engine.State.TurnInfo.TurnNumber);
            }
        }

        Assert.That(restockTurns, Is.EqualTo(new[] { 3, 6 }), "Turns 2-8 started; only multiples of 3 restock.");
        Assert.That(TowerSpells(engine, "tower1"), Has.Length.EqualTo(2));
    }

    [Test]
    public void FullTowerStopsTest()
    {
        // A Dwarf + Elf tower: four spells, one already sold; after three rounds it is full and nothing more comes.
        WorldEngine engine = CreateEngine(LargeMap, rules: null, Tower("tower1", 2, [WorldRace.Dwarf, WorldRace.Elf], "e5"));

        for (int round = 1; round <= 3; round++)
        {
            Assert.That(PlayRound(engine).OfType<WorldMageSpellRestockedEvent>().Count(), Is.EqualTo(1));
        }

        Assert.That(PlayRound(engine).OfType<WorldMageSpellRestockedEvent>(), Is.Empty);
        Assert.That(TowerSpells(engine, "tower1"), Is.EquivalentTo(new[] { "d1", "d5", "e1", "e5" }));
    }

    [Test]
    public void UntypedTowerFillsWithAllFiveRacesButNoNeutralSpellsTest()
    {
        WorldEngine engine = CreateEngine(LargeMap, rules: null, Tower("tower1", 2, []));

        for (int round = 1; round <= 12; round++)
        {
            PlayRound(engine);
        }

        Assert.That(TowerSpells(engine, "tower1"), Is.EquivalentTo(Spells.Where(spell => spell.Race != WorldRace.Neutral).Select(spell => spell.Id.Value)));
    }

    [Test]
    public void ZeroWeightsSwitchRestockOffTest()
    {
        WorldEngine engine = CreateEngine(LargeMap, scenario => scenario with { TowerRestockWeights = [0, 0, 0, 0, 0] }, Tower("tower1", 2, []));

        Assert.That(PlayRound(engine).OfType<WorldMageSpellRestockedEvent>(), Is.Empty);
        Assert.That(TowerSpells(engine, "tower1"), Is.Empty);
    }

    [Test]
    public void MapWeightsPickTheLevelTest()
    {
        WorldEngine engine = CreateEngine(LargeMap, scenario => scenario with { TowerRestockWeights = [0, 0, 1, 0, 0] }, Tower("tower1", 2, []));

        PlayRound(engine);
        PlayRound(engine);

        Assert.That(TowerSpells(engine, "tower1"), Is.EqualTo(new[] { "h3" }), "Only level 3 has weight, and its one spell is gone after the first draw.");
    }

    // Default weights 35/25/20/12/8 over a tower whose levels 1, 3 and 5 have spells (level 2 and 4 are empty, so the
    // roll range is 35 + 20 + 8 = 63): 0-34 level 1, 35-54 level 3, 55-62 level 5.
    [TestCase(0, "h1")]
    [TestCase(34, "h1")]
    [TestCase(35, "h3")]
    [TestCase(54, "h3")]
    [TestCase(55, "h5")]
    [TestCase(62, "h5")]
    public void DefaultWeightsDrawTest(int roll, string expected)
    {
        CountingRandom random = new(roll);

        WorldSpellDefinitionId? drawn = TowerRestockCalculator.Draw(Tower("t", 2, [WorldRace.Human]), [.. Spells], TowerRestockCalculator.DefaultWeights, random);

        Assert.That(drawn, Is.EqualTo(new WorldSpellDefinitionId(expected)));
        Assert.That(random.LevelRange, Is.EqualTo(63));
        Assert.That(TowerRestockCalculator.DefaultWeights, Is.EqualTo(new[] { 35, 25, 20, 12, 8 }));
    }

    [Test]
    public void TowerRacesParseAndFormatTest()
    {
        Assert.That(TowerRestockCalculator.ParseRaces(null), Is.Empty);
        Assert.That(TowerRestockCalculator.ParseRaces("elf, Human,elf"), Is.EqualTo(new[] { WorldRace.Human, WorldRace.Elf }));
        Assert.That(TowerRestockCalculator.ParseRaces("Human,Dwarf,Heretic,Undead,Elf"), Is.Empty, "All five = no type.");
        Assert.Throws<InvalidDataException>(() => TowerRestockCalculator.ParseRaces("Neutral"));
        Assert.That(TowerRestockCalculator.FormatRaces([WorldRace.Human, WorldRace.Elf]), Is.EqualTo("Human,Elf"));
        Assert.That(TowerRestockCalculator.FormatRaces([]), Is.Null);
        Assert.That(TowerRestockCalculator.ParseWeights("1,2,3,4,500"), Is.EqualTo(new[] { 1, 2, 3, 4, 100 }));
        Assert.Throws<InvalidDataException>(() => TowerRestockCalculator.ParseWeights("1,2"));
    }

    // The tower type goes into saves and comes back; a save without it loads as "no type".
    [Test]
    public async Task TowerRacesSaveRoundTripTest()
    {
        WorldEngine engine = CreateEngine(LargeMap, rules: null, Tower("typed", 2, [WorldRace.Dwarf, WorldRace.Elf], "d1"), Tower("untyped", 10, [], "h1"));
        using MemoryStream stream = new();

        await WorldStateJsonSerializer.SerializeAsync(stream, engine.State);
        stream.Position = 0;
        WorldState actual = await WorldStateJsonSerializer.DeserializeAsync(stream);

        Assert.That(actual, Is.EqualTo(engine.State));
        Assert.That(((WorldMageSite)actual.Sites[new WorldSiteId("typed")]).TowerRaces, Is.EqualTo(new[] { WorldRace.Dwarf, WorldRace.Elf }));

        // An old save: drop the property from the JSON.
        string json = System.Text.Encoding.UTF8.GetString(stream.ToArray());
        Assert.That(json, Does.Contain("\"towerRaces\""));
        System.Text.Json.Nodes.JsonNode root = System.Text.Json.Nodes.JsonNode.Parse(json)!;
        int removed = RemoveProperty(root, "towerRaces");
        Assert.That(removed, Is.EqualTo(2));
        using MemoryStream old = new(System.Text.Encoding.UTF8.GetBytes(root.ToJsonString()));
        WorldState oldState = await WorldStateJsonSerializer.DeserializeAsync(old);
        Assert.That(((WorldMageSite)oldState.Sites[new WorldSiteId("typed")]).TowerRaces, Is.Empty);
        Assert.That(((WorldMageSite)oldState.Sites[new WorldSiteId("typed")]).Spells, Is.EqualTo(new[] { new WorldSpellDefinitionId("d1") }));
    }

    private static int RemoveProperty(System.Text.Json.Nodes.JsonNode? node, string name)
    {
        int count = 0;

        if (node is System.Text.Json.Nodes.JsonObject obj)
        {
            if (obj.Remove(name))
            {
                count++;
            }

            foreach (KeyValuePair<string, System.Text.Json.Nodes.JsonNode?> child in obj.ToList())
            {
                count += RemoveProperty(child.Value, name);
            }
        }
        else if (node is System.Text.Json.Nodes.JsonArray array)
        {
            foreach (System.Text.Json.Nodes.JsonNode? child in array)
            {
                count += RemoveProperty(child, name);
            }
        }

        return count;
    }

    // Real game data: 120 spells, 24 per playable race, 5/5/5/5/4 on levels 1-5, all in the restock pool.
    [Test]
    public void RealSpellPoolTest()
    {
        GlobalDatabase globalDb = GlobalDatabaseLoader.Load(RiseOfTheElves.GlobalDatabasePath);
        ImmutableArray<WorldSpellDefinition> pool = TowerRestockCalculator.GetPool(new GameDefinitionProvider(globalDb));

        Assert.That(pool, Has.Length.EqualTo(120));

        foreach (WorldRace race in TowerRestockCalculator.PlayableRaces)
        {
            Assert.That(Enumerable.Range(1, 5).Select(level => pool.Count(spell => spell.Race == race && spell.Level == level)), Is.EqualTo(new[] { 5, 5, 5, 5, 4 }), race.ToString());
        }
    }

    // Returns the given level roll first and remembers the range it was asked for, then 0 for the spell.
    private sealed class CountingRandom(int roll) : IRandomProvider
    {
        private bool rolled;

        public int LevelRange { get; private set; }

        public int Next() => 0;

        public int Next(int maxValue)
        {
            if (rolled)
            {
                return 0;
            }

            rolled = true;
            LevelRange = maxValue;

            return roll;
        }

        public int Next(int minValue, int maxValue) => minValue;

        public double NextDouble() => 0;

        public void Shuffle<TItem>(TItem[] items)
        {
        }

        public void Shuffle<TItem>(Span<TItem> items)
        {
        }
    }
}
