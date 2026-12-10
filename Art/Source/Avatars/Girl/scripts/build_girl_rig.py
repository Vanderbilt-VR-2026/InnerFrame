"""Rig the Tripo girl (Victorian dress) with Rigify + a clean Unity Humanoid skeleton.

Run headless:
  Blender -b --factory-startup -P build_girl_rig.py -- <in.glb> <out_dir>

<in.glb> is the 25k-triangle T-pose model made by ../../scripts/make_avatar_lowpoly.py (girl) from the Tripo HD export.

Produces in <out_dir>:
  Girl_Rigged.blend   metarig (edit + regenerate), RIG-Girl (Rigify controls),
                      Girl_Armature (deform skeleton, Unity names) driven by the
                      Rigify DEF bones, Girl_Body skinned to Girl_Armature
  (../../scripts/export_unity.py then writes the FBX for Unity Humanoid from the .blend)

Landmarks are in "unit" space: the Tripo export is 1.0 m tall, feet at z=0, facing -Y, arms straight out
(T-pose). Everything is scaled by HEIGHT after import.

The model is one closed surface (Tripo HD, welded): the stockings run up into the skirt to knee height and are
joined there to the skirt's inner lining, which runs down to the hem. The legs are cut free of the lining
(step 7), hidden inside the skirt, so a step doesn't drag the lining with the shin.
"""
import bpy, bmesh, sys, math, os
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
HEIGHT = 1.60  # metres, feet to top of bonnet

def U(x, y, z):
    return Vector((x, y, z)) * HEIGHT

# ---------------------------------------------------------------- landmarks (left side, +X)
L = {
    # measured on the 25k model (centres of sections through the arm, leg and torso)
    'hips':      (0, 0.010, 0.560),
    'spine1':    (0, 0.005, 0.625),
    'spine2':    (0, -0.005, 0.690),   # narrowest waist
    'spine3':    (0, -0.005, 0.750),
    'neck':      (0, 0.005, 0.830),
    'neck2':     (0, 0.002, 0.855),
    'head':      (0, 0.005, 0.878),
    'head_top':  (0, 0.005, 0.985),
    'clav':      (0.012, 0.000, 0.785),
    'shoulder':  (0.072, 0.008, 0.757),
    # the arm, as modelled (stretch_arm() below lengthens it; these three are moved with it)
    'elbow':     (0.155, 0.014, 0.749),  # 6 mm behind the shoulder-wrist line: a slight bend tells IK which way
    'wrist':     (0.228, 0.008, 0.745),
    'hand_tip':  (0.305, 0.009, 0.732),
    'hip_j':     (0.045, 0.010, 0.550),
    'knee':      (0.033, -0.004, 0.300),  # top of the stocking, inside the skirt
    'ankle':     (0.026, 0.010, 0.065),
    'ball':      (0.030, -0.045, 0.012),
    'toe':       (0.032, -0.070, 0.012),
    'heel_in':   (0.010, 0.035, 0.0),
    'heel_out':  (0.050, 0.035, 0.0),
}
# ---------------------------------------------------------------- longer arms
# Tripo kept the reference art's short, doll-like arms: shoulder to wrist 25 cm on a 1.60 m body (the Boy: 42 cm on
# 1.70 m). In VR her hands then hang 16-28 cm short of the controllers (Unity's arm IK can't stretch). The upper arm
# and forearm are stretched along the arm (x) to the Boy's proportion, 0.25 of the height; the shoulder and the hand
# keep their size, the hand moves out with the wrist. In the T-pose the arm is level, so x alone is enough.
ARM_X0 = 0.085                  # stretch starts just past the shoulder puff / armpit
ARM_X1 = 0.228                  # ...and ends at the wrist
ARM_WRIST_TO = 0.072 + 0.25     # shoulder joint + 0.25 of the height
ARM_K = (ARM_WRIST_TO - ARM_X0) / (ARM_X1 - ARM_X0)
ARM_Z = (0.665, 0.830)          # the arms' height band: below it the skirt is as wide as the sleeves, above it hair
def stretch_x(ax):
    """New |x| (unit space) of a point on the arm at |x| = ax."""
    if ax <= ARM_X0: return ax
    if ax <= ARM_X1: return ARM_X0 + (ax - ARM_X0) * ARM_K
    return ax + (ARM_X1 - ARM_X0) * (ARM_K - 1)
