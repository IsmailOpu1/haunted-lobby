"""The live parts of the batch-one chores (T5 roses, T13 trunk, T14 furnace; GDD 26.18): every thing a hand holds or the
game moves. Every handle is one round bar of build_thing_grips.py's HANDLE_R, so the one fist grip ("handle") fits them all.

Run: blender -b --factory-startup -P tools/art/blender/build_chores_parts.py -- out.glb [preview.png]

Points are written in the game's own axes (x right, y up, z ahead) and turned into Blender's by g(), so that glTFast
brings them in exactly so (game = (-Blender x, Blender z, -Blender y)). Each part is its own object, its origin where
the game places it:
- Bucket: a zinc pail, its foot's middle at the origin; its ears at EAR_Y. Bail: its wire handle and wooden roll, the
  origin on the line through the ears, standing up +y (the game swings it about x); the roll's middle BAIL_H above.
  Water: a disc of radius 1 at the origin (the game sizes and raises it).
- PumpHandle: the pump's lever, the origin at its pivot: the arm runs back (-z) and up LEVER_UP, its end a round grip
  whose middle is LEVER_GRIP along it.
  The lever's short end (STUB past the pivot, opposite the arm) ends in a pin the plunger rod hangs from.
- Pump: the pitcher pump's column, its foot's middle at the origin, the spout's lip at (SPOUT_X, SPOUT_Y, 0) pouring
  down, the lever's pivot at PUMP_PIVOT in a fork on its -x side. Plunger: its rod, the origin at its eye, hanging down.
  Stream: water falling from the origin, 1 long down -y.
- Pot: a terracotta pot, its foot's middle at the origin. Soil: the soil in its mouth, its top at the origin (material
  "soil", which the game darkens as it soaks). Roses, RosesB: two dead rose bushes rising from their origin.
- Hammer: a claw hammer, the middle of its grip at the origin, the shaft up +y, the head across the top (y HEAD_Y), its
  face toward +z and its claw toward -z.
- Nail, BentNail: a wire nail point down, the origin under its head (where fingers pinch it). NailPaper: a twist of brown
  paper with three nails' heads showing, lying on its side, its middle on the origin's floor.
- Scuttle: a coal hod, its foot's middle at the origin, its lip ahead (+z), a cast grip low behind for tipping it.
  ScuttleBail: its bail, which swings in its ears: the origin on their pivot (0, SCUTTLE_EAR_Y, -0.012 on the hod); upright,
  its roll (across x) is SCUTTLE_BAIL_Y - SCUTTLE_EAR_Y above it. Coal: the heap in it. CoalBed: lumps on a firebox's floor (material "ember", which the game lights). Lump:
  one lump, for those that fall.
- Firebox: a cast-iron firebox front, the middle of its back at the origin (against the boiler), standing out +z FB_D;
  the mouth open in front, sooty inside, a grate on its floor. FireDoor: its door, the origin on its hinge line at the
  mouth's left (HINGE_X; the door runs to +x), its foot resting just over the sill, a bar handle on two posts
  (its middle at (DOOR_W - 0.045, DOOR_MID 0.019, 0.068)). Wheel: the valve's handwheel, its hub at the
  origin, facing +z.
"""
import math
import random
import sys

import bmesh
import bpy
from mathutils import Vector

out = sys.argv[sys.argv.index("--") + 1:]
HANDLE_R = 0.0135
EAR_Y, BAIL_H = 0.185, 0.13
LEVER_UP, LEVER_LEN, LEVER_GRIP = math.radians(42), 0.32, 0.25
STUB, PUMP_PIVOT, SPOUT_X, SPOUT_Y, PLUNGER_LONG = 0.06, (-0.045, 0.47), 0.182, 0.245, 0.13
HEAD_Y = 0.235
SCUTTLE_BAIL_Y, SCUTTLE_EAR_Y = 0.36, 0.254
FB_W, FB_H, FB_D, MOUTH_W, MOUTH_H = 0.44, 0.36, 0.12, 0.28, 0.2

bpy.ops.wm.read_factory_settings(use_empty=True)


def g(x, y, z):
    return Vector((-x, -z, y))


def ungame(v):
    return Vector((-v.x, v.z, -v.y))


def mat(name, rgb, metal, rough, emit=None):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*rgb, 1)
    b.inputs["Metallic"].default_value = metal
    b.inputs["Roughness"].default_value = rough
    if emit:
        b.inputs["Emission Color"].default_value = (*emit, 1)
        b.inputs["Emission Strength"].default_value = 1.0
    return m


