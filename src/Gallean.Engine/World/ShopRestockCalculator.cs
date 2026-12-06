using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Gallean.Common;

namespace Gallean.Engine;

/// <summary>
/// Gallean Upgrade (docs/large-map-shop-restock.md): on large maps every merchant gets one random item per restock
/// round. The tier is drawn by the map's rarity weights (SRules SHOP_RESTOCK_WEIGHTS, Common to Legendary), then an
/// item of that tier uniformly; both draws use the engine's random provider. Tiers without items are skipped.
/// docs/shop-restock-item-types.md puts an item type draw (SRules SHOP_RESTOCK_TYPE_WEIGHTS) in front of the tier draw.
/// </summary>
internal static class ShopRestockCalculator
{
    public const int TierCount = 5;
    public const int DefaultInterval = 1;
    public const int MaxInterval = 50;
    public const int MaxWeight = 100;

    public static ImmutableArray<int> DefaultWeights { get; } = [50, 25, 15, 7, 3];

    // Item types (docs/shop-restock-item-types.md): one weight per sellable ItemCategory, in enum order (Armor, Jewel,
    // Weapon, Banner, Boost potion, Heal potion, Revive potion, Permanent potion, Scroll, Wand, Valuable, Orb, Talisman,
    // Travel item); Special is never sold. Weights are relative; the defaults are the spec's percentages in tenths of
    // a percent (Valuables 10 % = 100, Heal potion 29.1 % = 291 ...), so they sum to 1001 (rounding of the midpoints).
    public const int TypeCount = 14;
    public const int MaxTypeWeight = 1000;
    private const int CategoryCount = TypeCount + 1;

    public static ImmutableArray<int> DefaultTypeWeights { get; } = [35, 36, 36, 36, 93, 291, 132, 39, 47, 37, 100, 45, 39, 35];

    private static readonly ConditionalWeakTable<IGameDefinitionProvider, Pool> Pools = [];

    // The weights a map uses: its own table, or the defaults when it has none (original scenarios, old maps).
    public static ImmutableArray<int> GetWeights(ScenarioDefinition scenario)
    {
        return scenario.ShopRestockWeights.IsDefaultOrEmpty ? DefaultWeights : scenario.ShopRestockWeights;
    }

    // True when the round that just started (state.TurnInfo.TurnNumber is already the new turn) restocks the shops.
    public static bool IsRestockRound(WorldState state, ScenarioDefinition scenario)
    {
        int interval = scenario.ShopRestockInterval;

        return LargeMapRules.AppliesTo(state.Map) && interval > 0 && state.TurnInfo.TurnNumber % interval == 0;
    }

    public static ItemRarity GetRarity(ItemDefinition definition, int talismanCharges)
    {
        return ItemRarityTable.Items.TryGetValue(definition.Id.Value, out ItemRarity rarity)
            ? rarity
            : ItemRarityTable.GetByPrice(MerchantSiteCalculator.GetItemValue(definition, talismanCharges).Gold);
    }

    public static bool IsEligible(ItemDefinition definition)
    {
        return MerchantSiteCalculator.CanSellItem(definition.Category);
    }

    // Shop-eligible item IDs per type and tier (pool[(int)ItemCategory][(int)ItemRarity]), in item ID order; cached per
    // definition provider. Special has an index but stays empty.
    public static ImmutableArray<ImmutableArray<ImmutableArray<ItemDefinitionId>>> GetPool(IGameDefinitionProvider definitions, int talismanCharges)
    {
        return Pools.GetValue(definitions, provider => new Pool(Build(provider, talismanCharges))).Types;
    }

    private static ImmutableArray<ImmutableArray<ImmutableArray<ItemDefinitionId>>> Build(IGameDefinitionProvider definitions, int talismanCharges)
    {
        List<ItemDefinitionId>[][] types = [.. Enumerable.Range(0, CategoryCount).Select(_ => Enumerable.Range(0, TierCount).Select(_ => new List<ItemDefinitionId>()).ToArray())];

        foreach (ItemDefinition definition in definitions.GetItems().OrderBy(item => item.Id))
        {
            if (IsEligible(definition))
            {
                types[(int)definition.Category][(int)GetRarity(definition, talismanCharges)].Add(definition.Id);
            }
        }

        return [.. types.Select(tiers => tiers.Select(tier => tier.ToImmutableArray()).ToImmutableArray())];
    }

