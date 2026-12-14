"""Pack rendered battle frames (from the Blender render script) onto a unit as a sparse pack.

usage: python3 -I pack_render.py <render dir> <unit id> <out.galleanpack> <ffmpeg> [--base <base pack>]
         [--portrait <png>] [--face <png>]

<render dir> holds frames.json and <side>/<anim>/<NNN>.png (side attacker/defender, anim idle/attack/hit).
PNGs are converted to lossless WebP with ffmpeg. The frame's foot point goes on the game's anchor
(bottom centre of the animation box); see SpriteAtlasSource.CreateAnchoredTransform.
With --base, every battle-unit-shadow / -aura animation not rendered (<anim>_shadow dirs) the base pack has for the unit is replaced
by empty frames, so the old unit's shadow doesn't show under the new one.
No Normal layer is written yet.
"""
import argparse
import json
import os
import subprocess
import sys
import tempfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from galleanpack import PackReader, PackWriter, webp_size  # noqa: E402

ANCHOR_X, ANCHOR_Y = 400, 517   # canvas point of the foot (any value works; matches original units)


def to_webp(ffmpeg, png, size=None):
    with tempfile.NamedTemporaryFile(suffix=".webp") as tmp:
        vf = ["-vf", f"scale={size[0]}:{size[1]}:flags=lanczos"] if size else []
        subprocess.run([ffmpeg, "-y", "-loglevel", "error", "-i", png, *vf, "-c:v", "libwebp", "-lossless", "1",
                        "-compression_level", "4", tmp.name], check=True)
        return open(tmp.name, "rb").read()


def empty_webp(ffmpeg):
    with tempfile.NamedTemporaryFile(suffix=".png") as png:
        subprocess.run([ffmpeg, "-y", "-loglevel", "error", "-f", "lavfi", "-i", "color=c=black@0.0:s=1x1,format=rgba",
                        "-frames:v", "1", png.name], check=True)
        return to_webp(ffmpeg, png.name)


