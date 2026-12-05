namespace Gallean.Engine;

// Gallean Upgrade (docs/large-map-shop-restock.md): how rare a shop item is. Shop restocks on large maps draw the tier
// by the map's rarity weights first, then an item of that tier.
public enum ItemRarity
{
    Common,
    Uncommon,
    Rare,
    Epic,
    Legendary
}
