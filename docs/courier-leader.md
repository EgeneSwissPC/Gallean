# Courier leader (new 6th leader type)

Status: phases 1 (45bb4e40), 1b (f638ee91) and 4's data part (345cee54) built on `upgrade/courier-leader`, pushed, not merged into gallean-upgrade (no merge until every race has its Courier, which is now true for the data). Phase 2 (AI, b550c335) and 2b (Courier scout role, 6d41d598) built on `upgrade/courier-ai`, pushed, not merged. Next: art phases 3/4.

## Decisions
- New leader type for every playable race: the **Courier** (RU: Гонец). A fast rider, roughly "a squire on a horse": a melee fighter that is much faster than every other leader. (User, 2026-12-06.)
- Movement 45. Fighter, mage and rod leaders have 20 and the Explorer (ranged) leaders have 30-35, so 45 is about twice as fast as the fighter. The user chose 45 over 70; 70 would cross half a map in one turn.
- Base stats: about 120 HP and 30 damage, melee against one adjacent target. Each race gets its own variant (table below).
- Mountain Clans come first, as the trial race. The other four races follow once the Clans version has been played.
- Q1 answer: until his own art (phase 3), the Ram Rider borrows the Clans Engineer's art (g000uu0045: battle, world-map, face, portrait). He looks like a dwarf on foot for now. (User, 2026-12-06; offered option A was the Centaur Lancer.)
- Q2 answer: hire only, in the capital, like the thief and the rod leader. He is NOT offered as a starting leader in scenario setup (the Fighter/Explorer/Mage filter stays as is). (User, 2026-12-06.)
- Q3 answer: his starting leader ability is travel items (L_TRAVEL_ITEM_USE, a GLabi row), like the Explorer leaders. The user chose this over weapons/armour (recommended) knowing that boots push him past 45. Travel boots raise max movement by a percentage (`UnitModifierItemType.MoveAllowance`): Boots of Speed +20 % (45 -> 54), Boots of Traveling +40 % (63), Boots of Seven Leagues +60 % (72). For comparison, the Clans Engineer gets 48 with the best boots. Elven Boots / Boots of the Elements change terrain movement, not speed. Re-check in play; the base speed is the knob if he turns out too fast. (User, 2026-12-06.)
- Q4 dropped: level-up perks (GleaUpg) belong to the lord (`BELONGS_TO` = lord ID, `GetLeaderUpgrades(owner.LordId)`) and are shared by all of a player's leaders, so there is no per-leader-type list to choose. The Courier gets the same perks as every other leader.
- Phase 1 build decisions (taken while building, easy to reverse):
  - (Replaced by phase 1b: the Ram Pens, any owned city.) "Hire only in the capital" is enforced: `WorldPurchaseLeaderCommand` refuses the Courier in other cities (`UnitNotAvailable`) and the hire window there leaves his row out. In this engine every other leader can also be hired in any owned city; drop the 6-line check in the command to allow cities too.
  - No AI hires him in phase 1: `PurchaseLeaderAction` filters him out of the race's leader list BEFORE the shuffle, so Classic draws the same random numbers as upstream. Other AI switches treat a Courier like the other fighting leaders (an enemy Courier army counts like an Explorer's).
  - Temporary art is a code alias, not a copied pack: `src/Gallean.Assets/UnitArtAliases.cs` (one dictionary entry `g000uu5991 -> g000uu0045`) registers every Engineer asset whose ID has the unit as a path token (battle frames, shadows, auras, attack sounds, world-map stack frames, face, portrait, event portrait) under the Ram Rider's ID when no pack has it. Phase 3 removes the entry (and the two lines in `AssetPackSource`) once his own pack ships; a pack's own asset already wins over the alias.
  - Type icon: `IconMoniker.Movement` (the Explorer has Boot). Only the scenario setup screen shows type icons, and the Courier isn't offered there.
  - His attack is a copy of the King's Guard's (name "Battle Axe") with the agreed numbers, own row `g000aa5991`. Texts `x000tg9992/9993`; RU name "Наездник", RU description translated, other languages English.
- Clans speed: the race table proposed 40 for the Clans, but the user said "45", so the trial uses 45 (still faster than the Clans Engineer at 30). If 40 was meant, it is a one-number change.

