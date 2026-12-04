"""A player winding the grandfather clock (T1), posed on the real character in Blender before the game copies it.

Run: HAUNTED_ROOT=<checkout with assets-src> blender -b --factory-startup -P tools/art/blender/pose_clock.py -- <character id> <pictures folder> [json]
The json may set D (the feet's middle to the dial, m), SX (the dial's middle to the player's right of theirs, m),
roll (the key's turn, degrees), pitch (the grip tipped up, less is up), nod (the head, up is less) and tw (where the
torch hand is). The player stands upright facing the dial; the left hand pinches the key's handle in the dial's right winding hole (the hood's door
open to the left), the torch hand lights the dial. Prints how far the arm reaches, the elbow's bend and how high
the elbow is, and renders the pose from six sides. Settled on 2026-12-04: {"D":0.27,"SX":0.26,"pole":[0.4,0.1,-0.9]}:
every character reaches the handle with the arm 0.76 to 0.82 of its length out and the elbow bent 88 to 102
degrees, the elbow 7 to 13 cm over the shoulder (the dial is above their eyes); the door clears the head.
The key's grip, settled the same day (pitch -70, roll 0 to 90, the game's WindingClock.FriendTipDeg and FriendTwistDeg):
the forearm stands up to the key and turns it a quarter at a time; every character's elbow is bent 96 to 112 degrees and
the wrist (as printed: forearm to the middle knuckle) 26 to 42, against 64 to 68 for the hand before it. Rolled past 0
the other way, or tipped less, the forearm crosses in front of the face.
"""
import bpy, sys, math, json, os
from mathutils import Vector, Matrix, Quaternion

args = sys.argv[sys.argv.index("--") + 1:]
WHO, OUT = args[0], args[1]
P = json.loads(args[2]) if len(args) > 2 else {}
A = os.path.join(os.environ.get("HAUNTED_ROOT", os.path.abspath(os.path.join(os.path.dirname(__file__), "../../.."))), "assets-src/build/")
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=A + "char-anims.glb")
anims = {a.name: a for a in bpy.data.actions}
for o in list(bpy.context.scene.objects):
    bpy.data.objects.remove(o)
bpy.ops.import_scene.gltf(filepath=A + "char-" + WHO + ".glb")
arm = [o for o in bpy.context.scene.objects if o.type == "ARMATURE"][0]
idle = [a for n, a in anims.items() if n.lower().startswith("idle")][0]
arm.animation_data_create()
arm.animation_data.action = idle
if hasattr(idle, "slots") and len(idle.slots):
    arm.animation_data.action_slot = idle.slots[0]
bpy.context.scene.frame_set(1)
pb = arm.pose.bones


def B(n):
    return pb["mixamorig:" + n]


bpy.context.view_layer.update()
_kept = {b.name: b.matrix_basis.copy() for b in pb}
arm.animation_data.action = None
for b in pb:
    b.matrix_basis = _kept[b.name]
bpy.context.view_layer.update()
inv = arm.matrix_world.inverted()

# The clock, in the player's axes (they face -y, their left is +x). The dial's middle is SX to their left of
# them, D ahead of their feet's middle, 1.732 m up (the model's own). The right winding hole is 0.0587 m (as in the hotel's clock, main-hall.gltf) to the
# viewer's right of the dial's middle, the key's handle 0.0665 m out from the dial.
D = P.get("D", 0.3)
SX = P.get("SX", 0.12)
DIAL = Vector((SX, -D, 1.732))
HOLE = DIAL + Vector((-0.0587, 0, 0))
HANDLE = HOLE + Vector((0, 0.0665, 0))
ROLL = P.get("roll", 0)
NOD = P.get("nod", -12)
PITCH = P.get("pitch", -70)
TW = Vector(P.get("tw", (-0.2, -0.12, 1.25)))
X, Z = Vector((1, 0, 0)), Vector((0, 0, 1))


def H(n):
    bpy.context.view_layer.update()
    return arm.matrix_world @ B(n).head


def turn(bone, axis, deg):
    bpy.context.view_layer.update()
    h = arm.matrix_world @ bone.head
    R = Matrix.Translation(h) @ Matrix.Rotation(math.radians(deg), 4, axis) @ Matrix.Translation(-h)
    bone.matrix = inv @ R @ arm.matrix_world @ bone.matrix
    bpy.context.view_layer.update()


