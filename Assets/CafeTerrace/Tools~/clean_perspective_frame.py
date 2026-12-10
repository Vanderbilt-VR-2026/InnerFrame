"""The perspective frame of the Cafe Terrace ("The Little Window"), from Cici's Tripo model: cleaned, fitted, exported.

Writes Assets/CafeTerrace/Models/CT_PerspectiveFrame.fbx and Assets/CafeTerrace/Textures/CT_PerspectiveFrame.png from
the Tripo GLB (vincent-paint.glb, generated on Cici's paid Tripo plan on 2026-12-09; kept outside the repo):

    blender --background --factory-startup --python Assets/CafeTerrace/Tools~/clean_perspective_frame.py -- --glb <file.glb>

  --measure   measure only: print what the cleaned mesh measures, write nothing (to set the numbers below)
  --budget    1500 (default) or 1000: triangles per kind of part, see BUDGETS

Then, in Unity: Tools > InnerFrame > Cafe Terrace > Perspective Frame > Build Prefab.

It replaces make_perspective_frame.py (kept, superseded) and keeps its three invariants, in Unity's axes and player
metres: the opening is exactly OPEN_W x OPEN_H, portrait; the origin is the centre of the opening; +Z points out
through the opening, away from the holder. CT_Checks measures all three on the mesh.

Tripo's opening is landscape (0.275 x 0.209 of its 1.0 height), so no uniform scale meets the first: the model is
stretched in three bands of its height. The frame (above Y_FRAME) by SX across and SY up, so its opening is 24 x 32;
the iron spikes and their collars (below Y_SPIKES) by SX every way, so they keep their shape; the wooden leg shafts
between the two by whatever puts the spike tips CENTRE_HEIGHT below the opening's centre. Its brackets and bolts face
the holder: Tripo put them on its front, its +Z, and the frame's +Z points away from the holder, so Tripo's +Z becomes
the frame's -Z (turned 180 degrees from Tripo's own axes; see the axes below).

Order: merge by distance BEFORE the decimate (Tripo splits every UV island off: decimated split, it tears along the
seams), then straighten the opening's sides (Tripo's lean: see straighten), then fit, then decimate part by part with
the opening's edge held, then fit again on what is left (the decimate moves the tips and edges a little).

No light comes from Unity: CT_Painted.shader multiplies the texture by a light baked into the vertex colours (stored
as sqrt(light / LIGHT_RANGE)), as for the set. The light here is fixed, from above and from the holder's side, so
the side the holder sees is the brighter one; the script measures that, texture included, and stops if it is not.

Lengths are PLAYER metres: the prefab is scaled by the layout's rigScale when it is spawned, never here.
This folder ends in "~" so Unity does not import it.
"""
import datetime
import hashlib
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

# ---- the invariants (player metres, Unity's axes); CT_FrameSetup has the same numbers and CT_Checks measures them
OPEN_W, OPEN_H = 0.24, 0.32     # the opening, portrait: the layout's painting view is 1122 x 1402
BAR = 0.04                      # the side posts' width (Tripo's, at SX: 4.0 cm); the grip and the bars' colliders use it
CENTRE_HEIGHT = 1.66            # planted, the opening's centre stands this high over the spike tips (commit 9)
# Measured on the cleaned mesh by this script (--measure) and copied into CT_FrameSetup, which places the plant anchor
# and the leg colliders from them: the export stops if the mesh and these disagree by more than TOLERANCE.
DEPTH = 0.0508                  # front to back, the frame above the legs (the brackets and their bolts included)
SPIKE_LENGTH = 0.0878           # the iron spike, tip to collar
LEG_LENGTH = round(CENTRE_HEIGHT - OPEN_H / 2 - BAR - SPIKE_LENGTH, 4)   # what is left: below the bar, above the spike
TOLERANCE = 0.0005