    // One draw (docs/shop-restock-item-types.md): an item type by the type weights among types that can give an item,
    // then a tier of that type by the rarity weights among the tiers it has (renormalised), then a uniform item of it.
    // A type counts only when its weight is above 0 and one of its tiers has items and a weight above 0. Null when
    // nothing can be drawn (all weights 0, or no eligible items).
    public static ItemDefinitionId? Draw(ImmutableArray<ImmutableArray<ImmutableArray<ItemDefinitionId>>> pool, ImmutableArray<int> typeWeights, ImmutableArray<int> tierWeights, IRandomProvider random)
    {
        int total = 0;

        for (int type = 0; type < pool.Length; type++)
        {
            total += GetUsableTypeWeight(pool, typeWeights, tierWeights, type);
        }

        if (total <= 0)
        {
            return null;
        }

        int roll = random.Next(total);

        for (int type = 0; type < pool.Length; type++)
        {
            int weight = GetUsableTypeWeight(pool, typeWeights, tierWeights, type);

            if (roll < weight)
            {
                return DrawTier(pool[type], tierWeights, random);
            }

            roll -= weight;
        }

        return null;
    }

    private static ItemDefinitionId? DrawTier(ImmutableArray<ImmutableArray<ItemDefinitionId>> tiers, ImmutableArray<int> weights, IRandomProvider random)
    {
        int total = 0;

        for (int tier = 0; tier < TierCount; tier++)
        {
            total += GetUsableWeight(tiers, weights, tier);
        }

        if (total <= 0)
        {
            return null;
        }

        int roll = random.Next(total);

        for (int tier = 0; tier < TierCount; tier++)
        {
            int weight = GetUsableWeight(tiers, weights, tier);

            if (roll < weight)
            {
                ImmutableArray<ItemDefinitionId> items = tiers[tier];

                return items[random.Next(items.Length)];
            }

            roll -= weight;
        }

        return null;
    }

    private static int GetUsableTypeWeight(ImmutableArray<ImmutableArray<ImmutableArray<ItemDefinitionId>>> pool, ImmutableArray<int> typeWeights, ImmutableArray<int> tierWeights, int type)
    {
        if (type >= typeWeights.Length || typeWeights[type] <= 0)
        {
            return 0;
        }

        for (int tier = 0; tier < TierCount; tier++)
        {
            if (GetUsableWeight(pool[type], tierWeights, tier) > 0)
            {
                return typeWeights[type];
            }
        }

        return 0;
    }

    private static int GetUsableWeight(ImmutableArray<ImmutableArray<ItemDefinitionId>> tiers, ImmutableArray<int> weights, int tier)
    {
        return tier < weights.Length && tier < tiers.Length && tiers[tier].Length > 0 ? Math.Max(0, weights[tier]) : 0;
    }

    // The type weights a map uses: its own table, or the defaults when it has none.
    public static ImmutableArray<int> GetTypeWeights(ScenarioDefinition scenario)
    {
        return scenario.ShopRestockTypeWeights.IsDefaultOrEmpty ? DefaultTypeWeights : scenario.ShopRestockTypeWeights;
    }

    // Parses SRules SHOP_RESTOCK_TYPE_WEIGHTS: 14 values in ItemCategory order (Armor .. TravelItem, no Special);
    // null or empty = defaults (empty table).
    public static ImmutableArray<int> ParseTypeWeights(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        ImmutableArray<int> values = [.. text.Split(',').Select(part => Math.Clamp(int.Parse(part.Trim(), System.Globalization.CultureInfo.InvariantCulture), 0, MaxTypeWeight))];

        if (values.Length != TypeCount)
        {
            throw new InvalidDataException($"Shop restock type weights need {TypeCount} values, got '{text}'.");
        }

        return values;
    }

    // Parses "50,25,15,7,3" (SRules SHOP_RESTOCK_WEIGHTS); null or empty = defaults (empty table).
    public static ImmutableArray<int> ParseWeights(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        ImmutableArray<int> values = [.. text.Split(',').Select(part => Math.Clamp(int.Parse(part.Trim(), System.Globalization.CultureInfo.InvariantCulture), 0, MaxWeight))];

        if (values.Length != TierCount)
        {
            throw new InvalidDataException($"Shop restock weights need {TierCount} values, got '{text}'.");
        }

        return values;
    }

    public static string? FormatWeights(ImmutableArray<int> weights)
    {
        return weights.IsDefaultOrEmpty ? null : string.Join(",", weights.Select(value => value.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    private sealed record Pool(ImmutableArray<ImmutableArray<ImmutableArray<ItemDefinitionId>>> Types);
}
