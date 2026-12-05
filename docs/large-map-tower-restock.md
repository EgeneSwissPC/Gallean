# Large-map mage tower restock with tower types

Status: spec only, nothing built; all open questions answered, ready for phase 1. Branch `upgrade/tower-restock` (from gallean-upgrade b4331121).

## Decisions

User's wishes (Egene, voice):

1. **Mage towers restock too**, like merchants in `docs/large-map-shop-restock.md`: a tower gains a new random spell over time.
2. **Tower type.** A tower gets a type that decides which races' spells it can gain, so a new spell always fits the tower.
3. **Type = a set of races (Q1: option B).** Five tick boxes per tower in the map editor; one race, a mix or all five. **Unset = all five races** (user: "if it's unset, set the default value of all the races"). This replaces the earlier idea of deriving the type from the tower's current spells: towers in existing maps and saves, and new towers, gain spells of every race until a type is ticked.
4. **Level weights (Q2: option B).** A new spell is drawn by spell level with per-map weights, default 35 / 25 / 20 / 12 / 8 (levels 1-5, sum 100 = percent), five boxes in the Shops block like the item rarity weights. A level with no fitting spell left is skipped and the others renormalised; all five 0 = no new spells on that map. Buy prices by level for reference: 200 / 400 / 600-900 / 800-1600 / 1000-2000 gold.
5. **Full tower (Q3: option A).** When a tower already sells every spell of its races (24 per race, 120 for all five), the restock just stops for it. Buying never removes spells, so a full tower offers everything forever. No swapping.
6. **Own interval (Q4: option B).** Towers have their own "every N rounds" slider in the Shops block, below the merchant one, default 1 (every round). With the default type (all five races, 120 spells) a tower fills in at most 120 rounds; a one-race tower in at most 24.
7. **No buyer check (Q5: option A).** Any spell that fits the tower's type and isn't in the tower yet can be drawn, even one every remaining player already knows (user: simple and luck-based, which is fun). "Full" stays "sells every spell of its races" (Decision 5).
8. **Where:** the same large-map rule as the shop restock (`LargeMapRules.AppliesTo`, maps bigger than 192x192). Campaigns and small maps stay original.

## How it works today

- `WorldMageSite` (Engine.Contracts) has a fixed `Spells` list from `SMage.json`, a look (`Variant`, `IMG_ISO` 0-3) and no type. A spell's race comes from the research lists (`GspellR` via `Glord`), not from the tower.
- Buying does NOT remove the spell: `WorldEngine.Events.SpellPurchased.cs` only adds it to the buyer's spellbook, so a tower never runs out and every player can buy the same spell once. Another race's spell costs the per-map markup (`SPELL_MARKUP`, `MageSiteCalculator`).
- Measured on the 149 towers of the original scenarios (script in this spec's history): 67 sell one race's spells, 82 mix races (31 two, 23 three, 21 four, 7 all five); 2-24 spells, 6.3 on average. The look does not follow race: all four looks appear with every race and with mixes.
- Spell pool: 120 spells, 24 per race (Empire, Clans, Legions, Undead, Elves), per race 5/5/5/5/4 on levels 1-5. Towers in the scenarios hold levels 1-5 roughly evenly (173/201/228/179/158).
- The map editor already edits a tower's spell list (`CustomMap.UpdateSite`, every spell of the game offered).

## Proposal

- **Type** = the set of races the tower may gain spells from. Saved per tower (new nullable column on the site row, so old maps load); missing = all five races.
- **Restock rule** next to the shop rule (`WorldRoundStartedEvent`): every N rounds each tower gains one spell it doesn't sell yet, from its type's races, drawn by level weights with `Context.Random`. Buying still doesn't remove spells.
- **Editor:** a type row in the site panel (copy of an existing race picker) and the restock settings in the economy panel's Shops block, next to the item settings.
- **AI:** unchanged (AIs already visit towers and buy affordable spells).

## Phases

1. Engine: type field + derivation, restock rule, SRules settings, tests (~1 day).
2. Map editor: type picker on towers, settings in the Shops block, visual tests (~0.5-1 day).

## Open questions

1. ~~Type shape: one race or "any", or a set of races (tick boxes)?~~ Answered: a set of races, unset = all five (Decision 3).
2. ~~Which spells come first: weights per spell level (like item rarity), or uniform?~~ Answered: level weights, default 35/25/20/12/8 (Decision 4).
3. ~~A full tower (it already sells every spell of its races: only 24 per race): stop, or replace a spell?~~ Answered: stop (Decision 5).
4. ~~Interval: share the shop interval or a separate tower interval (and its default)?~~ Answered: own slider, default 1 (Decision 6).
5. ~~Should a tower avoid spells every player already knows, or ignore buyers?~~ Answered: ignore buyers (Decision 7).
