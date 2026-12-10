"""Rig the Tripo boy (worker's cap, jacket, baggy trousers) with Rigify + a clean Unity Humanoid skeleton.

Run headless:
  Blender -b --factory-startup -P build_boy_rig.py -- <in.glb> <out_dir>

<in.glb> is the 25k-triangle T-pose model made by ../../scripts/make_avatar_lowpoly.py (boy) from the Tripo HD export.

Produces <out_dir>/Boy_Rigged.blend: metarig (edit + regenerate), RIG-Boy (Rigify controls), Boy_Armature (deform
skeleton, Unity names) driven by the Rigify DEF bones, Boy_Body skinned to Boy_Armature. ../../scripts/export_unity.py
then writes the FBX for Unity Humanoid. Same method as ../../Girl/scripts/build_girl_rig.py, without the skirt.

Landmarks are in "unit" space: the Tripo export is 1.0 m tall, feet at z=0, facing -Y, arms straight out (T-pose).
Everything is scaled by HEIGHT after import. The model is one closed surface (welded).
"""
import bpy, bmesh, sys, os
from mathutils import Vector
from mathutils.geometry import intersect_point_line
import addon_utils

def save_clean(path):
    """Write the scenes, objects and actions without the window/operator state, which keeps absolute paths
    (the last Save As folder, old render output bytes); the repo is public."""
    sc = bpy.context.scene
    sc.render.filepath = 'x' * 1000   # overwrite the whole buffer, old bytes linger after a short path
    sc.render.filepath = '//'
    bpy.ops.file.make_paths_relative()
    ids = set(bpy.data.scenes) | set(bpy.data.objects) | set(bpy.data.actions) | set(bpy.data.collections)
    bpy.data.libraries.write(path, ids, compress=True, path_remap='RELATIVE_ALL')


args = sys.argv[sys.argv.index('--') + 1:]
SRC, OUT = args[0], args[1]
os.makedirs(OUT, exist_ok=True)
HEIGHT = 1.70  # metres, feet to top of cap

def U(x, y, z):
    return Vector((x, y, z)) * HEIGHT

# ---------------------------------------------------------------- landmarks (left side, +X), measured on the 25k model
L = {
    'hips':      (0, 0.020, 0.500),
    'spine1':    (0, 0.015, 0.580),
    'spine2':    (0, 0.010, 0.650),
    'spine3':    (0, 0.010, 0.730),
    'neck':      (0, 0.020, 0.830),
    'neck2':     (0, 0.020, 0.855),
    'head':      (0, 0.015, 0.875),
    'head_top':  (0, 0.010, 0.995),
    'clav':      (0.015, 0.020, 0.800),
    'shoulder':  (0.100, 0.030, 0.780),
    'elbow':     (0.220, 0.036, 0.765),  # 6 mm behind the shoulder-wrist line: a slight bend tells IK which way
    'wrist':     (0.345, 0.012, 0.750),
    'hand_tip':  (0.490, 0.005, 0.736),
    'hip_j':     (0.055, 0.020, 0.490),
    'knee':      (0.065, 0.000, 0.270),
    'ankle':     (0.078, 0.015, 0.070),
    'ball':      (0.085, -0.050, 0.015),
    'toe':       (0.088, -0.085, 0.015),
    'heel_in':   (0.060, 0.060, 0.0),
    'heel_out':  (0.110, 0.060, 0.0),
}
def P(name, side=1):
    x, y, z = L[name]
    return U(x * side, y, z)

# ---------------------------------------------------------------- scene + mesh
bpy.ops.wm.read_factory_settings(use_empty=True)
addon_utils.enable('rigify', default_set=True)
bpy.ops.import_scene.gltf(filepath=SRC)
body = [o for o in bpy.data.objects if o.type == 'MESH'][0]
for o in list(bpy.data.objects):
    if o is not body and o.type == 'EMPTY':
        body.matrix_world = body.matrix_world.copy(); body.parent = None
        bpy.data.objects.remove(o)
body.name = body.data.name = 'Boy_Body'
bpy.context.view_layer.objects.active = body
body.select_set(True)
body.scale = (HEIGHT, HEIGHT, HEIGHT)
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
bm = bmesh.new(); bm.from_mesh(body.data)
n0 = len(bm.verts)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0002 * HEIGHT)
# zero-area faces left by the decimation stop bone-heat weighting from finding a solution
bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=0.00002 * HEIGHT)
bm.to_mesh(body.data); bm.free()
for poly in body.data.polygons: poly.use_smooth = True
print(f"[mesh] merged {n0} -> {len(body.data.vertices)} verts")