# Worn, dull metals and old wood, as the house's other things (polished metal mirrors the torch into a glare).
ZINC = mat("zinc", (0.34, 0.35, 0.34), 0.7, 0.5)
ZINC_IN = mat("zinc_inside", (0.17, 0.17, 0.165), 0.6, 0.62)
WOOD = mat("handle_wood", (0.3, 0.17, 0.08), 0.0, 0.55)
ASH = mat("ash_wood", (0.4, 0.27, 0.15), 0.0, 0.5)
IRON = mat("iron", (0.05, 0.048, 0.05), 0.6, 0.55)
RUST = mat("rust", (0.16, 0.07, 0.035), 0.3, 0.8)
STEEL = mat("steel", (0.3, 0.3, 0.31), 0.85, 0.38)
CLAY = mat("terracotta", (0.42, 0.17, 0.08), 0.0, 0.85)
CLAY_IN = mat("terracotta_inside", (0.24, 0.1, 0.05), 0.0, 0.9)
SOIL = mat("soil", (0.2, 0.14, 0.09), 0.0, 0.95)
STEM = mat("dead_stem", (0.06, 0.045, 0.025), 0.0, 0.85)
ROSE = mat("dead_rose", (0.06, 0.018, 0.016), 0.0, 0.8)
LEAF = mat("dead_leaf", (0.1, 0.072, 0.034), 0.0, 0.85)
PAPER = mat("brown_paper", (0.36, 0.25, 0.14), 0.0, 0.8)
COAL = mat("coal", (0.018, 0.018, 0.02), 0.0, 0.55)
# No emission: with it the game draws the bed flat and pale at the night's exposure; the fire's light shades the lumps.
EMBER = mat("ember", (0.03, 0.02, 0.015), 0.0, 0.7)
SOOT = mat("soot", (0.012, 0.011, 0.011), 0.0, 0.95)
RED = mat("wheel_paint", (0.3, 0.045, 0.03), 0.2, 0.55)
BRASS = mat("brass", (0.5, 0.33, 0.11), 0.85, 0.42)
WATER = mat("water", (0.03, 0.045, 0.05), 0.0, 0.08)

parts = []


def link(name, bm, material, smooth=True):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for p in me.polygons:
        p.use_smooth = smooth
    me.materials.append(material)
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    return o


def lathe(name, profile, material, segs=24, at=(0, 0, 0), smooth=True):
    """A turned shape about the game's y: profile is (radius, height) points; a radius of 0 closes it there."""
    bm = bmesh.new()
    rings = []
    for r, h in profile:
        if r < 1e-9:
            rings.append([bm.verts.new(g(at[0], at[1] + h, at[2]))])
        else:
            rings.append([bm.verts.new(g(at[0] + r * math.cos(2 * math.pi * k / segs), at[1] + h, at[2] + r * math.sin(2 * math.pi * k / segs))) for k in range(segs)])
    for A, B in zip(rings, rings[1:]):
        for k in range(segs):
            k1 = (k + 1) % segs
            if len(A) == 1 and len(B) == 1:
                continue
            if len(A) == 1:
                bm.faces.new((A[0], B[k1], B[k]))
            elif len(B) == 1:
                bm.faces.new((A[k], A[k1], B[0]))
            else:
                bm.faces.new((A[k], A[k1], B[k1], B[k]))
    return link(name, bm, material, smooth)


def rod(name, a, b, r, material, segs=12):
    """A round, capped rod between two points in the game's axes."""
    a, b = Vector(a), Vector(b)
    axis = (b - a).normalized()
    side = axis.cross(Vector((0, 1, 0)) if abs(axis.y) < 0.9 else Vector((1, 0, 0))).normalized()
    up = axis.cross(side)
    bm = bmesh.new()
    rings = [[bm.verts.new(g(*(p + (side * math.cos(2 * math.pi * k / segs) + up * math.sin(2 * math.pi * k / segs)) * r))) for k in range(segs)] for p in (a, b)]
    for k in range(segs):
        bm.faces.new((rings[0][k], rings[0][(k + 1) % segs], rings[1][(k + 1) % segs], rings[1][k]))
    bm.faces.new(rings[0])
    bm.faces.new(list(reversed(rings[1])))
    return link(name, bm, material)


def path_rod(name, pts, r, material, segs=10):
    """A rod along a polyline, a rod for each leg (they overlap at the joints)."""
    return join(name, [rod(f"{name}_{i}", pts[i], pts[i + 1], r, material, segs) for i in range(len(pts) - 1)])


def box(name, lo, hi, material, bevel=0.0):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1)
    for v in bm.verts:
        v.co = g(*[(lo[i] + hi[i]) / 2 + v.co[i] * (hi[i] - lo[i]) for i in range(3)])
    o = link(name, bm, material, smooth=False)
    if bevel:
        m = o.modifiers.new("b", "BEVEL")
        m.width = bevel
        m.segments = 2
        apply(o, "b")
    return o


