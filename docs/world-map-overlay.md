# Full-screen world map

Status: phase 1 built on branch `upgrade/world-map` (518525f5, not merged into gallean-upgrade yet). Phase 2 next.

## Decisions
- User wish: a full-screen map in the game's world view, opened with a key ("M or something"), showing the whole map at once, because the small minimap isn't enough to find your way on big maps.
- A (key): option C. **M opens and closes the map**; "continue path" moves off M. The user suggested C for it, but C is the capital (`OpenCapitalCommand`), so it moves to **G** ("go", answer to A2). The chevrons button on the army card keeps working; its tooltip/hotkey label changes to G.
- B (fog): explored land only, exactly like the minimap (same hidden-tile list; unexplored tiles black, hidden armies not shown). No reveal-all setting.
- C (zoom): zoom (wheel) and pan (right-drag) are in phase 1, so the first version is useful on 1024 maps.
- D (when): openable any time, also during other players' turns; armies moving then update live on the map (within your explored land). Adds ~0.5 day to phase 1.
- E (extra layers): option C plus the user's additions. (1) A switchable land ownership layer tinting each player's land in their colour. (2) A list of your armies down the side of the map; clicking a row jumps the map (and the camera) to that army. Each row shows: leadership used / leader's leadership (e.g. 4/5), units alive / units in the army (e.g. 3/4; dead units stay in the army until resurrected, `WorldUnit.IsAlive`), and the total value of every item the army carries (sum of `Db.Item.Value`, a `WorldResourceSet`, shown with the game's resource icons). The row is styled like the game's army cards/stack bar.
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
2. Hover labels, legend, land ownership layer, army list with the leadership / alive / item value columns (~2.5 days).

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
- Hover labels, legend, ownership layer and the army list are phase 2.
- The first opening on a 1024 map shows the blurred minimap image for a moment while the big image builds (CPU raster); the detail picture appears 150 ms after zoom/pan stop, so a fast pan shows the softer image first.
- The big image is rebuilt on every fog change while open (blur + hidden tiles at up to 4096x2048); not measured on the user's desktop.
- Specs of earlier phases (e.g. `auto-explore.md`) still say "Continue (M)" in their history; the code and the card caption use G.
