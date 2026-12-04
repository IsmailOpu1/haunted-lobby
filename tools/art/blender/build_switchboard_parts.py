"""The switchboard's live parts (T2, GDD 26.18): a cord plug, a jack, a lamp, a number plate's rim, the desk's
plug hole, the operator's notes card and the brass clip that holds it on the board.

Run: blender -b --factory-startup -P tools/art/blender/build_switchboard_parts.py -- out.glb [preview.png]

Each part is its own object, named as below, with its origin where the game places it. Blender's -y is the game's
+z, so every part looks out along the game's +z:
- Plug: the tip at the origin, the plug running back along Blender +y (the game's -z): it goes into a jack along its own
  game +z. Its handle has its own material, "handle", which the game colours for each cable.
- Jack, Lamp, Plate, Hole: their front face at the origin, standing out of the board (or the desk) along the game's +z.
  The lamp's glass is "lamp", which the game lights. The plate's rim leaves its middle open for the game's enamel number.
- Notes: a stiff card, its middle at the origin, its written face looking along the game's +z (written by the game).
- Clip: a bulldog clip, its jaws' bite at the origin, the card held in it below; its back on the board at game z 0.
- Light: a brass picture light over the board: its wall plate's back at the origin (on the board), an arm out along the
  game's +z and a long hood open toward the board below it, a tube bulb inside ("lamp_bulb", which the game lights).
"""
import sys
from math import cos, pi, sin

import bmesh
import bpy
from mathutils import Vector

out = sys.argv[sys.argv.index("--") + 1:]

# The plug (an old operator's cord plug): brass tip, ring and sleeve, a brass collar, a bakelite handle, a cord spring.
TIP_R, SLEEVE_R, COLLAR_R = 0.0031, 0.0041, 0.0072
HANDLE_R, HANDLE_BACK_R, SPRING_R = 0.0098, 0.0072, 0.0046
# Along the plug from its tip.
TIP_L, RING_L, SLEEVE_L, COLLAR_L, HANDLE_L, SPRING_L = 0.0055, 0.0085, 0.022, 0.0045, 0.058, 0.018
JACK_R, JACK_HOLE_R, JACK_OUT = 0.0105, 0.0047, 0.0045
LAMP_R, LAMP_OUT = 0.0095, 0.009
PLATE_W, PLATE_H, PLATE_RIM, PLATE_OUT = 0.044, 0.03, 0.0035, 0.0018
HOLE_R, HOLE_IN_R = 0.0125, 0.0058
NOTES_W, NOTES_H, NOTES_T = 0.095, 0.13, 0.0014
CLIP_W = 0.04
# The picture light: hood length and radius, how far out and up its middle is from the wall plate, its bulb.
HOOD_L, HOOD_R, HOOD_T, HOOD_OUT, HOOD_UP, BULB_R = 0.46, 0.03, 0.0016, 0.125, 0.02, 0.0075

bpy.ops.wm.read_factory_settings(use_empty=True)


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


# Old, dulled brass, as the lighter's and the key's: polished brass mirrors the torch into a white glare.
BRASS = mat("brass", (0.5, 0.33, 0.11), 0.85, 0.42)
DARK = mat("hole", (0.012, 0.01, 0.009), 0.2, 0.85)
INSUL = mat("insulator", (0.03, 0.025, 0.02), 0.0, 0.45)
HANDLE = mat("handle", (0.55, 0.12, 0.08), 0.0, 0.35)
LAMP = mat("lamp", (0.22, 0.17, 0.09), 0.0, 0.12)
CARD = mat("notes", (0.78, 0.7, 0.52), 0.0, 0.8)
CARD_BACK = mat("notes_back", (0.62, 0.55, 0.4), 0.0, 0.85)
STEEL = mat("clip_steel", (0.08, 0.075, 0.07), 0.8, 0.45)
BULB = mat("lamp_bulb", (0.9, 0.82, 0.6), 0.0, 0.3)


def link(name, bm, material):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    o.data.materials.append(material)
    return o


def lathe(name, profile, material, segments=32, cap0=True, cap1=True):
    """profile: (radius, y) points; turned round Blender's y axis."""
    bm = bmesh.new()
    rings = [[bm.verts.new((r * cos(2 * pi * k / segments), y, r * sin(2 * pi * k / segments))) for k in range(segments)] for r, y in profile]
    for a, b in zip(rings, rings[1:]):
        for k in range(segments):
            bm.faces.new((a[k], b[k], b[(k + 1) % segments], a[(k + 1) % segments]))
    if cap0 and profile[0][0] > 0:
        bm.faces.new(rings[0])
    if cap1 and profile[-1][0] > 0:
        bm.faces.new(rings[-1][::-1])
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-7)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    o = link(name, bm, material)
    for p in o.data.polygons:
        p.use_smooth = True
    return o


