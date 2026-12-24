"""Finishes the player and the ghost that build.mjs sculpted: raven feathers with shaft and barbs, hair strand by strand, folds in the cloth.

  node Sculpting/build.mjs && blender --background --python Sculpting/refine.py

Works on Labryothek/Figures/*.glb directly and leaves bones and moves exactly as they are. Runs once after each build: a file that is
finished already is left alone.
"""
import json
import os
import struct

import numpy as np

FIGURES = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Labryothek", "Figures")
TYPES = {5126: np.float32, 5123: np.uint16, 5125: np.uint32, 5121: np.uint8}
WIDE = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}
rng = np.random.default_rng(3)


class Glb:
    def __init__(self, path):
        data = open(path, "rb").read()
        long = struct.unpack("<I", data[12:16])[0]
        self.path, self.json, body = path, json.loads(data[20:20 + long]), data[28 + long:]
        self.views = [body[v.get("byteOffset", 0):v.get("byteOffset", 0) + v["byteLength"]] for v in self.json["bufferViews"]]

    def read(self, number):
        a = self.json["accessors"][number]
        return np.frombuffer(self.views[a["bufferView"]], TYPES[a["componentType"]], a["count"] * WIDE[a["type"]], a.get("byteOffset", 0)).reshape(-1, WIDE[a["type"]]).copy()

    def write(self, number, values):
        """In place of what an accessor held; it has to have its view for itself."""
        a = self.json["accessors"][number]
        assert sum(x.get("bufferView") == a["bufferView"] for x in self.json["accessors"]) == 1
        values = np.asarray(values, TYPES[a["componentType"]])
        a["count"] = len(values)
        if "min" in a:
            a["min"], a["max"] = values.min(0).tolist(), values.max(0).tolist()
        self.views[a["bufferView"]] = values.tobytes()

    def save(self):
        body = b""
        for view, data in zip(self.json["bufferViews"], self.views):
            view["byteOffset"], view["byteLength"] = len(body), len(data)
            body += data + b"\0" * (-len(data) % 4)
        self.json["buffers"][0]["byteLength"] = len(body)
        text = json.dumps(self.json, separators=(",", ":")).encode()
        text += b" " * (-len(text) % 4)
        with open(self.path, "wb") as file:
            file.write(struct.pack("<4sII", b"glTF", 2, 28 + len(text) + len(body)) + struct.pack("<I4s", len(text), b"JSON") + text + struct.pack("<I4s", len(body), b"BIN\0") + body)

    def parts(self, look=None):
        for mesh in self.json["meshes"]:
            for part in mesh["primitives"]:
                if look is None or self.json["materials"][part["material"]]["name"] == look:
                    yield part

    def look(self, name):
        return next(m for m in self.json["materials"] if m["name"] == name)


NAMES = ["POSITION", "NORMAL", "TEXCOORD_0", "COLOR_0", "JOINTS_0", "WEIGHTS_0"]


class Pile:
    """Collects vertices and triangles of one material."""

    def __init__(self):
        self.data, self.tris, self.count = [[] for _ in NAMES], [], 0

    def add(self, points, normals, uvs, colors, joints, weights, tris):
        for store, values in zip(self.data, (points, normals, uvs, colors, joints, weights)):
            store.append(np.asarray(values))
        self.tris.append(np.asarray(tris) + self.count)
        self.count += len(points)

    def put(self, glb, part, keep=False):
        for name, store in zip(NAMES, self.data):
            values = np.concatenate(store)
            if name == "COLOR_0":
                values = np.clip(np.round(np.c_[values, np.ones(len(values))] * 65535), 0, 65535)
            if name == "WEIGHTS_0":
                values = np.floor(values * 255 + 1e-6)
                values[:, 0] += 255 - values.sum(1)
            glb.write(part["attributes"][name], values)
        glb.write(part["indices"], np.concatenate(self.tris).reshape(-1, 1))


def unit(v):
    return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-9)


def noise(p, seed=0):
    """Smooth noise between -1 and 1 at each of many places."""
    p = np.asarray(p, float)
    base = np.floor(p).astype(np.int64)
    f = p - base
    f = f * f * (3 - 2 * f)
    total = np.zeros(len(p))
    for corner in range(8):
        off = np.array([corner & 1, corner >> 1 & 1, corner >> 2 & 1])
        c = base + off
        h = (c[:, 0] * 374761393 + c[:, 1] * 668265263 + c[:, 2] * 2147483647 + seed * 1274126177) & 0xFFFFFFFF
        h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
        total += ((h ^ (h >> 16)) & 0xFFFF) / 32767.5 * np.prod(np.where(off, f, 1 - f), axis=1)
    return total - 1