# ---------------------------------------------------------------- metarig
bpy.ops.object.select_all(action='DESELECT')
bpy.ops.object.armature_basic_human_metarig_add()
meta = bpy.context.object
meta.name = 'metarig'
bpy.ops.object.mode_set(mode='EDIT')
eb = meta.data.edit_bones
for n in ('breast.L', 'breast.R', 'pelvis.L', 'pelvis.R'):
    eb.remove(eb[n])

def place(name, h, t):
    b = eb[name]; b.head = h; b.tail = t

place('spine', P('hips'), P('spine1'))
place('spine.001', P('spine1'), P('spine2'))
place('spine.002', P('spine2'), P('spine3'))
place('spine.003', P('spine3'), P('neck'))
place('spine.004', P('neck'), P('neck2'))
place('spine.005', P('neck2'), P('head'))
place('spine.006', P('head'), P('head_top'))
for side, s in (('L', 1), ('R', -1)):
    place(f'shoulder.{side}', P('clav', s), P('shoulder', s) + Vector((0, 0, 0.004 * HEIGHT)))
    place(f'upper_arm.{side}', P('shoulder', s), P('elbow', s))
    place(f'forearm.{side}', P('elbow', s), P('wrist', s))
    place(f'hand.{side}', P('wrist', s), P('hand_tip', s))
    place(f'thigh.{side}', P('hip_j', s), P('knee', s))
    place(f'shin.{side}', P('knee', s), P('ankle', s))
    place(f'foot.{side}', P('ankle', s), P('ball', s))
    place(f'toe.{side}', P('ball', s), P('toe', s))
    place(f'heel.02.{side}', P('heel_in', s), P('heel_out', s))
# rolls: arms bend forward at the elbow, legs at the knee -> let Blender align the axes to the bend
for group, roll in ((('upper_arm', 'forearm', 'hand'), 'GLOBAL_POS_Y'), (('thigh', 'shin', 'foot', 'toe'), 'GLOBAL_NEG_Y')):
    bpy.ops.armature.select_all(action='DESELECT')
    for side in 'LR':
        for n in group:
            b = eb[f'{n}.{side}']; b.select = b.select_head = b.select_tail = True
    bpy.ops.armature.calculate_roll(type=roll)
bpy.ops.armature.select_all(action='DESELECT')
bpy.ops.object.mode_set(mode='OBJECT')

# ---------------------------------------------------------------- generate Rigify rig
bpy.ops.object.select_all(action='DESELECT')
meta.select_set(True); bpy.context.view_layer.objects.active = meta
bpy.ops.pose.rigify_generate()
rig = [o for o in bpy.data.objects if o.type == 'ARMATURE' and o is not meta][0]
rig.name = 'RIG-Boy'
print('[rigify] generated', len(rig.data.bones), 'bones')

# ---------------------------------------------------------------- Unity deform skeleton
# (unity name, parent, metarig bone, rigify DEF bone it copies)
MAP = [
    ('Hips', None, 'spine', 'DEF-spine'),
    ('Spine', 'Hips', 'spine.001', 'DEF-spine.001'),
    ('Chest', 'Spine', 'spine.002', 'DEF-spine.002'),
    ('UpperChest', 'Chest', 'spine.003', 'DEF-spine.003'),
    ('Neck', 'UpperChest', ('spine.004', 'spine.005'), 'DEF-spine.004'),
    ('Head', 'Neck', 'spine.006', 'DEF-spine.006'),
]
for side, Side in (('L', 'Left'), ('R', 'Right')):
    MAP += [
        (f'{Side}Shoulder', 'UpperChest', f'shoulder.{side}', f'DEF-shoulder.{side}'),
        (f'{Side}UpperArm', f'{Side}Shoulder', f'upper_arm.{side}', f'DEF-upper_arm.{side}'),
        (f'{Side}LowerArm', f'{Side}UpperArm', f'forearm.{side}', f'DEF-forearm.{side}'),
        (f'{Side}Hand', f'{Side}LowerArm', f'hand.{side}', f'DEF-hand.{side}'),
        (f'{Side}UpperLeg', 'Hips', f'thigh.{side}', f'DEF-thigh.{side}'),
        (f'{Side}LowerLeg', f'{Side}UpperLeg', f'shin.{side}', f'DEF-shin.{side}'),
        (f'{Side}Foot', f'{Side}LowerLeg', f'foot.{side}', f'DEF-foot.{side}'),
        (f'{Side}Toes', f'{Side}Foot', f'toe.{side}', f'DEF-toe.{side}'),
    ]

