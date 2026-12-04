# Gold mine level art (5 sprites, one per mine level)

Status: phase 1 (art) done 2026-12-02: 5 picked sprites in ~/work/gallean-tools/art/goldmine/levels (PICKED.md). Phase 2 (scaffolding art) done 2026-12-03: 4 upgrading sprites picked (PICKED.md). Phase 3 (code) done 2026-12-03 on `upgrade/mine-level-art` (9d5f20c1): level and upgrading sprites in the real client, see "Phase 3 — done". Merged into gallean-upgrade 2026-12-03 after the real-client check on a 320x320 map: an upgrade started from the mine screen shows the scaffolding sprite, the level-2 sprite appears when it completes, and a build without mine-levels.galleanpack falls back to the original gold mine sprite (screenshots in ~/Pictures/gallean/mine-levels-merge/).

## Decisions
- The user wants a sprite for every mine level (levels 1-5 from `docs/large-map-economy.md`) and agreed to work from
  high-detail masters rather than the game's 2x sprite (2026-12-02).
- Local, open-source tools only: FLUX 3 Image Klein on the CPU (`tools/RaceArt/gen_flux3.sh`), no cloud image models.
- Masters at ~1024 px are kept; the pack gets 4x frames (188x168 for the 47x42 gold mine), like the units.
- A: keep the original style, but the levels improve the way cities do (`city/1`..`city/5`): an old, ramshackle mine at
  level 1 grows into a proper, larger and more "modern" mine for its era, like a village growing into a town.
- B: the mine grows a little with each level, so the upgrade is clearly visible on the map.
- C: an upgrade in progress shows scaffolding (important to the user); part of the scope, not optional.
- D: mana sources stay unchanged for now; to be thought about later.
- E: small maps (always level 1) use the new level 1 art too.
- F: level 1 = the FLUX redraw of today's sprite (seed 7, colour-matched), so all five levels match.
- Sizes (agreed after in-game previews): the mine still occupies one tile, but the sprite is drawn larger and may hang
  over neighbouring tiles like trees and cities. Logical widths 59 / 70 / 80 / 104 / ~112 for levels 1-5 (4-5 raised after the level 4 preview: at 88 the wider works looked lower than level 3) (level 1 = 59x53,
  ~25% larger than today's 47x42); check level 5 next to an army behind it.
- Readable from a distance: players know gold mines as a dark, black shape. Every level keeps level 1's big black roof
  over the tunnel as its main, largest element, and the whole sprite stays as dark as level 1 (brightness matched to
  level 1); new parts are added around the black roof, not instead of it. A lighter brown level 2 was hard to spot
  at normal zoom even when darkened afterwards.
- Level 5 must not look like a town (no houses, red-tiled roofs or walls), so players don't mistake it for a city:
  an industrial mine works instead (head frames, ore heaps, chutes, carts, winch), still dark.

## Problem
Mines have levels 1-5 (income 50-250 gold), but the map draws every gold mine with the same sprite, so a player can't
see a mine's level without clicking it. The sprite itself is also only stored at 2x (`crystal/gold`, 94x84, `PixelScale` 2,
upscaled only), while units are 4x (Refine step).

## What the game does today
- `WorldRenderComposer.Parts.ResourceNodes.cs` draws each visible node as `new AssetAnimationKey.Crystal(node.ResourceType)`;
  the level is not used.
- `AssetAnimationKey.Crystal` (`src/Gallean.Assets/AssetAnimationKey.cs`) has canonical id `crystal/<type>`;
  `AssetAnimationKey.City(Level)` (`city/<level>`, clamped 1-5) is the existing pattern for level-based art.
- `WorldResourceNode.Level` (default 1) and `.Upgrade` hold the state (`Engine.Contracts/World/WorldResourceNode.cs`).
- Overlay packs: `PackLoader` loads one base pack plus every sparse pack (ordered by `CreatedAt`); later packs override
  by asset id. New art ships as a small sparse pack, like `assets/packs/tide-warden.galleanpack`.
- Mine levels only exist on large maps (`LargeMapRules.AppliesTo`); on other maps every mine stays level 1.

## Test done (2026-12-02)
- FLUX 3, current sprite as reference (`~/work/gallean-tools/art/goldmine/`): 1024x912 on a green background, ~22 min per
  image on 16 cores; it kept the shape and placement almost 1:1 and added rock/wood/gold texture; colours came out a bit
  darker and pinker (fixed by a colour match). Cut out by green key, premultiplied resize to 188x168.
