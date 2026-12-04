"""Build the sparse all-resource level pack (docs/mine-level-art.md): gold mine levels + mana source levels.

usage: python3 -I tools/MineArt/make_resource_levels_pack.py <gold png dir> <mana art dir> <base pack> <out pack>
           [--ffmpeg <ffmpeg>] [--pil <dir holding the PIL package>] [--quality 90]

Shipped as assets/packs/resource-levels.galleanpack. Sources on the build host:
  <gold png dir>  ~/Pictures/gallean/mine-levels-final/ (level1..5.png, upgrading-<N>-to-<N+1>.png; 1 frame each)
  <mana art dir>  ~/work/gallean-tools/art/mana/ (rune/v2/anim1..5, <death|infernal|life|grove>/esr/anim1..5;
                  RGBA PNG frames 00.png.. at 4x the game's logical size)
  <base pack>     ~/work/gallean-assets/assets-v1.galleanpack (read for each mana source's crystal/<type> frames,
                  so the new levels stand on the tile where today's sprite stands)

Gold: lossless WebP, logical size = pixels / 4, anchor OffsetX = -(w/2), OffsetY = -(h - 13) (like the original
47x42 crystal/gold at -24/-29), exactly as tools/MineArt/make_mine_levels_pack.py did.
Mana (crystal/<type>/<level>, no upgrading sprites: the client draws the growth effect): every level's frames get
their faint alpha noise (alpha < 10, a haze over the whole canvas in the source frames) cleared, are cropped to the
union of their opaque pixels, padded to a multiple of 4 and stored as lossy WebP (alpha kept) at full resolution:
--mana-scale 4 (default) keeps the 4x frames as they are (PixelScale 4, pack ~50 MB), so later upscaling work can
reuse them; --mana-scale 2 halves them to today's crystal/<type> pixel density (~17 MB pack).
Anchor: the lowest opaque row of the new level sits on the lowest opaque row of today's sprite, and the horizontal
centre of the opaque area on today's opaque centre. Same frame count as today's animation (same timing).
"""
import argparse
import json
import os
import struct
import subprocess
import sys
import tempfile

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "RaceArt"))
import galleanpack as gp  # noqa: E402

MOSR = {"Type": "b3d1f5a7-6c24-4e93-8f70-2a5c9de41b68", "Scale": 1}
REFINE = {"Type": "2ed23ad3-f09c-477f-b3e3-0ce3bb53bbe6", "Scale": 2}
SCALE = 4
LEVELS = 5
ALPHA = 128
NOISE_ALPHA = 10
MANA = [("rune-mana", "rune/v2"), ("death-mana", "death/esr"), ("infernal-mana", "infernal/esr"),
        ("life-mana", "life/esr"), ("grove-mana", "grove/esr")]


def png_size(path):
    with open(path, "rb") as f:
        head = f.read(26)
    if head[:8] != b"\x89PNG\r\n\x1a\n":
        raise SystemExit(f"{path}: not a PNG")
    w, h = struct.unpack(">II", head[16:24])
    if head[25] != 6:
        raise SystemExit(f"{path}: must be RGBA (colour type 6)")
    return w, h


def encode(ffmpeg, png, quality):
    fd, out = tempfile.mkstemp(suffix=".webp")
    os.close(fd)
    codec = ["-lossless", "1"] if quality is None else ["-quality", str(quality), "-pix_fmt", "yuva420p"]
    try:
        subprocess.run([ffmpeg, "-y", "-loglevel", "error", "-i", png, "-c:v", "libwebp", *codec, out], check=True)
        with open(out, "rb") as f:
            data = f.read()
    finally:
        os.remove(out)
    if gp.webp_size(data) is None:
        raise SystemExit(f"{png}: ffmpeg wrote no WebP")
    return data


