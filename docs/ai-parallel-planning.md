# AI parallel army planning

> **Reverted (2026-12-02, user decision).** The merge bc1a640b was reverted on gallean-upgrade by 31ae0dc3. Reason: on top of the exact move-search work (docs/ai-move-search-bound.md, merge 9014fd72) it saved almost nothing on the user's 4-core CPU (save 691, Classic+, 10 rounds, taskset 4 cores: 23.6 s with it vs 24.0 s without, rounds 2-10 1.97 vs 2.02 s; Classic identical either way), while it changes Classic+ decisions and adds locks/plan caches to the path code. The code stays on branch upgrade/ai-parallel-plan.


Status: phase 1 done and merged into gallean-upgrade (bc1a640b, at the user's request). Measured gain is small: -15 % computer-player time on the 16-core host, -4 % with 4 cores. See "Phase 1 — done" for why, and "What could gain more" for the next options.

## Decisions

- **User request (approved design):** the AI decides for all of its armies at once instead of one by one (the scout explores, the rod planter plants rods, another army moves; those plans can be made up front, in parallel).
  1. At the start of a player's turn (on its first decision) every army of the player plans in parallel against the same state.
  2. The moves are then executed one by one, in the same army order as today.
  3. After each executed action only the affected armies plan again: armies near anything that changed, armies whose own state changed, or whose kept command is no longer possible (checked with a dry run of the command). All others keep their plan.
- Accepted by the user: the AI may play slightly differently, so it is only for our AIs: a `WorldAiProfile` knob, `ParallelPlanRadius`, 0 (off) in Classic, `WorldAiParallelPlanning.DefaultRadius` = 10 tiles in Classic+, Aggressive, Builder, Expansionist, every designed AI (`DesignedStageEvaluator.ToProfile`) and the no-stage fallback of `DesignedWorldAiBrain`. Classic stays identical to upstream.
- Results must be the same for a given seed whatever the thread timing and whatever the number of cores.
- Expected (not promised) gain told to the user before building: 2-3x on his i7-4790K. Not reached, see below.
- Decisions taken without asking (say so to the user; how to change them):
  - **Large maps only** (`LargeMapRules.AppliesTo`, bigger than 192x192). On S099 (small, 4 races) the threads made Classic+ slower (average AI turn 34.7 -> 43.6 ms in the tournament) and changed its games. With the gate, Classic+ on the original maps plays exactly as before (S099 Classic+ CSV identical). Change: drop the `LargeMapRules.AppliesTo` check in `WorldAiController.DecideAction`.
  - **A fixed look-ahead of 3 armies** (`WorldAiParallelPlanning.PlanAheadCount`), not "every army at once": while the army that has to act now is planned on the calling thread, the next 3 armies of the walk that have no plan are planned on other cores. 3 = the user's 4 cores. A constant (not the core count) so a game plays the same on every computer. Planning all armies at once was measured first and was slower (see Approach).
  - **"Near" = 10 tiles** (Chebyshev) around the army, its move target and its remembered target, plus 1 tile around every cell of the kept move's path.
  - Orders (Heal/Reinforce/Explore choice) are worked out in parallel too (`Parallel.For` over the player's armies, applied in army order); they only read their own army's memory entry, so the result is identical.

## The problem (measured on the user's save)

User's save 691 (War of the Ring 1024x1024, turn 68, human P4 Dwarf, 13 computer players, Classic+), headless bench `TmpSaveTurnBenchTests` (kept in `~/work/gallean-tools/saved/`), Release, 16-core host:

- ~4-5 s per round of computer players (7.6 s in the first round with JIT). The 4 race AIs take ~95 %: Elf ~2 s, Human ~1-1.3 s, Heretic ~0.8 s, Undead ~0.3 s per turn; all 9 neutral players together ~0.3 s.
- Per decision (`WorldAiController.DecideAction`, Stopwatch instrumentation, round 2): Elf 28 actions in 1.69 s = orders 2 ms, economy 73 ms, army plans 1.62 s (22 plans that acted 1.60 s, 16 armies with nothing left 13 ms). Human 0.93 s = orders 185 ms, economy 42 ms, army plans 0.70 s.
- Inside an army plan (`WorldAiPlanner.DecideStackAction`, per action type, round 2): Elf Move 1411 ms of 1686 ms (84 %), Attack 145, Rod 27; Human Move 423, Attack 205, Rod 40 of 934 ms. Move is one full path search over the 1M-cell map per army per state (~40-70 ms).
- Earlier finding: planning several armies in parallel inside ONE decision gave 0 %, because a decision only evaluates 1-2 armies. So the gain had to come from keeping plans across decisions and making them ahead on other cores.

## Approach (what was built)

Code: `World/Ai/WorldAiParallelPlanning.cs` (new), `WorldAiController` (parallel walk + parallel orders), `WorldAiMoveStackCommand.KeptPath`, a `FindPath` hook in `AbstractWorldMoveStackCommand`, locks in `WorldPlan`.

- The walk is Classic's: the first army in army order with a plan acts; an army without one is marked done for the turn. Kept plans live per engine context (`ConditionalWeakTable<IEngineContext, ...>`), are cleared when the turn, the player or the profile changes (designed AIs: profiles compared by value).
- A kept plan is valid when: the army object is unchanged, its own memory entry is unchanged, the land (map object) and diplomacy are unchanged, and no change lies within 10 tiles of the army, its move target or its remembered target, nor next to the kept path. Changes = armies, fortifications, bags, rods, resource nodes and sites added/removed/changed, plus tiles the player explored or lost from sight (fog bitmap word diff). Then the command is dry-run on the current state; if it fails, the army plans again.
- The army that acts always plans again after its action.
- A move plan keeps the path it found (`KeptPath`). Without it, a kept move cost a full path search again at the dry run and again at execution (the new state's path-map cache is empty), which made the first version slower than Classic+ (save, 3 rounds: 15.7 -> 59 s; neutrals worst, 6 s for one player). The command uses the kept path only when it starts at the army's position and ends at the move target; otherwise it searches as before. Classic never sets it.
- Thread safety and determinism: army planning (also the orders) runs on an engine context with a `FixedRandomProvider` (dry runs of moves can trigger random rules), so the game's random stream is never touched from worker threads. `WorldPlan`'s path-map, blocked-cell and objective caches are locked (compute outside the lock, first stored bitmap wins). `PathMapCalculator.Scratch` was already `[ThreadStatic]`. The walk only waits for look-ahead plans and never checks whether they are done, so timing can't change a decision. A traced run (`IWorldAiTrace`) makes the same look-ahead plans on the calling thread.
- Versions measured on the way (save, 3 rounds, base Classic+ 15.7 s): every army at once with all stale armies re-planned per action: 59 s (dry runs of kept moves searched the whole map); + kept path: 16.7 s; batches of N stale armies the walk waited for: 23.2 s (16 threads) / 24.9 s (4); look-ahead that doesn't block the army that acts: 13.9 s (4 threads). GC mode (server GC) made no difference.

## Testing

- `WorldAiParallelPlanningTests` (6): `ProfilesTest` (Classic 0, the four personalities and designed AIs `DefaultRadius`), `SmallMapPlaysLikeBeforeTest` (48x48 map with 8 armies: knob on = Classic, no kept paths), `OneArmyPlaysLikeClassicTest` (256x256, one army per side: identical commands to Classic, every command executes), `ArmiesUseKeptPlansTest` (8 armies: moves carry kept paths with the knob, never with Classic), `DeterministicTest` (twice + a traced run on one thread: identical command lists), `ChangedPositionsTest`.
- Mutation checks: gate off (`> 1000`) -> `ArmiesUseKeptPlansTest` fails; large-map gate removed -> `SmallMapPlaysLikeBeforeTest` fails; kept path not stored -> `ArmiesUseKeptPlansTest` fails. Not forgetting the acting army's plan survives (its army object always changes when it acts, so the plan is stale anyway; the forget stays as a guard for commands that don't touch the army).
- Updated `DesignedWorldAiStartTests.StartFromBuiltInKeepsItsProfileTest` and `DesignedWorldAiTests.ClassicStageGivesClassicPrioritiesTest`; `TestWorldAiRunner` takes an optional profile.

## Phase 1 — done

Branch `upgrade/ai-parallel-plan`, feature commit 58a929c9, merged in bc1a640b after merging gallean-upgrade into the branch (f8429162): suite 5716 passed, S099 Classic and Classic+ CSVs (4 and 8 games x 50 turns, columns 1-13) identical to gallean-upgrade 001b8103.

- Full non-visual suite: 5689 passed, 0 failed (base 692aaa6c: 5683; +6 new tests).
- S099 Classic tournament CSV (4 games x 50 turns, columns 1-13) identical to the base; S099 Classic+ CSV (8 games) identical too (large-map gate).
- Timing, user's save 691, Classic+, 10 rounds from the save, Release (bench `TmpSaveTurnBenchTests`; 4 cores = `taskset -c 0-3`, so `Environment.ProcessorCount` = 4):

| | before (692aaa6c) | after | change |
|---|---|---|---|
| 16 cores, 10 rounds | 50.7 s | 43.0 s | -15 % |
| 16 cores, rounds 2-10 average | 4.79 s | 4.03 s | -16 % |
| 4 cores, 10 rounds | 50.9 s | 48.9 s | -4 % |
| 4 cores, rounds 2-10 average | 4.80 s | 4.67 s | -3 % |
| Elf, time per action (16 cores) | 74 ms | 57 ms | -23 % |

- Determinism: the after-run on 16 cores (twice) and on 4 cores ended in exactly the same game (same actions, armies, cities, resources per player).
- Behaviour drift after 10 rounds (before -> after): Human 351 -> 335 actions, 18 -> 15 armies, 9 -> 8 cities, gold 3604 -> 6270; Elf 320 -> 344 actions, grove mana 5480 -> 5880; Heretic 183 -> 189 actions, 25 -> 27 armies, 5 -> 6 cities; Undead identical (145 actions, same armies, cities, resources).
- Why the gain is small:
  1. The army that just acted must plan again before the next action (same order rule), and that serial chain is ~half of all plans: Elf per turn ~22 plans that act, of which only 10-14 came from kept plans; the rest are re-plans of the army that moved.
  2. A plan is one 1M-cell path search, which is memory-bound: run side by side, searches slow each other down (Elf Move planning per plan: 37 ms on one thread, ~50 ms with 4 threads, ~70-100 ms with 16). On 4 cores this eats most of the saving.
  3. Land changes (rods planted, cities taken: the map object changes) and fog reveals near armies throw kept plans away (Human: up to 26 plans per turn dropped for a land change).

## What could gain more (numbered, not built)

1. **Bound the Move search on large maps** (knob for our AIs): Move uses a full-map search for Normal orders, but targets farther than `MaxMovementPoints x MoveTurnLimit` score 0 (`TargetMoveCost`). Stopping the search there (rod planters keep their 30-turn reach for needed mana) cuts the 84 % Move share at its root, on any core count. Needs a check that explore targets still exist when everything near is explored. Biggest expected gain.
2. **Relax the order rule** (user decision): let every army whose kept plan is still valid act first, and re-plan the armies that moved afterwards. Then most plans come from the parallel look-ahead instead of the serial chain; more drift.
3. **Reuse path-map memory** (pooled cost/predecessor arrays instead of 8 MB new per search): less memory traffic and GC, which helps searches run side by side and Classic too. Earlier custom-heap attempt measured 0 % single-threaded, so measure with threads before committing.
4. **Time the real client** on the same save: the user's wait also includes the client's per-action work (snapshot, fog, redraw), which this bench doesn't see.
