using System.Collections.Immutable;
using Gallean.Common;
using Gallean.Entities.GameData;

namespace Gallean.Engine.Tests;

/// <summary>
/// Gallean Upgrade (docs/large-map-shop-restock.md): on large maps every merchant gets one random item per restock
/// round, drawn by rarity weights; maps up to 192x192 never restock.
/// </summary>
public sealed class WorldEngineShopRestockTests
{
    private const int LargeMap = 256;

    // One item per tier: 100 (Common), 700 (Uncommon), 1500 (Rare), 2500 (Epic), 5000 (Legendary) gold.
    private static readonly ItemDefinition[] TierItems =
    [
        Item("common", ItemCategory.PotionHeal, 100),
        Item("uncommon", ItemCategory.Weapon, 700),
        Item("rare", ItemCategory.Armor, 1500),
        Item("epic", ItemCategory.Orb, 2500),
        Item("legendary", ItemCategory.Jewel, 5000)
    ];

    private static ItemDefinition Item(string id, ItemCategory category, int gold)
    {
        return TestHelpers.SimpleItemDefinition(new ItemDefinitionId(id), category) with
        {
            Value = new WorldResourceSet(gold, 0, 0, 0, 0, 0)
        };
    }

    private static WorldMerchantSite Site(string id, int x, params WorldMerchantItem[] items)
    {
        return new WorldMerchantSite(
            new WorldSiteId(id),
            new WorldFootprint(new WorldPosition(x, 2), 3, 3),
            Variant: new WorldObjectVariant(0),
            TitleTextId: new ScenarioTextId("Title"),
            GreetingTextId: new ScenarioTextId("Greeting"),
            [.. items],
            VisitorIds: [],
            AiPriority: 3);
    }

    private static WorldEngine CreateEngine(int mapSize, IEnumerable<ItemDefinition> items, Func<ScenarioDefinition, ScenarioDefinition>? rules, params WorldSite[] sites)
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

