"""Build the sparse gold mine level pack (docs/mine-level-art.md).

usage: python3 -I tools/MineArt/make_mine_levels_pack.py <png dir> <out pack> [--ffmpeg <ffmpeg>]

<png dir> holds the picked 4x RGBA sprites: level1.png .. level5.png -> crystal/gold/<level> and
upgrading-<N>-to-<N+1>.png (N = 1-4) -> crystal/gold/<N>/upgrading. The shipped pack is
assets/packs/mine-levels.galleanpack (sources: ~/Pictures/gallean/mine-levels-final/).
Frames: lossless WebP, PixelScale 4, logical size = pixels / 4, anchored horizontally centred with the
bottom 13 logical px below the tile point (like the original 47x42 crystal/gold at -24/-29).
"""
import argparse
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


def png_size(path):
    with open(path, "rb") as f:
        head = f.read(26)
    if head[:8] != b"\x89PNG\r\n\x1a\n":
        raise SystemExit(f"{path}: not a PNG")
    w, h = struct.unpack(">II", head[16:24])
    if head[25] != 6:
        raise SystemExit(f"{path}: must be RGBA (colour type 6)")
    if w % SCALE or h % SCALE:
        raise SystemExit(f"{path}: {w}x{h} is not a multiple of {SCALE}")
    return w, h


def webp(ffmpeg, png):
    fd, out = tempfile.mkstemp(suffix=".webp")
    os.close(fd)
    try:
        subprocess.run([ffmpeg, "-y", "-loglevel", "error", "-i", png, "-c:v", "libwebp", "-lossless", "1", out], check=True)
        with open(out, "rb") as f:
            return f.read()
    finally:
        os.remove(out)


def frame(ffmpeg, png):
    w, h = png_size(png)
    lw, lh = w // SCALE, h // SCALE
    ox, oy = -(lw // 2), -(lh - 13)
    meta = {"Width": lw, "Height": lh, "PixelWidth": w, "PixelHeight": h, "OffsetX": ox, "OffsetY": oy,
            "Additive": False, "PixelScale": SCALE}
    anim = {"FrameCount": 1, "Width": lw, "Height": lh, "OffsetX": ox, "OffsetY": oy,
            "TriggerFrame": None, "SecondTriggerFrame": None}
    return anim, {"Metadata": meta, "data": webp(ffmpeg, png)}


def sources(png_dir):
    for level in range(1, LEVELS + 1):
        yield f"crystal/gold/{level}", os.path.join(png_dir, f"level{level}.png")
    for level in range(1, LEVELS):
        yield f"crystal/gold/{level}/upgrading", os.path.join(png_dir, f"upgrading-{level}-to-{level + 1}.png")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("png_dir")
    parser.add_argument("out")
    parser.add_argument("--ffmpeg", default=os.path.expanduser("~/.hermes/tools/ffmpeg-9.0.1-linux-x64/bin/ffmpeg"))
    args = parser.parse_args()

    writer = gp.PackWriter(args.out, sparse=True, created_by="tools/MineArt (gold mine levels)")
    for asset_id, png in sources(args.png_dir):
        anim, fr = frame(args.ffmpeg, png)
        writer.add_animation(asset_id, anim, [fr], [MOSR, REFINE])
        print(asset_id, fr["Metadata"]["Width"], fr["Metadata"]["Height"], fr["Metadata"]["OffsetX"], fr["Metadata"]["OffsetY"])
    writer.complete()


if __name__ == "__main__":
    main()
