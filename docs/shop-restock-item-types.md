# Shop restock: weights by item type

Status: phase 1 (engine) merged into gallean-upgrade (980faff8); phase 2 (editor Item types window) next.

## Decisions

1. **Valuables stay in shops** (user: thieves can steal them and sell them back; later maybe smelting / gems for crafting). Default share **10 %** of new items, a per-map setting; a map without the setting uses 10 %.

2. **Other 90 % = midpoint between the saga mix and equal shares (Q2: option C).** Default type weights (percent): Valuables 10, Heal potion 29.1, Revive potion 13.2, Boost potion 9.3, Scroll 4.7, Orb 4.5, Permanent potion 3.9, Talisman 3.9, Wand 3.7, Jewel 3.6, Weapon 3.6, Banner 3.6, Armor 3.5, Travel item 3.5 (each = (saga share of the 90 % + 90/13) / 2). All per-map settings; unset = these defaults.
3. **Rarity inside a type (taken while planning, change on request):** after the type, the tier is drawn with the existing rarity weights (50/25/15/7/3) over the tiers that type has, renormalised (talismans have no Common/Uncommon; heal potions only Common/Uncommon).
4. **Editor (Q3: option B).** An "Item types" button in the economy panel's Shops block opens a separate window with the 14 type weights and each type's chance in percent; the Shops block stays short.

Decisions taken while building phase 1 (change on request):

5. **Integer weights in tenths of a percent.** SRules `SHOP_RESTOCK_TYPE_WEIGHTS` holds 14 comma-separated integers in `ItemCategory` order (Armor, Jewel, Weapon, Banner, Boost potion, Heal potion, Revive potion, Permanent potion, Scroll, Wand, Valuable, Orb, Talisman, Travel item; Special has no slot); null = defaults `35,36,36,36,93,291,132,39,47,37,100,45,39,35`. They sum to 1001 (rounded midpoints); weights are relative, so that is harmless. Each value 0-1000.
6. **A type counts only if it can give an item:** weight above 0 and at least one tier with items and a rarity weight above 0. Otherwise it is skipped and the others are renormalised (so rarity weights "only Legendary" still always draw). All type weights 0 = no new items, like all rarity weights 0.
7. **Rarity table untouched.** The tier draw inside a type uses the existing `SHOP_RESTOCK_WEIGHTS` (default 50/25/15/7/3).

## Phases

1. ~~Engine: type weights (SRules column, defaults above), type -> tier -> item draw, tests, re-measure the mix (~0.5 day).~~ Done.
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

## Phase 1 — done

- Merged: 980faff8 (topic already contained gallean-upgrade 1338753f; full non-visual suite rerun by the parent before merging: Engine 3459, Client 1879, all green).
- Commit: engine 26cb1f66 (branch `upgrade/item-type-weights`, pushed; not merged into gallean-upgrade).
- Built: `ShopRestockCalculator` pool is now per item type and tier, `Draw(pool, typeWeights, tierWeights, random)` draws type -> tier -> uniform item (three `Context.Random` calls), `DefaultTypeWeights`, `ParseTypeWeights`, `GetTypeWeights`; `ScenarioDefinition.ShopRestockTypeWeights` from the new trailing SRules column `SHOP_RESTOCK_TYPE_WEIGHTS`; editor model `CustomMap.ShopRestockTypeWeights` + `SetShopRestockTypeWeights` (14 values or none, clamped 0-1000), Clone, writer (null when default) and `CustomMapStore.Open` read-back, so the round trip is tested before the phase 2 window exists.
- Tests (28 new): `WorldEngineShopRestockTests` (27: default values and sum 1001, 14 boundary draws over the default type range 0-1000, type without items skipped (range 391), type whose tiers all weigh 0 skipped, tier renormalised within the type (range 22), all-zero type weights = off in the draw and in a game round, map type weights pick the type, defaults when absent, parse/clamp/format, real-data simulation) and `CustomMapTests.ShopRestockTypeWeightsRulesTest` (defaults written as null, set/clamp/throw, clone, save/reopen/load, back to defaults). Existing tests changed: `DefaultWeightsDrawTest` and `EmptyTierIsSkippedTest` now use five weapons (one type) and feed a type roll first, because the draw makes a type roll before the tier roll; `RarityTableCoversRealItemsTest` sums the new per-type pool. Full non-visual suite green: 6232 passed (Engine 3459, Client 1879, Scenarios 99, Entities 42, Packer 186, Umbra 247 + 7 skipped, others unchanged). No AI or client code touched; S099 maps are below the large-map threshold, so no CSV diff.
- Measured mix (200 000 simulated draws over the real `GItem.json`, default weights, seed 12345): Heal potion 29.1 %, Revive potion 13.1 %, Valuables 10.1 %, Boost potion 9.2 %, Scroll 4.8 %, Orb 4.5 %, Permanent potion 3.9 %, Talisman 3.9 %, Wand 3.6 %, Weapon 3.6 %, Jewel 3.6 %, Armor 3.6 %, Banner 3.6 %, Travel item 3.5 %; every type within 0.1 points of its default. Before: Scroll 47.4 %, Heal potion 1.4 %.
- Headless real map: S600 "Middle-earth" 320x320 (old SRules without the column, opened and saved through the editor model: column written as null), seeded random, 6 rounds: both merchants +6 (13 -> 19, 10 -> 16); items Heal potion x5, Valuable x2, Scroll x2, Banner, Talisman, Revive potion.
- Known limits: few types have only one tier (Revive potion: one Common item; Permanent potions: all Uncommon), so their rarity weights cannot vary; the editor window is phase 2.