# ---- the source, measured once (commit 14, phase 1), in its own units: glTF, Y up, 1.0 tall, +Z its front
Y_SPIKES = 0.116                # below: the spikes and their collars
Y_FRAME = 0.686                 # above: the frame, its joints and brackets; between the two only the leg shafts
MERGE_DISTANCE = 1e-5
SOURCE_OPENING = (-0.0005, 0.8545, 0.275, 0.209)   # centre x, centre y, width, height: where the fit starts

# ---- triangles per part, by kind (a part is one connected piece after the merge)
# "1000" flattens: the 16 bolt heads go (the texture still paints them on the brackets). Seen at 40 cm (commit 14,
# renders c14_40cm_*), that reads flat from the side and turns the round pegs into points, so the frame is built at
# "1500": the bolts kept as raised heads, the two pegs on the holder's side round, the bars a little coarser.
BUDGETS = {
    "1000": {"post": 150, "bar": 100, "leg": 48, "spike": 20, "bracket": 24, "peg": 20, "ring": 20, "plate": 12, "bolt": 0},
    "1500": {"post": 190, "bar": 80, "leg": 36, "spike": 24, "bracket": 40, "peg": 80, "ring": 24, "plate": 16, "bolt": 22},
}
KINDS = ["post", "bar", "leg", "spike", "bracket", "peg", "ring", "plate", "bolt"]
FLAT_KINDS = ["post", "bar", "bracket", "plate"]   # hard edges kept in the light; the others are shaded round
RIM, RIM_FACTOR = 0.004, 10.0   # metres round the opening's outline, and how strongly the decimate keeps those vertices

# ---- the light (Unity's axes)
LIGHT_DIR = (0.35, 0.80, -0.50)   # from above, from the holder's side (-Z)
LIGHT_FLOOR = 0.55                # a face turned away from it keeps this much
LIGHT_GAIN = 2.0                  # the texture is dark (Tripo's wood, sRGB mean 0.35): this brings it near the set's
LIGHT_TINT = (1.0, 0.88, 0.72)    # warm, as the cafe's gas light
LIGHT_RANGE = 4.0                 # CT_Painted.shader's _LightRange
SHARP_ANGLE = 40.0                # degrees: edges sharper than this keep their own normal (bars), others are smooth (legs)
TEXTURE_SIZE = 1024               # from Tripo's 4096

NAME = "CT_PerspectiveFrame"
HERE = os.path.dirname(os.path.abspath(__file__))
OUT_FBX = os.path.normpath(os.path.join(HERE, "..", "Models", NAME + ".fbx"))
OUT_PNG = os.path.normpath(os.path.join(HERE, "..", "Textures", NAME + ".png"))
FIXED_TIME = datetime.datetime(2026, 12, 9, 12, 0, 0)


# ---------------- axes ----------------
# glTF (x, y, z) comes into Blender as (x, -z, y). Blender (x, y, z) reaches Unity, through the FBX settings in
# export() and Unity's own change of handedness, as (x, z, y): measured, not assumed (commit 14: an export written as
# if it were (-x, z, -y) arrived turned 180 degrees, its light on +Z by CT_Checks and by the faces' places).
def gltf_from_blender(b):
    return np.stack([b[:, 0], b[:, 2], -b[:, 1]], axis=1)


def blender_from_unity(u):
    return np.stack([u[:, 0], u[:, 2], u[:, 1]], axis=1)


def unity_from_blender(b):
    return np.stack([b[:, 0], b[:, 2], b[:, 1]], axis=1)


