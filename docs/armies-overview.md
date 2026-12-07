# Armies overview (list of your armies, replaces the world map's army list)

Spec for a gallean-upgrade game feature. Status: **phase 1 merged ac0f1a16** (1fd3f768, f67c0e7e). **Phase 2 (Garrisons tab) merged 280dce38** (24673636). Feature done.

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

Decisions taken while building phase 1 (change any of them by saying so):

- The leader's portrait left of the columns is the game's unit portrait frame (`UnitPortrait` with the leader's face,
  52x66), not the army bar card's art: the card art shrunk to that size was a dark, hard to read figure. It shows the
  leader's own state like the units (red frame and lost-hitpoints fill when wounded, grey when dead).
- So the unit line under the columns shows the army's **other** units (the leader is already the big portrait), in the
  army grid's order; a lone leader has an empty line. The Units column still counts the leader (`3 / 4` = alive /
  all, like the old world map column).
- Wounded = the portrait's own lost-hitpoints fill plus a red frame (`Marker` = the warning colour); dead = the
  portrait's grey look; the level number sits bottom right on every small portrait. Hovering a portrait names the unit,
  its level and hitpoints.
- Column order and first-click directions: Leader (name A-Z), Level (high first), Leader type (Fighter, Explorer, Mage,
  Rod planter, Thief: the army bar's order), Movement (points left, high first, ties by maximum), Leadership (used,
  high first, ties by maximum), Units (alive, high first, ties by total), Items (gold + all manas added, high first),
  Order status (move order, exploring, auto rod, none; sooner arrival first), Experience (closest to the next level
  first; max level last). A second click reverses. Ties everywhere: leader type, level, experience (the army bar's
  order), then name. Default: Leader type.
- Order status texts: "Move order, N turns" (the card's `» N`), "Exploring", "Auto rod", or "-" (like Items with
  nothing). Auto rod wins over exploring (a rod planter is also an explorer internally), like the card's icon.
