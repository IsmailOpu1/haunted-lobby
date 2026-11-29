"""The lighter for the cursed letter (GDD 26.18): an old brass flip-top with a hinged lid.

Run: blender -b -P tools/art/blender/build_lighter.py -- out.glb [preview.png]

Parts by name, for the game to move: Body, Lid (its origin on the hinge, opens about the depth
axis), Wheel (its origin on its axle). Foot at the origin, 58 mm tall with the lid shut.
"""
import sys
from math import atan2, cos, pi, sin

import bmesh
import bpy
from mathutils import Vector

out = sys.argv[sys.argv.index("--") + 1:]
W, D = 0.038, 0.013          # width, depth (m)
BODY_H, LID_H = 0.037, 0.021
R = 0.0022                   # rounded edges

bpy.ops.wm.read_factory_settings(use_empty=True)


def mat(name, rgb, metal, rough):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*rgb, 1)
    b.inputs["Metallic"].default_value = metal
    b.inputs["Roughness"].default_value = rough
    return m


BRASS = mat("brass", (0.55, 0.36, 0.12), 0.85, 0.36)
WORN = mat("brass_worn", (0.3, 0.19, 0.06), 0.8, 0.5)
STEEL = mat("steel", (0.36, 0.36, 0.37), 0.85, 0.42)
DARK = mat("dark", (0.015, 0.014, 0.013), 0.2, 0.8)
WICK = mat("wick", (0.5, 0.45, 0.36), 0, 0.95)


def finish(o, material, parent=None, bevel=0.0):
    o.data.materials.append(material)
    bpy.ops.object.select_all(action="DESELECT")
    o.select_set(True)
    bpy.context.view_layer.objects.active = o
    if bevel:
        b = o.modifiers.new("bevel", "BEVEL")
        b.width, b.segments = bevel, 4
        bpy.ops.object.modifier_apply(modifier="bevel")
    bpy.ops.object.shade_smooth_by_angle(angle=0.7)
    if parent is not None:
        o.parent = parent
        o.matrix_parent_inverse = parent.matrix_world.inverted()
    return o


def box(name, w, d, h, at, material, parent=None, bevel=0.0, turn=0.0):
    bpy.ops.mesh.primitive_cube_add(size=1, location=at)
    o = bpy.context.object
    o.name = name
    o.scale = (w, d, h)
    o.rotation_euler = (0, turn, 0)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    return finish(o, material, parent, bevel)


def rod(name, r, length, at, material, parent=None, axis="Y", segments=24):
    rot = {"Y": (pi / 2, 0, 0), "X": (0, pi / 2, 0), "Z": (0, 0, 0)}[axis]
    bpy.ops.mesh.primitive_cylinder_add(radius=r, depth=length, location=at, rotation=rot, vertices=segments)
    o = bpy.context.object
    o.name = name
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    return finish(o, material, parent)


def empty(name, at, parent=None):
    o = bpy.data.objects.new(name, None)
    bpy.context.collection.objects.link(o)
    o.location = at
    bpy.context.view_layer.update()
    if parent is not None:
        o.parent = parent
        o.matrix_parent_inverse = parent.matrix_world.inverted()
        bpy.context.view_layer.update()
    return o


root = empty("Lighter", (0, 0, 0))

# The case: rounded brass, a worn band where the lid meets it.
body = empty("Body", (0, 0, 0), root)
box("Case", W, D, BODY_H, (0, 0, BODY_H / 2), BRASS, body, R)
box("Seam", W * 0.965, D * 0.93, 0.0012, (0, 0, BODY_H + 0.0002), WORN, body)

# Engraved on the front: a thin oval with an M in it, for the Marrow.
bpy.ops.mesh.primitive_torus_add(major_radius=0.0085, minor_radius=0.0005, major_segments=48, minor_segments=8,
                                 location=(0, -D / 2 - 0.0001, BODY_H * 0.5), rotation=(pi / 2, 0, 0))
ring = bpy.context.object
ring.name = "Ring"
bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
ring.scale = (1, 1, 1.25)
bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
finish(ring, WORN, body)
E = 0.0045
for a, b in (((-E, -E), (-E, E)), ((-E, E), (0, -0.0015)), ((0, -0.0015), (E, E)), ((E, E), (E, -E))):
    dx, dz = b[0] - a[0], b[1] - a[1]
    length = (dx * dx + dz * dz) ** 0.5
    box("M", 0.0011, 0.0008, length + 0.0011, ((a[0] + b[0]) / 2, -D / 2 - 0.0001, BODY_H * 0.5 + (a[1] + b[1]) / 2), WORN, body, 0, atan2(dx, dz))

