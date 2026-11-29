"""One command per unit: concept -> 3D model -> rig -> battle frames -> checks -> pictures -> pack -> game data.

usage: python3 -I make_unit.py <unit.json> [--from STAGE] [--to STAGE] [--pick N] [--accept] [--dry-run]

Stages (in order): concept, model, rig, rigfix, render, check, pictures, pack, data
  concept  FLUX concepts on the GPU box (4 images); stops so a person can choose one (--pick N, 1-4)
  model    Hunyuan3D-2.1: chosen concept -> textured mesh (+ cutout.png used for the pictures)
  rig      UniRig skeleton + skin; bone map worked out locally by bonemap.py
  rigfix   rig_fix.py: weapon cut off as a rigid object on the hand, body heat-weighted
  render   animate.py: idle/attack/hit, attacker + defender, ground shadow pass; frames pulled back
  check    check_frames.py; stops on any flag unless --accept
  pictures portraits.py: face, round portrait, framed event portrait (layout from `template_unit`)
  pack     pack_render.py -> <repo>/assets/packs/<pack>.galleanpack
  data     add_unit.py into <repo>, LanguageDatabaseLoaderTests text counts +2 per language

unit.json = add_unit.py's settings plus:
  "work": "~/work/gallean-tools/art/units/tide-warden",   local folder for everything this unit makes
  "repo": "~/work/Gallean-tidewarden",                      game repo the data and pack go into
  "pack": "tide-warden",                                    pack file name
  "prompt": "...", "seed": 11,                              FLUX prompt (never name the game: it paints a logo)
  "template_unit": "g000uu5028",                            original unit whose pictures give the layout
  "weapon": {"weapon_radius": 0.035}                        optional rig_fix tuning, merged into the bone map
  "refs": ["g000uu5028", "g000uu5126"]                     optional: game pictures guiding FLUX 3 concepts (refs.py)
  "concept_model": "flux3"                                  optional: FLUX 3 without references
Without a GPU box: LOCAL_BOX=<dir> runs the Blender stages (rigfix, render) on this machine's CPU in the
gallean-deb12:test container with <dir> as /workspace (Blender from ~/.hermes/tools/blender-*); the AI stages
(concept, model, rig) need the GPU box, so their outputs must already be in <dir>/units/<pack>/.
The GPU box: env VAST_SSH="-p <port> root@<host>" (the proxy line works when the direct port is down),
key ~/.ssh/vastai_ed25519, box set up with tools/RaceArt/gpu/setup*.sh, scripts copied to /workspace.
Local needs: ffmpeg (FFMPEG env or the Hermes copy), a Python with Pillow (PILLOW_PYTHON env).
"""
import glob
import json
import os
import re
import shlex
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
STAGES = ["concept", "model", "rig", "rigfix", "render", "check", "pictures", "pack", "data"]
BASE_PACK = os.path.expanduser(os.environ.get("BASE_PACK", "~/work/gallean-assets/assets-v1.galleanpack"))
KEY = os.path.expanduser("~/.ssh/vastai_ed25519")
W = "/workspace"


def find(pattern):
    hits = sorted(glob.glob(os.path.expanduser(pattern), recursive=True))
    return hits[0] if hits else None


FFMPEG = os.environ.get("FFMPEG") or find("~/.hermes/tools/ffmpeg-*/**/ffmpeg")
PILLOW = os.environ.get("PILLOW_PYTHON") or find("~/.hermes/installs/*/environments/*/venv/bin/python")


