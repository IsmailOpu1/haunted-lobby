"""The grips as the bodies use them (docs/plans/tasks-v2.md section 5.1): every character's hand round the
torch and round the lighter, with where the thing lies in the hand bone. Both were made on the right hand.

Run: python tools/art/body_grips.py <folder with torch_<id>.gltf, from build_held_hand.py HELD_GRIP>
Reads engine/Assets/Resources/Things/hand_<id>.glb and _grips.json; writes engine/Assets/Resources/Things/body_<id>.json.
"""
import json
import os
import re
import struct
import sys

import numpy as np

HERE = os.path.abspath(os.path.join(os.path.dirname(__file__), "../.."))
THINGS = os.path.join(HERE, "engine/Assets/Resources/Things")
WHO = ["detective", "nurse", "priest", "student", "mechanic", "caretaker", "journalist", "photographer"]


def clean(n):
    return re.sub(r"^mixamorig\d*:?", "", n)


def turn(q):
    x, y, z, w = q
    return np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)], [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)], [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])


def matrix(n):
    m = np.eye(4)
    if "matrix" in n:
        return np.array(n["matrix"]).reshape(4, 4).T
    m[:3, :3] = turn(n.get("rotation", [0, 0, 0, 1])) @ np.diag(n.get("scale", [1, 1, 1]))
    m[:3, 3] = n.get("translation", [0, 0, 0])
    return m


def load(path):
    b = open(path, "rb").read()
    return json.loads(b[20:20 + struct.unpack("<I", b[12:16])[0]]) if b[:4] == b"glTF" else json.loads(b)


def world(g, posed, name):
    """The bone's place in the thing's space (the thing lies at the origin)."""
    nodes = g["nodes"]
    parent = {c: i for i, n in enumerate(nodes) for c in n.get("children", [])}
    i = next(i for i, n in enumerate(nodes) if clean(n.get("name", "")) == name)
    m = np.eye(4)
    while i is not None:
        n = posed.get(clean(nodes[i].get("name", "")), nodes[i])
        m = matrix(n) @ m
        i = parent.get(i)
    return m


def quat(R):
    K = np.array([[R[0, 0] - R[1, 1] - R[2, 2], 0, 0, 0], [R[0, 1] + R[1, 0], R[1, 1] - R[0, 0] - R[2, 2], 0, 0], [R[0, 2] + R[2, 0], R[1, 2] + R[2, 1], R[2, 2] - R[0, 0] - R[1, 1], 0], [R[2, 1] - R[1, 2], R[0, 2] - R[2, 0], R[1, 0] - R[0, 1], R[0, 0] + R[1, 1] + R[2, 2]]]) / 3
    w, v = np.linalg.eigh(K)
    return v[:, np.argmax(w)]


def grip(name, g, posed, bones):
    hand = np.linalg.inv(world(g, posed, "RightHand"))
    R = hand[:3, :3]
    s = np.cbrt(np.linalg.det(R))
    back = turn(quat(R / s)) - R / s
    assert np.abs(back).max() < 1e-4, "not a plain turn"
    # perM: how many of the hand bone's own units are a metre, at the size the grip was made.
    return {"name": name, "perM": round(float(s), 4), "at": [round(float(c), 5) for c in hand[:3, 3]], "turn": [round(float(c), 6) for c in quat(R / s)], "bones": [{"name": n, "r": [round(float(c), 6) for c in r]} for n, r in bones]}


for who in WHO:
    t = load(os.path.join(sys.argv[1], f"torch_{who}.gltf"))
    of = {clean(n.get("name", "")): n for n in t["nodes"]}
    fingers = [n for n in of if n.startswith("RightHand") and n != "RightHand" and not n.endswith("4")]
    assert len(fingers) == 15, fingers
    out = [grip("torch", t, {}, [(n, of[n].get("rotation", [0, 0, 0, 1])) for n in ["RightHand"] + fingers])]
    g = load(os.path.join(THINGS, f"hand_{who}.glb"))
    for one in json.load(open(os.path.join(THINGS, f"hand_{who}_grips.json")))["grips"]:
        posed = {b["name"]: {"translation": b["t"], "rotation": b["r"], "scale": next((n["scale"] for n in g["nodes"] if clean(n.get("name", "")) == b["name"] and "scale" in n), [1, 1, 1])} for b in one["bones"]}
        out.append(grip(one["name"], g, posed, [(b["name"], b["r"]) for b in one["bones"] if b["name"] != "RightForeArm"]))
    with open(os.path.join(THINGS, f"body_{who}.json"), "w", newline="\n") as f:
        json.dump({"grips": out}, f, separators=(",", ":"))
    print(who, [(o["name"], o["perM"], o["at"]) for o in out])
