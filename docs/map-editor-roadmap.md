# Gallean Upgrade – map editor: what's missing and next steps

Brainstorm notes, started 2026-11-16 on branch `gallean-upgrade` at `84072f5`; updated 2026-11-16 after landmark
placement (commit `2931c5c`), 2026-11-17 after the placement preview (commit `07c76c6`) and after roads in the engine
plus the MapFromPlan generator (commits `418e463`, `9d96d14`), after the road tool (commit `219ecd5`), after
planning rods and the economy panel, after rods in the engine (commit `ca0330f`), after the rod tool (commit
`97fe196`), after the economy panel (commit `687944d`), after the starting bank (commit `8ac6ac2`) and after the land
spread preview (commit `caab9b3`), and after the three locations phases (commits `8a6ffe2d`, `8b9ccde8`,
`b31aa076`), and after the seven events phases (2026-11-19/20, last merge `2f85594c`), and after the "capture a
city" order, the map rules and MapFromPlan's event support (2026-11-20, see "Task: map rules"), and after armies on
water and sea creatures (2026-11-20, see "Task: water armies"). Each section is meant as a separate task.

## Decisions so far

- **No AI changes for now.** Part of this work should be merged upstream, and changing the AI would get in the way.
  The AI idle problem on custom maps is documented in `docs/ai/notes-custom-map-ai.md`. It stays unfixed for now.
- Victory settings are a good idea, but not priority 1.
- Player settings, landmarks/roads/looks and items are all wanted. The order is still open (see "Open questions").
- **Landmarks block armies, like in the game.** The editor writes normal `SLmark` rows and the game treats them as it
  treats the original maps' landmarks. Decoration-only landmarks would need a change to the game rules (`WorldPlan`),
  which goes against "editor changes must not change the game". Landmarks of the mountain type (49 of them: 42 in
  Terrain, plus two cemeteries, the Unholy Gates and three elven houses) also make their tiles count as mountains, as
  in the original maps.
- **Roads are laid along a path, like an army's path in the game**: one click starts, the road to the cursor is shown
  with the game's road pieces (joined with existing roads, junction pieces where roads meet), the next click lays it.
  No brush size (a road is one tile wide). Roads still clear forests (amber in the preview), as in `SetRoad`.
- **Road INDEX like the original maps**: SRoad `INDEX` uses the original numbering (measured on all 13,227 road tiles of
  the 95 maps), not the neighbour mask. The game ignores it either way. The pack has one look per road piece, so `VAR`
  stays 0 (the original maps use 0 and 1).
- **Placement preview**: green/red/amber, on by default (checkbox and P key to switch it off), no ghost sprites for
  now. Its rules are the editor's placement rules; `Place*` run the same checks, so preview and click can't disagree.
- **Rods paint their first 2 tiles like in the game**: placing a rod turns 2 tiles into its race's land (and flips the
  3x3 of any resource they touch), as the game does on the turn a rod is planted. Removing a rod leaves the land, as
  in the game.
- **No neutral rods** for now: neutral land doesn't spread, so a neutral rod would only block other races. Maybe later.
- **Economy panel at Average difficulty**: income is shown at Average (no difficulty bonus, AI attitude 100 %). It
  also shows the race's base income from its capital, so totals match what the game pays on turn 1.
- **Starting bank per race**: gold and all five manas (default 500 gold, 1500 own mana, other manas 0, all editable),
  with a "Same for all races" button, in the economy panel.
- **Land spread preview**: a turn bar like the unit level bar (-10, -, Turn N, +, +10) redraws the map with N turns of
  spread from capitals, villages and rods, and the panel's numbers follow. Editing is off while N > 0. Hotkey E opens
  the panel.
- **Locations: Ctrl+click places a zone inside another**, since a click inside a zone selects it.
- **Locations are editor-only, radius 0–3, no army orders yet**: not shown in the game (not even dev tools; maybe
  later); radius 0–3 like the engine, so maps stay upstream-compatible; the move-to/defend-location orders belong to
  the separate armies task. Names show like landmarks (hover line, right-click info) plus a label on the map.
- **Events: a Scratch-style block editor** ("When" hat with condition blocks, "Then" with effect blocks, sentences
  with pickers, drag-drop palette), for players who just want to design a level. Editor-only: the game's own event
  tables and code. OR and "on turn N" are offered in the blocks and saved as the game's events. Recipes replace the
  separate victory settings task. Spec: `docs/map-editor-events.md`.
- **Map rules are opt-in and saved in a new `SRules.json`** (Gallean Upgrade only; the original scenarios have none, so
  nothing changes there): mage towers charge more for other races' spells (diplomacy keeps the list price), and each
  kind of neutral can be its own side. New maps start with both off.
- **Neutral kinds = the game's neutral subraces** (free men, wild elves, greenskins, dragons, marsh folk, sea creatures,
  barbarians, wolves; plain neutrals stay with player 0), decided by an army's leader and a village's garrison, like
  `tools/NeutralSplitter`. Different kinds are hostile (the engine has no "neutral but not allied").
