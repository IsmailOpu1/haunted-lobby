"""S1, the bed that breathes (docs/plans/tasks-v2.md section 6, row 2): a sheet over someone in a guest bed.

Run: blender -b --factory-startup --python-exit-code 1 -P tools/art/blender/build_bed_shape.py -- out.glb [preview.png]

Two meshes from the same sheet, cloth-simulated here over a body made of rounded parts: "Lying" (on their back, the
head at Blender's +y end) and "Sitting" (sat up, the sheet over the head and down to the lap). The mattress top is
z = 0 and the sheet's middle is x = 0. Lying's vertex colour (red) is how much each point rises with a breath: the
chest and belly. The game lays it on the bed's own mattress and borrows the bed's linen and baked light.
"""
import math
import sys

import bmesh
import bpy
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:]
out = args[0]
preview = args[1] if len(args) > 1 else None
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.fps = 24

# The sheet: narrow enough for the narrowest guest mattress (0.88 m); the game widens it on wider beds.
SHEET_W, SHEET_L, CELL = 0.9, 1.95, 0.022
# The body (metres; y along the bed, the head end +y; z up from the mattress).
HEAD_Y = 0.72
# The sheet's head end, just over the crown.
HEAD_END = 0.82


def ellipsoid(name, centre, radii, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=14, location=centre, rotation=rot)
    o = bpy.context.object
    o.name = name
    o.scale = radii
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    return o


def join(name, parts):
    bpy.ops.object.select_all(action="DESELECT")
    for p in parts:
        p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    o = bpy.context.object
    o.name = name
    return o


def capsule(name, a, b, r):
    """A rounded limb from a to b, radius r."""
    a, b = Vector(a), Vector(b)
    d = b - a
    bpy.ops.mesh.primitive_cylinder_add(vertices=20, radius=r, depth=d.length, location=(a + b) / 2)
    o = bpy.context.object
    o.rotation_mode = "QUATERNION"
    o.rotation_quaternion = d.to_track_quat("Z", "Y")
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    parts = [o]
    for p in (a, b):
        bpy.ops.mesh.primitive_uv_sphere_add(segments=16, ring_count=10, radius=r, location=p)
        parts.append(bpy.context.object)
    return join(name, parts)


HIP = Vector((0, -0.1, 0.085))


def body():
    """A grown-up's shape under bedclothes: legs a little apart, fixed; and the upper body (head, chest, belly, arms by
    the sides) on a hinge at the hips, so it can sit up. Upright, its parts stand over the hinge; the hinge turned
    -90 degrees round x lays them back toward the head end (+y)."""
    legs = [ellipsoid("hips", HIP, (0.18, 0.14, 0.08))]
    for s in (-1, 1):
        legs.append(capsule("thigh", (s * 0.09, -0.18, 0.07), (s * 0.11, -0.58, 0.065), 0.07))
        legs.append(capsule("shin", (s * 0.11, -0.6, 0.06), (s * 0.13, -0.98, 0.05), 0.052))
        legs.append(ellipsoid("foot", (s * 0.14, -1.03, 0.09), (0.045, 0.05, 0.09)))
    fixed = join("legs", legs)
    # Upright, relative to the hinge: x across, y toward the head end, z up the back (the front is -y).
    up = [ellipsoid("head", (0, 0.02, 0.74), (0.085, 0.1, 0.105)),
          ellipsoid("neck", (0, 0.02, 0.6), (0.06, 0.06, 0.08)),
          ellipsoid("chest", (0, 0.0, 0.45), (0.2, 0.1, 0.19)),
          ellipsoid("belly", (0, -0.01, 0.2), (0.17, 0.085, 0.15))]
    for s in (-1, 1):
        up.append(capsule("arm", (s * 0.235, 0.0, 0.56), (s * 0.25, 0.0, 0.3), 0.045))
        up.append(capsule("forearm", (s * 0.25, -0.01, 0.28), (s * 0.22, -0.02, 0.04), 0.04))
    upper = join("upper", up)

    # Its points as placed (relative to the hinge), its origin at the hinge.
    bpy.ops.object.transform_apply(location=True, rotation=False, scale=False)
    pivot = bpy.data.objects.new("hinge", None)
    scene.collection.objects.link(pivot)
    pivot.location = HIP
    upper.parent = pivot
    upper.location = (0, 0, 0)
    pivot.rotation_euler = (math.radians(-90), 0, 0)
    for o in (fixed, upper):
        o.modifiers.new("collide", "COLLISION")
        o.collision.thickness_outer = 0.012
        o.collision.cloth_friction = 80
    return pivot


def mattress():
    bpy.ops.mesh.primitive_plane_add(size=1, location=(0, 0, 0))
    o = bpy.context.object
    o.name = "mattress"
    o.scale = (3, 4, 1)
    bpy.ops.object.transform_apply(scale=True)
    o.modifiers.new("collide", "COLLISION")
    o.collision.thickness_outer = 0.004
    o.collision.cloth_friction = 12
    return o


def sheet(z):
    nx, ny = round(SHEET_W / CELL), round(SHEET_L / CELL)
    bpy.ops.mesh.primitive_grid_add(x_subdivisions=nx, y_subdivisions=ny, size=1, location=(0, 0, z))
    o = bpy.context.object
    o.name = "sheet"
    o.scale = (SHEET_W, SHEET_L, 1)
    bpy.ops.object.transform_apply(location=True, scale=True)
    # Its head end lies just past the crown.
    for v in o.data.vertices:
        v.co.y += HEAD_END - SHEET_L / 2
    # Planar UVs, a metre of linen to a unit of the bed's texture.
    uv = o.data.uv_layers.active or o.data.uv_layers.new(name="UVMap")
    for loop in o.data.loops:
        co = o.data.vertices[loop.vertex_index].co
        uv.data[loop.index].uv = (co.x + 0.5, co.y + 0.5)
    c = o.modifiers.new("cloth", "CLOTH").settings
    c.quality = 10
    c.mass = 0.12
    c.tension_stiffness = c.compression_stiffness = 12
    c.shear_stiffness = 6
    c.bending_stiffness = 0.06
    c.air_damping = 2.5
    coll = o.modifiers["cloth"].collision_settings
    coll.distance_min = 0.006
    coll.collision_quality = 4
    coll.use_self_collision = True
    coll.self_distance_min = 0.004
    return o