- Overlay pack `zz-goldmine.galleanpack` (one `crystal/gold` frame, PixelScale 4, same anchor -24/-29) works in the
  client: same tile position, no fringe. At 1366x768, even fully zoomed in, the mine is drawn at ~1.5x, so most of the
  extra detail is not visible; it pays off on 4K screens and closer zoom.
- Real-ESRGAN x2plus on the CPU (seconds) gives a clean but smooth result; not used for new art.

## What the player would see
Each gold mine on the map shows its level, growing like the cities do: level 1 = an old, ramshackle mine (today's
sprite, redrawn), each level a little bigger and more solidly built for its era (e.g. level 2 repaired timber and a
second cart, level 3 a head frame over the shaft, level 4 stone footings, a shed and rails, level 5 a proper mine works
with a winch house and piles of gold). The difference must read at real size (47x42 logical px): silhouette and size,
not only fine texture. While an upgrade runs, the mine shows scaffolding.

## Technical approach
1. Art: level 1 master = FLUX redraw of the current sprite (done as a test). Levels 2-5 = FLUX edit mode with the
   previous level's master as the only reference ("the same mine, now with ..."), seed different from the reference's
   (see race-art notes: same seed reproduces the reference). Same camera, light and palette for all; colour-match every
   level to level 1. Cut out, export 188x168 (or a larger logical size for levels 4-5, question B).
2. Pack: sparse pack `assets/packs/mine-levels.galleanpack` with `crystal/gold/<level>` (1-5), copied to `Assets/` like
   the Tide Warden pack.
3. Code: `AssetAnimationKey.Crystal(ResourceType, Level)` with id `crystal/gold/<level>` for gold, and a fallback to
   `crystal/gold` when the pack lacks the level (base pack only / upstream pack). Composer passes `node.Level`.
   Mana sources keep their key.
5. Scaffolding: one complete "under construction" sprite per upgrade (`crystal/gold/<level>/upgrading`, levels 1-4:
   the current level with scaffolding and timber around it), drawn instead of the level sprite while `node.Upgrade`
   is set, also while paused. Decided 2026-12-02 instead of a separate overlay layer: FLUX can't paint thin poles on
   transparency, and green-key cutouts of poles are poor; the code is the same size.
4. Checks: client visual test with mines of levels 1-5 next to each other; in-game screenshots at default and full zoom;
   review every level at real size before shipping.

## Testing
- Unit: key parsing/canonical ids, fallback when the level frame is missing, composer picks the level key.
- Visual test (`VisualTests`) of 5 mines; smoke run in the map editor and in a large-map game after an upgrade.

## Phases
1. Art for the 5 gold mine levels (FLUX, ~25-40 min per image on the CPU, 2 seeds per level = ~4-6 h), city sprites
   as style references, review with the user per level. No code.
2. Scaffolding art for levels 1-4 (shown while upgrading to the next level).
3. ~~Level-aware key + fallback + scaffolding sprites + sparse pack + tests (~1 day).~~ Done.
Later: mana source levels.

## Phase 3 — done (2026-12-03, 9d5f20c1, branch `upgrade/mine-level-art`, not merged)
- Key: `AssetAnimationKey.Crystal(ResourceType, Level = null, IsUpgrading = false)`: `crystal/gold/<level>` (clamped 1-5),
  `crystal/gold/<level>/upgrading`; without a level the id stays `crystal/<type>`, so the Packer switches and base
  packs are untouched. `Crystal.Base` = the level-less key.
