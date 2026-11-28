"""Work out which UniRig bone is which (hips, spine, head, arms, legs, weapon) from the skeleton's shape.

usage: python3 -I bonemap.py <rigged.glb> [--front -y] [--expect <bone map json>] > bones.json

UniRig names bones bone_0, bone_1, ... differently for every model, so animate.py / rig_fix.py need a map.
Reads the glTF skin directly (joint rest positions = inverse of the inverse bind matrices, world space),
no Blender needed. Coordinates are glTF's (Y up); the model faces -Z in glTF, which is Blender's -Y.

Rules (humanoid holding a weapon):
- hips = the root joint; legs = the two child chains of the hips that reach lowest (feet near the ground);
  other chains hanging from the hips (skirt, tabard, tail) are ignored.
- spine = the chain from the hips that goes up; head = the highest joint reached through the spine;
  chest = the spine joint the arms branch from.
- arms = the two chains branching from the chest sideways; the arm whose chain continues far past a normal
  arm length (more than 3 joints, or reaching far from the shoulder) holds the weapon: its joints after the
  third are weapon bones and the third is the hand (weapon_parent).
- leg_l / leg_r = the leg on the model's left (+X in glTF) / right.
With --expect, prints the differences to a known map and exits 1 if any.
"""
import json
import math
import struct
import sys


def read_glb(path):
    data = open(path, "rb").read()
    if data[:4] != b"glTF":
        raise ValueError("not a GLB file")
    off = 12
    gltf, binary = None, None
    while off < len(data):
        length, kind = struct.unpack_from("<I4s", data, off)
        chunk = data[off + 8: off + 8 + length]
        if kind == b"JSON":
            gltf = json.loads(chunk)
        elif kind == b"BIN\0":
            binary = chunk
        off += 8 + length
    return gltf, binary


def accessor_floats(gltf, binary, index):
    acc = gltf["accessors"][index]
    view = gltf["bufferViews"][acc["bufferView"]]
    comps = {"SCALAR": 1, "VEC3": 3, "VEC4": 4, "MAT4": 16}[acc["type"]]
    start = view.get("byteOffset", 0) + acc.get("byteOffset", 0)
    stride = view.get("byteStride", comps * 4)
    return [struct.unpack_from(f"<{comps}f", binary, start + i * stride) for i in range(acc["count"])]


def invert_affine(m):
    """Column-major 4x4 affine matrix -> translation of its inverse (the joint position)."""
    # m[c*4 + r]; rotation-scale part R (3x3) and translation t; inverse translation = -R^-1 t
    r = [[m[c * 4 + rr] for c in range(3)] for rr in range(3)]
    t = [m[12], m[13], m[14]]
    det = (r[0][0] * (r[1][1] * r[2][2] - r[1][2] * r[2][1]) - r[0][1] * (r[1][0] * r[2][2] - r[1][2] * r[2][0])
           + r[0][2] * (r[1][0] * r[2][1] - r[1][1] * r[2][0]))
    inv = [[0.0] * 3 for _ in range(3)]
    for i in range(3):
        for j in range(3):
            a = [[r[x][y] for y in range(3) if y != i] for x in range(3) if x != j]
            cof = a[0][0] * a[1][1] - a[0][1] * a[1][0]
            inv[i][j] = ((-1) ** (i + j)) * cof / det
    return [-sum(inv[i][k] * t[k] for k in range(3)) for i in range(3)]


def skeleton(path):
    gltf, binary = read_glb(path)
    skin = gltf["skins"][0]
    joints = skin["joints"]
    ibm = accessor_floats(gltf, binary, skin["inverseBindMatrices"])
    nodes = gltf["nodes"]
    name = {j: nodes[j].get("name", f"node{j}") for j in joints}
    pos = {name[j]: invert_affine(ibm[i]) for i, j in enumerate(joints)}
    parent = {}
    for j in joints:
        for c in nodes[j].get("children", []):
            if c in name:
                parent[name[c]] = name[j]
    children = {n: [] for n in pos}
    for c, p in parent.items():
        children[p].append(c)
    return pos, parent, children