def islands(points, tris):
    """Which loose piece each vertex belongs to."""
    same = np.unique(np.round(points, 5), axis=0, return_inverse=True)[1].ravel()
    t, label = same[tris], np.arange(same.max() + 1)
    while True:
        low, new = label[t].min(1), label.copy()
        for k in range(3):
            np.minimum.at(new, t[:, k], low)
        if (new == label).all():
            return label[same]
        label = new


# ---- Feathers ----

def feathers(glb):
    for part in list(glb.parts("feather")):
        old = [glb.read(part["attributes"][n]) for n in NAMES]
        points, tris = old[0], glb.read(part["indices"]).reshape(-1, 3)
        colors = old[3][:, :3] / 65535
        label, pile = islands(points, tris), Pile()
        for piece in np.unique(label):
            mine = np.flatnonzero(label == piece)
            p = points[mine]
            middle = p.mean(0)
            axes = np.linalg.svd(p - middle, full_matrices=False)[2]
            down, side = axes[0], axes[1]
            if (p[0] - middle) @ down > 0:  # the first corner that was made is at its root
                down = -down
            out = np.cross(down, side)
            if out @ (middle * [1, 0, 1] + [0, 0.12, 0.02]) < 0:
                out, side = -out, -side
            along = (p - middle) @ down
            low, long = along.min(), np.ptp(along)
            wide = np.ptp((p - middle) @ side) * 0.56
            # Its middle line bends as the old one did
            bend = np.polyfit((along - low) / long, (p - middle) @ out, 2)
            root = middle + down * low
            long *= rng.uniform(1.02, 1.28)
            tone, own = colors[mine].mean(0), rng.uniform(0.75, 1.2)
            near = [old[4][mine], old[5][mine] / 255]

            def spine(t):
                return root + down * (long * t)[:, None] + out * (np.polyval(bend, t) + 0.0016)[:, None]

            def add(q, n, c, tri):
                closest = np.argmin(((q[:, None] - p[None]) ** 2).sum(2), axis=1)
                pile.add(q, unit(n), q[:, :2] * 7, np.clip(c, 0, 1), near[0][closest], near[1][closest], tri)

            # The shaft
            t = np.linspace(0, 0.97, 6)
            line, thick = spine(t), 0.0011 * (1 - 0.8 * t)
            ring = np.concatenate([line - side * thick[:, None], line + out * thick[:, None] * 1.3, line + side * thick[:, None]])
            tri = [x for i in range(5) for k in (0, 6) for x in ((k + i, k + i + 1, k + i + 7), (k + i, k + i + 7, k + i + 6))]
            add(ring, np.concatenate([np.tile(out * 0.5 - side, (6, 1)), np.tile(out, (6, 1)), np.tile(out * 0.5 + side, (6, 1))]), np.tile(tone * 1.5 + 0.12, (18, 1)), tri)
            # Barbs to both sides, hooked together except where the wind parted them
            many = 13
            for s in (-1, 1):
                gap = 0
                for i in range(many):
                    a = 0.05 + 0.9 * i / many
                    if rng.random() < 0.13:
                        gap += rng.uniform(0.01, 0.035)
                    gap *= 0.8
                    reach = wide * min(1, (a * 6 + 0.25)) ** 0.5 * min(1, (1 - a) * 2.6 + 0.12) ** 0.6 * rng.uniform(0.92, 1.05)
                    step = 0.9 / many * 1.25
                    t0 = np.array([a, a + step])
                    rows = []
                    for far in (0.0, 0.55, 1.0):
                        q = spine(np.clip(t0 * (1 if far < 1 else 1) + far * 0.13 + gap * far, 0, 1.06))
                        if far == 1.0:
                            q[0] = q[0] * 0.45 + q[1] * 0.55
                        rows.append(q + side * (s * reach * far) - out * (0.0045 * far * far + 0.0012 * rng.random() * far))
                    q = np.concatenate(rows)
                    lean = rng.uniform(-0.12, 0.12)
                    n = np.concatenate([np.tile(out + side * s * (0.1 + 0.55 * far) + down * lean, (2, 1)) for far in (0, 0.55, 1)])
                    sheen = np.repeat([0.55, 0.95, 1.45], 2)[:, None] * own * rng.uniform(0.88, 1.12)
                    tri = [(0, 1, 3), (0, 3, 2), (2, 3, 5), (2, 5, 4)]
                    add(q, n, tone * sheen * [0.92, 1, 1.12], tri if s > 0 else [x[::-1] for x in tri])
        pile.put(glb, part)
        glb.look("feather")["doubleSided"] = True
        glb.look("feather")["pbrMetallicRoughness"]["roughnessFactor"] = 0.55
        print("feathers:", len(np.unique(label)), "with", len(np.concatenate(pile.tris)), "triangles")


