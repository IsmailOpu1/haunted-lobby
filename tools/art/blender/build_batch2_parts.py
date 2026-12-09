"""The live parts of the batch-two chores (E1 the power panel, E4 the safe; GDD 26.18): every thing a hand holds or the
game moves, made with build_chores_parts.py's helpers. Every handle a fist takes is one round bar of HANDLE_R (the
"handle" grip); the fuse's knob is the switchboard plug's handle and neck (the "plug" grip); the dial's wing is the
winding key's bow and collar (the "windingKey" grip), so the checked grips fit them as they are.

Run: blender -b --factory-startup -P tools/art/blender/build_batch2_parts.py -- out.glb [preview.png]

Points are in the game's axes (x right, y up, z ahead; the parts face +z, toward whoever works them, so as you face
one its own right is -x) and each part's origin is where the game places it:
- FusePanel: the lighting panel on the wall, the middle of its back at the origin (y 0 its middle): a mahogany board, a
  slate plate above with four porcelain fuse bases in a row (their floors at z PLATE_Z + 0.004, middles at FUSE_X[i],
  FUSE_Y), a tin tray under them (its floor at TRAY_Y, from z TRAY_Z0 to TRAY_Z1), and below, a slate plate with the
  main switch's jaws and pivot (its axis along x at (0, PIVOT_Y, PIVOT_Z)). A brass plate over it all says LIGHTING.
- PilotLamp: the pilot lamp's glass (material "pilot", which the game lights), its foot's middle at the origin.
- Fuse, FuseBurnt: a porcelain fuse carrier, the origin at the middle of its back (its blades behind, z < 0), its knob
  standing out +z: the knob's handle (the plug grip's) middle at (0, 0, KNOB_MID).
- FuseLever: the main switch's lever, the origin on its pivot's axis, its copper blades up +y (live) to the bar: a round
  bar of HANDLE_R across x, its middle at (0, LEVER_LONG, 0).
- Safe: a small iron safe, the middle of its foot at the origin, its back on the wall, its front at z SAFE_D, the door's
  opening from x -OPEN_W/2..OPEN_W/2, y OPEN_Y0..OPEN_Y1. SafeDoor: its door, the origin on its hinge line at the
  opening's foot on the left as you face it (+x; the door runs to -x), its face at z 0, its back into the opening; the
  dial's middle at DIAL_ON_DOOR and the handle's spindle at HANDLE_ON_DOOR. SafeBolts: the three bolts at the door's far
  edge (behind its face), which the handle draws in (+x).
- SafeDial: the numbered dial, the middle of its face at the origin, facing +z; 40 numbers increasing counterclockwise
  as you see it (turning it right brings the higher ones to the top). SafeWing: the dial's wing (the winding key's bow
  and collar), the origin in the bow's middle, its collar back (-z) into the dial: it stands at (0, 0, WING_Z) on it.
- SafeHandle: the lever handle, the origin on its spindle, its bar out to the right as you face it (-x): the fist round
  its middle at (-HANDLE_MID, 0, HANDLE_OUT).
"""
import math
import random
import os
import sys

import bpy
from mathutils import Matrix, Vector

HERE = os.path.abspath(os.path.join(os.path.dirname(__file__), "../../.."))
_text = open(os.path.join(HERE, "tools/art/blender/build_chores_parts.py"), encoding="utf-8").read()
out = sys.argv[sys.argv.index("--") + 1:]
HANDLE_R = 0.0135
bpy.ops.wm.read_factory_settings(use_empty=True)
exec(compile(_text[_text.index("import bmesh"):_text.index("from mathutils")], "build_chores_parts.py", "exec"), globals())
exec(compile(_text[_text.index("def g(x, y, z):"):_text.index("def bail_arc")], "build_chores_parts.py", "exec"), globals())

