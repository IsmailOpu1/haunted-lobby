"""Your own character's other hand, with its finger skeleton kept, and its grips (GDD 26.18).

The torch hand (build_held_hand.py) is frozen round the torch. This one keeps the bones, so the game
can close it round anything and move the thumb. A grip is found by search: the whole hand's skin is
posed, as the game skins it, and kept out of the thing held, with each finger's pad on its spot.

Run: HAUNTED_ROOT=<checkout with assets-src> blender -b --factory-startup -t 2 --python-exit-code 1
     -P tools/art/blender/build_rigged_hand.py -- <character id> [preview folder]
Reads assets-src/build/char-<id>.glb. Writes engine/Assets/Resources/Things/hand_<id>.glb (no
textures: the game dresses it in the torch hand's own materials, whose texture crop is repeated here)
and hand_<id>_grips.json (each grip's bones, as glTF node transforms).
"""
import json
import math
import os
import re
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

HERE = os.path.abspath(os.path.join(os.path.dirname(__file__), "../../.."))
SOURCE = os.environ.get("HAUNTED_ROOT", HERE)
args = sys.argv[sys.argv.index("--") + 1:]
WHO = args[0]
PREVIEW = args[1] if len(args) > 1 else None
OUT = os.path.join(HERE, "engine/Assets/Resources/Things")
rng = np.random.default_rng(1931)

# The lighter at the size the hand holds it (Lighter.cs InHandScale), its foot at the origin. This is
# the right hand (the game mirrors it): Z up, the viewer at +Y, the screen's right and the palm at -X,
# so the wheel is at -X, by the thumb, and the lid's hinge at +X.
S = 1.25
W, D, BODY_H, TALL = 0.038 * S, 0.013 * S, 0.037 * S, 0.058 * S
WHEEL, WHEEL_R = np.array([-0.0068 * S, 0, 0.0475 * S]), 0.0044 * S
LID_OPEN = math.radians(118)  # Lighter.cs LidOpenDeg
SQUEEZE = 0.0006              # how far the skin may give


def clean(n):
    return re.sub(r"^mixamorig\d*:?", "", n)


bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=os.path.join(SOURCE, f"assets-src/build/char-{WHO}.glb"))
rig = next(o for o in bpy.data.objects if o.type == "ARMATURE")
if rig.animation_data:
    rig.animation_data_clear()
for b in rig.pose.bones:
    b.matrix_basis = Matrix.Identity(4)
bpy.context.view_layer.update()

FINGERS = ("Index", "Middle", "Ring", "Pinky")
DIGITS = ("Thumb",) + FINGERS
NAMES = ["RightForeArm", "RightHand"] + [f"RightHand{f}{j}" for f in DIGITS for j in (1, 2, 3)]
IDX = {n: i for i, n in enumerate(NAMES)}
real = {clean(b.name): b.name for b in rig.data.bones}
HEAD = {n: np.array(rig.matrix_world @ rig.data.bones[real[n]].head_local) for n in NAMES + [f"RightHand{f}4" for f in DIGITS]}
PARENT = [-1, 0] + [1 if j == 1 else IDX[f"RightHand{f}{j - 1}"] for f in DIGITS for j in (1, 2, 3)]
heads = np.array([HEAD[n] for n in NAMES])
tails = np.array([HEAD["RightHand"], HEAD["RightHandMiddle1"]] + [HEAD[f"RightHand{f}{j + 1}"] for f in DIGITS for j in (1, 2, 3)])