# ---------------- the fit: source (glTF) -> Unity, player metres ----------------
class Fit:
    def __init__(self, y0, sx, sy, xc, yc):
        self.y0, self.sx, self.sy, self.xc, self.yc, self.zshift = y0, sx, sy, xc, yc, 0.0

    def bands(self):
        ys, yf = Y_SPIKES - self.y0, Y_FRAME - self.y0
        leg = (CENTRE_HEIGHT - ys * self.sx - (self.yc - self.y0 - yf) * self.sy) / (yf - ys)
        return ys, yf, leg

    def forward(self, g):
        ys, yf, leg = self.bands()
        y = g[:, 1] - self.y0
        up = np.where(y <= ys, y * self.sx, np.where(y <= yf, ys * self.sx + (y - ys) * leg, ys * self.sx + (yf - ys) * leg + (y - yf) * self.sy))
        # Tripo's front (+Z) to the frame's -Z, the holder's side: z changes sign, x stays (seen from its front, as Tripo)
        return np.stack([(g[:, 0] - self.xc) * self.sx, up - CENTRE_HEIGHT, -g[:, 2] * self.sx - self.zshift], axis=1)

    def inverse(self, u):
        ys, yf, leg = self.bands()
        up = u[:, 1] + CENTRE_HEIGHT
        a, b = ys * self.sx, ys * self.sx + (yf - ys) * leg
        y = np.where(up <= a, up / self.sx, np.where(up <= b, ys + (up - a) / leg, yf + (up - b) / self.sy))
        return np.stack([u[:, 0] / self.sx + self.xc, y + self.y0, -(u[:, 2] + self.zshift) / self.sx], axis=1)


def faces_of(mesh):
    return [tuple(p.vertices) for p in mesh.polygons]


class Rays:
    """The opening measured as CT_Checks.Model measures it: rays along z, 0.1 mm steps out from the origin."""
    STEP = 0.0001

    def __init__(self, u, faces):
        self.bvh = BVHTree.FromPolygons([Vector(p) for p in u], faces)

    def hit(self, x, y):
        return self.bvh.ray_cast(Vector((x, y, -1.0)), Vector((0.0, 0.0, 1.0)), 3.0)[0] is not None

    def edge(self, dx, dy):
        for k in range(4000):
            if self.hit(dx * k * self.STEP, dy * k * self.STEP):
                return k * self.STEP
        return float("nan")

    def opening(self):
        r, l, t, b = self.edge(1, 0), self.edge(-1, 0), self.edge(0, 1), self.edge(0, -1)
        mm = 0.001
        corners = not (self.hit(r - mm, t - mm) or self.hit(-l + mm, t - mm) or self.hit(r - mm, -b + mm) or self.hit(-l + mm, -b + mm))
        return r, l, t, b, corners


def straighten(g, faces):
    """Tripo's opening is not quite a rectangle: its side posts lean, about 2 mm a side wider at the bottom than on the
    middle line and a little narrower at the top, which closes its top corners to the 1 mm CT_Checks leaves them.
    Each height is scaled across, the left and right halves apart, so both inner edges run straight up from where they
    cross the middle line. Above and below the opening, a height takes the nearest edge row's scale (the legs: the
    bottom row's), so nothing is cut or shifted along y. Source units; returns the new positions and the scales."""
    cx, cy, w0, h0 = SOURCE_OPENING
    bvh = BVHTree.FromPolygons([Vector(p) for p in g], faces)

    def hit(x, y):
        return bvh.ray_cast(Vector((x, y, -1.0)), Vector((0.0, 0.0, 1.0)), 3.0)[0] is not None

    def edge(x, y, dx, dy):
        k = 0
        while not hit(x + dx * k * 1e-4, y + dy * k * 1e-4):
            k += 1
        lo, hi = (k - 1) * 1e-4, k * 1e-4
        for _ in range(12):
            mid = (lo + hi) / 2
            lo, hi = (lo, mid) if hit(x + dx * mid, y + dy * mid) else (mid, hi)
        return hi

    bottom, top = cy - edge(cx, cy, 0, -1), cy + edge(cx, cy, 0, 1)
    rows = np.linspace(bottom + 0.0015, top - 0.0015, 41)
    right = np.array([edge(cx, y, 1, 0) for y in rows])
    left = np.array([edge(cx, y, -1, 0) for y in rows])
    kr = np.interp(cy, rows, right) / right
    kl = np.interp(cy, rows, left) / left
    k = np.where(g[:, 0] >= cx, np.interp(g[:, 1], rows, kr), np.interp(g[:, 1], rows, kl))
    out = g.copy()
    out[:, 0] = cx + (g[:, 0] - cx) * k
    print(f"CT_FRAME|straighten|{len(rows)} rows from y {rows[0]:.4f} to {rows[-1]:.4f}: right edge {right.min():.4f} to {right.max():.4f}, "
          f"left {left.min():.4f} to {left.max():.4f} from x {cx}; scales across {min(kr.min(), kl.min()):.4f} to {max(kr.max(), kl.max()):.4f}")
    return out


