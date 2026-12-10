"""SUPERSEDED on 2026-12-09 (commit 14) by Cici's Tripo model, cleaned and fitted by clean_perspective_frame.py.

Kept as the fallback if that swap is reverted, and because it still documents what the frame must be: the three
invariants (the opening exactly 24 x 32 cm, portrait; the origin at its centre; +Z out through it, away from the
holder) and the leg length (planted, the opening's centre 1.66 above the spike tips: why, at LEG_LENGTH below).
Reverting is not running this alone. It writes the same Models/CT_PerspectiveFrame.fbx, but the swap also changed
CT_FrameSetup (Depth 0.03 -> 0.0508, LegLength 1.38 -> 1.3722, SpikeLength 0.08 -> 0.0878) and gave the frame's
material the Tripo texture: revert commit 14 as a whole. Known: commit 9 found this model's light, meant for the
holder's side, on its +Z faces in Unity; commit 14's probe found those lit faces turned towards -Z by their winding,
so its triangles look wound inward (not taken further).

The perspective frame of the Cafe Terrace ("The Little Window"): a wooden frame on two legs with iron spikes.

Writes Assets/CafeTerrace/Models/CT_PerspectiveFrame.fbx. Nothing is modelled by hand: change a number below, run again.

    blender --background --factory-startup --python Assets/CafeTerrace/Tools~/make_perspective_frame.py

Then, in Unity: Tools > InnerFrame > Cafe Terrace > Perspective Frame > Make Assets (import settings).

Lengths are PLAYER metres: the prefab is scaled by the layout's rigScale when it is spawned, never here.
In Unity the origin is the centre of the opening, +Y is up and +Z goes out through the opening, away from the holder.
One mesh, one material slot. No texture: the colour is in the vertices, the way CT_Painted.shader reads the set's
baked light (stored as sqrt(colour / LIGHT_RANGE)), with a fixed soft light so the bars read as solid.

This folder ends in "~" so Unity does not import it. It lives here, not in Art/Source/CafeTerrace with the other
Blender scripts, because the branch that added it was limited to Assets/CafeTerrace (see docs/ASSETS.md).
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector

# ---- the numbers (player metres) ----
OPEN_W, OPEN_H = 0.24, 0.32     # the opening, portrait: the layout's painting view is 1122 x 1402
BAR = 0.04                      # width of each of the four bars; the outer frame is OPEN + 2 x BAR = 0.32 x 0.40
DEPTH = 0.03                    # thickness of the bars, front to back
LEG_LENGTH = 1.38               # below the bottom bar, without the spike
# Planted, the spike tips are on the ground, so the opening's centre stands OPEN_H / 2 + BAR + LEG_LENGTH + SPIKE_LENGTH
# = 1.66 above it. Planted where it was held (about 0.45 ahead of the eye), that puts the centre on the painting view's
# own axis, which looks 8 degrees UP (CT_Layout "painting", pitch 8), for a 1.60 eye: 1.60 + 0.445 x tan 8 = 1.66.
# So the opening frames the middle of the composition, awning to terrace. At 1.20 it stood at 1.48 and showed only
# the lower half, part of it below the picture's edge. CT_FrameSetup.LegLength must match (it places the plant anchor
# and the leg colliders).
LEG_TOP, LEG_BOTTOM = 0.032, 0.020   # the legs' square section, tapering down
SPIKE_LENGTH = 0.08
SPIKE_RADIUS = 0.012
SPIKE_SIDES = 8

WOOD = (0.36, 0.21, 0.10)       # linear colour, before the light
IRON = (0.07, 0.07, 0.08)
LIGHT_DIR = (0.35, 0.80, -0.50) # in Unity's axes: from above, a little from the holder's side
LIGHT_FLOOR = 0.55              # a face turned away from the light keeps this much
LIGHT_RANGE = 4.0               # CT_Painted.shader's _LightRange

NAME = "CT_PerspectiveFrame"
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Models", NAME + ".fbx")


def to_blender(x, y, z):
    """Unity (x right, y up, z forward) to Blender (x right, y forward, z up). The shape is the same on both sides of
    every axis, so the handedness flip between the two does not show; normals are recalculated after."""
    return Vector((x, z, y))


def box(bm, lo, hi, colour, top_half=None, bottom_half=None):
    """An axis-aligned box in Unity's axes; with top_half / bottom_half, a leg: square, tapering along y."""
    (x0, y0, z0), (x1, y1, z1) = lo, hi
    cx, cz = (x0 + x1) / 2, (z0 + z1) / 2
    ht = top_half if top_half is not None else None
    hb = bottom_half if bottom_half is not None else None
    def ring(y, half):
        if half is None:
            return [(x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1)]
        return [(cx - half, y, cz - half), (cx + half, y, cz - half), (cx + half, y, cz + half), (cx - half, y, cz + half)]
    bottom, top = ring(y0, hb), ring(y1, ht)
    quads = [bottom[::-1], top] + [[bottom[i], bottom[(i + 1) % 4], top[(i + 1) % 4], top[i]] for i in range(4)]
    for q in quads:
        face(bm, q, colour)


