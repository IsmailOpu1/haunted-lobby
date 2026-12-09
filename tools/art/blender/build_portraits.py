# Portraits that watch (tasks-v2 step 6, "Pictures that move or watch"): old oil portraits of three past guests, painted
# from the hotel's own people (assets-src/build/char-<id>.glb, made by build_character.py) in sombre period cloth, for
# the hotel's portrait frames (Poly Haven's fancy_picture_frame_02, CC0). Each sitter is rendered with the eyes to the
# left, ahead and to the right, and with the head turned left and right; then painted over (a Kuwahara filter),
# yellowed with varnish and laid into the frame's own canvas texture where its painting was, so the canvas's edge and
# cracks stay and the frame's UVs need no change. Also: the empty canvas (the lunge leaves it bare) and the lunging
# face alone, with its own alpha, for the picture that leaps out.
# Run (headless):
#   blender --background --factory-startup --python-exit-code 1 --python tools/art/blender/build_portraits.py
# Writes engine/Assets/Resources/Things/Portraits/<sitter>_<frame>.jpg (1024 x 1024), empty.jpg and <sitter>_lunge.png.
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "../../.."))
# The sources (assets-src is not in git): this checkout's, or another's (HAUNTED_ASSETS, e.g. from a worktree).
ASSETS = os.environ.get("HAUNTED_ASSETS", ROOT)
SRC = os.path.join(ASSETS, "assets-src/build")
CANVAS = os.path.join(ASSETS, "assets-src/models/fancy_picture_frame_02/textures/fancy_picture_frame_02_canvas_diff_2k.jpg")
OUT = os.path.join(ROOT, "engine/Assets/Resources/Things/Portraits")
TMP = os.environ.get("PORTRAIT_TMP", "E:/HauntedLobby/test/s6/portraits")
# The sitters: which of the hotel's people sat for each (characters.ts ids), their clothes' colour and their backdrop.
SITTERS = {
    "gentleman": ("priest", (0.03, 0.026, 0.024), (0.07, 0.055, 0.035), (0.62, 0.6, 0.58), False),
    "lady": ("journalist", (0.05, 0.02, 0.025), (0.045, 0.05, 0.04), None, True),
    "widow": ("caretaker", (0.018, 0.018, 0.02), (0.06, 0.045, 0.04), (0.35, 0.3, 0.28), True),
}
# The painted area of the canvas texture (pixels of the 2048 texture from its top-left: left, top, right, bottom).
INNER = (282, 84, 1756, 2006)
SIZE = 1024
RENDER_W, RENDER_H = 1095, 1441
EYE_DEG, HEAD_DEG = 24, 30
# Frames: name -> (eyes' turn, head's turn), degrees, positive to the sitter's left (the picture's right as you face it).
FRAMES = {"eyes_l": (-EYE_DEG, 0), "eyes_c": (0, 0), "eyes_r": (EYE_DEG, 0), "turn_l": (-8, -HEAD_DEG), "turn_r": (8, HEAD_DEG)}


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    sc.render.resolution_x, sc.render.resolution_y = RENDER_W, RENDER_H
    sc.render.image_settings.file_format = "PNG"
    sc.view_settings.view_transform = "Standard"
    sc.world = bpy.data.worlds.new("w")
    sc.world.color = (0.004, 0.0035, 0.003)


