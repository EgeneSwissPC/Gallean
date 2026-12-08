# Thief experience (gallean-upgrade divergence)

Status: decided 2026-12-08 by Egene with the v0.20.4 upstream merge (merge 2f56b429, thief commit c3675e59).

## Now
Thieves in gallean-upgrade gain experience and level up after battles, duels included, as before upstream 909d360b
("Stop thieves from gaining experience") set `UnitCategory.Thief => false` in `UnitExperienceCalculator`.
The original Disciples II never let thieves gain experience (the manual calls the thief "the only unit that does not
gain experience"); keeping it is our deliberate divergence.

- Code: `src/Gallean.Engine/Common/UnitExperienceCalculator.cs`, `CanGainExperience`: `UnitCategory.Thief => true`
  with a "Gallean Upgrade:" comment. A thief takes its share of kill XP like any other active unit and gets the
  leader/side bonuses (upstream rules from the same merge).
- Tests: `BattleEngineExperienceTests.ThiefTest` (upstream's test, flipped: the thief and its ally each get 5 of the
  defender's 10 XP), `ThiefDuelGainsExperienceTest` (a thief alone against one leader gets all 10).
- Other XP rules from v0.20.4 are taken as upstream has them: killing battle summons gives XP (0ea8ac5d); retreated
  and losing survivors get leader + side bonuses on XP they already earned (ef974677).
- On every upstream merge, check that `UnitCategory.Thief => true` survived.

## Future (separate task, not started)
Thief action experience: performing thief actions (spy, steal, poison, duel, other Guildmaster actions) gives
experience; the more a thief performs them, the more XP it gains and the higher its level, which raises the success
chance of thief actions (less chance of being caught). Needs design: XP per action, success-chance curve per level,
interaction with target leader strength and Incorruptible.