- Experience shows `340 / 500` or "Max level" (leaders at the scenario's leader level cap).
- The list opens on your own turn only (like Finances; it reads the current player's armies) and lists every army of
  yours, also those standing in a city.
- The pill's label ("Armies", "Армии") doesn't contain K, so the pill got a tooltip "List of your armies (K)".
- The engine query `WorldGetArmyListCommand` needed no new fields: movement points, leader type and experience are
  public through `IUnitStatsProvider`/definitions on the client; the order states are client-side
  (`WorldScreenViewModel.GetArmyOrderStatus`).
- The world map overlay lost everything that only served the column: row focus, its zoom-in (`WorldMapLayout.CenterOn`)
  and the ring around the picked army. The overlay's hint line never named the column, so it is unchanged.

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

1. ~~Armies screen (Armies tab with the unit line and Show units checkbox) + pill + K + sorting, army column removed from the map overlay. ~1 day.~~ Done, see "Phase 1 — done".
2. ~~Garrisons tab. ~0.5 day.~~ Done, see "Phase 2 — done" (not merged).

## Open questions (asked one by one)

1. ~~Key~~ Answered: K.
2. ~~Columns~~ Answered: all proposed + experience to the next level.
3. ~~Row click~~ Answered: close, select the army, centre the camera.
4. ~~Which armies~~ Answered: two tabs, Armies on the map and Garrisons.

## Phase 1 — done

Commits on `upgrade/armies-overview` (base gallean-upgrade 45fbef23), merged `--no-ff` as ac0f1a16 (parent reran the suite on the branch: 6204 passed, 13 assemblies):
1fd3f768 (feature, tests, visual test), f67c0e7e (follow-up from the real-client run: "-" for no order).

What was built:

- Client: `Screens/Armies/` (`ArmiesTabViewModel`, `ArmyRowViewModel` + `ArmyUnitViewModel`, `ArmiesTabView.axaml`,
  copied from the Finances list), `ManagementScreenViewModel.CreateForArmies` (one tab now; phase 2 adds the Garrisons
  tab to the same list and Q / E then switch them like the capital's tabs), `WorldScreenViewModel.Armies.cs`
  (`OpenArmiesCommand`, `GetArmyOrderStatus` from `confirmedOrders` / `exploringStacks` / `roddingStacks`,
  `SelectArmyFromList` = the army bar card's `SelectStackItemCommand`), sixth pill **Armies** (banner icon, tooltip with
  K) after Finances, `(Key.K, KeyModifiers.None)` in `WorldVisual.GetHotkeyCommands` (U / J stay Quests). Rows: leader
  portrait, leader name, level, leader type, movement left / max, leadership used / max, units alive / total (dead in
  the warning colour), carried item value (`ResourceSetView`, bag + equipped), order status, experience `n / next`;
  the unit line under the columns; clickable headers with an arrow; static `LastSortOrder` and `LastShowUnits` (on at
  start). Header: army count, hint "Click an army to select it on the map.", Show units checkbox.
- World map overlay: the 300 px army column and its code removed (`WorldMapArmyRowViewModel`, `WorldMapArmies`,
  `FocusWorldMapArmy`, `TakeWorldMapFocus`, `ArmyRowZoom`, `WorldMapLayout.CenterOn`, the highlight ring in
  `MinimapRenderer.RenderWorldMap`, its styles); the map takes the full width. `docs/world-map-overlay.md` notes the
  move (decision L + follow-up section).
- Strings: 20 new in all 7 catalogs (Russian translated: Армии на карте, Показать воинов, Тип предводителя, Воитель,
  Следопыт, Маг, Жезлоносец, Вор, Марш, Разведка, ...); "Your armies" removed (only the old column used it); the old
  column's tooltips are reused on the Leadership / Units / Items headers.

Tests (all green):

- Client `ArmiesTabViewModelTests` (17): rows and texts for five armies (one per leader type, wounded/dead units, bag
  and equipped items, move order / exploring / auto rod restored like after a load, a rival army not listed), unit
  line (leader separate, dead kept, wounded flag, tooltip), sort per column and reversed (9 cases), sort order
  remembered, Show units remembered (on at start), K opens the screen with one tab and U / J still open the quest log,
  row click closes the list + selects the army + centres the camera (2 cases), closed on another player's turn.
- Mutation check (own byte-replace runner, every mutant built with 0 errors before reading results): 26 mutants of the
  sort keys and directions, tie-break, toggle, remembered order / checkbox / default, row close / select, leader
  exclusion, order precedence, K binding. 25 caught (the movement tie-break survived at first; a tie on movement
  points left was added to the test data and it is caught now); 1 equivalent survivor: `CanOpenArmies`'s own-turn
  check (`IsBusy` already includes "not the view player's turn").
- `WorldMapOverlayTests`: `ArmyRowsTest` and `CenterOnZoomsInSoTheArmyIsInTheMiddleTest` removed, the O-key part kept
  as `OwnershipKeyOnlyInsideTheOverlayTest`.
- Visual `VisualTests.ArmiesListTest` (S107, real pack, 1366x768, 15 armies: every Empire leader type at levels 1-7,
  soldiers up to the leadership with wounded and dead ones, potions, a move order, two explorers, a rod planter; opened
  with a real K press): list, scrolled end, Show units off by a real checkbox click, sort by a real header click, a real
  row click (list closes, that army selected, camera on it), then Russian with units off (remembered) and on. Every
  shot reviewed with vision: no ellipsis, no overlap. It found the dark leader art (now the unit portrait frame).
  World map visual tests rerun (`WorldMapTest`, `WorldMapLargeTest`, `WorldMapArmiesTest` and `WorldMapRussianTest`
  now assert no army column and the map 1298 of 1366 px wide); six-pill HUD rerun with all six resources at 9999 /
  2.1B in English and Russian (`CitiesButtonWideResourcesTest`, `LargeMapResourcePlateTest`): the plate sits under the
  pills, nothing overlaps.
- Full non-visual suite: 6204 passed, 0 failed, 13 assemblies = 6188 - 2 removed overlay tests + 1 + 17 new.

Real-client check (AOT build `~/work/gallean-build/armies-p1` from 1fd3f768, Debian 12 image, Xvfb 1366x768,
Middle-earth 320 via the editor's Save and play; a save edited to give the Empire three armies with wounded and dead
units and potions, loaded through the game menu): K opened "Armies on the map" with 3 rows and the unit line (red
wounded Archer, grey dead Apprentice); L on the Archmage showed "Exploring" and 0 / 20 movement; unticking Show units
hid the lines, a click on Experience sorted; a click on the Ranger row closed the list, selected the Ranger (card
raised, reach shown) and centred the camera on it; M showed the overlay without an army column, map full width;
reopening with K kept Show units off and the Experience sort; the pill tooltip reads "List of your armies (K)". Log:
only the explore walk's normal `InsufficientMovement` stop. Shots: `~/work/gallean-tools/out/armies-overview/real-*`.
UX fix from the run (checked by tests and the visual test only): an army without an order showed a blank Order cell;
it now shows "-" like Items (f67c0e7e).

Known limits:

- The list doesn't mark which army is selected in the world, and it doesn't refresh while open if an order changes
  (orders can't change while it is open).
- Not checked in the real client: Russian (visual test only), a move-order row and an auto-rod row (visual and client
  tests only), many armies (visual test with 15).

## Phase 2 — done

Commit on `upgrade/armies-overview` (base gallean-upgrade 1338753f): 24673636 (feature, tests, visual test). gallean-upgrade moved
meanwhile (item type weights, 980faff8): re-merged into the topic (d2bbb39b), suite rerun there: 6242 passed = 6214 +
the 28 item-type tests, 0 failed, 13 assemblies; then merged `--no-ff` as 280dce38. No UX follow-up commit: the real-client run found nothing to fix.

What was built:

- Client: `Screens/Armies/GarrisonsTabViewModel.cs` + `GarrisonRowViewModel.cs` + `GarrisonsTabView.axaml` (copied
  from the Armies tab), added as the second tab of `ManagementScreenViewModel.CreateForArmies`; the management screen's
  own tab bar, Q / E keycaps and keys switch the tabs (nothing new needed for that), K still opens the Armies tab.
  Rows come from the existing read-only `WorldGetCitiesOverviewCommand` (wounded, dead, slots used / capacity) plus the
  garrison grid; no engine change. The unit portraits reuse phase 1's `ArmyUnitViewModel` and portrait styles (level
  bottom right, wounded = lost-hitpoints fill + red frame, dead greyed, hover names the unit).
- Columns: City (name), Level ("Capital" for the capital), Garrison (portraits, or "No garrison" in the warning
  colour), Units alive / total (warning colour when some are dead), Wounded, Slots used / capacity. Header: garrison
  count and the hint "Click a city to open it."; no Show units checkbox on this tab.
- Strings: 9 new in all 7 catalogs (Russian: Гарнизоны, Гарнизонов: {0}, Нажмите на город, чтобы открыть его., Ранены,
  Места, tooltips with воины / гарнизон). "Garrison", "City", "Level", "Units", "Capital", "No garrison" reused.

Decisions taken while building phase 2 (change any of them by saying so):

- Sort: the capital stays first in every order, also reversed. First clicks: City A-Z (default, like the Cities list),
  Level high first, Units alive high first (ties by total), Wounded high first, Slots used high first (ties by
  capacity); a second click reverses; ties by name. The Garrison (portraits) column isn't sortable. The order is a
  static `LastSortOrder`, remembered while the game runs, separate from the Armies tab's.
- Slots count like the city screen's garrison counter: a large unit takes two, dead units still take their slots.
- A row click opens the city screen on top of the list (`CreateForFortification`, like the Cities list); Esc / close
  returns to the list on the Garrisons tab. The city screen's A / D city cycle follows the Cities list's order (it is
  shared with the Cities list), not the Garrisons tab's sort.
- The tab lists only on your own turn, like the Armies tab (the screen opens only then).

Tests (all green):

- Client `GarrisonsTabViewModelTests` (10): rows and texts for a capital and five cities (an empty garrison, wounded,
  dead, a large unit taking two slots, a rival city not listed), unit portraits (level, wounded, dead, tooltip), sort
  per column and reversed with the capital first (5 cases), sort remembered, row click opens the city and Esc returns
  to the Garrisons tab, tab switching (K opens the Armies tab, E / Q switch and wrap, tab click, Show units doesn't
  touch the garrisons, reopening with K starts on the Armies tab). `ArmiesTabViewModelTests.HotkeyTest` now expects
  two tabs.
- Mutation check (`scripts/mutate_check.py`, every mutant built with 0 errors): 24 mutants of the capital-first rule,
  each column's key, direction and tie-break, the toggle, remembered / initial / default order, the row click, alive
  and wounded counts, empty garrisons dropped, the tab added and its order, the Capital text. All 24 caught (the slots
  key survived at first because every test unit took one slot; a large unit was added to the test data).
- Visual `VisualTests.GarrisonsListTest` (S107, real pack, 1366x768; the capital and all five cities given to the
  player, one empty, wounded and dead units): K, real E key, header click (Wounded), a real row click into the city,
  real Esc back, Q back to the Armies tab, then Russian (reopened with K, E). Every shot reviewed with vision: no
  ellipsis, no overlap. `ArmiesListTest` rerun (passes, tab bar now shows both tabs, Russian fine).
- Full non-visual suite: 6214 passed, 0 failed, 13 assemblies = 6204 + 10 new.

Real-client check (AOT build `~/work/gallean-build/armies-p2` from 24673636, Debian 12 image, Xvfb 1366x768,
Middle-earth 320 via the editor's Save and play; a save edited to give the Empire's own cities garrisons with wounded
and dead units, two cities left empty, loaded through the game menu): K opened Armies on the map; E switched to
Garrisons with 6 rows (capital first, "No garrison" on Edoras and Helm's Deep, red-framed wounded and grey dead
portraits, 3 / 4 alive in the warning colour); Q went back to Armies, a click on the Garrisons tab switched again; a
click on the Slots header sorted (arrow shown); a click on the Dol Amroth row opened its city screen (garrison 4 / 4);
Esc returned to the Garrisons tab with the same sort. Log: no errors. Shots:
`~/work/gallean-tools/out/armies-overview/p2-*` (real client `p2-0*`, visual test `p2-visual-*`).

Known limits:

- Not checked in the real client: Russian (visual test only).
- gallean-upgrade moved to 05404b25 while phase 2 was built; the branch wasn't re-merged with it (the parent does that).