class Run:
    def __init__(self, dry):
        self.dry = dry
        self.ssh = shlex.split(os.environ.get("VAST_SSH", ""))
        self.box = os.path.expanduser(os.environ.get("LOCAL_BOX", "")) or None
        self.blender = find("~/.hermes/tools/blender-*-linux-x64")

    def mapped(self, path):
        return path.replace(W, self.box, 1) if self.box and path.startswith(W) else path

    def local(self, *cmd, ok=(0,)):
        print("  $", " ".join(shlex.quote(str(c)) for c in cmd), flush=True)
        if self.dry:
            return 0
        code = subprocess.run([str(c) for c in cmd]).returncode
        if code not in ok:
            sys.exit(f"failed ({code}): {cmd[0]}")
        return code

    def _target(self):
        if not self.ssh:
            sys.exit('set VAST_SSH, e.g. VAST_SSH="-p 25919 root@ssh6.vast.ai"')
        port = self.ssh[self.ssh.index("-p") + 1] if "-p" in self.ssh else "22"
        return port, self.ssh[-1]

    def remote(self, command, gpu_only=False):
        if self.box:
            if gpu_only:
                sys.exit("this stage needs the GPU box (AI models); put its outputs into LOCAL_BOX or set VAST_SSH")
            return self.local("docker", "run", "--rm", "-v", f"{self.box}:{W}", "-v", f"{self.blender}:/blender:ro",
                              "gallean-deb12:test", "bash", "-c", f"ln -sf /blender/blender /usr/local/bin/blender; {command}")
        port, host = self._target()
        return self.local("ssh", "-i", KEY, "-o", "BatchMode=yes", "-o", "ConnectTimeout=20", "-p", port, host, command)

    def push(self, src, dst):
        if self.box:
            os.makedirs(os.path.dirname(self.mapped(dst)), exist_ok=True)
            return self.local("cp", src, self.mapped(dst))
        port, host = self._target()
        return self.local("scp", "-q", "-i", KEY, "-P", port, src, f"{host}:{dst}")

    def pull(self, src, dst, recursive=False):
        if self.box:
            hits = glob.glob(self.mapped(src)) or [self.mapped(src)]
            return self.local("cp", *(["-r"] if recursive else []), *hits, dst)
        port, host = self._target()
        return self.local("scp", "-q", *(["-r"] if recursive else []), "-i", KEY, "-P", port, f"{host}:{src}", dst)


