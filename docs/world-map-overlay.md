# Full-screen world map

Status: spec, nothing built. All questions answered; ready for phase 1.

## Decisions
- User wish: a full-screen map in the game's world view, opened with a key ("M or something"), showing the whole map at once, because the small minimap isn't enough to find your way on big maps.
- A (key): option C. **M opens and closes the map**; "continue path" moves off M. The user suggested C for it, but C is the capital (`OpenCapitalCommand`), so it moves to **G** ("go", answer to A2). The chevrons button on the army card keeps working; its tooltip/hotkey label changes to G.
- B (fog): explored land only, exactly like the minimap (same hidden-tile list; unexplored tiles black, hidden armies not shown). No reveal-all setting.
- C (zoom): zoom (wheel) and pan (right-drag) are in phase 1, so the first version is useful on 1024 maps.
- D (when): openable any time, also during other players' turns; armies moving then update live on the map (within your explored land). Adds ~0.5 day to phase 1.
- E (extra layers): option C plus the user's additions. (1) A switchable land ownership layer tinting each player's land in their colour. (2) A list of your armies down the side of the map; clicking a row jumps the map (and the camera) to that army. Each row shows: leadership used / leader's leadership (e.g. 4/5), units alive / units in the army (e.g. 3/4; dead units stay in the army until resurrected, `WorldUnit.IsAlive`), and the total value of every item the army carries (sum of `Db.Item.Value`, a `WorldResourceSet`, shown with the game's resource icons). The row is styled like the game's army cards/stack bar.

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
1. Overlay with the whole map, markers, camera rectangle, click to jump, M/Esc to close, wheel zoom and right-drag pan, continue path moved to G, openable during other turns with live updates (~2.5 days).
2. Hover labels, legend, land ownership layer, army list with the leadership / alive / item value columns (~2.5 days).

## Open questions
- ~~A. Which key?~~ Answered: M (see Decisions). Options were: (a) Shift+M, M stays "continue path" (recommended: easy to remember, nothing moves); (b) a free letter (G, F, ...); (c) M opens the map and "continue path" moves to another key.
- ~~A2. New key for "continue path"~~ Answered: G. Options were: G ("go", recommended), Shift+M, or move the capital off C.
- ~~B. Show only explored land or everything?~~ Answered: explored only.
- ~~C. Zoom and pan in phase 1 or 2?~~ Answered: phase 1.
- ~~D. Openable during other turns?~~ Answered: any time, live.
- ~~E. Extra layers?~~ Answered: ownership layer + army list with stats.