def fit(g, faces, f=None):
    """Scale and place the source so the opening is OPEN_W x OPEN_H round the origin and the tips CENTRE_HEIGHT below."""
    cx, cy, w0, h0 = SOURCE_OPENING
    f = f or Fit(float(g[:, 1].min()), OPEN_W / w0, OPEN_H / h0, cx, cy)
    f.y0 = float(g[:, 1].min())
    for _ in range(4):
        u = f.forward(g)
        r, l, t, b, _ = Rays(u, faces).opening()
        sx, sy = f.sx, f.sy
        f.xc += (r - l) / 2 / sx
        f.yc += (t - b) / 2 / sy
        f.sx *= OPEN_W / (r + l)
        f.sy *= OPEN_H / (t + b)
    f.zshift = 0.0
    z = f.forward(g)[:, 2]
    f.zshift = float(z.max() + z.min()) / 2
    return f


# ---------------- Blender helpers ----------------
def verts(ob):
    a = np.zeros(len(ob.data.vertices) * 3)
    ob.data.vertices.foreach_get("co", a)
    return a.reshape(-1, 3)


def set_verts(ob, b):
    ob.data.vertices.foreach_set("co", b.astype(np.float64).ravel())
    ob.data.update()


def triangles(ob):
    return sum(len(p.vertices) - 2 for p in ob.data.polygons)


def only(ob):
    bpy.ops.object.mode_set(mode="OBJECT") if bpy.context.object and bpy.context.object.mode != "OBJECT" else None
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob


def load(glb):
    """The Tripo mesh, its vertices merged by distance, and its base colour image."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=glb)
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    if len(meshes) != 1:
        raise SystemExit(f"expected one mesh in {glb}, found {len(meshes)}")
    ob = meshes[0]
    only(ob)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    image = next(n.image for m in ob.data.materials for n in m.node_tree.nodes if n.type == "TEX_IMAGE" and n.image)
    before = len(ob.data.vertices)
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=MERGE_DISTANCE)
    bm.to_mesh(ob.data)
    bm.free()
    print(f"CT_FRAME|source|{before} vertices, {triangles(ob)} triangles; merged by distance {MERGE_DISTANCE}: {len(ob.data.vertices)} vertices")
    return ob, image


def kind_of(size, top):
    """What a part is, from its size in the source (x, y, z: across, up, front to back) and its top."""
    if max(size) < 0.013:
        return "bolt"
    if top < 0.102 and size[1] > 0.05:
        return "spike"
    if size[1] > 0.5:
        return "leg"
    if size[1] > 0.25:
        return "post"
    if size[0] > 0.25:
        return "bar"
    if max(size) > 0.05:
        return "bracket"
    if min(size) < 0.01:
        return "plate"
    return "peg" if max(size) < 0.025 else "ring"   # the round pegs at the bottom bar; the rings round the legs


def rim_of(p):
    """The vertices on the opening's edge: on the bars' inner faces, within RIM of the opening's outline."""
    u = unity_from_blender(verts(p))
    w, h = OPEN_W / 2, OPEN_H / 2
    ax, ay = np.abs(u[:, 0]), np.abs(u[:, 1])
    sides = (np.abs(ax - w) < RIM) & (ay < h + RIM)
    ends = (np.abs(ay - h) < RIM) & (ax < w + RIM)
    return [int(i) for i in np.nonzero(sides | ends)[0]]