for k in ('elbow', 'wrist', 'hand_tip'):
    x, y, z = L[k]; L[k] = (stretch_x(x), y, z)

def P(name, side=1):
    x, y, z = L[name]
    return U(x * side, y, z)

# skirt chains: 4 directions x 3 bones, from waist to hem, ~85% of the surface radius
SKIRT = {
    'skirt_F':    [(0, -0.065, 0.620), (0, -0.100, 0.460), (0, -0.117, 0.310), (0, -0.126, 0.170)],
    'skirt_B':    [(0, 0.055, 0.620), (0, 0.097, 0.460), (0, 0.122, 0.310), (0, 0.115, 0.170)],
    'skirt.L':    [(0.080, 0, 0.620), (0.127, 0, 0.460), (0.143, 0, 0.310), (0.157, 0, 0.170)],
    'skirt.R':    [(-0.080, 0, 0.620), (-0.127, 0, 0.460), (-0.143, 0, 0.310), (-0.157, 0, 0.170)],
}
SKIRT_DIR = {'skirt_F': 0.0, 'skirt.L': 90.0, 'skirt_B': 180.0, 'skirt.R': 270.0}  # angle from front, toward +X
SKIRT_UNITY = {'skirt_F': 'Skirt_Front', 'skirt_B': 'Skirt_Back', 'skirt.L': 'Skirt_Left', 'skirt.R': 'Skirt_Right'}

def chain_names(base):
    # Blender/Rigify style: skirt_F, skirt_F.001 / skirt.L, skirt.001.L
    if base.endswith(('.L', '.R')):
        stem, sfx = base[:-2], base[-2:]
        return [base] + [f"{stem}.{i:03d}{sfx}" for i in (1, 2)]
    return [base] + [f"{base}.{i:03d}" for i in (1, 2)]

# ---------------------------------------------------------------- scene + mesh
bpy.ops.wm.read_factory_settings(use_empty=True)
addon_utils.enable('rigify', default_set=True)
bpy.ops.import_scene.gltf(filepath=SRC)
body = [o for o in bpy.data.objects if o.type == 'MESH'][0]
for o in list(bpy.data.objects):
    if o is not body:
        if o.type == 'EMPTY':
            body.parent = None
            bpy.data.objects.remove(o)
body.matrix_world = body.matrix_world.copy()
body.name = body.data.name = 'Girl_Body'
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
n_arm = 0
for v in body.data.vertices:
    x, z = v.co.x / HEIGHT, v.co.z / HEIGHT
    if ARM_Z[0] < z < ARM_Z[1] and abs(x) > ARM_X0:
        v.co.x = math.copysign(stretch_x(abs(x)), x) * HEIGHT; n_arm += 1
print(f"[mesh] arms lengthened x{ARM_K:.2f} (shoulder to wrist {(ARM_X1 - 0.072) * HEIGHT * 100:.0f} -> "
      f"{(ARM_WRIST_TO - 0.072) * HEIGHT * 100:.0f} cm) on {n_arm} verts")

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
# rolls: arms bend back at the elbow, legs forward at the knee -> let Blender align X to the bend
for side in 'LR':
    for n in (f'upper_arm.{side}', f'forearm.{side}', f'hand.{side}'):
        eb[n].select = True
bpy.ops.armature.select_all(action='DESELECT')
for side in 'LR':
    for n in (f'upper_arm.{side}', f'forearm.{side}', f'hand.{side}'):
        eb[n].select = True
        eb[n].select_head = eb[n].select_tail = True