# ---- Hair ----

def hair(glb):
    """Wet strands that hang from the scalp and stick together towards their ends."""
    joints = {glb.json["nodes"][n]["name"]: i for i, n in enumerate(glb.json["skins"][0]["joints"])}
    chains = sum(name.startswith("hair") and name.endswith("_0") for name in joints)
    for part in list(glb.parts("hair")):
        old = [glb.read(part["attributes"][n]) for n in NAMES]
        tris = glb.read(part["indices"]).reshape(-1, 3)
        label, pile = islands(old[0], tris), Pile()
        # Some of the old locks stay below them, so one does not look through to the skull everywhere
        kinds = np.unique(label)
        stay = np.isin(label, kinds[rng.random(len(kinds)) < 0.45])
        new = np.cumsum(stay) - 1
        points = old[0][stay] - unit(old[0][stay] * [1, 0, 1] + [0, 0, 0.02]) * 0.004
        pile.add(points, old[1][stay], old[2][stay], old[3][stay][:, :3] / 65535 * 0.6, old[4][stay], old[5][stay] / 255, new[tris[stay[tris].all(1)]])

        steps, sides = 15, 3
        t = np.linspace(0, 1, steps)
        for i in range(chains):
            a, length = 0.62 + i * (2 * np.pi - 1.45) / (chains - 1), rng.uniform(0.5, 0.85)
            locks = [(rng.uniform(-0.16, 0.16), rng.uniform(0.55, 1.1), rng.uniform(0, 9)) for _ in range(4)]
            for k in range(34):
                turn, share, own = locks[k % 4]
                here, long = a + rng.uniform(-0.2, 0.2), length * share * rng.uniform(0.75, 1.1)
                if i in (0, chains - 1) and k % 6 == 0:  # a few hang into the face
                    here, turn = (rng.uniform(0.12, 0.55) * (1 if i == 0 else -1), 0) if rng.random() < 0.8 else (here, turn)
                    long *= 0.7
                    together = np.full(steps, here)
                else:
                    together = here + (a + turn - here) * np.clip((t - 0.12) * 1.5, 0, 1) ** 1.2 * 0.85
                start, off = rng.uniform(0, 0.75), rng.uniform(0.002, 0.013)
                # First over the scalp, then straight down
                scalp = np.clip(t / 0.16, 0, 1) * (1 - start) + start
                fall = np.clip((t - 0.16) / 0.84, 0, 1)
                bow = np.sin(scalp * np.pi / 2)
                reach = np.stack([0.008 + 0.077 * bow, 0.02 + 0.085 * bow], 1) + (off + 0.016 * np.sqrt(fall) + 0.006 * np.sin(fall * 7 + own) * fall)[:, None]
                y = 2.224 - 0.074 * (1 - np.cos(scalp * np.pi / 2)) - fall * long + off * (1 - scalp)
                wave = 0.02 * np.sin(fall * 5 + own) * fall + 0.03 * noise(np.stack([t * 6, np.full(steps, k * 1.7), np.full(steps, i * 3.1)], 1)) * fall
                line = np.stack([np.sin(together + wave) * reach[:, 0], y, -0.02 + np.cos(together + wave) * reach[:, 1]], 1)
                way = unit(np.gradient(line, axis=0))
                one = unit(np.cross(way, np.stack([np.sin(together), np.zeros(steps), np.cos(together)], 1)))
                two = np.cross(way, one)
                thick = rng.uniform(0.0011, 0.0024) * (1 - 0.85 * t ** 2.5)
                q, n = [], []
                for s in range(sides):
                    w = np.cos(2 * np.pi * s / sides) * one * 1.5 + np.sin(2 * np.pi * s / sides) * two
                    q.append(line + w * thick[:, None])
                    n.append(unit(w))
                tri = [x for s in range(sides) for j in range(steps - 1) for b in [((s + 1) % sides) * steps] for x in ((s * steps + j, b + j, b + j + 1), (s * steps + j, b + j + 1, s * steps + j + 1))]
                q, n, tri = np.concatenate(q), np.concatenate(n), np.array(tri)
                if (np.einsum("ij,ij->i", np.cross(q[tri[:, 1]] - q[tri[:, 0]], q[tri[:, 2]] - q[tri[:, 0]]), n[tri].sum(1)) < 0).mean() > 0.5:
                    tri = tri[:, ::-1]
                # Each stretch of it goes with a bone of the chain
                s = np.clip(fall * 3.4, 0, 3)
                low = np.minimum(s.astype(int), 2)
                bones = np.zeros((steps, 4), int)
                bones[:, 0], bones[:, 1] = [joints[f"hair{i}_{j}"] for j in low], [joints[f"hair{i}_{j + 1}"] for j in low]
                weight = np.zeros((steps, 4))
                weight[:, 1] = s - low
                weight[:, 0] = 1 - weight[:, 1]
                tone = np.tile(np.array([0.9, 0.95, 1.05]) * rng.uniform(0.25, 1), (steps * sides, 1))
                pile.add(q, n, q[:, :2], np.clip(tone, 0, 1), np.tile(bones, (sides, 1)), np.tile(weight, (sides, 1)), tri)
        pile.put(glb, part)
        look = glb.look("hair")
        look["pbrMetallicRoughness"].update(roughnessFactor=0.38, baseColorFactor=[0.022, 0.022, 0.024, 1])
        print("hair:", len(np.concatenate(pile.tris)), "triangles")