def load(char, cloth, hair):
    bpy.ops.import_scene.gltf(filepath=os.path.join(SRC, f"char-{char}.glb"))
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    people = []
    for o in list(bpy.data.objects):
        if o.type in ("CAMERA", "LIGHT"):
            bpy.data.objects.remove(o)
        elif o.type == "MESH":
            n = o.name.lower()
            # Only the person, from the chest up: no accessories, legs or the import's helpers.
            if not o.name.startswith("Ch") or any(k in n for k in ("pants", "shoes", "heels", "belt", "boots")):
                bpy.data.objects.remove(o)
            else:
                people.append(o)
    # Each sitter's own years: greyed hair (a mix toward the grey given).
    for o in people:
        if hair and "hair" in o.name.lower():
            for i, m in enumerate(o.data.materials):
                if m is None or not m.use_nodes:
                    continue
                m = m.copy()
                o.data.materials[i] = m
                b = next((x for x in m.node_tree.nodes if x.type == "BSDF_PRINCIPLED"), None)
                link = b.inputs["Base Color"].links[0] if b and b.inputs["Base Color"].links else None
                if link is None:
                    continue
                mix = m.node_tree.nodes.new("ShaderNodeMix")
                mix.data_type = "RGBA"
                mix.blend_type = "MIX"
                mix.inputs["Factor"].default_value = 0.7
                mix.inputs["B"].default_value = (*hair, 1)
                m.node_tree.links.new(link.from_socket, mix.inputs["A"])
                m.node_tree.links.new(mix.outputs["Result"], b.inputs["Base Color"])
    # Period cloth: every garment (not skin, hair or lashes) gets its own dark, matte copy of the material.
    for o in people:
        if any(k in o.name.lower() for k in ("body", "hair", "eyelash")):
            continue
        for i, m in enumerate(o.data.materials):
            if m is None or not m.use_nodes:
                continue
            m = m.copy()
            o.data.materials[i] = m
            b = next((x for x in m.node_tree.nodes if x.type == "BSDF_PRINCIPLED"), None)
            if b is None:
                continue
            for l in list(b.inputs["Base Color"].links):
                m.node_tree.links.remove(l)
            b.inputs["Base Color"].default_value = (*cloth, 1)
            b.inputs["Roughness"].default_value = 0.8
    for b in arm.pose.bones:
        b.rotation_mode = "XYZ"
    # Arms down at the sides from the bind pose's T.
    for side in ("Left", "Right"):
        arm.pose.bones[f"mixamorig:{side}Arm"].rotation_euler = (math.radians(84), 0, 0)
    return arm, people


def posed(arm, people, head_deg):
    """The people as they stand posed now, baked into world-space meshes (the armature only moves vertices)."""
    arm.pose.bones["mixamorig:Head"].rotation_euler = (0, math.radians(head_deg * 0.7), 0)
    arm.pose.bones["mixamorig:Neck"].rotation_euler = (0, math.radians(head_deg * 0.3), 0)
    bpy.context.view_layer.update()
    dg = bpy.context.evaluated_depsgraph_get()
    made = {}
    for o in people:
        me = bpy.data.meshes.new_from_object(o.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
        me.transform(o.matrix_world)
        c = bpy.data.objects.new(o.name + "_posed", me)
        bpy.context.scene.collection.objects.link(c)
        made[o.name] = c
        o.hide_render = True
    return made


def eye_islands(body, head):
    """The two eyeballs: small round islands of the body mesh in front of the head."""
    bm = bmesh.new()
    bm.from_mesh(body.data)
    bm.verts.ensure_lookup_table()
    seen, islands = set(), []
    for v in bm.verts:
        if v.index in seen:
            continue
        stack, part = [v], []
        seen.add(v.index)
        while stack:
            x = stack.pop()
            part.append(x.index)
            for e in x.link_edges:
                y = e.other_vert(x)
                if y.index not in seen:
                    seen.add(y.index)
                    stack.append(y)
        islands.append(part)
    co = np.array([v.co[:] for v in bm.verts])
    bm.free()
    found = []
    for part in islands:
        p = co[part]
        size = p.max(0) - p.min(0)
        c = p.mean(0)
        if len(part) >= 20 and 0.012 < size.max() < 0.045 and (c - np.array(head[:])).__abs__().max() < 0.2 and c[2] > head[2]:
            found.append((len(part), c[0], part))
    found.sort(reverse=True)
    eyes = sorted(found[:2], key=lambda f: f[1])
    print("eyes:", [(n, round(x, 3)) for n, x, _ in eyes], "of", len(found), "small islands near the head")
    return [np.array(p) for _, _, p in eyes]


def dress(parts, head, cloth):
    """A high-necked gown with long sleeves over whatever they wear: their own clothes and arms below the collar,
    welded at the seams and inflated a little, in one dark cloth."""
    m = bpy.data.materials.new("gown")
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*cloth, 1)
    b.inputs["Roughness"].default_value = 0.85
    b.inputs["Sheen Weight"].default_value = 0.4
    collar = head.z - 0.035
    for o in parts:
        me = o.data.copy()
        g = bpy.data.objects.new(o.name + "_gown", me)
        bpy.context.scene.collection.objects.link(g)
        bm = bmesh.new()
        bm.from_mesh(me)
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0008)
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z > collar], context="VERTS")
        bm.normal_update()
        grow = 0.014 if "body" in o.name.lower() else 0.006
        for v in bm.verts:
            v.co += v.normal * grow
        for f in bm.faces:
            f.smooth = True
        bm.to_mesh(me)
        bm.free()
        me.materials.clear()
        me.materials.append(m)
        o.hide_render = True
        g.modifiers.new("smooth", "CORRECTIVE_SMOOTH").iterations = 6