# The house's own dull finishes.
MAHOGANY = mat("mahogany", (0.075, 0.03, 0.016), 0.0, 0.45)
SLATE = mat("slate", (0.045, 0.048, 0.055), 0.0, 0.6)
PORCELAIN = mat("porcelain", (0.62, 0.6, 0.55), 0.0, 0.22)
SCORCHED = mat("scorched_porcelain", (0.1, 0.075, 0.06), 0.0, 0.6)
COPPER = mat("copper", (0.45, 0.2, 0.1), 0.85, 0.4)
BLACK_BRASS = mat("blackened_brass", (0.12, 0.08, 0.04), 0.7, 0.6)
TIN = mat("tin", (0.3, 0.3, 0.29), 0.75, 0.45)
LEAD = mat("lead", (0.13, 0.13, 0.14), 0.4, 0.6)
EBONITE = mat("ebonite", (0.025, 0.022, 0.02), 0.0, 0.35)
PILOT = mat("pilot", (0.55, 0.16, 0.06), 0.0, 0.15)
SAFE_GREEN = mat("safe_green", (0.035, 0.07, 0.045), 0.35, 0.45)
SAFE_IN = mat("safe_inside", (0.07, 0.07, 0.072), 0.5, 0.6)
FELT = mat("felt", (0.12, 0.02, 0.025), 0.0, 0.95)
DIAL_FACE = mat("dial_face", (0.02, 0.02, 0.022), 0.3, 0.4)
ENGRAVE = mat("engraving", (0.62, 0.58, 0.48), 0.2, 0.5)
GILT = mat("gilt", (0.5, 0.34, 0.1), 0.9, 0.35)


def text_mesh(name, body, centre, size, material, depth=0.0006, turn=0.0):
    """Words in Blender's own font, raised depth off a face toward the game's +z, their middle at centre, upright, turned
    turn radians counterclockwise as you see them from in front."""
    cu = bpy.data.curves.new(name, "FONT")
    cu.body = body
    cu.size = size
    cu.align_x = "CENTER"
    cu.align_y = "CENTER"
    cu.extrude = depth / 2
    o = bpy.data.objects.new(name, cu)
    bpy.context.scene.collection.objects.link(o)
    for s in bpy.context.selected_objects:
        s.select_set(False)
    o.select_set(True)
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.convert(target="MESH")
    o = bpy.context.view_layer.objects.active
    # Blender's text lies in its x-y plane facing +z. The game's +z is Blender's -y and the right of whoever faces the
    # part is Blender's +x, so stood up into Blender's x-z plane the words read left to right from in front; seen from
    # in front (along Blender's +y) counterclockwise is a turn about Blender's -y.
    o.matrix_world = Matrix.Translation(g(*centre) + g(0, 0, depth / 2)) @ Matrix.Rotation(-turn, 4, "Y") @ Matrix.Rotation(math.radians(90), 4, "X")
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    o.select_set(False)
    o.data.materials.clear()
    o.data.materials.append(material)
    return o


def disc(name, centre, r, z0, z1, material, segs=48):
    """A round slab facing the game's +z."""
    return rod(name, (centre[0], centre[1], z0), (centre[0], centre[1], z1), r, material, segs)


def stand_out(o, z0=0.0):
    """A shape turned about the game's y (lathe), laid to stand out along +z from z0."""
    return remap(o, lambda v: Vector((v.x, v.z, v.y + z0)))


def spin(o, theta):
    """Turns a shape theta radians counterclockwise about the game's z, as you see it from in front (whose right is -x)."""
    c, s = math.cos(theta), math.sin(theta)

    def f(v):
        u, w = -v.x, v.y
        return Vector((-(u * c - w * s), u * s + w * c, v.z))
    return remap(o, f)


