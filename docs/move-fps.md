# Army walk speed on big maps (move-fps)

Status: merged into gallean-upgrade in 238f7186 (branch `upgrade/move-fps`, commits 4f2925d3 and 14682f2b, re-merged with gallean-upgrade in 420af699).

## Problem
On the 1024 War of the Ring map, late game with ~70 % explored, an army walking across the map stalled frames:
- Every step asked for the path twice (the move command and the selected-path line), and `WorldPlan.GetPath` ran a full Dijkstra over the whole explored map each time: ~150 ms and ~16.8 MB of map-sized int arrays (large object heap) per step on the UI thread, which also forced gen2 GCs.
- The status bar asked `TerrainTransformCalculator.GetTransformedPercentage` on every step: a full map scan, ~7 ms on 1024.
- `CanToggleAutoExplore` ran `WorldGetAutoExploreTargetCommand` (full path map + candidate scoring) on every selection and at the end of every walk, only to tell "nothing left to explore" from the rest: 180-335 ms per new state late in the game.

## What was built
- `WorldPlan.GetPath` uses `GetPathMapToTargets([end])`: same path and cost as the full search, but the search ends when it reaches the target (4f2925d3).
- `TerrainTransformCalculator` caches the per-terrain counts per `WorldMap` (immutable, `ConditionalWeakTable`) (4f2925d3).
- New read-only `WorldCanAutoExploreCommand` runs only the flood fill that decides "nothing left" (`AutoExploreCalculator.HasReachableHiddenLand`); the Explore button uses it instead of a full target pick (14682f2b).

## Numbers
- Headless real world screen, S601 1024, 70 % explored, 31-tile walk: game logic per step ~150 ms -> ~3 ms, allocations per step 16.8 MB -> ~0.4 MB.
- Explore button check: 180-335 ms -> ~0.2 ms per new state.

## Tests
- `PathMapCalculatorTests.GetPathStopsAtTargetTest`: the stopped search gives the same path and cost as the full map, checked for every cell.
- The `AutoExploreCalculatorTests` helper checks that the quick check agrees with the full pick in every test case; the mutation "always true" fails 3 tests.
- Full non-visual suite after re-merging gallean-upgrade: 6156 passed, 0 failed (13 assemblies; 6155 before + 1 new test).

## Real-client check
AOT build (Debian 12 image) at 1366x768 on Xvfb, Middle-earth (S600, 320x320) via the map editor's Save and play: selected the Pegasus Knight, pressed L. The army walked its full 20 movement points toward hidden land and kept its explore order (eye icon, cancel button shown). The client log shows only the expected `InsufficientMovement` at the end of the walk (the walk loop treats it as a normal stop). Xvfb renders on the CPU, so frame rates there say nothing about the user's desktop; the per-step numbers above come from the headless measurement.

## Known limits
- Path searches for other uses (move info, AI planning) are unchanged; AI-side path reuse across states was tried separately in `upgrade/path-reuse` and gave no gain (not merged).