# geometry from the generated DEF bones so the rest matrices match exactly (Copy Transforms needs the same rest
# orientation, roll included); twist pairs (DEF-x, DEF-x.001) are collinear, so the export bone spans both
bpy.ops.object.select_all(action='DESELECT')
rig.select_set(True); bpy.context.view_layer.objects.active = rig
bpy.ops.object.mode_set(mode='EDIT')
reb = rig.data.edit_bones
geo = {}
for un, par, src, d in MAP:
    b = reb[d]
    tail = b.tail.copy()
    if d + '.001' in reb and not d.startswith('DEF-spine'):
        tail = reb[d + '.001'].tail.copy()
    geo[un] = (b.head.copy(), tail, b.roll)
bpy.ops.object.mode_set(mode='OBJECT')
rig.select_set(False)

arm_data = bpy.data.armatures.new('Boy_Armature')
arm = bpy.data.objects.new('Boy_Armature', arm_data)
bpy.context.scene.collection.objects.link(arm)
bpy.ops.object.select_all(action='DESELECT')
arm.select_set(True); bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode='EDIT')
for un, par, _, _ in MAP:
    h, t, r = geo[un]
    b = arm_data.edit_bones.new(un)
    b.head, b.tail, b.roll = h, t, r
for un, par, _, _ in MAP:
    if par:
        b = arm_data.edit_bones[un]
        b.parent = arm_data.edit_bones[par]
        b.use_connect = (b.head - b.parent.tail).length < 1e-4
bpy.ops.object.mode_set(mode='POSE')
for un, _, _, d in MAP:
    c = arm.pose.bones[un].constraints.new('COPY_TRANSFORMS')
    c.name = 'Follow Rigify'
    c.target = rig; c.subtarget = d
bpy.ops.object.mode_set(mode='OBJECT')
arm.show_in_front = True
arm_data.display_type = 'STICK'

# ---------------------------------------------------------------- bind with automatic weights
# Bone heat can fail ("failed to find solution") on these meshes at their real size; on copies scaled up 10x it
# solves. Weight the copies, copy the groups back by vertex index, then bind the real body with those groups.
def heat_weights(body, arm, k=10.0):
    sc = bpy.context.scene
    tb = body.copy(); tb.data = body.data.copy(); sc.collection.objects.link(tb)
    ta = arm.copy(); ta.data = arm.data.copy(); sc.collection.objects.link(ta)
    for pb in ta.pose.bones:
        for c in list(pb.constraints): pb.constraints.remove(c)
    for o in (tb, ta):
        bpy.ops.object.select_all(action='DESELECT')
        o.select_set(True); bpy.context.view_layer.objects.active = o
        o.scale = (k, k, k)
        bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    bpy.ops.object.select_all(action='DESELECT')
    tb.select_set(True); ta.select_set(True); bpy.context.view_layer.objects.active = ta
    bpy.ops.object.parent_set(type='ARMATURE_AUTO')
    names = {g.index: g.name for g in tb.vertex_groups}
    groups = {n: body.vertex_groups.new(name=n) for n in names.values()}
    for v in tb.data.vertices:
        for g in v.groups:
            if g.weight > 1e-4:
                groups[names[g.group]].add([v.index], g.weight, 'REPLACE')
    for o in (tb, ta):
        d = o.data; bpy.data.objects.remove(o)
        (bpy.data.meshes if isinstance(d, bpy.types.Mesh) else bpy.data.armatures).remove(d)
    bpy.ops.object.select_all(action='DESELECT')
    body.select_set(True); arm.select_set(True); bpy.context.view_layer.objects.active = arm
    bpy.ops.object.parent_set(type='ARMATURE_NAME')   # armature modifier + parent; keeps the groups made above
    unweighted = sum(1 for v in body.data.vertices if not any(g.weight > 1e-3 for g in v.groups))
    print(f'[weights] automatic weights done (bone heat at {k:g}x), unweighted verts: {unweighted}')

heat_weights(body, arm)

# ---------------------------------------------------------------- weight fixes
me = body.data
vg = {g.name: g for g in body.vertex_groups}
gname = {g.index: g.name for g in body.vertex_groups}
W = [dict() for _ in me.vertices]
for v in me.vertices:
    for g in v.groups:
        if g.weight > 1e-4:
            W[v.index][gname[g.group]] = g.weight
co = [v.co.copy() for v in me.vertices]

def seg_dist(p, a, b):
    t = max(0.0, min(1.0, intersect_point_line(p, a, b)[1]))
    return (p - a.lerp(b, t)).length
def smooth(x):
    x = max(0.0, min(1.0, x)); return x * x * (3 - 2 * x)
def normalize(d):
    s = sum(d.values())
    return {k: v / s for k, v in d.items() if v / s > 1e-3} if s > 1e-8 else d