def apply(o, modifier):
    bpy.context.view_layer.objects.active = o
    o.select_set(True)
    bpy.ops.object.modifier_apply(modifier=modifier)
    o.select_set(False)


def torus(name, centre, R, r, material, axis="z", segs=40, tube=12):
    """A ring of radius R (its tube r) about the game axis, around centre."""
    bm = bmesh.new()
    rings = []
    for k in range(segs):
        a = 2 * math.pi * k / segs
        ring = []
        for j in range(tube):
            b = 2 * math.pi * j / tube
            rr, off = R + r * math.cos(b), r * math.sin(b)
            p = {"z": (rr * math.cos(a), rr * math.sin(a), off), "y": (rr * math.cos(a), off, rr * math.sin(a))}[axis]
            ring.append(bm.verts.new(g(centre[0] + p[0], centre[1] + p[1], centre[2] + p[2])))
        rings.append(ring)
    for k in range(segs):
        r0, r1 = rings[k], rings[(k + 1) % segs]
        for j in range(tube):
            bm.faces.new((r0[j], r0[(j + 1) % tube], r1[(j + 1) % tube], r1[j]))
    return link(name, bm, material)


def lump(name, centre, size, material, seed):
    """A rough lump of coal: a squashed icosphere, its points pushed about, flat-shaded so its facets catch the light."""
    rnd = random.Random(seed)
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=1, radius=1)
    sx, sy, sz = size * rnd.uniform(0.8, 1.2), size * rnd.uniform(0.55, 0.85), size * rnd.uniform(0.8, 1.2)
    for v in bm.verts:
        k = rnd.uniform(0.75, 1.15)
        v.co = g(centre[0] + v.co.x * sx * k, centre[1] + v.co.z * sy * k, centre[2] + v.co.y * sz * k)
    return link(name, bm, material, smooth=False)


def leaf(name, at, tip, width, material):
    """A flat leaf or petal with both faces, so it shows from either side."""
    side = (tip - at).cross(Vector((0, 1, 0)))
    side = side.normalized() * width if side.length > 1e-6 else Vector((width, 0, 0))
    mid = at + (tip - at) * 0.5
    bm = bmesh.new()
    pts = (at, mid + side, tip, mid - side)
    front = [bm.verts.new(g(*p)) for p in pts]
    back = [bm.verts.new(g(*(p + Vector((0, -0.0004, 0))))) for p in pts]
    bm.faces.new(front)
    bm.faces.new(list(reversed(back)))
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    me.materials.append(material)
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    return o


def remap(o, f):
    """Moves every point of o through f, in the game's axes."""
    for v in o.data.vertices:
        v.co = g(*f(ungame(v.co)))
    o.data.update()
    return o


def join(name, objs):
    for o in bpy.context.selected_objects:
        o.select_set(False)
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = name
    o.data.name = name
    o.select_set(False)
    return o


def part(name, objs):
    o = join(name, objs)
    parts.append(o)
    return o


def bail_arc(R, H, y0, z, n=24):
    """A bail's wire from one ear over to the other: rounder than a half circle, nearly flat over the top."""
    return [(math.cos(a) * R, y0 + H * math.sin(a) ** 0.5, z) for a in (math.pi * k / n for k in range(n + 1))]


# ---------------------------------------------------------------- the zinc bucket (T5)
FOOT_R, RIM_R, PAIL_H = 0.09, 0.118, 0.215
part("Bucket", [
    lathe("pail", [(0.0, 0.006), (FOOT_R - 0.004, 0.006), (FOOT_R, 0.0), (FOOT_R + 0.005, 0.01), (FOOT_R + 0.003, 0.018), (0.096, 0.06),
                   (0.0975, 0.066), (0.096, 0.07), (0.104, 0.12), (0.1055, 0.126), (0.104, 0.13), (0.112, 0.18), (RIM_R, PAIL_H - 0.008),
                   (RIM_R + 0.005, PAIL_H - 0.003), (RIM_R + 0.003, PAIL_H + 0.002), (RIM_R - 0.002, PAIL_H)], ZINC, 36),
    lathe("pail_in", [(RIM_R - 0.002, PAIL_H), (RIM_R - 0.004, PAIL_H - 0.008), (FOOT_R - 0.003, 0.012), (0.0, 0.012)], ZINC_IN, 36),
    # The ears: riveted lugs the bail turns in.
    box("ear_l", (-RIM_R, EAR_Y - 0.014, -0.012), (-(RIM_R - 0.009), EAR_Y + 0.014, 0.012), ZINC, 0.003),
    box("ear_r", (RIM_R - 0.009, EAR_Y - 0.014, -0.012), (RIM_R, EAR_Y + 0.014, 0.012), ZINC, 0.003),
])
part("Bail", [
    path_rod("bail_wire", bail_arc(RIM_R + 0.006, BAIL_H, 0.0, 0.0), 0.0028, IRON, 8),
    rod("bail_roll", (-0.064, BAIL_H - 0.004, 0), (0.064, BAIL_H - 0.004, 0), HANDLE_R, WOOD, 18),
])
part("Water", [lathe("water", [(0.0, 0.0), (1.0, 0.0)], WATER, 36)])

