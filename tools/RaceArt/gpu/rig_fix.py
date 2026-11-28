"""Re-rig a UniRig result properly: cut the weapon off as its own rigid object on the hand bone and
re-skin the body with Blender's automatic (heat) weights.

blender -b -P rig_fix.py -- <rigged.glb> <out.glb> <bone map json>
Bone map keys used: weapon_bones (UniRig bones inside the weapon), weapon_parent (hand bone),
weapon_radius (shaft radius, m), weapon_head_length / weapon_head_radius (the head at the top).
Prints how many faces went to the weapon and whether heat weighting succeeded.
"""
import json
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

args = sys.argv[sys.argv.index("--") + 1:]
src, dst, bone_map = args[0], args[1], json.load(open(args[2]))

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)
for o in list(bpy.context.scene.objects):
    if o.type == "MESH" and o.name.startswith("Icosphere"):
        bpy.data.objects.remove(o)
arm = next(o for o in bpy.context.scene.objects if o.type == "ARMATURE")
body = next(o for o in bpy.context.scene.objects if o.type == "MESH")
mw = body.matrix_world

# 1. Weapon line from the vertices the skin gave to the weapon bones.
pts = []
for name in bone_map["weapon_bones"]:
    group = body.vertex_groups.get(name)
    if group is None:
        continue
    for v in body.data.vertices:
        for g in v.groups:
            if g.group == group.index and g.weight > 0.9:
                pts.append(mw @ v.co)
centre = sum(pts, Vector()) / len(pts)
cov = Matrix(((0, 0, 0), (0, 0, 0), (0, 0, 0)))
for p in pts:
    d = p - centre
    for i in range(3):
        for j in range(3):
            cov[i][j] += d[i] * d[j]
axis = Vector((0, 0, 1))
for _ in range(50):
    axis = (cov @ axis).normalized()
ts = [(p - centre).dot(axis) for p in pts]
shaft_r = bone_map.get("weapon_radius", 0.035)
head_from = max(ts) - bone_map.get("weapon_head_length", 0.25)
head_r = bone_map.get("weapon_head_radius", 0.12)


def on_weapon(p):
    t = (p - centre).dot(axis)
    dist = (p - (centre + axis * t)).length
    return dist < (head_r if t > head_from else shaft_r)


# 2. Cut the weapon: faces whose vertices are all on the weapon line.
bpy.context.view_layer.objects.active = body
bpy.ops.object.mode_set(mode="EDIT")
bm = bmesh.from_edit_mesh(body.data)
for f in bm.faces:
    f.select = all(on_weapon(mw @ v.co) for v in f.verts)
# Grow from the tight seed over neighbouring faces that stay near the line (the shaft isn't perfectly
# straight, so a tight radius alone leaves pieces of it on the body).
grow_r = bone_map.get("weapon_grow_radius", 0.07)


def near_line(p, r):
    t = (p - centre).dot(axis)
    return (p - (centre + axis * t)).length < (max(r, head_r) if t > head_from else r)


# Generated shafts are often bent below the hand: follow the stick down slice by slice (2 cm), taking
# the thin cluster nearest the previous centre, until it widens (foot, ground) or ends.
verts_w = [(v, mw @ v.co) for v in bm.verts]
low = min(pts, key=lambda p: p.z)          # bottom of what the skin gave the weapon bones
c = Vector((low.x, low.y))
z = low.z
track_r = bone_map.get("weapon_track_radius", 0.05)
taken = set()
steps = 0
track = []          # (centre, z, spread) of every slice, to extrapolate the shaft below the last one
while True:
    sl = [(v, p) for v, p in verts_w if z - 0.02 < p.z <= z and (Vector((p.x, p.y)) - c).length < track_r]
    if len(sl) < 3:
        break
    m = sum((Vector((p.x, p.y)) for _, p in sl), Vector((0, 0))) / len(sl)
    spread = max((Vector((p.x, p.y)) - m).length for _, p in sl)
    if spread > track_r * 0.9:
        break
    taken.update(v.index for v, _ in sl)
    track.append((m, z, spread))
    c, z, steps = m, z - 0.02, steps + 1
