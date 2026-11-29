# Race art pipeline (new units in the Disciples II style)

Status: research, nothing built. First step towards a race creator (a new "water people" race).

## Decisions so far
- **Local concepts:** when the user asks for concepts made locally (no rented GPU), use FLUX.1-schnell on the CPU with stable-diffusion.cpp (`tools/RaceArt/gen_cpu.sh`). Since the server has 62 GB RAM / 16 cores (2026-11-29) it uses full FLUX (bf16 + T5 fp16, about 32 GB RAM); below 48 GB RAM it falls back to the compressed Q4 files.
- Start with graphics, before the race creator screen and before the rules side.
- Local, open-source tools only (no cloud image or 3D services).
- Base the first race on the existing Sea Creatures / Marsh Folk art (Mermaid, Kraken, Sea Serpent, Lizard Man).

## How the game stores unit art (checked in code and in `assets-v1.galleanpack`)
- One pack file: `GALLEANPACK` magic, format 27, a 32-byte header, then a JSON manifest (`Gallean.Assets/AssetManifest.cs`): 2,190 sprites, 11,258 animations, 7,128 sounds. Images are WebP blobs.
- The installed pack is the "enhanced" one: frames are 4x the original resolution (`PixelScale` 4) and each battle frame has a **Normal** map layer (`AssetSpriteLayerType` Normal / Depth / Albedo) that the client uses for lighting.
- **Overlay packs already work:** `AssetProvider.PackLoader.SelectPacks` loads one base pack plus every pack whose manifest says `Sparse: true`, ordered by date. A new race can ship as its own small sparse pack; the 4 GB base pack stays untouched. `AssetPack.Writer` already exists to write packs.
- Per unit (unit ID `g000uuXXXX`), measured on the Mermaid `g000uu5126`:
  - battle: `battle-unit/<id>/{idle,attack,hit}/{attacker,defender}` = 14 + 35 + 12 frames, two facings -> 122 frames, plus the same again as `battle-unit-shadow` and (some units) `battle-unit-aura`;
  - world map: `stack-unit/<id>/{move,stop}/0..7` (8 directions) = 8 x (12 + 16) = 224 frames, plus `stack-unit-shadow` (leaders only);
  - stills: `unit-face` (140x170), `unit-portrait` (260x284), `unit-event-portrait` (700x900), painted.
  - So one leader is roughly 350 animated frames (700 with shadows) and 3 paintings. A soldier has no world-map frames: ~120 battle frames + stills.
- Style: the battle and map frames are **pre-rendered 3D** (3D models rendered from fixed cameras, then dark painterly textures). Faces and portraits are **hand-painted**. That matches the plan "2D design -> 3D model -> render frames".

