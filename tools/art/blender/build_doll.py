"""The doll in the Nursery's cradle (docs/plans/tasks-v2.md section 6, row 4): old porcelain, cracked, sitting up.

Run: blender -b --factory-startup --python-exit-code 1 -P tools/art/blender/build_doll.py -- out.glb [preview.png]

Parts by name, for the game to turn: Body (sits with its seat at the origin), Head (its origin in the
neck, it turns round the up axis). It looks along Blender's -y. Everything is modelled and painted here.
"""
import math
import os
import random
import sys
import tempfile

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

out = sys.argv[sys.argv.index("--") + 1:]
random.seed(4)
rng = np.random.default_rng(4)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def mat(name, rgb, rough, image=None):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*rgb, 1)
    b.inputs["Roughness"].default_value = rough
    if image is not None:
        t = m.node_tree.nodes.new("ShaderNodeTexImage")
        t.image = image
        m.node_tree.links.new(t.outputs["Color"], b.inputs["Base Color"])
    return m


# ------------------------------------------------------------------ the face, painted
N = 1024
HX, HY, HZ = 0.062, 0.06, 0.076      # the head's half sizes
EYE_X, EYE_Z, EYE_R = 0.0235, 0.004, 0.0135


def smooth_noise(size, cells):
    g = rng.random((cells + 1, cells + 1))
    t = np.linspace(0, cells, size, endpoint=False)
    i = t.astype(int)
    f = t - i
    f = f * f * (3 - 2 * f)
    a = g[np.ix_(i, i)] * (1 - f)[None, :] + g[np.ix_(i, i + 1)] * f[None, :]
    b = g[np.ix_(i + 1, i)] * (1 - f)[None, :] + g[np.ix_(i + 1, i + 1)] * f[None, :]
    return a * (1 - f)[:, None] + b * f[:, None]


# The picture is the head seen from the front, 0.16 m wide and high, its middle the head's.
WIDE = 0.17
px = (np.arange(N) + 0.5) / N * WIDE - WIDE / 2
X, Z = np.meshgrid(px, px)
grime = smooth_noise(N, 7) * 0.5 + smooth_noise(N, 19) * 0.3 + smooth_noise(N, 61) * 0.2
face = np.ones((N, N, 3)) * np.array([0.60, 0.565, 0.50])
face *= (0.80 + 0.28 * grime)[..., None]


def paint(mask, rgb):
    global face
    face = face * (1 - mask[..., None]) + np.array(rgb) * mask[..., None]


def spot(x, z, sx, sz):
    return np.exp(-(((X - x) / sx) ** 2 + ((Z - z) / sz) ** 2))


def stroke(points, width, soft=0.0006):
    d = np.full((N, N), 9.0)
    for (ax, az), (bx, bz) in zip(points, points[1:]):
        ex, ez = bx - ax, bz - az
        t = np.clip(((X - ax) * ex + (Z - az) * ez) / (ex * ex + ez * ez + 1e-12), 0, 1)
        d = np.minimum(d, np.hypot(X - ax - ex * t, Z - az - ez * t))
    return np.clip((width - d) / soft + 0.5, 0, 1)


for s in (-1, 1):
    paint(0.42 * spot(s * 0.034, -0.024, 0.013, 0.011), (0.45, 0.16, 0.12))
    # The socket's shadow, old dirt lying in it.
    paint(0.62 * np.clip(spot(s * EYE_X, EYE_Z - 0.001, 0.0195, 0.016) * 1.25, 0, 1), (0.14, 0.09, 0.075))
    paint(0.35 * spot(s * EYE_X, EYE_Z - 0.017, 0.012, 0.006), (0.17, 0.10, 0.09))
    # Thin painted brows, high and arched, and lashes.
    arch = [(s * (0.010 + 0.0055 * k), 0.0245 + 0.0058 * math.sin(math.pi * (k + 0.6) / 6.2) - 0.0005 * k) for k in range(6)]
    paint(0.85 * stroke(arch, 0.00095), (0.07, 0.04, 0.03))
    for k in range(7):
        a = math.radians(205 + k * 21)
        x0, z0 = s * EYE_X + 0.0138 * math.cos(a), EYE_Z + 0.0118 * math.sin(a)
        paint(0.6 * stroke([(x0, z0), (x0 + 0.0035 * math.cos(a), z0 + 0.0035 * math.sin(a))], 0.00035), (0.06, 0.035, 0.03))
    # A run of something dark from the eye, dried long ago.
    run = [(s * EYE_X + (0.002 if s > 0 else -0.004), EYE_Z - 0.012), (s * EYE_X + (0.003 if s > 0 else -0.003), EYE_Z - 0.03), (s * EYE_X + (0.0022 if s > 0 else -0.0042), EYE_Z - (0.052 if s > 0 else 0.036))]
    paint(0.5 * stroke(run, 0.0009, 0.0011), (0.10, 0.045, 0.035))