def gold(args, writer):
    def sources():
        for level in range(1, LEVELS + 1):
            yield f"crystal/gold/{level}", os.path.join(args.gold, f"level{level}.png")
        for level in range(1, LEVELS):
            yield f"crystal/gold/{level}/upgrading", os.path.join(args.gold, f"upgrading-{level}-to-{level + 1}.png")

    for asset_id, png in sources():
        w, h = png_size(png)
        if w % SCALE or h % SCALE:
            raise SystemExit(f"{png}: {w}x{h} is not a multiple of {SCALE}")
        lw, lh = w // SCALE, h // SCALE
        ox, oy = -(lw // 2), -(lh - 13)
        meta = {"Width": lw, "Height": lh, "PixelWidth": w, "PixelHeight": h, "OffsetX": ox, "OffsetY": oy,
                "Additive": False, "PixelScale": SCALE}
        anim = {"FrameCount": 1, "Width": lw, "Height": lh, "OffsetX": ox, "OffsetY": oy,
                "TriggerFrame": None, "SecondTriggerFrame": None}
        writer.add_animation(asset_id, anim, [{"Metadata": meta, "data": encode(args.ffmpeg, png, None)}], [MOSR, REFINE])
        print(asset_id, lw, lh, ox, oy, flush=True)


def clear_noise(im):
    r, g, b, a = im.split()
    a = a.point(lambda v: 0 if v < NOISE_ALPHA else v)
    from PIL import Image
    return Image.merge("RGBA", (r, g, b, a))


def opaque_box(images):
    """Union bounding box of the pixels with alpha >= ALPHA over all frames."""
    box = None
    for im in images:
        b = im.getchannel("A").point(lambda a: 255 if a >= ALPHA else 0).getbbox()
        if b is None:
            continue
        box = b if box is None else (min(box[0], b[0]), min(box[1], b[1]), max(box[2], b[2]), max(box[3], b[3]))
    return box


def base_reference(Image, reader, manifest, type_id):
    """Today's crystal/<type>: frame count and the opaque box in logical units relative to the tile point."""
    entry = next(a for a in manifest["Animations"] if a["Id"] == f"crystal/{type_id}")
    meta = entry["Metadata"]
    frames = []
    for frame in entry["Frames"]:
        data = reader.blob(frame["Offset"], frame["Length"])
        im = Image.open(__import__("io").BytesIO(data)).convert("RGBA")
        frames.append((im, frame["Metadata"]))
    box = None
    for im, fm in frames:
        scale = fm.get("PixelScale", 1)
        b = opaque_box([im])
        if b is None:
            continue
        logical = (fm["OffsetX"] + b[0] / scale, fm["OffsetY"] + b[1] / scale,
                   fm["OffsetX"] + b[2] / scale, fm["OffsetY"] + b[3] / scale)
        box = logical if box is None else (min(box[0], logical[0]), min(box[1], logical[1]),
                                           max(box[2], logical[2]), max(box[3], logical[3]))
    return meta["FrameCount"], box


def mana(args, writer, Image):
    reader = gp.PackReader(args.base)
    manifest = reader.manifest
    tmp = tempfile.mkdtemp(prefix="resource-levels-")
    try:
        for type_id, sub in MANA:
            frame_count, ref = base_reference(Image, reader, manifest, type_id)
            ref_bottom, ref_centre = ref[3], (ref[0] + ref[2]) / 2
            for level in range(1, LEVELS + 1):
                folder = os.path.join(args.mana, sub, f"anim{level}")
                paths = sorted(p for p in os.listdir(folder) if p.endswith(".png"))
                if len(paths) != frame_count:
                    raise SystemExit(f"{folder}: {len(paths)} frames, crystal/{type_id} has {frame_count}")
                images = [clear_noise(Image.open(os.path.join(folder, p)).convert("RGBA")) for p in paths]
                x0, y0, x1, y1 = opaque_box(images)
                w, h = x1 - x0, y1 - y0
                pw, ph = -(-w // SCALE) * SCALE, -(-h // SCALE) * SCALE
                lw, lh = pw // SCALE, ph // SCALE
                # Padding goes left/right (half each) and on top, so the opaque bottom stays the canvas bottom.
                pad_left = (pw - w) // 2
                ox = round(ref_centre - (pad_left + w / 2) / SCALE)
                oy = round(ref_bottom - lh)
                anim = {"FrameCount": frame_count, "Width": lw, "Height": lh, "OffsetX": ox, "OffsetY": oy,
                        "TriggerFrame": None, "SecondTriggerFrame": None}
                frames = []
                for index, im in enumerate(images):
                    canvas = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
                    canvas.alpha_composite(im.crop((x0, y0, x1, y1)), (pad_left, ph - h))
                    if args.mana_scale != SCALE:
                        canvas = canvas.resize((lw * args.mana_scale, lh * args.mana_scale), Image.LANCZOS)
                    png = os.path.join(tmp, f"{index:02d}.png")
                    canvas.save(png)
                    meta = {"Width": lw, "Height": lh, "PixelWidth": canvas.width, "PixelHeight": canvas.height,
                            "OffsetX": ox, "OffsetY": oy, "Additive": False, "PixelScale": args.mana_scale}
                    frames.append({"Metadata": meta, "data": encode(args.ffmpeg, png, args.quality)})
                writer.add_animation(f"crystal/{type_id}/{level}", anim, frames, [MOSR, REFINE])
                size = sum(len(f["data"]) for f in frames)
                print(f"crystal/{type_id}/{level}", frame_count, lw, lh, ox, oy, f"{size // 1024} KiB", flush=True)
    finally:
        for name in os.listdir(tmp):
            os.remove(os.path.join(tmp, name))
        os.rmdir(tmp)
        reader.close()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("gold")
    parser.add_argument("mana")
    parser.add_argument("base")
    parser.add_argument("out")
    parser.add_argument("--ffmpeg", default=os.path.expanduser("~/.hermes/tools/ffmpeg-9.0.1-linux-x64/bin/ffmpeg"))
    parser.add_argument("--pil", help="directory that holds the PIL package (when it is not installed)")
    parser.add_argument("--quality", type=int, default=90, help="lossy WebP quality of the mana frames")
    parser.add_argument("--mana-scale", type=int, default=4, choices=(1, 2, 4), help="PixelScale of the mana frames")
    args = parser.parse_args()

    if args.pil:
        sys.path.insert(0, args.pil)
    from PIL import Image

    writer = gp.PackWriter(args.out, sparse=True, created_by="tools/MineArt (resource levels)")
    gold(args, writer)
    mana(args, writer, Image)
    writer.complete()
    print(json.dumps({"out": args.out, "bytes": os.path.getsize(args.out)}))


if __name__ == "__main__":
    main()
