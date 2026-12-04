# Large-map economy: no 9999 cap, mine upgrades

Status: all phases done (spec agreed 2026-12-02). Phase 1 (engine), phase 2 (client) and phase 3 (AI) built, see
"Phase 1 — done", "Phase 2 — done" and "Phase 3 — done".

Applies only on large maps (`LargeMapRules.AppliesTo`, bigger than 192x192: maps up to 192x192, the largest upstream's editor makes, play like upstream), like own-land vision and
summon upkeep. Campaigns and original scenarios (144x144 at most) are unchanged.

## Decisions

1. **Resource cap on large maps = `int.MaxValue` (2,147,483,647)** for gold and all five manas (user: option A).
   - Every place that clamps to `GlobalVariables.MaxResourceAmount` (income, loot, trades, gifts, theft,
     item sales, diplomacy, scenario load) uses a per-map cap: `MaxResourceAmount` on normal maps,
     `int.MaxValue` on large maps.
   - Sums are overflow-safe (computed in `long`, then clamped), so income near the limit stops there
     instead of wrapping negative.
   - Display: up to 999,999 the full number; from 1,000,000 a short form `1.2M`; from 1,000,000,000 `1.2B`
     (one decimal, rounded down so it never shows more than the player has). The top resource plate keeps
     today's width. Tooltip shows the exact number.
   - Editor limits (starting bank 9999, bag gold 9999, town income 9999) stay as they are for now.
2. **Mine upgrades on large maps** (gold mines and all five mana sources, `WorldResourceNode`).
   - Levels 1-5, income per turn 50 / 100 / 150 / 200 / 250 (level 1 = today's `ResourceNodeIncome`).
   - Upgrade to level 2: 500 gold, 2 turns. Level 3: 1,000 gold, 3 turns. Level 4: 2,000 gold, 4 turns.
     Level 5: 4,000 gold, 5 turns. Starting values; tunable per map (map rule in `SRules.json` + editor box).
   - Only the owner of the mine's land can start an upgrade; the full cost is paid at the start.
   - While upgrading, the mine produces nothing.
   - Several mines may upgrade at once; starting an upgrade is not limited by the city one-building rule.
   - Capture (land changes owner) stops the upgrade; progress (turns done) is kept on the mine.
   - Anyone who then owns the land can resume by paying the remaining share:
     `cost * remainingTurns / totalTurns` (rounded up). Example: 3-turn upgrade with 1 turn left = 33 %,
     330 of 1,000.
   - User answer 2B: the original owner who takes the mine back also pays the remaining share (no free resume).
   - A finished level stays with the mine on capture; the new owner earns the higher income.
   - Saved in the game save (level, turns done, paused flag).
3. **Overflow spending line stays at 6999** (70 % of 9999) on every map size (user: option A).
   `WorldAiSpending` keeps using `GlobalVariables.MaxResourceAmount`, never the large-map cap.
4. **AI (user: option A)**: new `WorldAiProfile.UpgradeMines` knob, off in Classic, on in Classic+, Aggressive,
   Builder, Expansionist, `DesignedStageEvaluator.ToProfile` and the no-stage fallback in `DesignedWorldAiBrain`.
   - Only mines on own land with no enemy army within reach (enemy can step onto the land next turn).
   - Pick a mine when the extra income pays back the cost within the payback limit (default 30 turns; user raised it from 20 so our AIs reach level 3),
     counting the turns it produces nothing; cheapest payback first.
   - Above the spending line (6999) it upgrades whenever it can afford it (payback limit ignored).
   - Resumes a captured half-done upgrade when its remaining share passes the same payback test.
   - Designer: "Upgrade mines" block with a payback-turns number (`DesignedWorldRules` field + store key).
   - The two Classic-copy tests expect `Classic with { ..., UpgradeMines = ... }`.

## Phases

1. Engine: per-map cap, overflow-safe clamps, mine levels + upgrade command/events/turn rule, capture
   pause/resume, save, map rules. Tests (engine).
2. ~~Client: short number format on the resource plate (EN/RU visual at large values), mine panel
   (level, income, upgrade button, progress, resume price), income screen line, editor boxes for the map rule.~~ Done.
3. ~~AI: the knob in all our AIs + designer block; Classic unchanged (S099 CSV diff); War of the Ring 1024 bench
   before/after (gold/mana totals, mines upgraded, upgrades lost to capture).~~ Done.

## Phase 1 — done

Engine only (no client, no AI). Classic AI and all AI code untouched; `WorldAiSpending`, `NeutralEconomyPlanner` and
`VisitSiteAction` still use `MaxResourceAmount` (decision 3).

- Cap: `LargeMapRules.GetResourceCap(map | mapSize, globals)` (`int.MaxValue` on maps bigger than 192x192, else 9999), used in every
  clamp: `WorldEngine.Events.PlayerResourcesGenerated/ResourcesCaptured/ResourcesGiven/ResourcesStolen/RuinLooted/
  ItemSold/DiplomacyItemTraded.cs` and `ScenarioLoader` (starting bank). `ResourceSetCalculator.Add` and `ScalePercent`
  compute in `long` and clamp to the int range.
- Mine state: `WorldResourceNode.Level` (init, default 1) and `WorldResourceNode.Upgrade`
  (`WorldResourceNodeUpgrade(PlayerId, TargetLevel, TurnsDone, TotalTurns, Paused)`), both in
  `Engine.Contracts/World/WorldResourceNode.cs`; saved through the normal save JSON (old saves load as level 1).
- Rules: `World/MineUpgradeCalculator.cs` (income per level, cost, turns, resume price, table parse/format);
  `ResourceNodeCalculator.GetIncome(node, landOwner, state, context)` / `PlayerIncomeCalculator`.
- Command `WorldUpgradeResourceNodeCommand(NodeId)` (start or resume for the current player); errors
  `ResourceNodeUpgradeNotAvailable`, `ResourceNodeNotOwned`, `ResourceNodeFullyUpgraded`, `ResourceNodeAlreadyUpgrading`
  (+ existing `ResourceNodeNotFound`, `InsufficientResources`; client formatter + 7 catalogs).
- Events `WorldResourceNodeUpgradeStarted/Resumed/Progressed/Paused/CompletedEvent`, applied in
  `WorldEngine.Events.ResourceNodeUpgrade.cs`; turn rule `WorldEngine.Rules.ResourceNodeUpgrade.cs`
  (`TurnStartedResourceNodeUpgradeRule`).
- Query: `WorldGetResourceNodeInfoCommand.Result` gained init props `Level`, `CanBeUpgraded`, `MaxLevel`, `Upgrade`,
  `NextLevelIncome`, `NextUpgradeCost`, `NextUpgradeTurns`, `ResumeCost`, `UpgradeError` (filled on large maps only;
  small maps return exactly the old result).
- Map rules: `SRules.json` `MINE_INCOME` (5 values, levels 1-5), `MINE_UPGRADE_COST` and `MINE_UPGRADE_TURNS`
  (4 values, upgrades to levels 2-5), comma-separated, null = defaults. `Db.ScenarioRules`, `ScenarioDefinition.
  MineIncome/MineUpgradeCost/MineUpgradeTurns` (empty = defaults), `ScenarioLoader`, `CustomMap.SetMineIncome/
  SetMineUpgradeCost/SetMineUpgradeTurns` (+ Clone), `CustomMapWriter`, `CustomMapStore`. Editor boxes: phase 2.
- Tests: `WorldEngineMineUpgradeTests` (23 incl. test cases) + `CustomMapTests.MineUpgradeRulesTest` (1) = 24 new.
  `TestWorldEngineBuilder.WithScenarioRules`.

Decisions taken without asking (change in the named place):

- Resume price = whole percent of turns left (rounded down), then gold rounded up: `ceil(cost * floor(100 *
  remaining / total) / 100)`. Gives the spec's example (1 of 3 turns left = 33 % = 330 of 1000); plain
  `ceil(cost * remaining / total)` would give 334. `MineUpgradeCalculator.GetResumeCost`.
- Turn timing: an upgrade advances at its payer's turn start; income of that turn start is computed before the
  advance, so an N-turn upgrade costs N turns of income (the completion turn also yields nothing); the new level
  earns from the next turn start. Started at turn T, level 2 (2 turns) completes at the start of T+2.
- Capture detection: at every player's turn start, an unpaused upgrade whose land owner is not its payer gets
  `Paused`. Checking at every turn start (not only the payer's) makes the original owner who retakes the land before
  his next turn pay the share too (2B). Land lost and retaken within one single turn goes unnoticed (accepted).
- A paused mine (or one whose land just changed owner and isn't flagged yet) produces at its current level for the
  land owner; only a running upgrade (not paused, payer owns the land) stops production.
- A paused upgrade keeps its target level and total turns; whoever resumes becomes the payer.
- Default `MINE_INCOME` empty = level x `GlobalVariables.ResourceNodeIncome` (50..250); editor limits for the tables:
  income 0-9999, cost 0-1,000,000, turns 1-50 (`CustomMap.MaxMine*`).
- The query's `UpgradeError` is evaluated for the asking player (the command itself always acts for the current
  player).

## Phase 2 — done

Client only (plus two public defaults on `CustomMap`). Commits `c8d7c239` (feature) and `f79dd334` (one existing test
expectation), branch `upgrade/large-map-economy`.

- Short numbers: `Formatters/ResourceAmountFormatter.cs` (`Format(long)`, `IsShortened`). Used by
  `AnimatedNumberTextBlock` (every `ResourceSetView`: the world resource plate, capital/city/cities screens, prices) and
  the income table texts (`WorldIncomeRowViewModel`). Exact numbers: a shortened amount's item tooltip reads
  "Gold: 2147483647" (`ResourceSetItemViewModel.ToolTipText`), and the world plate's income tooltip gets a "Treasury"
  column with the exact amounts while any amount is shortened (`WorldIncomeViewModel.Treasury`/`ShowTreasury`; rows
  also for a shortened resource with no income).
- Mine panel: `Screens/World/Mine/MineScreenViewModel.cs` + `MineScreenView.axaml` (ModalPanel like the game's
  prompts, the city panel's stat table, the city upgrade's PriceButton): level "N of 5", income per turn (+0 while
  upgrading), income at the next/target level, upgrade time, status lines (upgrading N of M turns / paused, N of M
  turns done / fully upgraded), "Upgrade to level N" or "Resume upgrade" with the gold price (red and disabled when
  unaffordable; other `UpgradeError`s show the formatter's reason under the button), dispatching
  `WorldUpgradeResourceNodeCommand`. It refreshes on every snapshot, so all five upgrade events refresh it.
- Opening: `WorldScreenViewModel.TryOpenMine`: a click on a mine on own land with no army selected, or on the selected
  army standing on the mine (like a city). Only when the query says `CanBeUpgraded` (large maps); small maps unchanged.
- Info popup (right click): `WorldTileInfoViewModel.FormatMineLevelLines` adds "Level: N of 5" and the upgrade line
  on large maps, plus "Click the mine with no army selected to upgrade it" on own mines that can be upgraded/resumed.
  The popup's income comes from the engine (0 while upgrading).
- Income: the world income tooltip's "Sources" column comes from `WorldGetPlayerInfoCommand` (engine
  `PlayerIncomeCalculator`), so an upgrading mine already counts 0 there; no screen lists per-node income otherwise.
- Editor: "Mines" block in the economy panel after "Towns" (`MapEditorScreenViewModel.Economy.cs` `MineRuleRows`,
  `MapEditorMineRuleRowViewModel`, `MapEditorMineFieldViewModel`): Level 1-5 captions, rows "Income per turn" (5 boxes),
  "Upgrade cost (gold)" and "Upgrade time (turns)" (levels 2-5, a dash under level 1), and a note that it applies on
  maps bigger than 192x192. Boxes show the engine defaults while the map has no table (`CustomMap.GetDefaultMineIncome(globals)`,
  `DefaultMineUpgradeCost`, `DefaultMineUpgradeTurns`); changing a box saves the whole table; one undo step per box
  while typing; limits from `CustomMap.MaxMine*` (clamped).
- Strings: 20 new keys via `Tr`, Russian translated, English in the other 6 catalogs.
- Tests: 20 new non-visual (`ResourceAmountFormatterTests` 12 incl. cases, `MineScreenViewModelTests` 7,
  `MapEditorScreenViewModelTests.MineRulesTest` 1); `WorldStatusViewModelTests.CreatePlayerStatusTest` and
  `WorldScreenViewModelTests.PerspectiveOnAiTurnTest` now expect the status's `Treasury`. Full non-visual suite:
  5727 passed, 0 failed (12 assemblies). `AiEditorMenuTests.BackGoesToMainMenuTest` failed once in an earlier full run
  and passed alone twice and with its fixture: an order flake in an untouched area.
- Visual (real pack, 1366x768): new `VisualTests.MineUpgrades.cs`: `LargeMapResourcePlateTest` (256x256 custom map, all
  six resources at 2,147,483,647 = "2.1B", EN + RU, no collision with the four top-left buttons), `MinePanelTest`
  (info popup idle, panel idle, upgrading after the button, info popup upgrading), `MinePanelPausedTest` (paused
  upgrade, Resume 660 unaffordable, EN + RU). `MapEditorEconomyTest` gained step `8-mine-rules`.
  `CitiesButtonWideResourcesTest` (9999 x 6, EN + RU) still fine. All 16 map editor visual tests passed (11 min).
  Screenshots reviewed with vision; copies in `~/work/gallean-tools/out/mine-upgrades/`.
- No AOT/real-client click-through in this phase (no file I/O added); the visual tests on a real 256x256 custom map
  with the real pack are the check. In-game recipe: make a 256x256 map in the editor with a mine on your land, play
  it, deselect the army (or stand on the mine and click the army) and click the mine.

Decisions taken without asking (change in the named place):

- 1,000,000 shows as "1.0M" (always one decimal) and 999,999 as "999999" (no thousands separator, like today's
  9999). M/B suffix in every language; the decimal separator follows the current culture (the game runs with the
  system culture, so the Russian UI shows "2.1B" on an English system). `ResourceAmountFormatter`.
- Exact amounts of the world plate go into its existing income tooltip as a "Treasury" column (the plate already has
  that tooltip; its items aren't hit-testable).
- The mine panel opens on click only with no army selected or on the selected army standing on the mine, so clicks
  that move an army keep working (`TryOpenMine`). Enemy and neutral mines get no panel (the info popup shows their level).
- No pop-up messages for the five upgrade events (the game has no toast system; a modal at every turn start would nag):
  the panel and the info popup refresh instead. Starting or resuming plays the city-upgrade sound.
- Panel texts are built when it opens (like other game screens), so a language switch shows after reopening.
- Editor boxes always show numbers (defaults when the map has none); there is no "reset to defaults" button.

## Phase 3 — done

AI only (engine + the designer block). Commits `1f441a95` and `080668cc`, branch `upgrade/large-map-economy`.

- Knobs `WorldAiProfile.UpgradeMines` (bool) and `MinePaybackTurns` (`WorldAiSpending.DefaultMinePaybackTurns` = 30 (was 20));
  Classic false/0. Set in all four `AiPersonalities` entries, `DesignedStageEvaluator.ToProfile` (block value or 30) and
  the no-stage fallback of `DesignedWorldAiBrain`.
- `WorldAiPlanner.UpgradeMineAction` (economy action, both lists, priority -1): large maps and playable races only. For
  every mine on own land that `WorldUpgradeResourceNodeCommand.GetError` allows (start or resume): payback =
  (cost + current income x upgrade turns) / (target level income - current income), incomes scaled like real income
  (`PlayerIncomeCalculator.GetResourceNodeLevelIncome`); a resume uses `ResumeCost` and the turns left. Taken when
  payback <= `MinePaybackTurns` and no visible hostile army that may move has the mine within its maximum movement
  points; cheapest payback first, then cheapest cost. At or above the gold spending line (6999) the payback test is
  skipped. One mine per decision; the next decision may pick another.
- Designer: "Upgrade mines" tuning block (`AiDesignerRule.UpgradeMines`, "Upgrade mines that pay back within [30] turns",
  0-100) -> `DesignedWorldRules.MinePaybackTurns` (`minePaybackTurns` in the AI file). No block = on, 30 turns. 3 new Tr
  keys, Russian translated, English in the other 6 catalogs.
- Tests: `WorldAiMineUpgradeTests` (7: profiles, good payback with Classic control and a designed AI at 20/11 turns,
  slow payback only when rich, enemy in reach / far / standing guard, small map, 500 gold kept, resume a paused upgrade
  with Classic control), `AiDesignerTests.UpgradeMinesBlockTest` (block, save, reopen, `ToProfile`),
  `DesignedWorldAiTests` full design + `RulesBecomeProfileTest` (store round trip, block and no-block values); the two
  Classic-copy tests expect `UpgradeMines = true, MinePaybackTurns = DefaultMinePaybackTurns`. Mutation-checked: removing
  the threat test, the spending-line bypass or the 500-gold rule fails one test each.
- Full non-visual suite: 5745 passed, 1 failed (`AiEditorMenuTests.BackGoesToMainMenuTest`, fails the same on the base
  `ef518b11` build: not this phase). S099 Classic tournament (4 games x 50 turns) CSV columns 1-13: identical to the base
  build.
- Bench (War of the Ring 1024, `~/work/gallean-tools/manabench/maps2/S601SC0000` = the regenerated map with foreign
  mana sources, 60 turns, seed 1, every race playing Classic+ with the knob off vs on; numbers are the 5 playable
  races summed at turn 60; bench file and runner hook in `~/work/gallean-tools/minebench/`, not committed):

  | | off | on |
  |---|---|---|
  | mine upgrades started / completed / resumed | 0 | 107 / 103 / 0 |
  | upgrades lost to capture | 0 | 0 |
  | gold spent on mines | 0 | 53,500 |
  | gold income (60 turns) | 160,600 | 209,600 (+31 %) |
  | mana income | 303,550 | 403,500 (+33 %) |
  | gold / mana at turn 60 | 8,919 / 74,505 | 16,781 / 83,105 |
  | cities owned | 22 | 22 |
  | units / sum of unit levels | 142 / 169 | 177 / 213 |

  Per race (on): Human 21, Elf 26, Dwarf 33, Heretic 27, Undead 0 (Undead earns ~190 gold a turn, ends turns below
  the 500 kept and lost cities in both runs). Only level 2 is ever reached: level 2 -> 3 pays back in 26 turns
  (1000 + 3 x 100 lost for +50), over the 20-turn limit, and no race reaches the 6999 spending line. Nothing is lost
  at the cap on large maps any more (decision 1).

Decisions taken without asking (change in the named place):

- Priority -1 (below every economy action, Classic's units included): mines are only bought when leaders, buildings,
  units, spells and city upgrades have nothing to do in that step, so they never take gold those would use.
  `UpgradeMineAction.ActionPriority`.
- Below the spending line an upgrade must leave 500 gold in the treasury (like site purchases' `GoldKept`); designer
  gold reserves apply on top (economy actions see the treasury minus the reserve). `UpgradeMineAction.GoldKept`.
- "Enemy can reach the land next turn" = a visible hostile army (neutrals count) whose maximum movement points cover
  the straight-line tile distance to the mine at road cost (1 per tile); an upper bound, no path search. Armies under
  Stand or Guard orders don't count: on the bench map every neutral stack stands, and counting them blocked 30 of 30
  mines for Humans/Heretics (first run: 37 upgrades, 0 for Heretic and Undead). `UpgradeMineAction.FindThreats`.
- Mana income counts 1:1 against the gold cost (a mana source pays back like a gold mine of the same income).
- The designer number 0 means "only when rich" (payback limit 0 turns, so only the spending-line rule upgrades).

## Payback default raised to 30 (user option B)

At 20 turns only level 2 was reachable (2->3 pays back in 26 turns at normal difficulty: 1000 + 3x100 lost / +50).
At 30 every difficulty reaches level 3; 3->4 (52 turns) and 4->5 (100) still need gold above 6999, a richer AI
income multiplier is not enough (Very hard: 39.6 turns), or a designed AI / map setting.

Bench, War of the Ring 1024 (manabench/maps2 S601SC0000), all five races Classic+, seed 1, sums of the five races:

| | off | payback 20 | payback 30 |
|---|---|---|---|
| 60 turns: mines finished / gold on mines | 0 / 0 | 103 / 53,500 | 149 / 103,320 |
| 60 turns: gold / mana income | - | 209,600 / 403,500 | 210,500 / 408,400 |
| 60 turns: units / unit levels | 142 / 169 | 177 / 213 | 151 / 175 |
| 100 turns: mines finished / lost to capture | 0 / 0 | 180 / 0 | 257 / 4 |
| 100 turns: gold / mana income | 280,100 / 525,150 | 414,950 / 808,900 | 457,850 / 906,750 |
| 100 turns: units / unit levels | 157 / 196 | 171 / 210 | 174 / 209 |

30 costs army size around turn 60 (level 3 has not paid back yet) and is ahead by turn 100 (+10 % gold,
+12 % mana income than 20, same army).

## Payback limit grows over the game (user: "best of both", merged on the user's word)

`WorldAiSpending.GetMinePaybackTurns(profile, turn)`: two thirds of `MinePaybackTurns` (20 of 30) until turn 30,
linear to the full value by turn 70 (`MinePaybackRampStartTurn`/`EndTurn`). The designer block's number is the late
value. Decision taken without asking: ramp turns 30 -> 70 and the 2/3 share.

Bench (same seed, sums of five races): 60 turns gold income 199,800 (fixed 20: 209,600, fixed 30: 210,500), units 154
(177 / 151); 100 turns gold income 411,800 (414,950 / 457,850), mana 847,000 (808,900 / 906,750), units 188
(171 / 174). One seed per version: the user chose to merge without the 5-seed comparison.