def main():
    p = argparse.ArgumentParser()
    p.add_argument("render")
    p.add_argument("unit")
    p.add_argument("out")
    p.add_argument("ffmpeg")
    p.add_argument("--base")
    p.add_argument("--portrait")
    p.add_argument("--face")
    p.add_argument("--event-portrait")
    p.add_argument("--clone-from", help="new unit: copy this unit's sounds and battle-effect-attack animations "
                                        "(heal sparkle on the target, hit effects) from --base under the new ID")
    a = p.parse_args()
    unit = a.unit.lower()
    info = json.load(open(os.path.join(a.render, "frames.json")))
    cw, ch = info["canvas"]
    foot = info["foot_from_bottom"]
    anim_box = {"Width": cw, "Height": ch - foot, "OffsetX": ANCHOR_X - cw // 2, "OffsetY": ANCHOR_Y - (ch - foot)}
    writer = PackWriter(a.out, sparse=True)
    counts = {}
    shadowed = set()
    for side in ("attacker", "defender"):
        for anim, count in info["anims"].items():
            frames = []
            for i in range(count):
                data = to_webp(a.ffmpeg, os.path.join(a.render, side, anim, f"{i:03d}.png"))
                pw, ph = webp_size(data)
                frames.append({"Metadata": {"Width": cw, "Height": ch, "PixelWidth": pw, "PixelHeight": ph,
                                            "OffsetX": anim_box["OffsetX"], "OffsetY": anim_box["OffsetY"],
                                            "Additive": False}, "data": data})
            trigger = info["trigger"].get(anim)
            meta = dict(anim_box, FrameCount=count, TriggerFrame=trigger, SecondTriggerFrame=0 if trigger else None)
            writer.add_animation(f"battle-unit/{unit}/{anim}/{side}", meta, frames, [])
            counts[(anim, side)] = count
            print(f"battle-unit/{unit}/{anim}/{side}: {count} frames")
            shadow_dir = os.path.join(a.render, side, f"{anim}_shadow")
            if os.path.isdir(shadow_dir) and len(os.listdir(shadow_dir)) >= count:
                shadows = []
                for i in range(count):
                    data = to_webp(a.ffmpeg, os.path.join(shadow_dir, f"{i:03d}.png"))
                    pw, ph = webp_size(data)
                    shadows.append({"Metadata": {"Width": cw, "Height": ch, "PixelWidth": pw, "PixelHeight": ph,
                                                 "OffsetX": anim_box["OffsetX"], "OffsetY": anim_box["OffsetY"],
                                                 "Additive": False}, "data": data})
                smeta = dict(anim_box, FrameCount=count, TriggerFrame=None, SecondTriggerFrame=None)
                writer.add_animation(f"battle-unit-shadow/{unit}/{anim}/{side}", smeta, shadows, [])
                shadowed.add((anim, side))
                print(f"battle-unit-shadow/{unit}/{anim}/{side}: {count} frames")

    if a.base:
        blank = empty_webp(a.ffmpeg)
        base = PackReader(a.base)
        source = (a.clone_from or unit).lower()
        if a.clone_from:
            for sound in base.manifest["Sounds"]:
                parts = sound["Id"].split("/")
                if len(parts) > 1 and parts[1].lower() == source:
                    parts[1] = unit
                    data = base.blob(sound["Offset"], sound["Length"])
                    offset, length = writer._blob(data)
                    writer.sounds.append({"Id": "/".join(parts), "Metadata": sound["Metadata"],
                                          "Offset": offset, "Length": length})
            print(f"sounds copied from {source}: {len(writer.sounds)}")
            effects = 0
            for anim in base.manifest["Animations"]:
                parts = anim["Id"].split("/")
                if parts[0] == "battle-effect-attack" and parts[1].lower() == source:
                    frames = [{"Metadata": f["Metadata"], "data": base.blob(f["Offset"], f["Length"]),
                               "Layers": [dict(layer, data=base.blob(layer["Offset"], layer["Length"]))
                                          for layer in f.get("Layers", [])]} for f in anim["Frames"]]
                    writer.add_animation("/".join([parts[0], unit] + parts[2:]), anim["Metadata"], frames,
                                         anim["Transforms"])
                    effects += 1
            print(f"battle-effect-attack animations copied from {source}: {effects}")
        for anim in base.manifest["Animations"]:
            parts = anim["Id"].split("/")
            if parts[0] in ("battle-unit-shadow", "battle-unit-aura") and parts[1].lower() == source \
                    and not (parts[0] == "battle-unit-shadow" and (parts[2], parts[3]) in shadowed):
                count = counts.get((parts[2], parts[3]), anim["Metadata"]["FrameCount"])
                md = {"Width": 1, "Height": 1, "PixelWidth": 1, "PixelHeight": 1, "OffsetX": ANCHOR_X, "OffsetY": ANCHOR_Y,
                      "Additive": False}
                meta = {"FrameCount": count, "Width": 1, "Height": 1, "OffsetX": ANCHOR_X, "OffsetY": ANCHOR_Y,
                        "TriggerFrame": None, "SecondTriggerFrame": None}
                anim_id = "/".join([parts[0], unit] + parts[2:])
                writer.add_animation(anim_id, meta, [{"Metadata": md, "data": blank}] * count, anim["Transforms"])
                print(f"{anim['Id']}: blanked")

    for kind, path, size in (("unit-portrait", a.portrait, (130, 142)), ("unit-face", a.face, (70, 85)),
                             ("unit-event-portrait", a.event_portrait, (350, 450))):
        if path:
            data = to_webp(a.ffmpeg, path, (size[0] * 2, size[1] * 2))
            writer.add_sprite(f"{kind}/{unit}", {"Width": size[0], "Height": size[1], "PixelWidth": size[0] * 2,
                                                 "PixelHeight": size[1] * 2, "OffsetX": 0, "OffsetY": 0,
                                                 "Additive": False}, data, [])
            print(f"{kind}/{unit}")
    writer.complete()
    print(f"wrote {a.out} ({os.path.getsize(a.out)} bytes)")


if __name__ == "__main__":
    main()
