"""Every character's hand round the salt, the camera and the relic (docs/plans/tasks-v2.md section 5.1).

As build_rigged_hand.py finds the lighter's grips, with its own code: the whole hand's skin is posed as the
game skins it and kept out of the thing, each finger's pad is on its spot, and the wrist is nearly straight
with the forearm where the body will have it. Made on the right hand; the body mirrors it into the left.

Run: HAUNTED_ROOT=<checkout with assets-src> blender -b --factory-startup -t 2 --python-exit-code 1
     -P tools/art/blender/build_thing_grips.py -- <character id> [preview folder [one of the things]]
Writes the grips "salt", "camera", "relic", "glass" (the palm flat on the mirror), "keys" (a hand over a
keyboard, the first finger's pad on a key), "point" (the first finger out, the others curled) and "windingKey" (the clock's key pinched by its handle) into engine/Assets/Resources/Things/body_<id>.json, after
body_grips.py wrote the others. The things' sizes are Grasp.cs's.
"""
import os

HERE = os.path.abspath(os.path.join(os.path.dirname(__file__), "../../.."))
_text = open(os.path.join(HERE, "tools/art/blender/build_rigged_hand.py"), encoding="utf-8").read()


def part(a, b):
    exec(compile(_text[_text.index(a):_text.index(b)], "build_rigged_hand.py", "exec"), globals())


part("import json", "# The lighter at the size")
SQUEEZE = 0.0006
part("def clean(n)", "# ---------------------------------------------------------------- the lighter, as distances")
part("def box(p", "R0 = 0.0022")
part("def depth_cost", "FOREARM = unit")
part("def outside", "def hold_cost")
part("def search", "# The start: the hand")


# The thing in Unity (x right, y up, z ahead) is here x = -X, y = -Z, z = Y. A right hand comes to it from its
# right, here from -x; ahead is -y.
def salt(p):
    return np.maximum(np.hypot(p[:, 0], p[:, 1]) - 0.034, np.abs(p[:, 2]) - 0.045)


def camera(p):
    d = box(p, (-0.062, -0.026, -0.04), (0.062, 0.026, 0.04), 0.004)
    # The lens and its bellows stand out in front, and no finger is before them.
    lens = np.maximum(np.hypot(p[:, 0], p[:, 2]) - 0.024, np.abs(p[:, 1] + 0.05) - 0.026)
    return np.minimum(d, lens)


def relic(p):
    return box(p, (-0.045,) * 3, (0.045,) * 3, 0.003)


def glass(p):
    """A pane the palm lies flat on (the mirror task): solid from y 0 on, its middle under the palm's."""
    return p[:, 1]


def keys(p):
    """A keyboard: solid under z 0, the first finger's pad on it."""
    return p[:, 2]


def rod(p, r, y0, y1):
    """A round rod along y, from y0 to y1, of radius r."""
    return np.maximum(np.hypot(p[:, 0], p[:, 2]) - r, np.maximum(y0 - p[:, 1], p[:, 1] - y1))


def winding_key(p):
    """The clock's winding key (build_winding_key.py), about its handle's middle: the flat handle lying level, its
    lobes across, the shaft running ahead (-y) into the clock."""
    plate = box(p, (-0.023, -0.0105, -0.0017), (0.023, 0.0105, 0.0017), 0.0011)
    return np.minimum.reduce([plate, rod(p, 0.0042, -0.0145, 0.0), rod(p, 0.0055, -0.0205, -0.0145), rod(p, 0.0032, -0.0665, -0.0205)])


def plug(p):
    """A switchboard cord plug (build_switchboard_parts.py), about its handle's middle: the tip ahead (-y), the bakelite
    handle round it, the cord's spring behind and the cord hanging down from there."""
    return np.minimum.reduce([rod(p, 0.0102, -0.029, 0.029), rod(p, 0.0072, -0.0335, -0.029), rod(p, 0.0041, -0.0555, -0.0335),
                              rod(p, 0.0031, -0.0711, -0.0555), rod(p, 0.0046, 0.029, 0.05),
                              np.maximum(np.hypot(p[:, 0], p[:, 1] - 0.056) - 0.0035, np.maximum(p[:, 2] - 0.002, -0.14 - p[:, 2]))])