def join(name, parts):
    bpy.ops.object.select_all(action="DESELECT")
    for o in parts:
        o.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.convert(target="MESH")
    bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = name
    return o


def box(name, lo, hi, material, bevel=0.0):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1)
    for v in bm.verts:
        v.co = Vector([lo[i] + (hi[i] - lo[i]) * (v.co[i] + 0.5) for i in range(3)])
    o = link(name, bm, material)
    if bevel:
        b = o.modifiers.new("b", "BEVEL")
        b.width = bevel
        b.segments = 2
    return o


# The plug: a rounded tip, a black band, the ring, a black band, the sleeve, the collar, the handle swelling and narrowing
# back to the cord's spring. Back is +y.
y = 0.0
tip = [(0.0, 0.0), (TIP_R * 0.6, 0.0006), (TIP_R * 0.92, 0.0018), (TIP_R, 0.0032), (TIP_R, TIP_L)]
y = TIP_L
band1 = [(TIP_R * 0.86, y), (TIP_R * 0.86, y + 0.0016)]
y += 0.0016
ring = [(SLEEVE_R * 0.92, y), (SLEEVE_R * 0.92, y + RING_L - 0.0016)]
y += RING_L - 0.0016
band2 = [(SLEEVE_R * 0.84, y), (SLEEVE_R * 0.84, y + 0.0016)]
y += 0.0016
sleeve0 = y
sleeve = [(SLEEVE_R, y), (SLEEVE_R, y + SLEEVE_L)]
y += SLEEVE_L
collar = [(SLEEVE_R, y), (COLLAR_R, y + 0.0006), (COLLAR_R, y + COLLAR_L - 0.0006), (HANDLE_R * 0.86, y + COLLAR_L)]
y += COLLAR_L
h0 = y
handle = [(HANDLE_R * 0.86, h0), (HANDLE_R, h0 + 0.004), (HANDLE_R * 1.04, h0 + 0.016), (HANDLE_R, h0 + 0.03),
          (HANDLE_R * 0.9, h0 + 0.042), (HANDLE_BACK_R, h0 + HANDLE_L - 0.004), (HANDLE_BACK_R * 0.82, h0 + HANDLE_L)]
y = h0 + HANDLE_L
spring = [(SPRING_R, y)]
for k in range(1, 13):
    spring.append((SPRING_R * (0.93 if k % 2 else 1.0) * (1 - 0.15 * k / 12), y + SPRING_L * k / 12))
plug = join("Plug", [
    lathe("p_tip", tip, BRASS),
    lathe("p_b1", band1, INSUL),
    lathe("p_ring", ring, BRASS),
    lathe("p_b2", band2, INSUL),
    lathe("p_sleeve", sleeve, BRASS),
    lathe("p_collar", collar, BRASS),
    lathe("p_handle", handle, HANDLE, segments=40),
    lathe("p_spring", spring, STEEL),
])
PLUG_L = y + SPRING_L
print("PLUG long %.4f, handle from %.4f to %.4f (middle %.4f), sleeve from %.4f" % (PLUG_L, h0, h0 + HANDLE_L, h0 + HANDLE_L / 2, sleeve0))

# The jack: a brass ferrule standing out of the board, a dark hole down its middle. Out is Blender -y.
jack = join("Jack", [
    lathe("j_ring", [(JACK_HOLE_R, -JACK_OUT), (JACK_R * 0.86, -JACK_OUT), (JACK_R, -JACK_OUT * 0.6), (JACK_R, 0.0), (JACK_R * 1.1, 0.0005)], BRASS, cap0=False, cap1=False),
    lathe("j_bore", [(JACK_HOLE_R, -JACK_OUT), (JACK_HOLE_R, 0.02), (0.0, 0.02)], DARK, cap0=False),
])

# The lamp: a brass bezel and a domed glass cap.
dome = [(LAMP_R * 0.72, -0.0035)]
for k in range(1, 9):
    a = pi / 2 * k / 8
    dome.append((LAMP_R * 0.72 * cos(a), -0.0035 - (LAMP_OUT - 0.0035) * sin(a)))
lamp = join("Lamp", [
    lathe("l_bezel", [(LAMP_R * 0.72, -0.0035), (LAMP_R * 0.85, -0.004), (LAMP_R, -0.0025), (LAMP_R, 0.0), (LAMP_R * 1.08, 0.0005)], BRASS, cap0=False, cap1=False),
    lathe("l_glass", dome, LAMP, cap0=False),
])

