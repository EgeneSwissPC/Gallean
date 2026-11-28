"""Automatic check of rendered battle frames before anyone looks at them.

usage: python check_frames.py <render dir> [--json report.json]
  <render dir>/<side>/<anim>/NNN.png (+ <anim>_shadow/NNN.png), as written by animate.py.
Needs Pillow. Exit code 1 when a frame is flagged.

Per frame it flags:
- DETACHED: a separate opaque piece next to the figure (debris, a cut-off part, a floating weapon piece):
  a connected blob of at least MIN_PIECE % of the figure that doesn't touch the main body.
- JUMP: a frame doesn't sit between its neighbours (popping, a limb snapping): the change into and out
  of it is much bigger than the change from the frame before to the frame after.
- STRETCH: the silhouette reaches much further out than in the first idle frame (spikes, dragged parts).
  A lunge moves forward on purpose, so the forward side gets a bigger allowance.
- SHADOW: the shadow is missing or doesn't touch the figure's feet.
"""
import json
import os
import sys

from PIL import Image

SCALE = 4            # work on a 1/4 size mask (fast, ignores pixel noise)
ALPHA = 60
MIN_PIECE = 0.004    # of the main body's area
MAX_JUMP = 0.30      # changed pixels / body area between frames
STRETCH = 0.12       # of the figure's height, beyond the idle silhouette (forward side: x3)


def mask(path):
    im = Image.open(path).getchannel("A")
    im = im.resize((max(1, im.width // SCALE), max(1, im.height // SCALE)), Image.BILINEAR)
    w, h = im.size
    px = im.load()
    return w, h, {(x, y) for y in range(h) for x in range(w) if px[x, y] > ALPHA}


def components(cells):
    left = set(cells)
    out = []
    while left:
        start = left.pop()
        stack, comp = [start], {start}
        while stack:
            x, y = stack.pop()
            for dx in (-1, 0, 1):
                for dy in (-1, 0, 1):
                    n = (x + dx, y + dy)
                    if n in left:
                        left.remove(n)
                        comp.add(n)
                        stack.append(n)
        out.append(comp)
    return sorted(out, key=len, reverse=True)


def bbox(cells):
    xs = [c[0] for c in cells]
    ys = [c[1] for c in cells]
    return min(xs), min(ys), max(xs), max(ys)


def check(render):
    report = []
    sides = [d for d in os.listdir(render) if os.path.exists(os.path.join(render, d, "idle", "000.png"))]
    if not sides:
        return [(render, "EMPTY", "no <side>/idle/000.png frames found")]
    for side in sorted(d for d in os.listdir(render) if os.path.isdir(os.path.join(render, d)) and d != "comp"):
        idle0 = os.path.join(render, side, "idle", "000.png")
        if not os.path.exists(idle0):
            continue
        _, _, ref = mask(idle0)
        rx0, ry0, rx1, ry1 = bbox(ref)
        height = ry1 - ry0 + 1
        # forward = the side the attack reaches out to (furthest attack frame from the idle box)
        anims = sorted(a for a in os.listdir(os.path.join(render, side)) if not a.endswith("_shadow"))
        for anim in anims:
            folder = os.path.join(render, side, anim)
            frames = sorted(f for f in os.listdir(folder) if f.endswith(".png"))
            prev = None
            masks = []
            for f in frames:
                _, _, cells = mask(os.path.join(folder, f))
                where = f"{side}/{anim}/{f}"
                if not cells:
                    report.append((where, "EMPTY", "no opaque pixels"))
                    continue
                comps = components(cells)
                body = comps[0]
                for piece in comps[1:]:
                    if len(piece) >= MIN_PIECE * len(body):
                        bx0, by0, bx1, by1 = bbox(piece)
                        report.append((where, "DETACHED", f"piece of {len(piece) * SCALE * SCALE} px at "
                                       f"x {bx0 * SCALE}-{bx1 * SCALE}, y {by0 * SCALE}-{by1 * SCALE}"))
                masks.append((where, cells, len(body)))
                prev = cells
                x0, y0, x1, y1 = bbox(body)
                over = {"left": rx0 - x0, "right": x1 - rx1, "top": ry0 - y0, "bottom": y1 - ry1}
                for direction, amount in over.items():
                    # an attack reaches out on purpose (a spear thrust: about half the figure's height)
                    limit = STRETCH * height * (5 if anim == "attack" and direction in ("left", "right") else 1)
                    if amount > limit:
                        report.append((where, "STRETCH", f"reaches {amount * SCALE} px further {direction} than idle"))
                shadow = os.path.join(render, side, f"{anim}_shadow", f)
                if os.path.isdir(os.path.join(render, side, f"{anim}_shadow")):
                    if not os.path.exists(shadow):
                        report.append((where, "SHADOW", "shadow frame missing"))
                    else:
                        _, _, sh = mask(shadow)
                        feet = {c for c in body if c[1] >= y1 - max(2, height // 12)}
                        grown = {(x + dx, y + dy) for x, y in sh for dx in (-2, 0, 2) for dy in (-2, 0, 2)}
                        if not sh or not feet & grown:
                            report.append((where, "SHADOW", "no shadow under the feet"))
            pops(masks, report)
    return report


def pops(masks, report):
    """masks: [(where, cells, body area)] of one animation in order (looping)."""
    n = len(masks)
    if n < 3:
        return
    for i in range(n):
        (wa, a, _), (wb, b, area), (wc, c, _) = masks[i - 1], masks[i], masks[(i + 1) % n]
        into, out, across = len(a ^ b) / area, len(b ^ c) / area, len(a ^ c) / area
        if into > MAX_JUMP / 2 and out > MAX_JUMP / 2 and (into + out) > 2.2 * max(across, 0.02):
            report.append((wb, "JUMP", f"pops: {into:.0%} in, {out:.0%} out, but only {across:.0%} between its neighbours"))


def main():
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    report = check(sys.argv[1])
    kinds = {}
    for where, kind, detail in report:
        kinds[kind] = kinds.get(kind, 0) + 1
        print(f"{kind:9} {where}: {detail}")
    print("clean" if not report else "flagged: " + ", ".join(f"{k} {n}" for k, n in sorted(kinds.items())))
    if "--json" in sys.argv:
        json.dump(report, open(sys.argv[sys.argv.index("--json") + 1], "w"), indent=1)
    sys.exit(1 if report else 0)


if __name__ == "__main__":
    main()