def decimate(ob, f, budget):
    """Part by part: each to its kind's number of triangles (0: the part goes). Returns the parts kept, by kind."""
    only(ob)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.separate(type="LOOSE")
    bpy.ops.object.mode_set(mode="OBJECT")
    parts = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    counts, kept = {k: [0, 0, 0] for k in KINDS}, []
    for p in parts:
        g = f.inverse(unity_from_blender(verts(p)))
        size, top = g.max(0) - g.min(0), g[:, 1].max()
        kind = kind_of(size, top)
        target, n0 = BUDGETS[budget][kind], triangles(p)
        counts[kind][0] += 1
        counts[kind][1] += n0
        if target == 0:
            bpy.data.objects.remove(p)
            continue
        m = p.modifiers.new("decimate", "DECIMATE")
        m.decimate_type = "COLLAPSE"
        m.ratio = min(1.0, target / n0)
        m.use_collapse_triangulate = True
        rim = rim_of(p)
        if rim:
            # the opening's own edges: kept where they are (Blender: a vertex weighted 0 costs more to collapse)
            group = p.vertex_groups.new(name="rim")
            group.add(rim, 1.0, "REPLACE")
            m.vertex_group, m.invert_vertex_group, m.vertex_group_factor = group.name, True, RIM_FACTOR
        only(p)
        bpy.ops.object.modifier_apply(modifier=m.name)
        k = p.data.attributes.new("kind", "INT", "FACE")
        k.data.foreach_set("value", [KINDS.index(kind)] * len(p.data.polygons))
        counts[kind][2] += triangles(p)
        kept.append(p)
    bpy.ops.object.select_all(action="DESELECT")
    for p in kept:
        p.select_set(True)
    bpy.context.view_layer.objects.active = kept[0]
    bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    for kind, (n, before, after) in counts.items():
        print(f"CT_FRAME|decimate {budget}|{kind}: {n} parts, {before} -> {after} triangles")
    return ob


# ---------------- the texture ----------------
def srgb_to_linear(c):
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def linear_to_srgb(c):
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(np.clip(c, 0, None), 1 / 2.4) - 0.055)


def texture(image):
    """Tripo's base colour, 4096 -> TEXTURE_SIZE: each pixel the mean of its block, averaged in linear light."""
    w, h = image.size
    px = np.empty(w * h * image.channels, dtype=np.float32)
    image.pixels.foreach_get(px)   # a JPEG: the stored sRGB values, not converted
    px = px.reshape(h, w, image.channels)[:, :, :3].astype(np.float64)
    k = w // TEXTURE_SIZE
    lin = srgb_to_linear(px).reshape(TEXTURE_SIZE, k, TEXTURE_SIZE, k, 3).mean(axis=(1, 3))
    return lin   # rows bottom-up, as Blender keeps them


