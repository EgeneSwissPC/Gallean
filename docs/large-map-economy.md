# Large-map economy: no 9999 cap, mine upgrades

Status: spec agreed (all questions answered 2026-12-02). Phase 1 (engine) built, see "Phase 1 — done".

Applies only on large maps (`LargeMapRules.AppliesTo`, 256x256 and bigger), like own-land vision and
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
   - Pick a mine when the extra income pays back the cost within the payback limit (default 20 turns),
     counting the turns it produces nothing; cheapest payback first.
   - Above the spending line (6999) it upgrades whenever it can afford it (payback limit ignored).
   - Resumes a captured half-done upgrade when its remaining share passes the same payback test.
   - Designer: "Upgrade mines" block with a payback-turns number (`DesignedWorldRules` field + store key).
   - The two Classic-copy tests expect `Classic with { ..., UpgradeMines = ... }`.

## Phases

1. Engine: per-map cap, overflow-safe clamps, mine levels + upgrade command/events/turn rule, capture
   pause/resume, save, map rules. Tests (engine).
2. Client: short number format on the resource plate (EN/RU visual at large values), mine panel
   (level, income, upgrade button, progress, resume price), income screen line, editor boxes for the map rule.
3. AI: the knob in all our AIs + designer block; Classic unchanged (S099 CSV diff); War of the Ring 1024 bench
   before/after (gold/mana totals, mines upgraded, upgrades lost to capture).

## Phase 1 — done

Engine only (no client, no AI). Classic AI and all AI code untouched; `WorldAiSpending`, `NeutralEconomyPlanner` and
`VisitSiteAction` still use `MaxResourceAmount` (decision 3).

- Cap: `LargeMapRules.GetResourceCap(map | mapSize, globals)` (`int.MaxValue` on 256x256+, else 9999), used in every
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