# ---------------------------------------------------------------- the forearm and hand, as build_held_hand.py keeps them
kept, REST, WEIGHTS = [], [], []
ARM_LONGER_FROM, ARM_LONGER = 0.45, 1.4
for ob in [o for o in bpy.data.objects if o.type == "MESH"]:
    names = {g.index: clean(g.name) for g in ob.vertex_groups}
    keep = {i for i, n in names.items() if n.startswith(("RightForeArm", "RightHand"))}
    weights = [sum(g.weight for g in v.groups if g.group in keep) for v in ob.data.vertices]
    if max(weights, default=0) < 0.5:
        continue
    if ob.data.shape_keys:
        bpy.context.view_layer.objects.active = ob
        ob.shape_key_clear()
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bm.verts.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if weights[v.index] < 0.5], context="VERTS")
    bm.to_mesh(ob.data)
    bm.free()
    # All of a vertex's weight on the bones that stay: a finger's fourth bone is only its end.
    table = np.zeros((len(ob.data.vertices), len(NAMES)))
    for v in ob.data.vertices:
        for g in v.groups:
            n = names[g.group]
            if n.startswith("RightHand") and n.endswith("4"):
                n = n[:-1] + "3"
            if n in IDX:
                table[v.index, IDX[n]] += g.weight
    # Four bones to a vertex, as the game skins it.
    small = np.sort(table, 1)[:, -4][:, None]
    table[table < small] = 0
    table /= table.sum(1, keepdims=True)
    ob.vertex_groups.clear()
    for i, n in enumerate(NAMES):
        group = ob.vertex_groups.new(name=real[n])
        for vi in np.nonzero(table[:, i])[0]:
            group.add([int(vi)], float(table[vi, i]), "REPLACE")
    mw = np.array(ob.matrix_world)
    co = np.empty(len(ob.data.vertices) * 3)
    ob.data.vertices.foreach_get("co", co)
    world = co.reshape(-1, 3) @ mw[:3, :3].T + mw[:3, 3]
    # The upper forearm drawn out, so its cut end stays off the screen.
    arm = HEAD["RightForeArm"] - HEAD["RightHand"]
    t = (world - HEAD["RightHand"]) @ arm / (arm @ arm)
    world += np.maximum(0, t - ARM_LONGER_FROM)[:, None] * ARM_LONGER * arm
    back = np.linalg.inv(mw)
    ob.data.vertices.foreach_set("co", (world @ back[:3, :3].T + back[:3, 3]).ravel())
    ob.data.update()
    REST.append(world)
    WEIGHTS.append(table)
    for slot in ob.material_slots:
        if slot.material and not slot.material.name.startswith("skin_"):
            slot.material.name = "skin_" + slot.material.name
    kept.append(ob)
rest, wts = np.concatenate(REST), np.concatenate(WEIGHTS)
rest_h = np.c_[rest, np.ones(len(rest))]
near = wts[:, 1:].sum(1) > 0.4  # the hand itself: what may touch the thing held


# ---------------------------------------------------------------- posing, as the game's skinning does it
def unit(v):
    return v / np.linalg.norm(v)


def turn(v):
    a = np.linalg.norm(v)
    if a < 1e-9:
        return np.eye(3)
    x, y, z = v / a
    K = np.array([[0, -z, y], [z, 0, -x], [-y, x, 0]])
    return np.eye(3) + math.sin(a) * K + (1 - math.cos(a)) * K @ K


fdir = unit(HEAD["RightHandMiddle1"] - HEAD["RightHand"])
pal = unit(np.cross(HEAD["RightHandPinky1"] - HEAD["RightHandIndex1"], fdir))
if pal[2] > 0:
    pal = -pal  # Mixamo's T-pose: palms down
across = unit(np.cross(fdir, pal))
FLEX, SPREAD = {}, {}
for f in FINGERS:
    d = unit(HEAD[f"RightHand{f}2"] - HEAD[f"RightHand{f}1"])
    p = unit(pal - d * (pal @ d))
    FLEX[f], SPREAD[f] = np.cross(d, p), p
tdir = unit(HEAD["RightHandThumb4"] - HEAD["RightHandThumb2"])
FLEX["Thumb"] = unit(np.cross(tdir, unit(HEAD["RightHandPinky1"] + pal * 0.03 - HEAD["RightHandThumb3"])))
RAD = math.pi / 180
# The wrist (tilt, bend); each finger's knuckle, middle and end joints and spread; the thumb's root (3), middle, end.
LOW = np.array([-8, -25] + [0, 0, 0, -10] * 4 + [-50, -50, -50, -15, -10]) * RAD
HIGH = np.array([8, 25] + [85, 105, 70, 10] * 4 + [50, 50, 50, 60, 70]) * RAD
LOW[17], HIGH[17] = -22 * RAD, 22 * RAD  # the little finger spreads the most


