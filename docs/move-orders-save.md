# Planned moves kept across save and load (sidecar file)

Status: phase 1 merged (see "Phase 1 — done").

## Decisions (Egene)

- Move orders (stored far destinations, `docs/move-orders.md`), auto explore (L, `docs/auto-explore.md`) and auto rod (R, `docs/auto-rod.md`) survive save and load.
- The normal save format is NOT touched: the planned moves go into a separate sidecar file next to each save, in the same folder.
- Stored per army: stack ID, final destination tile (move orders), auto rod flag, auto explore flag. Explore has no fixed target: only the flag is stored and the army re-picks its target after loading. Paths are recalculated from the destination on load.
- The sidecar is stamped with the save's turn number and a hash of the save file. A sidecar that doesn't match its save (the save was overwritten by a build without sidecar support) is ignored.
- Invalid orders are dropped silently: army gone, army not owned by a human player, destination unreachable.
- The sidecar follows its save: deleted with it, pruned with it (autosaves included), overwritten with it. A missing sidecar means the old behaviour (nothing restored).
- Only human players' orders matter. The client keeps one set of orders for all armies (keyed by stack ID), so in hot-seat every human player's orders are stored and restored.

Decisions taken while building (reverse on request):
- File name `save-N.moves.json` (plain JSON, not gzipped: a few hundred bytes). The hash is SHA-256 of the written `save-N.json.gz` bytes.
- A save without any planned moves writes no sidecar and deletes an old one with the same number.
- Pruning removes every sidecar whose save is gone after the prune: the pruned saves' sidecars and orphans (save removed by an older build) in one pass, no separate per-save delete.
- An explorer's current leg target is not stored (it would be stale); a move-ordered army that is also exploring stores only the flags.
- Destinations are only path-checked for the player whose turn it is when the save is loaded (the engine's path query only works for the current player). Other hot-seat players' orders are checked for a tile on the map and then by their own walk, like any order that becomes blocked during play.
- The saved turn number compared on load is the save's metadata turn number.
- The army's `AvoidBattles` path option is stored with the destination so the recalculated path is the same kind.
- The game has no copy/rename of saves (only overwrite, delete, prune), so "copy/rename with its save" has nothing to hook into today; a future copy/rename in `GameSaveStore` must move the sidecar too.

## What the game does today (before this branch)

- `src/Gallean.Configuration/GameSaveStore.cs`: saves are `save-N.json.gz` in the save folder (gzipped `GameSave` = metadata + `WorldState`). `SaveAsync` writes atomically then prunes (`Turn` autosaves keep `AutoSaveLimit`, `Exit`/`Quick` keep 1 per group). `DeleteAsync`, `TryLoadAsync`, `EnumerateAsync`.
- `src/Gallean.Client/Game/GameViewModel.cs`: `SaveGameAsync` (manual, from `SaveGameScreenViewModel`), `TryAutoSaveAsync` (turn autosave from `WorldScreenViewModel.OnActionAutoSave` at turn start, exit save, quick save), `TryDeleteSaveAsync`, `LoadSaveAsync` (load -> `StartGame` -> `WorldResumeGameCommand` -> `PlayAsync`).
- Planned moves live only in `WorldScreenViewModel`: `stackDestinations` + `confirmedOrders` (`.MoveOrders.cs`), `exploringStacks` (`.AutoExplore.cs`), `roddingStacks` (`.AutoRod.cs`). A new view model starts empty, so loading forgets them.

## Approach

- Configuration: `GameSaveMoveOrders` (format version, turn number, save hash, list of `GameSaveMoveOrder`: stack ID, optional destination X/Y + AvoidBattles, AutoExplore, AutoRod) with its own source-generated JSON context. `GameSaveStore.SaveAsync` gains an optional `moveOrders` argument: after the save is committed it hashes the save file and writes the sidecar atomically (or deletes the old one). `TryLoadMoveOrdersAsync(id, turnNumber)` returns null when the sidecar is missing, unreadable, of another version, or its turn/hash don't match the save on disk. `DeleteAsync` and pruning remove sidecars.
- Client: `WorldScreenViewModel.MoveOrdersSave.cs`: `GetSavedMoveOrders()` collects the human-owned move orders, explorers and rod planters; `RestoreMoveOrders(orders)` validates each (army exists, owner is a human player, destination path found by a `WorldGetPathCommand` dry run) and fills the same sets the player's own clicks would. `GameViewModel` keeps the active world screen and passes its orders to every save, and restores them in `LoadSaveAsync` right after `WorldResumeGameCommand`.
- The save JSON is unchanged (round-trip tests still compare the same `GameSave`).

## Testing

- `GameSaveStoreMoveOrdersTests` (Configuration, 13): round-trip, the save file is byte-identical with and without moves, no sidecar without moves, overwrite without moves removes the old sidecar, save replaced by another build (hash) and turn mismatch ignored, unreadable sidecars (empty, not JSON, other format version) ignored, missing save, delete, prune (autosave limit + orphan), sidecars not listed as saves.
- `WorldMoveOrdersSaveTests` (client, 9): a move order is collected; restored on a fresh world screen it shows on the card (turns label) and End turn walks it on; explorer and auto rod flags restored; missing army, computer-owned army, never-seen tile and the army's own tile dropped without a message; AvoidBattles kept; hot-seat (other human's order kept, off-map dropped); saving from the game writes the sidecar; Load game on the tutorial restores the order and ignores a computer army in the sidecar; a save without sidecar loads with no orders.
- Mutation check: 13 mutants (drop the restore call, drop the orders on save, hash check, turn check, delete, orphan prune, empty-save delete, human check, path check, map check, rod flag, AvoidBattles), all caught.
- Full non-visual suite: 6086 passed, 0 failed (13 assemblies).
- Real-client check (AOT build, Debian 12 container, 5th Column): Pradesh's move was stopped by the story popup and became a move order (`» 1`); Save game wrote `save-1.json.gz` + `save-1.moves.json` (297 bytes, stack S200KC0000 -> (29,12), hash equal to `sha256sum` of the save); Exit to main menu wrote the exit save with its own sidecar; Load game of the manual save showed Pradesh's card with green MP and `» 1` again. The End turn walk after loading was not watched in the real client (5th Column's story event stops the first step); the client test covers it.

## Phases

1. Sidecar store + client save/restore + tests (this branch). Size: ~1 day.

## Phase 1 — done

- Built: `GameSaveMoveOrders` + sidecar read/write/delete/prune in `GameSaveStore`; `WorldScreenViewModel.MoveOrdersSave.cs` (collect / restore); `GameViewModel` passes the orders to every save (manual, turn autosave, exit save) and restores them after `WorldResumeGameCommand` on load.
- Feature commit db31bf5b, merged in 00e45bd6. Tests, mutation and real-client results: see Testing above.
- Known limits: a save copied by hand outside the game keeps its moves only if its sidecar is copied with it under the same number; the walk of restored orders for other hot-seat players checks their path only when their turn comes.