# ---------------------------------------------------------------- the lighting panel (E1)
BOARD_W, BOARD_H, BOARD_D = 0.48, 0.66, 0.025
PLATE_Z = BOARD_D + 0.012
FUSE_X = [-0.135 + i * 0.09 for i in range(4)]
FUSE_Y = 0.17
BASE_Z = PLATE_Z + 0.022
TRAY_Y, TRAY_Z0, TRAY_Z1 = 0.035, PLATE_Z, PLATE_Z + 0.075
PIVOT_Y, PIVOT_Z = -0.25, PLATE_Z + 0.03
LEVER_LONG = 0.15
panel = [
    box("board", (-BOARD_W / 2, -BOARD_H / 2, 0), (BOARD_W / 2, BOARD_H / 2, BOARD_D), MAHOGANY, 0.006),
    box("board_trim", (-BOARD_W / 2 + 0.012, -BOARD_H / 2 + 0.012, BOARD_D), (BOARD_W / 2 - 0.012, BOARD_H / 2 - 0.012, BOARD_D + 0.003), MAHOGANY, 0.002),
    box("plate_up", (-0.205, 0.06, BOARD_D), (0.205, 0.285, PLATE_Z), SLATE, 0.003),
    box("plate_low", (-0.14, -0.31, BOARD_D), (0.14, -0.03, PLATE_Z), SLATE, 0.003),
]
for i, x in enumerate(FUSE_X):
    # A glazed base round a recess the carrier's blades go into, brass clips at its top and foot.
    panel += [
        box(f"base{i}_l", (x - 0.034, FUSE_Y - 0.075, PLATE_Z), (x - 0.03, FUSE_Y + 0.075, BASE_Z), PORCELAIN, 0.0015),
        box(f"base{i}_r", (x + 0.03, FUSE_Y - 0.075, PLATE_Z), (x + 0.034, FUSE_Y + 0.075, BASE_Z), PORCELAIN, 0.0015),
        box(f"base{i}_t", (x - 0.034, FUSE_Y + 0.064, PLATE_Z), (x + 0.034, FUSE_Y + 0.075, BASE_Z), PORCELAIN, 0.0015),
        box(f"base{i}_b", (x - 0.034, FUSE_Y - 0.075, PLATE_Z), (x + 0.034, FUSE_Y - 0.064, BASE_Z), PORCELAIN, 0.0015),
        box(f"base{i}_floor", (x - 0.03, FUSE_Y - 0.064, PLATE_Z), (x + 0.03, FUSE_Y + 0.064, PLATE_Z + 0.004), SOOT),
        box(f"clip{i}_t", (x - 0.012, FUSE_Y + 0.048, PLATE_Z + 0.004), (x + 0.012, FUSE_Y + 0.058, BASE_Z - 0.004), BRASS, 0.001),
        box(f"clip{i}_b", (x - 0.012, FUSE_Y - 0.058, PLATE_Z + 0.004), (x + 0.012, FUSE_Y - 0.048, BASE_Z - 0.004), BRASS, 0.001),
        rod(f"screw{i}_t", (x, FUSE_Y + 0.069, BASE_Z - 0.002), (x, FUSE_Y + 0.069, BASE_Z + 0.001), 0.0035, BRASS, 10),
        rod(f"screw{i}_b", (x, FUSE_Y - 0.069, BASE_Z - 0.002), (x, FUSE_Y - 0.069, BASE_Z + 0.001), 0.0035, BRASS, 10),
        # Numbered 1 to 4 from the left as you face it (the game's +x is your left).
        text_mesh(f"num{i}", str(4 - i), (x, FUSE_Y + 0.093, PLATE_Z), 0.016, ENGRAVE),
    ]
# The tin tray under the row, with a lip, for the spare.
panel += [
    box("tray_floor", (-0.17, TRAY_Y - 0.002, TRAY_Z0), (0.17, TRAY_Y, TRAY_Z1), TIN, 0.001),
    box("tray_lip", (-0.17, TRAY_Y, TRAY_Z1 - 0.002), (0.17, TRAY_Y + 0.016, TRAY_Z1), TIN, 0.001),
    box("tray_end_l", (-0.172, TRAY_Y, TRAY_Z0), (-0.17, TRAY_Y + 0.016, TRAY_Z1), TIN),
    box("tray_end_r", (0.17, TRAY_Y, TRAY_Z0), (0.172, TRAY_Y + 0.016, TRAY_Z1), TIN),
]
for k, x in enumerate((-0.14, 0.14)):
    panel.append(rod(f"tray_stay{k}", (x, TRAY_Y - 0.002, TRAY_Z1 - 0.004), (x, TRAY_Y - 0.03, PLATE_Z + 0.002), 0.0025, TIN, 8))
# The main switch's jaws (the blades go in at the top when it is up) and its pivot.
for x in (-0.03, 0.03):
    panel += [
        box(f"jaw{x:.2f}_a", (x - 0.009, PIVOT_Y + LEVER_LONG - 0.035, PLATE_Z), (x - 0.004, PIVOT_Y + LEVER_LONG - 0.005, PIVOT_Z + 0.012), COPPER, 0.001),
        box(f"jaw{x:.2f}_b", (x + 0.004, PIVOT_Y + LEVER_LONG - 0.035, PLATE_Z), (x + 0.009, PIVOT_Y + LEVER_LONG - 0.005, PIVOT_Z + 0.012), COPPER, 0.001),
        box(f"pivot{x:.2f}", (x - 0.011, PIVOT_Y - 0.014, PLATE_Z), (x + 0.011, PIVOT_Y + 0.014, PIVOT_Z + 0.008), COPPER, 0.002),
    ]
