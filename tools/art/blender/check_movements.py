# Every movement of a body, frame by frame, measured on the real meshes (docs/plans/tasks-v2.md section 5.1):
# how deep a hand, forearm, sleeve, torch or held thing goes into the rest of the body or the other hand, and
# pictures of the worst moments. The frames come from the game itself (BodyCheck -record, engine/Assets/Editor/BodyRecord.cs).
#
#   blender -b --factory-startup -P tools/art/blender/check_movements.py -- <folder> <id> [pictures folder]
import json
import os
import sys
import time

import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

args = sys.argv[sys.argv.index("--") + 1:]
FOLDER, WHO = args[0], args[1]
STRIPS = args[2] if len(args) > 2 else None
LIMIT = 0.010
info = json.load(open(os.path.join(FOLDER, WHO + ".json")))
n = info["vertices"]
data = np.memmap(os.path.join(FOLDER, WHO + ".bin"), dtype="<f4", mode="r").reshape(len(info["frames"]), n, 3)

# L, R: hand and forearm; l, r: upper arm and shoulder; body; hair; torch; thing
group = np.empty(n, dtype="U8")
bones = np.empty(n, dtype="U40")
piece = np.empty(n, dtype="U40")
tris = []
for p in info["pieces"]:
    a, c = p["first"], p["count"]
    b = np.array([x.split(":")[-1] for x in p["bones"]])[np.array(p["bone"], dtype=int)]
    bones[a:a + c] = b
    piece[a:a + c] = p["name"]
    g = np.full(c, "body", dtype="U8")
    for side, s in (("Left", "L"), ("Right", "R")):
        g[np.char.startswith(b, side + "Hand") | (b == side + "ForeArm")] = s
        g[(b == side + "Arm") | (b == side + "Shoulder")] = s.lower()
    if p["name"] == "torch":
        g[:] = "torch"
    elif p["name"].startswith("thing "):
        g[:] = "thing"
    elif "hair" in p["name"].lower() or "eyelash" in p["name"].lower():
        g[:] = "hair"
    group[a:a + c] = g
    tris.append(np.array(p["tris"], dtype=int).reshape(-1, 3) + a)
tris = np.concatenate(tris)
tg = group[tris[:, 0]]
# A triangle of the body is one wholly of it: the elbow's own skin is not "the body".
whole = (group[tris] == tg[:, None]).all(1)


made = {}


def tree(kinds, v):
    if kinds not in made:
        t = tris[np.isin(tg, kinds) & whole]
        used, small = np.unique(t, return_inverse=True)
        made[kinds] = (used, small.reshape(-1, 3).tolist())
    used, t = made[kinds]
    return BVHTree.FromPolygons(v[used].tolist(), t, epsilon=0) if t else None


ARM = tris[np.isin(tg, ("R", "torch"))]
SOLID = tris[np.isin(tg, ("body", "l", "r"))]


def winding(points, t):
    """How many times the skin goes round each point: clothes are open at the neck, hem and sleeves, so no single ray tells."""
    out = np.zeros(len(points))
    for i, p in enumerate(points):
        a, b, c = t[0] - p, t[1] - p, t[2] - p
        la, lb, lc = np.sqrt((a * a).sum(1)), np.sqrt((b * b).sum(1)), np.sqrt((c * c).sum(1))
        num = (a * np.cross(b, c)).sum(1)
        den = la * lb * lc + (a * b).sum(1) * lc + (b * c).sum(1) * la + (c * a).sum(1) * lb
        out[i] = 2 * np.arctan2(num, den).sum() / (4 * np.pi)
    return np.abs(out)


def depth(tr, points, v, solid):
    """How deep each point is under the nearest skin (0: outside)."""
    out = np.zeros(len(points))
    for i, p in enumerate(points):
        q = Vector(p)
        at, normal, _, d = tr.find_nearest(q, 0.15)
        if at is not None and (q - at).dot(normal) < 0:
            out[i] = d
    # The sum over every triangle is slow: the deepest are asked one after another until some are really inside.
    sure = np.where(out > 0.006)[0]
    sure = sure[np.argsort(-out[sure])]
    real = np.zeros(len(out))
    if len(sure):
        corner = v[solid].astype("f4").transpose(1, 0, 2)
        for k in range(0, min(len(sure), 24), 4):
            some = sure[k:k + 4]
            inside = winding(points[some].astype("f4"), corner) > 0.55
            real[some[inside]] = out[some[inside]]
            if inside.sum() >= 3:
                # The rest are beside them.
                real[sure[k + 4:]] = out[sure[k + 4:]]
                break
    return real


watch = {}
for k in ("L", "R"):
    watch[k] = np.where(group == k)[0][::4]
watch["thing"] = np.where(group == "thing")[0][::4]
watch["torch"] = np.where(group == "torch")[0][::24]
PAIRS = [("L", ("body", "r")), ("R", ("body", "l")), ("L", ("R", "torch")), ("thing", ("body", "l", "r")), ("thing", ("R", "torch")), ("torch", ("body", "r", "l"))]

# A mistake put in on purpose must be found: the left hand moved into the chest.
first = np.array(data[1])
first[:, 0] *= -1
hand = watch["L"]
moved = first[hand] - first[hand].mean(0) + first[bones == "Spine2"].mean(0)
if depth(tree(("body", "r"), first), moved, first, SOLID).max() < 0.03:
    raise SystemExit("MOVES %s: the check does not find a hand in the chest" % WHO)

