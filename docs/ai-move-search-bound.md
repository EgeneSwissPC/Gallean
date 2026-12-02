# AI move search bound

Status: phase 1 done on branch `upgrade/ai-move-bound` (not merged). Computer turns on the user's save are 2.2x faster
(-54 % on 4 cores), with exactly the same decisions, for every AI including Classic. See "Phase 1 — done".

## Decisions

- **User request:** speed up the computer players' turns on his 4-core i7-4790K. He picked option 1 of
  `docs/ai-parallel-planning.md` ("What could gain more"): bound the Move action's path search on large maps.
- **Exact first:** the goal was an exact optimisation (same actions, same game), proven with per-player action and map
  digests. Exact changes apply to every AI, Classic included, like the earlier AI speed / engine speed merges; only an
  approximate change would have needed a `WorldAiProfile` knob for our AIs.
- **Decision taken without asking: the design changed after profiling.** The literal option 1 (stop the Move search at
  `MaxMovementPoints x MoveTurnLimit`) was not built, because the profile showed Move's time is not its path search
  (see "The problem"). Built instead, all exact: (1) the explore frontier is ranked by cost before the costly checks,
  (2) the reinforce search stops at the cheapest fortification that would reinforce, (3) ordered moves (heal,
  reinforce, secure city, move to / defend a location, attack / defend an army) stop at the cheapest target. These are
  path-search bounds where a bound is exact, plus the frontier ranking that removes what Move actually spent. No knob.
  To undo: revert the feature commit.

## The problem (measured on the user's save)

Save 691 (War of the Ring 1024x1024, turn 68, human P4 Dwarf, 13 computer players, Classic+), headless bench
`TmpSaveTurnBenchTests` (kept in `~/work/gallean-tools/saved/`, variant `.movebound.cs` with digests), Release, base
fb92769e. Temporary Stopwatch hooks per stack action and per path search, 3 rounds, 16.7 s of computer-player time:

- `MoveAction.PlanExploreMove`'s frontier scan: **7.3 s (43 %)**, 94 scans of ~77 ms. It visits every visible cell with a
  hidden neighbour (~5,000 per scan) and for each builds the full path and runs `PathTraversalCalculator` before
  comparing scores. It runs for Explore orders (rod planters, thieves) and as the Normal-order fallback when no target
  scores (44 of 263 Normal move plans).
- Move Normal outside the scan: 0.3 s. **Move does not search at all for Normal orders**: Attack runs first in the
  action list and its Normal branch builds the same full map (`WorldAiPathfinding.GetPathMapToTargets` returns the full
  map for Normal orders), which Move then reuses from the `WorldPlan` cache. So the 84 % "Move" share in the parallel
  planning profile was mostly the frontier scan, not the search.
- Full path searches: 5.0 s in total, of which `WorldAiOrderPlanner.PlanReinforce` 2.4 s (a full map to all own
  fortifications for every army whose remembered order is Reinforce, at every decision), Attack's Normal map 1.8 s,
  Rod/Explore 0.4 s, Move/Heal 0.2 s.
- A Normal-order map is fog-limited: 52,500 reached cells on average, of which 22,300 (42 %) lie within
  `MaxMovementPoints x 10` (average limit 224) and 1,700 within this turn's movement. So the literal Move cutoff could
  save at most ~58 % of Attack's 1.8 s, and only when no explore fallback follows.

## What was built

Feature commit f698bf1e. Files: `WorldAiPlanner.MoveAction.cs`, `WorldAiOrderPlanner.Visitor.cs`,
`WorldAiPathfinding.cs`, `WorldPlan.cs`, `PathMapCalculator.cs`.

