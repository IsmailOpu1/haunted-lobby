# The watcher (tasks-v2 step 6, "A shadow that watches"): a still dark figure standing at a far doorway. A tall man in
# a long coat to his ankles and a top hat, his arms hanging straight, made of metaballs so his outline is soft like a
# shape seen in the dark. Never shaped like the ghost (pale, shrouded, long-haired: build_ghost.py) or any player
# (no top hats, no long coats). Matte near-black: he is seen against light, as a silhouette.
# Run (headless):
#   blender --background --factory-startup --python-exit-code 1 --python tools/art/blender/build_watcher.py [-- --preview DIR]
# Writes engine/Assets/Resources/Things/watcher.glb (one mesh, "Watcher", feet at the origin, facing -y: glTF +z).
import math
import os
import sys

import bpy
from mathutils import Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "../../.."))
OUT = os.path.join(ROOT, "engine/Assets/Resources/Things/watcher.glb")
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
PREVIEW = args[args.index("--preview") + 1] if "--preview" in args else None

bpy.ops.wm.read_factory_settings(use_empty=True)
mb = bpy.data.metaballs.new("watcher")
mb.resolution = 0.018
mb.render_resolution = 0.018
mb.threshold = 0.6
obj = bpy.data.objects.new("Watcher", mb)
bpy.context.scene.collection.objects.link(obj)


REACH = 2.0


def ball(at, r, kind="BALL", size=None, stiff=2.0):
    e = mb.elements.new()
    e.type = kind
    e.co = at
    # A metaball shows well inside its reach: the reach is the given size's REACH times.
    e.radius = r * REACH
    e.stiffness = stiff
    if size:
        e.size_x, e.size_y, e.size_z = size
    return e


# Heights (m): a tall man, 1.9 to the crown, the hat 0.2 above.
# The coat: from the shoulders to the ankles, widening below the waist (an ellipsoid column, stacked).
for z, w, d in ((1.45, 0.2, 0.12), (1.3, 0.18, 0.12), (1.12, 0.17, 0.12), (0.95, 0.19, 0.13), (0.75, 0.22, 0.15), (0.52, 0.22, 0.15), (0.3, 0.22, 0.15), (0.14, 0.22, 0.15)):
    ball((0, 0, z), 0.1, "ELLIPSOID", (w / 0.1 * 0.78, d / 0.1 * 0.72, 1.2))
# Shoulders, square and broad under the coat.
for s in (-1, 1):
    ball((s * 0.19, 0, 1.5), 0.08, "ELLIPSOID", (1.1, 0.8, 0.7))
# Arms hanging straight at the sides, long, the hands half hidden in the coat's fall.
for s in (-1, 1):
    for z in (1.4, 1.22, 1.04, 0.86):
        ball((s * 0.235, 0.01, z), 0.06, "ELLIPSOID", (0.85, 0.9, 1.5))
    ball((s * 0.235, 0.0, 0.72), 0.05, "ELLIPSOID", (0.7, 0.7, 1.0))
# Feet just showing below the hem.
for s in (-1, 1):
    ball((s * 0.09, -0.05, 0.04), 0.05, "ELLIPSOID", (0.9, 1.6, 0.5))
# Neck, the head bowed a little, the coat's high collar.
ball((0, 0.01, 1.62), 0.055, "ELLIPSOID", (1, 1, 1.2))
ball((0, 0, 1.58), 0.09, "ELLIPSOID", (1.2, 1.0, 0.5))
ball((0, -0.015, 1.74), 0.1, "ELLIPSOID", (1.0, 1.1, 1.15))
# The top hat: its brim, flat and wide, and its tall crown.
ball((0, -0.015, 1.86), 0.1, "ELLIPSOID", (1.55, 1.55, 0.12), stiff=4)
ball((0, -0.015, 1.97), 0.1, "ELLIPSOID", (0.82, 0.82, 1.0), stiff=4)
ball((0, -0.015, 2.05), 0.1, "ELLIPSOID", (0.85, 0.85, 0.6), stiff=4)

bpy.context.view_layer.objects.active = obj
obj.select_set(True)
bpy.ops.object.convert(target="MESH")
watcher = bpy.context.active_object
watcher.name = "Watcher"
dec = watcher.modifiers.new("dec", "DECIMATE")
dec.ratio = 0.35
bpy.ops.object.modifier_apply(modifier="dec")
bpy.ops.object.shade_smooth()
m = bpy.data.materials.new("watcher")
m.use_nodes = True
b = m.node_tree.nodes["Principled BSDF"]
b.inputs["Base Color"].default_value = (0.006, 0.006, 0.007, 1)
b.inputs["Roughness"].default_value = 1
watcher.data.materials.clear()
watcher.data.materials.append(m)
print("watcher:", len(watcher.data.polygons), "faces, height", round(watcher.dimensions.z, 2), "width", round(watcher.dimensions.x, 2))

os.makedirs(os.path.dirname(OUT), exist_ok=True)
bpy.ops.export_scene.gltf(filepath=OUT, export_format="GLB", use_selection=True, export_apply=True)

if PREVIEW:
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    sc.render.resolution_x, sc.render.resolution_y = 500, 700
    sc.world = bpy.data.worlds.new("w")
    sc.world.color = (0.5, 0.45, 0.38)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    sc.collection.objects.link(cam)
    cam.location = (0.0, -5, 1.1)
    cam.rotation_euler = (math.radians(90), 0, 0)
    cam.data.lens = 50
    sc.camera = cam
    for i, (x, rot) in enumerate(((0, 0), (0.6, 35))):
        watcher.rotation_euler = (0, 0, math.radians(rot))
        sc.render.filepath = os.path.join(PREVIEW, f"watcher_{i}.png")
        bpy.ops.render.render(write_still=True)