def notes(p):
    """The operator's notes, a stiff card stood upright across the view, pinched near its left edge: the card runs on to
    the right (+x) and up and down from the pinch, its faces toward you (+y) and away."""
    return box(p, (-0.012, -0.0008, -0.065), (0.083, 0.0008, 0.065), 0.0004)


# Every handle the batch-one chores give the hand (bucket bail, pump lever, hammer shaft, coal scuttle's bail, the
# furnace door's bar, the valve wheel's rim) is a round bar this thick, so one fist fits them all.
HANDLE_R = 0.0135


def handle(p):
    """A round bar standing up the thing's y (Blender z), HANDLE_R thick, the fist round its middle."""
    return np.maximum(np.hypot(p[:, 0], p[:, 1]) - HANDLE_R, np.abs(p[:, 2]) - 0.07)


def nail(p):
    """A wire nail standing point down (Blender -z), pinched just under its head: the head a thin disc at z 0.004."""
    shank = np.maximum(np.hypot(p[:, 0], p[:, 1]) - 0.0017, np.maximum(-0.062 - p[:, 2], p[:, 2] - 0.004))
    head = np.maximum(np.hypot(p[:, 0], p[:, 1]) - 0.0042, np.abs(p[:, 2] - 0.0048) - 0.0008)
    return np.minimum(shank, head)