# The insert: steel, its windproof chimney with holes, the wick inside, and the wheel in its cheeks.
top = BODY_H
box("Insert", W * 0.9, D * 0.82, 0.003, (0, 0, top + 0.0012), STEEL, body, 0.0006)
CH_X, CH_W, CH_H = -0.004, 0.0135, 0.0155
box("Chimney front", CH_W, 0.0006, CH_H, (CH_X, -D * 0.34, top + 0.002 + CH_H / 2), STEEL, body)
box("Chimney back", CH_W, 0.0006, CH_H, (CH_X, D * 0.34, top + 0.002 + CH_H / 2), STEEL, body)
box("Chimney side", 0.0006, D * 0.68, CH_H, (CH_X - CH_W / 2, 0, top + 0.002 + CH_H / 2), STEEL, body)
box("Chimney end", 0.0006, D * 0.68, CH_H * 0.55, (CH_X + CH_W / 2, 0, top + 0.002 + CH_H * 0.275), STEEL, body)
for row in range(2):
    for col in range(4):
        for s in (-1, 1):
            rod("Hole", 0.00095, 0.0003, (CH_X - 0.0045 + col * 0.003, s * (D * 0.34 + 0.0003), top + 0.0068 + row * 0.0052), DARK, body, segments=16)
rod("Wick", 0.0014, 0.0105, (CH_X, 0, top + 0.0065), WICK, body, axis="Z", segments=12)
WX, WZ = 0.0068, top + 0.0105
for s in (-1, 1):
    box("Cheek", 0.006, 0.0007, 0.0105, (WX, s * 0.0031, top + 0.0062), STEEL, body)
wheel = empty("Wheel", (WX, 0, WZ), root)
rod("Rim", 0.0041, 0.0048, (WX, 0, WZ), STEEL, wheel, segments=28)
for i in range(28):
    a = i / 28 * 2 * pi
    box("Tooth", 0.0007, 0.0048, 0.0004, (WX + cos(a) * 0.0042, 0, WZ + sin(a) * 0.0042), DARK, wheel, 0, -a)
rod("Axle", 0.0009, 0.0078, (WX, 0, WZ), BRASS, wheel, segments=12)

# The lid, hung on a hinge at the left; hollow, so it looks right open.
HX, HZ = -W / 2 + 0.0004, BODY_H + 0.0006
lid = empty("Lid", (HX, 0, HZ), root)
bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 0, HZ + LID_H / 2))
shell = bpy.context.object
shell.name = "Lid case"
shell.scale = (W, D, LID_H)
bpy.ops.object.transform_apply(location=False, scale=True)
bev = shell.modifiers.new("bevel", "BEVEL")
bev.width, bev.segments = R, 4
bpy.ops.object.modifier_apply(modifier="bevel")
# Cut the rounded bottom off, then give the shell a thickness.
bm = bmesh.new()
bm.from_mesh(shell.data)
bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, 0, -LID_H / 2 + R), plane_no=(0, 0, -1), clear_outer=True)
for v in bm.verts:
    if v.co.z < -LID_H / 2 + R + 1e-5:
        v.co.z = -LID_H / 2
bm.to_mesh(shell.data)
bm.free()
thick = shell.modifiers.new("shell", "SOLIDIFY")
thick.thickness, thick.offset = 0.0007, -1
bpy.ops.object.modifier_apply(modifier="shell")
finish(shell, BRASS, lid)
for k in (-1, 0, 1):
    rod("Knuckle", 0.0012, 0.0032, (HX - 0.0006, k * 0.0035, HZ - 0.0003), WORN, lid if k == 0 else body, segments=16)

# One mesh for each part and material keeps the draws few.
for part in (body, wheel, lid):
    by = {}
    for c in list(part.children):
        by.setdefault(c.data.materials[0].name, []).append(c)
    for name, kids in by.items():
        bpy.ops.object.select_all(action="DESELECT")
        for k in kids:
            k.select_set(True)
        bpy.context.view_layer.objects.active = kids[0]
        if len(kids) > 1:
            bpy.ops.object.join()
        bpy.context.object.name = f"{part.name} {name}"

print("triangles", sum(len(p.vertices) - 2 for o in bpy.data.objects if o.type == "MESH" for p in o.data.polygons))
bpy.ops.export_scene.gltf(filepath=out[0], export_format="GLB", export_yup=True, export_apply=True)

if len(out) > 1:
    for size, watts, at in ((0.2, 3, (0.15, -0.2, 0.2)), (0.2, 1.5, (-0.2, -0.15, 0.1))):
        light = bpy.data.lights.new("l", "AREA")
        light.energy, light.size = watts, size
        lo = bpy.data.objects.new("l", light)
        lo.location = at
        lo.rotation_euler = (-Vector(at)).to_track_quat("-Z", "Y").to_euler()
        bpy.context.collection.objects.link(lo)
    world = bpy.data.worlds.new("w")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.25, 0.24, 0.22, 1)
    sc = bpy.context.scene
    sc.world = world
    lid.rotation_euler = (0, -2.0, 0)
    cam = bpy.data.objects.new("c", bpy.data.cameras.new("c"))
    bpy.context.collection.objects.link(cam)
    cam.location = (0.06, -0.16, 0.09)
    cam.rotation_euler = (Vector((-0.006, 0, 0.032)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    cam.data.clip_start = 0.01
    cam.data.lens = 65
    sc.camera = cam
    sc.render.engine = "CYCLES"
    sc.cycles.samples = 24
    sc.cycles.device = "CPU"
    sc.render.threads_mode, sc.render.threads = "FIXED", 2
    sc.render.resolution_x = sc.render.resolution_y = 640
    sc.render.filepath = out[1]
    bpy.ops.render.render(write_still=True)