# The small red mouth, parted, two teeth in it.
paint(0.9 * np.clip(stroke([(-0.0085, -0.0415), (-0.004, -0.0385), (0, -0.0398), (0.004, -0.0385), (0.0085, -0.0415)], 0.0019) + stroke([(-0.006, -0.0455), (0, -0.0475), (0.006, -0.0455)], 0.0023), 0, 1), (0.30, 0.045, 0.04))
paint(stroke([(-0.0075, -0.0423), (0, -0.0428), (0.0075, -0.0423)], 0.0012), (0.02, 0.01, 0.01))
paint(stroke([(-0.002, -0.0421), (0.002, -0.0421)], 0.0009, 0.0003), (0.55, 0.50, 0.40))
# The nostrils.
for s in (-1, 1):
    paint(0.7 * spot(s * 0.0035, -0.0225, 0.0014, 0.001), (0.12, 0.05, 0.04))


def crack(x, z, a, length, width, depth=0):
    """A crack: it wanders, and lets smaller ones go."""
    pts = [(x, z)]
    steps = max(3, int(length / 0.004))
    for k in range(steps):
        a += random.uniform(-0.55, 0.55)
        x += math.cos(a) * length / steps
        z += math.sin(a) * length / steps
        pts.append((x, z))
        if depth < 2 and random.random() < 0.3:
            crack(x, z, a + random.choice((-1, 1)) * random.uniform(0.5, 1.1), length * 0.45, width * 0.65, depth + 1)
    paint(0.25 * stroke(pts, width * 3.2, width * 5), (0.2, 0.15, 0.11))
    paint(0.95 * stroke(pts, width, 0.0003), (0.015, 0.011, 0.009))


HOLE = (-0.037, 0.036)
for a, l in ((-1.35, 0.075), (-0.2, 0.055), (-2.4, 0.05), (0.7, 0.045), (2.2, 0.04), (-0.9, 0.04)):
    crack(HOLE[0] + 0.011 * math.cos(a), HOLE[1] + 0.011 * math.sin(a), a, l, 0.00042)
crack(0.04, -0.03, 2.5, 0.035, 0.00032)
crack(0.012, -0.062, 1.2, 0.03, 0.0003)


# Kept dark: the torch at arm's length blows out anything paler.
DIM = 0.42
face *= DIM


def image(name, rgb):
    h, w = rgb.shape[:2]
    im = bpy.data.images.new(name, w, h)
    lin = np.clip(rgb, 0, 1)
    srgb = np.where(lin <= 0.0031308, lin * 12.92, 1.055 * lin ** (1 / 2.4) - 0.055)
    im.pixels.foreach_set(np.dstack([srgb, np.ones((h, w))]).astype("f4").ravel())
    im.filepath_raw = os.path.join(tempfile.gettempdir(), name + ".png")
    im.file_format = "PNG"
    im.save()
    return im