def turnq(bone, q):
    bpy.context.view_layer.update()
    h = arm.matrix_world @ bone.head
    R = Matrix.Translation(h) @ q.to_matrix().to_4x4() @ Matrix.Translation(-h)
    bone.matrix = inv @ R @ arm.matrix_world @ bone.matrix
    bpy.context.view_layer.update()


def reach(side, target, pole_dir):
    """Two bones: the wrist to the target, the elbow toward pole_dir."""
    up, fo, ha = side + "Arm", side + "ForeArm", side + "Hand"
    S_, E_, W_ = H(up), H(fo), H(ha)
    a_, b_ = (E_ - S_).length, (W_ - E_).length
    d = target - S_
    L = min(d.length, (a_ + b_) * 0.999)
    dn = d.normalized()
    x = (a_ * a_ - b_ * b_ + L * L) / (2 * L)
    h = math.sqrt(max(0, a_ * a_ - x * x))
    pd = (pole_dir - dn * pole_dir.dot(dn)).normalized()
    E2 = S_ + dn * x + pd * h
    turnq(B(up), (E_ - S_).rotation_difference(E2 - S_))
    E_, W_ = H(fo), H(ha)
    turnq(B(fo), (W_ - E_).rotation_difference(S_ + dn * L - E_))


def orient(side, fingers, palm_way):
    """The hand: wrist to the middle knuckle along `fingers`, the palm facing palm_way."""
    ha = B(side + "Hand")
    turnq(ha, (H(side + "HandMiddle1") - H(side + "Hand")).rotation_difference(fingers))
    f = (H(side + "HandMiddle1") - H(side + "Hand")).normalized()
    across = H(side + "HandIndex1") - H(side + "HandPinky1")
    palm = f.cross(across).normalized() * (1 if side == "Left" else -1)
    want = (palm_way - f * palm_way.dot(f)).normalized()
    ax = palm.cross(want)
    if ax.length > 1e-6:
        turnq(ha, Quaternion(ax.normalized(), palm.angle(want)))


def pose():
    for b in pb:
        b.matrix_basis = _kept[b.name]
    bpy.context.view_layer.update()
    # Head up a little to the dial, the chest turned a little toward the working hand.
    for n, f in (("Spine1", 0.5), ("Spine2", 0.5)):
        turn(B(n), Z, -6 * f)
    for n, f in (("Neck", 0.45), ("Head", 0.55)):
        turn(B(n), X, NOD * f)
    # A loose pinch: the thumb and first finger meet, the others curled under.
    for f, bend in (("Index", (35, 40, 20)), ("Middle", (55, 60, 35)), ("Ring", (65, 60, 35)), ("Pinky", (70, 55, 35))):
        for i, d in enumerate(bend):
            bb = B("LeftHand%s%d" % (f, i + 1))
            bb.rotation_mode = "XYZ"
            bb.rotation_euler = (math.radians(d), 0, 0)
    bpy.context.view_layer.update()
    # The key's grip (build_thing_grips.py windingKey, as a hand is shaken: the thumb on top of the handle's lobe, the
    # palm facing the player's right), rolled about the key's axis by the roll and then tipped up by PITCH as a whole:
    # the key is above the eyes and close, so the forearm comes up from below, not along the key.
    r = math.radians(ROLL)
    p_ = math.radians(PITCH)
    tip = Matrix.Rotation(p_, 3, X)
    fd = tip @ Vector((0.1, -0.97, 0.15)).normalized()
    palm = tip @ Vector((-math.cos(r), 0, math.sin(r)))
    wt = HANDLE + tip @ Vector((0.03 * math.cos(r), 0.08, -0.03 * math.sin(r)))
    for _ in range(10):
        reach("Left", wt, Vector(P.get("pole", (0.6, 0.2, -0.75))))
        orient("Left", fd, palm)
        pinch = (H("LeftHandThumb4") + H("LeftHandIndex4")) / 2
        wt = wt + (HANDLE - pinch)
    for _ in range(3):
        reach("Right", TW, Vector((-0.8, 0.3, -0.5)))
        way = (DIAL - TW).normalized()
        orient("Right", way, Vector((0.3, 0, -1)))
    for f in ("Index", "Middle", "Ring", "Pinky"):
        for i in range(1, 4):
            bb = B("RightHand%s%d" % (f, i))
            bb.rotation_mode = "XYZ"
            bb.rotation_euler = (math.radians(70 if i == 1 else 60), 0, 0)
    bpy.context.view_layer.update()
    return ((H("LeftHandThumb4") + H("LeftHandIndex4")) / 2 - HANDLE).length


