"""A player at the upright piano, posed by hand on the real character in Blender before the game copies it.

Run: blender -b --factory-startup -P tools/art/blender/pose_piano.py -- <character id> <pictures folder> [json]
The json may set D (feet to the keys' front, m), lean (the back, degrees), nod, kx (the key, to the left of the
middle), sho, ib (the first finger's bends), pitch (the hand), tw (the torch hand) and hinge (else searched:
the least bend at the hips that puts the first finger's pad on the key). Prints the bend at the hips and where
the wrist and elbow end up, and renders the pose from six sides. Settled on 2026-12-04:
{"D":0.42,"lean":6,"nod":24,"ib":[10,18,10],"tw":[-0.2,-0.2,1.15]}: the hips bend 14 to 26 degrees,
the back only 6; BodyPose.Hinge does the same in the game.
"""
import bpy, sys, math, json, os
from mathutils import Vector, Euler, Matrix
args = sys.argv[sys.argv.index("--")+1:]
WHO, OUT = args[0], args[1]
P = json.loads(args[2]) if len(args) > 2 else {}
A = os.path.join(os.environ.get("HAUNTED_ROOT", os.path.abspath(os.path.join(os.path.dirname(__file__), "../../.."))), "assets-src/build/")
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=A + "char-anims.glb")
anims = {a.name: a for a in bpy.data.actions}
for o in list(bpy.context.scene.objects): bpy.data.objects.remove(o)
bpy.ops.import_scene.gltf(filepath=A + "char-" + WHO + ".glb")
arm = [o for o in bpy.context.scene.objects if o.type == "ARMATURE"][0]
print("ACTIONS", list(anims)[:20])
idle = [a for n, a in anims.items() if n.lower().startswith("idle")][0]
arm.animation_data_create(); arm.animation_data.action = idle
if hasattr(idle, "slots") and len(idle.slots): arm.animation_data.action_slot = idle.slots[0]
s = bpy.context.scene; s.frame_set(int(P.get("frame", 1)))
pb = arm.pose.bones
def B(n): return pb["mixamorig:" + n]
bpy.context.view_layer.update()
_kept = {b.name: b.matrix_basis.copy() for b in pb}
arm.animation_data.action = None
for b in pb: b.matrix_basis = _kept[b.name]
bpy.context.view_layer.update()
def wpos(b, tail=False): return arm.matrix_world @ (b.tail if tail else b.head)
bpy.context.view_layer.update()
print("FACING head", wpos(B("Head")), "hips", wpos(B("Hips")), "toe", wpos(B("LeftToeBase")))

D = P.get("D", 0.36)            # from the feet's middle to the keys' front edge
LEAN = P.get("lean", 18)        # the back, forward from the hips (degrees, over three bones)
NOD = P.get("nod", 28)          # neck and head, down
KX = P.get("kx", 0.12)          # the key, to the player's left of their middle
SHO = P.get("sho", 6)           # the working shoulder forward (turn of the chest, degrees)
TOP, DEPTH, KEYD = 0.805, 0.15, 0.035
key = Vector((KX, -(D + KEYD), TOP))
X = Vector((1, 0, 0)); Z = Vector((0, 0, 1))
inv = arm.matrix_world.inverted()
def turn(bone, axis, deg):
    """Turns a bone and all under it about a world axis through its head."""
    bpy.context.view_layer.update()
    h = arm.matrix_world @ bone.head
    R = Matrix.Translation(h) @ Matrix.Rotation(math.radians(deg), 4, axis) @ Matrix.Translation(-h)
    bone.matrix = inv @ R @ arm.matrix_world @ bone.matrix
    bpy.context.view_layer.update()
def H(n): bpy.context.view_layer.update(); return arm.matrix_world @ B(n).head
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
    d = target - S_; L = min(d.length, (a_ + b_) * 0.999); dn = d.normalized()
    x = (a_*a_ - b_*b_ + L*L) / (2*L); h = math.sqrt(max(0, a_*a_ - x*x))
    pd = (pole_dir - dn * pole_dir.dot(dn)).normalized()
    E2 = S_ + dn * x + pd * h
    turnq(B(up), (E_ - S_).rotation_difference(E2 - S_))
    E_, W_ = H(fo), H(ha)
    turnq(B(fo), (W_ - E_).rotation_difference(S_ + dn * L - E_))