# ---------------------------------------------------------------- the pump's lever (T5)
d = Vector((0, math.sin(LEVER_UP), -math.cos(LEVER_UP)))
part("PumpHandle", [
    rod("boss", (-0.024, 0, 0), (0.024, 0, 0), 0.017, IRON, 16),
    rod("arm", (0, 0, 0), tuple(d * 0.17), 0.011, IRON, 12),
    rod("collar", tuple(d * 0.165), tuple(d * 0.178), 0.0155, IRON, 14),
    rod("grip", tuple(d * 0.178), tuple(d * (LEVER_LEN - 0.012)), HANDLE_R, IRON, 18),
    rod("knob", tuple(d * (LEVER_LEN - 0.014)), tuple(d * LEVER_LEN), 0.0165, IRON, 16),
    # The short end past the pivot, which lifts the plunger rod as the long end goes down.
    rod("stub", (0, 0, 0), tuple(-d * STUB), 0.01, IRON, 12),
    rod("stub_pin", tuple(-d * STUB + Vector((-0.016, 0, 0))), tuple(-d * STUB + Vector((0.016, 0, 0))), 0.006, IRON, 10),
])
# The pump itself: a fluted cast-iron column on a flange, the spout out to +x, a fork on its -x side that holds the
# lever's pivot (PUMP_PIVOT; the game lays the lever along -x), the plunger rod coming up out of its cap.
part("Pump", [
    lathe("column", [(0.0, 0.0), (0.066, 0.0), (0.066, 0.016), (0.05, 0.03), (0.046, 0.04), (0.044, 0.3), (0.052, 0.31), (0.057, 0.33),
                     (0.059, 0.37), (0.05, 0.38), (0.036, 0.395), (0.012, 0.405), (0.0, 0.405)], IRON, 28),
    *[rod(f"flute{k}", (math.cos(a) * 0.043, 0.05, math.sin(a) * 0.043), (math.cos(a) * 0.043, 0.29, math.sin(a) * 0.043), 0.0035, IRON, 6)
      for k, a in enumerate(2 * math.pi * (k + 0.5) / 10 for k in range(10))],
    *[rod(f"bolt{k}", (math.cos(a) * 0.056, 0.012, math.sin(a) * 0.056), (math.cos(a) * 0.056, 0.022, math.sin(a) * 0.056), 0.007, IRON, 6)
      for k, a in enumerate(2 * math.pi * k / 4 + math.pi / 4 for k in range(4))],
    rod("spout", (0.03, 0.3, 0), (SPOUT_X - 0.005, 0.29, 0), 0.018, IRON, 14),
    rod("spout_lip", (SPOUT_X - 0.012, 0.293, 0), (SPOUT_X, SPOUT_Y, 0), 0.016, IRON, 14),
    box("fork_a", (PUMP_PIVOT[0] - 0.016, 0.385, 0.025), (PUMP_PIVOT[0] + 0.016, PUMP_PIVOT[1] + 0.02, 0.033), IRON, 0.003),
    box("fork_b", (PUMP_PIVOT[0] - 0.016, 0.385, -0.033), (PUMP_PIVOT[0] + 0.016, PUMP_PIVOT[1] + 0.02, -0.025), IRON, 0.003),
    rod("pin", (PUMP_PIVOT[0], PUMP_PIVOT[1], -0.037), (PUMP_PIVOT[0], PUMP_PIVOT[1], 0.037), 0.006, IRON, 10),
    rod("gland", (0.0, 0.4, 0), (0.0, 0.418, 0), 0.014, IRON, 14),
])
# The plunger rod, its eye on the lever's stub pin at the origin, hanging down into the pump's cap.
part("Plunger", [
    rod("rod", (0, -0.006, 0), (0, -PLUNGER_LONG, 0), 0.006, IRON, 10),
    torus("eye", (0, 0, 0), 0.009, 0.004, IRON, "z", 16, 8),
])
# A falling stream of water, 1 long from the origin down (the game stretches it): a little narrower as it falls.
part("Stream", [lathe("stream", [(0.0, 0.0), (0.0075, 0.0), (0.0062, -0.5), (0.0052, -1.0), (0.0, -1.0)], WATER, 12)])

