# AI clustered army turns

Status: phase 1 done on branch `upgrade/ai-cluster-turns`. Merged into gallean-upgrade (see "Phase 1 — done"). Measured: -12 to -16 % AI time on 4 cores on the user's save 691.

## Decisions

- **User design (approved):** our AIs play a turn in rounds instead of one army after another.
  1. Serial economy until it has nothing to do (spells stay here).
  2. The player's armies are split into clusters that cannot interact this round.
  3. Each cluster plays its whole sequence (act, plan again, act, ...) exactly like the serial walk restricted to its
     armies, on its own thread, against a snapshot.
  4. The resulting commands are merged in a fixed order (clusters by their lowest army index) and each is re-checked
     against the real state (dry run); a failing command is dropped and its army plans again next round.
  5. Economy again, repeat until no army acts. Gold earned inside a cluster is spent at the next sync point (accepted
     drift).
- Only for our AIs: `WorldAiProfile.ClusterTurns`, false in Classic, true in Classic+, Aggressive, Builder,
  Expansionist, every designed AI (`DesignedStageEvaluator.ToProfile`) and the no-stage fallback of
  `DesignedWorldAiBrain`. Classic stays identical to upstream.
- Results must be the same whatever the thread timing and the number of cores.
- Decisions taken without asking (how to change them):
  - **Plan in parallel, execute serially.** A cluster's thread only plans: it runs its sequence on its own copy of the
    state with a bare `WorldEngine` on a `FixedRandomProvider` engine context (the game's random stream is never
    touched off the calling thread). The commands go into a queue and are handed to the game one per
    `DecideAction` call, so battles, events and random rolls go through `GameSession.ExecuteAiAction` exactly as
    today. Simplest correct design: no new execution path, and the client sees the same one-action-per-call AI.
  - **A cluster's sequence ends at the first command that starts a battle or a scenario event** (battle started on a
    stack or a fortification, scenario event triggering/triggered, popup, player defeated, scenario ended): the
    cluster's copy can't resolve those. Its armies that haven't acted yet plan again in the next round.
  - **Checks before and after each queued command.** Before: the command is dry-run on the real state (same state
    object as the real execution, so the path search is shared through the `WorldPlan` cache). After: the army that
    acted must have ended where the cluster's own run put it (same position and movement points, or gone). If either
    fails, the rest of that cluster's queue is dropped and its armies plan again next round.
  - **Partition rule** (`WorldAiClusters.Partition`): two armies are in one cluster when the Chebyshev distance between
    them is at most reachA + reachB + 2, with reach = current movement points (counted as tiles, since the cheapest
    step costs 1) + vision radius; armies that remember the same target (memory `WorldAiTarget`) are joined too;
    armies already done for the turn are left out. Union-find with the smaller index as root; clusters are ordered by
    their first army in `state.Stacks` order and keep that order inside.
  - **Memory merge**: the queued command carries the cluster's own memory entries for its armies; the player's other
    armies keep the real memory (orders are still decided on the real state before every action, as in Classic).
    Armies a cluster found nothing to do for are marked done for the turn when its last command is handed out (or at
    once if the cluster had no command).
  - **Large maps only** (`LargeMapRules.AppliesTo`, bigger than 192x192). Measured on S099 (small, 4 races, 8 games
    x 50 turns, Classic+) without the gate: AI time 39 -> 42 ms per turn (slower: little to split and the threads
    cost more than they save) and the games change. With the gate Classic+ on the original maps plays exactly as
    before (S099 Classic+ CSV identical). Change: drop the `LargeMapRules.AppliesTo` check in
    `WorldAiClusterTurns.AppliesTo`.
  - The 100-actions-per-turn cap counts handed-out commands, as before; a cluster's run is capped at the actions left.
  - No designer block: the knob is always on for our AIs (like the other speed work); add a block if the user wants
    it per stage.

## Step 0: the ceiling (measured before building)

Save 691 (War of the Ring 1024x1024, turn 68, human P4 Dwarf, 13 computer players), Classic+, 2 rounds from the
save, `taskset -c 0-3`, measured at 1bee70e9 (before the threat speed-up 6940302d landed, when one AI round still took
~135 s on this save). Temporary instrumentation in `WorldAiController` (not committed): per sync point (a run of army
actions between economy actions) the armies were partitioned with the rule above and every `DecideStackAction` call's
time was added to its army's cluster. Ceiling = time saved if each sync point's clusters ran on 4 workers
(longest-first scheduling), with no slowdown from threads sharing memory.