def turn_eyes(body, eyes, deg, widen=1.0):
    co = np.zeros(len(body.data.vertices) * 3)
    body.data.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3)
    a = math.radians(deg)
    rot = np.array([[math.cos(a), -math.sin(a), 0], [math.sin(a), math.cos(a), 0], [0, 0, 1]])
    for part in eyes:
        c = co[part].mean(0)
        co[part] = (co[part] - c) @ rot.T * widen + c
    body.data.vertices.foreach_set("co", co.ravel())
    body.data.update()


def stage(head, backdrop, lunge=False):
    sc = bpy.context.scene
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    sc.collection.objects.link(cam)
    cam.data.type = "ORTHO"
    centre = head + Vector((0, 0, -0.02 if lunge else -0.17))
    cam.data.ortho_scale = 0.36 if lunge else 0.72
    cam.location = centre + Vector((0, -3, 0))
    cam.rotation_euler = (math.radians(90), 0, 0)
    sc.camera = cam
    # A painter's light: high on the sitter's right (your left), a dim fill, and a glow on the backdrop behind the head.
    key = bpy.data.objects.new("key", bpy.data.lights.new("key", "AREA"))
    key.data.energy, key.data.size = 160, 1.2
    key.location = head + Vector((-1.3, -1.6, 1.1))
    key.rotation_euler = (Vector((0, 0, 0)) - (key.location - head)).to_track_quat("-Z", "Y").to_euler()
    fill = bpy.data.objects.new("fill", bpy.data.lights.new("fill", "AREA"))
    fill.data.energy, fill.data.size = 25, 2
    fill.location = head + Vector((1.6, -1.8, 0.1))
    fill.rotation_euler = (Vector((0, 0, 0)) - (fill.location - head)).to_track_quat("-Z", "Y").to_euler()
    for l in (key, fill):
        sc.collection.objects.link(l)
    if lunge:
        sc.render.film_transparent = True
        sc.render.resolution_x, sc.render.resolution_y = 512, 640
        return
    sc.render.film_transparent = False
    bpy.ops.mesh.primitive_plane_add(size=4, location=head + Vector((0, 0.9, -0.3)), rotation=(math.radians(90), 0, 0))
    wall = bpy.context.active_object
    m = bpy.data.materials.new("backdrop")
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*backdrop, 1)
    b.inputs["Roughness"].default_value = 1
    wall.data.materials.append(m)
    glow = bpy.data.objects.new("glow", bpy.data.lights.new("glow", "SPOT"))
    glow.data.energy, glow.data.spot_size, glow.data.spot_blend = 40, math.radians(50), 1
    glow.location = head + Vector((0.2, 0.1, 0.1))
    glow.rotation_euler = (math.radians(-90), 0, 0)
    sc.collection.objects.link(glow)


