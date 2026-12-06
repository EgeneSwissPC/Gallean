# Shop restock: weights by item type

Status: spec complete, all questions answered; nothing built. Branch `upgrade/item-type-weights`. Extends `docs/large-map-shop-restock.md` (merged).

## Decisions

1. **Valuables stay in shops** (user: thieves can steal them and sell them back; later maybe smelting / gems for crafting). Default share **10 %** of new items, a per-map setting; a map without the setting uses 10 %.

2. **Other 90 % = midpoint between the saga mix and equal shares (Q2: option C).** Default type weights (percent): Valuables 10, Heal potion 29.1, Revive potion 13.2, Boost potion 9.3, Scroll 4.7, Orb 4.5, Permanent potion 3.9, Talisman 3.9, Wand 3.7, Jewel 3.6, Weapon 3.6, Banner 3.6, Armor 3.5, Travel item 3.5 (each = (saga share of the 90 % + 90/13) / 2). All per-map settings; unset = these defaults.
3. **Rarity inside a type (taken while planning, change on request):** after the type, the tier is drawn with the existing rarity weights (50/25/15/7/3) over the tiers that type has, renormalised (talismans have no Common/Uncommon; heal potions only Common/Uncommon).
4. **Editor (Q3: option B).** An "Item types" button in the economy panel's Shops block opens a separate window with the 14 type weights and each type's chance in percent; the Shops block stays short.

## Phases

1. Engine: type weights (SRules column, defaults above), type -> tier -> item draw, tests, re-measure the mix (~0.5 day).
2. Map editor: Item types window, visual tests, real-client check (~0.5-1 day).

## The problem today

The restock draws a rarity tier (50/25/15/7/3), then a uniform item of that tier. Item types end up weighted by how many items each type has, not by design: scrolls are 120 of the 306 shop-eligible items, so new items are about 47 % scrolls.

Current restock mix by type (computed from the tier weights and `GItem.json`): Scroll 47.4 %, Orb 16.4 %, Boost potion 7.7 %, Talisman 6.0 %, Wand 4.5 %, Jewel 3.4 %, Weapon 3.1 %, Valuable 2.8 %, Banner 1.9 %, Armor 1.7 %, Permanent potion 1.5 %, Heal potion 1.4 %, Travel item 1.4 %, Revive potion 0.6 %.

The original saga's shops (50 campaign scenarios, 169 merchants, 5318 items counting stock): Heal potion 57.2 %, Revive potion 21.6 %, Boost potion 13.0 %, Scroll 2.7 %, Orb 2.3 %, Talisman 1.0 %, Permanent potion 0.9 %, Wand 0.4 %, Banner 0.3 %, Jewel 0.3 %, Weapon 0.2 %, Travel item 0.1 %, Armor 0.1 %, valuables 0 %. All 108 original scenarios look the same. Valuables never appear in an original shop; they are loot (about 1430 in bags/inventories, 110 ruin rewards, 29 event rewards). Data: `~/work/gallean-tools/out/saga-shop-stock-by-type.csv`.

Thieves: `StealItemThiefActionResolver` can take any item a merchant stocks (no category check); stolen items sell at `SELL_RATIO` 20 % of value.

## Proposal (draft)

Draw the item type first by per-map type weights, then the rarity tier within that type, then a uniform item. Valuables weight default 10.

## Open questions

- ~~2. Mix of the other 90 %~~ Answered: midpoint (Decision 2).
- ~~3. Where the 14 type weights live in the editor.~~ Answered: separate window (Decision 4).