def joints(q):
    """Each bone's own turn, from the joint angles."""
    t = q[18:23]
    r = [np.eye(3), turn(pal * q[0]) @ turn(across * q[1]), turn(t[:3]), turn(FLEX["Thumb"] * t[3]), turn(FLEX["Thumb"] * t[4])]
    for i, f in enumerate(FINGERS):
        a = q[2 + 4 * i:6 + 4 * i]
        r += [turn(SPREAD[f] * a[3]) @ turn(FLEX[f] * a[0]), turn(FLEX[f] * a[1]), turn(FLEX[f] * a[2])]
    return r


def pose(root, q):
    """Every bone's move from rest (4x4); root is the forearm's: a turn, and where the wrist goes."""
    G = np.empty((len(NAMES), 4, 4))
    for i, R in enumerate(joints(q)):
        M = np.eye(4)
        if i == 0:
            M[:3, :3] = turn(root[:3]) @ BASE
            M[:3, 3] = root[3:] - M[:3, :3] @ HEAD["RightHand"]
            G[0] = M
        else:
            M[:3, :3] = R
            M[:3, 3] = heads[i] - R @ heads[i]
            G[i] = G[PARENT[i]] @ M
    return G


def skin(G, which):
    move = wts[which] @ G.reshape(len(NAMES), 16)
    return np.einsum("vij,vj->vi", move.reshape(-1, 4, 4)[:, :3], rest_h[which])


def at(G, i, p):
    return G[i][:3, :3] @ p + G[i][:3, 3]


# The pads: the palm side of each finger's last part.
PAD = {}
for f in DIGITS:
    i = IDX[f"RightHand{f}3"]
    d = tails[i] - heads[i]
    side = np.cross(FLEX[f], unit(d))
    v = rest[wts[:, i] > 0.6]
    along = (v - heads[i]) @ d / (d @ d)
    depth = (v - heads[i]) @ side
    on = (along > 0.25) & (along < 1.0)
    PAD[f] = v[on & (depth > np.quantile(depth[on], 0.8))].mean(0)


# ---------------------------------------------------------------- the lighter, as distances
def box(p, lo, hi, r=0.0):
    c, h = (np.array(lo) + hi) / 2, (np.array(hi) - lo) / 2 - r
    q = np.abs(p - c) - h
    return np.linalg.norm(np.maximum(q, 0), axis=1) + np.minimum(q.max(1), 0) - r


R0 = 0.0022 * S


def body(p):
    return box(p, (-W / 2, -D / 2, 0), (W / 2, D / 2, BODY_H), R0)


def shut(p):
    return box(p, (-W / 2, -D / 2, 0), (W / 2, D / 2, TALL), R0)


def open_lid(p):
    x, z = p[:, 0] - W / 2, p[:, 2] - BODY_H
    c, s = math.cos(LID_OPEN), math.sin(LID_OPEN)
    return box(np.c_[c * x - s * z, p[:, 1], s * x + c * z], (-W, -D / 2, 0), (0, D / 2, TALL - BODY_H), R0)


def works(p):
    """What stands up inside, with the lid open: the chimney and the wheel in its cheeks."""
    ch = box(p, (-0.0028 * S, -D * 0.34, BODY_H), (0.0108 * S, D * 0.34, BODY_H + 0.0175 * S))
    rim = np.maximum(np.hypot(p[:, 0] - WHEEL[0], p[:, 2] - WHEEL[2]) - WHEEL_R, np.abs(p[:, 1]) - 0.0031 * S)
    return np.minimum(ch, rim)


def depth_cost(d):
    e = np.maximum(0, -d - SQUEEZE) * 1000
    return (e * e).sum() * 0.15 + (e.max() ** 2) * 8


