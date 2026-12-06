# Courier leader (new 6th leader type)

Status: spec, all questions answered, nothing built. Branch `upgrade/courier-leader`. Next: phase 1.

## Decisions
- New leader type for every playable race: the **Courier** (RU: Гонец). A fast rider, roughly "a squire on a horse": a melee fighter that is much faster than every other leader. (User, 2026-12-06.)
- Movement 45. Fighter, mage and rod leaders have 20 and the Explorer (ranged) leaders have 30-35, so 45 is about twice as fast as the fighter. The user chose 45 over 70; 70 would cross half a map in one turn.
- Base stats: about 120 HP and 30 damage, melee against one adjacent target. Each race gets its own variant (table below).
- Mountain Clans come first, as the trial race. The other four races follow once the Clans version has been played.
- Q1 answer: until his own art (phase 3), the Ram Rider borrows the Clans Engineer's art (g000uu0045: battle, world-map, face, portrait). He looks like a dwarf on foot for now. (User, 2026-12-06; offered option A was the Centaur Lancer.)
- Q2 answer: hire only, in the capital, like the thief and the rod leader. He is NOT offered as a starting leader in scenario setup (the Fighter/Explorer/Mage filter stays as is). (User, 2026-12-06.)
- Q3 answer: his starting leader ability is travel items (L_TRAVEL_ITEM_USE, a GLabi row), like the Explorer leaders. The user chose this over weapons/armour (recommended) knowing that boots push him past 45. Travel boots raise max movement by a percentage (`UnitModifierItemType.MoveAllowance`): Boots of Speed +20 % (45 -> 54), Boots of Traveling +40 % (63), Boots of Seven Leagues +60 % (72). For comparison, the Clans Engineer gets 48 with the best boots. Elven Boots / Boots of the Elements change terrain movement, not speed. Re-check in play; the base speed is the knob if he turns out too fast. (User, 2026-12-06.)
- Q4 dropped: level-up perks (GleaUpg) belong to the lord (`BELONGS_TO` = lord ID, `GetLeaderUpgrades(owner.LordId)`) and are shared by all of a player's leaders, so there is no per-leader-type list to choose. The Courier gets the same perks as every other leader.
- Clans speed: the race table proposed 40 for the Clans, but the user said "45", so the trial uses 45 (still faster than the Clans Engineer at 30). If 40 was meant, it is a one-number change.

## What the game has today (code-read, gallean-upgrade 45fbef23)
- Leader types: `Db.LeaderType` (Fighter 1, Explorer 2, Mage 3, Rod 4, Noble 5) in `Gunits.json` LEADER_CAT -> `UnitLeaderCategory` (Fighter, Explorer, Mage, Rod, Thief) in `GameDefinitionProvider.ConvertLeaderCategory`.
- A race's hireable leaders are fixed fields in `Grace.json`: LEADER_1..4 + NOBLE (`Db.Race`, `GameDefinitionProvider.GetRaceLeaders`). A 6th leader needs a new LEADER_5 field. The hire window (`City/LeaderPurchaseView.axaml`) is a scrolling list, so a 6th row fits without layout work.
- Current playable leaders (Gunits): movement / HP / damage
  - Empire: Pegasus Knight 20/150/50, Ranger 35/90/40, Archmage 20/65/30, Arch-Angel 20/100/heal, Thief 25/100/30
  - Clans: King's Guard 20/225/60, Engineer 30/135/40, Loremaster 20/95/30, Dwarf Champion 25/150/40, Thief 20/150/40
  - Legions: Duke 20/150/50, Counselor 35/90/40, Arch-Devil 20/65/30, Baroness 20/100/-, Thief 25/100/30
  - Undead: Death Knight 20/150/50, Nosferat 35/90/10, Lich Queen 20/65/30, Banshee 20/100/-, Thief 25/100/30
  - Elves: Forest Liege 25/135/50, Guardian 35/135/40, Dryad 25/55/35, Sage 20/80/-, Thief 30/90/30
  - All cost 500 gold except rod leaders (300, Elven Sage 350) and thieves (200). Leadership 4 (rod leaders 2). Scouting 5 (Explorers 6).
- Places that switch on the leader type and need the new value: the scenario-setup starting-leader filter (`ScenarioConfigurationScreenViewModel`: Fighter/Explorer/Mage only), the type icon (`UnitLeaderCategoryIconConverter`), the AI's leader purchase and stack roles (`WorldAiPlanner.PurchaseLeaderAction*`, `AbstractStackAction`, `Behaviours`, `CastSpellAction`), the thief checks in the world screen.
- Art: every leader needs battle frames (idle/attack/hit, both sides), world-map frames (8 directions, move/stop), shadows, a face, a portrait and an event portrait (`references/asset-pack-and-unit-art.md`). Our unit-art pipeline (`tools/RaceArt`) rigs and animates two-legged figures only. A rider on a mount is a four-legged rig: days of new rig work plus a rented GPU session.

## Proposed units

| Race | Name (EN / RU) | Mount | HP | Dmg | Move |
|---|---|---|---|---|---|
| Clans (trial) | Ram Rider / Наездник | mountain ram | 140 | 30 | 45 |
| Empire | Herald / Глашатай | horse | 120 | 30 | 45 |
| Legions | Hell Rider / Адский всадник | hellhound | 110 | 35 | 45 |
| Undead | Wraith Courier / Призрачный гонец | bone horse | 100 | 30 | 50 |
| Elves | Stag Rider / Всадник на олене | stag | 110 | 30 | 50 |

Shared values: melee (reach adjacent, weapon source), initiative 60, accuracy 80, leadership 3 (one less than the other leaders, so it pays for the speed with a smaller army), scouting 7, price 500 gold. Starting ability: travel items (Q3). Level-up growth and XP are copied from the race's Explorer leader.

## Phases
1. **Clans Courier in the game, temporary art** (~1 day): LEADER_5 in `Grace.json` + `Db.Race`, `Db.LeaderType.Courier = 6`, `UnitLeaderCategory.Courier`, a Gunits row + its own Gattacks row, texts in all 8 languages, the type icon, hire list (not the starting-leader choice, Q2), tests (definitions load, hire, movement 45). The leader borrows the Engineer's art until phase 3 (Q1). Visible: hire him in the Clans capital and ride.
2. **Our AIs use him** (~0.5-1 day): Classic stays like upstream and never buys him. Our AIs (Classic+, Aggressive, Builder, Expansionist, designed AIs) treat him like an Explorer: scouting, catching thieves, grabbing undefended targets. Measured headless on S099.
3. **Own art for the Ram Rider** (days; a four-legged rig is new pipeline work + a GPU rental): concepts with FLUX 3 locally, then mesh, rig, render, pack.
4. **The other four races** (data ~0.5 day; art like phase 3 per race).

## Open questions
- ~~Q1. Temporary art~~: the Engineer's art (see Decisions).
- ~~Q2. Starting leader~~: no, hire only (see Decisions).
- ~~Q3. Starting ability~~: travel items (see Decisions).
- ~~Q4. Leader upgrades~~: dropped, the perks belong to the lord (see Decisions).