FACE = mat("doll_face", (1, 1, 1), 0.42, image("doll_face", face))
cloth = np.ones((512, 512, 3)) * np.array([0.30, 0.275, 0.225])
g = smooth_noise(512, 6) * 0.6 + smooth_noise(512, 31) * 0.4
cloth *= DIM * (0.5 + 0.75 * g)[..., None]
yy, xx = np.mgrid[0:512, 0:512]
cloth *= (0.95 + 0.05 * np.sign(np.sin(xx * 1.6) * np.sin(yy * 1.6)))[..., None]
DRESS = mat("doll_dress", (1, 1, 1), 0.93, image("doll_dress", cloth))
PORCELAIN = mat("doll_porcelain", (0.21, 0.195, 0.172), 0.36)
HAIR = mat("doll_hair", (0.035, 0.018, 0.010), 0.62)
LACE = mat("doll_lace", (0.168, 0.155, 0.13), 0.9)
RIBBON = mat("doll_ribbon", (0.16, 0.018, 0.022), 0.6)
BLACK = mat("doll_boots", (0.012, 0.010, 0.010), 0.4)
SKIN = mat("doll_lid", (0.168, 0.141, 0.122), 0.4)
INSIDE = mat("doll_inside", (0.008, 0.006, 0.005), 1.0)
WHITE = mat("doll_eye", (0.235, 0.225, 0.2), 0.12)
IRIS = mat("doll_iris", (0.10, 0.16, 0.21), 0.1)
PUPIL = mat("doll_pupil", (0.004, 0.004, 0.005), 0.08)


def put(name, bm, material, smooth=True):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    me.materials.append(material)
    o = bpy.data.objects.new(name, me)
    scene.collection.objects.link(o)
    for p in me.polygons:
        p.use_smooth = smooth
    return o