SEG = np.linspace(0, 1, 6)
CHAINS = {f: [IDX[f"RightHand{f}{j}"] for j in (1, 2, 3)] for f in DIGITS}
THUMB_W = wts[:, CHAINS["Thumb"]].sum(1)


def line(G, i):
    a, b = at(G, i, heads[i]), at(G, i, tails[i])
    return a + SEG[:, None] * (b - a)


def apart(a, b, gap):
    d = np.linalg.norm(a[:, None] - b[None], axis=2).min()
    return (max(0, gap - d) * 1000) ** 2


def self_cost(G, thumb_only=False):
    """Keeps the hand out of itself."""
    thumb = np.concatenate([line(G, i) for i in CHAINS["Thumb"][1:]])
    c = sum(apart(thumb, np.concatenate([line(G, i) for i in CHAINS[f]]), 0.0155) for f in ("Index", "Middle"))
    if thumb_only:
        return c
    pts = {f: np.concatenate([line(G, i) for i in CHAINS[f]]) for f in FINGERS}
    for a, b in zip(FINGERS, FINGERS[1:]):
        c += apart(pts[a][6:], pts[b][6:], 0.0145)
    wrist = at(G, 1, HEAD["RightHand"])
    for f in FINGERS:
        palm = wrist + np.linspace(0.35, 0.95, 6)[:, None] * (at(G, 1, HEAD[f"RightHand{f}1"]) - wrist)
        c += apart(line(G, CHAINS[f][2]), palm, 0.021)
    return c


FOREARM = unit(np.array([-0.72, 0.52, -0.46]))  # back out of the screen's corner
SPOTS = {"Index": ([W / 2, -0.001, 0.0235], 1), "Middle": ([W / 2, -0.001, 0.007], 1), "Ring": ([W / 2 - 0.006, 0, -0.001], 0.6)}
THUMB_HOLD = np.array([-0.001, D / 2, 0.036])


def tidy(q):
    """Fingers bend together, joint by joint, and nothing is at its limit."""
    c = 0
    for i in range(4):
        a = q[2 + 4 * i:6 + 4 * i] / RAD
        c += ((a[2] - a[1] * 0.55) / 12) ** 2 + (a[3] / 5) ** 2 * 0.6
        if i:
            b = q[4 * i - 2:4 * i + 2] / RAD
            c += ((a[:2] - b[:2] - 5) ** 2).sum() / 15 ** 2
    # A straight wrist: bent sideways it looks broken (owner, 2026-11-30).
    c += (q[0] / RAD / 3) ** 2 + (q[1] / RAD / 8) ** 2
    return c + ((q[18:21] / RAD / 22) ** 2).sum() + ((q[21:23] / RAD - 22) ** 2).sum() / 25 ** 2


# The little finger has nothing of the lighter's to lie on: it lies against the ring finger and bends
# with it, or it hangs below in a hook, as if broken (owner, 2026-11-30).
LITTLE_GAP = 0.0155


def little_cost(G):
    ring = np.concatenate([line(G, i) for i in CHAINS["Ring"]])
    c = 0
    for i in CHAINS["Pinky"]:
        d = np.linalg.norm(at(G, i, tails[i]) - ring, axis=1).min()
        c += ((d - LITTLE_GAP) * 1000) ** 2 * 0.6
    for a, b in zip(CHAINS["Ring"], CHAINS["Pinky"]):
        u, v = (unit(at(G, i, tails[i]) - at(G, i, heads[i])) for i in (a, b))
        c += (math.degrees(math.acos(np.clip(u @ v, -1, 1))) / 9) ** 2
    return c


def outside(q):
    return (((np.maximum(0, LOW - q) + np.maximum(0, q - HIGH)) / RAD) ** 2).sum()


