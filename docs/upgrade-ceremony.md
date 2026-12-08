# Upgrade ceremony

Status: phase 1 merged into gallean-upgrade (fe18f934; feature commit dfcb632c). AI use not started (out of scope).

## Decisions (Egene, 2026-12-06)
- Purpose: train units at home. A unit back from a training camp gets its battle on the player's own land. Rich players
  are meant to farm XP this way, so there is **no cap** on ceremonies or XP.
- **Large maps only** (`LargeMapRules`, maps bigger than 192x192). Small/classic maps have no ceremony.
- **Own land only**: the target tile, and the tile the army actually appears on, must be the caster's native terrain
  (`OwnLandVisionCalculator.IsOwnLand`, the same "own land" as own-land vision).
- A ceremony is another way to cast a **summon spell** the player knows.
- **Cost**: 4x the spell's casting cost (every resource), paid once (`GlobalVariables.UpgradeCeremonyCostMultiplier`).
- **Per-turn limit (option A)**: it uses up one cast of that spell (`TurnActions.SpellCasts`), shared with normal casts:
  Mage 2 per spell per turn, Warrior and Guildmaster 1.
- **Result is a plain neutral**: owned by the primary neutral player, no `SummonUpkeep`, no expiry (unit `Lifetime`
  ignored), no link to the caster. It stands where it appeared forever.
- No per-territory limit: several ceremony neutrals can stand on the player's land.
- Accepted consequences: anyone, enemies included, can attack it and get the XP; it stays if the land changes owner.
- Not for the AI in v1 (may come later).

## Decisions taken while building (without asking; easy to change)
- The army gets the **Stand** order (wild neutrals that "stand there" use it), so the neutral AI never walks it away.
  Change in `SummonSpellResolver` (`isUpgradeCeremony ? Stand : Normal`).
- The ceremony button sits in the spell's popup in the spellbook, under Cast, with its own price (copies the Cast
  price button). Spell groups and double-click still cast normally.

## How it works (code)
- `WorldCastSpellCommand.IsUpgradeCeremony` (init prop). Checks: `SpellCalculator.GetCeremonyCastInfo` (summon spell +
  large map, else `CeremonyNotAvailable`; cast limit; 4x affordability), target on own land (`CeremonyNotOwnLand`).
  The `WorldSpellCastEvent` carries `IsUpgradeCeremony` and the 4x cost, so the existing cast rule charges it and counts
  the cast.
- `WorldSpellEffectResolver.Resolve(..., isUpgradeCeremony)` -> `SummonSpellResolver.Resolve(..., isUpgradeCeremony)`:
  neutral owner, Stand order, no upkeep, no expiry, appearing tile must be own land.
- `WorldGetSpellbookInfoCommand.Cast.HasCeremony / CeremonyCost / CeremonyError` feed the spellbook.
- Client: `SpellbookItemViewModel.CeremonyStatus`, `SpellbookTabViewModel.HoldCeremonyCommand`,
  `WorldCursorAction.CastSpell(spellId, IsUpgradeCeremony)` (own prompt text), two new error texts, 4 strings in all 7
  catalogs (ru translated).
- XP: battle experience skips only battle-summoned units (`BattleUnit.SummonerId`), not the Summon unit category, so
  killing a ceremony army gives its normal `ExperienceKilled` (code-read; no battle test for this).

## Tests
- `WorldEngineUpgradeCeremonyTests` (10): plain neutral (owner, Stand, no upkeep, no expiry, 4x cost, cast counted),
  stays 3 rounds with no upkeep, shares the cast limit with normal casts, Mage holds 2 per turn, 159 of 160 mana is
  refused, foreign and unclaimed land refused, small map refused, non-summon and unknown spells refused, spellbook info
  shows the ceremony price/error and none on small maps.
- `VisualTests.UpgradeCeremonyTest` (real pack, 256 custom map): spellbook popup with Cast 200 / Upgrade ceremony 800,
  cursor prompt, neutral Living Armor on Empire land after the ceremony, life mana down by 800.
- Full non-visual suite: 6252 passed, 0 failed (13 assemblies).

## Known limits
- No AI use. No message on the world map when the ceremony army appears (the cast animation/army appears as usual).
- Spell groups have no ceremony mode.

## AI use (phase 2)
Decisions (Egene, 2026-12-06):
- A new `WorldAiProfile.HoldUpgradeCeremonies` knob for our AIs only (Classic+, Aggressive, Builder, Expansionist and
  every designed AI); off in Classic, which stays upstream.
- When (Q1 A + "only when very rich"): an army stands on the AI's own land with movement left and no hostile army or
  city within its reach this turn; the AI holds a ceremony on a free own-land tile next to it and attacks the neutral.
- Very rich (Q2 A): after paying the 4x cost it still holds at least 9999 (the classic cap) of every resource the
  ceremony costs. Only reachable on large maps; never eats into normal spending.
- Which spell (Q3 A): the strongest summon (most experience for the kill) the battle estimator says the army beats
  without losing a unit.

Built (`WorldAiPlanner.UpgradeCeremonyAction`, economy action at priority -1 like mine upgrades, so it only acts when
no other economy action wants to): the ceremony is tried with the real command through `WorldAiEstimator.EstimateCommand`
and the fight with `EstimateBattle`; the AI's usual attack logic then fights the neutral. "In reach" is straight-line
distance within the army's movement points (no path search), like mine upgrades.

Found while building: a warrior lord casts each spell once a turn, so an army can train once per summon spell per turn
(the test army trained with the strong spell, then again with the weak one). That follows the agreed cast rule.

Tests: `WorldAiUpgradeCeremonyTests` (7): profiles (on for our 4 AIs and designed AIs, off in Classic); a rich AI
trains its army (strong spell first, never the one that would kill the army, neutral next to the army, the army wins
the real auto-resolved battle and gains experience, 2 x 160 mana paid); Classic never does; 10158 death mana (9998 left)
no, 10159 yes; an enemy army in reach blocks it; small map and foreign land block it. Full non-visual suite: 6259 passed,
0 failed. The battle test also proves the phase 1 code-read: killing a ceremony neutral gives experience.

Not measured: cost per AI step on a 1024 map while very rich (the action returns at once when no ceremony is
affordable), and how often it fires in a real long game (needs a tournament/bench run).

## Upstream v0.20.4 merge (2f56b429)
Upstream added a misclick zone around the spell popup's Cast button (93930aef: a click near it no longer closes the
details). The Upgrade ceremony button and its reason caption sit inside the same zone, so a near miss on them keeps
the popup open too.