def orient(side, fingers, palm_out):
    """The hand: fingers (wrist to the middle knuckle) along `fingers`, the back of the hand toward palm_out."""
    ha = B(side + "Hand")
    f = (H(side + "HandMiddle1") - H(side + "Hand"))
    turnq(ha, f.rotation_difference(fingers))
    f = (H(side + "HandMiddle1") - H(side + "Hand")).normalized()
    across = (H(side + "HandIndex1") - H(side + "HandPinky1"))
    back = f.cross(across).normalized() * (P.get("flip", -1) if side == "Left" else -P.get("flip", -1))
    want = (palm_out - f * palm_out.dot(f)).normalized()
    ang = back.angle(want); ax = back.cross(want)
    if ax.length > 1e-6: turnq(ha, Quaternion(ax.normalized(), ang) if ax.dot(f) >= 0 or True else None)
from mathutils import Quaternion

from mathutils import Quaternion
FD = Vector(P.get("fd", (0.0, -0.92, -0.38))).normalized()   # fingers' way, wrist to knuckles: ahead, a little down
PAD = key + Vector((0, 0, 0.007))                             # the first finger's pad, on the key's top
TW = Vector(P.get("tw", (-0.18, -0.34, 1.08)))
def pose(hinge):
    for b in pb: b.matrix_basis = _kept[b.name]
    bpy.context.view_layer.update()
    mid = (arm.matrix_world @ B("LeftUpLeg").head + arm.matrix_world @ B("RightUpLeg").head) / 2
    Rh = Matrix.Translation(mid) @ Matrix.Rotation(math.radians(hinge), 4, X) @ Matrix.Translation(-mid)
    legs = {n: arm.matrix_world @ B(n).matrix for n in ("LeftUpLeg", "RightUpLeg")}
    B("Hips").matrix = inv @ Rh @ arm.matrix_world @ B("Hips").matrix
    bpy.context.view_layer.update()
    for n, m in legs.items(): B(n).matrix = inv @ m
    bpy.context.view_layer.update()
    for n, f in (("Spine", .4), ("Spine1", .35), ("Spine2", .25)): turn(B(n), X, LEAN * f)
    for n, f in (("Spine1", .5), ("Spine2", .5)): turn(B(n), Z, -SHO * f)
    for n, f in (("Neck", .45), ("Head", .55)): turn(B(n), X, NOD * f)
    for f, bend in (("Index", P.get("ib", (18, 28, 14))), ("Middle", (45, 60, 35)), ("Ring", (55, 60, 35)), ("Pinky", (60, 55, 35))):
        for i, d in enumerate(bend):
            bb = B("LeftHand%s%d" % (f, i + 1)); bb.rotation_mode = "XYZ"; bb.rotation_euler = (math.radians(d), 0, 0)
    bpy.context.view_layer.update()
    global best
    k = P.get("pitch", -15); best = (0, k)
    fd = Vector((0, -math.cos(math.radians(k)), math.sin(math.radians(k))))
    wt = PAD + Vector((0, 0.16, 0.05))
    for _ in range(8):
        reach("Left", wt, Vector(P.get("pole", (0.7, 0.3, -0.6))))
        orient("Left", fd, Vector((0, 0.2, 1)))
        wt = wt + (PAD - H("LeftHandIndex4"))
    for _ in range(3):
        reach("Right", TW, Vector((-0.8, 0.3, -0.5)))
        way = (key + Vector((-0.1, 0, 0)) - TW).normalized()
        orient("Right", way.cross(Vector((0, 0, 1))).normalized() * -1 + Vector((0, 0, -0.3)), -way)
    for f in ("Index", "Middle", "Ring", "Pinky"):
        for i in range(1, 4):
            bb = B("RightHand%s%d" % (f, i)); bb.rotation_mode = "XYZ"; bb.rotation_euler = (math.radians(70 if i == 1 else 60), 0, 0)
    bpy.context.view_layer.update()
    return max((wt - H("LeftHand")).length, (PAD - H("LeftHandIndex4")).length)
# As little bend at the hips as the arm needs: the first that puts the finger on the key.
HINGE = P.get("hinge")
if HINGE is None:
    for HINGE in range(0, 46, 2):
        if pose(HINGE) < 0.008: break