def hold_cost(x):
    root, q = x[:6], x[6:]
    over = outside(q)
    q = np.clip(q, LOW, HIGH)
    G = pose(root, q)
    v = skin(G, near)
    c = depth_cost(np.minimum(shut(v), open_lid(v))) + over + self_cost(G) + little_cost(G) + tidy(q) * 1.2
    for f, (spot, k) in SPOTS.items():
        p = at(G, IDX[f"RightHand{f}3"], PAD[f])
        c += k * ((p - spot) ** 2).sum() * 1e6 * 0.35
        c += k * (abs(shut(p[None])[0]) * 1000) ** 2 * 0.8
    p = at(G, IDX["RightHandThumb3"], PAD["Thumb"])
    c += ((p - THUMB_HOLD) ** 2).sum() * 1e6 * 0.3 + (abs(p[1] - D / 2) * 1000) ** 2
    # The fingers lie along the far face.
    for f in ("Index", "Middle"):
        m = line(G, CHAINS[f][1])[3]
        c += (max(0, shut(m[None])[0] - 0.0095) * 1000) ** 2 * 0.25
    aim = math.degrees(math.acos(np.clip(unit(at(G, 0, heads[0]) - at(G, 0, tails[0])) @ FOREARM, -1, 1)))
    return c + (aim / 6) ** 2


def search(cost, x0, scale, gens, lam):
    """CMA-ES, the standard one, small."""
    n, mu = len(x0), lam // 2
    w = np.log(mu + 0.5) - np.log(np.arange(1, mu + 1))
    w /= w.sum()
    me = 1 / (w ** 2).sum()
    cs, cc = (me + 2) / (n + me + 5), (4 + me / n) / (n + 4 + 2 * me / n)
    c1 = 2 / ((n + 1.3) ** 2 + me)
    cm = min(1 - c1, 2 * (me - 2 + 1 / me) / ((n + 2) ** 2 + me))
    ds = 1 + cs + 2 * max(0, math.sqrt((me - 1) / (n + 1)) - 1)
    chi = math.sqrt(n) * (1 - 1 / (4 * n) + 1 / (21 * n * n))
    m, C, ps, pc, s = np.zeros(n), np.eye(n), np.zeros(n), np.zeros(n), 1.0
    best = (cost(x0), x0.copy())
    for g in range(gens):
        L, B = np.linalg.eigh(C)
        L = np.sqrt(np.maximum(L, 1e-14))
        y = (rng.standard_normal((lam, n)) * L) @ B.T
        xs = [x0 + scale * (m + s * k) for k in y]
        fs = np.array([cost(x) for x in xs])
        o = np.argsort(fs)
        if fs[o[0]] < best[0]:
            best = (fs[o[0]], xs[o[0]])
        yw = w @ y[o[:mu]]
        m = m + s * yw
        ps = (1 - cs) * ps + math.sqrt(cs * (2 - cs) * me) * (B @ ((B.T @ yw) / L))
        h = np.linalg.norm(ps) / math.sqrt(1 - (1 - cs) ** (2 * (g + 1))) < (1.4 + 2 / (n + 1)) * chi
        pc = (1 - cc) * pc + h * math.sqrt(cc * (2 - cc) * me) * yw
        C = (1 - c1 - cm) * C + c1 * np.outer(pc, pc) + cm * (y[o[:mu]].T * w) @ y[o[:mu]]
        s *= math.exp(min(1, cs / ds * (np.linalg.norm(ps) / chi - 1)))
    return best


# The start: the hand behind the lighter, its fingers pointing across it and away, the palm to the viewer.
f1 = unit(np.array([0.9, -0.3, 0.3]))
p1 = np.array([0.3, 0.95, 0])
p1 = unit(p1 - f1 * (p1 @ f1))
BASE = np.array([f1, p1, np.cross(f1, p1)]).T @ np.array([fdir, pal, np.cross(fdir, pal)])
q0 = np.array([0, 0] + [45, 60, 33, 0] * 4 + [0, 0, 0, 20, 20], float) * RAD
palm_len = np.linalg.norm(HEAD["RightHandMiddle1"] - HEAD["RightHand"])
x0 = np.r_[0, 0, 0, np.array([-W / 2 - 0.012, -0.02, 0.012]) - f1 * palm_len, q0]
sigma = np.r_[[0.25] * 3, [0.012] * 3, (HIGH - LOW) * 0.12]
best = None
for attempt in range(5):
    c, x = search(hold_cost, x0, sigma, 420, 26)
    c, x = search(hold_cost, x, sigma * 0.25, 260, 22)
    print(f"{WHO}: try {attempt}, cost {c:.1f}", flush=True)
    if best is None or c < best[0]:
        best = (c, x)
