namespace Gallean.Engine;

internal partial class WorldEngine
{
    /// <summary>
    /// Gallean Upgrade rule for large maps (docs/large-map-shop-restock.md): at the start of every restock round
    /// (every round by default, SRules SHOP_RESTOCK_INTERVAL), every merchant gets one random item drawn by the map's
    /// item type weights, then rarity weights (docs/shop-restock-item-types.md). No stock limit; an item already in stock grows its count.
    /// </summary>
    private sealed class RoundStartedShopRestockRule(IEngineContext context) : WorldEventRule(context)
    {
        public override EventRuleResult<WorldEvent> Visit(WorldRoundStartedEvent ev, WorldState state)
        {
            ScenarioDefinition scenario = Context.Scenario.Definition;

            if (!ShopRestockCalculator.IsRestockRound(state, scenario))
            {
                return EventRuleResult<WorldEvent>.Empty;
            }

            System.Collections.Immutable.ImmutableArray<System.Collections.Immutable.ImmutableArray<System.Collections.Immutable.ImmutableArray<ItemDefinitionId>>> pool = ShopRestockCalculator.GetPool(Context.Definitions, Context.Globals.TalismanCharges);
            System.Collections.Immutable.ImmutableArray<int> weights = ShopRestockCalculator.GetWeights(scenario);
            System.Collections.Immutable.ImmutableArray<int> typeWeights = ShopRestockCalculator.GetTypeWeights(scenario);
            List<WorldEvent> events = [];

            foreach (WorldSite site in state.Sites.Values)
            {
                if (site is WorldMerchantSite && ShopRestockCalculator.Draw(pool, typeWeights, weights, Context.Random) is { } itemId)
                {
                    events.Add(new WorldMerchantItemRestockedEvent(site.Id, itemId));
                }
            }

            return events.Count == 0 ? EventRuleResult<WorldEvent>.Empty : EventRuleResult<WorldEvent>.Append([.. events]);
        }
    }
}