# Every other frame written down (15 a second) is enough: a hand is in the body for longer than that.
STEP = int(os.environ.get("MOVES_STEP", "2"))
started = time.time()
plain = {}
worst = {}
for f, shown in enumerate(info["frames"]):
    if f % STEP and f:
        continue
    v = np.array(data[f])
    # Unity is left-handed: mirrored, so that every triangle's normal looks outward as Blender counts it.
    v[:, 0] *= -1
    trees = {}
    for who, into in PAIRS:
        ids = watch[who]
        pts = v[ids]
        live = pts[:, 1] > -50
        if not live.any():
            continue
        if into not in trees:
            trees[into] = tree(into, v)
        if trees[into] is None:
            continue
        d = np.zeros(len(ids))
        d[live] = depth(trees[into], pts[live], v, ARM if "torch" in into else SOLID)
        if f == 0:
            plain[(who, into)] = d > 0.002
            continue
        if (who, into) in plain and who in ("L", "R"):
            d[plain[(who, into)]] = 0
        i = int(d.argmax())
        k = (shown["movement"], who, "+".join(into))
        if d[i] > 0.001 and (k not in worst or worst[k][0] < d[i]):
            worst[k] = (float(d[i]), f, shown["t"], bones[ids[i]], piece[ids[i]], int((d > 0.004).sum()), ids[i])

bad = sorted(((k, w) for k, w in worst.items() if w[0] > LIMIT and w[5] >= 3), key=lambda x: -x[1][0])
print("MOVES %s (%d s): %d frames, %d movements, %d places deeper than %d mm" % (WHO, time.time() - started, len(info["frames"]), len({x["movement"] for x in info["frames"]}), len(bad), LIMIT * 1000))
for (movement, who, into), w in bad:
    print("DEEP %s | %s | %s in %s | %.0f mm, %d points | frame %d at %.2f s | %s of %s" % (WHO, movement, who, into, w[0] * 1000, w[5], w[1], w[2], w[3], w[4]))

# How smooth: a jump shows as one step of a path far from the mean of the steps beside it.
moves = [x["movement"] for x in info["frames"]]
for part in ("LeftHand", "RightHand", "Head", "LeftForeArm", "RightForeArm"):
    ids = np.where((bones == part) & ~np.isin(group, ["thing", "torch"]))[0]
    path = data[:, ids].mean(1)
    for f in range(2, len(moves) - 1):
        # The walking clips are written down at 12 a second, too few to see a jump.
        if len(set(moves[f - 2:f + 2])) > 1 or " with " in moves[f] and "looks" not in moves[f]:
            continue
        step, before, after = path[f] - path[f - 1], path[f - 1] - path[f - 2], path[f + 1] - path[f]
        jump = np.linalg.norm(step - (before + after) / 2)
        if jump > 0.05:
            print("JUMP %s | %s | %s %.0f cm at %.2f s" % (WHO, moves[f], part, jump * 100, info["frames"][f]["t"]))

if STRIPS:
    os.makedirs(STRIPS, exist_ok=True)
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_WORKBENCH"
    sc.display.shading.color_type = "MATERIAL"
    sc.display.shading.show_cavity = True
    sc.render.resolution_x = sc.render.resolution_y = 360
    sc.render.image_settings.file_format = "PNG"
    COLOURS = {"L": (0.95, 0.5, 0.4), "R": (0.5, 0.6, 0.95), "l": (0.75, 0.6, 0.55), "r": (0.6, 0.62, 0.75), "body": (0.72, 0.72, 0.7), "hair": (0.25, 0.2, 0.18), "torch": (0.9, 0.9, 0.3), "thing": (0.3, 0.85, 0.4)}
    names = list(COLOURS)
    mesh = bpy.data.meshes.new("body")
    sc.collection.objects.link(bpy.data.objects.new("body", mesh))
    for k in names:
        m = bpy.data.materials.new(k)
        m.diffuse_color = (*COLOURS[k], 1)
        mesh.materials.append(m)
    mesh.from_pydata([(0, 0, 0)] * n, [], tris.tolist())
    mesh.polygons.foreach_set("material_index", [names.index(g) for g in tg])
    cam = bpy.data.objects.new("camera", bpy.data.cameras.new("camera"))
    sc.collection.objects.link(cam)
    sc.camera = cam
    cam.data.type = "ORTHO"

    def shoot(f, name, at, size, way):
        # Unity to Blender: its y up is Blender's z, and what it looks along (z) is Blender's y.
        v = np.array(data[f])[:, [0, 2, 1]]
        mesh.vertices.foreach_set("co", v.astype("f4").ravel())
        mesh.update()
        way = Vector(way).normalized()
        cam.location = Vector(at) + way * 4
        cam.rotation_euler = way.to_track_quat("Z", "Y").to_euler()
        cam.data.ortho_scale = size
        sc.render.filepath = os.path.join(STRIPS, name)
        bpy.ops.render.render(write_still=True)

    for i, (_, w) in enumerate(bad[:12]):
        at = np.array(data[w[1]][w[6]])[[0, 2, 1]]
        tag = "%s-%02d" % (WHO, i)
        shoot(w[1], tag + "a.png", at, 0.6, (-0.7, 1, 0.3))
        shoot(w[1], tag + "b.png", at, 0.6, (0.8, 0.8, 0.3))
        shoot(w[1], tag + "c.png", (0, 0.1, 0.92), 2.1, (-0.7, 1, 0.3))
        shoot(w[1], tag + "d.png", (0, 0.1, 0.92), 2.1, (-1, -0.2, 0.2))
