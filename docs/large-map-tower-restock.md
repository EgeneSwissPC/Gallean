# Large-map mage tower restock with tower types

Status: phase 1 (engine) merged into gallean-upgrade (9398800e); phase 2 (map editor) merged (41038eb4). Feature complete. Branch `upgrade/tower-restock` (from gallean-upgrade b4331121).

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

Taken while building phase 1:

9. **Type storage.** `WorldMageSite.TowerRaces` (init property, saved in game saves as `towerRaces`; missing = empty) and SSite column `TOWER_RACES` ("Human,Elf", enum names; null = no type). Empty and "all five" mean the same, so both are normalised to empty (no column written).
10. **Neutral spells never drawn.** The pool is spells of the five playable races, levels 1-5 (all 120 in the real data); a spell with race Neutral can't fit any type.
11. **Editor model now.** `CustomMapSite.TowerRaces`, `CustomMap.SetSiteTowerRaces`, `TowerRestockWeights`/`TowerRestockInterval` + setters (interval 1-50, weights 0-100), writer and read-back were done in phase 1 so the round trip is tested; phase 2 only adds the UI.

Taken while building phase 2:

12. **Race boxes live in the mage tower screen, applied with Save site.** The tick boxes sit under the spell list in the existing site screen (the game's object-screen layout the editor already uses), so the type is part of the same Save site / Cancel as the name and spells: Cancel keeps the old type, and one undo step covers the whole screen. The spell list is 196 px high for towers (330 for merchants and camps) so the screen still fits 1366x768.
13. **Labels.** Race names are the game's own strings (`MapEditorLabels.Race`: Empire, Mountain Clans, Legions of the Damned, Undead Hordes, Elven Alliance) in the race-select order. The hint under the boxes says "Gains spells of every race on maps bigger than 192x192." when none or all five are ticked, else "... of the ticked races ...". Ticking all five saves no type and reopens unticked (Decision 9). The level boxes are labelled with the existing "Level {0}" string.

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

1. ~~Engine: type field + derivation, restock rule, SRules settings, tests (~1 day).~~ Done.
2. ~~Map editor: type picker on towers, settings in the Shops block, visual tests (~0.5-1 day).~~ Done.

## Phase 1 — done

- Commits: engine f6d79cba, merge 9398800e (branch `upgrade/tower-restock`; gallean-upgrade at 7c1b8aab merged into the topic first as f1a29a83, full non-visual suite rerun there: Engine 3413, Client 1816, all green).
- Built: `TowerRestockCalculator` (pool cached per definition provider, level draw with empty levels skipped and the rest renormalised, parse/format of weights and races), rule `RoundStartedTowerRestockRule` after the shop rule (`WorldRoundStartedEvent`, `Context.Random`), `WorldMageSpellRestockedEvent` (adds the spell; a duplicate is ignored), `IGameDefinitionProvider.GetSpells()`, `ScenarioDefinition.TowerRestockWeights/TowerRestockInterval` from SRules `TOWER_RESTOCK_WEIGHTS` / `TOWER_RESTOCK_INTERVAL`, SSite `TOWER_RACES`, editor model + writer + read-back (Decision 11). Buying and the AI are untouched.
- Tests (17): `WorldEngineTowerRestockTests` (16: one spell per tower per round, Human tower gains only Human spells, classic-size map never restocks, interval 3 -> turns 3 and 6, Dwarf+Elf tower stops when full, untyped tower fills with all five races and no Neutral spell, all-zero weights = off, map weights pick the level, default-weight draw boundaries 6 cases incl. renormalised range 63, races/weights parsing, save round trip incl. an old save without `towerRaces`, real data 120 spells = 24 per race at 5/5/5/5/4) and `CustomMapTests.TowerRestockRulesTest` (save/open/load of type, weights, interval). Mutation check: dropping the "not sold yet" filter fails 3 tests.
- Full non-visual suite green: 6101 passed in 13 assemblies (Engine 3413 = 3396 + 17, Client 1807, Scenarios 99 unchanged, Umbra 247 + 7 skipped). S099 and the other shipped maps are below the threshold, so the unchanged Scenarios tests prove them untouched; no AI code changed, so no CSV diff.
- Headless real check: S600 "Middle-earth" 320x320 (old files, no `TOWER_RACES` column, loaded fine), tower S600SI0003 set to Elves through the editor model and saved, seeded random, 3 rounds: S600SI0003 (Elf) gained g000ss0101 (Elf L1), g000ss0118 (Elf L5), g000ss0109 (Elf L3); untyped S600SI0004 gained g000ss0083 (Human L4), g000ss0085 (Dwarf L3), g000ss0010 (Human L2); both 5 -> 8 spells.
- Not checked: the real client (no visible change in this phase; the AOT run moves to phase 2). No message when a tower gains a spell.

## Phase 2 — done

- Commits: fee35973, merge 41038eb4 (gallean-upgrade 3ae3b1a8 merged into the topic first as e3f73f35; full non-visual suite rerun there, all green: Client 1818, Engine 3413).
- Built: in the economy panel's Shops block, below the merchant settings, the tower interval slider ("A new spell every turn" / "every N turns", own setting, default 1) and five level weight boxes (levels 1-5, defaults 35/25/20/12/8 shown while the map has no table) with each level's chance in % under the box, plus a one-line hint (`MapEditorScreenViewModel.TowerRestock.cs`, reusing `MapEditorShopWeightFieldViewModel`; one undo step per drag or per box, like the merchant block). In the mage tower screen, five race tick boxes with the hint (`MapEditorSiteScreenViewModel.TowerRaces`, `MapEditorTowerRaceViewModel`), applied by Save site through `CustomMap.SetSiteTowerRaces` (Decisions 12-13). 7 new strings in all 7 catalogs (ru translated).
- Tests (3 new): `MapEditorScreenViewModelTests.TowerRestockTest` (defaults and chances, drag = one undo step, typed weight saves the whole table and moves the chances, 999 clamps to 100, merchant settings untouched, undo x3, save + reopen), `TowerRacesTest` (unticked + "every race" hint, tick Empire + Elves -> saved as Human, Elf; reopen shows the ticks; Cancel keeps the type; all five -> no type and reopens unticked; undo restores Empire + Elves; Undead only survives save + reopen), visual `VisualTests.MapEditorTowerRestockTest` (shots `map-editor-tower-restock-1-defaults`, `-2-edited`, `-3-tower`, `-4-tower-ticked`, `-5-tower-russian`, `-6-russian`, reviewed: no ellipsis in English or Russian, Save site row visible). Also reviewed `map-editor-ruins-and-sites-5-merchant` / `-7-mage` (merchant list unchanged, tower with spells + boxes fits).
- Full non-visual suite green: 6125 passed in 13 assemblies (Client 1818 = 1816 + 2, Engine 3413 unchanged, Umbra 247 + 7 skipped). All map editor visual tests: 18 passed (11 min 35 s).
- Real-client check (AOT publish in the Debian 12 image, Xvfb 1366x768, S600 "Middle-earth" 320x320): the editor's mage tower screen for Orthanc (S600SI0003, 181,184) showed the five boxes and hint; ticking Elven Alliance + Save site + Save wrote `"TOWER_RACES": "Elf"` for S600SI0003 only. Save and play, three End turns to turn 4: the save shows S600SI0003 at 8 spells (5 + g000ss0111, g000ss0116, g000ss0107, all Elf) with `towerRaces: ["Elf"]`, while the untyped S600SI0004 gained spells of mixed races. With the leader moved next to the tower in the save, the game's Mage tower screen for Orthanc lists the 8 spells: the original five plus Gallean's Boon, Distraction and Create Grove (elven).
- Known limits: no message when a tower gains a spell (as in phase 1); the restock settings show on every map size, with the 192x192 rule only in the hint text.

## Open questions

1. ~~Type shape: one race or "any", or a set of races (tick boxes)?~~ Answered: a set of races, unset = all five (Decision 3).
2. ~~Which spells come first: weights per spell level (like item rarity), or uniform?~~ Answered: level weights, default 35/25/20/12/8 (Decision 4).
3. ~~A full tower (it already sells every spell of its races: only 24 per race): stop, or replace a spell?~~ Answered: stop (Decision 5).
4. ~~Interval: share the shop interval or a separate tower interval (and its default)?~~ Answered: own slider, default 1 (Decision 6).
5. ~~Should a tower avoid spells every player already knows, or ignore buyers?~~ Answered: ignore buyers (Decision 7).
