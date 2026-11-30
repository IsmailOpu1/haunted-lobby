"""How a body's own right hand holds the torch, where friends see it (docs/plans/tasks-v2.md section 5.1).

The first-person torch hand (build_held_hand.py) is shaped for the screen: from anywhere else its wrist is
bent and its little finger hangs off. This is the same search as build_rigged_hand.py, round the torch:
every finger closes on it, the thumb along its top, the wrist nearly straight, no skin in it.
Run: HAUNTED_ROOT=<checkout with assets-src> blender -b --factory-startup -t 2 --python-exit-code 1
     -P tools/art/blender/build_torch_grip.py -- <character id> <folder>   (preview pictures go there too)
Writes <folder>/torch_<id>.gltf, the posed bones round the torch at the origin, for tools/art/body_grips.py.
"""
import os
import sys

TOOL = os.path.join(os.path.dirname(os.path.abspath(__file__)), "build_rigged_hand.py")
lines = open(TOOL, encoding="utf-8").read()


def borrow(start, end):
    exec(compile(lines[lines.index(start):lines.index(end)].replace("__file__", "TOOL"), TOOL, "exec"), globals())


borrow("import math", "# ---------------------------------------------------------------- the lighter, as distances")
SQUEEZE = 0.0006
borrow("def depth_cost(d):", "FOREARM = unit(")
borrow("def search(cost", "# The start: the hand behind the lighter")
FOLDER = PREVIEW

# The torch (build_torch.py): its axis along Y, the lens at -Y, the ribbed grip round MID. The hand is at -X, its palm to +X.
R, MID, TAIL = 0.0182, 0.057, 0.1225
LOW[0:2], HIGH[0:2] = -22 * RAD, 22 * RAD
LEAN = 38  # degrees between the torch and the forearm


def outside(q):
    return (((np.maximum(0, LOW - q) + np.maximum(0, q - HIGH)) / RAD) ** 2).sum()


def off(p):
    """How far points are outside the torch."""
    r = np.hypot(p[:, 0], p[:, 2])
    along = np.maximum(p[:, 1] - TAIL, 0)
    return np.where(along > 0, np.hypot(np.maximum(r - R, 0), along), r - R)


def tidy(q):
    c = 0
    for i in range(4):
        a = q[2 + 4 * i:6 + 4 * i] / RAD
        c += ((a[2] - a[1] * 0.6) / 12) ** 2 + (a[3] / 6) ** 2 * 0.6
        if i:
            b = q[4 * i - 2:4 * i + 2] / RAD
            c += ((a[:2] - b[:2] - 3) ** 2).sum() / 12 ** 2
    c += (q[0] / RAD / 9) ** 2 + (q[1] / RAD / 9) ** 2
    return c + ((q[18:21] / RAD / 24) ** 2).sum() + ((q[21:23] / RAD - 15) ** 2).sum() / 22 ** 2


def hold_cost(x):
    root, q = x[:6], x[6:]
    over = outside(q)
    q = np.clip(q, LOW, HIGH)
    G = pose(root, q)
    v = skin(G, near)
    c = depth_cost(off(v)) + over + self_cost(G) + tidy(q) * 1.5
    for f in FINGERS:
        p = at(G, IDX[f"RightHand{f}3"], PAD[f])
        c += (off(p[None])[0] * 1000) ** 2 * 1.2
        # Each joint lies on the torch, a finger's thickness off it.
        for j in CHAINS[f][1:]:
            c += (max(0, off(line(G, j)).min() - 0.0095) * 1000) ** 2 * 0.5
    # The fingers side by side, none apart from the next.
    for a, b in zip(FINGERS, FINGERS[1:]):
        for j in (1, 2):
            pa, pb = line(G, CHAINS[a][j]), line(G, CHAINS[b][j])
            d = np.linalg.norm(pa[:, None] - pb[None], axis=2).min()
            c += (max(0, d - 0.021) * 1000) ** 2 * 0.5
    # The thumb along the top, its pad on it, toward the lens.
    t3, t2 = IDX["RightHandThumb3"], IDX["RightHandThumb2"]
    p = at(G, t3, PAD["Thumb"])
    tip, base = at(G, t3, tails[t3]), at(G, t2, heads[t2])
    c += (off(p[None])[0] * 1000) ** 2
    c += (math.degrees(math.acos(np.clip(unit(tip - base) @ np.array([0.15, -0.97, 0]), -1, 1))) / 14) ** 2
    c += (max(0, 0.012 - p[2]) * 1000) ** 2 * 0.1
    # Round the grip's middle, the palm on it.
    knuckles = [at(G, 1, HEAD[f"RightHand{f}1"]) for f in FINGERS]
    c += ((np.mean(knuckles[1:3], axis=0)[1] - MID) * 1000) ** 2 * 0.05
    palm = np.mean(knuckles + [at(G, 1, HEAD["RightHand"])], axis=0)
    c += (max(0, off(palm[None])[0] - 0.02) * 1000) ** 2 * 0.2
    arm = unit(at(G, 0, heads[0]) - at(G, 0, tails[0]))
    lean = math.degrees(math.acos(np.clip(arm[1], -1, 1)))
    return c + ((lean - LEAN) / 5) ** 2