root, q = best[1][:6], np.clip(best[1][6:], LOW, HIGH)
grips = {"hold": q}

# The thumb on the wheel, then where the strike leaves it: only the thumb moves.
for name, spot in (("wheel", WHEEL + [-0.0012, 0, WHEEL_R]), ("struck", WHEEL + [-WHEEL_R - 0.0035, 0.001, -0.0035])):
    prev = grips.get("wheel", q)

    def thumb_cost(t):
        a = q.copy()
        a[18:23] = t
        over = outside(a)
        a = np.clip(a, LOW, HIGH)
        G = pose(root, a)
        v = skin(G, near & (THUMB_W > 0.02))
        d = np.minimum(np.minimum(body(v), works(v)), open_lid(v))
        p = at(G, IDX["RightHandThumb3"], PAD["Thumb"])
        return depth_cost(d) + over + self_cost(G, True) + ((p - spot) ** 2).sum() * 1e6 * 0.8 + ((a[18:21] - prev[18:21]) ** 2).sum() * 2 + ((a[21:23] / RAD - 25) ** 2).sum() / 30 ** 2

    starts = (q[18:23], prev[18:23] + [0, 0, 0, 0.3, 0.2], prev[18:23] * 0.5)
    c, t = min((search(thumb_cost, s, np.full(5, 0.35), 160, 14) for s in starts), key=lambda b: b[0])
    a = q.copy()
    a[18:23] = np.clip(t, LOW[18:], HIGH[18:])
    grips[name] = a
    p = at(pose(root, a), IDX["RightHandThumb3"], PAD["Thumb"])
    print(f"{WHO}: {name} thumb {np.linalg.norm(p - spot) * 1000:.1f} mm from its spot, cost {c:.1f}")

for name, a in grips.items():
    G = pose(root, a)
    v = skin(G, near)
    d = np.minimum(shut(v), open_lid(v)) if name == "hold" else np.minimum(np.minimum(body(v), works(v)), open_lid(v))
    off = ", ".join(f"{f} {shut(at(G, IDX[f'RightHand{f}3'], PAD[f])[None])[0] * 1000:+.1f}" for f in DIGITS)
    print(f"{WHO}: GRIP {name}: deepest {max(0, -d.min()) * 1000:.2f} mm, {int((d < -0.001).sum())} of {len(d)} skin points over 1 mm in; pads off {off}")
    print(f"{WHO}: angles {name}: {[int(round(k)) for k in a / RAD]}")

# ---------------------------------------------------------------- the texture crop, by build_held_hand.py's own lines
text = open(os.path.join(HERE, "tools/art/blender/build_held_hand.py"), encoding="utf-8").read()
exec(text[text.index("TEXTURE_PAD_PX = 8"):text.index("os.makedirs(OUT_DIR")])
for ob in kept:
    ob.name = ob.data.name = "hand_" + ob.name
    for slot in ob.material_slots:
        for node in list(slot.material.node_tree.nodes):
            if node.type not in ("BSDF_PRINCIPLED", "OUTPUT_MATERIAL"):
                slot.material.node_tree.nodes.remove(node)

# ---------------------------------------------------------------- only the bones that stay
for o in list(bpy.data.objects):
    if o not in kept and o is not rig and o is not rig.parent:
        bpy.data.objects.remove(o, do_unlink=True)
bpy.context.view_layer.objects.active = rig
bpy.ops.object.mode_set(mode="EDIT")
for b in list(rig.data.edit_bones):
    if clean(b.name) not in IDX:
        rig.data.edit_bones.remove(b)
bpy.ops.object.mode_set(mode="OBJECT")