# The number plate's rim: a thin brass frame, open in the middle for the game's enamel.
w, h, r = PLATE_W / 2, PLATE_H / 2, PLATE_RIM
plate = join("Plate", [
    box("pl_t", (-w, -PLATE_OUT, h - r), (w, 0.0, h), BRASS, 0.0006),
    box("pl_b", (-w, -PLATE_OUT, -h), (w, 0.0, -h + r), BRASS, 0.0006),
    box("pl_l", (-w, -PLATE_OUT, -h + r), (-w + r, 0.0, h - r), BRASS, 0.0006),
    box("pl_r", (w - r, -PLATE_OUT, -h + r), (w, 0.0, h - r), BRASS, 0.0006),
])

# The desk's plug hole: a flat brass ferrule, a dark hole into the desk. Out of the desk is Blender -y too.
hole = join("Hole", [
    lathe("h_ring", [(HOLE_IN_R, -0.002), (HOLE_R * 0.9, -0.002), (HOLE_R, -0.0008), (HOLE_R, 0.0)], BRASS, cap0=False, cap1=False),
    lathe("h_bore", [(HOLE_IN_R, -0.002), (HOLE_IN_R, 0.03), (0.0, 0.03)], DARK, cap0=False),
])

# The notes: a stiff card with rounded corners and a slight bow, written face toward -y (the game writes on it).
bm = bmesh.new()
nx, nz, cr = 14, 18, 0.006


def bow(x):
    return -0.0018 * (1 - (2 * x / NOTES_W) ** 2)


grid = {}
for i in range(nx + 1):
    for j in range(nz + 1):
        x = -NOTES_W / 2 + NOTES_W * i / nx
        z = -NOTES_H / 2 + NOTES_H * j / nz
        # Round the corners by pulling the corner vertices in.
        dx, dz = abs(x) - (NOTES_W / 2 - cr), abs(z) - (NOTES_H / 2 - cr)
        if dx > 0 and dz > 0:
            d = (dx * dx + dz * dz) ** 0.5
            x = (NOTES_W / 2 - cr + dx * cr / d) * (1 if x > 0 else -1)
            z = (NOTES_H / 2 - cr + dz * cr / d) * (1 if z > 0 else -1)
        for side, off in (("f", -NOTES_T / 2), ("b", NOTES_T / 2)):
            grid[side, i, j] = bm.verts.new((x, bow(x) + off, z))
uv = bm.loops.layers.uv.new("UVMap")
for i in range(nx):
    for j in range(nz):
        f = bm.faces.new((grid["f", i, j], grid["f", i + 1, j], grid["f", i + 1, j + 1], grid["f", i, j + 1]))
        for loop, (a, b) in zip(f.loops, ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1))):
            loop[uv].uv = (a / nx, b / nz)
        f.material_index = 0
        g = bm.faces.new((grid["b", i, j + 1], grid["b", i + 1, j + 1], grid["b", i + 1, j], grid["b", i, j]))
        g.material_index = 1
for i in range(nx):
    for j in (0, nz):
        a, b = (i, j), (i + 1, j)
        e = bm.faces.new((grid["f", a[0], a[1]], grid["b", a[0], a[1]], grid["b", b[0], b[1]], grid["f", b[0], b[1]]))
        e.material_index = 1
for j in range(nz):
    for i in (0, nx):
        a, b = (i, j), (i, j + 1)
        e = bm.faces.new((grid["f", a[0], a[1]], grid["f", b[0], b[1]], grid["b", b[0], b[1]], grid["b", a[0], a[1]]))
        e.material_index = 1
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
notes = link("Notes", bm, CARD)
notes.data.materials.append(CARD_BACK)

# The clip: a black steel bulldog clip with brass wire handles; its jaws bite at the origin, its back on the board (+y).
cw = CLIP_W / 2
clip = join("Clip", [
    box("c_back", (-cw, 0.0005, -0.004), (cw, 0.0025, 0.018), STEEL, 0.0008),
    box("c_front", (-cw, -0.004, -0.002), (cw, -0.0025, 0.016), STEEL, 0.0008),
    box("c_spine", (-cw, -0.004, 0.016), (cw, 0.0025, 0.019), STEEL, 0.0008),
    box("c_wire_l", (-cw + 0.004, -0.0075, 0.017), (-cw + 0.0055, -0.0035, 0.03), BRASS),
    box("c_wire_r", (cw - 0.0055, -0.0075, 0.017), (cw - 0.004, -0.0035, 0.03), BRASS),
    box("c_wire_t", (-cw + 0.004, -0.0075, 0.0285), (cw - 0.004, -0.006, 0.03), BRASS),
])

