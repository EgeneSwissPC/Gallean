# Large-map shop restock with item rarity

Status: phases 1 (engine) and 2 (map editor) done and merged into gallean-upgrade (cf3fe524).

## Decisions

User's wishes (Egene, voice):

1. **Rarity.** Every shop-eligible item gets one of 5 tiers: Common, Uncommon, Rare, Epic, Legendary, assigned automatically by its gold price and kept in an editable data table. Special items (quest items, the 30 `ItemCategory.Special` rows the merchant can't trade) are excluded.
2. **Restock.** Shops get one random item per restock, drawn by rarity weights. No stock limit (no cap).
3. **Where.** Large maps only, but there on every map: original scenarios of that size, custom maps, and games saved before this feature. A map without the settings uses the defaults.
4. **Two per-map settings:** rarity weights and the interval in turns between new items (default 1 = every turn). Both editable in the map editor.

Decisions taken while building (change on request):

- **D1 Threshold.** "Large map" is the shared `LargeMapRules.AppliesTo` check. The user's message said 256x256 (`MinMapSize`), but gallean-upgrade moved every large-map rule to "bigger than 192x192" in 0da4e669 (user decision, same day) and the constant was renamed `MaxClassicMapSize`. The restock follows the shared rule, so it applies to maps bigger than 192x192, like summon upkeep, the resource cap and mine upgrades. All S099 test maps (and every campaign, max 144) stay unchanged.
- **D2 Price thresholds** (measured on the 306 shop-eligible items of `Globals/GItem.json`, script `~/work/gallean-tools/item_rarity.py`; shop price = VALUE gold, talismans x5 charges like `MerchantSiteCalculator`): Common below 600 gold (88 items, 29 %), Uncommon 600-999 (82, 27 %), Rare 1000-1999 (65, 21 %), Epic 2000-3999 (48, 16 %), Legendary 4000+ (23, 8 %). Share of items below each cut: 29 % / 56 % / 77 % / 92 %; the cuts sit on the big price ties (400/600/800/1000/2000/3000/4000) so equal prices never split.
- **D3 Data table = C# file** `src/Gallean.Engine/Common/Items/ItemRarityTable.cs`: the four thresholds plus one line per item ID with its tier and name comment (generated from the thresholds, then hand-editable: move an item to another tier by editing its line). Items missing from the table (mods, new items) fall back to the price thresholds. A C# table instead of a JSON file because the game's data folder is the original game's Globals (not ours to ship files into), JSON in the client needs source-generated contexts under AOT, and the user builds from source anyway.
- **D4 Default weights 50 / 25 / 15 / 7 / 3** (Common to Legendary, sum 100 = percent). A tier with no item in the pool is skipped and the others are renormalised. All five weights 0 = no new items (a way to switch the restock off on one map).
- **D5 When.** Once per full round at the round start (`WorldRoundStartedEvent`, the moment the turn number goes up), not per player turn: with 8 players a per-player-turn rule would add 8 items per round and favour nobody in particular. Interval N: a round whose new turn number is a multiple of N restocks (interval 1 = every round from turn 2 on; there is no round start before turn 1).
- **D6 Item choice.** Draw a tier by weight, then a uniform item of that tier, both with the engine's `IRandomProvider` (`Context.Random`), so replays and tests are deterministic. The pool is every eligible item of the game definitions, not only items already sold on the map.
- **D7 Stack.** An item already in stock gets its count +1; a new item is appended at the end of the shop's list.
- **D8 Storage.** Settings live in the map's `SRules.json`: `SHOP_RESTOCK_WEIGHTS` ("50,25,15,7,3", null = defaults) and `SHOP_RESTOCK_INTERVAL` (null = 1). Saved games reload the rules from the scenario files (a save holds only the world state), so old saves of large maps restock with the defaults with no save-format change.
- **D9 AI.** Unchanged. Our AIs already visit merchant sites (`VisitSites` knob) and buy what is in stock, so they see restocked items automatically; Classic is untouched.
- **D10 No message.** No popup or log line for a new item (not required); the shop screen simply shows the bigger stock.

## The problem today

Shops (`WorldMerchantSite`, Engine.Contracts) get their stock once, when the scenario loads (`ScenarioLoader`, `WorldMerchantItem(itemId, count)` from SMerch). Buying removes stock (`WorldEngine.Events.ItemPurchased.cs`, `site.Take`) and thieves steal it (`WorldEngine.Events.MerchantItemStolen.cs`). No rule or scenario event effect adds stock, so on a long large-map game every shop is empty after a few visits. `ItemDefinition` has `Category` and `Value` but no rarity.

## What the player sees

On a large map every merchant gains one item at the start of every round (or every N rounds), mostly cheap Common/Uncommon goods and now and then an Epic or Legendary piece. Items stack in the shop list like in the original game. Small maps and campaigns are unchanged.

## Technical approach

- `ItemRarity` enum + `ItemRarityTable` (D3) + `ShopRestockCalculator` (eligibility via `MerchantSiteCalculator.CanSellItem`, weighted draw, pool cached per definition provider).
- Rule `RoundStartedShopRestockRule` (`WorldEngine.Rules.ShopRestock.cs`) emits one `WorldMerchantItemRestockedEvent(SiteId, ItemId)` per merchant site; its state visitor adds the item (`WorldMerchantSiteExtensions.Add`).
- `ScenarioDefinition.ShopRestockWeights` / `ShopRestockInterval` (init properties) from `Db.ScenarioRules` (two new trailing nullable columns).
- Editor: `CustomMap.ShopRestockWeights` / `ShopRestockInterval` + setters, Clone, writer, `CustomMapStore.Open` read-back; economy panel "Shops" block: a slider for the interval (copy of the brush slider) and five boxes for the weights (copy of the town-income boxes) with each tier's chance in percent under it.

## Testing

Engine: `WorldEngineShopRestockTests` (large map restocks once per round, small map never, interval, stacking, weights incl. all-zero, table fallback, rule loaded from SRules / defaults when absent). Client: `MapEditorScreenViewModelTests` shop settings test (edit, undo, save, reload), visual test of the Shops block in English and Russian. Full non-visual suite; S099 maps are below the threshold, so the suite proves them unchanged (no AI code touched, no CSV diff needed).

## Phases

1. ~~Engine: table, calculator, rule, map rules (~1 day).~~ Done.
2. ~~Map editor: settings + Shops block + visual test (~0.5 day).~~ Done.

## Phases 1 and 2 — done

- Commits: spec 31363e2c, engine 5cf7a9af, map editor 8b77445e, merge cf3fe524 (branch `upgrade/shop-restock`).
- Tests: `WorldEngineShopRestockTests` + the `CustomMapTests` restock case (19 engine tests), `MapEditorScreenViewModelTests` shop settings test; full non-visual suite green (Engine 3396, Client 1807, Scenarios 99, Entities 42, Packer 186, Umbra 247 + 7 skipped); all 17 map editor visual tests pass (3 first failed only because the disk was full, rerun green after freeing space). Shops block shots (defaults, edited, Russian) reviewed: no clipped labels.
- Real client (AOT publish, large map S600): turn 1 -> turn 2, both merchants gained exactly one item (13 -> 14 and 10 -> 11): Call to arms scroll (Uncommon, 800 gold) and Incantare Avenger scroll (Rare, 1000 gold).
- Known limits: no message when a shop restocks (open question B); AI unchanged (open question A).

## Open questions

- A. Should the AI value restocked shops more (e.g. revisit a shop every N turns)? Recommendation: measure on the War of the Ring bench first; nothing changed now (D9).
- B. A turn-start message "New goods at <shop>" for shops you have visited? Recommendation: only if play shows players miss it.