panel.append(rod("pivot_pin", (-0.045, PIVOT_Y, PIVOT_Z), (0.045, PIVOT_Y, PIVOT_Z), 0.004, BRASS, 10))
# The supply comes down to the board in its lead sheath.
panel.append(rod("cable", (-0.18, BOARD_H / 2 - 0.02, 0.012), (-0.18, BOARD_H / 2 + 0.35, 0.012), 0.009, LEAD, 10))
panel += [box("label", (-0.09, 0.298, BOARD_D), (0.09, 0.322, BOARD_D + 0.002), BRASS, 0.001),
          text_mesh("label_text", "LIGHTING", (0, 0.31, BOARD_D + 0.002), 0.0145, BLACK_BRASS)]
# The pilot lamp's brass holder on the board, right of the main switch as you face it (its glass is its own part, at
# (LAMP[0], LAMP[1], LAMP_Z)).
LAMP, LAMP_Z = (-0.19, -0.12), BOARD_D + 0.016
panel += [disc("lamp_rose", LAMP, 0.018, BOARD_D, BOARD_D + 0.006, BRASS, 24),
          disc("lamp_cup", LAMP, 0.012, BOARD_D + 0.006, LAMP_Z, BRASS, 20)]
part("FusePanel", panel)
part("PilotLamp", [stand_out(lathe("pilot_glass", [(0.0105, 0.0), (0.0112, 0.006), (0.009, 0.014), (0.004, 0.019), (0.0, 0.02)], PILOT, 24))])

# The fuse carrier: a glazed block, two brass blades behind, the knob out in front (the plug's neck and handle).
NECK_Z0, NECK_Z1 = 0.03, 0.046
KNOB_MID = NECK_Z1 + 0.029


def fuse(name, body_mat, blade_mat):
    return part(name, [
        box(name + "_body", (-0.027, -0.06, 0.0), (0.027, 0.06, 0.03), body_mat, 0.004),
        box(name + "_blade_t", (-0.008, 0.042, -0.022), (0.008, 0.05, 0.001), blade_mat, 0.0008),
        box(name + "_blade_b", (-0.008, -0.05, -0.022), (0.008, -0.042, 0.001), blade_mat, 0.0008),
        rod(name + "_neck", (0, 0, NECK_Z0 - 0.001), (0, 0, NECK_Z1), 0.0072, body_mat, 20),
        stand_out(lathe(name + "_knob", [(0.0, 0.0), (0.0094, 0.0), (0.0102, 0.004), (0.0102, 0.054), (0.0094, 0.058), (0.006, 0.0605), (0.0, 0.061)], body_mat, 24), NECK_Z1 - 0.0015),
    ])


fuse("Fuse", PORCELAIN, COPPER)
fuse("FuseBurnt", SCORCHED, BLACK_BRASS)

part("FuseLever", [
    box("blade_l", (-0.034, 0.0, -0.004), (-0.026, LEVER_LONG - 0.01, 0.004), COPPER, 0.001),
    box("blade_r", (0.026, 0.0, -0.004), (0.034, LEVER_LONG - 0.01, 0.004), COPPER, 0.001),
    box("bridge", (-0.04, LEVER_LONG - 0.022, -0.006), (0.04, LEVER_LONG - 0.008, 0.006), EBONITE, 0.002),
    rod("boss", (-0.04, 0, 0), (0.04, 0, 0), 0.008, COPPER, 14),
    rod("stem", (0, LEVER_LONG - 0.012, 0), (0, LEVER_LONG, 0), 0.007, EBONITE, 12),
    rod("bar", (-0.07, LEVER_LONG, 0), (0.07, LEVER_LONG, 0), HANDLE_R, EBONITE, 20),
])

