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

## Mana sources (later phase, idea agreed 2026-12-03)
The user's idea for animated mana sources, which FLUX can't keep consistent frame to frame:
- FLUX paints one still per level, with frame 0 of today's animation as the base (img2img), like the gold mine.
- The animation is added by code, not by FLUX: measured on the base pack, the shape of every mana source is static;
  only light/colour changes on the crystal (share of object pixels that change: rune 82 %, death 76 %, life 70 %,
  infernal 38 % = flame tips, grove 14 % = the green stone; script `~/work/gallean-tools/art/goldmine/mana_motion.py`).
- Method under test: take the original animation's per-pixel brightness/colour change relative to its mean frame
  (frame_t / mean), smooth it, map it onto the new still and multiply only inside the crystal area. Same frame count
  and timing as the original, so the shimmer matches the game and nothing but the light moves.
- Proof of concept: rune mana level 1 (redrawn) next to the original as a video; decide on the method after it.
