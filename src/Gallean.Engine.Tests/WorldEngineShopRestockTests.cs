using System.Collections.Immutable;
using Gallean.Common;
using Gallean.Entities.GameData;
using Pool = System.Collections.Immutable.ImmutableArray<System.Collections.Immutable.ImmutableArray<System.Collections.Immutable.ImmutableArray<Gallean.Engine.Contracts.ItemDefinitionId>>>;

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

    // The same five tiers, all weapons (one item type), for tier draw tests.
    private static readonly ItemDefinition[] TierWeapons =
    [
        Item("w-common", ItemCategory.Weapon, 100),
        Item("w-uncommon", ItemCategory.Weapon, 700),
        Item("w-rare", ItemCategory.Weapon, 1500),
        Item("w-epic", ItemCategory.Weapon, 2500),
        Item("w-legendary", ItemCategory.Weapon, 5000)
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
    // Since docs/shop-restock-item-types.md a type roll comes first: all five items are weapons here, so the type roll
    // (0) always picks Weapon and the tier roll is the second value.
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
        Pool pool = ShopRestockCalculator.GetPool(Provider(TierWeapons), talismanCharges: 5);

        ItemDefinitionId? drawn = ShopRestockCalculator.Draw(pool, ShopRestockCalculator.DefaultTypeWeights, ShopRestockCalculator.DefaultWeights, new TestSequenceRandomProvider(0, roll, 0));

        Assert.That(drawn, Is.EqualTo(new ItemDefinitionId("w-" + expected)));
        Assert.That(ShopRestockCalculator.DefaultWeights, Is.EqualTo(new[] { 50, 25, 15, 7, 3 }));
    }

    [Test]
    public void EmptyTierIsSkippedTest()
    {
        // No Uncommon or Rare weapon: the tier roll range is 50 + 7 + 3 = 60; 50-56 is Epic, 57-59 Legendary.
        Pool pool = ShopRestockCalculator.GetPool(Provider([TierWeapons[0], TierWeapons[3], TierWeapons[4]]), talismanCharges: 5);
        RecordingRandom random = new(0, 56, 0);

        Assert.That(ShopRestockCalculator.Draw(pool, ShopRestockCalculator.DefaultTypeWeights, ShopRestockCalculator.DefaultWeights, random), Is.EqualTo(new ItemDefinitionId("w-epic")));
        Assert.That(random.Ranges, Is.EqualTo(new[] { 36, 60, 1 }), "Only Weapon can give an item (weight 36); tiers renormalised to 60.");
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
        GlobalDatabase globalDb = GlobalDatabaseLoader.Load(GameDataCommon.Path);
        IGameDefinitionProvider definitions = new GameDefinitionProvider(globalDb, modId: null);
        ItemDefinition[] all = [.. definitions.GetItems()];
        ItemDefinition[] eligible = [.. all.Where(ShopRestockCalculator.IsEligible)];

        Assert.That(eligible.Where(item => !ItemRarityTable.Items.ContainsKey(item.Id.Value)).Select(item => item.Id.Value), Is.Empty);
        Assert.That(all.Where(item => item.Category == ItemCategory.Special && ItemRarityTable.Items.ContainsKey(item.Id.Value)), Is.Empty);
        Assert.That(ItemRarityTable.Items.Count, Is.EqualTo(eligible.Length));

        Pool pool = ShopRestockCalculator.GetPool(definitions, new GlobalVariables().TalismanCharges);
        Assert.That(Enumerable.Range(0, ShopRestockCalculator.TierCount).Select(tier => pool.Sum(type => type[tier].Length)), Is.All.GreaterThan(0), "Every tier has items to draw.");
        Assert.That(pool.Sum(type => type.Sum(tier => tier.Length)), Is.EqualTo(eligible.Length));
        Assert.That(pool[(int)ItemCategory.Special].Sum(tier => tier.Length), Is.Zero);
    }

    // ---- Item types (docs/shop-restock-item-types.md) ----

    // One Common item per sellable type, in ItemCategory order (the talisman's 100 gold x 5 charges is still Common).
    private static readonly ItemDefinition[] TypeItems = [.. Enum.GetValues<ItemCategory>().Where(category => category != ItemCategory.Special).Select(category => Item("t-" + category, category, 100))];

    [Test]
    public void DefaultTypeWeightsTest()
    {
        // Spec Decision 2 in tenths of a percent, ItemCategory order: Armor 3.5, Jewel 3.6, Weapon 3.6, Banner 3.6,
        // Boost 9.3, Heal 29.1, Revive 13.2, Permanent 3.9, Scroll 4.7, Wand 3.7, Valuables 10, Orb 4.5, Talisman 3.9,
        // Travel 3.5.
        Assert.That(ShopRestockCalculator.DefaultTypeWeights, Is.EqualTo(new[] { 35, 36, 36, 36, 93, 291, 132, 39, 47, 37, 100, 45, 39, 35 }));
        Assert.That(ShopRestockCalculator.DefaultTypeWeights.Length, Is.EqualTo(ShopRestockCalculator.TypeCount));
        Assert.That(ShopRestockCalculator.DefaultTypeWeights.Sum(), Is.EqualTo(1001), "Midpoints rounded to tenths; weights are relative.");
        Assert.That((int)ItemCategory.Special, Is.EqualTo(ShopRestockCalculator.TypeCount), "Special is the last category and has no weight.");
    }

    // Default type weights (range 1001): Armor 0-34, Jewel 35-70, Weapon 71-106, Banner 107-142, Boost 143-235,
    // Heal 236-526, Revive 527-658, Permanent 659-697, Scroll 698-744, Wand 745-781, Valuable 782-881, Orb 882-926,
    // Talisman 927-965, Travel 966-1000.
    [TestCase(0, ItemCategory.Armor)]
    [TestCase(34, ItemCategory.Armor)]
    [TestCase(35, ItemCategory.Jewel)]
    [TestCase(235, ItemCategory.PotionTemporaryBoost)]
    [TestCase(236, ItemCategory.PotionHeal)]
    [TestCase(526, ItemCategory.PotionHeal)]
    [TestCase(527, ItemCategory.PotionRevive)]
    [TestCase(781, ItemCategory.Wand)]
    [TestCase(782, ItemCategory.Valuable)]
    [TestCase(881, ItemCategory.Valuable)]
    [TestCase(882, ItemCategory.Orb)]
    [TestCase(965, ItemCategory.Talisman)]
    [TestCase(966, ItemCategory.TravelItem)]
    [TestCase(1000, ItemCategory.TravelItem)]
    public void DefaultTypeWeightsDrawTest(int roll, ItemCategory expected)
    {
        Pool pool = ShopRestockCalculator.GetPool(Provider(TypeItems), talismanCharges: 5);
        RecordingRandom random = new(roll, 0, 0);

        Assert.That(ShopRestockCalculator.Draw(pool, ShopRestockCalculator.DefaultTypeWeights, ShopRestockCalculator.DefaultWeights, random), Is.EqualTo(new ItemDefinitionId("t-" + expected)));
        Assert.That(random.Ranges, Is.EqualTo(new[] { 1001, 50, 1 }), "Type range 1001; each type has only a Common item, so the tier range is 50.");
    }

    [TestCase(290, "t-PotionHeal")]
    [TestCase(291, "t-Valuable")]
    [TestCase(390, "t-Valuable")]
    public void TypeWithoutItemsIsSkippedTest(int roll, string expected)
    {
        // Only heal potions (291) and valuables (100) exist: the type range renormalises to 391.
        Pool pool = ShopRestockCalculator.GetPool(Provider([Item("t-PotionHeal", ItemCategory.PotionHeal, 100), Item("t-Valuable", ItemCategory.Valuable, 100)]), talismanCharges: 5);
        RecordingRandom random = new(roll, 0, 0);

        Assert.That(ShopRestockCalculator.Draw(pool, ShopRestockCalculator.DefaultTypeWeights, ShopRestockCalculator.DefaultWeights, random), Is.EqualTo(new ItemDefinitionId(expected)));
        Assert.That(random.Ranges[0], Is.EqualTo(391));
    }

    [Test]
    public void TypeWhoseTiersAreAllZeroIsSkippedTest()
    {
        // Rarity weights only Legendary: the Common heal potion's type can give nothing, so only Jewel (36) counts.
        Pool pool = ShopRestockCalculator.GetPool(Provider(TierItems), talismanCharges: 5);
        RecordingRandom random = new(35, 0, 0);

        Assert.That(ShopRestockCalculator.Draw(pool, ShopRestockCalculator.DefaultTypeWeights, [0, 0, 0, 0, 1], random), Is.EqualTo(new ItemDefinitionId("legendary")));
        Assert.That(random.Ranges, Is.EqualTo(new[] { 36, 1, 1 }));
    }

    [TestCase(14, "w-rare")]
    [TestCase(15, "w-epic")]
    [TestCase(21, "w-epic")]
    public void TierIsRenormalisedWithinTheTypeTest(int roll, string expected)
    {
        // Weapons only in Rare (15) and Epic (7); a Common heal potion exists but belongs to another type. Weapon type
        // is roll 0-35 of 36 + 291 = 327; its tier range is 22, not the global 100 or 72.
        Pool pool = ShopRestockCalculator.GetPool(Provider([TierWeapons[2], TierWeapons[3], TierItems[0]]), talismanCharges: 5);
        RecordingRandom random = new(0, roll, 0);

        Assert.That(ShopRestockCalculator.Draw(pool, ShopRestockCalculator.DefaultTypeWeights, ShopRestockCalculator.DefaultWeights, random), Is.EqualTo(new ItemDefinitionId(expected)));
        Assert.That(random.Ranges, Is.EqualTo(new[] { 327, 22, 1 }));
    }

    [Test]
    public void ZeroTypeWeightsSwitchRestockOffTest()
    {
        Pool pool = ShopRestockCalculator.GetPool(Provider(TypeItems), talismanCharges: 5);
        Assert.That(ShopRestockCalculator.Draw(pool, [.. new int[ShopRestockCalculator.TypeCount]], ShopRestockCalculator.DefaultWeights, new RecordingRandom()), Is.Null);

        WorldEngine engine = CreateEngine(LargeMap, TierItems, scenario => scenario with { ShopRestockTypeWeights = [.. new int[ShopRestockCalculator.TypeCount]] }, Site("shop1", 2));

        Assert.That(PlayRound(engine).OfType<WorldMerchantItemRestockedEvent>(), Is.Empty);
        Assert.That(StockCount(engine, "shop1"), Is.EqualTo(0));
    }

    [Test]
    public void MapTypeWeightsPickTheTypeTest()
    {
        // Only Orb has a weight: the orb (Epic) is drawn every round although its tier weight is only 7.
        int[] weights = new int[ShopRestockCalculator.TypeCount];
        weights[(int)ItemCategory.Orb] = 1;
        WorldEngine engine = CreateEngine(LargeMap, TierItems, scenario => scenario with { ShopRestockTypeWeights = [.. weights] }, Site("shop1", 2));

        PlayRound(engine);
        PlayRound(engine);

        WorldMerchantSite site = (WorldMerchantSite)engine.State.Sites[new WorldSiteId("shop1")];
        Assert.That(site.Items, Is.EqualTo(new[] { new WorldMerchantItem(new ItemDefinitionId("epic"), 2) }));
    }

    [Test]
    public void TypeWeightsDefaultWhenAbsentTest()
    {
        ScenarioTextId text = new("T");
        ScenarioDefinition scenario = new(new ScenarioId("S000SC0000"), new ScenarioInfoTexts(text, Description: null, text, text, text, text, text), 0, 0, 0, NextScenarioId: null);
        Assert.That(ShopRestockCalculator.GetTypeWeights(scenario), Is.EqualTo(ShopRestockCalculator.DefaultTypeWeights));
        int[] own = [1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2];
        Assert.That(ShopRestockCalculator.GetTypeWeights(scenario with { ShopRestockTypeWeights = [.. own] }), Is.EqualTo(own));
    }

    [Test]
    public void ParseTypeWeightsTest()
    {
        Assert.That(ShopRestockCalculator.ParseTypeWeights(null), Is.Empty);
        Assert.That(ShopRestockCalculator.ParseTypeWeights(" "), Is.Empty);
        Assert.That(ShopRestockCalculator.ParseTypeWeights("35,36,36,36,93,291,132,39,47,37,100,45,39,35"), Is.EqualTo(ShopRestockCalculator.DefaultTypeWeights));
        Assert.That(ShopRestockCalculator.ParseTypeWeights(" 5000, -3,0,0,0,0,0,0,0,0,0,0,0,1"), Is.EqualTo(new[] { 1000, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1 }), "Values clamp to 0-1000.");
        Assert.Throws<InvalidDataException>(() => ShopRestockCalculator.ParseTypeWeights("1,2,3,4,5"));
        Assert.That(ShopRestockCalculator.FormatWeights(ShopRestockCalculator.DefaultTypeWeights), Is.EqualTo("35,36,36,36,93,291,132,39,47,37,100,45,39,35"));
    }

    // Over the real Globals/GItem.json, 200 000 draws with the default weights give each type its weight / 1001
    // (every sellable type has items), within 0.5 percentage points, and the tier mix of each type follows its tiers.
    [Test]
    public void RealItemsTypeMixMatchesDefaultsTest()
    {
        GlobalDatabase globalDb = GlobalDatabaseLoader.Load(GameDataCommon.Path);
        IGameDefinitionProvider definitions = new GameDefinitionProvider(globalDb, modId: null);
        Dictionary<ItemDefinitionId, ItemCategory> categories = definitions.GetItems().ToDictionary(item => item.Id, item => item.Category);
        Pool pool = ShopRestockCalculator.GetPool(definitions, new GlobalVariables().TalismanCharges);
        RandomProvider random = new(12345);
        const int Draws = 200_000;
        int[] counts = new int[ShopRestockCalculator.TypeCount];

        for (int i = 0; i < Draws; i++)
        {
            counts[(int)categories[ShopRestockCalculator.Draw(pool, ShopRestockCalculator.DefaultTypeWeights, ShopRestockCalculator.DefaultWeights, random)!.Value]]++;
        }

        int total = ShopRestockCalculator.DefaultTypeWeights.Sum();

        foreach (int type in Enumerable.Range(0, ShopRestockCalculator.TypeCount).OrderByDescending(type => counts[type]))
        {
            double measured = 100.0 * counts[type] / Draws;
            double expected = 100.0 * ShopRestockCalculator.DefaultTypeWeights[type] / total;
            int items = pool[type].Sum(tier => tier.Length);
            TestContext.Out.WriteLine(FormattableString.Invariant($"{(ItemCategory)type,-22} {measured,5:F1} % (expected {expected,4:F1} %, {items} items, tiers {string.Join("/", pool[type].Select(tier => tier.Length))})"));
            Assert.That(items, Is.GreaterThan(0), $"{(ItemCategory)type} has items.");
            Assert.That(measured, Is.EqualTo(expected).Within(0.5), $"{(ItemCategory)type}");
        }
    }

    private static IGameDefinitionProvider Provider(IEnumerable<ItemDefinition> items)
    {
        return new TestGameDefinitionProvider([], [], [], [], [], [], [], [], items, [], [], [], [], [], [], [], [], []);
    }

    // Returns the given values in order (0 when they run out) and records every range it was asked for.
    private sealed class RecordingRandom(params int[] values) : IRandomProvider
    {
        private readonly Queue<int> values = new(values);

        public List<int> Ranges { get; } = [];

        public int Next() => 0;

        public int Next(int maxValue)
        {
            Ranges.Add(maxValue);

            return values.Count > 0 ? values.Dequeue() : 0;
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