def save_png(lin, path):
    srgb = np.round(np.clip(linear_to_srgb(lin), 0, 1) * 255) / 255
    img = bpy.data.images.new(NAME + "_out", TEXTURE_SIZE, TEXTURE_SIZE, alpha=False)
    rgba = np.concatenate([srgb, np.ones(srgb.shape[:2] + (1,))], axis=2)
    img.pixels.foreach_set(rgba.astype(np.float32).ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    os.makedirs(os.path.dirname(path), exist_ok=True)
    img.save()


# ---------------- the light ----------------
def bake(ob):
    """Smooth across soft edges, sharp across hard ones; then each corner's light from its own normal."""
    only(ob)
    if ob.data.has_custom_normals:
        bpy.ops.mesh.customdata_custom_splitnormals_clear()
    ob.data.shade_smooth()
    ob.data.set_sharp_from_angle(angle=math.radians(SHARP_ANGLE))
    # round parts (bolt heads, pegs, legs, spikes) stay smooth all over: decimated to a few triangles, an edge split
    # by angle shows them as cut stones; the flat ones (bars, posts, brackets, plates) keep their hard edges
    kinds = np.zeros(len(ob.data.polygons), dtype=np.int64)
    if "kind" in ob.data.attributes:   # not decimated (the comparison's uncleaned mesh): every edge as the angle says
        ob.data.attributes["kind"].data.foreach_get("value", kinds)
    flat = np.isin(kinds, [KINDS.index(k) for k in FLAT_KINDS])
    loop_edge = np.zeros(len(ob.data.loops), dtype=np.int64)
    ob.data.loops.foreach_get("edge_index", loop_edge)
    loop_face = np.repeat(np.arange(len(ob.data.polygons)), [len(p.vertices) for p in ob.data.polygons])
    on_flat = np.zeros(len(ob.data.edges), dtype=bool)
    on_flat[loop_edge[flat[loop_face]]] = True
    sharp = ob.data.attributes.get("sharp_edge")
    if sharp is not None:
        s = np.zeros(len(ob.data.edges), dtype=bool)
        sharp.data.foreach_get("value", s)
        sharp.data.foreach_set("value", s & on_flat)
    n = np.zeros(len(ob.data.loops) * 3)
    ob.data.corner_normals.foreach_get("vector", n)
    n = unity_from_blender(n.reshape(-1, 3))
    light_dir = np.array(LIGHT_DIR) / np.linalg.norm(LIGHT_DIR)
    shade = LIGHT_FLOOR + (1 - LIGHT_FLOOR) * np.clip(n @ light_dir, 0, None)
    light = LIGHT_GAIN * shade[:, None] * np.array(LIGHT_TINT)[None, :]
    stored = np.sqrt(np.clip(light / LIGHT_RANGE, 0, 1))
    for a in list(ob.data.color_attributes):
        ob.data.color_attributes.remove(a)
    col = ob.data.color_attributes.new("Col", "FLOAT_COLOR", "CORNER")
    col.data.foreach_set("color", np.concatenate([stored, np.ones((len(stored), 1))], axis=1).astype(np.float32).ravel())
    ob.data.color_attributes.active_color = col
    ob.data.color_attributes.render_color_index = ob.data.color_attributes.active_color_index
    return light


# ---------------- measuring ----------------
def measure(ob, tex_lin, light):
    """Everything CT_Checks.Model measures, on this mesh, plus the light by side. Unity's axes, player metres."""
    u = unity_from_blender(verts(ob))
    faces = faces_of(ob.data)
    r, l, t, b, corners = Rays(u, faces).opening()
    rays = Rays(u, faces)
    lowest = float(u[:, 1].min())
    kinds = np.zeros(len(ob.data.polygons), dtype=np.int64)
    ob.data.attributes["kind"].data.foreach_get("value", kinds)
    spike_verts = sorted({v for p, k in zip(ob.data.polygons, kinds) if KINDS[k] == "spike" for v in p.vertices})
    spike = float(u[spike_verts, 1].max()) - lowest
    bars = u[u[:, 1] > -(OPEN_H / 2 + BAR) + 0.001]
    out = {
        "triangles": triangles(ob), "vertices": len(ob.data.vertices), "corners": len(ob.data.loops),
        "opening": (l + r, t + b), "centre_off": ((r - l) / 2, (t - b) / 2), "corners_open": corners,
        "bars_outside": rays.hit(r + 0.001, 0) and rays.hit(0, t + 0.001) and rays.hit(-l - 0.001, 0) and rays.hit(0, -b - 0.001),
        "lowest": lowest, "spike": spike, "depth": float(bars[:, 2].max() - bars[:, 2].min()),
        "z": (float(u[:, 2].min()), float(u[:, 2].max())), "x": (float(u[:, 0].min()), float(u[:, 0].max())), "top": float(u[:, 1].max()),
    }
    # the light the eye gets, texture x light, area-weighted, by which way each triangle faces
    ob.data.calc_loop_triangles()
    uv = np.zeros(len(ob.data.loops) * 2)
    ob.data.uv_layers.active.data.foreach_get("uv", uv)
    uv = uv.reshape(-1, 2)
    lum = np.array([0.2126, 0.7152, 0.0722])
    side = {"-Z": [0.0, 0.0], "+Z": [0.0, 0.0]}
    for tri in ob.data.loop_triangles:
        p = u[list(tri.vertices)]
        cr = np.cross(p[1] - p[0], p[2] - p[0])
        area = np.linalg.norm(cr) / 2
        if area < 1e-12:
            continue
        nz = -cr[2] / (2 * area)   # Blender's winding in Unity's (mirrored) axes: the outward normal is -cr
        if abs(nz) < 0.5:
            continue
        seen = 0.0
        for li in tri.loops:
            x, y = np.clip((uv[li] % 1.0) * TEXTURE_SIZE, 0, TEXTURE_SIZE - 1).astype(int)
            seen += float(tex_lin[y, x] * light[li] @ lum) / 3
        s = side["-Z" if nz < 0 else "+Z"]
        s[0] += area
        s[1] += area * seen
    out["seen"] = {k: v[1] / max(v[0], 1e-12) for k, v in side.items()}
    out["seen_area"] = {k: v[0] for k, v in side.items()}
    return out


def report(m, f):
    ys, yf, leg = f.bands()
    w, h = m["opening"]
    print(f"CT_FRAME|fit|across SX {f.sx:.5f}; frame up SY {f.sy:.5f}; leg shafts up {leg:.5f}; source opening centre ({f.xc:.5f}, {f.yc:.5f}); z shift {f.zshift * 1000:.2f} mm")
    print(f"CT_FRAME|mesh|{m['triangles']} triangles, {m['vertices']} vertices, {m['corners']} corners; x {m['x'][0]:.4f} to {m['x'][1]:.4f}, y {m['lowest']:.4f} to {m['top']:.4f}, z {m['z'][0]:.4f} to {m['z'][1]:.4f}")
    print(f"CT_FRAME|opening|{w * 100:.2f} x {h * 100:.2f} cm, centre off ({m['centre_off'][0] * 1000:.2f}, {m['centre_off'][1] * 1000:.2f}) mm, corners open {m['corners_open']}, bars just outside {m['bars_outside']}")
    print(f"CT_FRAME|planted|tips {-m['lowest']:.4f} below the centre; spike {m['spike']:.4f}; so LEG_LENGTH = {CENTRE_HEIGHT:.2f} - {OPEN_H / 2:.2f} - {BAR:.2f} - {m['spike']:.4f} = {-m['lowest'] - OPEN_H / 2 - BAR - m['spike']:.4f}")
    print(f"CT_FRAME|depth|{m['depth'] * 100:.2f} cm above y {-(OPEN_H / 2 + BAR):.3f}; whole mesh z centred off by {(m['z'][0] + m['z'][1]) / 2 * 1000:.2f} mm")
    print(f"CT_FRAME|light|texture x light, area-weighted luminance: facing -Z (the holder) {m['seen']['-Z']:.4f} over {m['seen_area']['-Z'] * 1e4:.0f} cm2, facing +Z {m['seen']['+Z']:.4f} over {m['seen_area']['+Z'] * 1e4:.0f} cm2")


def check(m):
    """The numbers above against the invariants and the constants CT_FrameSetup copies. Returns what is wrong."""
    w, h = m["opening"]
    tips = OPEN_H / 2 + BAR + LEG_LENGTH + SPIKE_LENGTH
    wrong = []
    if abs(w - OPEN_W) > TOLERANCE or abs(h - OPEN_H) > TOLERANCE or not m["corners_open"]:
        wrong.append(f"opening {w:.4f} x {h:.4f}, corners open {m['corners_open']}")
    if max(abs(c) for c in m["centre_off"]) > TOLERANCE:
        wrong.append(f"the origin is {m['centre_off']} off the opening's centre")
    if abs(-m["lowest"] - tips) > TOLERANCE:
        wrong.append(f"tips {-m['lowest']:.4f} below the centre, the constants say {tips:.4f}")
    if abs(m["spike"] - SPIKE_LENGTH) > TOLERANCE:
        wrong.append(f"spike {m['spike']:.4f}, SPIKE_LENGTH {SPIKE_LENGTH}")
    if abs(m["depth"] - DEPTH) > TOLERANCE or abs(m["z"][0] + m["z"][1]) > TOLERANCE:
        wrong.append(f"depth {m['depth']:.4f} (DEPTH {DEPTH}), z {m['z']}")
    if not m["seen"]["-Z"] > m["seen"]["+Z"]:
        wrong.append(f"the holder's side is not the brighter: {m['seen']}")
    return wrong


# ---------------- export ----------------
def pin_fbx_exporter():
    """As in Art/Source/CafeTerrace/make_unity_export.py: the same FBX bytes every run (time and ids pinned)."""
    from io_scene_fbx import export_fbx_bin, fbx_utils
    if getattr(export_fbx_bin, "_ct_pinned", False):
        return
    header = export_fbx_bin.fbx_header_elements
    export_fbx_bin.fbx_header_elements = lambda root, scene_data, time=None: header(root, scene_data, FIXED_TIME)
    key_to_uuid = fbx_utils._key_to_uuid

    def stable(uuids, key):
        if isinstance(key, int) and 0 <= key < 2 ** 63:
            return key_to_uuid(uuids, key)
        h = int.from_bytes(hashlib.md5(repr(key).encode("utf-8")).digest()[:8], "little") & (2 ** 63 - 1)
        return key_to_uuid(uuids, h)

    fbx_utils._key_to_uuid = stable
    export_fbx_bin._ct_pinned = True


def export(ob, path):
    ob.name = ob.data.name = NAME
    ob.data.attributes.remove(ob.data.attributes["kind"])
    ob.data.materials.clear()
    ob.data.materials.append(bpy.data.materials.new("CT_Frame"))   # one slot; the prefab gives it CT_Frame.mat
    for im in list(bpy.data.images):
        if im.name != NAME + "_out":
            bpy.data.images.remove(im)
    pin_fbx_exporter()
    only(ob)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"},
        axis_forward="-Z", axis_up="Y", bake_space_transform=True,
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
        mesh_smooth_type="FACE", colors_type="LINEAR", add_leaf_bones=False, bake_anim=False,
        path_mode="STRIP", embed_textures=False)


