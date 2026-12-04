"""The grandfather clock's winding key (T1, GDD 26.18): old brass, a round shaft with a square socket at its
tip and a flat two-lobed handle that the fingers twist.

Run: blender -b --factory-startup -P tools/art/blender/build_winding_key.py -- out.glb [preview.png]

One part, "Key". The socket's mouth is at the origin and the shaft runs back from it along Blender's -y,
which is the game's -z: the key goes into its hole along its own +z. The handle is a flat plate in line with
the shaft, its lobes spread along x, its faces looking along z (Blender), y in the game.
"""
import sys
from math import cos, pi, sin

import bmesh
import bpy
from mathutils import Vector

out = sys.argv[sys.argv.index("--") + 1:]
SHAFT_R, SHAFT_L = 0.0032, 0.046      # the round shaft
SOCKET = 0.0018                       # half the square hole's side
COLLAR_R, COLLAR_L = 0.0055, 0.006    # a ring where the shaft meets the handle
WING_W, WING_T = 0.046, 0.0034        # the handle: across, thick
LOBE_R = 0.0105                       # each lobe's radius
WAIST = 0.0045                        # half the handle's height at its middle

bpy.ops.wm.read_factory_settings(use_empty=True)


def mat(name, rgb, metal, rough):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*rgb, 1)
    b.inputs["Metallic"].default_value = metal
    b.inputs["Roughness"].default_value = rough
    return m


# Old, dulled brass, as the lighter's: polished brass mirrors the torch into a white glare.
BRASS = mat("brass", (0.5, 0.33, 0.11), 0.85, 0.42)
DARK = mat("socket", (0.02, 0.018, 0.015), 0.3, 0.8)


def link(name, bm, material):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    o.data.materials.append(material)
    return o


def lathe(name, profile, segments=32):
    """profile: (radius, y) points from the tip back; turned round the y axis."""
    bm = bmesh.new()
    rings = [[bm.verts.new((r * cos(2 * pi * k / segments), y, r * sin(2 * pi * k / segments))) for k in range(segments)] for r, y in profile]
    for a, b in zip(rings, rings[1:]):
        for k in range(segments):
            bm.faces.new((a[k], b[k], b[(k + 1) % segments], a[(k + 1) % segments]))
    bm.faces.new(rings[0])
    bm.faces.new(rings[-1][::-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    o = link(name, bm, BRASS)
    for p in o.data.polygons:
        p.use_smooth = True
    return o


# The shaft: its mouth a little flared, a bead before the collar, the collar, a neck running into the handle's middle.
END = -SHAFT_L - COLLAR_L
shaft = lathe("shaft", [(SHAFT_R * 1.12, 0.0), (SHAFT_R * 1.12, -0.0025), (SHAFT_R, -0.004), (SHAFT_R, -SHAFT_L + 0.004),
                        (SHAFT_R * 1.25, -SHAFT_L + 0.002), (COLLAR_R, -SHAFT_L), (COLLAR_R, END),
                        (SHAFT_R * 1.3, END - 0.002), (SHAFT_R * 1.3, END - 0.004 - LOBE_R)])

# The square socket: a dark square just inside the mouth (the hole itself is too small to see in a hand).
bm = bmesh.new()
s = SOCKET
bm.faces.new([bm.verts.new(v) for v in ((-s, 0.0002, -s), (-s, 0.0002, s), (s, 0.0002, s), (s, 0.0002, -s))])
sock = link("socket", bm, DARK)

# The handle: two round lobes joined by a pinched waist, a flat plate in the x-y plane behind the shaft.
yc = END - 0.004 - LOBE_R
outline = []
N = 28
cx = WING_W / 2 - LOBE_R
for side in (1, -1):
    for k in range(N + 1):
        a = -pi / 2 + pi * k / N
        outline.append((side * (cx + LOBE_R * cos(a)), yc + side * LOBE_R * sin(a)))
    # The waist: a smooth hollow from this lobe to the other, at its narrowest in the middle.
    for k in range(1, 8):
        t = k / 8
        x = side * cx * (1 - 2 * t)
        outline.append((x, yc + side * (WAIST + (LOBE_R - WAIST) * (2 * t - 1) ** 2)))
bm = bmesh.new()
face = bm.faces.new([bm.verts.new((x, y, -WING_T / 2)) for x, y in outline])
ext = bmesh.ops.extrude_face_region(bm, geom=[face])
for v in [e for e in ext["geom"] if isinstance(e, bmesh.types.BMVert)]:
    v.co.z += WING_T
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
wings = link("wings", bm, BRASS)
bev = wings.modifiers.new("b", "BEVEL")
bev.width = 0.0011
bev.segments = 3
bev.limit_method = "ANGLE"

for o in (shaft, sock, wings):
    o.select_set(True)
bpy.context.view_layer.objects.active = shaft
bpy.ops.object.convert(target="MESH")
bpy.ops.object.join()
key = bpy.context.view_layer.objects.active
key.name = "Key"
lo = Vector([min(v.co[i] for v in key.data.vertices) for i in range(3)])
hi = Vector([max(v.co[i] for v in key.data.vertices) for i in range(3)])
print("KEY size (m): across %.4f long %.4f thick %.4f, handle's middle at y %.4f" % (hi.x - lo.x, hi.y - lo.y, hi.z - lo.z, yc))

if out:
    bpy.ops.export_scene.gltf(filepath=out[0], export_format="GLB", export_yup=True, export_apply=True)
    print("Key written to", out[0])
if len(out) > 1:
    sc = bpy.context.scene
    sc.world = bpy.data.worlds.new("w")
    sc.world.color = (0.05, 0.05, 0.05)
    for i, p in enumerate(((0.3, 0.3, 0.4), (-0.3, 0.1, 0.2))):
        L = bpy.data.lights.new("l%d" % i, "AREA")
        L.energy = 8
        L.size = 0.3
        lo_ = bpy.data.objects.new("l%d" % i, L)
        sc.collection.objects.link(lo_)
        lo_.location = p
        lo_.rotation_euler = (Vector((0, -0.035, 0)) - Vector(p)).to_track_quat("-Z", "Y").to_euler()
    cam = bpy.data.cameras.new("c")
    co = bpy.data.objects.new("c", cam)
    sc.collection.objects.link(co)
    sc.camera = co
    cam.lens = 85
    sc.render.resolution_x = sc.render.resolution_y = 700
    for name, at in (("", (0.13, 0.05, 0.09)), ("_side", (0.0, -0.035, 0.2)), ("_end", (0.0, -0.25, 0.03))):
        co.location = at
        co.rotation_euler = (Vector((0, -0.035, 0)) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
        sc.render.filepath = out[1].replace(".png", name + ".png")
        bpy.ops.render.render(write_still=True)