bpy.ops.armature.calculate_roll(type='GLOBAL_POS_Y')
bpy.ops.armature.select_all(action='DESELECT')
for side in 'LR':
    for n in (f'thigh.{side}', f'shin.{side}', f'foot.{side}', f'toe.{side}'):
        eb[n].select = True
        eb[n].select_head = eb[n].select_tail = True
bpy.ops.armature.calculate_roll(type='GLOBAL_POS_X' if False else 'GLOBAL_NEG_Y')
bpy.ops.armature.select_all(action='DESELECT')

# skirt chains, parented to the hips (spine)
for base, pts in SKIRT.items():
    parent = eb['spine']
    for i, n in enumerate(chain_names(base)):
        b = eb.new(n)
        b.head = U(*pts[i]); b.tail = U(*pts[i + 1])
        b.parent = parent
        b.use_connect = i > 0
        b.roll = 0.0
        parent = b
bpy.ops.object.mode_set(mode='POSE')
for base in SKIRT:
    pb = meta.pose.bones[chain_names(base)[0]]
    pb.rigify_type = 'limbs.simple_tentacle'
    try:
        pb.rigify_parameters.copy_rotation_axes = [False, False, False]
    except Exception:
        pass
bpy.ops.object.mode_set(mode='OBJECT')

# ---------------------------------------------------------------- generate Rigify rig
bpy.ops.object.select_all(action='DESELECT')
meta.select_set(True); bpy.context.view_layer.objects.active = meta
bpy.ops.pose.rigify_generate()
rig = [o for o in bpy.data.objects if o.type == 'ARMATURE' and o is not meta][0]
rig.name = 'RIG-Girl'
defs = sorted(b.name for b in rig.data.bones if b.name.startswith('DEF-'))
print('[rigify] generated', len(rig.data.bones), 'bones,', len(defs), 'DEF:', ' '.join(defs))

# ---------------------------------------------------------------- Unity deform skeleton
# (unity name, parent, metarig bone giving head/tail/roll, rigify DEF bone it copies)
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
SKIRT_BONES = []  # (unity name, base, index)
for base in SKIRT:
    parent = 'Hips'
    for i, n in enumerate(chain_names(base)):
        un = f'{SKIRT_UNITY[base]}_{i + 1}'
        MAP.append((un, parent, n, 'DEF-' + n))
        SKIRT_BONES.append((un, base, i))
        parent = un

# geometry comes from the generated DEF bones so the rest matrices match exactly
# (Copy Transforms needs identical rest orientation, roll included); twist pairs
# (DEF-x, DEF-x.001) are collinear, so the export bone spans both
bpy.ops.object.select_all(action='DESELECT')
rig.select_set(True); bpy.context.view_layer.objects.active = rig
bpy.ops.object.mode_set(mode='EDIT')
reb = rig.data.edit_bones
geo = {}
for un, par, src, d in MAP:
    b = reb[d]
    tail = b.tail.copy()
    if d + '.001' in reb and not d.startswith(('DEF-spine', 'DEF-skirt')):
        tail = reb[d + '.001'].tail.copy()
    geo[un] = (b.head.copy(), tail, b.roll)
bpy.ops.object.mode_set(mode='OBJECT')
rig.select_set(False)

arm_data = bpy.data.armatures.new('Girl_Armature')
arm = bpy.data.objects.new('Girl_Armature', arm_data)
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
# Bone heat fails ("failed to find solution") on this mesh at its real size; on copies scaled up 10x it solves.
# Weight the copies, copy the groups back by vertex index, then bind the real body with those groups.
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

# islands
adj = [[] for _ in me.vertices]
for e in me.edges:
    a, b = e.vertices; adj[a].append(b); adj[b].append(a)
island = [-1] * len(me.vertices); islands = []
for s in range(len(me.vertices)):
    if island[s] >= 0: continue
    st = [s]; island[s] = len(islands); comp = []
    while st:
        x = st.pop(); comp.append(x)
        for y in adj[x]:
            if island[y] < 0: island[y] = island[s]; st.append(y)
    islands.append(comp)