def set_pose(a):
    G = pose(root, a)
    for i, n in enumerate(NAMES):
        pb = rig.pose.bones[real[n]]
        pb.rotation_mode = "QUATERNION"
        pb.matrix = rig.matrix_world.inverted() @ Matrix(G[i].tolist()) @ rig.matrix_world @ pb.bone.matrix_local
        bpy.context.view_layer.update()


def write(path, fmt, posed):
    for o in bpy.context.view_layer.objects:
        o.select_set(True)
    bpy.ops.export_scene.gltf(filepath=path, export_format=fmt, use_selection=True, export_yup=True, export_apply=False, export_tangents=True, export_animations=False, export_skins=True, export_rest_position_armature=not posed)


os.makedirs(OUT, exist_ok=True)
write(os.path.join(OUT, f"hand_{WHO}.glb"), "GLB", False)
tmp = os.path.join(bpy.app.tempdir, "grip.gltf")
lists = []
for name, a in grips.items():
    set_pose(a)
    write(tmp, "GLTF_SEPARATE", True)
    got = {clean(n["name"]): n for n in json.load(open(tmp))["nodes"]}
    lists.append({"name": name, "bones": [{"name": n, "t": [round(c, 6) for c in got[n].get("translation", [0, 0, 0])], "r": [round(c, 6) for c in got[n].get("rotation", [0, 0, 0, 1])]} for n in NAMES]})
with open(os.path.join(OUT, f"hand_{WHO}_grips.json"), "w", newline="\n") as out:
    json.dump({"grips": lists}, out, separators=(",", ":"))
print(f"{WHO}: written")

if PREVIEW:
    sc = bpy.context.scene
    grey, brass = bpy.data.materials.new("p"), bpy.data.materials.new("b")
    for m, c in ((grey, (0.5, 0.32, 0.24, 1)), (brass, (0.8, 0.55, 0.15, 1))):
        m.use_nodes = True
        m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = c
    for ob in kept:
        ob.data.materials.clear()
        ob.data.materials.append(grey)
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=os.path.join(OUT, "lighter.glb"))
    parts = [o for o in bpy.data.objects if o not in before]
    for o in parts:
        if o.parent is None:
            o.matrix_world = Matrix.Rotation(math.pi, 4, "Z") @ Matrix.Scale(S, 4) @ o.matrix_world
    lid = next(o for o in parts if o.name.startswith("Lid") and o.type == "EMPTY")
    bpy.context.view_layer.update()
    lid_shut = lid.matrix_world.copy()
    sc.world = bpy.data.worlds.new("w")
    sc.world.use_nodes = True
    sc.world.node_tree.nodes["Background"].inputs[0].default_value = (0.3, 0.3, 0.32, 1)
    sun = bpy.data.objects.new("s", bpy.data.lights.new("s", "SUN"))
    sun.data.energy = 2.5
    sun.rotation_euler = (math.radians(40), 0, math.radians(160))
    sc.collection.objects.link(sun)
    sc.render.engine = "BLENDER_EEVEE"
    sc.render.resolution_x, sc.render.resolution_y = 560, 560
    cam = bpy.data.objects.new("c", bpy.data.cameras.new("c"))
    sc.collection.objects.link(cam)
    cam.data.lens, cam.data.clip_start = 60, 0.01
    sc.camera = cam
    mid = Vector((-0.01, 0, 0.02))
    for name, a in grips.items():
        set_pose(a)
        pivot = Matrix.Translation(lid_shut.translation)
        lid.matrix_world = lid_shut if name == "hold" else pivot @ Matrix.Rotation(LID_OPEN, 4, "Y") @ pivot.inverted() @ lid_shut
        for view, off in (("eye", (0.0, 0.34, 0.06)), ("far", (0.12, -0.3, 0.08)), ("side", (0.34, 0.06, 0.04))):
            cam.location = mid + Vector(off)
            cam.rotation_euler = (mid - cam.location).to_track_quat("-Z", "Y").to_euler()
            sc.render.filepath = os.path.join(PREVIEW, f"{WHO}-{name}-{view}.png")
            bpy.ops.render.render(write_still=True)