miss = pose(HINGE)
print("HINGE", HINGE, "wrist pitch", best[1], "finger off the key mm", round(miss * 1000), "wrist over the key mm", round((H("LeftHand").z - TOP) * 1000), "wrist behind it mm", round((H("LeftHand").y - PAD.y) * 1000), "elbow", tuple(round(v, 3) for v in H("LeftForeArm")))
# The game bends as far as this: shoulder to key over the arm's length (BodyPose.PlayReach).
print("KEY/ARM", round((PAD - H("LeftArm")).length / ((H("LeftForeArm") - H("LeftArm")).length + (H("LeftHand") - H("LeftForeArm")).length), 3))

# The torch in the right hand, along the way it points.
w = arm.matrix_world @ B("RightHand").head; m = arm.matrix_world @ B("RightHandMiddle1").head
way = (key + Vector((-0.1, 0, 0)) - TW).normalized()
bpy.ops.mesh.primitive_cylinder_add(radius=0.02, depth=0.24, location=(w + m) / 2 + (m - w).normalized() * 0.02)
tc = bpy.context.object; tc.rotation_euler = way.to_track_quat("Z", "Y").to_euler()
tm = bpy.data.materials.new("torch"); tm.diffuse_color = (0.75, 0.7, 0.5, 1); tc.data.materials.append(tm)
bpy.context.view_layer.update()
hand = B("LeftHand")
# The piano: keys, keybed, the case under and behind, the music desk.
def box(name, x0, x1, y0, y1, z0, z1, col):
    bpy.ops.mesh.primitive_cube_add(location=((x0+x1)/2, (y0+y1)/2, (z0+z1)/2))
    o = bpy.context.object; o.name = name; o.scale = ((x1-x0)/2, (y1-y0)/2, (z1-z0)/2)
    m = bpy.data.materials.new(name); m.diffuse_color = col; o.data.materials.append(m)
PX = KX - 0.2
box("keys", PX-0.65, PX+0.65, -(D+DEPTH), -D, TOP-0.03, TOP, (0.9, 0.88, 0.8, 1))
box("case", PX-0.75, PX+0.75, -(D+0.6), -(D+0.25), 0, 0.77, (0.25, 0.12, 0.07, 1))
box("bed", PX-0.75, PX+0.75, -(D+0.25), -D+0.01, TOP-0.07, TOP-0.03, (0.25, 0.12, 0.07, 1))
box("top", PX-0.75, PX+0.75, -(D+0.6), -(D+0.285), 0.77, 1.29, (0.25, 0.12, 0.07, 1))
box("floor", -2, 2, -2, 2, -0.01, 0, (0.5, 0.5, 0.5, 1))
bpy.context.view_layer.update()
def r(v): return "(%.3f %.3f %.3f)" % tuple(v)
tip = arm.matrix_world @ B("LeftHandIndex4").head if "mixamorig:LeftHandIndex4" in pb else None
pass  # print("RIGHT wrist", tuple(round(v,3) for v in arm.matrix_world @ B("RightHand").head), "elbow", tuple(round(v,3) for v in arm.matrix_world @ B("RightForeArm").head), "torch target", tuple(TW)); print("MISS mm", round((arm.matrix_world @ B("LeftHand").head - (key + WR)).length*1000)); print("POSE key", r(key), "index tip", r(arm.matrix_world @ B("LeftHandIndex3").tail), "wrist", r(arm.matrix_world @ hand.head), "elbow", r(arm.matrix_world @ B("LeftForeArm").head), "shoulder", r(arm.matrix_world @ B("LeftArm").head), "head", r(arm.matrix_world @ B("Head").head))
sc = bpy.context.scene
sc.render.engine = "BLENDER_WORKBENCH"; sc.display.shading.light = "STUDIO"; sc.display.shading.color_type = "MATERIAL"
sc.display.shading.show_shadows = True
sc.render.resolution_x, sc.render.resolution_y = 700, 800
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.lens = 35
look_at = Vector((0.05, -0.25, 1.05))
LOOKS = {"f-close": key + Vector((0, 0.1, 0.1))}
os.makedirs(OUT, exist_ok=True)
for name, at in (("a-left", (1.9, -0.3, 1.2)), ("b-right", (-1.9, -0.3, 1.2)), ("c-back", (0.3, 2.0, 1.45)), ("d-front", (1.1, -1.7, 1.9)), ("e-backright", (-1.2, 1.6, 1.5)), ("f-close", (0.95, -0.3, 1.0))):
    cam.location = at
    d = LOOKS.get(name, look_at) - Vector(at); cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
    sc.render.filepath = os.path.join(OUT, WHO + "-" + name + ".png"); bpy.ops.render.render(write_still=True)
