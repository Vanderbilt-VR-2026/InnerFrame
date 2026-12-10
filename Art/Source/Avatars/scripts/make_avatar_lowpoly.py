"""A player avatar's Tripo HD export (T-pose, ~4.8M triangles, 4K textures) -> the ~25k-triangle model that
Girl/scripts/build_girl_rig.py or Boy/scripts/build_boy_rig.py rigs.

    Blender -b --factory-startup -P make_avatar_lowpoly.py -- <girl|boy> <HD.glb> <out.glb> [target_tris=25000]

The HD GLBs are ~150 MB each and are not in the repo (InnerFrame-Player-Avatars-HD.zip: Girl/Avatar_Girl_HD.glb,
Boy/Avatar_Boy_HD.glb); their outputs, Girl/girl tripo model.glb and Boy/boy tripo model.glb, are.

1. Weld: the GLB splits the surface along every UV seam (226k open edges), which the decimator won't collapse.
   Welded, it is one closed surface. UVs are per corner, so the textures still fit.
2. Collapse-decimate to the target, keeping more triangles at the shoulders/armpits, elbows, wrists, hands, hips,
   ankles and the face (a vertex group of weights, inverted: the decimator reads weights as "simplify here").
   The UVs and the HD textures carry over; nothing is re-baked.
Landmarks are in unit space (1.0 tall, feet at z=0, front -Y, the character's left +X), measured on this model.
"""
import bpy, bmesh, sys, time
from mathutils import Vector

args = sys.argv[sys.argv.index('--') + 1:]
WHO, SRC, OUT = args[0], args[1], args[2]
TARGET = int(args[3]) if len(args) > 3 else 25000
t0 = time.time()
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=SRC)
o = [o for o in bpy.context.scene.objects if o.type == 'MESH'][0]
for e in [e for e in bpy.context.scene.objects if e.type == 'EMPTY']:
    o.matrix_world = o.matrix_world.copy(); o.parent = None; bpy.data.objects.remove(e)
bpy.context.view_layer.objects.active = o; o.select_set(True)
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
me = o.data
bm = bmesh.new(); bm.from_mesh(me); nb = len(bm.verts)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.00005)
bm.to_mesh(me); bm.free()
print(f'[weld] {nb} -> {len(me.vertices)} verts')
tris0 = sum(len(p.vertices) - 2 for p in me.polygons)

# Joints, measured on each model: (x, y, z, radius, weight), mirrored on x; then the hands (|x| past HANDS_X, above
# HANDS_Z) and the face. The Girl's knees are hidden under her skirt; the Boy's show.
PROFILES = {
    'girl': dict(SPHERES=[
        (0.075, 0.0, 0.735, 0.045, 1.0),   # shoulder + armpit
        (0.155, 0.0, 0.750, 0.030, 0.8),   # elbow
        (0.225, 0.0, 0.745, 0.022, 0.8),   # wrist
        (0.045, 0.0, 0.555, 0.040, 0.5),   # hip joint (under the dress)
        (0.030, 0.0, 0.065, 0.030, 0.6),   # ankle
    ], HANDS_X=0.23, HANDS_Z=0.70),
    'boy': dict(SPHERES=[
        (0.100, 0.03, 0.770, 0.050, 1.0),  # shoulder + armpit
        (0.220, 0.03, 0.765, 0.035, 0.8),  # elbow
        (0.345, 0.01, 0.750, 0.025, 0.8),  # wrist
        (0.055, 0.02, 0.490, 0.050, 0.6),  # hip joint + crotch
        (0.065, 0.00, 0.270, 0.045, 0.8),  # knee
        (0.080, 0.01, 0.070, 0.035, 0.6),  # ankle
    ], HANDS_X=0.35, HANDS_Z=0.70),
}
prof = PROFILES[WHO]
buckets = {}
for v in me.vertices:
    p = v.co; w = 0.0
    for (x, y, z, r, wt) in prof['SPHERES']:
        for sx in (1, -1):
            d = (p - Vector((x * sx, y, z))).length
            if d < r: w = max(w, wt * (1 - (d / r) ** 2))
    if abs(p.x) > prof['HANDS_X'] and p.z > prof['HANDS_Z']: w = max(w, 0.9)  # hands
    if p.z > 0.84 and abs(p.x) < 0.065 and p.y < -0.01: w = max(w, 0.6)        # face
    if w > 0: buckets.setdefault(round(w, 2), []).append(v.index)
vg = o.vertex_groups.new(name='protect')
for w, idx in buckets.items(): vg.add(idx, w, 'REPLACE')

m = o.modifiers.new('dec', 'DECIMATE')
m.decimate_type = 'COLLAPSE'; m.ratio = TARGET / tris0; m.use_collapse_triangulate = True
m.vertex_group = 'protect'; m.vertex_group_factor = 1.0; m.invert_vertex_group = True
bpy.ops.object.modifier_apply(modifier='dec')
o.vertex_groups.clear()
print(f'[decimate] {tris0} -> {sum(len(p.vertices) - 2 for p in me.polygons)} tris in {time.time() - t0:.0f}s')
bpy.ops.export_scene.gltf(filepath=OUT, export_format='GLB')