# ---------------------------------------------------------------- the safe (E4)
SAFE_W, SAFE_H, SAFE_D, WALL = 0.46, 0.52, 0.4, 0.035
PLINTH = 0.04
OPEN_W, OPEN_Y0, OPEN_Y1 = SAFE_W - 2 * WALL - 0.03, PLINTH + WALL + 0.015, SAFE_H - WALL - 0.015
MID_Y = (OPEN_Y0 + OPEN_Y1) / 2
safe = [
    box("plinth", (-SAFE_W / 2 + 0.01, 0, 0.01), (SAFE_W / 2 - 0.01, PLINTH, SAFE_D - 0.01), SAFE_GREEN, 0.004),
    box("top", (-SAFE_W / 2, SAFE_H - WALL, 0), (SAFE_W / 2, SAFE_H, SAFE_D), SAFE_GREEN, 0.008),
    box("bottom", (-SAFE_W / 2, PLINTH, 0), (SAFE_W / 2, PLINTH + WALL, SAFE_D), SAFE_GREEN, 0.006),
    box("left", (-SAFE_W / 2, PLINTH, 0), (-SAFE_W / 2 + WALL, SAFE_H, SAFE_D), SAFE_GREEN, 0.006),
    box("right", (SAFE_W / 2 - WALL, PLINTH, 0), (SAFE_W / 2, SAFE_H, SAFE_D), SAFE_GREEN, 0.006),
    box("back", (-SAFE_W / 2, PLINTH, 0), (SAFE_W / 2, SAFE_H, WALL), SAFE_GREEN, 0.006),
    # The door's frame: a steel rebate round the opening.
    box("frame_l", (-SAFE_W / 2 + WALL, OPEN_Y0 - 0.015, SAFE_D - 0.02), (-OPEN_W / 2, OPEN_Y1 + 0.015, SAFE_D), SAFE_IN, 0.002),
    box("frame_r", (OPEN_W / 2, OPEN_Y0 - 0.015, SAFE_D - 0.02), (SAFE_W / 2 - WALL, OPEN_Y1 + 0.015, SAFE_D), SAFE_IN, 0.002),
    box("frame_t", (-SAFE_W / 2 + WALL, OPEN_Y1, SAFE_D - 0.02), (SAFE_W / 2 - WALL, SAFE_H - WALL, SAFE_D), SAFE_IN, 0.002),
    box("frame_b", (-SAFE_W / 2 + WALL, PLINTH + WALL, SAFE_D - 0.02), (SAFE_W / 2 - WALL, OPEN_Y0, SAFE_D), SAFE_IN, 0.002),
    # Inside: bare steel, a felt-lined shelf.
    box("in_floor", (-OPEN_W / 2, OPEN_Y0 - 0.004, WALL), (OPEN_W / 2, OPEN_Y0, SAFE_D - 0.02), FELT),
    box("shelf", (-OPEN_W / 2, MID_Y - 0.004, WALL), (OPEN_W / 2, MID_Y + 0.004, SAFE_D - 0.06), SAFE_IN, 0.001),
    box("shelf_felt", (-OPEN_W / 2 + 0.005, MID_Y + 0.004, WALL + 0.005), (OPEN_W / 2 - 0.005, MID_Y + 0.006, SAFE_D - 0.065), FELT),
    box("in_l", (-OPEN_W / 2 - 0.001, OPEN_Y0, WALL), (-OPEN_W / 2, OPEN_Y1, SAFE_D - 0.02), SAFE_IN),
    box("in_r", (OPEN_W / 2, OPEN_Y0, WALL), (OPEN_W / 2 + 0.001, OPEN_Y1, SAFE_D - 0.02), SAFE_IN),
    box("in_t", (-OPEN_W / 2, OPEN_Y1, WALL), (OPEN_W / 2, OPEN_Y1 + 0.001, SAFE_D - 0.02), SAFE_IN),
    box("in_back", (-OPEN_W / 2, OPEN_Y0, WALL - 0.001), (OPEN_W / 2, OPEN_Y1, WALL), SAFE_IN),
]
# The bolts' keeps on the right of the opening as you face it (-x).
for k in range(3):
    y = OPEN_Y0 + (OPEN_Y1 - OPEN_Y0) * (0.2 + 0.3 * k)
    safe.append(box(f"keep{k}", (-OPEN_W / 2 - 0.001, y - 0.018, SAFE_D - 0.07), (-OPEN_W / 2 + 0.004, y + 0.018, SAFE_D - 0.02), SAFE_IN))
