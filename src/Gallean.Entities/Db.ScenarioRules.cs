using System.Text.Json.Serialization;

namespace Gallean.Entities;

public static partial class Db
{
    // Gallean Upgrade: per-map rules the original format has no field for (written by the map editor; original
    // scenarios have no SRules.json, so every rule keeps its default there).
    [ScenarioDataFile("SRules.json", PerScenario = true)]
    public record ScenarioRules(
        [property: ScenarioKey, JsonPropertyName("NO_SCEN")] ScenarioId ScenarioId,
        [property: DataKey, JsonPropertyName("RULES_ID")] Id RulesId,
        [property: JsonPropertyName("SPELL_MARKUP")] int ForeignSpellMarkup,
        [property: JsonPropertyName("NEUTRAL_KINDS")] bool NeutralKinds,
        // Town income (docs/town-income.md): gold per turn for town levels 1-5, comma-separated; null = off.
        [property: JsonPropertyName("TOWN_INCOME")] string? TownIncome = null,
        // Neutral economy (docs/town-income.md phase 4): neutral sides buy units, leaders and village upgrades.
        [property: JsonPropertyName("NEUTRAL_BUYING")] bool? NeutralBuying = null,
        // Units per village level a neutral side keeps before it upgrades villages; null = 3.
        [property: JsonPropertyName("NEUTRAL_UNIT_FACTOR")] int? NeutralUnitFactor = null,
        // Neutral armies (phase 5): hunt radius around home, town radius, and the strength margin in percent.
        [property: JsonPropertyName("NEUTRAL_ARMY_RADIUS")] int? NeutralArmyRadius = null,
        [property: JsonPropertyName("NEUTRAL_TOWN_RADIUS")] int? NeutralTownRadius = null,
        [property: JsonPropertyName("NEUTRAL_ATTACK_MARGIN")] int? NeutralAttackMargin = null,
        // Mine upgrades on large maps (docs/large-map-economy.md), comma-separated; null = defaults: income for levels
        // 1-5, gold cost and turns of the upgrades to levels 2-5.
        [property: JsonPropertyName("MINE_INCOME")] string? MineIncome = null,
        [property: JsonPropertyName("MINE_UPGRADE_COST")] string? MineUpgradeCost = null,
        [property: JsonPropertyName("MINE_UPGRADE_TURNS")] string? MineUpgradeTurns = null,
        // Shop restock on large maps (docs/large-map-shop-restock.md): rarity weights Common..Legendary,
        // comma-separated (null = 50,25,15,7,3), and rounds between new items (null = 1).
        [property: JsonPropertyName("SHOP_RESTOCK_WEIGHTS")] string? ShopRestockWeights = null,
        [property: JsonPropertyName("SHOP_RESTOCK_INTERVAL")] int? ShopRestockInterval = null,
        // Mage tower restock on large maps (docs/large-map-tower-restock.md): spell level weights 1-5,
        // comma-separated (null = 35,25,20,12,8), and rounds between new spells (null = 1).
        [property: JsonPropertyName("TOWER_RESTOCK_WEIGHTS")] string? TowerRestockWeights = null,
        [property: JsonPropertyName("TOWER_RESTOCK_INTERVAL")] int? TowerRestockInterval = null,
        // Shop restock item types (docs/shop-restock-item-types.md): 14 relative weights in ItemCategory order
        // (Armor .. Travel item, no Special), comma-separated; null = defaults (tenths of a percent, Valuables 100).
        [property: JsonPropertyName("SHOP_RESTOCK_TYPE_WEIGHTS")] string? ShopRestockTypeWeights = null
    )
    {
        // Unit group POS order (v0.21.0 merge): 1 = GridPositionDecoder's order (0 = front top); null = an editor map
        // saved before the merge (0 = front bottom), read in the old order until it is saved again.
        [JsonPropertyName("GRID_ORDER")]
        public int? GridOrder { get; init; }
    }
}