r = 0.034
h = HANDLE_R
THINGS = {
    # spots: where each finger's pad lies and how much it matters; at: where the palm's middle lies; aim_k: how much the
    # forearm's aim matters (1 if not given).
    "salt": dict(d=salt, forearm=(-0.22, 0.94, -0.2), fingers=(0.3, -0.95, 0.1), palm=(0.95, 0.3, 0), at=(-r, 0.005, -0.002), spots={
        "Index": ((r * 0.62, -r * 0.79, 0.026), 1), "Middle": ((r * 0.72, -r * 0.7, 0.006), 1), "Ring": ((r * 0.66, -r * 0.75, -0.013), 1),
        "Pinky": ((r * 0.42, -r * 0.9, -0.03), 0.7), "Thumb": ((r * 0.35, r * 0.93, 0.02), 1)}),
    "camera": dict(d=camera, forearm=(-0.36, 0.3, -0.88), fingers=(0.35, -0.48, 0.8), palm=(0.8, 0.5, 0.2), at=(-0.062, 0.004, -0.012), spots={
        "Index": ((-0.036, -0.003, 0.04), 1), "Middle": ((-0.036, -0.026, 0.016), 1), "Ring": ((-0.037, -0.026, -0.003), 1),
        "Pinky": ((-0.042, -0.026, -0.021), 0.8), "Thumb": ((-0.036, 0.026, 0.012), 1)}),
    "relic": dict(d=relic, forearm=(-0.12, 0.98, -0.08), fingers=(0.03, -1, 0.0), palm=(0, 0, 1), at=(0.0, 0.012, -0.045), spots={
        "Index": ((-0.023, -0.04, -0.045), 1), "Middle": ((-0.002, -0.045, -0.04), 1), "Ring": ((0.018, -0.044, -0.041), 1),
        "Pinky": ((0.036, -0.03, -0.044), 0.8), "Thumb": ((-0.045, 0.0, -0.022), 1)}),
    "glass": dict(d=glass, forearm=(-0.1, 0.45, -0.89), fingers=(0, 0, 1), palm=(0, -1, 0), at=(0, 0.001, 0), spots={}),
    # The other fingers are curled a little over the keys next to it, and touch nothing (free).
    "keys": dict(d=keys, forearm=(-0.08, 0.96, 0.22), fingers=(0.04, -0.95, -0.28), palm=(0.05, 0.2, -0.95), at=(-0.012, 0.085, 0.042), free=("Middle", "Ring", "Pinky", "Thumb"), spots={
        "Index": ((0, 0, 0), 2), "Middle": ((-0.024, 0.0, 0.017), 0.6), "Ring": ((-0.046, 0.01, 0.018), 0.6), "Pinky": ((-0.066, 0.032, 0.017), 0.5), "Thumb": ((0.03, 0.06, 0.016), 0.5)}),
    # The first finger pointing, its pad on a flat face (the clock's minute hand), the finger tipped into it; the
    # others curled into the palm and the thumb tucked against the middle finger, touching nothing.
    "point": dict(d=keys, forearm=(-0.05, 0.8, 0.6), fingers=(0.02, -0.7, -0.7), palm=(0.05, 0.6, -0.8), at=(-0.003, 0.051, 0.079), free=("Middle", "Ring", "Pinky", "Thumb"), spots={
        "Index": ((0, 0, 0), 2), "Middle": ((-0.02, 0.066, 0.06), 1), "Ring": ((-0.037, 0.068, 0.062), 1), "Pinky": ((-0.052, 0.07, 0.066), 0.8), "Thumb": ((0.012, 0.055, 0.045), 0.8)}),
    # The winding key pinched by its handle's near lobe as you shake a hand: the thumb's pad on top, the first finger
    # under it, the palm on the lobe's side facing it and the other three fingers curled below, touching nothing.
    # The forearm comes from the body, about 25 degrees off the key's axis (a little below it, on the hand's own side),
    # so turning the key half a turn turns the forearm about its own length: the elbow stays put, the wrist takes the rest.
    # (Blender's view of this is the game's mirrored: the game's left hand is this right one.)
    "windingKey": dict(d=winding_key, forearm=(-0.25, 0.88, -0.4), fingers=(0.3, -0.85, 0.4), palm=(0.95, 0.28, -0.13), at=(-0.022, 0.03, -0.012), aim_k=5, free=("Middle", "Ring", "Pinky"), spots={
        "Thumb": ((-0.008, 0.006, 0.0017), 1.5), "Index": ((-0.008, -0.002, -0.0017), 1.5),
        "Middle": ((-0.02, 0.026, -0.02), 1.5), "Ring": ((-0.022, 0.03, -0.031), 1.5), "Pinky": ((-0.024, 0.034, -0.041), 1.2)}),
    # A cord plug held as an operator held one, like a pen: the thumb's pad on top of the handle near its front, the first
    # finger under it and the middle finger under its back half; ring and little finger curled clear of the cord, which
    # hangs down behind the hand. The forearm comes from behind, a little below and on the hand's own side.
    "plug": dict(d=plug, forearm=(-0.3, 0.93, 0.15), fingers=(0.3, -0.85, 0.4), palm=(0.95, 0.28, -0.13), at=(-0.028, 0.028, -0.014), aim_k=3, free=("Ring", "Pinky"), spots={
        "Thumb": ((-0.004, -0.014, 0.0114), 1.5), "Index": ((-0.003, -0.018, -0.0114), 1.5), "Middle": ((0.003, 0.0, -0.011), 1.2),
        "Ring": ((-0.014, 0.018, -0.03), 1), "Pinky": ((-0.018, 0.028, -0.04), 0.8)}),
    # The notes pinched by their left edge between the thumb (on the face toward you) and the first finger behind; the
    # other fingers curl behind the card, clear of it. The forearm comes from below, behind and the hand's own side.
    "notes": dict(d=notes, forearm=(-0.3, 0.55, -0.78), fingers=(0.35, -0.2, 0.9), palm=(0.9, 0.2, -0.35), at=(-0.03, 0.02, -0.03), aim_k=2, free=("Middle", "Ring", "Pinky"), spots={
        "Thumb": ((0.002, 0.0008, 0.004), 1.5), "Index": ((0.002, -0.0008, 0.0), 1.5), "Middle": ((-0.008, -0.012, -0.022), 1),
        "Ring": ((-0.014, -0.006, -0.035), 0.8), "Pinky": ((-0.018, 0.0, -0.045), 0.6)}),
    # A fist round a bar (a bucket's bail, a pump's lever, a hammer's shaft, the valve wheel's rim), as round the salt but
    # closed: the fingers' pads come round the far side of the bar, side by side, the thumb over them from the other side.
    # The forearm comes straight from behind the knuckles' line, so the wrist is straight whatever the bar is turned to.
    "handle": dict(d=handle, forearm=(-0.25, 0.95, -0.15), fingers=(0.3, -0.95, 0.05), palm=(0.95, 0.3, 0), at=(-h - 0.006, 0.004, -0.004), spots={
        "Index": ((h * 0.55, -h * 0.84, 0.022), 1), "Middle": ((h * 0.62, -h * 0.79, 0.002), 1), "Ring": ((h * 0.55, -h * 0.84, -0.017), 1),
        "Pinky": ((h * 0.3, -h * 0.95, -0.033), 0.8), "Thumb": ((h * 0.45, h * 0.89, 0.016), 1)}),
    # A nail pinched just under its head between the thumb's pad and the first finger's, point down, as you set one in
    # wood; the other three fingers curl into the palm above the wood, touching nothing. The forearm comes from behind,
    # above and the hand's own side, so the hand is over the nail and the wrist straight.
    "nail": dict(d=nail, forearm=(-0.3, 0.75, 0.6), fingers=(0.25, -0.55, -0.8), palm=(0.9, 0.35, -0.2), at=(-0.024, 0.022, 0.02), aim_k=3, free=("Middle", "Ring", "Pinky"), spots={
        "Thumb": ((0.0, 0.0019, -0.002), 1.5), "Index": ((0.0, -0.0019, -0.002), 1.5),
        "Middle": ((-0.016, 0.004, 0.024), 1), "Ring": ((-0.022, 0.012, 0.03), 1), "Pinky": ((-0.026, 0.02, 0.036), 0.8)}),
}
if len(args) > 2:
    THINGS = {n: THINGS[n] for n in args[2].split(",")}