order = sorted(range(len(islands)), key=lambda i: -len(islands[i]))
co = [v.co.copy() for v in me.vertices]
def bbox(c):
    return [min(co[i][k] for i in c) for k in range(3)], [max(co[i][k] for i in c) for k in range(3)]
main = order[0]
print('[weights] islands:', len(islands), 'main', len(islands[main]))

LEG = {'LeftUpperLeg', 'LeftLowerLeg', 'LeftFoot', 'LeftToes', 'RightUpperLeg', 'RightLowerLeg', 'RightFoot', 'RightToes'}
def seg_dist(p, a, b):
    t = intersect_point_line(p, a, b)[1]
    t = max(0.0, min(1.0, t))
    return (p - a.lerp(b, t)).length
def normalize(d):
    s = sum(d.values())
    return {k: v / s for k, v in d.items() if v / s > 1e-3} if s > 1e-8 else d

# 1) legs: the stockings and shoes, from the floor up to where they join the skirt's lining at knee height.
#    Grown from the feet along the mesh, keeping to vertices close to that side's shin. Legs only, no skirt bleed.
LEG_R = 0.034 * HEIGHT       # stocking radius is ~0.015-0.02 but its long thin triangles reach ~0.03 from the axis
LEG_TOP = 0.315 * HEIGHT
FOOT_Z = 0.075 * HEIGHT      # everything below is shoe/ankle (the hem is at ~0.15)
def leg_axis(side):
    s = 1 if side == 'Left' else -1
    a = P('ankle', s); return Vector((a.x, a.y, 0.0)), a, P('knee', s)
legv = {}
for side in ('Left', 'Right'):
    floor, ank, kn = leg_axis(side)
    def near(p):
        return min(seg_dist(p, floor, ank), seg_dist(p, ank, kn)) < LEG_R
    seeds = [v for v in range(len(co)) if co[v].z < FOOT_Z and (co[v].x > 0) == (side == 'Left')]
    seen = set(seeds); st = list(seeds)
    while st:
        x = st.pop()
        for y in adj[x]:
            if y in seen: continue
            p = co[y]
            if (p.x > 0) == (side == 'Left') and (p.z < FOOT_Z or (p.z < LEG_TOP and near(p))):
                seen.add(y); st.append(y)
    keep = {f'{side}UpperLeg', f'{side}LowerLeg', f'{side}Foot', f'{side}Toes'}
    for v in seen:
        d = {k: w for k, w in W[v].items() if k in keep}
        if not d:
            d = {f'{side}Foot': 1.0} if co[v].z < P('ankle').z else {f'{side}LowerLeg': 1.0}
        W[v] = normalize(d)
        legv[v] = side
    print(f'[weights] {side} leg: {len(seen)} verts, top at z={max(co[v].z for v in seen) / HEIGHT:.3f} (unit)')

# 2) sleeves and hands (out past the shoulder): that arm's bones only, no chest/neck/skirt bleed from bone heat
n_sl = 0
for v in range(len(co)):
    p = co[v]
    if abs(p.x) > 0.100 * HEIGHT and p.z > 0.66 * HEIGHT:
        side = 'Left' if p.x > 0 else 'Right'
        keep = {f'{side}Shoulder', f'{side}UpperArm', f'{side}LowerArm', f'{side}Hand'}
        d = {k: w for k, w in W[v].items() if k in keep}
        if not d:
            d = {f'{side}Hand': 1.0} if abs(p.x) > P('wrist').x else {f'{side}LowerArm': 1.0}
        W[v] = normalize(d); n_sl += 1
print(f'[weights] sleeves/hands limited to their arm on {n_sl} verts')