f1 = unit(np.array([0, -0.78, -0.62]))
p1 = np.array([1.0, 0, 0])
BASE = np.array([f1, p1, np.cross(f1, p1)]).T @ np.array([fdir, pal, np.cross(fdir, pal)])
q0 = np.array([0, 0] + [55, 60, 36, 0] * 4 + [0, 0, 0, 15, 15], float) * RAD
palm_len = np.linalg.norm(HEAD["RightHandMiddle1"] - HEAD["RightHand"])
x0 = np.r_[0, 0, 0, np.array([-R - 0.012, MID - 0.01, 0.0]) - f1 * palm_len * 0.8, q0]
sigma = np.r_[[0.25] * 3, [0.012] * 3, (HIGH - LOW) * 0.12]
best = None
for attempt in range(4):
    c, x = search(hold_cost, x0, sigma, 420, 26)
    c, x = search(hold_cost, x, sigma * 0.25, 260, 22)
    print(f"{WHO}: try {attempt}, cost {c:.1f}", flush=True)
    if best is None or c < best[0]:
        best = (c, x)
root, q = best[1][:6], np.clip(best[1][6:], LOW, HIGH)
G = pose(root, q)
d = off(skin(G, near))
arm = unit(at(G, 0, heads[0]) - at(G, 0, tails[0]))
pads = ", ".join("%s %+.1f" % (f, off(at(G, IDX["RightHand" + f + "3"], PAD[f])[None])[0] * 1000) for f in DIGITS)
print(f"{WHO}: GRIP torch: deepest {max(0, -d.min()) * 1000:.2f} mm, {int((d < -0.001).sum())} of {len(d)} skin points over 1 mm in; pads off {pads}; forearm {math.degrees(math.acos(arm[1])):.0f} from the torch, elbow toward {[round(float(k), 2) for k in arm]}")
print(f"{WHO}: angles torch: {[int(round(k)) for k in q / RAD]}")

borrow("def set_pose(a):", "def write(path")
set_pose(q)
for o in list(bpy.data.objects):
    o.select_set(True)
bpy.ops.export_scene.gltf(filepath=os.path.join(FOLDER, f"torch_{WHO}.gltf"), export_format="GLTF_SEPARATE", use_selection=True, export_yup=True, export_animations=False, export_skins=True, export_rest_position_armature=False)

sc = bpy.context.scene
m = bpy.data.materials.new("p")
m.use_nodes = True
m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.5, 0.32, 0.24, 1)
for o in bpy.data.objects:
    if o.type == "MESH":
        o.data.materials.clear()
        o.data.materials.append(m)
bpy.ops.import_scene.gltf(filepath=os.path.join(SOURCE, "assets-src/models/hand_torch/hand_torch.gltf"))
sc.world = bpy.data.worlds.new("w")
sc.world.use_nodes = True
sc.world.node_tree.nodes["Background"].inputs[0].default_value = (0.4, 0.4, 0.42, 1)
sun = bpy.data.objects.new("s", bpy.data.lights.new("s", "SUN"))
sun.data.energy = 2.5
sun.rotation_euler = (math.radians(40), 0, math.radians(160))
sc.collection.objects.link(sun)
sc.render.engine = "BLENDER_EEVEE"
sc.render.resolution_x, sc.render.resolution_y = 420, 420
cam = bpy.data.objects.new("c", bpy.data.cameras.new("c"))
sc.collection.objects.link(cam)
cam.data.lens, cam.data.clip_start = 55, 0.01
sc.camera = cam
mid = Vector((0, 0.05, 0))
for view, o in (("inside", (0.45, 0.02, 0.05)), ("outside", (-0.45, 0.02, 0.05)), ("top", (0.02, 0.05, 0.45)), ("under", (0.1, 0.04, -0.45)), ("front", (0.1, -0.4, 0.15))):
    cam.location = mid + Vector(o)
    cam.rotation_euler = (mid - cam.location).to_track_quat("-Z", "Y").to_euler()
    sc.render.filepath = os.path.join(FOLDER, f"torch-{WHO}-{view}.png")
    bpy.ops.render.render(write_still=True)
