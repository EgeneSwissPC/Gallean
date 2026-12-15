"""Add a new unit to the game data from a small settings file (no hand-editing of the JSON tables).

usage: python3 -I add_unit.py <repo root> <unit.json>

unit.json example:
{
  "id": "g000uu5990",                 # new unit ID (must be unused)
  "clone": "g000uu5028",              # unit whose row is copied (race, subrace, size, category, death anim)
  "stats_from": "g000uu0086",         # optional: copy HP, costs, XP, armor, regen, level-up tables from it
  "attack_from": "g000aa5028",        # optional: attack row to copy (default: the clone's attack)
  "attack_id": "g000aa5990",          # new attack ID when the attack is changed below
  "attack": {"QTY_DAM": 25},          # optional: attack fields to change (needs attack_id)
  "attack2_from": "g000aa5526",       # optional: secondary attack row to copy (default: the clone's ATTACK2_ID)
  "attack2_id": "g000aa6490",         # new secondary attack ID (needed with attack2/attack2_from);
  "attack2": {"POWER": 30},           #   "attack2_id": "g000000000" drops the clone's secondary attack
  "unit": {"HIT_POINT": 120},         # optional: unit fields to change last
  "name_id": "x000tg9990", "desc_id": "x000tg9991",
  "name": {"en": "Tide Warden", "ru": "Страж прилива"},
  "desc": {"en": "...", "ru": "..."}, # languages without a text get the English one
  "after": {"unit": "g000uu5974", "name": "x000tg9976", "desc": "x000tg9977"}
}                                     # optional: insert the unit row / name / description text rows after these
                                      #   rows instead of after the copied ones (keeps a series of units in order)
Rows are inserted textually right after the rows they copy, keeping each file's formatting (CRLF, indent),
so the diff stays small. Prints which tests count texts (LanguageDatabaseLoaderTests) and need +2 per
language. The art pack is separate (pack_render.py).
"""
import glob
import json
import os
import re
import sys

DATA = "src/Gallean.Entities.GameData/Common"
STAT_FIELDS = ["HIT_POINT", "ENROLL_C", "REVIVE_C", "HEAL_C", "TRAINING_C", "XP_KILLED", "XP_NEXT", "ARMOR",
               "REGEN", "DYN_UPG1", "DYN_UPG2", "DYN_UPG_LV"]


def obj_span(s, key, value):
    m = re.search(rf'"{key}": "{re.escape(value)}"', s, flags=re.IGNORECASE)
    if not m:
        raise KeyError(f"{key} {value} not found")
    a = s.rindex("{", 0, m.start())
    depth, j = 0, a
    while True:
        if s[j] == "{":
            depth += 1
        elif s[j] == "}":
            depth -= 1
            if depth == 0:
                return a, j + 1
        j += 1


def set_field(obj, key, value):
    new, n = re.subn(rf'("{key}": )("(?:[^"\\]|\\.)*"|-?\d+(?:\.\d+)?|null|true|false)',
                     lambda m: m.group(1) + json.dumps(value, ensure_ascii=False), obj, count=1)
    if n != 1:
        raise KeyError(f"field {key} not in row")
    return new


def insert_copy(path, key, source, transform, after=None):
    s = open(path, encoding="utf-8", newline="").read()
    a, b = obj_span(s, key, source)
    row = transform(s[a:b])
    if after:
        a, b = obj_span(s, key, after)
    line_start = s.rindex("\n", 0, a) + 1
    indent = s[line_start:a]
    newline = "\r\n" if "\r\n" in s else "\n"
    s = s[:b] + "," + newline + indent + row + s[b:]
    json.loads(s)
    open(path, "w", encoding="utf-8", newline="").write(s)


def exists(path, key, value):
    return re.search(rf'"{key}": "{re.escape(value)}"', open(path, encoding="utf-8").read(), flags=re.IGNORECASE)