# ---- Folds ----

def folds(glb, height, looks):
    """Pushes everything out from the middle a little, by the same amount at the same place, so what lies on the cloth goes along."""
    for part in glb.parts():
        if looks and glb.json["materials"][part["material"]]["name"] not in looks:
            continue
        p, n = (glb.read(part["attributes"][k]).astype(float) for k in NAMES[:2])
        away = unit(p * [1, 0, 1] + [0, 0, 0.02])
        here, e = height(p), 0.0015
        slope = np.stack([(height(p + np.eye(3)[k] * e) - here) / e for k in range(3)], 1)
        n = unit(n - slope * np.einsum("ij,ij->i", away, n)[:, None])
        glb.write(part["attributes"]["POSITION"], p + away * here[:, None])
        glb.write(part["attributes"]["NORMAL"], n)


def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def ridge(p, seed):
    return 1 - np.abs(noise(p, seed)) * 1.6


def coat(p):
    """Long folds down the coat, short ones across the sleeves and the hood."""
    warp = p + 0.02 * np.stack([noise(p * 9, 1), noise(p * 9, 2), noise(p * 9, 3)], 1)
    long = ridge(warp * [21, 3.2, 21], 4) * smooth(1.02, 0.85, p[:, 1]) * smooth(0.36, 0.5, p[:, 1])
    short = ridge(warp * [15, 34, 15] + np.abs(p[:, :1]) * [0, 30, 0], 5) * smooth(0.2, 0.27, np.abs(p[:, 0])) * smooth(0.42, 0.36, np.abs(p[:, 0])) * smooth(1.05, 1.1, p[:, 1])
    hood = ridge(warp * [13, 19, 13], 6) * smooth(1.6, 1.66, p[:, 1]) * smooth(0.115, 0.135, np.hypot(p[:, 0], p[:, 2] + 0.02))
    return 0.012 * long + 0.005 * short + 0.006 * hood


def rags(p):
    warp = p + 0.03 * np.stack([noise(p * 8, 1), noise(p * 8, 2), noise(p * 8, 3)], 1)
    return 0.026 * np.clip(ridge(warp * [17, 7, 17], 7), 0, 1) * smooth(1.42, 1.55, p[:, 1]) + 0.009 * np.clip(ridge(warp * [30, 5, 30], 8), 0, 1) * smooth(1.2, 1.1, p[:, 1])


for name in ("spielfigur", "geist"):
    figure = Glb(os.path.join(FIGURES, name + ".glb"))
    if figure.json["asset"].get("extras", {}).get("finished"):
        print(name, "is finished already: node Sculpting/build.mjs makes a new one")
        continue
    if name == "spielfigur":
        folds(figure, coat, None)
        feathers(figure)
    else:
        folds(figure, rags, ["cloth"])
        hair(figure)
    figure.json["asset"]["extras"] = {"finished": True}
    figure.save()
    print(name, os.path.getsize(figure.path) // 1024, "KB")