# ---------------------------------------------------------------- pots of dead roses (T5)
POT_H = 0.17
part("Pot", [
    lathe("pot", [(0.0, 0.0), (0.072, 0.0), (0.075, 0.006), (0.093, POT_H - 0.032), (0.104, POT_H - 0.03), (0.106, POT_H - 0.004),
                  (0.101, POT_H), (0.093, POT_H)], CLAY, 36),
    lathe("pot_in", [(0.093, POT_H), (0.09, POT_H - 0.03), (0.0, POT_H - 0.03)], CLAY_IN, 36),
])
part("Soil", [lathe("soil", [(0.0, 0.004), (0.03, 0.003), (0.06, 0.001), (0.0905, -0.003)], SOIL, 36)])


def rose_bush(name, seed):
    rnd = random.Random(seed)
    objs = []
    for k in range(7):
        a, lean = rnd.uniform(0, 2 * math.pi), rnd.uniform(0.02, 0.08)
        foot = Vector((math.cos(a) * 0.018, 0.0, math.sin(a) * 0.018))
        h = rnd.uniform(0.26, 0.42)
        mid = foot + Vector((math.cos(a) * lean * 0.5, h * 0.55, math.sin(a) * lean * 0.5))
        tip = foot + Vector((math.cos(a) * lean, h, math.sin(a) * lean))
        objs.append(path_rod(f"{name}_stem{k}", [foot, mid, tip], 0.0042, STEM, 6))
        # The head hangs over on a bent neck, dried dark and shut.
        droop = tip + Vector((math.cos(a) * 0.05, -rnd.uniform(0.03, 0.08), math.sin(a) * 0.05))
        objs.append(rod(f"{name}_neck{k}", tip, droop, 0.0035, STEM, 6))
        objs.append(lathe(f"{name}_head{k}", [(0.0, -0.034), (0.018 * rnd.uniform(0.8, 1.2), -0.028), (0.026, -0.011), (0.021, 0.0), (0.0, 0.006)],
                          ROSE, 12, at=tuple(droop)))
        for j in range(2):
            at = foot.lerp(tip, rnd.uniform(0.3, 0.75))
            b = rnd.uniform(0, 2 * math.pi)
            objs.append(leaf(f"{name}_leaf{k}{j}", at, at + Vector((math.cos(b) * 0.035, -0.012, math.sin(b) * 0.035)), 0.009, LEAF))
    for k in range(5):
        c = Vector((rnd.uniform(-0.07, 0.07), 0.006, rnd.uniform(-0.07, 0.07)))
        b = rnd.uniform(0, 2 * math.pi)
        objs.append(leaf(f"{name}_petal{k}", c, c + Vector((math.cos(b) * 0.02, 0.0, math.sin(b) * 0.02)), 0.008, ROSE))
    return part(name, objs)


rose_bush("Roses", 11)
rose_bush("RosesB", 23)

# ---------------------------------------------------------------- the hammer and nails (T13)
part("Hammer", [
    lathe("shaft", [(0.0, -0.085), (0.012, -0.085), (0.0148, -0.078), (HANDLE_R + 0.0012, -0.06), (HANDLE_R, 0.055), (0.0115, 0.13),
                    (0.0105, HEAD_Y - 0.02), (0.0112, HEAD_Y + 0.012), (0.0, HEAD_Y + 0.016)], ASH, 20),
    rod("face", (0, HEAD_Y, 0.0), (0, HEAD_Y, 0.052), 0.0145, STEEL, 20),
    rod("face_end", (0, HEAD_Y, 0.052), (0, HEAD_Y, 0.057), 0.0128, STEEL, 20),
    box("cheek", (-0.0115, HEAD_Y - 0.019, -0.022), (0.0115, HEAD_Y + 0.019, 0.022), STEEL, 0.003),
    path_rod("claw_l", [(-0.0055, HEAD_Y + 0.004, -0.02), (-0.0065, HEAD_Y - 0.003, -0.05), (-0.0075, HEAD_Y - 0.019, -0.08), (-0.0085, HEAD_Y - 0.042, -0.098)], 0.0052, STEEL, 8),
    path_rod("claw_r", [(0.0055, HEAD_Y + 0.004, -0.02), (0.0065, HEAD_Y - 0.003, -0.05), (0.0075, HEAD_Y - 0.019, -0.08), (0.0085, HEAD_Y - 0.042, -0.098)], 0.0052, STEEL, 8),
])