1. **Explore frontier ranking** (`PlanExploreMove.FindBestFrontier`). `ScoreFrontier`'s score is hidden neighbours x 10
   minus the path cost, and a path's cost equals the path map's cost of the cell (`WorldPathMap.GetCost`, no path
   built). The new scan collects every visible cell with hidden neighbours and a finite cost with that score, sorts by
   score (highest first) and then cell index (row order), and runs the unchanged `ScoreFrontier` (blocked target, path,
   empty path, battle on the way) in that order; the first cell that passes is the answer. The old scan kept the first
   cell in row order with the highest passing score, which is the same cell. The remembered-frontier check before it
   is unchanged.
2. **Reinforce stops at the cheapest fortification that reinforces** (`PlanReinforce`). Whether a fortification
   reinforces (free of other armies, auto-fit raises the strength ratio) does not depend on the path, so it is decided
   for every own fortification first, and the search stops once the first of those is settled
   (`WorldPlan.GetPathMapToNearestTarget`). The old loop (fortifications by path cost, first that reinforces) then runs
   on that map: every fortification as cheap as the cheapest reinforcing one is in it with its full-search path, so the
   loop picks the same one. When none reinforces, the map holds only the start (null when the start is blocked, as
   before), and the "reinforce where it stands" fallback runs as before.
3. **Ordered moves stop at the cheapest target** (`PlanMove` with `ScoringType.Ordered`): Ordered scoring keeps only the
   cheapest target (`OrderBy(cost).Take(1)`, ties in target order), so the same nearest-target map gives the same
   target and path.
4. **`PathMapCalculator` `stopAtFirstTarget`**: the existing stop-target search ends at the cost of the first settled
   target instead of the last, after finishing the cells of that cost (ties). Cells within the bound get the costs and
   predecessors of a full search (cells are settled in cost order, ties by cell index, so the run is a prefix of the
   full one). `GetPathMapToNearestTarget` reuses a cached map that already settles one of the targets, and stores its
   map only when it covers more than the cached one.

Tried and dropped (measured, no gain): building the path to a moving army's destination with a stop search
(`WorldPlan.GetPath` was not where the outside-planner searches came from: those were `PlanReinforce`), and keeping
complete-but-small searches in the sparse (bounded) map format instead of two map-sized arrays (no change: the search
itself is the cost, not the 8 MB of arrays).

## Testing

- `WorldAiSearchBoundTests` (5): `ReinforceSkipsNearerFortificationsTest` (nearest has nothing to give, the next is
  occupied, the third reinforces ahead of a fourth), `ReinforceNearestOfSeveralTest`, `ReinforceFallbackTest` (nothing
  reinforces: Normal, or Reinforce of the fortification it stands in), `ExploreFrontierTieTest` (three equal frontier
  cells: the first in row order), `ExploreFrontierSkipsBattleTest` (enemy on the best cell: (9,4), the cell the old scan
  picks, checked by running the test against the old code).
- `PathMapCalculatorTests` (+2): `NearestTargetSearchMatchesFullSearchTest` (targets as cheap as the cheapest have the
  full-search paths, dearer ones are left out, unreachable ones searched to the end, on the uneven test map),
  `NearestTargetSearchBoundaryTest` (a target one step dearer is out, one of equal cost is in; only unreachable targets
  search the whole map; no targets = only the start; a wider cached map is reused; a narrower cached map that holds no
  target is not).
- Mutation checks, each built and run against the filter (all 6 killed): reinforce search bounded at every own
  fortification instead of the reinforcing ones -> `ReinforceSkipsNearerFortificationsTest`; `stopAtFirstTarget`
  ignored -> both nearest-target tests; frontier ranked by index only -> `ExploreFrontierTieTest`; frontier ties
  reversed -> `ExploreFrontierTieTest`; frontier full check skipped -> `ExploreFrontierSkipsBattleTest`; nearest search
  reusing any cached map -> `NearestTargetSearchBoundaryTest` (that test was added after this mutant first survived).

## Phase 1 — done

Branch `upgrade/ai-move-bound`, feature commit f698bf1e on fb92769e (not merged).

