# Gold mine level art (5 sprites, one per mine level)

Status: spec, nothing built. Open questions: A-F (below).

## Decisions
- The user wants a sprite for every mine level (levels 1-5 from `docs/large-map-economy.md`) and agreed to work from
  high-detail masters rather than the game's 2x sprite (2026-12-02).
- Local, open-source tools only: FLUX 3 Image Klein on the CPU (`tools/RaceArt/gen_flux3.sh`), no cloud image models.
- Masters at ~1024 px are kept; the pack gets 4x frames (188x168 for the 47x42 gold mine), like the units.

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
Each gold mine on the map shows its level: level 1 = today's small mine, each level visibly bigger and busier
(e.g. level 2 more timber and a second cart, level 3 a head frame over the shaft, level 4 a shed and rails,
level 5 a larger works with a winch and piles of gold). The difference must read at real size (47x42 logical px):
silhouette and size, not only fine texture. An upgrade in progress could show scaffolding (question C).

## Technical approach
1. Art: level 1 master = FLUX redraw of the current sprite (done as a test). Levels 2-5 = FLUX edit mode with the
   previous level's master as the only reference ("the same mine, now with ..."), seed different from the reference's
   (see race-art notes: same seed reproduces the reference). Same camera, light and palette for all; colour-match every
   level to level 1. Cut out, export 188x168 (or a larger logical size for levels 4-5, question B).
2. Pack: sparse pack `assets/packs/mine-levels.galleanpack` with `crystal/gold/<level>` (1-5), copied to `Assets/` like
   the Tide Warden pack.
3. Code: `AssetAnimationKey.Crystal(ResourceType, Level)` with id `crystal/gold/<level>` for gold, and a fallback to
   `crystal/gold` when the pack lacks the level (base pack only / upstream pack). Composer passes `node.Level`.
   Mana sources keep their key (question D).
4. Checks: client visual test with mines of levels 1-5 next to each other; in-game screenshots at default and full zoom;
   review every level at real size before shipping.

## Testing
- Unit: key parsing/canonical ids, fallback when the level frame is missing, composer picks the level key.
- Visual test (`VisualTests`) of 5 mines; smoke run in the map editor and in a large-map game after an upgrade.

## Phases
1. Art for the 5 gold mine levels (FLUX, ~25-40 min per image on the CPU, 2 seeds per level = ~4-6 h), review with the
   user per level. Small code: none.
2. Level-aware key + fallback + sparse pack + tests (~half a day).
3. Optional: upgrade-in-progress look, mana source levels.

## Open questions
- A. Level designs: is the growth idea above (timber -> head frame -> shed/rails -> big works) right, or do you have a
  look in mind (e.g. dwarven, fortified)? Recommendation: keep the original's rustic wooden style throughout.
- B. Size: keep all levels within the same 47x42 footprint, or let levels 4-5 grow larger (up to one tile)?
  Recommendation: grow slightly from level 3 on, so the level reads at a glance; check overlap with neighbours.
- C. Show an upgrade in progress (scaffolding overlay)? Recommendation: later, phase 3.
- D. Mana sources (5 types, animated 25-35 frames): FLUX can't keep frames consistent. Leave them unchanged for now,
  or plan another approach (GPU Refine/video model)? Recommendation: leave for now.
- E. Small maps: mines are always level 1 there; should they also get the new level 1 art? Recommendation: yes, one
  look everywhere.
- F. Level 1: use the FLUX redraw (seed 7, colour-matched) or keep the original sprite? Recommendation: FLUX redraw,
  so all five levels match.