# A gilt line round the front, as the makers painted them, and their name over the door.
for y in (SAFE_H - 0.012, PLINTH + 0.012):
    safe.append(box("gilt_h%.2f" % y, (-SAFE_W / 2 + 0.012, y - 0.0012, SAFE_D), (SAFE_W / 2 - 0.012, y + 0.0012, SAFE_D + 0.0004), GILT))
for x in (-SAFE_W / 2 + 0.012, SAFE_W / 2 - 0.012):
    safe.append(box("gilt_v%.2f" % x, (x - 0.0012, PLINTH + 0.012, SAFE_D), (x + 0.0012, SAFE_H - 0.012, SAFE_D + 0.0004), GILT))
safe.append(text_mesh("maker", "MILNER & SON", (0, SAFE_H - WALL / 2 - 0.001, SAFE_D), 0.0105, GILT, 0.0004))
# Hinges on the left of the opening as you face it (+x).
for k in (0, 1):
    y = OPEN_Y0 + 0.05 + k * (OPEN_Y1 - OPEN_Y0 - 0.1)
    safe.append(rod(f"hinge{k}", (OPEN_W / 2 + 0.004, y - 0.03, SAFE_D + 0.006), (OPEN_W / 2 + 0.004, y + 0.03, SAFE_D + 0.006), 0.009, SAFE_IN, 14))
part("Safe", safe)

DOOR_W, DOOR_H, DOOR_T = OPEN_W + 0.006, OPEN_Y1 - OPEN_Y0 + 0.006, 0.05
DIAL_ON_DOOR = (-DOOR_W / 2, DOOR_H * 0.64)
HANDLE_ON_DOOR = (-DOOR_W / 2, DOOR_H * 0.27)
door = [
    box("door", (-DOOR_W, 0, -DOOR_T), (-0.004, DOOR_H, 0.0), SAFE_GREEN, 0.004),
    box("door_back", (-DOOR_W + 0.02, 0.03, -DOOR_T - 0.012), (-0.03, DOOR_H - 0.03, -DOOR_T), SAFE_IN, 0.002),
    box("gilt_t", (-DOOR_W + 0.03, DOOR_H - 0.03, 0.0), (-0.03, DOOR_H - 0.028, 0.0004), GILT),
    box("gilt_b", (-DOOR_W + 0.03, 0.028, 0.0), (-0.03, 0.03, 0.0004), GILT),
    box("gilt_l", (-0.03, 0.03, 0.0), (-0.028, DOOR_H - 0.03, 0.0004), GILT),
    box("gilt_r", (-DOOR_W + 0.028, 0.03, 0.0), (-DOOR_W + 0.03, DOOR_H - 0.03, 0.0004), GILT),
    # The dial's brass ring with its index mark at the top, and the handle's rose.
    disc("dial_ring", DIAL_ON_DOOR, 0.062, 0.0, 0.005, BRASS, 48),
    box("index", (DIAL_ON_DOOR[0] - 0.003, DIAL_ON_DOOR[1] + 0.0535, 0.005), (DIAL_ON_DOOR[0] + 0.003, DIAL_ON_DOOR[1] + 0.06, 0.0065), BLACK_BRASS),
    disc("handle_rose", HANDLE_ON_DOOR, 0.03, 0.0, 0.006, BRASS, 32),
]
for k in (0, 1):
    y = 0.05 + k * (DOOR_H - 0.1)
    door += [rod(f"knuckle{k}", (0.004, y - 0.03, 0.006), (0.004, y + 0.03, 0.006), 0.0095, SAFE_IN, 14),
             box(f"leaf{k}", (-0.05, y - 0.012, 0.0), (0.004, y + 0.012, 0.003), SAFE_IN, 0.001)]
part("SafeDoor", door)
bolts = []
for k in range(3):
    y = DOOR_H * (0.2 + 0.3 * k) - 0.003
    bolts.append(rod(f"bolt{k}", (-DOOR_W + 0.06, y, -DOOR_T + 0.022), (-DOOR_W - 0.03, y, -DOOR_T + 0.022), 0.011, BRASS, 16))
part("SafeBolts", bolts)

DIAL_R = 0.05
dial = [disc("dial_back", (0, 0), DIAL_R, -0.012, -0.004, BLACK_BRASS, 64),
        stand_out(lathe("dial_face", [(0.0, 0.0), (DIAL_R - 0.003, 0.0), (DIAL_R, -0.002), (DIAL_R, -0.004)], DIAL_FACE, 64))]
