# Finances overview (mines and mana sources list)

Spec for a gallean-upgrade game feature. Status: **spec, all questions answered; phase 1 not started.** Branch `upgrade/economy-overview`.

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

1. Engine query + list screen + pill + hotkey + sorting + totals. ~1 day.
2. Row actions (question B/C): jump to mine and/or upgrade from the row. ~0.5 day.

## Open questions

- ~~A. Hotkey~~ Answered: Finances, F (see Decisions).
- ~~B. Row click~~ Answered: close the list and centre the camera on the mine.
- ~~C. Upgrade button~~ Answered: yes, with confirmation.
- ~~D. Lost mines~~ Answered: owned mines by default, plus a "Show all visible mines" checkbox (D2).