# The middle of the palm's skin.
_hand = wts[:, IDX["RightHand"]] > 0.6
_k = (rest - HEAD["RightHand"]) @ fdir / np.linalg.norm(HEAD["RightHandMiddle1"] - HEAD["RightHand"])
_on = _hand & (_k > 0.45) & (_k < 0.95)
_depth = rest @ pal
PALM = rest[_on & (_depth > np.quantile(_depth[_on], 0.7))].mean(0)

# On a pane every pad lies where the hand's own length puts it, the fingers a little apart.
for _f, _k, _out in (("Index", 1, -0.004), ("Middle", 1, 0), ("Ring", 1, 0.004), ("Pinky", 0.8, 0.009), ("Thumb", 0.5, -0.006)):
    _p = PAD[_f] - PALM
    if "glass" in THINGS:
        THINGS["glass"]["spots"][_f] = (np.array([_p @ across + _out * np.sign((PAD["Pinky"] - PAD["Index"]) @ across), 0, _p @ fdir]), _k)


def natural(q):
    """Fingers bend joint by joint and next to each other, the wrist nearly straight; the thumb near its rest."""
    c = 0
    for i in range(4):
        a = q[2 + 4 * i:6 + 4 * i] / RAD
        c += ((a[2] - a[1] * 0.55) / 12) ** 2 + (a[3] / 6) ** 2 * 0.6
        if i:
            b = q[4 * i - 2:4 * i + 2] / RAD
            c += ((a[:2] - b[:2]) ** 2).sum() / 18 ** 2
    c += (q[0] / RAD / 3) ** 2 + (q[1] / RAD / 8) ** 2
    return c + ((q[18:21] / RAD / 24) ** 2).sum() + ((q[21:23] / RAD - 18) ** 2).sum() / 25 ** 2


def finds(t):
    aim_to = unit(np.array(t["forearm"], float))
    palm_at, to_palm = np.array(t["at"], float), unit(np.array(t["palm"], float))

    def cost(x):
        rt, q = x[:6], x[6:]
        over = outside(q)
        q = np.clip(q, LOW, HIGH)
        G = pose(rt, q)
        v = skin(G, near)
        c = depth_cost(t["d"](v)) + over + self_cost(G) + natural(q) * 1.2
        for f, (spot, k) in t["spots"].items():
            p = at(G, IDX[f"RightHand{f}3"], PAD[f])
            c += k * ((p - spot) ** 2).sum() * 1e6 * 0.22
            if f not in t.get("free", ()):
                c += k * (abs(t["d"](p[None])[0]) * 1000) ** 2 * 0.9
        p = at(G, 1, PALM)
        c += ((p - palm_at) ** 2).sum() * 1e6 * (0.02 if "free" in t else 0.06) + (0 if "free" in t else 1) * (max(0, t["d"](p[None])[0] - 0.004) * 1000) ** 2 * 0.15
        aim = math.degrees(math.acos(np.clip(unit(at(G, 0, heads[0]) - at(G, 0, tails[0])) @ aim_to, -1, 1)))
        return c + (aim / 7) ** 2 * t.get("aim_k", 1)

    f1 = unit(np.array(t["fingers"], float))
    p1 = unit(to_palm - f1 * (to_palm @ f1))
    global BASE
    BASE = np.array([f1, p1, np.cross(f1, p1)]).T @ np.array([fdir, pal, np.cross(fdir, pal)])
    q0 = np.array([0, 0] + ([45, 50, 28, 0] if t["d"] not in (relic, glass, keys) else ([12, 12, 8, 0] if t["d"] is not keys else [18, 32, 18, 0])) * 4 + [0, 0, 0, 20, 20], float) * RAD
    wrist = palm_at - p1 * 0.02 - f1 * np.linalg.norm(HEAD["RightHandMiddle1"] - HEAD["RightHand"]) * 0.7
    x0 = np.r_[0, 0, 0, wrist, q0]
    sigma = np.r_[[0.25] * 3, [0.012] * 3, (HIGH - LOW) * 0.12]
    best = None
    for attempt in range(int(os.environ.get("GRIP_TRIES", 3))):
        c, x = search(cost, x0, sigma, 380, 26)
        c, x = search(cost, x, sigma * 0.25, 240, 22)
        if best is None or c < best[0]:
            best = (c, x)
    return best[0], best[1][:6], np.clip(best[1][6:], LOW, HIGH)