def nail(name, bent):
    shank = [(0, 0.0, 0), (0, -0.02, 0)] + ([(0, -0.026, 0.004), (0, -0.03, 0.04)] if bent else [(0, -0.058, 0)])
    objs = [path_rod(f"{name}_shank", shank, 0.0017, STEEL, 8),
            lathe(f"{name}_head", [(0.0, 0.0), (0.0042, 0.0), (0.0042, 0.0014), (0.0, 0.0016)], STEEL, 14, smooth=False)]
    if not bent:
        objs.append(lathe(f"{name}_tip", [(0.0017, -0.058), (0.0, -0.063)], STEEL, 8))
    return part(name, objs)


nail("Nail", False)
nail("BentNail", True)
paper = lathe("paper", [(0.0, -0.05), (0.008, -0.05), (0.018, -0.03), (0.021, 0.0), (0.017, 0.03), (0.007, 0.05), (0.0, 0.056)], PAPER, 10, smooth=False)
heads = [lathe(f"ph{k}", [(0.0, 0.052), (0.0042, 0.052), (0.0042, 0.0535), (0.0, 0.0535)], STEEL, 10, smooth=False,
               at=(0.0045 * math.cos(k * 2.1), 0, 0.0045 * math.sin(k * 2.1))) for k in range(3)]
remap(part("NailPaper", [paper] + heads), lambda p: Vector((p.y, 0.021 + p.x, p.z)))

# ---------------------------------------------------------------- the coal scuttle and coal (T14)


def hod_ring(y, r, lip, n=32):
    """A ring of the hod at height y: round behind, its front (+z) drawn out and widened into the pouring lip."""
    pts = []
    for k in range(n):
        a = 2 * math.pi * k / n
        f = max(0.0, math.sin(a)) ** 2
        pts.append((math.cos(a) * r * (1 + 0.15 * f * (lip > 0)), y, math.sin(a) * r + f * lip))
    return pts


bm = bmesh.new()
vr = [[bm.verts.new(g(*p)) for p in hod_ring(y, r, lip)] for y, r, lip in ((0.02, 0.11, 0.0), (0.12, 0.122, 0.035), (0.22, 0.128, 0.1), (0.275, 0.126, 0.16))]
for A, B in zip(vr, vr[1:]):
    for k in range(32):
        bm.faces.new((A[k], A[(k + 1) % 32], B[(k + 1) % 32], B[k]))
bm.faces.new(list(reversed(vr[0])))
hod = link("hod", bm, IRON)
m = hod.modifiers.new("s", "SOLIDIFY")
m.thickness = 0.003
apply(hod, "s")
rim = torus("hod_rim", (0, 0.275, 0.0), 0.126, 0.0042, RUST, "y", 32, 6)


def lip_out(p):
    a = math.atan2(p.z, p.x)
    f = max(0.0, math.sin(a)) ** 2
    return Vector((p.x * (1 + 0.15 * f), p.y, p.z + f * 0.16))


remap(rim, lip_out)
part("Scuttle", [
    hod, rim,
    lathe("hod_foot", [(0.0, 0.0), (0.1, 0.0), (0.104, 0.006), (0.1, 0.022), (0.0, 0.022)], IRON, 32),
    # The cast grip low behind, for tipping it.
    path_rod("hod_back", [(-0.04, 0.06, -0.108), (-0.04, 0.04, -0.14), (0.04, 0.04, -0.14), (0.04, 0.06, -0.108)], 0.007, IRON, 8),
    box("ear_l", (-0.137, 0.24, -0.024), (-0.124, 0.268, 0.0), IRON, 0.003),
    box("ear_r", (0.124, 0.24, -0.024), (0.137, 0.268, 0.0), IRON, 0.003),
])
# The bail swings free in its ears: its own part, the origin on the ears' pivot (0, SCUTTLE_EAR_Y, -0.012), upright.
part("ScuttleBail", [
    path_rod("hod_bail", bail_arc(0.134, SCUTTLE_BAIL_Y - SCUTTLE_EAR_Y, 0.0, 0.0), 0.003, IRON, 8),
    rod("hod_roll", (-0.064, SCUTTLE_BAIL_Y - SCUTTLE_EAR_Y - 0.004, 0.0), (0.064, SCUTTLE_BAIL_Y - SCUTTLE_EAR_Y - 0.004, 0.0), HANDLE_R, WOOD, 18),
])
rnd = random.Random(5)
heap = [lathe("coal_fill", [(0.0, 0.205), (0.118, 0.195), (0.0, 0.2)], COAL, 24)]
for k in range(36):
    a, rr = rnd.uniform(0, 2 * math.pi), math.sqrt(rnd.uniform(0, 1)) * 0.1
    heap.append(lump(f"c{k}", (math.cos(a) * rr, 0.2 + 0.055 * (1 - rr / 0.1) + rnd.uniform(-0.008, 0.008), math.sin(a) * rr + 0.03), rnd.uniform(0.018, 0.03), COAL, k))