- `ResourceNodeArt.GetAssetKey` (used by the composer's resource node part, which already had the metadata provider):
  gold mine -> upgrading key of the current level while `Upgrade` is set (also paused) -> level key -> `crystal/gold`,
  each step only if the pack has it (`GetOptionalAnimationMetadata`). Fallback is decided in the composer, so the
  preload plan and content provider only ever see keys that exist. Mana sources keep `crystal/<type>`.
- Pack: `assets/packs/mine-levels.galleanpack` (1.0 MB, sparse, 9 animations, 1 frame each, lossless WebP, PixelScale 4,
  logical 59x53 / 70x80 / 80x100 / 104x120 / 112x130, upgrading = size of its level; anchor -(w/2), -(h-13)), copied to
  `Assets/` by the existing `assets/packs/*.galleanpack` rule. Reproducible with
  `python3 -I tools/MineArt/make_mine_levels_pack.py ~/Pictures/gallean/mine-levels-final assets/packs/mine-levels.galleanpack`.
- Tests: key ids/parse round trip (AssetKeyTests), `ResourceNodeArtTests` (4: level keys 1-5, upgrading incl. paused,
  fallback with no/partial level art, mana unchanged). Full non-visual suite 5754 passed, 0 failed (7 skipped in
  Umbra.Tests). No new visual test.
- Real client (AOT publish, docker 1920x1080, base pack + overlay): 5th Column save edited to put five gold mines in a
  row near the Undead capital: levels 1-5 show five different sprites; the same mines with upgrades running
  (level 2 paused) show the scaffolding sprites, level 5 unchanged. Screenshots in
  `~/Pictures/gallean/mine-levels-phase3/` (`levels-vs-upgrading.png`).
- Not checked in the client: the fallback with the base pack alone (unit-tested only); a real upgrade started from
  the mine screen on a large map (the state is the same `Level`/`Upgrade` fields the edited save sets).

## Questions (answered 2026-12-02, see Decisions)
- ~~A. Level designs~~ original style, improving like cities (village -> town).
- ~~B. Size~~ grow a little per level.
- ~~C. Upgrade in progress~~ scaffolding, in scope.
- ~~D. Mana sources~~ unchanged for now.
- ~~E. Small maps~~ new level 1 art.
- ~~F. Level 1~~ FLUX redraw.

## Mana sources (art done 2026-12-04; code not built yet)

### Decisions
- Method (the user's idea, proof accepted 2026-12-03): FLUX paints one detailed still per level with frame 0 as the
  base; the animation is added by code by transferring the original's light changes (`frame_t / mean_frame` per pixel,
  smoothed, mapped onto the new still). Same frame count and timing as the original; only the light moves.
- Rune mana proof: option B (img2img strength 0.4, seed 202) preferred - keeps more of the original's small shards and
  rough look. Video: `~/Pictures/gallean/mana-rune-test/rune-option-B.mp4`.
- Colours should lean a bit more toward the original (the redraw's rock came out warmer brown and evenly lit vs the
  original's dark olive); a colour match is a tuning step, not a blocker.
- A (answered 2026-12-03): render both growth ideas and compare - (1) more and bigger crystals of the same colour,
  (2) stone structures: a carved stone ring, rune stones, a small shrine frame. Pilot on rune level 2.
- B: sizes grow slowly per level like the gold mine, based on each source's own size today.
- C: one combined pack for all resource art (gold mine + mana sources), e.g. rename `mine-levels.galleanpack` to
  `resource-levels.galleanpack`.
- D: order after rune: death, infernal, life, grove.
- Upgrade look for mana sources (decided 2026-12-03 after test videos): no scaffolding and no upgrading sprites.
  Crystals are grown by magic: while an upgrade runs, the next level's crystals fade in as brighter, bluer "ghosts"
  behind the current ones (opacity = TurnsDone / TotalTurns, slight pulse), the current crystals pulse brighter, small
  sparkles rise, and a glowing rune circle (ring + rune marks, back half behind / front half in front of the source)
  pulses on the ground so the upgrade is obvious at a glance. When the upgrade completes, the circle disappears and
  the new level stays. Ring colour per source (rune pale blue; e.g. infernal red, grove green, death sickly green,
  life gold). Rejected: FLUX ritual pictures (static, need one render per upgrade per source); the user liked their
  circle but preferred the ghost growth with rising sparkles. Test: `~/Pictures/gallean/rune-growth-ghost-ring.mp4`
  (prototype `~/work/gallean-tools/art/mana/ghost_growth.py`, RING=1).
- Rune levels picked 2026-12-03 (`~/work/gallean-tools/art/mana/rune/PICKED.md`): L1 redraw option B, L2 crystals B,
  L3 A, L4 A, L5 fuller B (sides filled); colour-matched + animated in `rune/final/`.
- Death mana (2026-12-03): FLUX redraws rejected - the original's 116x202 centre is a blotchy jumble, and FLUX turned
  it into jagged plates or clean but wrong-looking bone fences. Chosen instead: no FLUX. Level 1 = the original
  animation sharpened with Real-ESRGAN; levels 2-5 = whole copies of it arranged around the main one, each copy playing
  the original animation with a phase offset (`compose_copies.py`, `compose_anim.py`). Keeps the exact game style.
- All five mana sources done 2026-12-04 with ONE method (the user preferred it over the FLUX redraws, and had rune
  redone the same way): level 1 = original animation sharpened with Real-ESRGAN x2plus + fine detail (high-pass) from a
  light FLUX redraw (`fire_fx.py`, strength 0); levels 2-5 = whole copies of level 1 arranged around it, each copy
  playing the animation with its own phase (`compose_copies.py` [SPREAD], `compose_anim.py`); heights x1.10/1.15/1.20/
  1.28/1.35 of today's sprite. Per source: rune (SPREAD 0.8, replaces the FLUX rune), death (two small orbs circling
  inside the bone cage come from the original animation), infernal (+ slow small flames in the centre only: NOISE 0.9,
  no glow, no shimmer, no embers - embers would be confused with the upgrade sparkles), life, grove (detail from a
  magenta-background FLUX still because the stone is green; SPREAD 0.55 so level 5 stays ~2.5 tiles wide).
  Upgrade effect videos: `~/Pictures/gallean/mana-<source>-upgrades.mp4`; ring colours rune 140,210,255 / death
  150,230,120 / infernal 255,110,40 / life 255,215,90 / grove 110,230,110; the source stands in the middle of the
  ring. Frames: `~/work/gallean-tools/art/mana/<source>/{v2 (rune), esr}/anim1..5`.
- Same rules as the gold mine: one tile, sprite may hang over neighbours; every level stays recognisable as its
  source from a distance (keep the crystal colour and silhouette as the main element); grows like the gold mine.

### What the game does today
- `crystal/<type>` for life, infernal, death, rune, grove mana: 25-35 frames, 2x (`PixelScale` 2), logical sizes
  53x53 (rune) to 86x89 (grove). Mana sources have levels 1-5 like gold mines (`WorldResourceNode.Level`).
- `ResourceNodeArt.GetAssetKey` (merged in bcdb2e19) picks `crystal/gold/<level>[/upgrading]` for gold only and
  falls back to `crystal/<type>`; mana sources always use their base animation.
- How much of each animation moves (share of object pixels): rune 82 %, death 76 %, life 70 %, infernal 38 % (flame
  tips), grove 14 % (green stone only). `~/work/gallean-tools/art/goldmine/mana_motion.py`.

### Pipeline per source and level (tools in `~/work/gallean-tools/art/mana/`)
1. `prep_rune.py <pack> <id> <work>`: extract all original frames + metadata, Real-ESRGAN frame 0, init on green.
2. Level 1: img2img of that init (strength ~0.4) = redraw. Levels 2-5: paste-up of the previous level + new parts,
   img2img ~0.55-0.6 (as for the gold mine levels 3-5), 2 options per level, user picks.
3. Colour match to the original (brightness/colour statistics of the crystal and the rock separately).
4. `animate.py`: light transfer from the original animation. For bigger levels the light map has to be stretched over
   the new crystal area; needs a mask that pairs the new crystals with the original ones (crystal colour key), and for
   added crystals a copy of the nearest original crystal's light pattern.
5. Upgrade look: drawn by the client at runtime (no art): next level's animation as a tinted ghost with
   opacity = progress, pulse on the current level, rising sparkles, rune ring in the source's colour.
6. Review: per-level option pictures (Option A/B labels), side-by-side videos with the original, in-game check.

### Code
- Mana upgrade effect in the world renderer: while `node.Upgrade` is set on a mana source, draw the current level,
  then the next level's animation with alpha = TurnsDone/TotalTurns (tinted, pulsing), a sparkle particle layer and the
  rune ring (two halves around the node's depth). Needs the ring colour per resource type and a small particle system
  (or pre-baked sparkle/ring animations in the pack, `crystal/ring/<type>`, drawn additively).
- Extend `ResourceNodeArt` / `AssetAnimationKey.Crystal` from gold to every resource type:
  `crystal/<type>/<level>` and `crystal/<type>/<level>/upgrading`, same fallback chain. Small change + tests.
- Pack: either extend `assets/packs/mine-levels.galleanpack` or a second sparse pack `mana-levels.galleanpack`
  (question C). Animated entries: 25-35 frames each at 4x; WebP lossy keeps the pack size reasonable.

### Phases
1. Pilot: rune mana levels 1-5 + 4 upgrading sprites, colour-matched and animated; in-game check (~1 day incl. reviews).
2. The other four sources (life, death, infernal, grove), same pipeline (~1 day each incl. reviews; life's shimmer is
   the most detailed, grove moves least).
3. Code + pack + tests, merged after the full suite and an in-game check (~half a day).

### Questions (answered 2026-12-03, see Decisions)
- ~~A. Level designs~~ try both ideas on rune level 2.
- ~~B. Sizes~~ per source, slow growth like the gold mine.
- ~~C. Packaging~~ one all-resource pack with the gold mine art.
- ~~D. Order~~ rune, death, infernal, life, grove.