def blob(name, at, radii, material, seg=20, turn=None):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=max(8, seg * 2 // 3), radius=1)
    m = Matrix.Translation(at) @ (turn or Matrix()) @ Matrix.Diagonal((*radii, 1))
    bmesh.ops.transform(bm, matrix=m, verts=bm.verts)
    return put(name, bm, material)


def tube(name, pts, radii, material, seg=12):
    """A round tube through points, its ends closed."""
    bm = bmesh.new()
    rings = []
    for i, p in enumerate(pts):
        d = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        q = d.to_track_quat("Z", "Y").to_matrix()
        rings.append([bm.verts.new(p + q @ Vector((radii[i] * math.cos(math.tau * k / seg), radii[i] * math.sin(math.tau * k / seg), 0))) for k in range(seg)])
    for a, b in zip(rings, rings[1:]):
        for k in range(seg):
            bm.faces.new((a[k], a[(k + 1) % seg], b[(k + 1) % seg], b[k]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return put(name, bm, material)


def join(name, parts):
    bpy.ops.object.select_all(action="DESELECT")
    for o in parts:
        o.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    o = bpy.context.object
    o.name = o.data.name = name
    return o


# ------------------------------------------------------------------ the head (its middle at the origin for now)
BUMPS = [  # x, z, outward, wide, high
    (0, -0.013, 0.0085, 0.0052, 0.013), (0, -0.0185, 0.0045, 0.0062, 0.005),
    (0.034, -0.024, 0.0055, 0.018, 0.016), (-0.034, -0.024, 0.0055, 0.018, 0.016),
    (0, -0.062, 0.0095, 0.015, 0.011), (0, -0.0425, 0.0042, 0.0105, 0.0065),
    (EYE_X, EYE_Z, -0.0105, 0.0135, 0.0105), (-EYE_X, EYE_Z, -0.0105, 0.0135, 0.0105),
    (0, 0.045, 0.004, 0.03, 0.018), (0.024, 0.0225, 0.0022, 0.015, 0.005), (-0.024, 0.0225, 0.0022, 0.015, 0.005),
]


def surface(x, z):
    """How far forward the face is there (y)."""
    r = 1 - (x / HX) ** 2 - (z / HZ) ** 2
    y = -HY * math.sqrt(max(0.0, r))
    for bx, bz, out_, w, h in BUMPS:
        y -= out_ * math.exp(-((x - bx) / w) ** 2 - ((z - bz) / h) ** 2)
    return y


bm = bmesh.new()
bmesh.ops.create_uvsphere(bm, u_segments=120, v_segments=84, radius=1)
for v in bm.verts:
    x, y, z = v.co.x * HX, v.co.y * HY, v.co.z * HZ
    # The jaw is narrower than the brow.
    x *= 1 - 0.2 * max(0.0, -z / HZ) ** 1.5
    if y < 0:
        fade = min(1.0, -y / 0.02)
        for bx, bz, out_, w, h in BUMPS:
            y -= fade * out_ * math.exp(-((x - bx) / w) ** 2 - ((z - bz) / h) ** 2)
    v.co = (x, y, z)
uv = bm.loops.layers.uv.new()
for f in bm.faces:
    for l in f.loops:
        l[uv].uv = (l.vert.co.x / WIDE + 0.5, l.vert.co.z / WIDE + 0.5)
jag = [0.0105 * random.uniform(0.6, 1.35) for _ in range(11)]


def in_hole(c):
    dx, dz = c.x - HOLE[0], c.z - HOLE[1]
    a = math.atan2(dz, dx) / math.tau * len(jag)
    i = math.floor(a)
    r = jag[i % len(jag)] * (1 - a + i) + jag[(i + 1) % len(jag)] * (a - i)
    return c.y < 0 and math.hypot(dx, dz) < r


for v in bm.verts:
    dx, dz = v.co.x - HOLE[0], v.co.z - HOLE[1]
    i = math.atan2(dz, dx) / math.tau * len(jag)
    k = math.floor(i)
    r = jag[k % len(jag)] * (1 - i + k) + jag[(k + 1) % len(jag)] * (i - k)
    d = math.hypot(dx, dz)
    if v.co.y < 0 and abs(d - r) < 0.0017:
        v.co.x, v.co.z = HOLE[0] + dx * r / d, HOLE[1] + dz * r / d
bmesh.ops.delete(bm, geom=[f for f in bm.faces if in_hole(f.calc_center_median())], context="FACES")
skull = put("skull", bm, FACE)
sol = skull.modifiers.new("thick", "SOLIDIFY")
sol.thickness = 0.0032
sol.offset = -1
skull.data.materials.append(PORCELAIN)
sol.material_offset_rim = 1
bpy.context.view_layer.objects.active = skull
bpy.ops.object.modifier_apply(modifier="thick")
bm = bmesh.new()
bm.from_mesh(skull.data)
bm.faces.ensure_lookup_table()
bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.normal.dot(f.calc_center_median()) < 0 and (f.calc_center_median() - Vector((HOLE[0], -0.04, HOLE[1]))).length > 0.035 and f.material_index == 0], context="FACES")
bm.to_mesh(skull.data)
head = [skull, blob("inside", Vector((0, 0.004, 0)), (HX * 0.84, HY * 0.8, HZ * 0.86), INSIDE, 24)]
for s in (-1, 1):
    at = Vector((s * EYE_X, surface(s * EYE_X, EYE_Z) + 0.0068, EYE_Z))
    head.append(blob("eye", at, (EYE_R,) * 3, WHITE, 28))
    # Both look straight on; the left one's lid has dropped a little.
    for r, d, m in ((0.0072, 0.0002, IRIS), (0.0034, 0.0005, PUPIL), (0.0076, 0.0001, BLACK)):
        bm = bmesh.new()
        rings = [bm.verts.new((0, -EYE_R - d, 0))]
        for i in range(1, 7):
            a = math.asin(r / EYE_R) * i / 6
            rings.append([bm.verts.new(((EYE_R + d) * math.sin(a) * math.cos(math.tau * k / 32), -(EYE_R + d) * math.cos(a), (EYE_R + d) * math.sin(a) * math.sin(math.tau * k / 32))) for k in range(32)])
        for k in range(32):
            bm.faces.new((rings[0], rings[1][(k + 1) % 32], rings[1][k]))
            for i in range(1, 6):
                bm.faces.new((rings[i][k], rings[i][(k + 1) % 32], rings[i + 1][(k + 1) % 32], rings[i + 1][k]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        if bm.faces[0].normal.y > 0:
            bmesh.ops.reverse_faces(bm, faces=bm.faces)
        bmesh.ops.transform(bm, matrix=Matrix.Translation(at), verts=bm.verts)
        head.append(put("iris", bm, m))
    # The lids: pieces of a slightly larger ball, cut by a level edge; the left one has dropped.
    for low, edge in ((False, 18 if s > 0 else 39), (True, 41)):
        bm = bmesh.new()
        grid = []
        for i in range(9):
            lat = math.radians((90 - (90 - (40 - edge)) * i / 8) if not low else (-90 + (90 - edge) * i / 8))
            if not low:
                lat = math.radians(90 - (90 - (46 - edge * 1.0 if edge < 30 else 8)) * i / 8)
            r = EYE_R * 1.07
            grid.append([bm.verts.new((r * math.cos(lat) * math.sin(math.radians(-90 + 180 * k / 24)), -r * math.cos(lat) * math.cos(math.radians(-90 + 180 * k / 24)), r * math.sin(lat))) for k in range(25)])
        for a_, b_ in zip(grid, grid[1:]):
            for k in range(24):
                bm.faces.new((a_[k], a_[k + 1], b_[k + 1], b_[k]))
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bmesh.ops.transform(bm, matrix=Matrix.Translation(at), verts=bm.verts)
        lid = put("lid", bm, SKIN)
        m = lid.modifiers.new("thick", "SOLIDIFY")
        m.thickness = 0.0012
        bpy.context.view_layer.objects.active = lid
        bpy.ops.object.modifier_apply(modifier="thick")
        head.append(lid)
    head.append(blob("ear", Vector((s * (HX - 0.002), 0.008, -0.006)), (0.006, 0.011, 0.015), PORCELAIN, 14))

# Hair: a cap over the skull, parted, and long ringlets; some have come out on the broken side.
bm = bmesh.new()
bmesh.ops.create_uvsphere(bm, u_segments=72, v_segments=48, radius=1)
drop = []
for v in bm.verts:
    x, y, z = v.co
    front = max(0.0, -y)
    bald = min(1.0, max(0.0, (-x - 0.36) / 0.12)) * min(1.0, max(0.0, (0.55 - y) / 0.25)) * min(1.0, max(0.0, (z - 0.12) / 0.1)) * min(1.0, max(0.0, (0.84 - z) / 0.1))
    line = -0.55 + 1.12 * front + 0.22 * front * abs(x) * 0
    if z < line - 0.2 or bald > 0.95:
        drop.append(v)
    # At its edge, and where it has come away, it goes under the skull: a clean line, not steps.
    lift = 0.95 + min(0.14, max(-0.05, (z - line) * 1.1)) + 0.012 * math.sin(math.atan2(x, z + 0.2) * 22 + y * 5)
    lift = lift * (1 - bald) + 0.93 * bald
    v.co = (x * HX * lift, y * HY * lift + 0.003, z * HZ * lift)
bmesh.ops.delete(bm, geom=drop, context="VERTS")
head.append(put("cap", bm, HAIR))


def ringlet(x, y, z, length, r0, turns, phase):
    pts, rad = [], []
    n = int(turns * 7)
    for k in range(n + 1):
        t = k / n
        a = phase + t * turns * math.tau
        r = r0 * (0.75 + 0.35 * math.sin(math.pi * t))
        pts.append(Vector((x * (1 + 0.16 * t) + r * math.cos(a), y * (1 + 0.1 * t) + r * math.sin(a), z - length * t)))
        rad.append(0.0052 * (1 - 0.5 * t) + 0.0012)
    return tube("ringlet", pts, rad, HAIR, 7)


for k in range(17):
    a = math.radians(-18 + k * 13.5)
    if k in (13, 15):
        continue
    x, y = math.cos(a) * (HX + 0.004), math.sin(a) * (HY + 0.006) + 0.004
    head.append(ringlet(x, y, -0.004 + 0.012 * math.sin(a), random.uniform(0.075, 0.115), 0.0085, random.uniform(3.2, 4.4), random.random() * 6))
# A fringe of thin flat curls over the brow.
for k in range(9):
    x = -0.014 + k * 0.0075
    z = 0.052 - 0.004 * abs(k - 4) / 4
    p = [Vector((x * 0.92, surface(x * 0.92, min(z + 0.012, 0.07)) - 0.003, z + 0.012)), Vector((x, surface(x, z) - 0.0042, z)), Vector((x + 0.003, surface(x, z - 0.011) - 0.0045, z - 0.011)), Vector((x + 0.0085, surface(x, z - 0.015) - 0.003, z - 0.014))]
    head.append(tube("fringe", p, [0.0042, 0.0046, 0.0036, 0.001], HAIR, 7))
# A faded ribbon, its bow to one side.
bow = Vector((0.036, -0.004, 0.072))
for s in (-1, 1):
    head.append(blob("bow", bow + Vector((s * 0.016, -0.002, 0.004)), (0.017, 0.006, 0.011), RIBBON, 16, Matrix.Rotation(-s * 0.35 + 0.5, 4, "Y")))
    head.append(tube("tail", [bow, bow + Vector((s * 0.008 + 0.006, -0.004, -0.02)), bow + Vector((s * 0.011 + 0.012, 0.0, -0.042))], [0.004, 0.0035, 0.0015], RIBBON, 6))
head.append(blob("knot", bow + Vector((0, -0.004, 0.002)), (0.006, 0.006, 0.006), RIBBON, 12))
head.append(tube("neck", [Vector((0, 0.008, -0.05)), Vector((0, 0.006, -0.092))], [0.024, 0.022], PORCELAIN, 20))
Head = join("Head", head)
LOW = 0.05
NECK = Vector((0, 0, 0.318 - LOW))
# Its origin in the neck, and tipped a little to one side: no head sits so by itself.
Head.data.transform(Matrix.Translation((0, 0, 0.083)))
Head.data.transform(Matrix.Rotation(math.radians(5), 4, "Y"))
Head.location = NECK

# ------------------------------------------------------------------ the body, sitting
body = []


def skirt():
    """The dress over the lap and the legs: gathered folds from the waist, spread on the seat."""
    bm = bmesh.new()
    rows, seg = 22, 144
    grid = []
    layer = []
    for i in range(rows + 1):
        t = i / rows
        ring = []
        for k in range(seg):
            a = math.tau * k / seg
            fold = math.sin(a * 17 + 0.6 * math.sin(a * 5)) * 0.0085 * t + math.sin(a * 31) * 0.0025 * t
            ahead = max(0.0, -math.sin(a))
            r = 0.047 + (0.085 + 0.06 * ahead) * t ** 0.75 + fold
            z = 0.165 - LOW - (0.155 - LOW) * t ** (1.0 + 1.6 * ahead) - 0.012 * max(0, t - 0.8) * ahead
            # Over the two legs it lies higher.
            z += 0.022 * ahead * math.exp(-((abs(math.cos(a)) - 0.34) / 0.2) ** 2) * math.sin(math.pi * min(1, t * 1.05)) ** 0.8
            ring.append(bm.verts.new((math.cos(a) * r, math.sin(a) * r * (1.0), max(0.004 + 0.003 * abs(math.sin(a * 17)), z))))
        grid.append(ring)
    uv_ = bm.loops.layers.uv.new()
    for i in range(rows):
        for k in range(seg):
            f = bm.faces.new((grid[i][k], grid[i][(k + 1) % seg], grid[i + 1][(k + 1) % seg], grid[i + 1][k]))
            for l, (u, w) in zip(f.loops, ((k, i), (k + 1, i), (k + 1, i + 1), (k, i + 1))):
                l[uv_].uv = (u / seg * 3, w / rows)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    # A hem of lace.
    last = grid[-1]
    ins = [Vector(v.co) for v in last]
    o = put("skirt", bm, DRESS)
    bm = bmesh.new()
    a_ = [bm.verts.new(p + Vector((0, 0, 0.002))) for p in ins]
    b_ = [bm.verts.new(p * 1.0 + Vector((p.x, p.y, 0)).normalized() * (0.011 + 0.0035 * math.sin(k * 1.4)) + Vector((0, 0, -0.002))) for k, p in enumerate(ins)]
    for k in range(seg):
        bm.faces.new((a_[k], a_[(k + 1) % seg], b_[(k + 1) % seg], b_[k]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    hem = put("hem", bm, LACE)
    for x in (o, hem):
        s = x.modifiers.new("thick", "SOLIDIFY")
        s.thickness = 0.002
        bpy.context.view_layer.objects.active = x
        bpy.ops.object.modifier_apply(modifier="thick")
    return [o, hem]


body_low = skirt()
bm = bmesh.new()
rows = [(0.150, 0.044, 0.036), (0.165, 0.045, 0.036), (0.2, 0.053, 0.042), (0.235, 0.061, 0.045), (0.262, 0.062, 0.043), (0.28, 0.052, 0.036), (0.292, 0.032, 0.028), (0.3, 0.021, 0.021)]
seg = 48
grid = [[bm.verts.new((rx * math.cos(math.tau * k / seg) * (1 + 0.012 * math.sin(k * 3)), ry * math.sin(math.tau * k / seg) * (1 + 0.012 * math.sin(k * 3)), z)) for k in range(seg)] for z, rx, ry in rows]
uv_ = bm.loops.layers.uv.new()
for i in range(len(rows) - 1):
    for k in range(seg):
        f = bm.faces.new((grid[i][k], grid[i][(k + 1) % seg], grid[i + 1][(k + 1) % seg], grid[i + 1][k]))
        for l, (u, w) in zip(f.loops, ((k, i), (k + 1, i), (k + 1, i + 1), (k, i + 1))):
            l[uv_].uv = (u / seg, w / 8)
body.append(put("bodice", bm, DRESS))
# The sash and its knot, a lace collar, three small buttons.
body.append(tube("sash", [Vector((0.047 * math.cos(a), 0.039 * math.sin(a), 0.163)) for a in (math.tau * k / 40 for k in range(41))], [0.0065] * 41, RIBBON, 8))
bm = bmesh.new()
inner = [bm.verts.new((0.0225 * math.cos(math.tau * k / 72), 0.022 * math.sin(math.tau * k / 72), 0.302)) for k in range(72)]
outer = [bm.verts.new(((0.046 + 0.004 * math.sin(k * math.tau / 72 * 14)) * math.cos(math.tau * k / 72), (0.043 + 0.004 * math.sin(k * math.tau / 72 * 14)) * math.sin(math.tau * k / 72), 0.281 + 0.0025 * math.sin(k * math.tau / 72 * 14))) for k in range(72)]
for k in range(72):
    bm.faces.new((inner[k], inner[(k + 1) % 72], outer[(k + 1) % 72], outer[k]))
collar = put("collar", bm, LACE)
m = collar.modifiers.new("thick", "SOLIDIFY")
m.thickness = 0.0025
m.offset = 1
bpy.context.view_layer.objects.active = collar
bpy.ops.object.modifier_apply(modifier="thick")
body.append(collar)
for z in (0.262, 0.236, 0.21):
    body.append(blob("button", Vector((0, -0.0455 if z > 0.22 else -0.0435, z)), (0.0042, 0.0025, 0.0042), BLACK, 12))
for s in (-1, 1):
    # A puffed sleeve, the porcelain arm out of its cuff; the right one is raised a little, as if to be picked up.
    up = s > 0
    shoulder = Vector((s * 0.06, 0, 0.262))
    elbow = shoulder + Vector((s * 0.034, -0.028 if up else -0.004, -0.055))
    wrist = elbow + (Vector((-s * 0.012, -0.068, 0.034)) if up else Vector((-s * 0.004, -0.052, -0.042)))
    body.append(blob("puff", shoulder + Vector((s * 0.008, -0.003, -0.012)), (0.029, 0.029, 0.032), DRESS, 24))
    body.append(tube("sleeve", [shoulder, shoulder.lerp(elbow, 0.6), elbow, elbow.lerp(wrist, 0.35)], [0.021, 0.021, 0.0195, 0.021], DRESS, 18))
    body.append(tube("cuff", [elbow.lerp(wrist, 0.3), elbow.lerp(wrist, 0.44)], [0.0215, 0.0245], LACE, 20))
    body.append(tube("arm", [elbow.lerp(wrist, 0.2), elbow.lerp(wrist, 0.7), wrist], [0.0125, 0.0115, 0.009], PORCELAIN, 16))
    d = (wrist - elbow).normalized()
    across = d.cross(Vector((0, 0, 1))).normalized()
    over = across.cross(d).normalized()
    palm = wrist + d * 0.011
    frame = Matrix((across, d, over)).transposed().to_4x4()
    body.append(blob("palm", palm, (0.0105, 0.0135, 0.0065), PORCELAIN, 18, frame))
    for k in range(4):
        if not up and k == 3:
            continue                        # one finger has broken off
        base = palm + across * (-0.0078 + 0.0052 * k) + d * 0.009
        curl = -0.004 - 0.002 * k if up else -0.006
        l = 0.0155 - 0.0022 * abs(k - 1.3)
        body.append(tube("finger", [base, base + d * l * 0.55 + over * curl * 0.3, base + d * l + over * curl], [0.0033, 0.003, 0.0019], PORCELAIN, 9))
    body.append(tube("thumb", [palm - d * 0.004 + across * (-s * 0.008), palm + d * 0.006 + across * (-s * 0.0145), palm + d * 0.013 + across * (-s * 0.015)], [0.0036, 0.0032, 0.002], PORCELAIN, 9))
    # The legs lie out in front, turned a little apart: stocking, boot.
    hip, ankle = Vector((s * 0.03, -0.03, 0.026)), Vector((s * 0.052, -0.222, 0.022))
    body.append(tube("leg", [hip, hip.lerp(ankle, 0.5) + Vector((0, 0, 0.004)), ankle], [0.023, 0.019, 0.0135], LACE, 18))
    body.append(tube("shaft", [hip.lerp(ankle, 0.83), ankle + Vector((0, 0.002, 0)), ankle + Vector((0, -0.012, 0.002))], [0.0165, 0.016, 0.0155], BLACK, 18))
    body.append(blob("foot", ankle + Vector((s * 0.003, -0.018, 0.013)), (0.0155, 0.016, 0.033), BLACK, 22, Matrix.Rotation(math.radians(-12), 4, "X") @ Matrix.Rotation(s * 0.28, 4, "Y")))
    body.append(blob("sole", ankle + Vector((s * 0.003, -0.032, 0.013)), (0.0145, 0.003, 0.031), INSIDE, 18, Matrix.Rotation(s * 0.28, 4, "Y")))
    for k in range(3):
        body.append(blob("stud", ankle + Vector((s * 0.014, 0.006 - 0.008 * k + 0.004, 0.009)), (0.0022,) * 3, WHITE, 8))
body.append(tube("throat", [Vector((0, 0, 0.29)), Vector((0, 0, 0.318))], [0.021, 0.0215], PORCELAIN, 20))
legs = [o for o in body if o.name.split(".")[0] in ("leg", "shaft", "foot", "sole", "stud")]
for o in body:
    if o not in legs:
        o.data.transform(Matrix.Translation((0, 0, -LOW)))
Body = join("Body", body_low + body)

for o in (Body, Head):
    bpy.ops.object.select_all(action="DESELECT")
    o.select_set(True)
    bpy.context.view_layer.objects.active = o
    # Those without a place on a picture are plain: one corner of it will do.
    for p in o.data.polygons:
        p.use_smooth = True
os.makedirs(os.path.dirname(os.path.abspath(out[0])), exist_ok=True)
bpy.ops.object.select_all(action="SELECT")
bpy.ops.export_scene.gltf(filepath=out[0], export_format="GLB", export_yup=True, export_apply=True, use_selection=True)
for o in (Body, Head):
    print(o.name, sum(len(p.vertices) - 2 for p in o.data.polygons), "triangles", [round(x, 3) for x in o.dimensions])

if len(out) > 1:
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 48
    scene.cycles.use_denoising = False
    scene.render.threads_mode = "FIXED"
    scene.render.threads = 2
    w = bpy.data.worlds.new("w")
    scene.world = w
    w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = (0.012, 0.013, 0.016, 1)
    for at, e, size in (((-0.5, -1.1, 0.75), 16, 0.12), ((0.8, -0.5, 0.5), 2.5, 0.4), ((0.2, 0.8, 0.7), 4, 0.3)):
        l = bpy.data.lights.new("l", "AREA")
        l.energy, l.size = e, size
        o = bpy.data.objects.new("l", l)
        o.location = at
        o.rotation_euler = (Vector(at) - Vector((0, 0, 0.3))).to_track_quat("Z", "Y").to_euler()
        scene.collection.objects.link(o)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    scene.render.resolution_x = scene.render.resolution_y = 640
    for i, (at, to, lens) in enumerate((((0.0, -0.95, 0.42), (0, -0.04, 0.22), 60), ((0.04, -0.5, 0.42), (0, 0, 0.35), 80), ((-0.7, -0.5, 0.5), (0, -0.03, 0.24), 62), ((0.55, 0.65, 0.5), (0, 0, 0.26), 60))):
        cam.location = at
        cam.rotation_euler = (Vector(at) - Vector(to)).to_track_quat("Z", "Y").to_euler()
        cam.data.lens = lens
        scene.render.filepath = out[1].replace(".png", "-%d.png" % i)
        bpy.ops.render.render(write_still=True)