# The picture light. The hood is a long shell round Blender's x axis, open on the side toward the board and down
# (Blender +y and -z), so the bulb inside lights the board and not your eyes.
def hood():
    bm = bmesh.new()
    seg = 28
    open_at = -1.05  # the opening's middle, radians in the y-z plane from +y toward +z (down and back to the board)
    a0, a1 = open_at + 1.25, open_at + 2 * pi - 1.25
    rings = []
    for x in (-HOOD_L / 2, HOOD_L / 2):
        ring = []
        for k in range(seg + 1):
            a = a0 + (a1 - a0) * k / seg
            for r in (HOOD_R, HOOD_R - HOOD_T):
                ring.append(bm.verts.new((x, -HOOD_OUT + r * cos(a), HOOD_UP + r * sin(a))))
        rings.append(ring)
    L, R = rings
    for k in range(seg):
        o0, i0, o1, i1 = 2 * k, 2 * k + 1, 2 * k + 2, 2 * k + 3
        bm.faces.new((L[o0], L[o1], R[o1], R[o0]))
        bm.faces.new((L[i1], L[i0], R[i0], R[i1]))
    for ring, flip in ((L, False), (R, True)):
        for k in range(seg):
            f = (ring[2 * k], ring[2 * k + 1], ring[2 * k + 3], ring[2 * k + 2])
            bm.faces.new(f[::-1] if flip else f)
    for k in (0, seg):
        f = (L[2 * k], R[2 * k], R[2 * k + 1], L[2 * k + 1])
        bm.faces.new(f if k == 0 else f[::-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    o = link("l_hood", bm, BRASS)
    for p_ in o.data.polygons:
        p_.use_smooth = True
    return o


def tube(name, a, b, r, material, segments=16):
    """A round tube from a to b."""
    d = Vector(b) - Vector(a)
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=segments, radius1=r, radius2=r, depth=d.length)
    o = link(name, bm, material)
    o.rotation_euler = d.to_track_quat("Z", "Y").to_euler()
    o.location = (Vector(a) + Vector(b)) / 2
    for p_ in o.data.polygons:
        p_.use_smooth = True
    return o


light = join("Light", [
    box("l_plate", (-0.028, -0.006, -0.018), (0.028, 0.0, 0.018), BRASS, 0.002),
    tube("l_arm", (0, -0.005, 0.0), (0, -HOOD_OUT + 0.012, HOOD_UP - 0.012), 0.0045, BRASS),
    hood(),
    tube("l_cap_l", (-HOOD_L / 2 + 0.004, -HOOD_OUT, HOOD_UP), (-HOOD_L / 2 + 0.03, -HOOD_OUT, HOOD_UP), 0.011, BRASS),
    tube("l_cap_r", (HOOD_L / 2 - 0.03, -HOOD_OUT, HOOD_UP), (HOOD_L / 2 - 0.004, -HOOD_OUT, HOOD_UP), 0.011, BRASS),
    tube("l_bulb", (-HOOD_L / 2 + 0.03, -HOOD_OUT, HOOD_UP), (HOOD_L / 2 - 0.03, -HOOD_OUT, HOOD_UP), BULB_R, BULB),
])
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

for o in (plug, jack, lamp, plate, hole, notes, clip, light):
    lo = Vector([min(v.co[i] for v in o.data.vertices) for i in range(3)])
    hi = Vector([max(v.co[i] for v in o.data.vertices) for i in range(3)])
    print("%s size (m): x %.4f y %.4f z %.4f" % (o.name, hi.x - lo.x, hi.y - lo.y, hi.z - lo.z))

if out:
    bpy.ops.export_scene.gltf(filepath=out[0], export_format="GLB", export_yup=True, export_apply=True)
    print("Parts written to", out[0])
if len(out) > 1:
    # A preview: the parts laid out side by side, lit from the front.
    sc = bpy.context.scene
    for k, o in enumerate((plug, jack, lamp, plate, hole, notes, clip)):
        o.location.x += -0.24 + k * 0.07
    light.location = (0.0, 0.0, 0.11)
    plug.rotation_euler = (0, 0, pi / 2.6)
    sc.world = bpy.data.worlds.new("w")
    sc.world.color = (0.05, 0.05, 0.05)
    for i, p in enumerate(((0.2, -0.5, 0.4), (-0.4, -0.3, 0.1))):
        L = bpy.data.lights.new("l%d" % i, "AREA")
        L.energy = 5
        L.size = 0.5
        lo_ = bpy.data.objects.new("l%d" % i, L)
        sc.collection.objects.link(lo_)
        lo_.location = p
        lo_.rotation_euler = (Vector((0, 0, 0)) - Vector(p)).to_track_quat("-Z", "Y").to_euler()
    cam = bpy.data.cameras.new("c")
    co = bpy.data.objects.new("c", cam)
    sc.collection.objects.link(co)
    sc.camera = co
    cam.lens = 50
    sc.render.resolution_x, sc.render.resolution_y = 1200, 500
    co.location = (0.0, -0.85, 0.22)
    co.rotation_euler = (Vector((0, 0, 0)) - Vector(co.location)).to_track_quat("-Z", "Y").to_euler()
    sc.render.filepath = out[1]
    bpy.ops.render.render(write_still=True)
