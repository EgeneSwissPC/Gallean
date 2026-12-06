# Finances overview (mines and mana sources list)

Spec for a gallean-upgrade game feature. Status: **done.** Phase 1 merged b2a60d5e, phase 2 (row click, Upgrade button) merged bd1c6fa4. Branch `upgrade/economy-overview`.

## Decisions

The user's wishes (voice message, 2026-12-06):

- A **finances overview** (first called "economy overview"): one list of all your gold mines and all your mana sources (rune mana and the other manas).
- Per row: **current level**, **upgrade status** (upgrading or not, and how far), and **how much it brings in right now**.
- The list is **sortable by any of those** columns.
- A hotkey to open it quickly (first asked for E).
- If this is ever offered upstream, E can't be used there: upstream binds **E = end turn**
  (`WorldVisual.GetHotkeyCommands`, `origin/main`). Plan the upstream key now.

User answers (2026-12-06):

- A: the screen is called **Finances** (not Economy) and opens with **F** only, in gallean-upgrade and in any upstream
  offer alike (F is free in both). No E binding.
- B: clicking a row closes the list and centres the camera on that mine (like the world map's army list).
- C: each row gets an Upgrade button (start or resume) with the same confirmation as the mine popup; large maps only.
- D: by default only mines the player owns right now; a mine lost mid-upgrade leaves the list. A mine you captured
  with someone else's paused upgrade is yours, so it shows as Paused with its resume price.
- D2 (follow-up): a checkbox **Show all visible mines** adds every mine on an explored tile, with an **Owner** column
  (You / the owning player's name / Unowned). Owner is sortable like the other columns.

Decisions taken for D2 (change any of them by saying so):

- "Visible" = on an explored tile (the same rule the Cities list uses for enemy armies), not only tiles in current sight.
- Other players' mines show level and income; upgrade status shows only for your own mines, and their Upgrade
  button is hidden. Note: gold mine level and scaffolding art (`docs/mine-level-art.md`) already shows a gold mine's
  level and upgrading on the map; mana sources have no level art, so for them the list reveals more than the map. Clicking any row jumps the camera there.
- The checkbox remembers its state while the game runs (like the list's last sort order); off at start.
- The totals line counts only your own mines.

Decisions taken while building phase 1 (change any of them by saying so):

- Totals come from the income screen's own number (`PlayerIncomeCalculator.GetIncomeInfo(...).ResourceNodes`), not from
  adding up the rows, so both screens always agree even if per-row rounding of the difficulty bonus differed.
- Owner column: the player's scenario name, falling back to the race name when the map gives none (on editor maps
  the player name is the race name, e.g. "Undead Hordes").
- A second click reverses only the sorted column; ties keep resource type, then income high first. Status order:
  upgrading, paused, idle, max level, then other players' mines (status hidden).
- An upgrading rival mine shows income 0 (its real income), which hints at the upgrade; status itself stays hidden.
- The list opens only on your own turn (the query lists the current player's mines).
- Five top-left pills leave no room for the resource plate at 1366x768 when it shows all six resources (in Russian it
  ran into the turn label at the top right): the plate then moves under the pill row, left-aligned with it
  (`WorldScreenView.ResourcePlate.cs`). With fewer resources or a wider window it stays in the top row as before.

Decisions taken while building phase 2 (change any of them by saying so):

- The mine popup has no separate confirmation (its own panel is the confirm step), so the row's Upgrade opens the
  Cities list's confirmation prompt (`ConfirmPromptViewModel`) filled with the popup's numbers and words: title
  "Upgrade Gold mine to level 4" (the Cities key) or "Resume the upgrade to level 2", message "The upgrade takes 4
  turns. / 1 turn left. While upgrading, the mine brings nothing.", price button with the gold cost.
- The row button looks like the popup's button: a price button "Upgrade 500" / "Resume 250", the price in red when the
  gold is short. Disabled with the reason as tooltip (shown on the disabled button) when the engine refuses.
- The whole row is the click target for the camera jump (Cities uses an eye button; the user asked for a row click). A
  row tooltip covered the Upgrade button's price, so instead a hint "Click a mine to see it on the map." sits in the
  header line.
- The engine query now carries the popup's next cost / turns / upgrade error per own mine (init properties), so the
  list needs no per-row popup query.
- After an upgrade the list keeps its sort order, so the upgraded row (now +0) moves down within its resource type
  under the default order (ties by income).

Decisions taken while writing the spec (change any of them by saying so):

- Built like the Cities overview (`docs/cities-overview.md`): a management screen with one tab, opened from a new pill in
  the world screen's top-left `Nav` row, so it gets the same tab bar, resource bar, close button, blur and Esc handling.
- Columns are fixed by the user's wish: resource (icon + name), level, status, income per turn. Plus position/land
  owner only where needed for the row click (question B).

## The problem today

Mines and mana sources are only visible one by one: find them on the map, click, read the info popup
(`WorldGetResourceNodeInfoCommand`). With mine upgrades on large maps (`docs/large-map-economy.md`: levels 1-5,
multi-turn upgrades, no income while upgrading, paused on capture) a player with many mines can't tell which are
upgrading, which are idle and what each earns.

## What the game already offers

- Mine state: `WorldResourceNode` (`ResourceType` = Gold, DeathMana, RuneMana, LifeMana, InfernalMana, GroveMana;
  `Level`, `Upgrade` = target level, turns done/total, paused). Ownership = owner of the mine's land.
- Income and upgrade numbers: `MineUpgradeCalculator` (income per level, next cost/turns, resume price) and the
  `WorldGetResourceNodeInfoCommand.Result` init props (Level, MaxLevel, Upgrade, NextLevelIncome, NextUpgradeCost,
  ResumeCost, UpgradeError).
- Upgrade action: `WorldUpgradeResourceNodeCommand(NodeId)`.
- List-screen pattern: `ManagementScreenViewModel.CreateForCities` + `Screens/Cities/CitiesTabViewModel` (sortable
  header, static `LastSortOrder`, upgrade from a row with the same confirmation as the single-object screen).
- Levels and upgrades only exist on maps bigger than 192x192 (`LargeMapRules`). On classic maps every mine is level 1
  and earns the base income.

## What the player sees

- A new pill **Finances** (key F) in the top-left row (after Cities), keycap shown on the pill like the others.
- One row per mine/source the player owns: icon + resource name, level `3 / 5`, status (`Idle`,
  `Upgrading to 4: 2 / 4 turns`, `Paused (captured), resume 334 gold`), income `+150 / turn` (0 while upgrading).
- Click a column header to sort; click again to reverse. Default: resource type (gold first), then income high first.
- Totals line at the bottom: income per resource type this turn (same numbers as the income screen).
- Classic maps: level and status columns hidden (nothing to upgrade), list and income still shown.

## Technical approach

- Engine: one read-only query `WorldGetFinancesOverviewCommand` returning a row per node the current player owns With the checkbox on it also
  returns mines on explored tiles with their owner.: id, position, type, level, max level, upgrade, current income, next
  cost/turns, resume cost, upgrade error. Reuses `MineUpgradeCalculator`; no rule, save or AI change.
- Client: `Screens/Finances/FinancesTabViewModel` + row view model + view copied from the Cities tab; pill in `Nav`;
  F in `WorldVisual.GetHotkeyCommands`; strings in all 7 catalogs (Russian translated).
- `WorldScreenView.ResourcePlate.cs` already slides the plate right when the pills touch it; check with five pills at
  1366x768 in Russian.

## Testing

- Engine: query tests (owned only, levels, upgrading = 0 income, paused, classic map = level 1, totals = income screen).
- Client: sort tests per column (mutation-checked), hotkey opens the screen, visual test with the real pack on a large
  map with mines in every state (EN + RU shots reviewed).
- Real client: AOT build, open with F on the `mapgen` map, compare the totals with the income screen.

## Phases

1. ~~Engine query + list screen + pill + hotkey + sorting + totals. ~1 day.~~ Done, see below.
2. ~~Row actions (question B/C): jump to mine and/or upgrade from the row. ~0.5 day.~~ Done, see below.

## Open questions

- ~~A. Hotkey~~ Answered: Finances, F (see Decisions).
- ~~B. Row click~~ Answered: close the list and centre the camera on the mine.
- ~~C. Upgrade button~~ Answered: yes, with confirmation.
- ~~D. Lost mines~~ Answered: owned mines by default, plus a "Show all visible mines" checkbox (D2).

## Phase 1 — done

Commits on `upgrade/economy-overview`, merged `--no-ff` into gallean-upgrade as b2a60d5e (parent reran the suite on the branch: 6177 passed, 13 assemblies): 374b2de0 (feature), f37dd47a (resource
plate under the pills + visual test).

What was built:

- Engine: read-only `WorldGetFinancesOverviewCommand` (`IncludeVisible` init flag). Rows: node id, position, resource
  type, land owner, level, max level, income per turn for the current player (difficulty/AI scaled, 0 while its own
  upgrade runs), `IsOwn`, and for own mines only the upgrade (paused resolved like the mine popup) and resume cost.
  `Totals` = the income screen's mine income; `HasLevels` = large-map rules. Classic maps: level 1 / 1, base income,
  no upgrades.
- Client: `Screens/Finances/` (`FinancesTabViewModel`, `FinanceRowViewModel`, `FinancesTabView.axaml`, copied from the
  Cities list), `ManagementScreenViewModel.CreateForFinances`, `WorldScreenViewModel.Finances.cs` (`OpenFinancesCommand`),
  pill **Finances** (gold icon, F highlighted) after Cities, `(Key.F, KeyModifiers.None)` in
  `WorldVisual.GetHotkeyCommands` (no E binding). Columns Resource, Owner (only with the checkbox), Level and Status
  (large maps only), Income per turn; clickable headers with an arrow on the sorted one; static `LastSortOrder` and
  `LastShowAllVisible`. Header line: own mine count + "Your mines per turn" with resource icons. 10 new strings in all
  7 catalogs, Russian translated.

Tests (all green):

- Engine `WorldGetFinancesOverviewCommandTests` (8): owned only, upgrading earns 0, captured upgrade paused + resume
  cost, include visible (rival + unowned, unexplored tile left out, rival upgrade hidden), totals own-only and equal to
  `WorldGetPlayerInfoCommand.ResourceNodesIncome`, difficulty scaling, classic map, rival's turn.
- Client `FinancesTabViewModelTests` (12): rows/texts/totals, totals = income screen, sort per column and reversed
  (Resource, Level, Status, Income as 4 cases; Owner), sort order remembered, checkbox adds rows + remembered, classic
  map hides levels, F hotkey returns `OpenFinancesCommand` (CanExecute true, opens the screen; E unbound), closed during
  another player's turn. Mutation check: 9 mutants of `FinancesTabViewModel` (each column's direction, status order,
  owner order, toggle, tie-break, remembered checkbox, remembered order) all caught.
- Visual `VisualTests.FinancesListTest` (256 map, real pack, mines idle / upgrading / paused / max level / rival /
  unowned, opened by a real F key press, EN + RU); `CitiesButtonWideResourcesTest` and `LargeMapResourcePlateTest`
  rerun for the five-pill HUD with all six resources at 9999 / 2.1B in English and Russian: no overlap, no ellipsis.
- Full non-visual suite: 6177 passed, 0 failed, 13 assemblies = 6157 + 20 new.

Real-client check (AOT build `~/work/gallean-build/finances-p1`, Debian 12 container, 1366x768, Middle-earth 320 map
via the editor's Save and play): F opens the list (11 own mines, all level 1 / 5 Idle +50 on turn 1); the totals line
(200 gold, 350 life mana) equals the income tooltip's Sources column (200 / 350). The checkbox shows the Owner
column (no foreign mine explored yet on turn 1). Upgrade states were checked by the visual test only.

Known limits:

- ~~Rows aren't clickable yet; jumping to a mine and the per-row Upgrade button are phase 2.~~ Done in phase 2.
- The list doesn't refresh while open on another player's turn (it only opens on your own turn).

## Phase 2 — done

Commit on `upgrade/economy-overview`: f507911a (feature, tests, visual test), merged `--no-ff` into gallean-upgrade as bd1c6fa4 (parent reran the suite on the branch: 6188 passed, 13 assemblies).

What was built:

- Engine: `WorldGetFinancesOverviewCommand.Mine` gained `NextUpgradeCost`, `NextUpgradeTurns`, `UpgradeError` (own
  mines on large maps only; the same numbers as the mine popup's `WorldGetResourceNodeInfoCommand`).
- Client: the row is a button (`ShowOnMapCommand`): closes the list and centres the camera on the mine through
  `WorldScreenViewModel.ShowPosition`, like the Cities list; works for own, rival and unowned rows. Per own mine a
  price button (`UpgradeMineCommand`): "Upgrade <cost>" for an idle mine below level 5, "Resume <cost>" for a paused
  upgrade; hidden for max level, a running upgrade, other players' and unowned mines and on classic maps; disabled
  with the reason as tooltip when the engine refuses (not enough gold shows the price in red, like the popup). It
  opens a `ConfirmPromptViewModel`; confirm dispatches `WorldUpgradeResourceNodeCommand` and refreshes the list
  (status, income 0, totals, gold). The button handles its own click, so the row behind it doesn't jump. 6 new strings
  in all 7 catalogs (Russian translated), existing keys reused for Upgrade, Resume, "level {0}" and the start title.

Tests (all green):

- Engine `WorldGetFinancesOverviewCommandTests` +3 (11): next cost/turns/error for idle, upgrading, paused and other
  players' mines with enough and too little gold, equal to the mine popup's numbers; classic map has none.
- Client `FinancesTabViewModelTests` +8 (20): row click closes the list and sets the camera for own / rival / unowned
  rows; button visibility per state and classic map; not affordable = disabled, red price, reason, no prompt; confirm
  start (title, message, price, gold - 2000, status "Upgrading to 4: 0 / 4 turns", +0, button gone, totals); confirm
  resume (gold - 250); cancel spends nothing.
- Mutation check of the new logic: 16 mutants, all built; 13 caught. Survivors are equivalent: the explicit refresh
  after the upgrade (the snapshot change refreshes the list too), `TargetLevel ?? Level + 1` (a paused upgrade always
  targets level + 1), and the client's own-mine check (the engine already leaves other players' upgrade fields empty).
- Visual `VisualTests.FinancesRowActionsTest` (256 map, real pack, 1366x768, real mouse clicks): rows with Upgrade /
  Resume buttons, the confirmation from a click on a row's button (the list stays open), the row after the upgrade
  with the other upgrade now short of gold, the world after a click on a rival row (camera on that mine), then in
  Russian the list, the resume confirmation, cancel, and a row click. Reviewed with vision: no ellipsis. It found two
  problems fixed before the commit: the row tooltip covered the button's price (now a header hint), and the Russian
  resume title ran out of the prompt (now "Resume the upgrade to level N"). `FinancesListTest` rerun: passes.
- Full non-visual suite: 6188 passed, 0 failed, 13 assemblies = 6177 + 11 new.

Real-client check (AOT build `~/work/gallean-build/finances-p2`, Debian 12 container, 1366x768, Middle-earth 320 via
the editor's Save and play, two Life mana crystals near the capital turned into gold mines and the Empire bank set to
9000 gold in the map files): F shows 11 own mines, each with "Upgrade 500"; clicking one opens "Upgrade Gold mine to
level 2 / The upgrade takes 2 turns"; Upgrade drops the gold 9400 -> 8900, the row shows "Upgrading to 2: 0 / 2
turns" and +0, the totals 300 -> 250 gold. Clicking that row closes the list and centres the camera on the mine (the
right-click popup there says "Upgrading to level 2: 0 of 2 turns"). Shots: `~/work/gallean-tools/out/finances-overview/p2-*`.
No UX problem left from the real run, so no follow-up commit.

Not checked in the real client (tests only): Resume of a paused upgrade, the disabled button and its tooltip, and a
click on a rival or unowned row (no foreign mine is explored on turn 1 of that map).