def cone(bm, centre_x, base_y, tip_y, radius, sides, colour):
    ring = [(centre_x + radius * math.cos(2 * math.pi * i / sides), base_y, radius * math.sin(2 * math.pi * i / sides))
            for i in range(sides)]
    tip = (centre_x, tip_y, 0.0)
    for i in range(sides):
        face(bm, [ring[i], ring[(i + 1) % sides], tip], colour)
    face(bm, ring, colour)


FACES = []


def face(bm, points, colour):
    # its own vertices, so every face keeps one flat colour
    f = bm.faces.new([bm.verts.new(to_blender(*p)) for p in points])
    FACES.append((f, colour))


def build():
    bm = bmesh.new()
    w, h, d = OPEN_W / 2, OPEN_H / 2, DEPTH / 2
    box(bm, (-w - BAR, h, -d), (w + BAR, h + BAR, d), WOOD)            # top bar
    box(bm, (-w - BAR, -h - BAR, -d), (w + BAR, -h, d), WOOD)          # bottom bar
    box(bm, (-w - BAR, -h, -d), (-w, h, d), WOOD)                      # left bar
    box(bm, (w, -h, -d), (w + BAR, h, d), WOOD)                        # right bar
    leg_top, leg_bottom = -h - BAR, -h - BAR - LEG_LENGTH
    for side in (-1, 1):
        x = side * (w + BAR / 2)
        box(bm, (x, leg_bottom, 0), (x, leg_top, 0), WOOD, top_half=LEG_TOP / 2, bottom_half=LEG_BOTTOM / 2)
        cone(bm, x, leg_bottom, leg_bottom - SPIKE_LENGTH, SPIKE_RADIUS, SPIKE_SIDES, IRON)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    light = Vector(to_blender(*LIGHT_DIR)).normalized()
    colours = bm.loops.layers.float_color.new("Col")
    uv = bm.loops.layers.uv.new("UVMap")
    for f, colour in FACES:
        shade = LIGHT_FLOOR + (1 - LIGHT_FLOOR) * max(0.0, f.normal.dot(light))
        stored = [math.sqrt(min(1.0, c * shade / LIGHT_RANGE)) for c in colour]
        for loop in f.loops:
            loop[colours] = (*stored, 1.0)
            loop[uv].uv = (0.5, 0.5)
    bmesh.ops.triangulate(bm, faces=bm.faces)

    mesh = bpy.data.meshes.new(NAME)
    bm.to_mesh(mesh)
    triangles = len(bm.faces)
    bm.free()
    mesh.materials.append(bpy.data.materials.new("CT_Frame"))
    obj = bpy.data.objects.new(NAME, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj, triangles


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    out = os.path.abspath(args[args.index("--out") + 1] if "--out" in args else OUT)
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o)
    obj, triangles = build()
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    os.makedirs(os.path.dirname(out), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=out, use_selection=True, object_types={"MESH"},
        axis_forward="-Z", axis_up="Y", bake_space_transform=True,
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
        mesh_smooth_type="FACE", colors_type="LINEAR", add_leaf_bones=False, bake_anim=False)
    print(f"CT_FRAME|{out}|triangles {triangles}|outer {OPEN_W + 2 * BAR:.3f} x {OPEN_H + 2 * BAR:.3f}"
          f"|opening {OPEN_W:.3f} x {OPEN_H:.3f}|spike tips at y {-OPEN_H / 2 - BAR - LEG_LENGTH - SPIKE_LENGTH:.3f}")


if __name__ == "__main__":
    main()