def build(glb, budget):
    """The cleaned frame in the scene (Blender's axes, Unity's written in), its texture, light and measurements."""
    ob, image = load(glb)
    g = straighten(gltf_from_blender(verts(ob)), faces_of(ob.data))
    f = fit(g, faces_of(ob.data))
    set_verts(ob, blender_from_unity(f.forward(g)))
    ob = decimate(ob, f, budget)
    g = f.inverse(unity_from_blender(verts(ob)))
    f = fit(g, faces_of(ob.data), f)
    set_verts(ob, blender_from_unity(f.forward(g)))
    tex = texture(image)
    light = bake(ob)
    m = measure(ob, tex, light)
    return ob, f, tex, m


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if "--glb" not in args:
        raise SystemExit("usage: ... -- --glb <file.glb> [--measure] [--budget 1000|1500]")
    glb = args[args.index("--glb") + 1]
    budget = args[args.index("--budget") + 1] if "--budget" in args else "1500"
    ob, f, tex, m = build(glb, budget)
    report(m, f)
    if "--measure" in args:
        return
    wrong = check(m)
    if wrong:
        for w in wrong:
            print("CT_FRAME|WRONG|" + w)
        raise SystemExit("not exported: the mesh and the numbers at the top disagree (run with --measure)")
    save_png(tex, OUT_PNG)
    export(ob, OUT_FBX)
    for path in (OUT_FBX, OUT_PNG):
        with open(path, "rb") as fh:
            print(f"CT_FRAME|wrote|{path}|{os.path.getsize(path)} bytes|sha256 {hashlib.sha256(fh.read()).hexdigest()[:16]}")
    print(f"CT_FRAME|constants|Depth {DEPTH}, LegLength {LEG_LENGTH}, SpikeLength {SPIKE_LENGTH} (CT_FrameSetup must say the same)")


if __name__ == "__main__":
    main()
