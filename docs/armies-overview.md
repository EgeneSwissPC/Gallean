# Armies overview (list of your armies, replaces the world map's army list)

Spec for a gallean-upgrade game feature. Status: **spec, all questions answered; phase 1 not started.** Branch `upgrade/armies-overview`.

## Decisions

The user's wishes (voice message in Russian, 2026-12-06):

- **Remove** the list of your armies from the world map overlay (M, `docs/world-map-overlay.md` decisions I, J).
- Make **the same kind of screen as Finances** (`docs/finances-overview.md`): a list with portraits ("icons") and
  level, only for armies/units, opened with a letter key; he asked for **U**.

Facts that affect the decisions:

- U is taken: U and J both open Quests today (`WorldVisual.GetHotkeyCommands`: `(Key.U or Key.J) => OpenQuestCommand`),
  and the Quest pill shows the keycap U (`WorldScreenView.axaml` `HotkeyLabel Hotkey="U"`). Upstream binds U/J to
  Quests as well, so U for armies is gallean-upgrade only. Free letters in gallean-upgrade: E, H, K, Q, V, Y, Z.

User answers (2026-12-06):

- 1: the Armies screen opens with **K**; Quests keep U and J unchanged.
- 2: all proposed columns plus the leader's **experience to the next level** (e.g. `340 / 500`), sortable.
- 3: a row click closes the list, selects that army and centres the camera on it (like a click on its bar card).
- 4: **two tabs** in the same screen, switched in the tab bar like the capital's tabs (Spellbook / Spell groups),
  Q / E and the keycaps as in every management screen: **Armies on the map** (armies with a leader) and
  **Garrisons** (city garrisons). K opens the Armies tab.

- 5 (follow-up): Armies tab row layout: the leader's portrait on the left, the attributes (columns) right of it, and
  **under them one line of small portraits of all the army's units** (level on each, wounded with the red ring, dead
  greyed). A **"Show units"** checkbox in the screen's header shows or hides that line for every row at once.

Decisions taken for 5 (change any of them by saying so): the checkbox is on at start and is remembered while the
game runs (like the Finances "Show all visible mines" checkbox); it applies to the Armies tab only, since a garrison
row is its units.

Decisions taken for the Garrisons tab (change any of them by saying so):

- One row per own city with a garrison: city name (capital first), city level, portraits of the garrison units with
  their level, units alive / total, wounded, garrison slots used / capacity. Sortable like the Armies tab.
- Row click opens that city's screen (as in the Cities list), since a garrison has no army to select.
- Cities with an empty garrison are listed too ("No garrison"), so you see which cities are open.

Decisions taken while writing the spec (change any of them by saying so):

- Built like Cities and Finances: a one-tab management screen opened from a new pill in the top-left `Nav` row
  (sixth pill; the resource plate already moves under the pills when the top row is full, Finances phase 1).
- Rows reuse the army list's engine query `WorldGetArmyListCommand` (portrait, leader name, level, leadership, alive,
  carried item value) and the army bar card's look.

## The problem today

Your armies are visible only in the army bar at the bottom (five cards at a time, Tab to cycle) and in the column
right of the world map overlay, which takes 300 px of the map and can't be sorted.

## What the player would see

- A pill **Armies** (key K) in the top-left row.
- One row per army: portrait, leader name, level, leader type, movement points left / max, leadership used / max,
  units alive / total, carried item value, order status (move order, exploring, auto rod), leader experience to the
  next level.
- Click a column header to sort, again to reverse (like Finances).
- The world map overlay keeps the map, legend and layers; its army column is removed and the map gets the width.

## Technical approach

- Engine: extend `WorldGetArmyListCommand` rows with init properties (movement points, leader type) if the client
  can't read them already; no rule, save or AI change.
- Client: `Screens/Armies/` copied from `Screens/Finances/`; pill + key; remove the column from
  `WorldMap` overlay view/view model and its tests; update `docs/world-map-overlay.md` and the overlay hint line.

## Testing

Engine query tests, sort tests (mutation-checked), key test, visual test EN + RU with many armies, overlay visual test
updated, full suite, AOT real-client check.

## Phases

1. Armies screen (Armies tab with the unit line and Show units checkbox) + pill + K + sorting, army column removed from the map overlay. ~1 day.
2. Garrisons tab. ~0.5 day.

## Open questions (asked one by one)

1. ~~Key~~ Answered: K.
2. ~~Columns~~ Answered: all proposed + experience to the next level.
3. ~~Row click~~ Answered: close, select the army, centre the camera.
4. ~~Which armies~~ Answered: two tabs, Armies on the map and Garrisons.