part("Coal", heap)
part("CoalBed", [lump(f"e{k}", (rnd.uniform(-0.115, 0.115), 0.012 + rnd.uniform(0, 0.022), rnd.uniform(-0.04, 0.04)), rnd.uniform(0.016, 0.026), EMBER, 100 + k) for k in range(42)])
part("Lump", [lump("l", (0, 0, 0), 0.024, COAL, 999)])

# ---------------------------------------------------------------- the firebox, its door, the valve wheel (T14)
fb = [
    box("fb_top", (-FB_W / 2, MOUTH_H / 2, 0), (FB_W / 2, FB_H / 2, FB_D), IRON, 0.005),
    box("fb_bot", (-FB_W / 2, -FB_H / 2, 0), (FB_W / 2, -MOUTH_H / 2, FB_D + 0.012), IRON, 0.005),
    box("fb_l", (-FB_W / 2, -MOUTH_H / 2, 0), (-MOUTH_W / 2, MOUTH_H / 2, FB_D), IRON, 0.004),
    box("fb_r", (MOUTH_W / 2, -MOUTH_H / 2, 0), (FB_W / 2, MOUTH_H / 2, FB_D), IRON, 0.004),
    # The sill the scuttle's lip rests on.
    box("fb_sill", (-MOUTH_W / 2 - 0.012, -MOUTH_H / 2 - 0.014, FB_D), (MOUTH_W / 2 + 0.012, -MOUTH_H / 2 + 0.002, FB_D + 0.04), IRON, 0.004),
    # The sooty chamber, and a grate on its floor.
    box("in_back", (-MOUTH_W / 2, -MOUTH_H / 2, -0.004), (MOUTH_W / 2, MOUTH_H / 2, 0.004), SOOT),
    box("in_l", (-MOUTH_W / 2, -MOUTH_H / 2, 0.0), (-MOUTH_W / 2 + 0.004, MOUTH_H / 2, FB_D), SOOT),
    box("in_r", (MOUTH_W / 2 - 0.004, -MOUTH_H / 2, 0.0), (MOUTH_W / 2, MOUTH_H / 2, FB_D), SOOT),
    box("in_t", (-MOUTH_W / 2, MOUTH_H / 2 - 0.004, 0.0), (MOUTH_W / 2, MOUTH_H / 2, FB_D), SOOT),
    box("in_f", (-MOUTH_W / 2, -MOUTH_H / 2, 0.0), (MOUTH_W / 2, -MOUTH_H / 2 + 0.004, FB_D), SOOT),
]
fb += [rod(f"grate{k}", (-MOUTH_W / 2 + 0.03 + k * (MOUTH_W - 0.06) / 6, -MOUTH_H / 2 + 0.01, 0.01),
           (-MOUTH_W / 2 + 0.03 + k * (MOUTH_W - 0.06) / 6, -MOUTH_H / 2 + 0.01, FB_D - 0.01), 0.005, IRON, 6) for k in range(7)]
# Rivets round the plate, and the hinge's straps at the mouth's left.
for k in range(11):
    x = -FB_W / 2 + 0.022 + k * (FB_W - 0.044) / 10
    for y in (FB_H / 2 - 0.02, -FB_H / 2 + 0.022):
        fb.append(rod(f"rv{k}_{y:.2f}", (x, y, FB_D), (x, y, FB_D + 0.004), 0.0055, IRON, 8))
# The door shuts down onto the sill (its foot just over it) and laps the mouth above: its hinge line's y 0 is the mouth's middle.
DOOR_W, HINGE_X = MOUTH_W + 0.03, -MOUTH_W / 2 - 0.022
DOOR_LO, DOOR_HI = -MOUTH_H / 2 + 0.004, MOUTH_H / 2 + 0.034
DOOR_MID = (DOOR_LO + DOOR_HI) / 2
HINGE_YS = (DOOR_LO + 0.035, DOOR_HI - 0.035)
for y in HINGE_YS:
    fb.append(box(f"hinge_strap{y:.2f}", (HINGE_X - 0.04, y - 0.012, FB_D), (HINGE_X - 0.008, y + 0.012, FB_D + 0.008), IRON, 0.002))