| race AI | decide time | army planning share | sync points | clusters per sync point (avg / max) | biggest cluster's share of planning | 4-core ceiling saving |
|---|---|---|---|---|---|---|
| Human | 77.1 s | 99 % | 5 | 4.2 / 7 | 45 % | 42.3 s |
| Elf | 102.5 s | 100 % | 5 | 6.8 / 8 | 29 % | 71.6 s |
| Heretic | 53.9 s | 100 % | 3 | 4.3 / 7 | 53 % | 25.1 s |
| Undead | 35.6 s | 100 % | 4 | 3.5 / 4 | 65 % | 12.4 s |

All AI time 270.5 s (neutrals 0.3 s); ceiling 151.4 s = 56 % on 4 cores (56.2 % on 16: the biggest cluster limits
it, not the core count). Well above the 10 % stop line, so phase 1 was built. Economy and orders were < 1 % of the
decide time, so the serial part is small.

## Approach (what was built)

Code: `World/Ai/WorldAiClusterTurns.cs` (rounds, cluster runs, queue, checks, memory merge),
`World/Ai/WorldAiClusters.cs` (partition), `WorldAiController.DecideClustered`, `WorldAiProfile.ClusterTurns`.

- `DecideClustered` per call: reconcile memory -> orders on the real state (playable races) -> hand out the next
  queued command that still fits -> otherwise economy -> otherwise plan a new round (partition, run every cluster
  with `Parallel.For`, queue in cluster order) and hand out its first command -> otherwise end the turn.
- Every cluster run uses its own `state with { }` copy, so its `WorldPlan` (path maps and other per-state caches) is
  not shared with other threads; the map-keyed static caches it does share were already locked
  (`StaticCells`, `FortificationLayout`, `MapCells`, own-land terrain cells) or use `ConditionalWeakTable.GetValue`;
  `PathMapCalculator.Scratch` is `[ThreadStatic]`; the stack planner draws no random numbers (only the economy does:
  leader shuffle, random cast), so planning on a `FixedRandomProvider` context changes no decision.
- The queue lives per engine context (`ConditionalWeakTable<IEngineContext, ...>`) and is forgotten when the turn,
  the player or the profile changes.
- A traced run (`IWorldAiTrace`) and `WorldAiClusterTurns.RunSerially` (tests) run the clusters one after another on
  the calling thread.

## Testing