def lunge_fade(h, w):
    """The lunging face fades out below the collar and at the sides: no hard edge to the picture (top row first)."""
    y = np.linspace(0, 1, h)[:, None]
    x = np.linspace(0, 1, w)[None, :]
    down = np.clip((1 - y) / 0.4, 0, 1) ** 1.5
    side = np.clip(np.minimum(x, 1 - x) / 0.12, 0, 1)
    return (down * side)[..., None]


def render(path):
    bpy.context.scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(path)
    w, h = img.size
    px = np.array(img.pixels[:]).reshape(h, w, 4)[::-1]  # top row first
    bpy.data.images.remove(img)
    return px


def kuwahara(rgb, r):
    """A painter's strokes: each pixel takes the mean of the calmest of its four neighbouring squares."""
    h, w, _ = rgb.shape
    lum = rgb @ np.array([0.299, 0.587, 0.114])
    pad = lambda a: np.pad(a, ((r + 1, r + 1), (r + 1, r + 1)) + ((0, 0),) * (a.ndim - 2), mode="edge")
    def box(a):
        s = pad(a).cumsum(0).cumsum(1)
        return s
    S, S2, C = box(lum), box(lum * lum), box(rgb)
    best_var = np.full((h, w), np.inf)
    out = np.zeros_like(rgb)
    n = (r + 1) ** 2
    ys, xs = np.mgrid[0:h, 0:w]
    ys, xs = ys + r + 1, xs + r + 1
    for dy, dx in ((-r, -r), (-r, 0), (0, -r), (0, 0)):
        y0, x0, y1, x1 = ys + dy - 1, xs + dx - 1, ys + dy + r, xs + dx + r
        def sum_(s):
            return s[y1, x1] - s[y0, x1] - s[y1, x0] + s[y0, x0]
        m = sum_(S) / n
        v = sum_(S2) / n - m * m
        c = sum_(C) / n
        take = v < best_var
        best_var = np.where(take, v, best_var)
        out[take] = c[take]
    return out


def varnish(rgb):
    """Old oil: strokes, a yellowed varnish, brown blacks and a darkened rim."""
    rgb = kuwahara(rgb, 5)
    rgb = kuwahara(rgb, 3)
    rgb = np.clip(rgb, 0, 1) ** 1.05
    rgb = rgb * np.array([1.0, 0.86, 0.62]) + np.array([0.035, 0.025, 0.012])
    h, w, _ = rgb.shape
    yy, xx = np.mgrid[0:h, 0:w]
    d = np.sqrt(((xx - w / 2) / (w / 2)) ** 2 + ((yy - h * 0.42) / (h / 2)) ** 2)
    rgb *= np.clip(1.1 - 0.45 * d ** 2, 0.45, 1)[..., None]
    return np.clip(rgb, 0, 1)


def resize(rgb, w, h):
    img = bpy.data.images.new("r", rgb.shape[1], rgb.shape[0], alpha=True)
    a = np.concatenate([rgb[::-1], np.ones(rgb.shape[:2] + (1,))], 2) if rgb.shape[2] == 3 else rgb[::-1]
    img.pixels.foreach_set(a.astype(np.float32).ravel())
    img.scale(w, h)
    out = np.array(img.pixels[:]).reshape(h, w, 4)[::-1]
    bpy.data.images.remove(img)
    return out