# 2b) the flared cuff (frill and lace), which hangs from the elbow over the forearm, moves with the forearm as one
#     piece: no upper-arm weight from where it starts. Split between the two bones, half of it stayed behind when the
#     elbow bent, and your own first-person forearms (PlayerAvatarArmWeights.Forearms: triangles at least 90% forearm
#     and hand) kept only part of it.
CUFF_X = stretch_x(0.148) * HEIGHT     # where the cuff starts, as modelled at x 0.148 (unit), moved with the arm
n_cuff = 0
for v in range(len(co)):
    p = co[v]
    if abs(p.x) >= CUFF_X and p.z > 0.66 * HEIGHT:
        side = 'Left' if p.x > 0 else 'Right'
        d = dict(W[v])
        up = d.pop(f'{side}UpperArm', 0.0) + d.pop(f'{side}Shoulder', 0.0)
        if up > 0:
            d[f'{side}LowerArm'] = d.get(f'{side}LowerArm', 0.0) + up
            W[v] = normalize(d); n_cuff += 1
print(f'[weights] cuffs moved onto the forearm on {n_cuff} verts')

# 3) skirt region of the main dress island: procedural weights on the skirt chains
WAIST_Z = 0.640 * HEIGHT     # above: automatic weights
BLEND_Z = 0.580 * HEIGHT     # between BLEND_Z and WAIST_Z: blend auto -> skirt
HEM_Z = 0.165 * HEIGHT
def smooth(x):
    x = max(0.0, min(1.0, x)); return x * x * (3 - 2 * x)
def skirt_weights(p):
    t = max(0.0, min(1.0, (WAIST_Z - p.z) / (WAIST_Z - HEM_Z)))   # 0 at waist, 1 at hem
    ang = math.degrees(math.atan2(p.x, -p.y)) % 360.0
    dirs = {}
    for base, a in SKIRT_DIR.items():
        da = abs((ang - a + 180) % 360 - 180)
        w = max(0.0, math.cos(math.radians(da)))
        if w > 0: dirs[base] = w
    s = sum(dirs.values()); dirs = {k: v / s for k, v in dirs.items()}
    # along the chain: tent functions centred on each bone's middle (t = 1/6, 1/2, 5/6)
    seg = {}
    for i, c in enumerate((1 / 6, 1 / 2, 5 / 6)):
        w = max(0.0, 1.0 - abs(t - c) * 3.0)
        if t < 1 / 6 and i == 0: w = 1.0
        if t > 5 / 6 and i == 2: w = 1.0
        if w > 0: seg[i] = w
    s = sum(seg.values()); seg = {k: v / s for k, v in seg.items()}
    d = {}
    for base, wd in dirs.items():
        for i, ws in seg.items():
            d[f'{SKIRT_UNITY[base]}_{i + 1}'] = wd * ws
    # hips hold the waistband; thighs pull the front/sides a little so walking/kneeling doesn't punch through
    hips = 1.0 - smooth(t / 0.30)
    side_amt = smooth(abs(p.x) / (0.07 * HEIGHT))
    front = smooth((-p.y) / (0.06 * HEIGHT) + 0.5)
    thigh = 0.30 * math.sin(math.pi * min(1.0, t / 0.8)) * max(side_amt, front * 0.6)
    out = {k: v * (1.0 - hips - thigh) for k, v in d.items()}
    out['Hips'] = out.get('Hips', 0) + hips
    if thigh > 0:
        if abs(p.x) < 0.02 * HEIGHT:
            out['LeftUpperLeg'] = thigh / 2; out['RightUpperLeg'] = thigh / 2
        else:
            wl = smooth(0.5 + p.x / (0.06 * HEIGHT))
            out['LeftUpperLeg'] = thigh * wl; out['RightUpperLeg'] = thigh * (1 - wl)
    return normalize(out)

arm_bones = {f'{s}{b}' for s in ('Left', 'Right') for b in ('UpperArm', 'LowerArm', 'Hand')}
n_sk = 0
for v in islands[main]:
    p = co[v]
    if p.z >= WAIST_Z or v in legv: continue   # (T-pose: the sleeves are all well above the waist)
    sk = skirt_weights(p)
    a = smooth((WAIST_Z - p.z) / (WAIST_Z - BLEND_Z))
    if a < 1.0:
        auto = {k: w for k, w in W[v].items() if k not in arm_bones and not k.startswith('Skirt')}
        auto = normalize(auto) if auto else {'Hips': 1.0}
        mix = {k: auto.get(k, 0) * (1 - a) + sk.get(k, 0) * a for k in set(auto) | set(sk)}
        W[v] = normalize(mix)
    else:
        W[v] = sk
    n_sk += 1
