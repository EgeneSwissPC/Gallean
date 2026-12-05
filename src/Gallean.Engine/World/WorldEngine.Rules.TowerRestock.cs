using System.Collections.Immutable;

namespace Gallean.Engine;

internal partial class WorldEngine
{
    /// <summary>
    /// Gallean Upgrade rule for large maps (docs/large-map-tower-restock.md): at the start of every tower restock round
    /// (every round by default, SRules TOWER_RESTOCK_INTERVAL), every mage tower gains one spell it doesn't sell yet,
    /// of its type's races, drawn by the map's spell level weights. A tower that sells every such spell stops.
    /// </summary>
    private sealed class RoundStartedTowerRestockRule(IEngineContext context) : WorldEventRule(context)
    {
        public override EventRuleResult<WorldEvent> Visit(WorldRoundStartedEvent ev, WorldState state)
        {
            ScenarioDefinition scenario = Context.Scenario.Definition;

            if (!TowerRestockCalculator.IsRestockRound(state, scenario))
            {
                return EventRuleResult<WorldEvent>.Empty;
            }

            ImmutableArray<WorldSpellDefinition> pool = TowerRestockCalculator.GetPool(Context.Definitions);
            ImmutableArray<int> weights = TowerRestockCalculator.GetWeights(scenario);
            List<WorldEvent> events = [];

            foreach (WorldSite site in state.Sites.Values)
            {
                if (site is WorldMageSite tower && TowerRestockCalculator.Draw(tower, pool, weights, Context.Random) is { } spellId)
                {
                    events.Add(new WorldMageSpellRestockedEvent(site.Id, spellId));
                }
            }

            return events.Count == 0 ? EventRuleResult<WorldEvent>.Empty : EventRuleResult<WorldEvent>.Append([.. events]);
        }
    }
}