def main():
    args = sys.argv[1:]
    if not args:
        sys.exit(__doc__)
    spec_path = args[0]
    spec = json.load(open(spec_path, encoding="utf-8"))
    opt = lambda name, default=None: args[args.index(name) + 1] if name in args else default  # noqa: E731
    first, last = STAGES.index(opt("--from", "concept")), STAGES.index(opt("--to", "data"))
    run = Run("--dry-run" in args)
    work = os.path.expanduser(spec["work"])
    repo = os.path.expanduser(spec["repo"])
    name = spec["pack"]
    rw = f"{W}/units/{name}"                   # remote work folder
    os.makedirs(work, exist_ok=True)

    for stage in STAGES[first:last + 1]:
        print(f"== {stage}", flush=True)
        if stage == "concept" and run.box:
            # the user's rule: local concepts use compressed FLUX on the CPU (about 9 min per 832x1216 image)
            os.makedirs(f"{work}/concepts", exist_ok=True)
            if spec.get("refs") or spec.get("concept_model") == "flux3":
                # FLUX 3 Image Klein, guided by the chosen game pictures ("refs": unit IDs, see refs.py)
                refs = f"{work}/refs"
                if spec.get("refs"):
                    run.local(PILLOW, "-I", f"{HERE}/refs.py", "pick", refs, *spec["refs"])
                run.local(f"{HERE}/gen_flux3.sh", f"{work}/concepts", spec.get("seed", 1), 832, 1216, spec["prompt"],
                          spec.get("concepts", 4), *([refs] if spec.get("refs") else []))
            else:
                run.local(f"{HERE}/gen_cpu.sh", f"{work}/concepts", spec.get("seed", 1), 832, 1216, spec["prompt"],
                          spec.get("concepts", 4))
            if not opt("--pick"):
                print(f"choose a concept in {work}/concepts, then rerun with --from model --pick N "
                      "(the model stage needs the GPU box)")
                return
        elif stage == "concept":
            run.remote(f"mkdir -p {rw}/concepts && cd {W} && python3 gen.py {rw}/concepts {spec.get('seed', 1)} 832 1216 "
                       f"{shlex.quote(spec['prompt'])} 4", gpu_only=True)
            os.makedirs(f"{work}/concepts", exist_ok=True)
            run.pull(f"{rw}/concepts/*.png", f"{work}/concepts/")
            if not opt("--pick"):
                print(f"choose a concept in {work}/concepts, then rerun with --from model --pick N")
                return
        elif stage == "model":
            pick = int(opt("--pick", "1"))
            run.remote(f"cd {rw}/concepts && ln -sf \"$(ls *.png | sed -n {pick}p)\" ../concept.png && "
                       f"cd {W}/Hunyuan3D-2.1 && HY3DGEN_MODELS={W}/hf /venv/h3d/bin/python to3d.py {rw}/concept.png {rw}/model", gpu_only=True)
            run.pull(f"{rw}/model/cutout.png", f"{work}/cutout.png")
        elif stage == "rig":
            if not (run.box and os.path.exists(run.mapped(f"{rw}/model/rigged.glb"))):
                run.remote(f"cd {W}/UniRig && . /venv/unirig/bin/activate && M={rw}/model && "
                           "bash launch/inference/generate_skeleton.sh --input $M/textured.obj --output $M/skel.fbx && "
                       "bash launch/inference/generate_skin.sh --input $M/skel.fbx --output $M/skin.fbx && "
                       "bash launch/inference/merge.sh --source $M/skin.fbx --target $M/textured.obj --output $M/rigged.glb", gpu_only=True)
            run.pull(f"{rw}/model/rigged.glb", f"{work}/rigged.glb")
            print("  $ bonemap.py", f"{work}/rigged.glb", ">", f"{work}/bones.json")
            if not run.dry:
                out = subprocess.run([sys.executable, "-I", f"{HERE}/bonemap.py", f"{work}/rigged.glb"],
                                     capture_output=True, text=True, check=True).stdout
                bones = json.loads(out)
                bones.update(spec.get("weapon", {}))
                json.dump(bones, open(f"{work}/bones.json", "w"), indent=1)
                json.dump(dict(bones, prepared=True), open(f"{work}/bones2.json", "w"), indent=1)
            run.push(f"{work}/bones.json", f"{rw}/bones.json")
            run.push(f"{work}/bones2.json", f"{rw}/bones2.json")
        elif stage == "rigfix":
            run.remote(f"cd {W} && blender -b -P rig_fix.py -- {rw}/model/rigged.glb {rw}/model/rigged2.glb {rw}/bones.json "
                       "2>&1 | grep -E 'tracked|butt|weapon faces|heat|rror'")
        elif stage == "render":
            run.remote(f"cd {W} && rm -rf {rw}/frames && blender -b -P animate.py -- {rw}/model/rigged2.glb {rw}/frames "
                       f"{rw}/bones2.json 2>&1 | grep -E '^rendered|rror'")
            run.local("rm", "-rf", f"{work}/frames")
            run.pull(f"{rw}/frames", f"{work}/frames", recursive=True)
            # animate.py renders mirrored (the setup checked in the game) and leaves the flip to us
            if not run.dry and json.load(open(f"{work}/frames/frames.json")).get("mirror"):
                pngs = glob.glob(f"{work}/frames/*/*/*.png")
                print(f"  # flipping {len(pngs)} frames horizontally")
                flip = (f'{shlex.quote(FFMPEG)} -y -loglevel error -i "$0" -vf hflip "$0.flip.png" && mv "$0.flip.png" "$0"')
                subprocess.run(["xargs", "-0", "-P", str(os.cpu_count() or 4), "-n", "1", "sh", "-c", flip],
                               input="\0".join(pngs).encode(), check=True)
        elif stage == "check":
            code = run.local(PILLOW, "-I", f"{HERE}/check_frames.py", f"{work}/frames", ok=(0, 1))
            if code and "--accept" not in args:
                sys.exit("frames flagged: fix and re-render, or look at them and rerun with --from check --accept")
        elif stage == "pictures":
            template = f"{work}/template"
            run.local(sys.executable, "-I", f"{HERE}/extract_unit.py", BASE_PACK, spec["template_unit"], template)
            run.local(PILLOW, "-I", f"{HERE}/portraits.py", f"{work}/cutout.png", template, f"{work}/pictures")
        elif stage == "pack":
            out = f"{repo}/assets/packs/{name}.galleanpack"
            os.makedirs(os.path.dirname(out), exist_ok=True)
            run.local(sys.executable, "-I", f"{HERE}/pack_render.py", f"{work}/frames", spec["id"], out, FFMPEG,
                      "--base", BASE_PACK, "--clone-from", spec["clone"], "--portrait", f"{work}/pictures/portrait.png",
                      "--face", f"{work}/pictures/face.png", "--event-portrait", f"{work}/pictures/event.png")
        elif stage == "data":
            run.local(sys.executable, "-I", f"{HERE}/add_unit.py", repo, spec_path)
            test = f"{repo}/src/Gallean.Entities.Tests/LanguageDatabaseLoaderTests.cs"
            print("  # LanguageDatabaseLoaderTests: TextGlobals +2 per language")
            if not run.dry:
                s = open(test, encoding="utf-8", newline="").read()
                s = re.sub(r'(\[TestCase\("[a-z]{2}", )(\d+)', lambda m: m.group(1) + str(int(m.group(2)) + 2), s)
                open(test, "w", encoding="utf-8", newline="").write(s)
    print("done; build, run the tests and check the unit in the battle sandbox")


if __name__ == "__main__":
    main()