print(f'[weights] skirt override on {n_sk} verts')

# 4) above the waist: no skirt bones, no leg bones on the bodice
for v in islands[main]:
    if co[v].z >= WAIST_Z:
        d = {k: w for k, w in W[v].items() if not k.startswith('Skirt') and k not in LEG}
        if d: W[v] = normalize(d)

# 4b) bone heat leaks the arms into the bodice and overskirt beside them (a sheet pulled up when the arm lifts):
#     on the dress, arm weight fades out from 0.035 to 0.055 (x HEIGHT) away from the arm bones
ARM_SEGS = {}
for un, *_ in MAP:
    if un.endswith(('UpperArm', 'LowerArm', 'Hand')):
        ARM_SEGS[un] = geo[un][:2]
TORSO_BY_Z = [(P('spine1').z, 'Hips'), (P('spine2').z, 'Spine'), (P('spine3').z, 'Chest'), (1e9, 'UpperChest')]
n_arm = 0
def is_sleeve(p): return abs(p.x) > 0.100 * HEIGHT and p.z > 0.66 * HEIGHT
for v in islands[main]:
    p = co[v]
    if is_sleeve(p) or v in legv: continue   # only the dress beside the arm, not the sleeve itself
    d = dict(W[v]); changed = False
    for b, (h, t) in ARM_SEGS.items():
        if b in d:
            k = 1.0 - smooth((seg_dist(p, h, t) - 0.035 * HEIGHT) / (0.020 * HEIGHT))
            if k < 1.0:
                d[b] *= k; changed = True
    if changed:
        d = {k: w for k, w in d.items() if w > 1e-4}
        if sum(d.values()) < 0.05:
            d[next(n for z, n in TORSO_BY_Z if p.z < z)] = 1.0
        W[v] = normalize(d); n_arm += 1
print(f'[weights] arm falloff on {n_arm} dress verts')

# 4c) the skirt's inner lining (from the hem in and up to the knees, facing inward or down) moves with the outer
#     skirt straight outside it at the same height, so it stays inside the skirt in any pose. With its own weights
#     (angle around the body + thigh pull) it swings out below the hem in a step or a crouch.
from mathutils.kdtree import KDTree
LINING_TOP = 0.36 * HEIGHT
def radial(p):
    r = Vector((p.x, p.y, 0.0)); return r.normalized() if r.length > 1e-6 else Vector((0, -1, 0))
inner, outer = [], []
for v in me.vertices:
    p = co[v.index]
    if p.z >= LINING_TOP + 0.06 * HEIGHT or v.index in legv: continue
    n = v.normal
    (inner if p.z < LINING_TOP and (n.dot(radial(p)) < -0.2 or n.z < -0.6) else outer).append(v.index)