- Full non-visual suite: 5713 passed, 1 failed of 5714 (base fb92769e: 5707 + 7 new tests, base count derived, not
  run separately). The failure is `AiEditorMenuTests.BackGoesToMainMenuTest` (AI editor menu screen, no world AI
  involved): flaky on this build, passes 4 of 5 reruns alone.
- Decisions identical:
  - Save 691, 10 rounds from the save: 130 per-player-turn digests (action digest = per-action hash of every army's
    ID, owner, order, position and movement points, all players' resources, fortification and rod counts; map digest =
    terrain and features of every cell plus the same) identical to the base, for Classic+ and Classic, on 16 and on
    4 cores, and identical across core counts.
  - War of the Ring 20 turns from the start (`TmpAiPerfTests`, map regenerated at fb92769e): 280 per-player-turn
    action and map digests identical.
  - AiTournament columns 1-13: S099 Classic (4 games x 50 turns), S099 Classic+ (4 x 50) and S216 Classic (2 x 30)
    identical to the base.
- Timing, save 691, 10 rounds, Release, base and new builds run back to back at low host load (4 cores =
  `taskset -c 0-3`):

| | before (fb92769e) | after | change |
|---|---|---|---|
| Classic+, 4 cores, 10 rounds | 52.6 / 51.6 s | 23.9 / 23.8 s | -54 % |
| Classic+, 4 cores, rounds 2-10 average | 4.87 s | 2.02 s | -59 % |
| Classic+, 16 cores, 10 rounds | 54.0 s | 24.2 s | -55 % |
| Classic, 4 cores, 10 rounds | 47.0 s | 21.2 s | -55 % |
| Classic, 16 cores, 10 rounds | 46.9 s | 21.3 s | -55 % |
| Classic+ Elf, 10 turns (4 cores) | 23.2 s | 4.5 s | -81 % |
| Classic+ Human, 10 turns (4 cores) | 12.7 s | 7.2 s | -43 % |
| War of the Ring, 20 turns from the start, Classic (16 cores) | 30.2 s | 25.2 s | -17 % |

  The War of the Ring start gains less (not analysed further).
- Earlier reference: 692aaa6c measured 50.7 s (16 cores) and 50.9 s (4 cores) for Classic+ 10 rounds; the base moved
  to fb92769e (large-map economy) before this work, and on a busy host the same base build ranged 52-68 s, so the table
  compares builds run back to back.
- Remaining profile (3 rounds, Classic+, 9.6 s): Attack's Normal-order full map 2.7 s (29 %), the rest of Attack
  (battle estimates) ~0.8 s, Rod/Explore and Thief/Explore maps 0.7 s, Move Normal 0.6 s, neutral players ~0.9 s.

## What could gain more (numbered, not built)

1. **Bound the Normal-order map** (the literal option 1): Attack's Normal map (29 % now) is shared by several
   actions (Attack, Move, Rod, Thief, Enter city, Take bag, Visit site, Use item); Attack itself can start battles with armies on the way to far targets, and Move's explore fallback needs
   every frontier cell, so an exact bound needs a resumable search (keep the open set and extend the map on demand) or
   a per-consumer audit. Expected at most ~1/3 of that 29 % (42 % of the cells lie within the Move limit, and 17 % of
   Normal plans fall back to explore). Medium size, exact.
2. **Incremental explore ranking**: rank frontier cells while the search runs and stop once no cheaper cell can win
   (score <= 80 - cost). Needs the resumable search of 1; removes the full map for explorers (Rod/Thief/Move Explore).
3. **Parallel planning on top** (`upgrade/ai-parallel-plan`, -4 % on 4 cores before this work): with Move cheaper the
   serial chain is shorter, but searches are memory-bound; re-measure before merging anything.
4. **Time the real client** on the same save: the user's wait also includes the client's per-action work (snapshot,
   fog, redraw), which this bench doesn't see; after this change that share is larger.