print("lower shaft tracked", steps, "slices down to z", round(z, 2))
# The butt of the shaft touches the ground next to a foot, so the slice widens there and tracking stops
# a few cm early: take everything below that point within the shaft radius of the last centre.
# Never take foot vertices (UniRig weight mostly on a foot/toe bone): check_frames.py caught a piece of
# the foot travelling with the shaft when this radius was 8 cm without the check.
foot_groups = {body.vertex_groups[n].index for leg in ("leg_l", "leg_r") for n in bone_map[leg][2:] + bone_map.get(leg + "_toes", [])
               if n in body.vertex_groups}
toes = [b.name for b in arm.data.bones if b.parent and b.parent.name in (bone_map["leg_l"][-1], bone_map["leg_r"][-1])]
foot_groups |= {body.vertex_groups[n].index for n in toes if n in body.vertex_groups}


def is_foot(v):
    data = body.data.vertices[v.index]
    return sum(g.weight for g in data.groups if g.group in foot_groups) > 0.5


# The shaft's own radius (median slice spread) and direction (last slices), extrapolated to the ground:
# only vertices that close to the shaft's line belong to it; a foot next to the butt is farther out.
spreads = sorted(t[2] for t in track) or [bone_map.get("weapon_radius", 0.035)]
butt_core = spreads[len(spreads) // 2] * 1.25
if len(track) >= 4:
    (c0, z0, _), (c1, z1, _) = track[-4], track[-1]
    slope = (c1 - c0) / (z1 - z0) if z1 != z0 else Vector((0, 0))
else:
    slope = Vector((0, 0))


def shaft_centre(pz):
    return c + slope * (pz - z)


# only a short extension below the last clean slice: further down, a claw of the foot touches the line
# (check_frames.py found it riding on the butt in the attack frames)
butt_reach = bone_map.get("weapon_butt_reach", 0.03)
butt = [v.index for v, p in verts_w if z - butt_reach <= p.z <= z + 0.03
        and (Vector((p.x, p.y)) - shaft_centre(p.z)).length < butt_core]
print("shaft radius", round(butt_core, 3))
taken.update(butt)
print("shaft butt vertices", len(butt))
for f in bm.faces:
    if not f.select and all(v.index in taken for v in f.verts):
        f.select = True

# The growth must stop where the shaft ends: the straight line through the weapon continues into the
# ground next to a foot, and growing there took a claw of the foot (it then floated with the butt).
grow_floor = z + 0.005


def near_line(p, r):  # noqa: F811  (redefined with the floor)
    if p.z < grow_floor:
        return False
    t = (p - centre).dot(axis)
    return (p - (centre + axis * t)).length < (max(r, head_r) if t > head_from else r)


frontier = [f for f in bm.faces if f.select]
while frontier:
    nxt = []
    for f in frontier:
        for e in f.edges:
            for g in e.link_faces:
                if not g.select and all(near_line(mw @ v.co, grow_r) for v in g.verts):
                    g.select = True
                    nxt.append(g)
    frontier = nxt
n_faces = sum(f.select for f in bm.faces)
bmesh.update_edit_mesh(body.data)
# Keep only selected pieces that lie on the weapon's line. The mesh is split at every UV seam, so pieces
# are found on welded positions (2 mm grid). A piece off the line (a foot claw the lower-shaft tracking
# started from, check_frames.py caught it floating with the weapon) goes back to the body.
def key(v):
    p = mw @ v.co
    return (round(p.x / 0.002), round(p.y / 0.002), round(p.z / 0.002))


selected = [f for f in bm.faces if f.select]
by_key = {}
for f in selected:
    for v in f.verts:
        by_key.setdefault(key(v), []).append(f)
seen, dropped = set(), 0
for f in selected:
    if f.index in seen:
        continue
    stack, comp = [f], []
    seen.add(f.index)
    while stack:
        g = stack.pop()
        comp.append(g)
        for v in g.verts:
            for h in by_key[key(v)]:
                if h.index not in seen:
                    seen.add(h.index)
                    stack.append(h)
    pts = [mw @ v.co for g in comp for v in g.verts]
    mid = sum(pts, Vector()) / len(pts)
    # on the weapon = along the straight line of its upper part, or along the traced lower shaft (which
    # generated meshes often bend away from that line)
    t_mid = (mid - centre).dot(axis)
    off_line = (mid - (centre + axis * t_mid)).length
    near = [tc for tc in track if abs(tc[1] - mid.z) < 0.15]
    off_track = min(((Vector((mid.x, mid.y)) - tc[0]).length for tc in near), default=9.0)
    limit = head_r if t_mid > head_from else bone_map.get("weapon_piece_offset", 0.06)
    # where the lower shaft was traced, only the trace counts (the straight line runs past the feet there)
    off_piece = off_track if near else off_line
    if off_piece > (bone_map.get("weapon_piece_offset", 0.06) if near else limit):
        for g in comp:
            g.select = False
        dropped += len(comp)
print("weapon pieces off the line given back to the body:", dropped, "faces")
n_faces = sum(f.select for f in bm.faces)
bmesh.update_edit_mesh(body.data)
bpy.ops.mesh.separate(type="SELECTED")
bpy.ops.object.mode_set(mode="OBJECT")
weapon = next(o for o in bpy.context.scene.objects if o.type == "MESH" and o is not body)
weapon.name = "weapon"
print("weapon faces", n_faces, "body faces", len(body.data.polygons))

# 3. Weapon: no skin, rigidly parented to the hand bone.
for o in (weapon,):
    for mod in list(o.modifiers):
        o.modifiers.remove(mod)
    o.vertex_groups.clear()
    world = o.matrix_world.copy()
    o.parent = arm
    o.parent_type = "BONE"
    o.parent_bone = bone_map["weapon_parent"]
    o.matrix_world = world

# 4. Body: drop UniRig's weights, heat weights from the deforming bones only.
for mod in list(body.modifiers):
    body.modifiers.remove(mod)
body.vertex_groups.clear()
world = body.matrix_world.copy()
body.parent = None
body.matrix_world = world
for b in arm.data.bones:
    b.use_deform = b.name not in bone_map["weapon_bones"]
# Hunyuan meshes are split at every UV seam (3 vertices per face), which makes heat weighting fail.
# Weight a welded, cleaned proxy instead and transfer its weights to the textured body.
proxy = body.copy()
proxy.data = body.data.copy()
proxy.name = "proxy"
bpy.context.scene.collection.objects.link(proxy)
bpy.ops.object.select_all(action="DESELECT")
bpy.context.view_layer.objects.active = proxy
proxy.select_set(True)
bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.mesh.remove_doubles(threshold=0.002)
bpy.ops.mesh.delete_loose()
bpy.ops.mesh.normals_make_consistent(inside=False)
bpy.ops.object.mode_set(mode="OBJECT")
print("proxy vertices", len(proxy.data.vertices))
bpy.ops.object.select_all(action="DESELECT")
proxy.select_set(True)
arm.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.object.parent_set(type="ARMATURE_AUTO")
proxy_unweighted = sum(1 for v in proxy.data.vertices if not v.groups)
print("proxy unweighted", proxy_unweighted, "of", len(proxy.data.vertices))

for g in proxy.vertex_groups:
    body.vertex_groups.new(name=g.name)
bpy.ops.object.select_all(action="DESELECT")
bpy.context.view_layer.objects.active = body
body.select_set(True)
dt = body.modifiers.new("dt", "DATA_TRANSFER")
dt.object = proxy
dt.use_vert_data = True
dt.data_types_verts = {"VGROUP_WEIGHTS"}
dt.vert_mapping = "POLYINTERP_NEAREST"
dt.layers_vgroup_select_src = "ALL"
dt.layers_vgroup_select_dst = "NAME"
bpy.ops.object.modifier_apply(modifier=dt.name)
bpy.data.objects.remove(proxy)
mod = body.modifiers.new("Armature", "ARMATURE")
mod.object = arm
world = body.matrix_world.copy()
body.parent = arm
body.matrix_world = world
# Vertices heat weighting missed would stay behind in the rest pose (floating bits): copy the
# weights of the nearest weighted vertex.
from mathutils.kdtree import KDTree  # noqa: E402

weighted = [v for v in body.data.vertices if v.groups]
tree = KDTree(len(weighted))
for i, v in enumerate(weighted):
    tree.insert(v.co, i)
tree.balance()
for v in body.data.vertices:
    if not v.groups:
        _, i, _ = tree.find(v.co)
        for g in weighted[i].groups:
            body.vertex_groups[g.group].add([v.index], g.weight, "REPLACE")
unweighted = sum(1 for v in body.data.vertices if not v.groups)
print("heat weights: groups", len(body.vertex_groups), "unweighted vertices", unweighted, "of", len(body.data.vertices))

bpy.ops.export_scene.gltf(filepath=dst, export_format="GLB", export_skins=True, export_animations=False)
print("wrote", dst)