# outer radius per (angle, height) bin, and a tree of the outer skirt to find the matching point in
rmax = {}
def key(p): return (int((math.degrees(math.atan2(p.x, -p.y)) % 360) // 10), int(p.z / (0.02 * HEIGHT)))
for i in outer:
    k = key(co[i]); rmax[k] = max(rmax.get(k, 0.0), Vector((co[i].x, co[i].y)).length)
kd_out = KDTree(len(outer))
for i in outer: kd_out.insert(co[i], i)
kd_out.balance()
for i in inner:
    p = co[i]; r = rmax.get(key(p))
    if r is None: continue
    target = radial(p) * r; target.z = p.z
    W[i] = dict(W[kd_out.find(target)[1]])
print(f'[weights] skirt lining: {len(inner)} verts follow the outer skirt ({len(outer)} outer verts)')

# 5) small loose pieces (curls, bows, frills, buttons, thumbs): rigid, copy the nearest main/limb vertex
big = set()
for i in order:
    if len(islands[i]) >= 150: big.update(islands[i])
from mathutils.kdtree import KDTree
kd = KDTree(len(big))
for v in big: kd.insert(co[v], v)
kd.balance()
for i in order:
    if len(islands[i]) >= 150: continue
    c = sum((co[v] for v in islands[i]), Vector()) / len(islands[i])
    # nearest big-island vertex to the piece's own closest point
    best = min(((kd.find(co[v])) for v in islands[i]), key=lambda r: r[2])
    src = W[best[1]]
    for v in islands[i]:
        W[v] = dict(src)

# 6) cap at 4 influences (Unity), renormalise, write back
for g in body.vertex_groups:
    pass
for un, *_ in MAP:
    if un not in vg:
        vg[un] = body.vertex_groups.new(name=un)
for g in list(body.vertex_groups):
    g.remove(list(range(len(me.vertices))))
unweighted = 0
for v in range(len(me.vertices)):
    d = sorted(W[v].items(), key=lambda kv: -kv[1])[:4]
    d = normalize(dict(d))
    if not d: unweighted += 1; continue
    for k, w in d.items():
        vg[k].add([v], w, 'REPLACE')
print(f'[weights] unweighted verts: {unweighted}')

# 7) the legs are one surface with the skirt's inner lining, joined at knee height inside the skirt: a step would
#    drag the lining with the shin. Cut along that join; the lining's side of the seam takes the lining's weights.
#    (The old A-pose model also had its sleeves fused to the bodice and cut free below the shoulder; this T-pose
#    model's sleeves don't touch the dress, and that cut would open the armpit, so it is gone.)
bm = bmesh.new(); bm.from_mesh(me)
dl = bm.verts.layers.deform.verify()
bm.verts.ensure_lookup_table(); bm.faces.ensure_lookup_table()
face_leg = {f: sum(v.index in legv for v in f.verts) * 2 > len(f.verts) for f in bm.faces}   # most corners on the leg
cut = [e for e in bm.edges if len(e.link_faces) == 2 and face_leg[e.link_faces[0]] != face_leg[e.link_faces[1]]]
bmesh.ops.split_edges(bm, edges=cut)
# after the split each copy of a seam vertex has faces on one side only; a lining-side copy still carries leg
# weights: give it those of its nearest lining neighbour that isn't a leg vertex
leg_ids = {g.index for g in body.vertex_groups if g.name in LEG}
def legness(v): return sum(w for g, w in v[dl].items() if g in leg_ids)
fixed = 0
for _ in range(4):
    for v in bm.verts:
        if not v.link_faces or any(face_leg.get(f, False) for f in v.link_faces): continue
        if legness(v) > 0.5:
            good = [e.other_vert(v) for e in v.link_edges if legness(e.other_vert(v)) < 0.5]
            if good:
                src = min(good, key=lambda n: (n.co - v.co).length)
                v[dl].clear()
                for g, w in src[dl].items(): v[dl][g] = w
                fixed += 1
bm.to_mesh(me); bm.free()
print(f'[weights] cut {len(cut)} leg-to-lining edges, re-weighted {fixed} lining seam verts')

# ---------------------------------------------------------------- tidy, save, export
for o in (meta, rig):
    o.hide_render = True
meta.hide_set(True)
body.data.name = 'Girl_Body'
bpy.ops.object.select_all(action='DESELECT')
save_clean(os.path.join(OUT, 'Girl_Rigged.blend'))
print('[out] saved blend')
# rest-pose check: with the rig at rest the skinned mesh must not move
dg = bpy.context.evaluated_depsgraph_get()
ev = body.evaluated_get(dg).data
mx = max((a.co - b.co).length for a, b in zip(ev.vertices, body.data.vertices))
print(f'[check] max rest-pose displacement {mx*1000:.3f} mm')
for un, *_ in MAP:
    pb = arm.pose.bones[un]
    dd = (pb.matrix - arm.data.bones[un].matrix_local)
    e = max(abs(dd[i][j]) for i in range(4) for j in range(4))
    if e > 1e-4: print('[check] bone off at rest', un, round(e, 5))