# 1) sleeves and hands (out past the shoulder): that arm's bones only, no chest/neck bleed from bone heat
n = 0
for v in range(len(co)):
    p = co[v]
    if abs(p.x) > 0.130 * HEIGHT and p.z > 0.68 * HEIGHT:
        side = 'Left' if p.x > 0 else 'Right'
        keep = {f'{side}Shoulder', f'{side}UpperArm', f'{side}LowerArm', f'{side}Hand'}
        d = {k: w for k, w in W[v].items() if k in keep}
        if not d:
            d = {f'{side}Hand': 1.0} if abs(p.x) > P('wrist').x else {f'{side}LowerArm': 1.0}
        W[v] = normalize(d); n += 1
print(f'[weights] sleeves/hands limited to their arm on {n} verts')

# 2) trouser legs below the crotch: that leg's bones only. The baggy legs nearly touch on the inside, and bone heat
#    gives the inside of one leg some of the other's weight (it tears when the legs part); fades in to the crotch.
LEGS = ('UpperLeg', 'LowerLeg', 'Foot', 'Toes')
CROTCH_LO, CROTCH_HI = 0.40 * HEIGHT, 0.46 * HEIGHT
n = 0
for v in range(len(co)):
    p = co[v]
    if p.z >= CROTCH_HI or abs(p.x) < 1e-6: continue
    side, other = ('Left', 'Right') if p.x > 0 else ('Right', 'Left')
    a = smooth((CROTCH_HI - p.z) / (CROTCH_HI - CROTCH_LO))   # 1 below the crotch, 0 at its top
    d = dict(W[v])
    for b in LEGS:
        if f'{other}{b}' in d:
            d[f'{side}UpperLeg' if b == 'UpperLeg' else f'{side}{b}'] = d.get(f'{side}{b}', 0) + d[f'{other}{b}'] * a
            d[f'{other}{b}'] *= (1 - a)
    if a > 0.99:   # well below the crotch: no torso/arm bleed either
        d = {k: w for k, w in d.items() if k.startswith(side) and k.endswith(LEGS)} or {f'{side}LowerLeg': 1.0}
    W[v] = normalize({k: w for k, w in d.items() if w > 1e-4}); n += 1
print(f'[weights] trouser legs kept to their own leg on {n} verts')

# 3) bone heat leaks the arms into the jacket beside and under them (a sheet pulled up when the arm lifts):
#    on the torso, arm weight fades out from 0.05 to 0.07 (x HEIGHT) away from the arm bones (the sleeve is ~0.04 thick)
ARM_SEGS = {un: geo[un][:2] for un, *_ in MAP if un.endswith(('UpperArm', 'LowerArm', 'Hand'))}
TORSO_BY_Z = [(P('spine1').z, 'Hips'), (P('spine2').z, 'Spine'), (P('spine3').z, 'Chest'), (1e9, 'UpperChest')]
n = 0
for v in range(len(co)):
    p = co[v]
    if abs(p.x) > 0.130 * HEIGHT and p.z > 0.68 * HEIGHT: continue   # the sleeve itself
    d = dict(W[v]); changed = False
    for b, (h, t) in ARM_SEGS.items():
        if b in d:
            k = 1.0 - smooth((seg_dist(p, h, t) - 0.05 * HEIGHT) / (0.02 * HEIGHT))
            if k < 1.0: d[b] *= k; changed = True
    if changed:
        d = {k: w for k, w in d.items() if w > 1e-4}
        if sum(d.values()) < 0.05:
            d[next(nm for z, nm in TORSO_BY_Z if p.z < z)] = 1.0
        W[v] = normalize(d); n += 1
print(f'[weights] arm falloff on {n} jacket verts')

# 4) cap at 4 influences (Unity), renormalise, write back
for un, *_ in MAP:
    if un not in vg:
        vg[un] = body.vertex_groups.new(name=un)
for g in list(body.vertex_groups):
    g.remove(list(range(len(me.vertices))))
unweighted = 0
for v in range(len(me.vertices)):
    d = normalize(dict(sorted(W[v].items(), key=lambda kv: -kv[1])[:4]))
    if not d: unweighted += 1; continue
    for k, w in d.items():
        vg[k].add([v], w, 'REPLACE')
print(f'[weights] unweighted verts: {unweighted}')

# ---------------------------------------------------------------- tidy, save
for o in (meta, rig):
    o.hide_render = True
meta.hide_set(True)
bpy.ops.object.select_all(action='DESELECT')
save_clean(os.path.join(OUT, 'Boy_Rigged.blend'))
print('[out] saved blend')
# rest-pose check: with the rig at rest the skinned mesh must not move
dg = bpy.context.evaluated_depsgraph_get()
ev = body.evaluated_get(dg).data
mx = max((a.co - b.co).length for a, b in zip(ev.vertices, body.data.vertices))
print(f'[check] max rest-pose displacement {mx*1000:.3f} mm')