- **Armies on water, like the original maps**: any army may stand on water, where the game draws it in a boat (434 of
  the 1,003 armies on water in the 111 original maps have a land leader). The three sea creatures that lead armies
  (Mermaid, Sea Serpent, Kraken; water-only in the data) stand only on open water: the tile and the 8 around it are
  water, tiles outside the map count as water, exactly the game's rule for where they can move (all 569 sea armies of
  the original maps stand there). Elsewhere the leader list greys them out instead of refusing on save.
- **Upstream custom scenarios (v0.20.2 merge, user decision 1 = option B)**: upstream's game can import original
  `.sg`/`.csg` scenario files (`ScenarioLibrary`, `AppDirectories.Scenarios`). Editor maps (S600-S899 folder) stay a
  separate second source plugged into that library and play exactly as before. **Export as .sg** (button under Save and
  play; saves first) writes `<data folder>/Exports/<map name>.sg` (characters Windows refuses become `_`) that upstream's
  importer loads, and shows the path. The .sg format has no place for the map rules (town income, neutral kinds, mine
  levels...), the editor's event extras or translations: the result says so, and those stay with the editor map. Texts
  use code page 1252, 1251 or 1250, whichever loses the fewest characters (the importer detects it). Tests:
  `ScenarioFileWriterTests` (GreywaterCrossing.sg round trip, Cyrillic), `CustomMapTests.ExportAsSgRoundTripsThroughImporterTest`,
  `MapEditorScreenViewModelTests.ExportSgTest`. The minimap box is 140 px high instead of 170 to make room (its 2:1
  diamond keeps its size; the view frame clips at the top when the camera looks far past the map's top corner).
  Layering (decision 6): the editor folder is the library's optional `ScenarioLibraryConfiguration.CustomMapsDirectory`
  (`ScenarioLibrary.CustomMaps.cs`: editor maps listed, loaded and translated from it); the map store, AI tournament,
  battle bench and editor preview are made by `ScenarioLibrary` (`CreateMapStore`, `CreateAiTournament`,
  `CreateBattleBench`, `BuildEditorPreview`) on its one copy of the game tables, so `Gallean.Client` doesn't reference
  `Gallean.Entities` (as upstream) and `CustomMapStore.List` returns `CustomMapInfo`.
- **Sea creatures keep their water**: the Land brush leaves a sea creature's 3x3 alone and villages, capitals, ruins and
  sites can't cover it (they turn water into land); landmarks may stand next to it (they keep the water). The Water
  brush now paints under any army (it sails).

## Already in the editor

- Terrain brushes: land, water, forest, mountains, clear.
- Capitals:
  - place and move them
  - set the garrison (the race's guardian always stays, 6 places in all)
  - set the stationed army (starts with the race's first leader; for a human player that leader is replaced by the
    one chosen when the game starts)
- Armies:
  - leader and units, with levels from each unit's own level up to 99
- Villages:
  - name, owner and level 1–5
  - garrison, and stationed army, on one screen
- Resources: gold mines and mana sources.
- Ruins: name, look, gold reward, one item reward, guards.
- Treasure bags: on land or water, up to 16 items.
- Sites:
  - merchant (items with stock)
  - mage tower (spells)
  - mercenary camp (units with levels)
  - trainer
- Landmarks (new):
  - all 156 of the game, in a picture palette split by the game's 4 categories (Misc 19, Buildings 32,
    Structures 50, Terrain 55), with a size filter (1x1 to 5x5)
  - on land or water (the game then draws the water picture), half in the water works too
  - click to place centred on the tile, click a landmark to remove it, Ctrl+Z to undo
  - the hover line and the right-click info show the landmark's name
- Right-click info for capitals and villages shows them as their owner sees them (editor only).
- Rods (new): tool "Rods"
  - pick a race on the map, click land to plant a rod: like the game on the turn a rod is planted, it turns the
    nearest 2 tiles into the race's land, and a mine they reach changes owner (amber in the preview, with "takes
    Gold mine from nobody")
  - game rules: no water, mountains, buildings or landmarks, nothing on the tile, no other rod within 2 tiles (both
    rods shown red, the line says where the other one is)
  - click a rod or Shift+click to remove it (its land stays); Ctrl+Z undoes; saved and loaded like the game's rods
- Economy panel (new): "Economy (E)" button or E key
  - per race: land tiles and %, rods, and for each resource type how many stand on its land, capital income,
    resources income and total per turn, at Average difficulty, from the game's own income code; then resources on
    unowned land
  - follows every change (paint, objects, rods, undo); click a race to outline its resources and rods on the map
  - starting bank per race: gold and all five manas (default 500 gold, 1500 own mana, the rest 0), "Same for all
    races"
  - land spread preview: a turn bar (-10, -, +, +10) redraws the map and the numbers with the land after N turns of
    the game's spread (nobody moving); nothing is edited meanwhile, a click goes back to the map
- Roads (new): tool "Road"
  - click a tile to start, move the mouse: the road to the cursor takes the cheapest way around water, mountains,
    capitals, villages, ruins, sites and landmarks, follows existing roads, and avoids forests when it can
  - it is drawn with the game's 16 road pieces before it is laid, outlined green (amber where it clears a forest);
    where it meets a road the pieces turn into junctions and crossroads
  - the next click lays it and the road carries on from that tile; the same tile again or Esc stops
  - Shift+click removes a road tile; a click where a road can't go, or can't reach, says why; Ctrl+Z undoes
- Events (new): list (V) and a Scratch-style block editor (`docs/map-editor-events.md`, all 7 phases done)
  - every condition and effect kind of the game as 47 colour-coded blocks (18 conditions, 29 effects), dragged or
    clicked into a "When" hat ("or" sets) and a "Then" stack; settings in plain words; texts in English with optional
    translations; message preview in the game's own popup
  - "On map" picks zones, cities, ruins, armies, sites and landmarks; the hover line says which events use an object;
    deleting a used object asks once; broken events turn red and are left out of the saved game (kept in the editor)
  - recipes in the list (capture a city, reach a zone, survive N turns, hold out, lose a city, warning, ambush, ruin
    message), with automatic "conquers all capitals" wins
  - army templates (armies events create, with order), variables, and the chain screen (which event switches which,
    events that can never fire in orange)
- Map rules (new), in the economy panel: "Mage towers: spells of other races cost more by N %" and "Each kind of
  neutral is its own side"; saved in `SRules.json`
- Mage tower restock (new, maps bigger than 192x192, `docs/large-map-tower-restock.md`): the Shops block of the
  economy panel has the tower interval slider and five spell level weights with chances; the mage tower screen has
  five race tick boxes (none = every race)
- Army orders: "capture a city" (the game's SecureCity) for templates and the order block, next to defend a city
- Armies on water (new): any army on water sails in a boat; the sea creatures (Mermaid, Sea Serpent, Kraken) lead
  armies on open water (the tile and the 8 around it water); the Army hover line says "open water" or "near the
  shore", the leader list greys sea creatures out where they can't live (and in villages and capitals)
- Locations (new): tool "Locations" and list (L)
  - click places a named zone (1x1 to 7x7, + / -), its name typed in the list row; click selects, drag moves (snaps
    onto the map, Esc puts it back), Ctrl+click places a zone inside another, Shift+click removes; X/Y boxes
  - drawn as pale squares with names while the tool or list is on; the hover line lists every zone on a tile
  - list over the left of the map: sorted by name, search, size and position, rename in the row, delete, click to go
    there; saved as `SLoc` rows with Tscen names, never shown in the game
- Placement preview (new), for every tool:
  - green tiles where the object or brush goes, red where a tile blocks it, amber where a tile visibly changes
    (forest cleared, a whole mountain removed, water turned into land)
  - the hover line says what a click does ("Village (4x4): blocked by a capital at 10, 6", "Cemetery: click removes
    it", "Water brush, size 1: paints 9 tiles · removes 1 mountain")
  - a gold outline (or the game's hover cursor) on an object a click opens or removes; moving a capital outlines its
    current place

## Missing: things you can't place yet

| Object | Notes |
| --- | --- |
| ~~Rods~~ | done: tool "Rods" (commits `ca0330f`, `97fe196`); see "Task: rods and the economy panel" |
| ~~Locations~~ | done: tool "Locations" (`docs/map-editor-locations.md`, see "Task: locations") |
| ~~Events~~ | done: list (V), block editor, recipes, army templates, variables, chain screen (`docs/map-editor-events.md`) |
| ~~Army templates~~ | done: "Armies" in the events list (events phase 5) |

## Missing: settings on things you can place

- **Map:**
  - There's no description box, so every map says "A custom map."
  - The briefing is fixed ("Destroy the enemy capitals.").
  - There are no victory conditions. This is also why the AI never gets map goals: it only gets them from victory
    events.
- **Players:**
  - ~~Starting gold and mana are fixed at 500 and 1500.~~ Done: starting bank per race in the economy panel.
  - There are no starting buildings or spells.
  - You can't choose human or computer per race, or set the difficulty.
  - All races get the same relations, and the lord type is fixed.
- **Armies:**
  - Leaders can't carry items.
  - The order is always normal, and neutral armies always stand still.
  - ~~There are no armies on water and no boats.~~ Done: armies on water sail in boats, sea creatures on open water
    (see "Task: water armies").
  - You can't name leaders or set AI priority.
- **Terrain:** mountain and forest looks are random and can't be picked.
- **Ruins:** gold and one item only, no mana.
- **Villages:** no riot, protection or growth settings (minor).
- **Landmarks:** no custom description (the scenario's `DESC_TXT`; no original map uses it either).

---

## Task: player settings

Ideas:
- per race: human or computer, and starting gold and each mana
- lord type: warrior, mage or guildmaster
- buildings already built and spells already known at the start
- diplomacy between each pair of races
- the map's default difficulty

UI idea: one "Players" screen, opened from a button in the editor.

Technical pointers:
- Written in `CustomMapWriter.BuildRows`:
  - player rows (`Splayer`: bank, lord, IS_HUMAN, ALWAYSAI, buildings, known spells)
  - `StartingGold`/`StartingMana` constants and `GetStartingBank`
  - relations (`SRel`), currently all set to the same value
- `CustomMapPlayer` (in `CustomMap.cs`) would get the new fields. Save/load goes through `CustomMapStore.FromState`.

Starting gold and own mana per race moved to "Task: rods and the economy panel".

## Task: rods and the economy panel

Full description: `docs/map-editor-rods-economy.md`. Summary:
- Rod tool: pick a playable race, click to place (game rules: not on water, mountains, structures, armies or bags; no
  other rod within 2 tiles), the 2 tiles the rod converts and any flipped resources shown amber, Shift+click removes,
  Ctrl+Z undoes. The writer gets `SRod.json`; no original map has rods, so the loader's rod path gets its first test.
- Economy panel: one block per race laid out like the game's "Income per turn" table (resources of each type on the
  race's land, capital income, resources income, total at Average difficulty), land %, rods, plus a block for
  resources on nobody's land. Numbers come from `WorldGetPlayerInfoCommand` on the editor's preview state, so they
  match the game. Clicking a race outlines its resources and rods.
- Starting bank per race in the panel (gold + all five manas), "Same for all races". Hotkey E.
- Land spread preview: turn bar (-10/-/+/+10) that redraws the map after N turns of spread, numbers per turn.
- Phases: rods in engine and writer (~1 day), rod tool (~0.5 day), economy panel (~1 day), starting bank (~0.5 day),
  spread preview (~1 day).

Phase 1 — done (branch `upgrade/map-editor-rods`, commit `ca0330f`, merged as `367c0bb`): `CustomMapRods.cs`
(`PlaceRod`/`PreviewRod`/`RemoveRod`, game planting rules, the first 2 tiles claimed by a port of the game's spread,
including the 3x3 resource flip and rod-guarded mines), other tools respect rods, `SRod.json` (`RO` + n), `FromState`
and `ApplyTerrain` read rods, landmarks remember the mountain type. Tests: `CustomMapTests.Rod*` (the spread checked
against the game's `ExpansionCalculator` on 3,996 placements), suite 5204. Real client: the rod is drawn in the editor
and the game, and the mines it took pay from turn 1. Finding: neighbouring mines flip together (one mine's 3x3 can
reach the next). Details: `docs/map-editor-rods-economy.md` ("Phase 1 — done").

Phase 2 — done (branch `upgrade/map-editor-rod-tool`, commit `97fe196`): tool "Rods" with a race box, hover
preview and line, click or Shift+click on a rod removes it, undo. The tool list has 3 columns now, so every tool's
settings stay visible at 1366x768. Fix on the way: the editor drew the game's land fade-in at time zero, so the last
race-land change (any tool) showed the old land until the next change; it now shows changes at once. Tests:
`MapEditorScreenViewModelTests.RodTest`, `VisualTests.MapEditorRodsTest`; suite 5205.

Phase 3 — done (branch `upgrade/map-editor-economy`, commit `687944d`, merged as `fedcdeb`): the economy panel
(`CustomMapEconomy` on the preview state with the game's `PlayerIncomeCalculator`, at Average as a human player;
`MapEditorScreenViewModel.Economy.cs`; E key; selected race outlined on the map). Tests: `CustomMapTests.EconomyTest`,
`MapEditorScreenViewModelTests.EconomyPanelTest`, `VisualTests.MapEditorEconomyTest`; suite 5207.

Phase 4 — done (branch `upgrade/map-editor-starting-bank`, commits `8ac6ac2`, `97db6a5`, merged as `837acdf`):
`CustomMapPlayer.StartingBank`, written as the `Splayer` bank; the panel's starting bank editor and "Start:" lines;
"Economy (E)" moved into the title row. Real client: the turn-1 treasury equals the bank plus the panel's income.
Tests: `CustomMapTests.StartingBankTest`, `MapEditorScreenViewModelTests.StartingBankTest`; suite 5209.

Phase 5 — done (branch `upgrade/map-editor-spread-preview`, commit `caab9b3`, merged as `a6e6b66`):
`CustomMapSpreadPreview` (the game's turn-start spread per race, cached, checked against the real engine for 8 turns)
and the turn bar in the economy panel; far steps on a background thread (512 map: ~0.2 s a turn). Tests:
`CustomMapTests.SpreadPreviewAgreesWithGameTest`, `MapEditorScreenViewModelTests.SpreadPreviewTest`; suite 5211. The
rods and economy task is complete.

## Task: items (one shared item editor)

Items can sit in several places in the scenario data:
- a capital's or village's inventory (scenario `SInventr`, keyed by the fortification)
- a treasure bag (done, also `SInventr`)
- a ruin's reward (one item for now; could become several)
- an army leader:
  - 7 equipment slots: banner, tome, 2 battle items, 2 artifacts, boots (fields on the scenario stack row)
  - a carried inventory

Idea: build one item editor component and reuse it for leaders, capitals, villages, bags and ruins.
The editor already has an item picker (`MapEditorListPickerViewModel`) and an item list row
(`MapEditorStockRowViewModel`).

## Task: landmarks — done

What was built (branch `upgrade/map-editor-landmarks`, commit `2931c5c`, merged into `gallean-upgrade`):
- Engine: `CustomMapLandmark` (in `CustomMapObjects.cs`), `CustomMap.PlaceLandmark`/`RemoveLandmark`/`GetLandmarkAt`.
  Rules: inside the map; no overlap with capitals, villages, ruins, sites, other landmarks or mountains; no army,
  resource or bag under it; a forest under it is cleared. Land and water can still be painted under a landmark;
  forests and mountains can't. Nothing else (capital, village, ruin, site, army, resource, bag) can be put on one.
- Writer: `SLmark.json` (IDs `MM` + n, like the original maps) and `SMapEl.json` rows for the tiles of mountain-type
  landmarks (the loader only reads map elements for those). `FromState` reads landmarks back and clears the mountain
  marks the loader put on mountain-type landmark tiles, so a removed landmark doesn't leave invisible mountains.
  `ApplyTerrain` also refreshes landmarks, so they show at once.
- Client: tool "Landmark"; the palette (category and size boxes, pictures from the game's landmark sprites) sits over
  the left side of the map so it has the full height at 1366x768 too. `MapEditorLandmarkOption`, library list from
  `CustomMapStore.ListLandmarks`.
- Tests: `CustomMapTests.LandmarkRulesTest`, `LandmarkSaveAndLoadTest`, landmarks added to `VillagePlayTest` (AI plays
  12 turns around them), `MapEditorScreenViewModelTests.LandmarkTest`, `VisualTests.MapEditorLandmarksTest`.

Known limits / possible follow-ups:
- While the palette is open it covers the map's left edge, so edge scrolling to the left only works with WASD, the
  arrow keys or the middle button there.
- ~~No footprint preview under the cursor yet.~~ Done for every tool: see the placement preview task.

## Task: placement preview under the cursor (all tools) — done

What was built (branch `upgrade/map-editor-placement-preview`, commit `07c76c6`, merged into `gallean-upgrade` as
`f78edb6`): coloured tiles under the mouse for every tool and brush, the hover line saying what a click does, and an
outline on objects a click opens or removes. Engine `CustomMap.Preview*` methods (the `Place*` methods run the same
checks first; `PlaceCapital` now returns an error reason), client `MapEditorPlacementPreview` drawn by
`MapEditorVisual` after the world render. Tests: `CustomMapTests.PreviewAgreesWithPlaceTest` (every tile, every tool,
against `Place*` on a copy), `PreviewPaintAgreesWithPaintTest`, `PreviewTileReasonsTest`,
`MapEditorScreenViewModelTests.PlacementPreviewTest`, `VisualTests.MapEditorPlacementPreviewTest`.

Full description, what differs from the plan and known limits: `docs/map-editor-placement-preview.md` ("As built").

## Task: roads and looks

Done so far (commit `418e463`): roads in `CustomMap` (`SetRoad`: open or forest land, the forest is cleared; never on
water, mountains, structures or landmarks; land brushes keep a road, water and forest brushes replace it) and in the
writer (`SRoad.json`, one row per tile, INDEX = neighbour mask N1 E2 S4 W8 like the original maps; the loader only
reads the position and the renderer joins the 16 pieces itself). Test: `CustomMapTests.RoadTest`.

Road tool — done (branch `upgrade/map-editor-road-tool`, commit `219ecd5`):
- Engine (`CustomMapRoads.cs`): `GetRoadBlock` (the one rule for where a road can go; `SetRoad` uses it),
  `FindRoadPath` (A* over the 4 tile edges, because road pieces only join across edges; steps cost 10 on a road, 20 on
  open land, 30 through forest, plus up to 3 for straying from the straight line, so equal paths come out as an even
  staircase), `PreviewRoad`, `LayRoad`, `ToWorldMap(extraRoads)` (the map shown while a road is planned).
- Client (`MapEditorScreenViewModel.Road.cs`): tool "Road" (14th in the tool list), start tile, the planned road put
  into the shown map so the game renderer draws the real pieces, preview tiles as outlines only
  (`MapEditorPlacementPreview.OutlineOnly`) so the road stays visible, Esc in `MapEditorVisual`, Shift+click.
- Writer: SRoad `INDEX` in the original maps' numbering.
- Tests: `CustomMapTests.RoadPathTest`, `MapEditorScreenViewModelTests.RoadTest`, `VisualTests.MapEditorRoadsTest`.

Known limits:
- A road across the screen (left-right or up-down) is always a zigzag: pieces join only across tile edges, which are
  the screen diagonals.
- A lone road tile shows the crossroads piece (the pack's `road/none` is the same picture).
- No bridges: roads stop at water.

Still to do: the looks.

Ideas:
- Roads painted like a brush; the 16 road pieces join up automatically.
- Pick the mountain look (4 sizes with 11/10/9/8 looks) and the forest look, or keep random.

Technical pointers:
- scenario tables `SRoad` (roads), `SMounts` (mountains)
- sprites in the asset pack (see `~/work/gallean-tools/map_object_catalogue.py` for the inventory)
- the landmark palette (`MapEditorLandmarkOption` + the `palette` ListBox in `MapEditorScreenView.axaml`) can be
  reused for a mountain/forest look picker

## Task: maps from a description (MapFromPlan) — done

What was built (commit `9d96d14`): `tools/MapFromPlan`, a console tool that turns a JSON map plan into a custom map.
The plan describes a land in miles on a north-up map (regions, seas, rivers with fords, ranges with passes, hills,
forests, roads, capitals, villages, ruins, sites, landmarks, mines, neutral army templates by tier, treasure). Objects
go through `CustomMap.Preview*`/`Place*`, so a generated map follows the same rules as a hand-made one, opens in the
editor and plays as a custom quest. The tool prints what it couldn't place, travel costs and gate checks, and writes a
labelled overview PNG. Usage and plan format: `tools/MapFromPlan/README.md`.

First plan: `tools/MapFromPlan/plans/middle-earth.json` (320x320, 7 miles per tile; Empire = Gondor and Rohan, elves,
dwarves, Legions = Mordor with Harad and Rhun, Undead = Dol Guldur, Minas Morgul and Angmar). Checked: Mordor is sealed
except for the Black Gate, Cirith Ungol and the Morgul pass; the Misty Mountains only open at the High Pass, the
Redhorn Pass and the Gap of Rohan; the map loads in the published client and in the editor, and turn 1 to 2 runs.

Known limits:
- One player per race, so allies of one race share a player (Gondor and Rohan are both the Empire).
- Capitals keep the writer's "<Race> Capital" name (there is no name field on `CustomMapPlayer` yet).
- Only existing objects: hobbits are peasants, Ents are the elves' Ent Minor.

## Task: map rules — done

What was built (2026-11-20): "capture a city" orders (`3ed1fc98`, the game's SecureCity, for templates and the order
block; a play test has the neutral AI retake an Empire village), and two map rules in a new `SRules.json`
(`Db.ScenarioRules`; original scenarios have none): mage towers charge N % more for other races' spells while
diplomacy keeps the list price (`2d3af29d`, in `MageSiteCalculator`, so tower screen, purchase and AI agree), and
each kind of neutral is its own side (`280a48a7`, `c6ae6691`: the writer gives each neutral subrace in use its own
neutral player, like `tools/NeutralSplitter`). Both sit under the starting bank in the economy panel. MapFromPlan
learned the editor's later features and builds "The War of the Ring" (1024x1024) with them (`9f01afda`).

Measured on the 1024 map (Release engine, all AI, Ryzen 9): one round of all 13 sides takes 7 s on turn 1 and 18 s by
turn 34 (two big neutral kinds about 3 s each). Known limits: different neutral kinds are hostile, never just
neutral; plain neutrals (spiders, thugs, bears, ...) are one kind; ~~the editor has no water-only units~~ (done, see
"Task: water armies").

MapFromPlan follow-up (2026-11-20): plans can raise `islands` out of the sea, place sea creatures on open water and
boats on any water, and add `spawners` (bands in a zone of their own). "The War of the Ring" now has seven isles
(Himling, Tol Fuin, Meneltarma, Tol Morwen, Tolfalas, the Isle of Osse, Gull Rock), ~90 sea creature armies, sea and
corsair patrols, and an island quest chain (free four isles, Ulmo's kraken joins you). Round time on the 1024 map:
9 s on turn 1, 15 s by turn 14 (Release engine, all AI).

Mage tower restock (`docs/large-map-tower-restock.md`, phase 2, fee35973): towers gain one spell every N rounds on
maps bigger than 192x192, from the races ticked in the tower screen (none = all five), drawn by per-map level weights
(default 35/25/20/12/8) set in the economy panel's Shops block. Checked in the real client on the 320x320 Middle-earth
map (an Elves tower went from 5 to 8 spells, all elven, by turn 4).

## Task: water armies — done

What was built (2026-11-20; engine `29a50053`, editor `4ced9102`, writer fix `74d42120`, merge `4e0250f4`):
- Engine: `CustomMapUnit.IsWaterOnly`, `CustomMapStack.IsSeaArmy`/`IsLedBySeaCreature`, `CustomMap.IsOpenWater`. The
  army site check no longer refuses water; a sea creature's army gets the new `OpenWater` error away from open water.
  `PreviewStack(tile, owner, sea: true)` lists the land tiles that stop it. New tile reasons `Land` and `SeaArmy`
  (Land brush and buildings in a sea creature's 3x3). `ListUnits` offers the three water-only leaders; templates keep
  them (`waterOnly` in `EditorEvents.json`).
- Editor: the Army hover line adds "open water: armies sail in boats, sea creatures can live here" or "near the shore:
  ... sea creatures need open water"; the leader list shows "open water only" on sea creatures and greys them out with
  "Needs open water: water on all 8 sides" (a stationed army in a village or capital: "Sea creatures cannot stand in a
  city"); mercenary camps can't sell them.
- Tests: `CustomMapTests.SeaArmyRulesTest`, `OpenWaterAgreesWithGameTest` (every tile of a map with a lake, a coast at
  the map edge and a one-tile channel against `WorldMovementCalculator`; mutation-checked: counting off-map tiles as
  land fails it), `SeaArmySaveAndLoadTest` (reopen, loaded leader and level, the sea creature passes open water only,
  the boat sails one tile), sea armies in `PreviewAgreesWithPlaceTest` (35 fit, 2,269 blocked on the busy map),
  `MapEditorScreenViewModelTests.WaterArmyTest`, `VisualTests.MapEditorWaterArmiesTest`, `SharedUnitObjectTest`.
  Suite 5,243; all 16 map editor visual tests pass.
- Writer fix found on the way: the writer matched units to slots by object, so one `CustomMapUnit` object put into two
  slots (a script; the editor makes one per slot) was saved once. It now indexes by slot.
- Real client (AOT build, `mapgen` map with a Kraken and two Mermaids on the lake and an Empire Ranger on its shore):
  the editor hover lines and right-click info are right; in the game the Ranger sails in a boat next to the Kraken,
  and attacking it opens the ship-deck battle against the Kraken and both Mermaids.

Known limits:
- An army template led by a sea creature only appears when its location has open water within 3 tiles (the game looks
  for a free tile there, `TryCreateStack`); the editor doesn't warn yet.
- The Land brush's hover line counts the protected tiles ("leaves 1 tile alone") without saying a sea creature is the
  reason, like for other blockers.
- MapFromPlan doesn't place sea creatures yet (its armies still go on open land only).

## Task: events (Scratch-style blocks)

Planned in `docs/map-editor-events.md` (how events work in the game, use counts in the original maps, block palette,
script, settings, map picking, recipes, writer/reader, tests, 7 phases, decisions on all open questions). Phases: engine model and
save/load of a starter set (~1.5 days), block event screen and events list (~2.5 days), map picking and safe deletes
(~1 day), recipes (~1 day), army templates and army effects (~2 days), remaining kinds and variables (~2 days),
chain screen (~1.5 days).

Phase 1 — done (commit `e844625a`, merged as `defbc255`): events in the engine. Block model with "or" groups and
translations, 7 starter conditions and 7 effects, saved as the game's event tables (one game event per "or" group,
copies switch each other off for "only once", win last, races to player IDs at save time), translations in
`<maps>/Languages/<code>/`, the editor's own copy `EditorEvents.json` for reopening (broken events kept, left out of
the game tables). Tests: `CustomMapEventTests` (4, through the game's loader and engine); suite 5219. Real client:
the turn-1 message pops up with its portrait.

Phase 2 — done (commit `e315bcf3`, merged as `029b070d`): the events list (V) and the Scratch-style block editor.
Colour-grouped palette, "When, for [races]" hat with "or" sets, "Then" stack, settings in plain words; click or drag
blocks in, drag to reorder or onto the palette to remove; red blocks and a reason line (taken early from phase 3);
message preview in the game's own popup, per translation. Tests: `EventScreenTest`, `VisualTests.MapEditorEventsTest`;
suite 5220. Real client: a mouse drag from the palette into the script and the saved scenario rows checked.

Phase 3 — done (commits `a77f8cff`, `e9f93748`, merged as `cd9498b4`): "On map" picking for zones, cities, ruins and
armies (targets glow gold, Esc cancels), "Used by events: ..." in the hover line, a single warning before deleting a
zone, village, ruin, army or switched event that events use, and the save names the events left out (also those that
switch a left-out event). Tests: `EventsUsingTest`, `EventSafetyTest`, visual steps 7-8; suite 5222.

Phase 4 — done (merged as `ed8a952f`): recipes in the events list (capture a city, reach a zone, survive N turns, hold
out against attackers, lose if a city falls, warning when entering a zone, message when looting a ruin), built from
ordinary blocks; every race a recipe can end the game for gets a "conquers all capitals" event so conquest still
ends the game. Tests: `ConquestWinTest`, `HoldOutGivesTheAiAGoalTest`, `EventRecipesTest`; suite 5225. Real client:
a "Survive 2 turns" recipe ended in the Victory screen on turn 2.

Phase 5 — done (merged as `6fdf1a8c`): army templates (screen from the events list, units on the army screen, owner,
order) and the army blocks (create, attack, move, move next to, remove, change sides, five order blocks), plus the
ambush recipe. Tests: `TemplateSaveAndLoadTest`, `AmbushPlayTest`, `AmbushBattleTest`, `EventArmiesTest`; suite
5229. Real client: moving into the pass showed the ambush message and opened the battle.
Follow-up with the upstream v0.17.1 merge: a template's leader gets a hero name ("Hero name" button in the row, the
game's own hero name prompt, max 20 letters; empty = random name as before). Saved in the events file and written as
the template's NAME_TXT, which the game reads since upstream e8c3f48d. Test: `TemplateLeaderNameTest` (saved,
written, the created army's leader carries it).

Phase 6 — done (merged as `1fe6e210`): every condition and effect kind of the game (items, spells, diplomacy,
alliances, land share, sites, certain armies in zones and cities, items brought to zones, terrain, mountains,
landmarks, variables) and the variables screen. Tests: `RemainingKindsSaveAndLoadTest`, `VariablePlayTest`,
`EventKindsTest` (all 47 block kinds round-trip); suite 5232. Real client: a counter variable showed its message on
turn 2.

Phase 7 — done (merged as `2f85594c`): the chain screen ("Chains" in the events list): events as boxes, green
switch-on and red switch-off arrows, events that can never fire in orange, a click opens the event. Tests:
`EventChainsTest`, `EventChainScreenTest`; suite 5234. Real client: a forgotten event showed orange and turned normal
after switching it on from its box. **The events task is complete.**

## Task (later): victory settings

Folded into the events task as recipes ("Capture a city to win", "Hold a zone to win", "Survive N turns").

Ready-made events instead of a full event editor, for example:
- destroy all enemy capitals
- capture a certain city
- survive a number of turns

Side effect: the AI would then get map goals (from turn 60/50/40/30, easy to very hard), without any AI code change.

## Task: locations

Planned in `docs/map-editor-locations.md` (decisions, tool, overlay, list, tests, 3 phases). Phase 1 done
(`8a6ffe2d`): locations in the engine (place/move/resize/rename/remove with snap-to-fit, overlap picking), saved as
`SLoc` rows with Tscen names and read back; the tiles agree with the game's `ScenarioLocationCalculator`. Phase 2 done
(`8b9ccde8`): tool "Locations" (click places and names it in the list, click selects, Ctrl+click places inside a
zone, Shift+click removes, + / - size), overlay with names, list on the left (L) sorted by name with search. Phase
3 done (`b31aa076`): drag a zone anywhere inside it (snaps onto the map, Esc puts it back) and X/Y boxes. The
locations task is complete; the zones are ready for army orders (armies task) and events.

## Task (later): full events and locations — done

Superseded by "Task: events" above (locations: "Task: locations"). The overview of the game's 17 condition and 24
effect kinds now lives in `docs/map-editor-events.md` ("How events work in the game").

---

## Upstream v0.21.0 merge — editor notes
- Game data is now one packed `Common.galleandata`; editor maps (plain folders) load through the folder backend of `DbArchive` (9ec8391d). Editor maps appear only in the base game's library, not in a mod's.
- Army slots: upstream decodes POS as 0 FrontTop, 1 BackTop, 2 FrontCenter, 3 BackCenter, 4 FrontBottom, 5 BackBottom (1b0bc412). The writer uses that order; maps saved before the merge have no `GRID_ORDER` marker in SRules and are flipped top/bottom once on load, in the editor, the game and the .sg export (7783e382). Generated maps (War of the Ring) are old-format maps in the S600-S899 range and load right through the same migration; regenerating them is optional (it only writes the marker so the per-load conversion is skipped).
- Map grid: Ctrl+G toggles the saved Map grid setting in the game and the editor (bd7093f5); the grid is drawn in 32x32 chunks, on-screen only (a2873f6a).
- 512 map / NeutralSplitter write into a `CommonOverlay` data folder next to `Common.galleandata` (or `GALLEAN_DATA_OVERLAY`) (4cc007c4).
- Not yet in the editor: upstream's market sites and event condition types 19-23 (the .sg export writes them; the editor doesn't offer them).

## Open questions

1. Player settings: which of the ideas above, and is one Players screen right?
2. Items: should the leader's 7 slots work like the in-game equipment screen, or just be a list?
3. ~~Landmarks: should they block armies like in the game, or be decoration only?~~ Decided: they block, like in the
   game (see "Decisions so far"). Say if you want decoration-only after all; that needs a game rule change.
4. ~~Which comes next: player settings, items, or the mountain/forest looks?~~ Rods and the economy panel are done.
   Still open: the rest of player settings (human/computer, lord, buildings, spells, diplomacy), items, or the
   mountain/forest looks.
5. Landmarks: is the palette over the left of the map fine, or should it go into the right panel (it only fits there
   with scrolling at 1366x768)? ~~Is a footprint preview under the cursor worth adding?~~ Done, for every tool.
6. Placement preview: should the "Placement preview (P)" checkbox move out of the scrolling panel (next to Undo/Save),
   so it is always visible at 1366x768?
7. Capital names: add a name to `CustomMapPlayer` (a field on the capital screen and in the writer), so generated and
   hand-made maps can have "Minas Tirith" instead of "Empire Capital"?
8. ~~Roads: is the road brush the next editor task?~~ Done as a path tool (click, move, click).
9. Roads: should a road also be allowed to run onto a village's or capital's entrance tile, so it visibly reaches the
   gate? Today structures block roads, as before.
10. ~~Starting bank: only gold and own mana, or all five manas?~~ All five, other manas 0 by default.
11. ~~"After N turns" spread estimate and a hotkey?~~ Yes to both (turn bar, E).
12. Events and player settings overlap: the "Set relations" block barely acts in the game (only ends alliances), so
    starting diplomacy belongs to player settings. Take player settings next?
13. Events follow-ups: reveal to several chosen races, zoom/search on the chain screen, warnings when a template's
    order target is deleted. Worth a small follow-up task, or later?
14. Water armies follow-ups: let MapFromPlan scatter sea creatures on open water (and add them to "The War of the
    Ring": krakens off the coasts, Corsair boats), and warn when a sea creature's template has no open water within 3
    tiles of its zone?