miss = pose()
S_, E_, W_ = H("LeftArm"), H("LeftForeArm"), H("LeftHand")
bend = 180 - math.degrees((S_ - E_).angle(W_ - E_))
length = (E_ - S_).length + (W_ - E_).length
print("REACH", WHO, "pinch off the handle mm", round(miss * 1000), "shoulder to handle over the arm", round((HANDLE - S_).length / length, 3),
      "elbow bend", round(bend), "wrist bend", round(math.degrees((W_ - E_).angle(H("LeftHandMiddle1") - W_))), "elbow below the shoulder mm", round((S_.z - E_.z) * 1000), "wrist", tuple(round(v, 3) for v in W_),
      "eye", round(H("Head").z + 0.1, 3))

# The clock: the hood with its dial, the door open to the left, the trunk and base; the key in the hole.
def box(name, x0, x1, y0, y1, z0, z1, col, rot=None, pivot=None):
    bpy.ops.mesh.primitive_cube_add(location=((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2))
    o = bpy.context.object
    o.name = name
    o.scale = ((x1 - x0) / 2, (y1 - y0) / 2, (z1 - z0) / 2)
    m = bpy.data.materials.new(name)
    m.diffuse_color = col
    o.data.materials.append(m)
    if rot is not None:
        bpy.context.view_layer.update()
        o.matrix_world = Matrix.Translation(pivot) @ Matrix.Rotation(math.radians(rot), 4, Z) @ Matrix.Translation(-pivot) @ o.matrix_world
    return o


WOOD = (0.3, 0.14, 0.07, 1)
c = DIAL
# Behind the dial (-y, away from the player) the case; before it (+y) the door, swung toward the player.
box("base", c.x - 0.31, c.x + 0.31, c.y - 0.32, c.y + 0.11, 0, 0.55, WOOD)
box("trunk", c.x - 0.25, c.x + 0.25, c.y - 0.3, c.y + 0.02, 0.55, 1.44, WOOD)
box("hood", c.x - 0.28, c.x + 0.28, c.y - 0.31, c.y - 0.02, 1.44, 2.19, WOOD)
box("dial", c.x - 0.2, c.x + 0.2, c.y - 0.02, c.y + 0.002, 1.52, 1.95, (0.85, 0.82, 0.72, 1))
hinge = Vector((c.x + 0.197, c.y + 0.027, 0))
box("door", c.x - 0.197, c.x + 0.197, c.y + 0.02, c.y + 0.033, 1.55, 2.06, (0.55, 0.3, 0.15, 1), rot=-P.get("door", 100), pivot=hinge)
k = box("key", HOLE.x - 0.0032, HOLE.x + 0.0032, HOLE.y, HANDLE.y, HOLE.z - 0.0032, HOLE.z + 0.0032, (0.6, 0.45, 0.15, 1))
box("keyhandle", HOLE.x - 0.023, HOLE.x + 0.023, HANDLE.y - 0.0105, HANDLE.y + 0.0105, HOLE.z - 0.0017, HOLE.z + 0.0017, (0.6, 0.45, 0.15, 1))
box("floor", -2, 2, -2, 2, -0.01, 0, (0.5, 0.5, 0.5, 1))
bpy.context.view_layer.update()

sc = bpy.context.scene
sc.render.engine = "BLENDER_WORKBENCH"
sc.display.shading.light = "STUDIO"
sc.display.shading.color_type = "MATERIAL"
sc.display.shading.show_shadows = True
sc.render.resolution_x, sc.render.resolution_y = 700, 800
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
sc.collection.objects.link(cam)
sc.camera = cam
cam.data.lens = 35
look_at = Vector((0.05, -0.2, 1.25))
LOOKS = {"f-close": HANDLE + Vector((0, 0.05, -0.02)), "g-side": HANDLE + Vector((0.1, 0.1, -0.15))}
os.makedirs(OUT, exist_ok=True)
for name, at in (("a-left", (1.9, -0.3, 1.4)), ("b-right", (-1.9, -0.2, 1.4)), ("c-back", (0.3, 2.0, 1.7)), ("d-front", (-0.9, -1.3, 1.9)), ("e-backright", (-1.2, 1.6, 1.7)), ("f-close", (-0.45, 0.25, 1.75)), ("g-side", (-0.75, -0.12, 1.7))):
    cam.location = at
    cam.rotation_euler = (LOOKS.get(name, look_at) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
    sc.render.filepath = os.path.join(OUT, WHO + "-" + name + ".png")
    bpy.ops.render.render(write_still=True)