part("Firebox", fb)
door = [
    box("dr", (0.008, DOOR_LO, 0.0), (DOOR_W, DOOR_HI, 0.016), IRON, 0.004),
    box("dr_rim", (0.02, DOOR_LO + 0.012, 0.016), (DOOR_W - 0.012, DOOR_HI - 0.012, 0.022), IRON, 0.002),
]
door += [box(f"slot{k}", (0.1 + k * 0.022, DOOR_MID + 0.045, 0.021), (0.112 + k * 0.022, DOOR_MID + 0.08, 0.024), SOOT) for k in range(5)]
for y in HINGE_YS:
    door.append(rod(f"knuckle{y:.2f}", (0, y - 0.022, 0.008), (0, y + 0.022, 0.008), 0.011, IRON, 12))
    door.append(box(f"strap{y:.2f}", (0.0, y - 0.012, 0.012), (0.09, y + 0.012, 0.02), IRON, 0.002))
# The bar handle: round (HANDLE_R), standing off the door on two brass posts, room for the fingers behind it.
hx = DOOR_W - 0.045
door += [
    rod("post_lo", (hx, DOOR_MID - 0.075, 0.02), (hx, DOOR_MID - 0.075, 0.068), 0.006, BRASS, 10),
    rod("post_hi", (hx, DOOR_MID + 0.075, 0.02), (hx, DOOR_MID + 0.075, 0.068), 0.006, BRASS, 10),
    rod("bar", (hx, DOOR_MID - 0.085, 0.068), (hx, DOOR_MID + 0.085, 0.068), HANDLE_R, BRASS, 18),
]
part("FireDoor", door)
WHEEL_R = 0.12
wheel = [torus("rim", (0, 0, 0), WHEEL_R, HANDLE_R, RED, "z", 48, 12)]
for k in range(5):
    a = 2 * math.pi * k / 5 + math.pi / 2
    wheel.append(rod(f"spoke{k}", (math.cos(a) * 0.022, math.sin(a) * 0.022, -0.014), (math.cos(a) * (WHEEL_R - 0.008), math.sin(a) * (WHEEL_R - 0.008), 0.0), 0.0075, RED, 8))
wheel += [rod("hub", (0, 0, -0.03), (0, 0, 0.004), 0.026, RED, 20), rod("nut", (0, 0, 0.004), (0, 0, 0.016), 0.012, IRON, 6)]
part("Wheel", wheel)

if out:
    for o in bpy.data.objects:
        o.select_set(o in parts)
    bpy.ops.export_scene.gltf(filepath=out[0], export_format="GLB", use_selection=True, export_yup=True, export_apply=True)
    print("CHORES: wrote", out[0], ":", ", ".join(o.name for o in parts))
for o in parts:
    lo = Vector([min(v.co[i] for v in o.data.vertices) for i in range(3)])
    hi = Vector([max(v.co[i] for v in o.data.vertices) for i in range(3)])
    print("CHORES %s: %d points, size (game) x %.3f y %.3f z %.3f" % (o.name, len(o.data.vertices), hi.x - lo.x, hi.z - lo.z, hi.y - lo.y))
if len(out) > 1:
    # A sheet: the parts in a grid on a grey world, seen from the game's front, a little above.
    sc = bpy.context.scene
    cols = 5
    bpy.data.objects["Water"].scale = (0.1, 0.1, 0.1)
    for k, o in enumerate(parts):
        o.location = g((k % cols) * 0.42 - 0.84, 0, -(k // cols) * 0.5)
    sc.world = bpy.data.worlds.new("w")
    sc.world.color = (0.35, 0.35, 0.37)
    for i, p in enumerate(((1.2, -2.0, 2.5), (-2.0, -1.0, 1.2))):
        L = bpy.data.lights.new("l%d" % i, "AREA")
        L.energy = 400 if i == 0 else 150
        L.size = 2
        lo_ = bpy.data.objects.new("l%d" % i, L)
        sc.collection.objects.link(lo_)
        lo_.location = p
        lo_.rotation_euler = (Vector((0, 0.8, 0)) - Vector(p)).to_track_quat("-Z", "Y").to_euler()
    cam = bpy.data.cameras.new("c")
    co = bpy.data.objects.new("c", cam)
    sc.collection.objects.link(co)
    sc.camera = co
    cam.lens = 35
    sc.render.resolution_x, sc.render.resolution_y = 1800, 1100
    co.location = (0.0, -1.9, 1.0)
    co.rotation_euler = (Vector((0, 0.75, 0.1)) - Vector(co.location)).to_track_quat("-Z", "Y").to_euler()
    sc.render.filepath = out[1]
    bpy.ops.render.render(write_still=True)