## Pipeline (all local)
1. **Concept image (2D):** a local image model (FLUX.1 / SDXL in ComfyUI), with existing unit portraits as style references (IP-Adapter or a small LoRA trained on the game's portraits). Gives the front/side concept and later the face/portrait paintings.
2. **Image -> 3D model:** Hunyuan3D-2.1 (shape + texture) or TRELLIS. Output: a textured mesh, usually needs cleanup in Blender.
3. **Rigging:** UniRig (automatic skeleton + skin weights) or Blender Rigify by hand.
4. **Animation:** idle / attack / hit (battle) and walk / stand (map). Hand-keyed in Blender, or retargeted from existing open motion sets. Biggest manual part.
5. **Rendering:** a Blender Python script with the game's cameras: battle camera for attacker/defender facings, isometric camera turned in 8 steps for the map. Renders colour, shadow pass and a normal pass (the game wants Normal layers) at the same frame counts, offsets and anchor points as existing units.
6. **Packing:** a small tool on top of `AssetPack.Writer` writes a sparse pack with the new IDs; plus `Gunits` / text rows for the new units.

## Hardware
- This server: 8 CPU cores, 15 GB RAM, **no GPU**. Fine for steps 5 and 6 (Blender renders on CPU) and for the packing tool.
- GPU needs (from the projects' READMEs):
  - Hunyuan3D-2.1: ~10 GB VRAM shape only, ~21 GB with texture, 29 GB both in one go.
  - TRELLIS: 16 GB+ (users report OOM on 12 GB).
  - FLUX: 12 GB comfortable, 8 GB with quantised (GGUF) weights; SDXL: 8 GB.
  - UniRig: a CUDA GPU (exact figure not checked yet).
- CPU only: image generation works but slowly (minutes per image); image-to-3D models with texture are not practical on CPU; rigging models expect CUDA.
- Spare GTX 970 (4 GB) and GTX 750 Ti (2 GB): too little VRAM, and Maxwell cards are dropping out of current PyTorch CUDA builds. Not usable for steps 1-3.
- Realistic minimum: a 16 GB card (RTX 4060 Ti 16 GB / 5060 Ti 16 GB): concepts, TRELLIS, Hunyuan shape, texture in low-VRAM mode. Comfortable: a 24 GB card (used RTX 3090): everything including Hunyuan texture. On XCP-ng the card goes to a Linux VM by PCI passthrough.

## Phases (rough sizes)
1. ~~**Asset tools, no screen (small, CPU):** extract a unit's frames + normals + stills from the pack to PNG folders with a JSON of metadata; write a sparse pack back from such a folder. Proof: repack the Mermaid as a fake new unit ID and see it in the battle sandbox. This phase has no GPU need; its visible result is that sandbox check.~~ Done, see below.
2. **Render rig (medium, CPU):** Blender script that reproduces the game's battle and map cameras, lighting and frame layout; validate by rendering any free 3D model and comparing it side by side with a real unit in the game.
3. **First unit (large, needs a GPU):** concept -> mesh -> rig -> 3 battle animations -> render -> pack, one soldier first (battle only, ~120 frames + 3 stills).
4. **Leader + map sprites (medium):** add walk/stand and 8 directions.
5. **Rest of the race:** soldier lines, capital art, buildings, land tiles (separate spec when we get there).

## Phase 1 — done (commit 70a13194, branch upgrade/race-art)
- `tools/RaceArt/` (Python stdlib, run with `python3 -I`): `galleanpack.py` (reader + writer for format 27, SHA-256 blob dedupe like `AssetPack.Writer`, WebP size reader), `extract_unit.py <pack> <unit id> <dir>` (all stills, animations, frames and Normal/Depth/Albedo layers as WebP + `unit.json`), `build_pack.py <out> <dir>[=<target id>] ...` (sparse pack; re-reads pixel sizes from the WebP files and checks the aspect ratio against the logical size, so edited images can be dropped in).
- Tests: Mermaid `g000uu5126` extracted (3 stills, 46 animations, 762 frames incl. shadows/auras) and repacked as `g000uu0001`: all 762 frames byte-identical with identical metadata to the base pack.
- Real client check (build merge-0171, base pack + overlay in `~/.local/share/GalleanUpgrade/Assets/`): Mermaid art packed onto the Pegasus Knight (`g000uu0019`). Battle sandbox leader list shows the Mermaid face for the Pegasus Knight, and a watched battle draws the Mermaid's battle animation in its place. No game code change needed; the overlay replaces by asset ID.
- Known limits: no tool yet for new unit IDs (needs Gunits/text rows, part of the race creator); world-map sprites only matter for leaders.

## Open questions
- ~~A. GPU~~: the user chose to **rent hourly** (open-source tools still, rented machine only for the GPU steps). Prices read 2026-11-27 from price trackers: Vast.ai RTX 3090 from ~$0.09-0.20/h, RTX 4090 ~$0.27/h; RunPod Community Cloud RTX 4090 $0.34/h (Secure Cloud $0.89/h). Both bill per second, give SSH and have a CLI/API, so the agent can start a box, run a job and stop it. Salad (~$0.09-0.33/h) is batch containers without a normal SSH box; Hetzner GEX is monthly dedicated, not hourly. Pick: Vast.ai for price, RunPod for reliability; template image with ComfyUI + Hunyuan3D/TRELLIS + Blender, models on a persistent volume so start-up takes minutes.
- B. Faithful look vs new look: match the original dark painted style closely (recommended, the units must sit next to existing ones), or allow a fresher style?
- C. First unit: a new soldier made from scratch, or a re-skin/re-pose of the Mermaid to prove the pipeline end-to-end faster? (Recommend the re-skin first, then from scratch.)
- D. Animation source: hand-keyed in Blender by us, or retargeted motion sets? (Recommend retargeting for walk/idle, hand-keyed attacks.)
- E. Can phase 1 start now on this server (no GPU needed)?

## First unit — progress (Tide Warden, branch upgrade/race-art)
- GPU box: Vast.ai, RTX 4090 48 GB, 150 GB disk, ComfyUI template. Setup scripts and job scripts in `tools/RaceArt/gpu/` (setup.sh, setup_h3d.sh, setup_unirig.sh; gen.py FLUX concepts, to3d.py Hunyuan3D, preview.py turntable, animate.py animation + battle render, warden1_bones.json).
- Timings: 4 FLUX-schnell concepts 20 s; Hunyuan3D-2.1 shape + PBR texture ~220 s (peak 25 GB VRAM); UniRig skeleton + skin ~2 min; 96 battle frames (idle 16, attack 24, hit 8, both sides) ~8 min in Cycles.
- animate.py writes motion in world axes (converted per bone, so UniRig's bone roll doesn't matter), makes the weapon rigid (weapon bones merged into the hand bone, plus every vertex near the weapon line captured, because the automatic skin gave the lower shaft to the legs), renders attackers from the front and defenders from behind like the original frames.
- `tools/RaceArt/pack_render.py` packs the frames onto a unit: the foot goes on the game's anchor (bottom centre of the animation box, `SpriteAtlasSource.CreateAnchoredTransform`), the old unit's shadow/aura animations are blanked, portrait and face come from the concept.
- Real client check (merge-0171 build, overlay on the Pegasus Knight g000uu0019): the Tide Warden stands, attacks and gets hit in the battle sandbox; the leader grid shows the new face.
- Still to do: figure ~1.5x bigger; a ground shadow; Normal layer (lighting); event portrait (the big battle portrait still shows the Pegasus Knight); animation polish; a real unit ID instead of replacing the Pegasus Knight.

## Tools without a GPU (tools/RaceArt)
- `bonemap.py <rigged.glb> [--expect map.json]`: works out hips, spine, chest, head, arms (weapon arm = the longer chain), legs, weapon bones and hand from the UniRig skeleton (reads the glTF skin directly, stdlib only). Reproduces the hand-made Tide Warden map exactly. Rules: legs = the two lowest-reaching 3+ joint chains; spine walks up from the hips to the joint where two chains spread sideways (arms may start at the centre); head = the remaining highest chain.
- `check_frames.py <render dir>` (Pillow): flags DETACHED pieces, JUMP (a frame that doesn't sit between its neighbours), STRETCH (beyond the idle silhouette; attacks may reach 60 % of the height sideways), SHADOW missing / not under the feet. On the old renders: finds the foot-level shaft debris of render 4, and a piece of the foot travelling with the trident butt in the shipped render (defender attack frame 9), which the eye review missed; rig_fix.py now never takes foot vertices for the shaft butt (fix needs the next GPU render). Doesn't see a bending weapon (silhouette-level only); rig_fix's rigid weapon object makes that impossible now.
- `add_unit.py <repo> <unit.json>`: new unit from a settings file (clone row, stats from another unit, own attack, texts in all languages). Reproduces the Tide Warden data commit row for row.
- `make_unit.py <unit.json> [--from/--to STAGE] [--pick N] [--accept] [--dry-run]`: the whole unit in one command (concept, model, rig + bonemap, rigfix, render, check, pictures, pack, data). GPU stages run over SSH (`VAST_SSH="-p <port> root@<host>"`); it stops after the concepts for a person to pick one, and on any check_frames flag. Tested: dry run of the GPU stages (commands only, no GPU available), and the real local stages check -> data on a checkout from before the Tide Warden existed, using the shipped frames: pictures, pack and unit data written, Entities tests pass (42) with the language counts updated by the script. The GPU stages haven't run through this script yet; first real run on the next box.
- First real make_unit.py run (no GPU: `LOCAL_BOX=<dir>` runs the Blender stages on this server's CPU in the gallean-deb12:test container, about 4 s a frame, 10 min for all 96 frames with shadows; AI stages reused from the saved Tide Warden model). Found and fixed on the way: (1) check_frames stopped the run on a claw of the foot that the lower-shaft tracking had grabbed (it floated with the trident): rig_fix now keeps only weapon pieces along the traced shaft and stops growing below the shaft's end; (2) eye review found the mirrored-camera variant wrong (generated models face about 30 degrees off -Y, so a mirrored camera isn't a flip, and the foot bones don't give the facing reliably): animate.py renders the old camera angles with mirrored lights and make_unit.py flips the frames, exactly the setup checked in the game. check_frames can't judge facing: confirm the thrust points at the enemy by eye for every new unit.
- Compressed FLUX on the CPU, measured (Q4_0 + T5 Q4_K, stable-diffusion.cpp, 8 threads, 832x1216, 4 steps): 525 s per image (sampling 485 s, VAE decode 36 s), about 10 GB RAM. Quality next to full FLUX on the same prompt: full body, clean anatomy and the same painted style, usable as a concept for the 3D step. So a set of four takes about 35 minutes on the CPU against 20 s on the rented GPU. `make_unit.py` uses it for the concept stage when `LOCAL_BOX` is set.
- Full FLUX on the CPU, measured after the upgrade to 16 cores / 62 GB (bf16 safetensors + T5 fp16, 832x1216, 4 steps): 344 s per image (sampling 306 s = about 77 s a step, VAE 30 s), about 32 GB RAM, all 16 cores busy. Same seed next to the compressed Q4 render: same figure and pose, slightly cleaner face and armour details, not a dramatic difference. A set of four is about 23 minutes. The 8 to 16 core step made sampling scale as expected for a compute-bound model.
- FLUX 3 Image Klein tried on the CPU (2026-11-29; gated on Hugging Face: the user accepted the FLUX Kommunity License, token in `~/hftoken.txt`; weights in `~/.hermes/tools/sdcpp/models/flux3`, Qwen3-VL text encoder merged into one file with `tools/RaceArt/merge_safetensors.py` because sd-cli's `--llm` takes a single file). Command: `sd-cli --diffusion-model flux3/model.safetensors --llm flux3/qwen3vl.safetensors --vae flux3/ae.safetensors --cfg-scale 1 --steps 16 [-r ref.png ...]`. Measured at 832x1216 on 16 cores: text only 654 s (38 s a step); with three original event portraits as references (`-r`) 3,253 s, five times slower because every reference adds image tokens. Quality: text only already follows the prompt much better than FLUX.1 schnell (coral trident, shell shield, kelp, less cartoonish). With the references it takes over the Merman's teal-and-bronze armour and ornament, closer to the game, but still a clean concept-art finish rather than the dark painted portrait look. Not the default yet: the user decides.
- Choosing reference pictures: `tools/RaceArt/refs.py` (Pillow). `search <words>` finds units by name in any language; `sheet <out.png> <IDs or words>` makes a numbered contact sheet of their battle portraits (the picture inside the frame) for the user to choose from in chat; `pick <refs dir> <numbers or IDs>` saves the chosen ones at half size (192x248, fewer image tokens); `list <refs dir>`. `gen_flux3.sh <out> <seed> <w> <h> "<prompt>" [count] [refs dir]` generates FLUX 3 concepts with them; in `make_unit.py` put `"refs": [IDs]` in unit.json (local mode).