# Lying, the sheet settles over SETTLE frames. Sat up (the hinge turned from -90 to LEAN degrees, a little forward),
# the settled sheet is first bent with the body at the hips, then settles again over the upright body for SIT_SETTLE.
SETTLE, SIT_SETTLE, LEAN = 60, 90, 8


def run(s, frames):
    scene.frame_start, scene.frame_end = 1, frames
    s.modifiers["cloth"].point_cache.frame_start = 1
    s.modifiers["cloth"].point_cache.frame_end = frames
    for f in range(1, frames + 1):
        scene.frame_set(f)
    return bpy.data.meshes.new_from_object(s.evaluated_get(bpy.context.evaluated_depsgraph_get()))


def clear():
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)


def simulate():
    """One sheet over one body: settled lying; then bent at the hips as they sit up, and settled again."""
    clear()
    body()
    mattress()
    lying = run(sheet(0.34), SETTLE)
    clear()
    hinge = body()
    hinge.rotation_euler = (math.radians(LEAN), 0, 0)
    mattress()
    s = sheet(0.34)
    # Bent with the body: a point beyond the hips turns with the hinge, fully from 12 cm past it, not at all behind it.
    turn = math.radians(LEAN + 90)
    for v, w in zip(s.data.vertices, lying.vertices):
        y, z = w.co.y - HIP.y, w.co.z - HIP.z
        k = min(1.0, max(0.0, (y + 0.05) / 0.17))
        k = k * k * (3 - 2 * k)
        a = turn * k
        v.co = (w.co.x, HIP.y + y * math.cos(a) - z * math.sin(a), HIP.z + y * math.sin(a) + z * math.cos(a))
    # The patch resting on the crown is held where it lies, as a sheet's own grip on a head would hold it (cloth friction
    # alone lets the whole sheet slide off into the lap); everything else drapes round the shoulders.
    top = max(v.co.z for v in s.data.vertices)
    held = s.vertex_groups.new(name="crown")
    held.add([v.index for v in s.data.vertices if v.co.z > top - 0.05 and abs(v.co.x) < 0.07], 1.0, "REPLACE")
    s.modifiers["cloth"].settings.vertex_group_mass = "crown"
    return lying, run(s, SIT_SETTLE)


lying, sitting = simulate()
clear()


def finish(name, mesh, breath):
    o = bpy.data.objects.new(name, mesh)
    scene.collection.objects.link(o)
    bm = bmesh.new()
    bm.from_mesh(mesh)
    # A cloth's last frame keeps a little jitter: smoothed once, the folds stay.
    bmesh.ops.smooth_vert(bm, verts=bm.verts, factor=0.35, use_axis_x=True, use_axis_y=True, use_axis_z=True)
    # Nothing below the mattress (the collider's margin lets a few points through).
    for v in bm.verts:
        v.co.z = max(v.co.z, 0.004)
    bm.to_mesh(mesh)
    bm.free()
    for p in mesh.polygons:
        p.use_smooth = True
    if breath:
        col = mesh.color_attributes.new("Col", "BYTE_COLOR", "POINT")
        for v in mesh.vertices:
            # The chest rises most, the belly a little; nothing where the sheet lies on the mattress.
            chest = math.exp(-((v.co.y - 0.33) / 0.17) ** 2 - (v.co.x / 0.2) ** 2)
            belly = 0.55 * math.exp(-((v.co.y - 0.08) / 0.14) ** 2 - (v.co.x / 0.17) ** 2)
            lift = min(1.0, (chest + belly) * min(1.0, v.co.z / 0.08))
            col.data[v.index].color = (lift, 0, 0, 1)
    linen = bpy.data.materials.get("linen") or bpy.data.materials.new("linen")
    linen.use_nodes = True
    linen.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.72, 0.69, 0.62, 1)
    linen.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.9
    mesh.materials.append(linen)
    return o


a = finish("Lying", lying, True)
b = finish("Sitting", sitting, False)
for o in (a, b):
    o.select_set(True)
bpy.ops.export_scene.gltf(filepath=out, export_format="GLB", use_selection=True, export_apply=True,
                          export_normals=True, export_texcoords=True, export_materials="EXPORT", export_yup=True)
print("bed shape:", len(lying.vertices), "points lying,", len(sitting.vertices), "sitting; highest",
      round(max(v.co.z for v in lying.vertices), 3), round(max(v.co.z for v in sitting.vertices), 3))

if preview:
    # Lying on the left, sat up on the right (moved over for the picture).
    b.location.x = 1.2
    bpy.ops.mesh.primitive_plane_add(size=6, location=(0.6, 0, -0.001))
    bpy.ops.object.light_add(type="AREA", location=(1.5, -1.5, 2.5))
    bpy.context.object.data.energy = 400
    bpy.context.object.data.size = 2
    bpy.ops.object.camera_add(location=(3.2, -3.4, 2.1))
    cam = bpy.context.object
    cam.rotation_euler = (math.radians(66), 0, math.radians(38))
    scene.camera = cam
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 900, 600
    scene.render.filepath = preview
    bpy.ops.render.render(write_still=True)
