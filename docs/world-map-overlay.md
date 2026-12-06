# Full-screen world map

Status: phases 1 and 2 built on branch `upgrade/world-map` (518525f5, d9267d0c; not merged into gallean-upgrade yet). All phases done.

## Decisions
- User wish: a full-screen map in the game's world view, opened with a key ("M or something"), showing the whole map at once, because the small minimap isn't enough to find your way on big maps.
- A (key): option C. **M opens and closes the map**; "continue path" moves off M. The user suggested C for it, but C is the capital (`OpenCapitalCommand`), so it moves to **G** ("go", answer to A2). The chevrons button on the army card keeps working; its tooltip/hotkey label changes to G.
- B (fog): explored land only, exactly like the minimap (same hidden-tile list; unexplored tiles black, hidden armies not shown). No reveal-all setting.
- C (zoom): zoom (wheel) and pan (right-drag) are in phase 1, so the first version is useful on 1024 maps.
- D (when): openable any time, also during other players' turns; armies moving then update live on the map (within your explored land). Adds ~0.5 day to phase 1.
- E (extra layers): option C plus the user's additions. (1) A switchable land ownership layer tinting each player's land in their colour. (2) A list of your armies down the side of the map; clicking a row jumps the map (and the camera) to that army. Each row shows: leadership used / leader's leadership (e.g. 4/5), units alive / units in the army (e.g. 3/4; dead units stay in the army until resurrected, `WorldUnit.IsAlive`), and the total value of every item the army carries (sum of `Db.Item.Value`, a `WorldResourceSet`, shown with the game's resource icons). The row is styled like the game's army cards/stack bar.
- G (user fix before phase 2): the overlay opens zoomed and centred on the explored land's bounding box plus a small margin, not the whole map (on a 1024 map the explored land is otherwise a tiny patch early on). Everything explored, or no fog, opens on the whole map; zooming out still reaches the whole map.
- H (decided while building phase 2): the ownership layer toggles with **O** and a "Land owners" pill (check mark when on) at the top left of the map. O is only bound inside the overlay (all other world keys are dead there); outside it stays "next army with an order". The layer's state stays for the rest of the session.
- L (2026-12-06, `docs/armies-overview.md`): the army list column **moved to the Armies screen** (K): the overlay no longer has it and the map takes the full width. Decisions I and J below describe the removed column; its numbers (`WorldGetArmyListCommand`) now feed the Armies screen.
- I (decided while building phase 2; column removed by L): clicking an army row keeps the overlay open: the map centres on the army (zooming in to at least 3x when it was further out, since a zoom-1 map can't move), a ring marks it, the row is highlighted and the camera moves there like after a map click. So several armies can be checked in a row; M, Esc or a map click closes. Rows are in the army bar's order.
- J (decided while building phase 2): "items the army carries" = the bag plus the leader's equipped items (equipping moves an item out of the bag, `WorldEquipItemCommand`).
- K (decided while building phase 2): no engine query was needed for the ownership layer: `WorldPlan.GetLandOwner` is public, so the client asks it once per terrain type and applies the answer to every explored tile. Leadership is engine-internal (`StackCalculator`), so the army numbers come from a new read-only `WorldGetArmyListCommand` through `DryRunCommand`.
- F (decided while building phase 1): zoomed in past the big image's resolution (on a 1024 map it holds ~2 px per half tile), the visible part is drawn again at screen resolution once the zoom and pan rest for 150 ms, so a 1024 map stays sharp at full zoom. While the map is open the other world keys (Tab, E, 1-5, G...) and edge/keyboard scrolling do nothing; a click beside the map frame closes it without moving the camera.

## The problem today
- The only overview is the round minimap at the bottom right (`Screens/World/Minimap/MinimapVisual.cs`, drawn by `MinimapRenderer`; the map area is 164x164 px, `WorldChrome.axaml`).
- Its picture is baked at that size (`WorldRenderContentProvider.BuildMinimapImage` makes an image as big as the minimap box). On a 1024x1024 map one pixel covers about 6 tiles across: you see the colours of land, not roads, rivers or where a pass is.
- It does already know everything a bigger map needs: terrain image with fog (hidden tiles drawn black), markers for capitals, cities, ruins, sites, resources and armies (`MinimapState.MarkerType`), the camera rectangle, and click/drag to move the camera.

## What the player would see
- Press the key: the world view dims and a large map fills the screen (inside the game's plate frame, same style as the minimap border), with the same markers in player colours and the current camera view as a rectangle.
- Click a spot: the overlay closes and the camera jumps there (like clicking the minimap). Esc or the same key closes it without moving.
- Mouse wheel zooms the overlay map and right-drag pans it (needed on big maps: even full screen, a 1024 map gives about 0.7 px per tile).
- Hovering shows a one-line label (city name and owner, ruin, army owner) under the cursor.
- A small legend for the marker shapes.

## Key
`M` is taken: it is "continue path" (`ContinuePathCommand`, `WorldVisual.GetHotkeyCommands`). Free letters in the world view code: F, G, H, K, Q, V, Y, Z (none reserved by another spec's Decisions). See question A.

## Technical approach
- Client only, no engine or save change.
- Reuse `MinimapLayout`/`MinimapRenderer` with a bigger box: render the terrain+objects image at the overlay's size (cached per fog version, built only while the overlay is open), markers drawn on top as vectors so they stay sharp when zoomed.
- An overlay `Panel` in `WorldScreenView.axaml` over the HUD, a `ShowWorldMap` toggle on `WorldScreenViewModel`, a hotkey in `WorldVisual.GetHotkeyCommands`, closed by Esc.
- Fog: by default the same hidden-tile list the minimap uses, so it shows only what you have explored (question B).

## Testing
- Unit tests for the overlay layout (cell <-> screen with zoom and pan, click picks the right tile).
- Visual tests: S107 overlay open, and a 1024 `mapgen` map zoomed out and zoomed in; review the shots.
- AOT client check on the 1024 map: open, zoom, click a far city, camera lands there; frame time with the overlay open.

## Phases
1. ~~Overlay with the whole map, markers, camera rectangle, click to jump, M/Esc to close, wheel zoom and right-drag pan, continue path moved to G, openable during other turns with live updates (~2.5 days).~~ Done, see "Phase 1 — done".
2. ~~Hover labels, legend, land ownership layer, army list with the leadership / alive / item value columns (~2.5 days).~~ Done, see "Phase 2 — done".

## Open questions
- ~~A. Which key?~~ Answered: M (see Decisions). Options were: (a) Shift+M, M stays "continue path" (recommended: easy to remember, nothing moves); (b) a free letter (G, F, ...); (c) M opens the map and "continue path" moves to another key.
- ~~A2. New key for "continue path"~~ Answered: G. Options were: G ("go", recommended), Shift+M, or move the capital off C.
- ~~B. Show only explored land or everything?~~ Answered: explored only.
- ~~C. Zoom and pan in phase 1 or 2?~~ Answered: phase 1.
- ~~D. Openable during other turns?~~ Answered: any time, live.
- ~~E. Extra layers?~~ Answered: ownership layer + army list with stats.

## Phase 1 — done
Commit 518525f5 on `upgrade/world-map` (pushed to `fork`, not merged into gallean-upgrade).

What was built (client only, no engine or save change):
- `WorldScreenViewModel.WorldMap.cs`: `IsWorldMapOpen`, `ToggleWorldMapCommand` (no busy gate, so it works during other players' turns, animations and walks), `JumpFromWorldMap` (close + `FocusCamera`), Esc closes the map first in `TryClose` (before stopping a move, deselecting or the game menu).
- `WorldVisual.GetHotkeyCommands` is now an internal static (testable): M = world map, G = continue path; while the map is open only M works and the 1-5 / stack-action keys, edge scrolling and W/A/S/D panning are off. The chevrons button's caption shows G.
- Overlay in `WorldScreenView.axaml` over the HUD: modal backdrop, `PlateChrome` socket frame (square, 14 px, like the minimap border), title "World map" + M keycap, hint line "Wheel zooms, right-drag moves the map, a click takes the camera there" (3 new strings in all 7 catalogs; ru translated). A click beside the frame closes it.
- `WorldMap/WorldMapLayout.cs`: zoom 1 = the whole diamond in the largest 2:1 box (the minimap's fit), zoom up to max(4, 14 px half tile), wheel zoom keeps the spot under the pointer, right-drag pan, centre clamped to the map, zoom 1 always recentred. It produces a `MinimapLayout`, so `MinimapRenderer` draws markers and the camera rectangle unchanged (markers 1.5x, culled to the view).
- Image: the minimap pipeline made layout-parametric (`BuildMinimapTerrainImage`/`BuildMinimapImage`/`MinimapObjects` take a layout); `WorldRenderContentProvider.WorldMap.cs` builds the overlay's own image (12 px per half tile, capped at 4096 px wide; same fog/hidden tiles, same incremental object updates on fog changes) only while the overlay is open and drops it on close, plus the screen-resolution detail picture of the zoomed view (only visible ground chunks/atlas sprites/objects drawn). Built on the thread pool through `WorldScreenSnapshotWorker.BuildWorldMap*ImageAsync`, serialised with snapshot builds by a gate so asset leases can't move mid-build; until the big image is ready the minimap image is shown. Markers and the camera rectangle redraw on every snapshot, so armies moving during other turns show live.

Tests:
- `WorldMapOverlayTests` (12): fit shows the whole map (48, 1024, 30x70), cell <-> screen round trip at 4 zooms/pans incl. a third of a tile off centre, outside the map picks nothing, zoom keeps the spot under the pointer, zoom clamps and recentres, pan follows the pointer and stays on the map, viewport resize keeps the centre, M/G/Esc hotkeys (M toggles, other keys dead while open, Esc closes only the map), G walks a stored path and M opens while the army walks, click on the map closes and focuses the camera.
- Visual (real pack): `WorldMapTest` (S107: M through the real key path, zoomed 3x with detail, a click 6/-4 tiles from the hero closes it and the camera lands on that tile, Esc closes without the game menu), `WorldMapLargeTest` (1024 map with an explored disc: whole map, 8x, full zoom 22x = 14 px half tiles; closing drops the image). Shots reviewed.
- Full non-visual suite: 6076 passed, 0 failed (13 assemblies) = base 518525f5~1 6064 + 12.

Real-client check (AOT publish in the Debian 12 image, Xvfb 1366x768, War of the Ring 1024 map from the editor's Save and play): M opened the overlay with the explored land and markers; 8 wheel clicks zoomed in sharp; a click on a far west village closed it and the camera landed on that village; the chevrons caption reads "Continue G"; a Pegasus Knight walk stopped with Esc (15/23 MP) continued with G (7/23, arrived); after E, M opened the map during the computer turn and the camera rectangle and markers changed live; Esc closed it without the game menu; no errors in the client log.

Known limits:
- Hover labels, legend, ownership layer and the army list are phase 2 (done).
- The first opening on a 1024 map shows the blurred minimap image for a moment while the big image builds (CPU raster); the detail picture appears 150 ms after zoom/pan stop, so a fast pan shows the softer image first.
- The big image is rebuilt on every fog change while open (blur + hidden tiles at up to 4096x2048); not measured on the user's desktop.
- Specs of earlier phases (e.g. `auto-explore.md`) still say "Continue (M)" in their history; the code and the card caption use G.

## Phase 2 — done
Commit d9267d0c on `upgrade/world-map` (pushed to `fork`, not merged into gallean-upgrade).

What was built:
- Fit to the explored land (decision G): `WorldMapLayout.CreateFitted` scans the explored bitmap once on opening (bounds along the two map diagonals, tile extent + 6 % / at least 3 tiles margin), zoom capped at the maximum; the whole map when everything (or nothing) is explored or the fog is off. The visual waits for its real size before fitting (right after opening the overlay isn't laid out yet).
- Hover labels (`WorldMap/WorldMapHover.cs`, `WorldMapHoverPanel.cs`): hit-testing uses only the minimap's markers, which hold just explored objects and visible armies, so nothing the fog hides can be named. Nearest marker within its drawn size (+4 px, or its tile when zoomed in); a city beats an army inside it. Labels: "Name – capital, Race", "Name – Race" (city), "Name – ruin" / "plundered ruin", "Name – Merchant/Mage tower/..." (site), "Gold mine – Race" (resource, owner when the land is owned), "Leader – your army", "Army – Race". One line, under the pointer, kept inside the map (above the pointer near the bottom).
- Legend: the six marker shapes drawn by the map's own marker code (`MinimapRenderer.DrawLegendMarker`, `WorldMapLegendMarker`), owned markers in the player's colour, plus "Colour = owner", top left under the toggle.
- Ownership layer (decisions H, K): `WorldMapOwnership` (one byte per tile, explored tiles only) -> a 1-pixel-per-tile image in the owner's race colour (alpha 150) drawn through the map's diamond transform with nearest sampling, above the terrain, under the markers. Rebuilt only when the terrain or the explored tiles change. 1024 map: data 10 ms, data + image 20 ms (visual test, CPU raster).
- Army list (decisions I, J): a 300 px column right of the map in its own plate frame, "Your armies N", one row per army styled after the army bar's card (the card portrait, leader name, level), leadership used / leader's leadership, units alive / units (dead count in the warning colour), and the carried item value with the game's resource icons (`ResourceSetView`). Scrolls with many armies; clicks on its empty space don't close the overlay. Engine: `WorldGetArmyListCommand(PlayerId)` (public, read-only).
- 14 new UI strings in all 7 catalogs (ru translated; short keys checked against existing ones; the legend reuses "Capital", "City", "Army", "Ruin").

Tests:
- `WorldMapOverlayTests` +11 (23 now): fit to a 40-tile disc on 1024 (every explored corner on screen, fills > 75 %, centred, zooming out reaches the whole map), whole map for all / none / no fog / four corners explored, hover hit-testing (exact, a few px off, nearer wins, city over army, empty land, zoomed-out capital edge), label placement, label texts (own army, enemy army, gone army -> none), ownership tint data (agrees with `GetLandOwner` on every tile, unexplored and unowned tiles empty, image colours), army rows (numbers, a click keeps the map open and focuses camera + map, O only inside the overlay), `CenterOn`.
- `WorldGetArmyListCommandTests` (1): leader 5 + living soldier + dead soldier + large unit = 5/5 and 3/4 alive; two potions + a valuable in the bag and an equipped jewel = 480 gold, 50 rune, 20 life mana; a lone leader 1/5, 1/1, nothing; another player's army not listed.
- Visual (real pack), each reviewed: `WorldMapTest` (opens fitted, zoom 2.45 on S107; hover label; O through the key path), `WorldMapLargeTest` (1024 opens fitted at zoom 2.36, zoomed out to the whole map, ownership at 8x), new `WorldMapArmiesTest` and `WorldMapRussianTest` (S107 with 15 armies: a real click on the third row centres the map on it, hover label, the list scrolls and its last row is whole at the end; no ellipsis in English or Russian at 1366x768).
- Full non-visual suite: 6088 passed, 0 failed (13 assemblies) = 6076 + 12.

Real-client check (AOT publish in the Debian 12 image, Xvfb 1366x768, War of the Ring 1024 map via the editor's Save and play): M opened the overlay fitted to the explored land (not the whole 1024 map); the army list showed both Pegasus Knights (3/4, 3/3, 0 gold); hovering a city showed "Dunharrow – Empire"; O tinted the explored land in the Empire's colour; clicking the second row kept the overlay open, centred the map on that army with the ring and highlighted the row; no errors in the client log.
- Fixed after the client run, checked by tests only: the "Land owners" pill looked the same on and off; it now shows a check mark when on (`world-map-armies-1-list` shot).

Known limits:
- ~~The ring and row highlight mark the picked army until the overlay is closed and opened again.~~ The army column, its ring and row highlight were removed with the Armies screen (decision L).
- Owner names in labels are race names, like the game's tile info ("Owner: Empire"); hotseat players of the same race would look the same.
- The ownership layer only knows the engine's terrain rule: on maps where one race's land covers everything explored (War of the Ring early on), the whole view is one colour.

## Merged
- Merged into gallean-upgrade as 9a12b51f after merging gallean-upgrade (e974aace) into the topic (ed5f178: the 7 translation catalogs conflicted, both sides' strings kept). Full non-visual suite on the merged tree: 6155 passed in 13 assemblies = base e974aace 6131 + 24 world map tests.

## Follow-up — W/A/S/D and arrows move the map
- User wish after playing: move the open map with W/A/S/D and the arrow keys, like the world view. Built: `WorldVisual.UpdateCamera` passes the held direction to `WorldScreenViewModel.WorldMapKeyPan` while the map is open (the camera behind still stays put, edge scrolling stays off); `WorldMapVisual` moves the map with `WorldMapLayout.PanByKeys` at 900 screen px/s (step capped at 0.1 s per frame). At zoom 1 (whole map shown) there is nothing to move. The hint line now names W/A/S/D (all 7 catalogs, RU translated).
- Tests: `WorldMapOverlayTests.KeysPanTest` (direction, speed, diagonals, no key/no time); `VisualTests.WorldMapTest` holds D on the open map through the real key path and checks the map moved right, stops on release, and the camera didn't move. Full non-visual suite 6157 = 6156 + 1.
- Real client (AOT, Debian 12 image, 5th Column): M, wheel zoom, holding D for 0.8 s moved the view right, holding Down moved it down, overlay stayed open.

## Follow-up — army column moved to the Armies screen
- User wish (`docs/armies-overview.md`): remove the list of your armies from the overlay and make a Finances-style Armies screen (K) instead. Built on `upgrade/armies-overview`: the overlay's 300 px army column (view, `WorldMapArmyRowViewModel`, the row focus with its zoom-in, `WorldMapLayout.CenterOn` and the ring around the picked army) is gone; the map fills the frame. The hint line never mentioned the column, so it is unchanged. The legend, hover labels, ownership layer (O) and W/A/S/D stay.
- Tests: `WorldMapOverlayTests.ArmyRowsTest` and `CenterOnZoomsInSoTheArmyIsInTheMiddleTest` removed; its O-key part kept as `OwnershipKeyOnlyInsideTheOverlayTest`. Visual `WorldMapArmiesTest` / `WorldMapRussianTest` (S107 with 15 armies) now check that no army column exists and the map is nearly the overlay's width.