        foreach (ItemDefinition item in items)
        {
            builder = builder.WithDefinition(item);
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

    private static int StockCount(WorldEngine engine, string siteId)
    {
        return ((WorldMerchantSite)engine.State.Sites[new WorldSiteId(siteId)]).Items.Sum(item => item.Count);
    }

    [Test]
    public void LargeMapRestocksEveryShopOncePerRoundTest()
    {
        WorldEngine engine = CreateEngine(LargeMap, TierItems, rules: null, Site("shop1", 2), Site("shop2", 10, new WorldMerchantItem(new ItemDefinitionId("rare"), 2)));

        for (int round = 1; round <= 3; round++)
        {
            List<WorldEvent> events = PlayRound(engine);

            WorldMerchantItemRestockedEvent[] restocks = [.. events.OfType<WorldMerchantItemRestockedEvent>()];
            Assert.That(restocks.Select(restock => restock.SiteId.Value), Is.EquivalentTo(new[] { "shop1", "shop2" }), $"Round {round}: one item per shop, not one per player turn.");
            Assert.That(StockCount(engine, "shop1"), Is.EqualTo(round));
            Assert.That(StockCount(engine, "shop2"), Is.EqualTo(2 + round));
        }
    }

    [Test]
    public void ClassicSizeMapNeverRestocksTest()
    {
        WorldEngine engine = CreateEngine(LargeMapRules.MaxClassicMapSize, TierItems, rules: null, Site("shop1", 2, new WorldMerchantItem(new ItemDefinitionId("common"), 1)));

        for (int round = 1; round <= 3; round++)
        {
            Assert.That(PlayRound(engine).OfType<WorldMerchantItemRestockedEvent>(), Is.Empty);
        }

        Assert.That(StockCount(engine, "shop1"), Is.EqualTo(1));
    }

    [Test]
    public void IntervalRestocksEveryNthRoundTest()
    {
        WorldEngine engine = CreateEngine(LargeMap, TierItems, scenario => scenario with { ShopRestockInterval = 3 }, Site("shop1", 2));
        List<int> restockTurns = [];

        for (int round = 1; round <= 7; round++)
        {
            if (PlayRound(engine).OfType<WorldMerchantItemRestockedEvent>().Any())
            {
                restockTurns.Add(engine.State.TurnInfo.TurnNumber);
            }
        }

        Assert.That(restockTurns, Is.EqualTo(new[] { 3, 6 }), "Turns 2-8 started; only multiples of 3 restock.");
        Assert.That(StockCount(engine, "shop1"), Is.EqualTo(2));
    }

    [Test]
    public void ItemInStockGrowsItsCountTest()
    {
        // The only sellable item is in stock already; the Special item is never drawn.
        ItemDefinition[] items = [TierItems[0], Item("quest", ItemCategory.Special, 100)];
        WorldEngine engine = CreateEngine(LargeMap, items, rules: null, Site("shop1", 2, new WorldMerchantItem(new ItemDefinitionId("legendary"), 1), new WorldMerchantItem(new ItemDefinitionId("common"), 4)));

        PlayRound(engine);
        PlayRound(engine);

        WorldMerchantSite site = (WorldMerchantSite)engine.State.Sites[new WorldSiteId("shop1")];
        Assert.That(site.Items, Is.EqualTo(new[] { new WorldMerchantItem(new ItemDefinitionId("legendary"), 1), new WorldMerchantItem(new ItemDefinitionId("common"), 6) }));
    }

    [Test]
    public void ZeroWeightsSwitchRestockOffTest()
    {
        WorldEngine engine = CreateEngine(LargeMap, TierItems, scenario => scenario with { ShopRestockWeights = [0, 0, 0, 0, 0] }, Site("shop1", 2));

        Assert.That(PlayRound(engine).OfType<WorldMerchantItemRestockedEvent>(), Is.Empty);
        Assert.That(StockCount(engine, "shop1"), Is.EqualTo(0));
    }

    [Test]
    public void MapWeightsPickTheTierTest()
    {
        WorldEngine engine = CreateEngine(LargeMap, TierItems, scenario => scenario with { ShopRestockWeights = [0, 0, 0, 0, 1] }, Site("shop1", 2));

        PlayRound(engine);
        PlayRound(engine);

        WorldMerchantSite site = (WorldMerchantSite)engine.State.Sites[new WorldSiteId("shop1")];
        Assert.That(site.Items, Is.EqualTo(new[] { new WorldMerchantItem(new ItemDefinitionId("legendary"), 2) }));
    }

    // Default weights 50/25/15/7/3: the tier roll (0-99) walks the tiers in order, then an item of the tier is drawn.
    [TestCase(0, "common")]
    [TestCase(49, "common")]
    [TestCase(50, "uncommon")]
    [TestCase(74, "uncommon")]
    [TestCase(75, "rare")]
    [TestCase(90, "epic")]
    [TestCase(96, "epic")]
    [TestCase(97, "legendary")]
    [TestCase(99, "legendary")]
    public void DefaultWeightsDrawTest(int roll, string expected)
    {
        ImmutableArray<ImmutableArray<ItemDefinitionId>> pool = ShopRestockCalculator.GetPool(Provider(TierItems), talismanCharges: 5);

        ItemDefinitionId? drawn = ShopRestockCalculator.Draw(pool, ShopRestockCalculator.DefaultWeights, new TestSequenceRandomProvider(roll, 0));

        Assert.That(drawn, Is.EqualTo(new ItemDefinitionId(expected)));
        Assert.That(ShopRestockCalculator.DefaultWeights, Is.EqualTo(new[] { 50, 25, 15, 7, 3 }));
    }

    [Test]
    public void EmptyTierIsSkippedTest()
    {
        // No Uncommon or Rare item: the roll range is 50 + 7 + 3 = 60; 50-56 is Epic, 57-59 Legendary.
        ImmutableArray<ImmutableArray<ItemDefinitionId>> pool = ShopRestockCalculator.GetPool(Provider([TierItems[0], TierItems[3], TierItems[4]]), talismanCharges: 5);
        CountingRandom random = new(56);

        Assert.That(ShopRestockCalculator.Draw(pool, ShopRestockCalculator.DefaultWeights, random), Is.EqualTo(new ItemDefinitionId("epic")));
        Assert.That(random.TierRange, Is.EqualTo(60));
    }

    [Test]
    public void RarityFallsBackToPriceTest()
    {
        // Not in ItemRarityTable: the price thresholds decide; talismans count with their charges (500 x 5 = 2500).
        Assert.That(ShopRestockCalculator.GetRarity(Item("x1", ItemCategory.Weapon, 599), 5), Is.EqualTo(ItemRarity.Common));
        Assert.That(ShopRestockCalculator.GetRarity(Item("x2", ItemCategory.Weapon, 600), 5), Is.EqualTo(ItemRarity.Uncommon));
        Assert.That(ShopRestockCalculator.GetRarity(Item("x3", ItemCategory.Weapon, 1000), 5), Is.EqualTo(ItemRarity.Rare));
        Assert.That(ShopRestockCalculator.GetRarity(Item("x4", ItemCategory.Talisman, 500), 5), Is.EqualTo(ItemRarity.Epic));
        Assert.That(ShopRestockCalculator.GetRarity(Item("x5", ItemCategory.Weapon, 4000), 5), Is.EqualTo(ItemRarity.Legendary));
        // In the table, the table wins: G000IG0001 is a 400-gold potion listed as Common.
        Assert.That(ShopRestockCalculator.GetRarity(Item("G000IG0001", ItemCategory.PotionHeal, 99999), 5), Is.EqualTo(ItemRarity.Common));
    }

    // The editable table covers every item a shop can sell in the real game data, and no Special item.
    [Test]
    public void RarityTableCoversRealItemsTest()
    {
        GlobalDatabase globalDb = GlobalDatabaseLoader.Load(RiseOfTheElves.GlobalDatabasePath);
        IGameDefinitionProvider definitions = new GameDefinitionProvider(globalDb);
        ItemDefinition[] all = [.. definitions.GetItems()];
        ItemDefinition[] eligible = [.. all.Where(ShopRestockCalculator.IsEligible)];

        Assert.That(eligible.Where(item => !ItemRarityTable.Items.ContainsKey(item.Id.Value)).Select(item => item.Id.Value), Is.Empty);
        Assert.That(all.Where(item => item.Category == ItemCategory.Special && ItemRarityTable.Items.ContainsKey(item.Id.Value)), Is.Empty);
        Assert.That(ItemRarityTable.Items.Count, Is.EqualTo(eligible.Length));

        ImmutableArray<ImmutableArray<ItemDefinitionId>> pool = ShopRestockCalculator.GetPool(definitions, new GlobalVariables().TalismanCharges);
        Assert.That(pool.Select(tier => tier.Length), Is.All.GreaterThan(0), "Every tier has items to draw.");
        Assert.That(pool.Sum(tier => tier.Length), Is.EqualTo(eligible.Length));
    }

    private static IGameDefinitionProvider Provider(IEnumerable<ItemDefinition> items)
    {
        return new TestGameDefinitionProvider([], [], [], [], [], [], [], items, [], [], [], [], [], [], [], []);
    }

    // Returns the given tier roll first and remembers the range it was asked for, then 0 for the item.
    private sealed class CountingRandom(int roll) : IRandomProvider
    {
        private bool rolled;

        public int TierRange { get; private set; }

        public int Next() => 0;

        public int Next(int maxValue)
        {
            if (rolled)
            {
                return 0;
            }

            rolled = true;
            TierRange = maxValue;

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
