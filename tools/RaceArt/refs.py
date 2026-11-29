"""Choose original game pictures as style references for FLUX 3 concepts.

usage:
  python refs.py search <words>                      units whose name matches (any language), with IDs
  python refs.py sheet <out.png> <ID|words> ...      numbered contact sheet of their portraits, to choose from
  python refs.py pick <refs dir> <ID|sheet number> ...   copy the chosen portraits into <refs dir>
  python refs.py list <refs dir>                     what is chosen now

Pictures come from the installed asset pack (BASE_PACK, default ~/work/gallean-assets/assets-v1.galleanpack):
the big framed battle portrait (unit-event-portrait), cut to the picture inside the frame. Saved at half size
(192x248): every reference adds work, and on the CPU three full-size references made a concept 5x slower.
After `sheet`, numbers refer to that sheet (remembered in <out.png>.json), e.g. `pick refs 2 5`.
Needs Pillow (any Hermes venv python works).
"""
import glob
import io
import json
import os
import re
import sys

from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from galleanpack import PackReader  # noqa: E402

DATA = os.path.join(HERE, "..", "..", "src", "Gallean.Entities.GameData", "RiseOfTheElves")
PACK = os.path.expanduser(os.environ.get("BASE_PACK", "~/work/gallean-assets/assets-v1.galleanpack"))
WINDOW = (158, 215, 542, 712)          # picture area inside the event portrait's frame (700x900)
REF_SIZE = (192, 248)
LAST_SHEET = os.path.expanduser("~/.cache/gallean-refs-last-sheet.json")


def rows(path):
    d = json.load(open(path, encoding="utf-8"))
    return d["rows"] if isinstance(d, dict) else d


def units():
    """[(id, english name, all names)] for every unit."""
    texts = {}
    for path in [os.path.join(DATA, "Globals", "Tglobal.json")] + glob.glob(os.path.join(DATA, "Languages", "*", "Globals", "Tglobal.json")):
        for r in rows(path):
            texts.setdefault(r["TXT_ID"].lower(), []).append(r["TEXT"] or "")
    out = []
    for u in rows(os.path.join(DATA, "Globals", "Gunits.json")):
        names = texts.get(u["NAME_TXT"].lower(), [""])
        out.append((u["UNIT_ID"].lower(), names[0], names))
    return out


def resolve(terms):
    """IDs for a list of IDs and/or name words (all words of one argument must match)."""
    all_units = units()
    ids = []
    for term in terms:
        if re.fullmatch(r"g000uu\w{4}", term, re.IGNORECASE):
            ids.append(term.lower())
            continue
        words = term.lower().split()
        hits = [uid for uid, _, names in all_units if any(all(w in n.lower() for w in words) for n in names)]
        if not hits:
            print(f"no unit matches '{term}'", file=sys.stderr)
        ids += hits
    seen = set()
    return [i for i in ids if not (i in seen or seen.add(i))]


def picture(pack, sprites, uid):
    s = sprites.get(f"unit-event-portrait/{uid}")
    if not s:
        return None
    im = Image.open(io.BytesIO(pack.blob(s["Offset"], s["Length"]))).convert("RGBA")
    scale = im.width / 700
    return im.crop(tuple(round(v * scale) for v in WINDOW)).convert("RGB")


def open_pack():
    pack = PackReader(PACK)
    return pack, {s["Id"].lower(): s for s in pack.manifest["Sprites"]}


def cmd_search(words):
    for uid in resolve([" ".join(words)]):
        name = next(n for i, n, _ in units() if i == uid)
        print(uid, name)


def cmd_sheet(out, terms):
    ids = resolve(terms)
    pack, sprites = open_pack()
    names = {i: n for i, n, _ in units()}
    cells = [(uid, picture(pack, sprites, uid)) for uid in ids]
    cells = [(uid, im) for uid, im in cells if im is not None][:60]
    if not cells:
        sys.exit("no portraits found")
    cw, ch, cols = 192, 248 + 40, 6
    sheet = Image.new("RGB", (cw * min(cols, len(cells)), ch * ((len(cells) + cols - 1) // cols)), (40, 36, 32))
    draw = ImageDraw.Draw(sheet)
    try:
        font = ImageFont.truetype("DejaVuSans-Bold.ttf", 15)
    except OSError:
        font = ImageFont.load_default()
    for n, (uid, im) in enumerate(cells, 1):
        x, y = (n - 1) % cols * cw, (n - 1) // cols * ch
        sheet.paste(im.resize((cw, 248)), (x, y))
        draw.rectangle((x, y, x + 34, y + 24), fill=(0, 0, 0))
        draw.text((x + 5, y + 3), str(n), fill=(255, 220, 80), font=font)
        draw.text((x + 4, y + 252), names[uid][:24], fill=(230, 230, 230), font=font)
        draw.text((x + 4, y + 270), uid, fill=(150, 150, 150), font=font)
    sheet.save(out)
    numbered = {str(n): uid for n, (uid, _) in enumerate(cells, 1)}
    for path in (out + ".json", LAST_SHEET):
        os.makedirs(os.path.dirname(path) or ".", exist_ok=True)
        json.dump(numbered, open(path, "w"), indent=1)
    print(f"{out}: {len(cells)} portraits")
    for n, uid in numbered.items():
        print(f"  {n:>2}  {uid}  {names[uid]}")


def cmd_pick(refs, terms):
    numbered = json.load(open(LAST_SHEET)) if os.path.exists(LAST_SHEET) else {}
    ids = [numbered[t] if t in numbered else None for t in terms]
    ids = [i for i in ids if i] + resolve([t for t in terms if t not in numbered])
    pack, sprites = open_pack()
    os.makedirs(refs, exist_ok=True)
    names = {i: n for i, n, _ in units()}
    for uid in ids:
        im = picture(pack, sprites, uid)
        if im is None:
            print(f"{uid}: no portrait", file=sys.stderr)
            continue
        path = os.path.join(refs, f"{uid}.png")
        im.resize(REF_SIZE, Image.LANCZOS).save(path)
        print(f"chosen {uid} {names.get(uid, '')} -> {path}")
    cmd_list(refs)


def cmd_list(refs):
    names = {i: n for i, n, _ in units()}
    chosen = sorted(glob.glob(os.path.join(refs, "g000uu*.png")))
    print(f"{len(chosen)} references in {refs}: " + ", ".join(names.get(os.path.basename(p)[:10], "?") for p in chosen))


def main():
    a = sys.argv[1:]
    if len(a) < 2:
        sys.exit(__doc__)
    if a[0] == "search":
        cmd_search(a[1:])
    elif a[0] == "sheet" and len(a) >= 3:
        cmd_sheet(a[1], a[2:])
    elif a[0] == "pick" and len(a) >= 3:
        cmd_pick(a[1], a[2:])
    elif a[0] == "list":
        cmd_list(a[1])
    else:
        sys.exit(__doc__)


if __name__ == "__main__":
    main()