- Phase 1b (user, 2026-12-06): the Courier can be hired in ANY owned city, but only after the player builds a special building, like the Guild for thieves. This replaces phase 1's "capital only" check.
- B1 answer: the building is needed everywhere, the capital included, exactly like the Guild for thieves. No building = no Courier anywhere. (User, 2026-12-06.)
- B2 answer: 300 gold, no prerequisite (independent of the Guild). Dearer than the Guild (150) because the Courier is stronger and very fast. (User, 2026-12-06.)
- B3 answer: the building borrows the Clans Guild's icon (alias, like the leader art); no capital picture. Its own icon and capital picture come with the art phase, together with the rider's art. (User, 2026-12-06.)
- B4 answer: each race names its building after its Courier's mount: Clans Ram Pens / Загон для баранов (phase 1b), Empire Stables / Конюшня, Legions Hell Kennels / Адская псарня, Undead Bone Stables / Костяная конюшня, Elves Stag Lodge / Олений приют. (User, 2026-12-06.)
- Merge plan (user, 2026-12-06): don't merge into gallean-upgrade until the Courier exists for ALL races; keep the work on `upgrade/courier-leader`. So phase 4's data part (the other four races) comes next, before phase 2 (AI).
- Hire window wording (user, 2026-12-06): the Ram Rider's missing-building reason uses the same wording as the thief's Guild reason ("... must be built in your capital").
- Phase 4 temporary art (decision taken without asking, following Q1's Engineer pick): each race's Courier borrows that race's Explorer leader art (Empire Ranger g000uu0020, Legions Counselor g000uu0071, Undead Nosferat g000uu0097, Elves Guardian g000uu8011), and each race's building borrows that race's Guild icon.
- Phase 2 branch (user, 2026-12-06): the AI work lives on its own branch `upgrade/courier-ai` (off `upgrade/courier-leader`). Nothing merges into gallean-upgrade until every Courier has its own designed art (phase 3 for all five races).
- Phase 2 decisions taken without asking (easy to change):
  - One knob, `WorldAiProfile.MaxCouriers` (int: 0 = off/Classic, our AIs 1 = `WorldAiSpending.DefaultMaxCouriers`). It is both the switch and the cap; the cap counts living Courier armies on the Normal order, so a Courier that dies is replaced (up to 4 hires per game measured).
  - The Courier building is built only when gold covers building + Courier (300 + 500 = 800), so the AI never sinks 300 gold into a building it can't use for turns. Change in `ConstructBuildingAction.CanAffordCourierAfter`.
  - Building order for our AIs: right after the Guild (Heal, Guild, Stable, unit, spell buildings).
  - Hired last among the wanted leaders (after the thief), no extra gold reserve (like the Explorer).
  - No new stack role: a Courier army plays the Normal order like an Explorer army (attack winnable explored targets, villages, ruins, bags, else explore). No designer rule block (follow-up if wanted: a "Couriers: N" tuning block -> `DesignedWorldRules.MaxCouriers`). (Replaced by phase 2b's scout role.)
- Phase 2b (user, 2026-12-06): option 1 only, a scout role for our AIs' Courier armies (explore, unguarded sites/ruins/bags, undefended villages, enemy thieves and armies only on a near-certain win via the existing estimate, avoid stronger armies, don't join main attacks). The 800-gold gate (option 2) stays as is for now.
- Phase 2b decisions taken without asking (easy to change, all in `World/Ai/WorldAiCourierScout.cs`):
  - The role is a rule inside the Normal order, not a new order: same knob (`MaxCouriers` > 0) + a Courier leader + the army's own order Normal + a playable race. So no new knob and the two designed-profile tests stay as they are.
  - Near-certain win = attacker power >= 200 % of the defender (`AttackPowerPercent`) AND the auto-resolve estimate wins with the leader alive and no unit lost. A target with no defenders (empty village, unguarded ruin) always passes. Other battles get an unreachable power requirement, so both attack and move scoring drop them (a guarded bag or site counts as guarded when the path to it ends in a battle).
  - Threat = every hostile army at least as strong as the scout (`ThreatPowerPercent` 100), computer players and moving neutrals included (Classic's threat map counts only human armies); neutral armies on the Stand order are left out because they never move. The existing threat rules then apply: moves and exploration avoid ending a turn inside such an army's reach, and with no safe move left the scout pulls back to an own city. A "retreat first" variant (pull back even when a safe target exists) was tried and dropped: with the threat-aware routes it changed nothing in the tests and would keep the scout at home.
  - Heal and Reinforce orders stay as for other armies (a hurt scout goes home to heal; it may pick up units). There is no "join the main army" order in the planner, so nothing to switch off there.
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
1. ~~**Clans Courier in the game, temporary art** (~1 day)~~ done (see "Phase 1 — done"): LEADER_5 in `Grace.json` + `Db.Race`, `Db.LeaderType.Courier = 6`, `UnitLeaderCategory.Courier`, a Gunits row + its own Gattacks row, texts in all 8 languages, the type icon, hire list (not the starting-leader choice, Q2), tests (definitions load, hire, movement 45). The leader borrows the Engineer's art until phase 3 (Q1). Visible: hire him in the Clans capital and ride.
2. ~~**Our AIs use him** (~0.5-1 day)~~ done (see "Phase 2 — done"): Classic stays like upstream and never buys him. Our AIs (Classic+, Aggressive, Builder, Expansionist, designed AIs) treat him like an Explorer: scouting, catching thieves, grabbing undefended targets. Measured headless on S099.
3. **Own art for the Ram Rider** (days; a four-legged rig is new pipeline work + a GPU rental): concepts with FLUX 3 locally, then mesh, rig, render, pack.
4. **The other four races** (data ~0.5 day; art like phase 3 per race). Data part done (see "Phase 4 (data) — done"); art still open.

## Open questions
- ~~Q1. Temporary art~~: the Engineer's art (see Decisions).
- ~~Q2. Starting leader~~: no, hire only (see Decisions).
- ~~Q3. Starting ability~~: travel items (see Decisions).
- ~~Q4. Leader upgrades~~: dropped, the perks belong to the lord (see Decisions).

## Phase 1b — Courier building (spec; built, see "Phase 1b — done")
Wish: hire the Courier in any owned city, but only once a special building exists, like the thieves' Guild.

How the Guild works today (code-read):
- `Gbuild.json` row per race, e.g. Clans Guild `g000bb0049`: CATEGORY 0 (L_GUILD), cost 150 gold, no prerequisite, LEVEL 2, no capital picture fields set. Description: "The Guild is necessary to enlist the ... Thief".
- `WorldPurchaseLeaderCommand` refuses a thief without an acquired building of category Guild (`PlayerBuildingsCalculator.IsAcquired`, error `GuildBuildingRequired`). Buildings belong to the player (built in the capital), so one Guild unlocks thieves everywhere.
- Every leader, thieves included, can be hired in any owned city; phase 1 added a capital-only check for the Courier, which 1b removes.
- Building screen: one node per building with `AssetSpriteKey.BuildingIcon(<building id>)`; the capital picture uses `AssetAnimationKey.CapitalBuilding`. A new building needs an icon (can borrow one like the leader art alias) and may skip the capital picture.
- `GbuiList.json` lists the Clans Guild under all three Clans lords (`g000LR0004-6`). Checked in 1b: it is the list of buildings a lord MAY build (`ScenarioLoader` -> `WorldPlayerBuildings.Available`; the building screen shows these). Nothing in it is granted at start; the only free building is the lord-type one in `EnsureLordBuilding` at turn start (Guildmaster -> a Guild, Mage -> a magic building).

Plan: a new building category (Lbuild 4, e.g. L_STABLE -> `WorldPlayerBuildingCategory.Stable`), one Gbuild row for the Clans, the purchase check mirrors the Guild's (`StableBuildingRequired`), the hire window shows the reason when it is missing, the capital-only check goes. Classic AI never builds it (it never buys the Courier); our AIs come with phase 2.

Questions (one at a time):
- ~~B1. Capital too?~~ Yes, needed everywhere (see Decisions).
- ~~B2. Price~~: 300 gold, no prerequisite (see Decisions).
- ~~B3. Icon~~: borrow the Guild's icon for now (see Decisions).
- ~~B4. Name~~: one per race (see Decisions).

## Phase 1 — done

Commit 45bb4e40 on `upgrade/courier-leader` (branch point 45fbef23 = gallean-upgrade), pushed to `fork`, not merged.

What was built:
- Data: `Db.LeaderType.Courier = 6`; `UnitLeaderCategory.Courier` appended last (save compatible); optional `LEADER_5` in `Grace.json` (`Db.Race.Leader5Id`, an init property, so old data and code keep working), set for the Clans only and read by `GameDefinitionProvider.GetRaceLeaders` after the thief. The Clans now list 6 leaders; the other races keep 5.
- Ram Rider `g000uu5991`: a copy of the Engineer `g000uu0045` (growth tables, XP 175, negotiate, regen, costs) with HP 140, MOVE 45, SCOUT 7, LEADERSHIP 3, LEADER_CAT 6, 500 gold, own attack `g000aa5991` (melee, adjacent, weapon, 30 damage, initiative 60, accuracy 80) and a GLabi row with L_ABILITY 16 (travel items). Added with `tools/RaceArt/add_unit.py`.
- Hire window: the 6th row scrolls into view in the capital; not listed in other cities; not a starting leader (scenario setup filter unchanged).
- AI: never hires him (Classic and ours); exhaustive switches got a Courier arm.
- Art: the alias above.

Tests: `CourierLeaderTests` (13: Clans leader list, 4 other races unchanged, stats, capital-only hire with gold and 45 move points, AI never hires him for Classic and Classic+ on 3 seeds each) and `UnitArtAliasesTests` (2). Text counts +2 per language, the scenario names list gained "Ram Rider". Mutation check: removing the AI filter and giving the Courier the fighter role makes 3 of the 6 AI cases fail (with the fixed test random they all passed, hence real seeds).
- Full non-visual suite: 6203 passed, 0 failed (13 assemblies) = base 45fbef23 6188 + 15.
- Classic unchanged: S099 tournament (`--ai classic --games 4 --turns 50`, Clans seated in every game) CSV identical to a fresh 45fbef23 build in every column except the two timing columns.

Real client (AOT publish in the Debian 12 image, 1366x768, a 48x48 custom map Clans vs Empire): moved the King's Guard off the gate, opened the capital's Hire leader window and scrolled to the 6th row "Ram Rider" (Engineer portrait, 500 gold); his details popup shows HP 140, Battle Axe 30 (Weapon), melee 1 target, accuracy 80 %, initiative 60, leadership 3, Travel Lore and the Engineer's event portrait; hired him (gold 600 -> 100), party card 45/45 move, world-map army drawn with the Engineer's stack sprite and walking animation (moved, 37/45 left). Screenshots in `~/work/gallean-tools/out/courier-phase1/`.

Known limits:
- Not checked in the real client: a battle with him (battle frames come through the same alias and the details popup shows the event portrait, but no battle was fought), boots raising his speed, the RU texts on screen.
- He looks and sounds like the Engineer (crossbow sounds with an axe attack) until phase 3.
- Map editor: not checked whether its army pickers list him (no editor change was made).
- AI: no AI uses him until phase 2.

## Phase 1b — done

Commit f638ee91 on `upgrade/courier-leader` (on top of phase 1, 45bb4e40), pushed to `fork`, not merged.

What was built:
- New building category: `Lbuild.json` ID 4 `L_STABLE` -> `Db.BuildingType.Stable = 4` -> `WorldPlayerBuildingCategory.Stable` (appended last) via `GameDefinitionProvider.ConvertBuildingType`.
- Ram Pens `g000bb5991` (`Gbuild.json`): a copy of the Clans Guild row `g000bb0049` with CATEGORY 4, 300 gold, no prerequisite (REQUIRED g000000000), LEVEL 2, no capital picture fields. Listed in `GbuiList.json` for the three Clans lords, so it is buildable but never free at start. Texts `x000tg9994/9995`: EN "Ram Pens" / "The Ram Pens are necessary to enlist the Mountain Clans Ram Rider" (worded like the Guild's), RU "Загон для баранов" / "Загон для баранов нужен, чтобы нанимать Наездника Горных кланов.", other languages English.
- Hiring: `WorldPurchaseLeaderCommand` refuses the Courier without an acquired Stable-category building (`WorldCommandError.StableBuildingRequired`, appended last), in the capital too, mirroring the thief's Guild check. Phase 1's capital-only check and the hire window's hide-outside-capital filter are gone, so with the Ram Pens he is hired in any owned city. The hire window shows "Requires Ram Pens" (the building's own name, through the existing "Requires {0}" text); the general error text is "The Courier's building must be built in your capital" (new client string, RU translated, 7 catalogs).
- AI: `WorldAiPlanner.ConstructBuildingAction` drops Stable buildings from the player's list before ordering it, so no AI (Classic, our personalities, designed AIs, which all go through this action) builds the Ram Pens and Classic sees exactly upstream's list. The neutral economy builds no player buildings. Phase 2 lifts the filter for our AIs.
- Icon: `src/Gallean.Assets/BuildingIconAliases.cs` (one entry `g000bb5991 -> g000bb0049`, applied in `AssetPackSource` after the unit aliases) registers the Clans Guild's `building-icon` under the Ram Pens' ID; only the icon, a pack's own icon wins. The capital scene draws only the race's fixed building layers (`CapitalSceneDefinition`), so the Ram Pens draw nothing there and need no `CapitalBuilding` animation.

Findings:
- `GbuiList` = the buildings a lord may build (see the spec above); free at start is only `EnsureLordBuilding`'s lord-type building. The Clans' first lord in custom maps is `g000LR0004` (a mage lord), so on mapgen maps the Guild is not free.
- Gbuild `LEVEL` matters only for unit buildings: the building screen's ring (tier) for branch buildings and the scenario's `MaxUnit` limit in `ScenarioLoader` (unit category only). For the Guild and the Ram Pens (no branch) it has no effect; kept at 2 like the Guild.

Tests: `CourierLeaderTests` now has 21 (the phase 1 capital-only test replaced by: Ram Pens definition (category, 300 gold, no prerequisite, only the three Clans lords list it, one Stable building per lord), not granted at start, refused with `StableBuildingRequired` in the capital and a village, the Guild alone doesn't unlock him (and still unlocks the thief), the Ram Pens don't unlock the thief, built with `WorldConstructBuildingCommand` (-300 gold) then hired in the village and in the capital (45 move points), no AI builds it when it is the only building left with 9999 gold: Classic, Classic+, Builder); `BuildingIconAliasesTests` (3: icon aliased but no capital picture, a pack icon wins, key format). Text counts +2 per language. Mutation check: disabling the AI filter makes all 3 AI cases fail.
- Full non-visual suite: 6214 passed, 0 failed (13 assemblies) = 6203 - 1 + 12.
- Classic unchanged: S099 tournament (`--ai classic --games 4 --turns 50 --parallel 4`, Clans seated in every game) CSV identical to a fresh build of c8c3e610 in columns 1-13 (all but the two timing columns).

Real client (AOT publish in the Debian 12 image, 1366x768, 48x48 custom map Clans vs Empire with an owned level-1 village "Ramhold" next to the Clans capital, 3100 gold): the Clans Buildings tab shows the Ram Pens as a fourth centre node with the Guild's icon; its popup reads "Ram Pens / Building", the description and "Build Ram Pens 300". Before building, the capital's Hire leader window lists the Ram Rider greyed with "Requires Ram Pens" (the Thief shows "Guild must be built in your capital"). Built it (3100 -> 2800, check mark on the node; the construction scene showed the plain capital, nothing drawn for the Ram Pens). Then the Ram Rider row was unlocked in the capital and in Ramhold (the Thief stayed locked); hired one in Ramhold (2800 -> 2300, 140 HP, 45/45 move, leadership 3, Travel Lore) and one in the capital (-> 1800). Screenshots in `~/work/gallean-tools/out/courier-phase1b/`.

Known limits:
- Old saves keep their old building list: a game saved before 1b has no Ram Pens available, so the Courier can't be hired there (new games get it).
- Only the Clans have a Stable building; the other races get theirs in phase 4.
- No AI builds the Ram Pens or hires the Courier until phase 2.
- Not checked in the real client: the RU texts on screen, the map editor (no editor change).

## Phase 4 (data) — done

Commit 345cee54 on `upgrade/courier-leader` (on top of 05263ef1), pushed to `fork`, not merged.

What was built:
- Wording: the hire window's Courier reason is now "<building> must be built in your capital" (e.g. "Ram Pens must be built in your capital"), the same pattern as the thief's "Guild must be built in your capital". The Guild text is a fixed literal per error code, so the Courier uses a new client string "{0} must be built in your capital" (RU "В вашей столице должно быть построено здание «{0}»", 7 catalogs); the generic error text for other places is unchanged.
- Four Couriers (rows cloned from the race's Explorer leader with `tools/RaceArt/add_unit.py`, attack rows cloned from the race's fighter leader's weapon attack with the agreed numbers; LEADER_5 in `Grace.json`, LEADER_CAT 6, GLabi L_ABILITY 16, 500 gold, leadership 3, scout 7, initiative 60, accuracy 80, adjacent weapon attack):

| Race | Unit | ID / attack | HP | Dmg | Move | Art alias | Building (ID) | Icon alias |
|---|---|---|---|---|---|---|---|---|
| Empire | Herald / Глашатай | g000uu5992 / g000aa5992 (Long Sword) | 120 | 30 | 45 | Ranger g000uu0020 | Stables / Конюшня (g000bb5992) | Guild g000bb0025 |
| Legions | Hell Rider / Адский всадник | g000uu5993 / g000aa5993 (Infernal Sword) | 110 | 35 | 45 | Counselor g000uu0071 | Hell Kennels / Адская псарня (g000bb5993) | Guild g000bb0074 |
| Undead | Wraith Courier / Призрачный гонец | g000uu5994 / g000aa5994 (Undead Blade) | 100 | 30 | 50 | Nosferat g000uu0097 | Bone Stables / Костяная конюшня (g000bb5994) | Guild g000bb0099 |
| Elves | Stag Rider / Всадник на олене | g000uu5995 / g000aa5995 (Swords) | 110 | 30 | 50 | Guardian g000uu8011 | Stag Lodge / Олений приют (g000bb5995) | Guild g000bb0120 |

- Buildings: copies of the race's Guild row with CATEGORY 4 (Stable), 300 gold, no prerequisite; GbuiList rows for the race's three lords (checked against `Glord.json`: Empire LR0001-3, Legions LR0007-9, Undead LR0010-12, Elves LR0016-18). Descriptions follow the Ram Pens/Guild pattern ("The Stables are necessary to enlist the Empire Herald", RU "Конюшня нужна, чтобы нанимать Глашатая Империи."). Texts x000tge001-016 (EN + RU, other languages English).
- AI: unchanged; the phase 1/1b filters work on the leader type and building category, so no AI hires any Courier or builds any Stable building.

Decisions taken while building (easy to reverse):
- Text IDs use a fresh `x000tge` block (x000tg9996-9999 were too few for 16 texts).
- Unit descriptions avoid lowercase words that are also unit names ("hellhound", "wraith", "elf", "rider", "herald"): `ScenarioNameLoader` drops a unit name from the scenario name highlighting once the word appears lowercase in any text, and the first draft removed Hellhound, Wraith, Ram Rider and five Elf names from that list. The final texts only add the four new names.
- Each Courier's attack keeps the name of the race's fighter leader's weapon (as the Ram Rider kept "Battle Axe").

Tests: `CourierLeaderTests` 53 (was 21): every playable race has 6 leaders with its Courier last and the agreed stats; Courier attacks are separate rows; each race's building (category, cost, no prerequisite, listed exactly for that race's lords); each race builds its own building (-300) and hires its Courier in a village and in the capital with 45/50 move, while before building he is refused with `StableBuildingRequired`, another race's building can't be built, another race's Courier is `UnitNotAvailable` and the other player gets no Stable building; no AI builds a Courier building (Classic, Classic+, Builder x 5 races) or hires a Courier (Classic/Classic+ on every race, with the building given). Alias tests +8 (each new unit and icon alias resolves), `LeaderPurchaseViewModelTests.CourierReasonMatchesThiefReasonTest`. Upstream data tests updated: Empire race leaders, Empire lords' building lists, S107/S137/S253 player building lists, the scenario names list (+4), text counts +16 per language.
- Full non-visual suite: 6255 passed, 0 failed (13 assemblies) = 6214 + 41.
- Classic unchanged: S099 tournament (`--ai classic --games 4 --turns 50 --parallel 4`; Empire, Clans, Legions and Undead seated) CSV identical to a fresh build of 05263ef1 in columns 1-13 (all but the two timing columns).

Real client (AOT publish in the Debian 12 image, 1366x768, 48x48 custom maps with an owned level-1 village "Fastford", 3100 gold):
- Empire: the starting-hero list stays Pegasus Knight / Ranger / Archmage; the Buildings tab shows Stables as a fourth centre node ("The Stables are necessary to enlist the Empire Herald", Build Stables 300); the village's Hire leader window lists the Thief "Guild must be built in your capital" and the Herald "Stables must be built in your capital"; built the Stables (3100 -> 2800), the Herald unlocked in the village (Thief still locked), hired him there (-> 2300; 120 HP, 45/45, leadership 3, Travel Lore, Ranger portrait), world-map army with the Ranger sprite, moved it (33/45 left).
- Undead: Bone Stables node and popup, "Bone Stables must be built in your capital" in the village, built (-> 2800), Wraith Courier hired in the village (100 HP, 50/50, Nosferat art), moved (38/50 left).
- Clans: the village hire window shows "Ram Pens must be built in your capital".
- Screenshots in `~/work/gallean-tools/out/courier-phase4/` (1-15).

Known limits:
- Not checked in the real client: Legions and Elves (same data path, covered by the per-race tests), hiring in the capital (engine test only), RU texts on screen, a battle with a new Courier.
- Art is borrowed (Explorer art, Guild icons) until the art phases; the Courier attack sounds are the Explorer's.
- No AI uses any Courier until phase 2.
## Phase 2 — done

Commit b550c335 on `upgrade/courier-ai` (on top of 5ddb3713), pushed to `fork`, not merged anywhere.

What was built:
- `WorldAiProfile.MaxCouriers`: 0 in Classic; 1 (`WorldAiSpending.DefaultMaxCouriers`) in all four `AiPersonalities.CreateWorldBrains` entries, `DesignedStageEvaluator.ToProfile` and the no-stage fallback in `DesignedWorldAiBrain`.
- `ConstructBuildingAction`: with the knob the race's Stable building stays in the list (ordered right after the Guild) and is built once gold >= building + the race's Courier price. Without it the phase 1b filter runs before ordering, as before.
- `PurchaseLeaderAction`: with the knob the Courier stays in the leader list (so the shuffle sees 6 leaders) and has his own role `Courier` with quota `MaxCouriers`. Without it the phase 1 filter runs before the shuffle, as before.
- Gold reserve and spending line: unchanged paths (`GoldReserve` is applied to every economy action; the Courier gets no extra leaders in gold spending mode).

Tests (`CourierLeaderTests`, now 64): `MaxCouriersProfilesTest` (Classic 0, four personalities and a designed copy 1); `AiBuildsCourierBuildingTest` (4 personalities x 5 races build their building in their first turn when it is the only one left); `AiWaitsForCourierGoldTest` (400 gold: the building waits); `AiHiresAtMostMaxCouriersTest` (6 cases over all personalities and races, from nothing: building built, a Courier hired, never more than 1 alive in 8 turns); the Classic cases of `AiNeverBuildsCourierBuildingTest` (5) and `AiNeverHiresTheCourierTest` (7) stay; their Classic+/Builder cases moved to the new tests. `DesignedWorldAiStartTests.StartFromBuiltInKeepsItsProfileTest` and `DesignedWorldAiTests.ClassicStageGivesClassicPrioritiesTest` expect `MaxCouriers = DefaultMaxCouriers`. Mutation check (5 mutants, all caught): gold gate off, building knob off, cap ignored, hire filter always on, Classic building filter removed.
- Full non-visual suite: 6266 passed, 0 failed (13 assemblies) = 6255 - 17 moved/removed + 28 new.
- Classic unchanged: S099 tournament (`--ai classic --games 4 --turns 50 --parallel 4`) CSV identical to a fresh build of 5ddb3713 in columns 1-13.
- No client change, so no AOT click-through (the hire/build paths are the player's, checked in phases 1b/4).

Measurement (S099, 50 turns, `--games 4 --parallel 8`, 8 games, 16 seats per contender, each vs Classic; Courier counts from a temporary counter in `AiTournamentRunner`, not committed):

| Contender | Before (5ddb3713): leads / cities end / 1st capture | After (b550c335): leads / cities end / 1st capture | Seats that built the building | Couriers hired (total) | First Courier turn (median, range) | Seats with a Courier by race (of 4) |
|---|---|---|---|---|---|---|
| Classic+ | 2 / 3.9 / 26.9 | 4 / 3.6 / 29.1 | 8 of 16 | 18 | 26.5 (14-42) | Heretic 4, Human 2, Undead 2, Dwarf 0 |
| Expansionist | 1 / 3.4 / 25.9 | 4 / 3.5 / 26.9 | 9 of 16 | 18 | 29 (16-46) | Undead 4, Heretic 3, Human 2, Dwarf 0 |

Findings:
- Our AIs do use Couriers on S099: about half the seats build the building, the first Courier comes mid-game (turn ~27-29, earliest 14). Couriers die often (18 hires on 8-9 seats: the dead one is replaced).
- Results: leads up (2 -> 4, 1 -> 4) but cities at the end flat (3.9 -> 3.6, 3.4 -> 3.5) and first capture ~1-2 turns later. 16 seats with 0 wins/eliminations are well within noise (gaps under ~3 leads), so no measurable gain or loss. Classic's own numbers in the same games stay put (3.7-3.8 cities).
- The Clans never build their Ram Pens on S099: their treasury never reaches 800 gold (verbose run: 0-250 gold all game), because buildings, units and leaders take every coin first.

Known limits / follow-up options:
1. ~~Couriers fight as normal armies (leadership 3) and die; a scout-only role would keep them alive.~~ Done in phase 2b.
2. The 800-gold gate means poor races (Clans on S099) never get a Courier; lower it to building cost only, or let the gate scale with income.
3. No designer rule block ("Couriers: N"); designed AIs always use 1.
4. No dedicated thief-hunting: catching thieves happens only when a thief is the best Normal-order target.
5. Measured on S099 only (8 games); a large map (War of the Ring) run would show more of the speed.

## Phase 2b — done

Commit 6d41d598 on `upgrade/courier-ai` (on top of ef4ff168), pushed to `fork`, not merged anywhere.

What was built:
- `World/Ai/WorldAiCourierScout.cs`: `IsScout` (profile with `MaxCouriers` > 0, Courier leader alive, army order Normal, playable race) and `IsCertainWin` (see Decisions: 200 % power + estimate win, leader alive, no unit lost; no defenders always passes).
- `AbstractStackAction.GetBattleInfo`: for a scout, a battle that is not a certain win gets an unreachable `RequiredPowerPercent`, so every power prefilter (attack scoring, move target scoring, lazy scoring) drops it.
- `WorldAiEstimator.EstimateScoutThreat`: like `EstimateThreat` but for every hostile army that the scout doesn't at least match (not only humans), minus standing neutrals. `WorldAiPlanner.DecideStackAction` uses it for scouts; route safety, exploration and the retreat rule then work as before.
- No client change, so no AOT click-through.

Tests (`CourierScoutTests`, 6 new): `RoleOnlyForCouriersWithTheKnobTest` (Classic+ Courier yes; Classic, fighter leader, Stand order no); `SkipsEvenArmyItWouldHaveAttackedTest` (an equal enemy army: Classic with a Courier and Classic+ with a fighter attack it, the Classic+ Courier doesn't); `SkipsWinThatCostsAUnitTest` (vs a thief with a weak unit in front: Classic attacks, the scout doesn't); `AttacksEnemyThiefTest`; `TakesUndefendedVillageTest`; `PullsBackFromStrongerComputerArmyTest` (a much stronger computer army: Classic does nothing, the scout heads to its own city). Mutation check (5 mutants): gate off, scout threat off, role off and certain-win check off are caught; "retreat first" survived and was removed (see Decisions).
- Full non-visual suite: 6272 passed, 0 failed (13 assemblies) = 6266 + 6 new.
- Classic unchanged: S099 (`--ai classic --games 4 --turns 50 --parallel 4`) CSV identical to a fresh build of ef4ff168 in columns 1-13.

Measurement (S099, 50 turns, `--games 4 --parallel 8`, 8 games, 16 seats per contender, each vs Classic; Courier counts from a temporary counter in `AiTournamentRunner` (`counter_patch.py`, not committed), applied to fresh builds of ef4ff168 and 6d41d598. Phase 2's own numbers reproduce exactly (leads, cities, first capture, 18 hires, first Courier turn).) Counter definitions: battle won = the Courier leader gained experience; lost = the leader died; fought = won + lost + HP lost without experience. Villages, ruins and bags count only on actions where the Courier army was the one that moved.

| Contender | Phase | Leads | Cities end | 1st capture | Seats with a Courier | Couriers hired (deaths) | First Courier turn (median, range) | Courier battles fought / won | Villages / ruins / bags by Couriers |
|---|---|---|---|---|---|---|---|---|---|
| Classic+ | 2 (ef4ff168) | 4 | 3.56 | 29.1 | 8 | 18 (12) | 26.5 (14-42) | 23 / 10 | 3 / 2 / 22 |
| Classic+ | 2b (6d41d598) | 4 | 3.69 | 28.3 | 10 | 12 (3) | 36 (14-50) | 10 / 1 | 1 / 0 / 26 |
| Expansionist | 2 (ef4ff168) | 4 | 3.50 | 26.9 | 9 | 18 (14) | 29 (16-46) | 19 / 5 | 0 / 2 / 22 |
| Expansionist | 2b (6d41d598) | 4 | 3.56 | 26.5 | 9 | 10 (1) | 34 (16-46) | 4 / 1 | 1 / 0 / 28 |

Findings:
- The scout role does what it was built for: Courier deaths drop from 12 to 3 (Classic+) and 14 to 1 (Expansionist), so fewer replacements are hired (18 -> 12 / 10) and less gold goes into new Couriers. Battles drop from 23 to 10 and 19 to 4.
- It still doesn't change the game: leads, cities at the end and first capture stay within noise (16 seats, 0 wins; Classic's own cities in the same games move by as much, 3.62-3.88). Couriers now mostly collect bags (26-28) and rarely take a village (1 each), because on S099 nearly every village is guarded and an empty one is rare by turn 30+.
- The first-Courier median moved later (26.5 -> 36, 29 -> 34) with the same earliest turn; the building/hire code is unchanged, so this comes from different game trajectories (more seats got their first Courier late), not from the role.
- Clans still never get a Courier (800-gold gate, unchanged by the user's choice).

Known limits / follow-up options:
1. The Courier arrives mid-game (turn ~30) on S099, when there is little left to scout; lowering or scaling the 800-gold gate (phase 2 option 2) would bring it earlier and give the Clans one.
2. Measured on S099 only; a large map (War of the Ring 1024) has more empty villages, ruins and fog, where a fast safe scout should matter more. Recommended next measurement before more tuning.
3. Thresholds (200 %, no unit lost, threat at 100 %) are constants, not knobs or designer blocks; a "Couriers: N / scout boldness" designer block is a follow-up.
4. The counter counts a won battle by leader experience, so a battle a Courier wins as the defender counts too; ruins/bags are attributed to the Courier only on its own moves.