def main(root, spec_path):
    spec = json.load(open(spec_path, encoding="utf-8"))
    g = os.path.join(root, DATA, "Globals")
    units, attacks = os.path.join(g, "Gunits.json"), os.path.join(g, "Gattacks.json")
    uid, clone = spec["id"].lower(), spec["clone"].lower()
    if exists(units, "UNIT_ID", uid):
        sys.exit(f"{uid} already exists")
    rows = json.load(open(units, encoding="utf-8"))["rows"]
    by_id = {r["UNIT_ID"].lower(): r for r in rows}
    source = by_id[clone]
    stats = by_id[spec["stats_from"].lower()] if spec.get("stats_from") else None

    attack_id = source["ATTACK_ID"]
    if spec.get("attack") or spec.get("attack_from"):
        if not spec.get("attack_id"):
            sys.exit("changing the attack needs a new attack_id")
        attack_id = spec["attack_id"]
        if exists(attacks, "ATT_ID", attack_id):
            sys.exit(f"{attack_id} already exists")

        def make_attack(row):
            row = re.sub(r'("ATT_ID": )"[^"]*"', lambda m: m.group(1) + json.dumps(attack_id), row, count=1)
            for k, v in (spec.get("attack") or {}).items():
                row = set_field(row, k, v)
            return row
        insert_copy(attacks, "ATT_ID", spec.get("attack_from") or source["ATTACK_ID"], make_attack)

    attack2_id = source["ATTACK2_ID"]
    if spec.get("attack2_id") == "g000000000":
        attack2_id = "g000000000"
    elif spec.get("attack2") or spec.get("attack2_from"):
        if not spec.get("attack2_id"):
            sys.exit("changing the secondary attack needs a new attack2_id")
        attack2_id = spec["attack2_id"]
        if exists(attacks, "ATT_ID", attack2_id):
            sys.exit(f"{attack2_id} already exists")

        def make_attack2(row):
            row = re.sub(r'("ATT_ID": )"[^"]*"', lambda m: m.group(1) + json.dumps(attack2_id), row, count=1)
            for k, v in (spec.get("attack2") or {}).items():
                row = set_field(row, k, v)
            return row
        insert_copy(attacks, "ATT_ID", spec.get("attack2_from") or source["ATTACK2_ID"], make_attack2)

    def make_unit(row):
        row = re.sub(r'("UNIT_ID": )"[^"]*"', lambda m: m.group(1) + json.dumps(uid), row, count=1)
        row = set_field(row, "NAME_TXT", spec["name_id"])
        row = set_field(row, "DESC_TXT", spec["desc_id"])
        row = set_field(row, "ATTACK_ID", attack_id)
        row = set_field(row, "ATTACK2_ID", attack2_id)
        for k in STAT_FIELDS if stats else []:
            row = set_field(row, k, stats[k])
        for k, v in (spec.get("unit") or {}).items():
            row = set_field(row, k, v)
        return row
    after = spec.get("after") or {}
    insert_copy(units, "UNIT_ID", source["UNIT_ID"], make_unit, after.get("unit"))

    texts = [os.path.join(g, "Tglobal.json")] + sorted(glob.glob(os.path.join(root, DATA, "Languages", "*", "Globals", "Tglobal.json")))
    for path in texts:
        lang = "en" if "Languages" not in path else path.split(os.sep)[-3]
        for key, text_id, source_id in (("desc", spec["desc_id"], source["DESC_TXT"]),
                                        ("name", spec["name_id"], source["NAME_TXT"])):
            text = spec[key].get(lang, spec[key]["en"])

            def make_text(row, text=text, text_id=text_id):
                row = re.sub(r'("TXT_ID": )"[^"]*"', lambda m: m.group(1) + json.dumps(text_id), row, count=1)
                return set_field(row, "TEXT", text)
            insert_copy(path, "TXT_ID", source_id, make_text, after.get(key))
    print(f"added {uid} (copy of {clone}{', stats of ' + spec['stats_from'] if stats else ''}), attack {attack_id}"
          f"{', secondary ' + attack2_id if attack2_id and attack2_id != 'g000000000' else ''}, "
          f"texts in {len(texts)} files")
    print("update src/Gallean.Entities.Tests/LanguageDatabaseLoaderTests.cs: TextGlobals +2 per language")


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    main(*sys.argv[1:])