def save(px, path):
    h, w = px.shape[:2]
    img = bpy.data.images.new("s", w, h, alpha=True)
    img.pixels.foreach_set(px[::-1].astype(np.float32).ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def onto_canvas(painting, canvas):
    """The painting where the canvas texture's own was, keeping the canvas's weave and cracks (its fine detail)."""
    l, t, r, b = INNER
    out = canvas.copy()
    region = canvas[t:b, l:r, :3]
    # The weave and cracks of the plain sky at the old painting's top, tiled down the canvas (mirrored, so seamless).
    sky = region[30:290, 820:1340]
    soft = resize(resize(sky, sky.shape[1] // 6, sky.shape[0] // 6)[..., :3], sky.shape[1], sky.shape[0])[..., :3]
    weave = (sky - soft).mean(2, keepdims=True)
    weave = np.concatenate([weave, weave[::-1]] * ((b - t) // (2 * weave.shape[0]) + 1), 0)[: b - t]
    weave = np.concatenate([weave, weave[:, ::-1]] * ((r - l) // (2 * weave.shape[1]) + 1), 1)[:, : r - l]
    p = resize(painting, r - l, b - t)[..., :3]
    # Soften the join over a few pixels into the canvas's own edge.
    edge = 10
    yy, xx = np.mgrid[0:b - t, 0:r - l]
    k = np.clip(np.minimum.reduce([xx, yy, r - l - 1 - xx, b - t - 1 - yy]) / edge, 0, 1)[..., None]
    out[t:b, l:r, :3] = region * (1 - k) + np.clip(p + weave * 0.7, 0, 1) * k
    return resize(out[..., :3], SIZE, SIZE)


def main():
    os.makedirs(OUT, exist_ok=True)
    os.makedirs(TMP, exist_ok=True)
    reset()
    cimg = bpy.data.images.load(CANVAS)
    canvas = np.array(cimg.pixels[:]).reshape(cimg.size[1], cimg.size[0], 4)[::-1].copy()
    for name, (char, cloth, backdrop, hair, gown) in SITTERS.items():
        for frame, (eye, head) in list(FRAMES.items()) + [("lunge", (0, 0)), ("empty", (0, 0))]:
            if frame == "empty" and name != "gentleman":
                continue
            only = os.environ.get("PORTRAIT_ONLY")
            if only and f"{name}_{frame}" not in only.split(","):
                continue
            reset()
            arm, people = load(char, cloth, hair)
            made = posed(arm, people, head)
            body = next(o for n, o in made.items() if n.lower().endswith("_body"))
            hb = arm.pose.bones["mixamorig:Head"]
            hd = arm.matrix_world @ hb.head
            eyes = eye_islands(body, hd)
            if gown:
                dress([o for n, o in made.items() if not any(k in n.lower() for k in ("hair", "eyelash"))], hd, cloth)
                # The head and neck above the collar, again: the body itself is hidden under the gown.
                head = body.copy()
                head.data = body.data.copy()
                bpy.context.scene.collection.objects.link(head)
                head.hide_render = False
                hb_ = bmesh.new()
                hb_.from_mesh(head.data)
                bmesh.ops.delete(hb_, geom=[v for v in hb_.verts if v.co.z < hd.z - 0.06], context="VERTS")
                hb_.to_mesh(head.data)
                hb_.free()
            if len(eyes) == 2:
                turn_eyes(body, eyes, eye, 1.22 if frame == "lunge" else 1.0)
            face = hd + Vector((0, 0, 0.08))
            stage(face, backdrop, frame == "lunge")
            if frame == "empty":
                for o in made.values():
                    o.hide_render = True
            px = render(os.path.join(TMP, f"{name}_{frame}_raw.png"))
            if frame == "lunge":
                # Ghastly: drained of colour, cold and dim, darker round the eyes and edges.
                rgb = varnish(px[..., :3])
                grey = rgb.mean(2, keepdims=True)
                rgb = (grey * 0.75 + rgb * 0.25) * np.array([0.78, 0.82, 0.86])
                a = px[..., 3:4] * lunge_fade(*px.shape[:2])
                save(np.concatenate([rgb, a], 2), os.path.join(OUT, f"{name}_lunge.png"))
                continue
            done = onto_canvas(varnish(px[..., :3]), canvas)
            path = os.path.join(OUT, "empty.png" if frame == "empty" else f"{name}_{frame}.png")
            save(done, path)
            # The canvases as JPEG (a sixth of the size; they have no alpha).
            img = bpy.data.images.load(path)
            bpy.context.scene.render.image_settings.file_format = "JPEG"
            bpy.context.scene.render.image_settings.quality = 90
            img.save_render(path[:-4] + ".jpg")
            bpy.data.images.remove(img)
            os.remove(path)
            print("made", name, frame)


if __name__ == "__main__":
    main()
