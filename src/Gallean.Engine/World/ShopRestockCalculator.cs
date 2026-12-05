using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Gallean.Common;

namespace Gallean.Engine;

/// <summary>
/// Gallean Upgrade (docs/large-map-shop-restock.md): on large maps every merchant gets one random item per restock
/// round. The tier is drawn by the map's rarity weights (SRules SHOP_RESTOCK_WEIGHTS, Common to Legendary), then an
/// item of that tier uniformly; both draws use the engine's random provider. Tiers without items are skipped.
/// </summary>
internal static class ShopRestockCalculator
{
    public const int TierCount = 5;
    public const int DefaultInterval = 1;
    public const int MaxInterval = 50;
    public const int MaxWeight = 100;

    public static ImmutableArray<int> DefaultWeights { get; } = [50, 25, 15, 7, 3];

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

    // Shop-eligible item IDs per tier (index = (int)ItemRarity), in item ID order; cached per definition provider.
    public static ImmutableArray<ImmutableArray<ItemDefinitionId>> GetPool(IGameDefinitionProvider definitions, int talismanCharges)
    {
        return Pools.GetValue(definitions, provider => new Pool(Build(provider, talismanCharges))).Tiers;
    }

    private static ImmutableArray<ImmutableArray<ItemDefinitionId>> Build(IGameDefinitionProvider definitions, int talismanCharges)
    {
        List<ItemDefinitionId>[] tiers = [.. Enumerable.Range(0, TierCount).Select(_ => new List<ItemDefinitionId>())];

        foreach (ItemDefinition definition in definitions.GetItems().OrderBy(item => item.Id))
        {
            if (IsEligible(definition))
            {
                tiers[(int)GetRarity(definition, talismanCharges)].Add(definition.Id);
            }
        }

        return [.. tiers.Select(tier => tier.ToImmutableArray())];
    }

    // One draw: a tier by weight among tiers that have items, then an item of it. Null when nothing can be drawn
    // (all weights 0, or no eligible items).
    public static ItemDefinitionId? Draw(ImmutableArray<ImmutableArray<ItemDefinitionId>> pool, ImmutableArray<int> weights, IRandomProvider random)
    {
        int total = 0;

        for (int tier = 0; tier < TierCount; tier++)
        {
            total += GetUsableWeight(pool, weights, tier);
        }

        if (total <= 0)
        {
            return null;
        }

        int roll = random.Next(total);

        for (int tier = 0; tier < TierCount; tier++)
        {
            int weight = GetUsableWeight(pool, weights, tier);

            if (roll < weight)
            {
                ImmutableArray<ItemDefinitionId> items = pool[tier];

                return items[random.Next(items.Length)];
            }

            roll -= weight;
        }

        return null;
    }

    private static int GetUsableWeight(ImmutableArray<ImmutableArray<ItemDefinitionId>> pool, ImmutableArray<int> weights, int tier)
    {
        return tier < weights.Length && tier < pool.Length && pool[tier].Length > 0 ? Math.Max(0, weights[tier]) : 0;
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

    private sealed record Pool(ImmutableArray<ImmutableArray<ItemDefinitionId>> Tiers);
}