BONE = {n: np.array(rig.matrix_world @ rig.data.bones[real[n]].matrix_local) for n in NAMES}
# glTF's axes: y up.
YUP = np.array([[1, 0, 0, 0], [0, 0, 1, 0], [0, -1, 0, 0], [0, 0, 0, 1.0]])


def quat(M):
    R = M[:3, :3] / np.cbrt(np.linalg.det(M[:3, :3]))
    q = Matrix(R.tolist()).to_quaternion()
    return [round(float(c), 6) for c in (q.x, q.y, q.z, q.w)]


def as_game(name, G):
    place = [G[i] @ BONE[n] for i, n in enumerate(NAMES)]
    hand = np.linalg.inv(YUP @ place[1])
    s = float(np.cbrt(np.linalg.det(hand[:3, :3])))
    bones = [{"name": n, "r": quat(np.linalg.inv(place[PARENT[i]]) @ place[i])} for i, n in enumerate(NAMES) if i >= 1]
    return {"name": name, "perM": round(s, 4), "at": [round(float(c), 5) for c in hand[:3, 3]], "turn": quat(hand), "bones": bones}


out, poses = [], {}
for name, t in THINGS.items():
    c, rt, q = finds(t)
    G = pose(rt, q)
    poses[name] = G
    v = skin(G, near)
    d = t["d"](v)
    off = ", ".join(f"{f} {t['d'](at(G, IDX[f'RightHand{f}3'], PAD[f])[None])[0] * 1000:+.1f}" for f in DIGITS)
    palm_off = t["d"](at(G, 1, PALM)[None])[0] * 1000
    fore = unit(at(G, 0, heads[0]) - at(G, 0, tails[0]))
    aim_off = math.degrees(math.acos(np.clip(fore @ unit(np.array(t["forearm"], float)), -1, 1)))
    print(f"{WHO}: GRIP {name}: cost {c:.1f}, deepest {max(0, -d.min()) * 1000:.2f} mm, {int((d < -0.001).sum())} of {len(d)} skin points over 1 mm in; pads off {off}; palm off {palm_off:+.1f}; forearm ({fore[0]:+.2f} {fore[1]:+.2f} {fore[2]:+.2f}), {aim_off:.0f} deg off its aim; wrist {q[0] / RAD:.0f} {q[1] / RAD:.0f}", flush=True)
    out.append(as_game(name, G))
path = os.path.join(OUT, f"body_{WHO}.json")
have = json.load(open(path))["grips"]
with open(path, "w", newline="\n") as f:
    json.dump({"grips": [g for g in have if g["name"] not in THINGS] + out}, f, separators=(",", ":"))