for n in range(40):
    a = math.radians(90 + n * 9)  # counterclockwise from your right, as you face the dial; 0 at the top
    long = n % 5 == 0
    w = 0.0011 if long else 0.0007
    tick = box(f"tick{n}", (-w, DIAL_R - (0.012 if long else 0.008), 0.0), (w, DIAL_R - 0.004, 0.0005), ENGRAVE)
    dial.append(spin(tick, a - math.pi / 2))
    if long:
        rr = DIAL_R - 0.02
        dial.append(text_mesh(f"n{n}", str(n), (-math.cos(a) * rr, math.sin(a) * rr, 0.0), 0.0085, ENGRAVE, 0.0005, turn=a - math.pi / 2))
part("SafeDial", dial)
# The wing: the winding key's bow (46 by 21 by 3.4 mm) standing out of the dial, its flat faces up and down, and its
# collar back into the dial.
WING_Z = 0.0205
part("SafeWing", [box("bow", (-0.023, -0.0017, -0.0105), (0.023, 0.0017, 0.0105), BRASS, 0.0011),
                  rod("collar", (0, 0, -0.0105), (0, 0, -0.0205), 0.0055, BRASS, 16)])

HANDLE_MID, HANDLE_OUT = 0.085, 0.032
part("SafeHandle", [
    rod("spindle", (0, 0, 0.0), (0, 0, HANDLE_OUT + 0.008), 0.011, BRASS, 18),
    rod("arm", (0, 0, HANDLE_OUT), (-0.03, 0, HANDLE_OUT), 0.009, BRASS, 14),
    rod("bar", (-0.015, 0, HANDLE_OUT), (-0.155, 0, HANDLE_OUT), HANDLE_R, BRASS, 20),
    remap(lathe("knob_end", [(0.0, 0.0), (0.0165, 0.0), (0.0165, 0.006), (0.012, 0.012), (0.0, 0.014)], BRASS, 20), lambda v: Vector((-0.155 - v.y, v.x, v.z + HANDLE_OUT))),
])

if out:
    for o in bpy.data.objects:
        o.select_set(o in parts)
    bpy.ops.export_scene.gltf(filepath=out[0], export_format="GLB", use_selection=True, export_yup=True, export_apply=True)
    print("BATCH2: wrote", out[0], ":", ", ".join(o.name for o in parts))
for o in parts:
    lo = Vector([min(v.co[i] for v in o.data.vertices) for i in range(3)])
    hi = Vector([max(v.co[i] for v in o.data.vertices) for i in range(3)])
    print("BATCH2 %s: %d points, game x %.3f..%.3f y %.3f..%.3f z %.3f..%.3f" % (o.name, len(o.data.vertices), -hi.x, -lo.x, lo.z, hi.z, -hi.y, -lo.y))
if len(out) > 1:
    # A sheet: the parts in a grid on a grey world, seen from in front (the game's +z), a little above.
    sc = bpy.context.scene
    cols = 4
    for k, o in enumerate(parts):
        o.location = g(-((k % cols) * 0.55 - 0.82), -(k // cols) * 0.75, 0)
    sc.world = bpy.data.worlds.new("w")
    sc.world.color = (0.35, 0.35, 0.37)
    for i, p in enumerate(((1.2, -2.5, 1.5), (-2.0, -2.0, 0.2))):
        L = bpy.data.lights.new("l%d" % i, "AREA")
        L.energy = 500 if i == 0 else 200
        L.size = 2
        lo_ = bpy.data.objects.new("l%d" % i, L)
        sc.collection.objects.link(lo_)
        lo_.location = p
        lo_.rotation_euler = (Vector((0, 0, -0.6)) - Vector(p)).to_track_quat("-Z", "Y").to_euler()
    cam = bpy.data.cameras.new("c")
    co = bpy.data.objects.new("c", cam)
    sc.collection.objects.link(co)
    sc.camera = co
    cam.lens = 35
    sc.render.resolution_x, sc.render.resolution_y = 1800, 1300
    co.location = (0.0, -3.2, -0.2)
    co.rotation_euler = (Vector((0, 0, -0.6)) - Vector(co.location)).to_track_quat("-Z", "Y").to_euler()
    sc.render.filepath = out[1]
    bpy.ops.render.render(write_still=True)