def chain(children, start):
    """Follow single children; at a fork follow the longest sub-chain."""
    out = [start]
    while children[out[-1]]:
        kids = children[out[-1]]
        out.append(max(kids, key=lambda k: depth(children, k)))
    return out


def depth(children, n):
    return 1 + max((depth(children, k) for k in children[n]), default=0)


def subtree(children, n):
    out = [n]
    for k in children[n]:
        out += subtree(children, k)
    return out


def build_map(path):
    pos, parent, children = skeleton(path)
    roots = [n for n in pos if n not in parent]
    hips = roots[0]
    y = lambda n: pos[n][1]  # noqa: E731
    lowest = lambda n: min(y(k) for k in subtree(children, n))  # noqa: E731
    highest = lambda n: max(y(k) for k in subtree(children, n))  # noqa: E731
    height = max(y(n) for n in pos) - min(y(n) for n in pos)

    # legs: the two chains (3+ joints) that reach lowest, hanging from the hips or the lower spine
    candidates = []
    for j in pos:
        if y(j) > min(y(n) for n in pos) + 0.75 * height:
            continue
        for k in children[j]:
            c = chain(children, k)
            if len(c) >= 3:
                candidates.append(c)
    candidates.sort(key=lambda c: min(y(n) for n in c))
    legs = []
    for c in candidates:
        if all(not set(c) & set(other) for other in legs):
            legs.append(c)
        if len(legs) == 2:
            break
    if len(legs) < 2:
        raise ValueError("could not find two legs")
    leg_starts = {c[0] for c in legs}
    leg_chains = sorted((c[:3] for c in legs), key=lambda c: -pos[c[0]][0])   # +X (model's left) first
    leg_l, leg_r = leg_chains

    # spine: up from the hips to the fork where two side chains (the arms) branch off. Arms may start at the
    # centre (clavicles), so "side" is judged by how far the whole chain reaches sideways.
    def spread(j, k):
        return max(abs(pos[n][0] - pos[j][0]) for n in subtree(children, k))

    path = [hips]
    while True:
        cur = path[-1]
        kids = [k for k in children[cur] if k not in leg_starts]
        wide = [k for k in kids if spread(cur, k) > 0.15 * height]
        if len(wide) >= 2 or not kids:
            break
        path.append(max(kids, key=highest))
    fork = path[-1]
    kids = [k for k in children[fork] if k not in leg_starts]
    arm_roots = sorted(kids, key=lambda k: -spread(fork, k))[:2]
    if len(arm_roots) < 2:
        raise ValueError("could not find two arms")
    rest = [k for k in kids if k not in arm_roots]
    head = max(rest, key=highest) if rest else fork
    spine = path[1:] or [hips]
    arms = [chain(children, k) for k in arm_roots]

    def reach(c):
        return math.dist(pos[c[0]], pos[c[-1]])

    weapon_arm, shield_arm = sorted(arms, key=lambda c: (-len(c), -reach(c)))
    weapon_bones = weapon_arm[3:]
    result = {
        "hips": hips, "spine": spine[0], "chest": spine[-2] if len(spine) > 1 else spine[0], "head": head,
        "weapon_arm": weapon_arm[:3], "shield_arm": shield_arm[:3],
        "leg_l": leg_l, "leg_r": leg_r,
        "weapon_bones": weapon_bones, "weapon_parent": weapon_arm[2],
    }
    return result


def main():
    args = sys.argv[1:]
    if not args:
        sys.exit(__doc__)
    result = build_map(args[0])
    print(json.dumps(result, indent=1))
    if "--expect" in args:
        expect = json.load(open(args[args.index("--expect") + 1]))
        diffs = [(k, expect[k], result.get(k)) for k in result if k in expect and expect[k] != result.get(k)]
        for k, want, got in diffs:
            print(f"DIFF {k}: expected {want}, got {got}", file=sys.stderr)
        print("matches the known map" if not diffs else f"{len(diffs)} differences", file=sys.stderr)
        sys.exit(1 if diffs else 0)


if __name__ == "__main__":
    main()