if PREVIEW:
    os.makedirs(PREVIEW, exist_ok=True)
    sc = bpy.context.scene
    mats = {}
    for n, c in (("skin", (0.5, 0.32, 0.24, 1)), ("thing", (0.08, 0.1, 0.14, 1))):
        m = mats[n] = bpy.data.materials.new(n)
        m.use_nodes = True
        m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = c
    for ob in bpy.data.objects:
        ob.hide_render = ob not in kept
    sc.world = bpy.data.worlds.new("w")
    sc.world.use_nodes = True
    sc.world.node_tree.nodes["Background"].inputs[0].default_value = (0.35, 0.35, 0.38, 1)
    sun = bpy.data.objects.new("s", bpy.data.lights.new("s", "SUN"))
    sun.data.energy = 2.5
    sun.rotation_euler = (math.radians(40), 0, math.radians(30))
    sc.collection.objects.link(sun)
    sc.render.engine = "BLENDER_EEVEE"
    sc.render.resolution_x = sc.render.resolution_y = 420
    cam = bpy.data.objects.new("c", bpy.data.cameras.new("c"))
    sc.collection.objects.link(cam)
    cam.data.lens, cam.data.clip_start = 55, 0.01
    sc.camera = cam
    for ob in kept:
        ob.modifiers.clear()
        ob.parent = None
        ob.matrix_world = Matrix.Identity(4)
        ob.data.materials.clear()
        ob.data.materials.append(mats["skin"])
    everything = np.ones(len(rest), bool)
    for name, G in poses.items():
        v = skin(G, everything)
        start = 0
        for ob, part_rest in zip(kept, REST):
            ob.data.vertices.foreach_set("co", v[start:start + len(part_rest)].ravel())
            ob.data.update()
            start += len(part_rest)
        if name == "salt":
            bpy.ops.mesh.primitive_cylinder_add(radius=r, depth=0.09, vertices=64)
            things = [bpy.context.object]
        elif name == "handle":
            bpy.ops.mesh.primitive_cylinder_add(radius=HANDLE_R, depth=0.14, vertices=48)
            things = [bpy.context.object]
        elif name == "nail":
            bpy.ops.mesh.primitive_cylinder_add(radius=0.0017, depth=0.066, vertices=16, location=(0, 0, -0.029))
            things = [bpy.context.object]
            bpy.ops.mesh.primitive_cylinder_add(radius=0.0042, depth=0.0016, vertices=24, location=(0, 0, 0.0048))
            things.append(bpy.context.object)
        else:
            bpy.ops.mesh.primitive_cube_add(size=1)
            things = [bpy.context.object]
            things[0].scale = (0.046, 0.021, 0.0034) if name == "windingKey" else (0.124, 0.052, 0.08) if name == "camera" else (0.3, 0.004, 0.34) if name == "glass" else (0.3, 0.3, 0.004) if name in ("keys", "point") else (0.09,) * 3
            if name == "glass":
                things[0].location.y = -0.002
            if name in ("keys", "point"):
                things[0].location.z = -0.002
            if name == "plug":
                things[0].scale = (0.0204, 0.058, 0.0204)
                bpy.ops.mesh.primitive_cylinder_add(radius=0.0041, depth=0.042, rotation=(math.pi / 2, 0, 0), location=(0, -0.05, 0))
                things.append(bpy.context.object)
                bpy.ops.mesh.primitive_cylinder_add(radius=0.0035, depth=0.14, location=(0, 0.056, -0.07))
                things.append(bpy.context.object)
            if name == "notes":
                things[0].scale = (0.095, 0.0016, 0.13)
                things[0].location.x = 0.0355
            if name == "windingKey":
                bpy.ops.mesh.primitive_cylinder_add(radius=0.0032, depth=0.0665, rotation=(math.pi / 2, 0, 0), location=(0, -0.0665 / 2, 0))
                things.append(bpy.context.object)
                bpy.ops.mesh.primitive_cylinder_add(radius=0.0055, depth=0.006, rotation=(math.pi / 2, 0, 0), location=(0, -0.0175, 0))
                things.append(bpy.context.object)
            if name == "camera":
                bpy.ops.mesh.primitive_cylinder_add(radius=0.022, depth=0.05, rotation=(math.pi / 2, 0, 0), location=(0, -0.05, 0))
                things.append(bpy.context.object)
        for o in things:
            o.data.materials.append(mats["thing"])
        for view, off in (("front", (-0.1, -0.5, 0.12)), ("side", (-0.5, -0.06, 0.1)), ("other", (0.45, -0.2, 0.1)), ("back", (-0.08, 0.5, 0.14))):
            cam.location = Vector(off)
            cam.rotation_euler = (-cam.location).to_track_quat("-Z", "Y").to_euler()
            sc.render.filepath = os.path.join(PREVIEW, f"{WHO}-{name}-{view}.png")
            bpy.ops.render.render(write_still=True)
        for o in things:
            bpy.data.objects.remove(o, do_unlink=True)