- `WorldAiClusterTurnsTests` (11): `ProfilesTest` (Classic false; Classic+, Aggressive, Builder, Expansionist and
  designed AIs true); `SmallMapPlaysLikeBeforeTest` (48x48: knob on = Classic, no round planned);
  `ClassicDoesNotClusterTest` (256x256: Classic never plans a round); `ClustersPlayTest` (256x256, two far groups of
  armies per race: rounds with several clusters, armies move, every handed-out command executes);
  `DeterministicTest` (twice + `RunSerially` + a traced run: identical command lists); `BattleEndsClusterSequenceTest`
  (a command that starts a battle is the last one of its cluster); `ChangedOutcomeDropsClusterTest` (the army ended
  with other movement points than its cluster expected -> rest of the cluster dropped, next command executes);
  `FailingCommandIsDroppedTest` (the next cluster's army is gone -> its command is not handed out); partition tests
  `PartitionFarArmiesTest`, `PartitionReachTest` (exactly reachA + reachB + 2 joins, one more tile splits; 0 movement
  points = vision only), `PartitionSharedTargetAndExhaustedTest`.
- Mutation checks (`scripts/mutate_check.py`, 9 mutants, all caught): no large-map gate -> SmallMapPlaysLikeBefore;
  `<` instead of `<=` in the reach check -> PartitionReach; no shared-target union and exhausted armies not left out
  -> PartitionSharedTargetAndExhausted; Classic+ / designed knob off -> Profiles; no dry run -> FailingCommandIsDropped;
  sequence not capped at battles -> BattleEndsClusterSequence; no outcome check -> ChangedOutcomeDropsCluster. (The
  last three survived the first test set; the three tests were added for them.)
- Updated `DesignedWorldAiStartTests.StartFromBuiltInKeepsItsProfileTest` and
  `DesignedWorldAiTests.ClassicStageGivesClassicPrioritiesTest`.

## Phase 1 — done

Branch `upgrade/ai-cluster-turns`, feature commits ddc314f9 (knob, partition, cluster runs, controller) and 8febec9b
(tests for drops and battle caps), merged with gallean-upgrade 678336d8 in f1fad54a; merged into gallean-upgrade as 722ad530.

- Full non-visual suite at the merged tip: 6305 passed, 0 failed, 13 assemblies (base 678336d8: 6294; +11 new
  tests).
- S099 Classic tournament (4 games x 50 turns) CSV columns 1-13 identical to a baseline built at 678336d8; S099
  Classic+ (8 games) identical too (large-map gate); S100 Classic+ vs Classic (4 games x 60 turns) identical to the
  base (small map, gated).
- Timing, save 691, Classic+, 10 rounds from the save, Release, bench `TmpSaveTurnBenchTests`
  (`~/work/gallean-tools/saved/TmpSaveTurnBenchTests.clusterturns.cs`; 4 cores = `taskset -c 0-3`), base 678336d8 vs
  branch, frozen build copies:

| | before | after | change |
|---|---|---|---|
| 4 cores, 10 rounds, alone, back to back | 27.9 s | 24.4 s | -12.5 % |
| 4 cores, 10 rounds, 3 runs side by side on separate cores (median) | 30.2 s | 25.5 s | -15.6 % |
| 4 cores, rounds 2-10 average (round 1 is mostly JIT: 6.4 s both) | 2.39 s | 2.01 s | -16 % |
| 16 cores, 10 rounds (2 runs each) | 28.4 / 28.1 s | 24.2 / 24.2 s | -14 % |
| 4 cores per race, 10 rounds: Elf / Human / Heretic / Undead | 5.35 / 8.23 / 8.24 / 2.08 s | 3.63 / 6.71 / 7.26 / 1.80 s | -32 / -18 / -12 / -13 % |

  Before the threat speed-up (base 1bee70e9, when a round took ~140 s) the same build pair measured 1480.6 -> 911.4 s
  on 4 cores (-38 %) and 1500.3 -> 908.4 s on 16 cores (-39 %): the clusters save a share of the army planning, so the
  saving shrinks when planning gets cheaper and the serial parts (orders, economy, command execution, round 1 JIT)
  weigh more. 16 cores gain about as much as 4: a round waits for its biggest cluster.
- Clusters on the save: 348 rounds planned in 10 rounds of play, 916 clusters (2.6 per round over all AI players,
  neutrals included), 7 clusters dropped by the checks.
- Determinism: the branch on 4 cores and on 16 cores played exactly the same game (130 per-player-turn digests and the
  end state identical); the same game as the branch before the merge with the threat speed-up (that speed-up is exact).
- Behaviour drift after 10 rounds (base -> branch): Human 350 -> 346 actions, 13 -> 14 armies, 8 cities both, gold 369 -> 183;
  Elf 390 -> 373 actions, 13 armies and 4 cities both, gold 917 -> 748; Heretic 229 -> 231 actions, 27 -> 28 armies,
  6 cities both, gold 1374 -> 551; Undead 189 -> 182 actions, 8 armies and 1 city both, gold 530 -> 220. The human
  player's (Dwarf) end state differs only in red mana (4270 -> 4470). Neutral players (the bench gives them Classic+
  too, as the client's setting does) drift by a few actions and armies. Lower end gold fits the design: the economy now
  spends between rounds instead of before every army action, and fewer actions are needed per turn.
- Strength on a large map (War of the Ring S601 from the save's maps folder, Classic+ vs Classic, 2 games x 30 turns,
  seats rotated; small sample): Classic+ ended with 5.6 cities on average both before and after, 2 leads each; its
  first capture came later (turn 10.5 -> 16.2). Not clearly weaker; a longer run would be needed for a real verdict.
- Known limits: a round's cost is set by its biggest cluster (Undead often has one big cluster); clusters that end at a
  battle leave their other armies for the next round, so turns with many battles get more rounds; small maps keep the
  serial walk.

## Finding: save 691 AI time at the current tip

While measuring step 0 at 1bee70e9 the save took ~135-150 s per AI round (4 cores), against ~2 s when the move-search
bound was measured (5eb3d9e4). Bisected with the same bench: bcdb2e19 5.9 s per round, d09ea152 (upstream v0.20.2 merge,
battle-avoiding paths) 190.8 s. Another session fixed it while this branch was built: 6940302d (threat estimate
searches a human army's reach only up to its movement range; AI round on this save now ~2.4 s). All final numbers above
are on top of that fix.
