"""Builds the furniture and plants of the library.

  blender --background --python Sculpting/furniture.py [-- preview.png [piece ...]]

With pieces named, these are only shown in the picture and nothing is written.

Everything is made in metres with its front towards -y and written to Labryothek/Figures/einrichtung.glb in units of the game
(1 unit = 1.8 m), one node per piece. The names of the materials say what the game puts there (Labryothek/Furnishings.cs);
the vertex colours are the tint of a part times how much light reaches a corner.
"""
import math
import os
import random
import sys

import bmesh
import bpy
import numpy as np
import openvdb as vdb
from mathutils import Euler, Matrix, Vector
from mathutils.bvhtree import BVHTree

UNIT = 1.8
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "Labryothek", "Figures", "einrichtung.glb")
rng = random.Random(4)

bpy.ops.wm.read_factory_settings(use_empty=True)
LOOKS = {  # only for the preview, the game has its own
    "wood": (0.16, 0.07, 0.03), "leather": (0.25, 0.03, 0.02), "cloth": (0.05, 0.12, 0.07), "wine": (0.2, 0.02, 0.03), "brass": (0.7, 0.45, 0.13), "iron": (0.05, 0.05, 0.05),
    "stone": (0.35, 0.32, 0.28), "marble": (0.7, 0.68, 0.62), "leaf": (0.07, 0.2, 0.04), "clay": (0.4, 0.15, 0.07), "soil": (0.05, 0.03, 0.02),
    "paper": (0.75, 0.65, 0.45), "glow": (1, 0.35, 0.05), "globe": (0.5, 0.4, 0.2), "wax": (0.8, 0.7, 0.5), "cover": (0.2, 0.05, 0.05),
}


def material(name):
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.use_backface_culling = name != "leaf"
    nodes, links = m.node_tree.nodes, m.node_tree.links
    shader = nodes["Principled BSDF"]
    shader.inputs["Roughness"].default_value = 0.35 if name in ("leather", "brass") else 0.7
    shader.inputs["Metallic"].default_value = 1 if name in ("brass", "iron") else 0
    colour, mix = nodes.new("ShaderNodeVertexColor"), nodes.new("ShaderNodeMix")
    colour.layer_name = "Color"
    mix.data_type, mix.blend_type = "RGBA", "MULTIPLY"
    mix.inputs[0].default_value = 1
    mix.inputs[7].default_value = (*LOOKS[name], 1)
    links.new(colour.outputs[0], mix.inputs[6])
    links.new(mix.outputs[2], shader.inputs["Base Color"])
    return m


class Piece:
    """Collects parts and becomes one object."""

    def __init__(self, name):
        self.name, self.bm, self.slots, self.flames = name, bmesh.new(), [], []
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.tint = self.bm.loops.layers.float_color.new("Color")
        self.lit = self.bm.faces.layers.float.new("lit")

    def slot(self, look):
        if look not in self.slots:
            self.slots.append(look)
        return self.slots.index(look)

    def take(self, part, look, at=(0, 0, 0), turn=(0, 0, 0), tint=1.0, grain=None, smooth=True, lit=0.0):
        """Adds a mesh. The texture is laid on from the six sides, its grain along the longest side.
        lit: how much light it gets, instead of finding out."""
        slot = self.slot(look)
        part.normal_update()
        size = [max(v.co[i] for v in part.verts) - min(v.co[i] for v in part.verts) for i in range(3)]
        grain = size.index(max(size)) if grain is None else grain
        shift = (rng.random() * 5, rng.random() * 5)
        place = Matrix.LocRotScale(Vector(at), Euler(turn), None)
        new = {v: self.bm.verts.new(place @ v.co) for v in part.verts}
        tint = tint if isinstance(tint, (tuple, list)) else (tint, tint, tint)
        for f in part.faces:
            try:
                face = self.bm.faces.new([new[v] for v in f.verts])
            except ValueError:
                continue
            face.material_index, face.smooth, face[self.lit] = slot, smooth, lit
            side = max(range(3), key=lambda i: abs(f.normal[i]))
            u = grain if grain != side else (side + 1) % 3
            v = 3 - side - u
            for old, loop in zip(f.loops, face.loops):
                loop[self.uv].uv = (old.vert.co[u] / UNIT + shift[0], old.vert.co[v] / UNIT + shift[1])
                loop[self.tint] = (*tint, 1)
        part.free()

    def box(self, look, size, at=(0, 0, 0), turn=(0, 0, 0), bevel=0.008, tint=None, grain=None, segments=2):
        """at = the middle of the bottom."""
        part = bmesh.new()
        bmesh.ops.create_cube(part, size=1)
        for v in part.verts:
            v.co = Vector((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2]))
        bevel = min(bevel, min(size) * 0.45)
        bmesh.ops.bevel(part, geom=part.edges[:], offset=bevel, segments=segments, profile=0.5, affect="EDGES")
        turned = Euler(turn).to_matrix() @ Vector((0, 0, size[2] / 2))
        self.take(part, look, Vector(at) + turned, turn, tint if tint is not None else rng.uniform(0.85, 1.1), grain)

    def cushion(self, look, size, at, turn=(0, 0, 0), puff=0.25, round=0.35, tint=1.0, buttons=None, cuts=11):
        """A stuffed box: round edges, swollen faces, drawn in where buttons are (columns, rows; on its front)."""
        part = bmesh.new()
        bmesh.ops.create_cube(part, size=2)
        bmesh.ops.subdivide_edges(part, edges=part.edges[:], cuts=cuts, use_grid_fill=True)
        half = Vector(size) / 2
        edge = min(half) * round * 1.6
        for v in part.verts:
            p = v.co.copy()
            q = Vector([p[i] * half[i] for i in range(3)])
            core = Vector([max(-half[i] + edge, min(half[i] - edge, q[i])) for i in range(3)])
            away = q - core
            if away.length > 1e-6:
                q = core + away.normalized() * min(away.length, edge)
            for i in range(3):
                j, k = (i + 1) % 3, (i + 2) % 3
                if abs(p[i]) > 0.99:
                    q[i] += math.copysign(puff * min(half) * (1 - p[j] ** 2) * (1 - p[k] ** 2), p[i])
            if buttons and p.y < -0.99:
                for c in range(buttons[0]):
                    for r in range(buttons[1]):
                        x = ((c + 0.5 + (0.25 if r % 2 else -0.25) * (buttons[0] > 1)) / buttons[0] * 2 - 1) * half.x * 0.9
                        z = ((r + 0.5) / buttons[1] * 2 - 1) * half.z * 0.85
                        d = math.hypot(q.x - x, q.z - z)
                        q.y += 0.05 * math.exp(-(d / 0.05) ** 2)
            v.co = q
        self.take(part, look, at, turn, tint)

    def lathe(self, look, profile, at=(0, 0, 0), turn=(0, 0, 0), sides=24, tint=1.0, flutes=0):
        """profile: (radius, height) from the bottom up."""
        part = bmesh.new()
        rings = []
        for r, z in profile:
            ring = []
            for i in range(sides):
                a = math.tau * i / sides
                deep = 1 - (0.06 if flutes and i % (sides // flutes) == 0 and 0.35 < z / profile[-1][1] * 1.2 < 1.05 else 0)
                ring.append(part.verts.new((max(r, 1e-4) * deep * math.cos(a), max(r, 1e-4) * deep * math.sin(a), z)))
            rings.append(ring)
        for low, high in zip(rings, rings[1:]):
            for i in range(sides):
                part.faces.new((low[i], low[(i + 1) % sides], high[(i + 1) % sides], high[i]))
        part.faces.new(rings[0][::-1])
        part.faces.new(rings[-1])
        self.take(part, look, at, turn, tint, grain=2)

    def tube(self, look, points, radius, sides=8, tint=1.0):
        part = bmesh.new()
        points = [Vector(p) for p in points]
        radii = radius if isinstance(radius, (list, tuple)) else [radius] * len(points)
        rings, side = [], None
        for i, p in enumerate(points):
            way = (points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]).normalized()
            if side is None:
                side = way.orthogonal().normalized()
            side = (side - way * side.dot(way)).normalized()
            up = way.cross(side)
            rings.append([part.verts.new(p + (side * math.cos(math.tau * k / sides) + up * math.sin(math.tau * k / sides)) * radii[i]) for k in range(sides)])
        for low, high in zip(rings, rings[1:]):
            for k in range(sides):
                part.faces.new((low[k], low[(k + 1) % sides], high[(k + 1) % sides], high[k]))
        part.faces.new(rings[0][::-1])
        part.faces.new(rings[-1])
        self.take(part, look, tint=tint)

    def leaf(self, points, widths, up=Vector((0, 0, 1)), tint=(1, 1, 1), fold=0.25, look="leaf"):
        """A blade along a line, folded along its middle."""
        part = bmesh.new()
        points = [Vector(p) for p in points]
        rows = []
        for i, p in enumerate(points):
            way = (points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]).normalized()
            side = way.cross(up)
            side = side.normalized() if side.length > 1e-3 else Vector((1, 0, 0))
            lift = side.cross(way) * widths[i] * fold
            rows.append([part.verts.new(p - side * widths[i] + lift), part.verts.new(p), part.verts.new(p + side * widths[i] + lift)])
        for low, high in zip(rows, rows[1:]):
            for k in (0, 1):
                part.faces.new((low[k], low[k + 1], high[k + 1], high[k]))
        self.take(part, look, tint=tint)

    def book(self, at, turn=0.0, size=(0.17, 0.24, 0.04), tint=None):
        colour = tint or rng.choice([(1, 0.35, 0.3), (0.4, 0.7, 0.5), (0.4, 0.5, 1), (1, 0.8, 0.45), (0.8, 0.45, 0.9)])
        x, y, z = at
        self.box("paper", (size[0] * 0.94, size[1] * 0.95, size[2] * 0.8), (x, y, z + size[2] * 0.1), (0, 0, turn), 0.002)
        for up in (0, size[2] * 0.9):
            self.box("cover", (size[0], size[1], size[2] * 0.1), (x, y, z + up), (0, 0, turn), 0.001, colour)
        off = Matrix.Rotation(turn, 3, "Z") @ Vector((-size[0] / 2, 0, 0))
        self.box("cover", (size[2] * 0.12, size[1], size[2]), (x + off.x, y + off.y, z), (0, 0, turn), 0.001, colour)

    def candle(self, at, tall=0.12):
        self.lathe("wax", [(0.016, 0), (0.017, tall * 0.3), (0.015, tall * 0.9), (0.011, tall)], at, sides=10)
        self.flames.append(Vector(at) + Vector((0, 0, tall)))

    def done(self):
        bmesh.ops.recalc_face_normals(self.bm, faces=[f for f in self.bm.faces if self.slots[f.material_index] != "leaf"])
        shade(self)
        mesh = bpy.data.meshes.new(self.name)
        bmesh.ops.scale(self.bm, vec=(1 / UNIT,) * 3, verts=self.bm.verts)
        bmesh.ops.triangulate(self.bm, faces=self.bm.faces[:])
        self.bm.to_mesh(mesh)
        for look in self.slots:
            mesh.materials.append(material(look))
        mesh.color_attributes.active_color_index = mesh.color_attributes.render_color_index = 0
        thing = bpy.data.objects.new(self.name, mesh)
        bpy.context.scene.collection.objects.link(thing)
        for at in self.flames:  # where it burns
            flame = bpy.data.objects.new("flame", None)
            flame.location, flame.parent = Vector(at) / UNIT, thing
            bpy.context.scene.collection.objects.link(flame)
        return thing


def shade(piece):
    """How much of the sky a corner sees, over a floor."""
    piece.bm.normal_update()
    low = min(v.co.z for v in piece.bm.verts)
    tree = BVHTree.FromBMesh(piece.bm)
    ways, source = [], random.Random(1)
    while len(ways) < 26:
        w = Vector([source.uniform(-1, 1) for _ in range(3)])
        if 0.1 < w.length < 1:
            ways.append(w.normalized())
    known = {}
    for f in piece.bm.faces:
        for loop in f.loops:
            n = loop.vert.normal if f.smooth else f.normal
            key = (loop.vert.index, round(n.x, 1), round(n.y, 1), round(n.z, 1))
            if key not in known:
                start, seen, total = loop.vert.co + n * 0.006, 0.0, 0.0
                for w in ways:
                    facing = w.dot(n)
                    if facing < 0:
                        w, facing = -w, -facing
                    total += facing
                    hit = tree.ray_cast(start, w, 0.6)
                    if hit[0] is not None:
                        seen += facing * hit[3] / 0.6 * 0.6
                    elif w.z < 0 and low - 0.01 < start.z + w.z * 0.6 < low:
                        seen += facing * 0.6
                    elif w.z >= 0 or start.z + w.z * 0.6 > low:
                        seen += facing
                    else:
                        seen += facing * 0.35
                known[key] = 0.28 + 0.72 * min(1, seen / total * 1.1)
            c, s = loop[piece.tint], f[piece.lit] or known[key]
            loop[piece.tint] = (c[0] * s, c[1] * s, c[2] * s, 1)


# ---- Seats and tables ----

def turned_leg(p, x, y, tall, thick=0.03, look="wood", tint=0.8):
    t = thick
    p.lathe(look, [(t * 0.7, 0), (t, tall * 0.05), (t * 0.6, tall * 0.13), (t * 0.8, tall * 0.35), (t * 1.15, tall * 0.55), (t * 0.65, tall * 0.68), (t * 1.1, tall * 0.78), (t * 1.1, tall)], (x, y, 0), sides=14, tint=tint)


def upholstered(name, wide, deep, arm, back, seats, roll=0.085, lean=0.05, look="leather"):
    """A Chesterfield: arms and back are one stuffed shell that rolls over outwards, drawn in by buttons in a diamond pattern."""
    p = Piece(name)
    thick = lean + 2 * roll
    x1, y0, y1 = wide / 2 - thick, -deep / 2 + 0.02, deep / 2 - thick  # the inner faces
    round_ = 0.11
    # Along the shell, seen from above: (place, way outwards), one arm, the back, the other arm
    path = []
    for t in np.linspace(0, 1, 30)[:-1]:
        path.append((Vector((-x1, y0 + (y1 - round_ - y0) * t, 0)), Vector((-1, 0, 0))))
    for a in np.linspace(0, math.pi / 2, 12)[:-1]:
        path.append((Vector((-x1 + round_ - round_ * math.cos(a), y1 - round_ + round_ * math.sin(a), 0)), Vector((-math.cos(a), math.sin(a), 0))))
    for t in np.linspace(0, 1, max(12, int(2 * (x1 - round_) / 0.02))):
        path.append((Vector((-x1 + round_ + 2 * (x1 - round_) * t, y1, 0)), Vector((0, 1, 0))))
    path += [(Vector((-at.x, at.y, 0)), Vector((-out.x, out.y, 0))) for at, out in path[:40][::-1]]
    along = [0.0]
    for (a, _), (b, _) in zip(path, path[1:]):
        along.append(along[-1] + (b - a).length)
    total = along[-1]
    columns = 2 * round(total / 0.125 / 2) + 1
    ease = lambda t: t * t * (3 - 2 * t)

    def profile(high):
        """(outwards, up, how far up the stuffed side) from the seat over the roll and down behind."""
        line = [(lean * t, 0.3 + (high - 2 * roll - 0.3) * t) for t in np.linspace(0, 1, 26)]
        line += [(lean + roll - roll * math.cos(a), high - roll + roll * math.sin(a)) for a in np.linspace(0.12, math.pi * 1.2, 30)]
        line += [(lean + roll * 1.45, high - 2 * roll - 0.02), (lean + roll * 1.4, 0.4), (lean + roll * 1.4, 0.26), (lean + roll * 1.4, 0.14)]
        return line

    part = bmesh.new()
    rows, buttons = [], {}
    for i, ((at, out), s) in enumerate(zip(path, along)):
        up_ = ease(max(0, min(1, (at.y - (y1 - deep * 0.42)) / (deep * 0.4)))) if back > arm else 0
        line = profile(arm + (back - arm) * up_)
        length, t = [0.0], 0
        for (a, b), (c, d) in zip(line, line[1:]):
            length.append(length[-1] + math.hypot(c - a, d - b))
        soft = 47  # up to here it is stuffed
        lines_ = max(3, round(length[soft] / 0.105))
        row = []
        for k, (o, z) in enumerate(line):
            a, b = line[max(k - 1, 0)], line[min(k + 1, len(line) - 1)]
            n = Vector((-(b[1] - a[1]), 0, b[0] - a[0])).normalized()  # (outwards, -, up), away from the frame
            deepness = 0.0
            if k <= soft:
                u, v = s / total * columns, length[k] / length[soft] * lines_
                fade = ease(min(1, s / 0.05, (total - s) / 0.05)) * ease(min(1, (length[soft] - length[k]) / 0.06))
                f1, f2 = abs(math.sin(math.pi * (u + v) / 2)), abs(math.sin(math.pi * (u - v) / 2))
                deepness = (0.03 * (f1 * f2) ** 0.5 - 0.018) * fade
                key = (round(u), round(v))
                if (key[0] + key[1]) % 2 == 0 and 0 < key[1] < lines_ and 0 < key[0] < columns:
                    far = math.hypot((u - key[0]) * total / columns, (v - key[1]) * length[soft] / lines_)
                    if far < buttons.get(key, (0.03,))[0]:
                        buttons[key] = (far, at + out * (o + n.x * -0.012) + Vector((0, 0, z - n.z * 0.012)), out * n.x + Vector((0, 0, n.z)))
            row.append(part.verts.new(at + out * (o + n.x * deepness) + Vector((0, 0, z + n.z * deepness))))
        rows.append(row)
    for a, b in zip(rows, rows[1:]):
        for k in range(len(a) - 1):
            part.faces.new((a[k], b[k], b[k + 1], a[k + 1]))
    p.take(part, look, tint=1.0)
    for _, at, n in buttons.values():
        turn = Vector((0, 0, 1)).rotation_difference(n).to_euler()
        p.lathe(look, [(0.012, 0), (0.014, 0.005), (0.009, 0.01), (0.002, 0.012)], at, turn, sides=8, tint=0.8)
    # The scrolls in front, with nails round their edge
    front = profile(arm)
    front = [(0, 0.14)] + front
    for side in (-1, 1):
        ring, inner = [], []
        for k, (o, z) in enumerate(front):
            a, b = front[max(k - 1, 0)], front[min(k + 1, len(front) - 1)]
            n = Vector((-(b[1] - a[1]), 0, b[0] - a[0])).normalized()
            ring.append(Vector((side * (x1 + o), y0, z)))
            inner.append(Vector((side * (x1 + o - n.x * 0.014), y0 - 0.016, max(0.15, z - n.z * 0.014))))
        middle = Vector((side * (x1 + lean + roll), y0, arm - roll))
        cap = bmesh.new()
        outer_, inner_ = [cap.verts.new(q) for q in ring], [cap.verts.new(q) for q in inner]
        for k in range(len(ring)):
            j = (k + 1) % len(ring)
            quad = (outer_[k], outer_[j], inner_[j], inner_[k])
            cap.faces.new(quad if side > 0 else quad[::-1])
        cap.faces.new(inner_ if side > 0 else inner_[::-1])
        p.take(cap, look, tint=0.95, smooth=False, lit=0.85)
        gone = 1.0
        for a, b in zip(inner, inner[1:]):
            steps = max(1, int((b - a).length / 0.016))
            for t in range(steps):
                gone += (b - a).length / steps
                if gone < 0.032:
                    continue
                gone = 0
                p.lathe("brass", [(0.0085, 0), (0.007, 0.004), (0.002, 0.0065)], a.lerp(b, (t + 1) / steps), (math.pi / 2, 0, 0), sides=6)
        p.lathe("brass", [(0.02, 0), (0.018, 0.006), (0.004, 0.012)], middle + Vector((0, -0.02, 0)), (math.pi / 2, 0, 0), sides=14)
    # Frame, front rail with nails, feet
    out_, base = lean + 1.4 * roll + 0.006, bmesh.new()
    edge = [at + out * out_ for at, out in path]
    edge = [Vector((edge[0].x, y0 - 0.02, 0))] + edge + [Vector((edge[-1].x, y0 - 0.02, 0))]
    rings = [[base.verts.new(q + Vector((0, 0, z))) for q in edge] for z in (0.1, 0.15)]
    for k in range(len(edge)):
        j = (k + 1) % len(edge)
        base.faces.new((rings[0][j], rings[0][k], rings[1][k], rings[1][j]))
    base.faces.new(rings[0])
    base.faces.new(rings[1][::-1])
    p.take(base, "wood", tint=0.6, grain=0, smooth=False)
    p.cushion(look, (2 * x1 + 0.03, 0.09, 0.18), (0, y0 + 0.035, 0.22), puff=0.12, round=0.4, tint=0.95)
    for i in range(int(2 * x1 / 0.032)):
        p.lathe("brass", [(0.0085, 0), (0.007, 0.004), (0.002, 0.0065)], (-x1 + 0.016 + i * 0.032, y0 - 0.012, 0.15), (math.pi / 2, 0, 0), sides=6)
    p.box("wood", (2 * x1, deep * 0.7, 0.1), (0, -0.02, 0.2), tint=0.3)
    for side in (-1, 1):
        for x, y in ((side * (wide / 2 - 0.1), -deep / 2 + 0.09), (side * (wide / 2 - 0.16), deep / 2 - 0.16)):
            p.lathe("wood", [(0.02, 0.018), (0.03, 0.03), (0.042, 0.06), (0.036, 0.085), (0.05, 0.1), (0.05, 0.115)], (x, y, 0), sides=18, tint=0.7)
            p.lathe("brass", [(0.021, 0), (0.024, 0.008), (0.021, 0.024)], (x, y, 0), sides=14)
    # The seat, each cushion with a welt round its edges
    w, long = 2 * x1 / seats, y1 - y0 + 0.02
    for i in range(seats):
        x, y, z = -x1 + w * (i + 0.5), y0 + long / 2 - 0.015, 0.375
        sag = rng.uniform(-0.006, 0.006)
        p.cushion(look, (w * 0.985, long, 0.15), (x, y, z + sag), (rng.uniform(-0.015, 0.015), 0, 0), puff=0.32, round=0.45, cuts=15)
        for up in (-0.052, 0.052):
            half, r = Vector((w * 0.985 / 2 - 0.006, long / 2 - 0.006, 0)), 0.045
            loop_ = []
            for k, (sx, sy) in enumerate(((1, -1), (1, 1), (-1, 1), (-1, -1))):
                for a in np.linspace(0, math.pi / 2, 5):
                    b = a + math.pi / 2 * (k - 1)
                    loop_.append((x + sx * (half.x - r) + r * math.cos(b), y + sy * (half.y - r) + r * math.sin(b), z + sag + up))
            p.tube(look, loop_ + loop_[:1], 0.0065, sides=6, tint=0.75)
    return p


def armchair():
    return upholstered("armchair", 0.82, 0.8, 0.62, 1.0, 1, roll=0.062, lean=0.04).done()


def pillow(p, look, at, turn):
    part, half, sides = bmesh.new(), 0.21, 16
    for front in (-1, 1):
        rows = []
        for i in range(sides + 1):
            row = []
            for j in range(sides + 1):
                u, v = 2 * i / sides - 1, 2 * j / sides - 1
                pull = 1 - 0.09 * (1 - u * u) * v * v - 0.09 * (1 - v * v) * u * u  # its corners stick out
                thick = 0.085 * ((1 - u ** 4) * (1 - v ** 4)) ** 0.5
                row.append(part.verts.new((u * half * pull, front * thick, v * half * pull - 0.02 * math.exp(-u * u * 5) * max(v, 0))))
            rows.append(row)
        for a, b in zip(rows, rows[1:]):
            for j in range(sides):
                quad = (a[j], b[j], b[j + 1], a[j + 1])
                part.faces.new(quad if front < 0 else quad[::-1])
    bmesh.ops.remove_doubles(part, verts=part.verts[:], dist=0.0005)
    p.take(part, look, at, turn, lit=0.9)


def sofa():
    p = upholstered("sofa", 1.58, 0.82, 0.7, 0.8, 2)
    pillow(p, "cloth", (-0.37, 0.09, 0.64), (-0.38, 0.12, 0.45))
    return p.done()


def loveseat():
    """Narrow enough for a corridor of the towers."""
    p = upholstered("loveseat", 1.17, 0.66, 0.66, 0.84, 1, roll=0.062, lean=0.04)
    pillow(p, "cloth", (-0.24, 0.05, 0.62), (-0.35, 0.12, 0.4))
    return p.done()


def desk():
    p = Piece("desk")
    p.box("wood", (1.5, 0.74, 0.04), (0, 0, 0.74), bevel=0.012, tint=1.05)
    p.box("leather", (1.1, 0.5, 0.004), (0, -0.02, 0.779), bevel=0.001, tint=(0.5, 1.3, 0.7))
    p.box("wood", (1.42, 0.66, 0.05), (0, 0, 0.69), tint=0.8)
    for side in (-1, 1):
        p.box("wood", (0.4, 0.62, 0.62), (side * 0.5, 0, 0.07), tint=0.8, grain=2)
        p.box("wood", (0.44, 0.66, 0.07), (side * 0.5, 0, 0), tint=0.7, bevel=0.015)
        for i in range(3):
            z = 0.1 + i * 0.195
            p.box("wood", (0.35, 0.03, 0.175), (side * 0.5, -0.31, z), tint=1.05, bevel=0.012)
            p.box("wood", (0.29, 0.03, 0.115), (side * 0.5, -0.32, z + 0.03), tint=0.9, bevel=0.01)
            p.tube("brass", [(side * 0.5 + 0.05 * math.cos(a), -0.345 - 0.012 * math.sin(a), z + 0.09 - 0.022 * math.sin(a)) for a in [math.pi * k / 8 for k in range(9)]], 0.005)
    p.box("wood", (0.56, 0.02, 0.35), (0, 0.24, 0.35), tint=0.75)
    # Somebody was working here
    p.book((-0.52, 0.12, 0.78), 0.3, (0.2, 0.28, 0.06))
    p.book((-0.5, 0.13, 0.84), -0.2, (0.17, 0.25, 0.045))
    p.book((-0.51, 0.11, 0.885), 0.1, (0.15, 0.21, 0.03))
    for i in range(5):
        p.box("paper", (0.21, 0.3, 0.0015), (0.02 + rng.uniform(-0.05, 0.05), -0.05 + rng.uniform(-0.04, 0.04), 0.784 + i * 0.0016), (0, 0, rng.uniform(-0.4, 0.4)), 0.0003, rng.uniform(0.85, 1.05))
    p.lathe("iron", [(0.035, 0), (0.04, 0.01), (0.036, 0.04), (0.016, 0.05), (0.018, 0.058)], (0.32, 0.12, 0.783), sides=16)
    p.leaf([(0.32, 0.12, 0.83), (0.34, 0.14, 0.91), (0.38, 0.17, 0.99), (0.44, 0.2, 1.05)], [0.003, 0.016, 0.02, 0.002], Vector((0, -1, 0)), (4, 3.2, 3), look="cover")
    p.lathe("brass", [(0.06, 0), (0.06, 0.008), (0.012, 0.02), (0.012, 0.09), (0.03, 0.1), (0.02, 0.11)], (0.58, 0.16, 0.78), sides=16)
    p.candle((0.58, 0.16, 0.885), 0.13)
    return p.done()


def chair():
    """High backed, with turned posts and a pointed arch in its back."""
    p = Piece("chair")
    for x in (-0.21, 0.21):
        turned_leg(p, x, -0.19, 0.44, 0.027)
        p.tube("wood", [(x, 0.27, 0), (x, 0.215, 0.22), (x, 0.2, 0.45), (x, 0.215, 0.62), (x, 0.25, 0.9), (x, 0.285, 1.12)], [0.02, 0.022, 0.026, 0.021, 0.024, 0.02], sides=12, tint=0.8)
        p.lathe("wood", [(0.02, 0), (0.027, 0.012), (0.014, 0.025), (0.024, 0.045), (0.018, 0.07), (0.003, 0.09)], (x, 0.286, 1.115), (-0.15, 0, 0), sides=14, tint=0.9)
        p.tube("wood", [(x, -0.19, 0.15), (x, 0.02, 0.15), (x, 0.235, 0.15)], [0.011, 0.018, 0.011], sides=10, tint=0.8)
    p.tube("wood", [(-0.21, 0, 0.15), (0, 0, 0.15), (0.21, 0, 0.15)], [0.011, 0.018, 0.011], sides=10, tint=0.8)
    p.box("wood", (0.49, 0.46, 0.055), (0, 0, 0.4), tint=0.85, bevel=0.015)
    for i in range(7):  # carved under the seat
        p.lathe("wood", [(0.022, 0), (0.019, 0.006), (0.006, 0.009)], (-0.15 + i * 0.05, -0.23, 0.425), (math.pi / 2, 0, 0), sides=10, tint=1.1)
    p.cushion("wine", (0.46, 0.43, 0.1), (0, -0.015, 0.48), puff=0.45, round=0.55)
    for i in range(14):
        p.lathe("brass", [(0.007, 0), (0.005, 0.004), (0.001, 0.006)], (-0.195 + i * 0.03, -0.228, 0.452), (math.pi / 2, 0, 0), sides=6)
    behind = lambda z: 0.2 + max(0, z - 0.45) ** 1.3 * 0.135
    for z, w in ((0.63, 0.05), (1.03, 0.085)):
        p.box("wood", (0.41, 0.028, w), (0, behind(z), z), (-0.17, 0, 0), tint=0.95, bevel=0.01)
    for side in (-1, 1):  # two arcs that meet in a point
        p.tube("wood", [(side * x, behind(z) - 0.004, z) for x, z in ((0.155, 0.66), (0.155, 0.8), (0.13, 0.9), (0.075, 0.985), (0.0, 1.045))], 0.012, sides=8, tint=1)
        p.tube("wood", [(side * x, behind(z), z) for x, z in ((0.075, 0.66), (0.07, 0.8), (0.04, 0.88), (0.0, 0.93))], 0.009, sides=8, tint=0.95)
    p.tube("wood", [(0, behind(0.66), 0.66), (0, behind(0.93), 0.93)], 0.009, sides=8, tint=0.95)
    ring = [(0.03 * math.cos(a), behind(0.965) - 0.003, 0.965 + 0.03 * math.sin(a)) for a in np.linspace(0, math.tau, 13)]
    p.tube("wood", ring, 0.007, sides=6, tint=1)
    return p.done()


def roundtable():
    """With a cloth that hangs down far enough to hide below."""
    p = Piece("roundtable")
    p.lathe("wood", [(0.02, 0.7), (0.49, 0.7), (0.52, 0.715), (0.53, 0.735), (0.52, 0.752), (0.02, 0.752)], sides=40, tint=1.0)
    p.lathe("wood", [(0.4, 0.62), (0.43, 0.62), (0.43, 0.7), (0.4, 0.7), (0.4, 0.62)], sides=40, tint=0.8)
    for i in range(4):
        a = math.tau * i / 4 + 0.4
        turned_leg(p, math.cos(a) * 0.4, math.sin(a) * 0.4, 0.7, 0.036)
    # The cloth: lies on top and falls in folds
    part, sides = bmesh.new(), 144
    rows = []
    for r, z, fold in [(0.02, 0.758, 0), (0.25, 0.758, 0), (0.45, 0.758, 0), (0.52, 0.757, 0), (0.536, 0.75, 0.1), (0.543, 0.73, 0.35), (0.545, 0.68, 0.65), (0.548, 0.6, 0.9), (0.552, 0.5, 1), (0.556, 0.42, 1.05), (0.557, 0.4, 1.05), (0.55, 0.402, 1.05)]:
        ring = []
        for i in range(sides):
            a = math.tau * i / sides
            deep = fold * (0.022 * math.sin(a * 16 + 1.2 * math.sin(a * 3)) + 0.008 * math.sin(a * 7 + 2))
            hem = 0.02 * math.sin(a * 4 + 0.7) * max(0, 0.7 - z) / 0.3
            ring.append(part.verts.new(((r + deep) * math.cos(a), (r + deep) * math.sin(a), z + hem)))
        rows.append(ring)
    for low, high in zip(rows, rows[1:]):
        for i in range(sides):
            part.faces.new((low[i], high[i], high[(i + 1) % sides], low[(i + 1) % sides]))
    part.faces.new(rows[0])
    inside = [[part.verts.new(v.co - Vector((v.co.x, v.co.y, 0)).normalized() * 0.006) for v in row] for row in (rows[-1], rows[6], rows[4])]
    for low, high in zip(inside, inside[1:]):  # seen from below
        for i in range(sides):
            part.faces.new((low[i], high[i], high[(i + 1) % sides], low[(i + 1) % sides]))
    p.take(part, "wine", grain=2)
    for i in range(96):  # fringe
        a = math.tau * i / 96
        r = 0.553 + 1.05 * (0.022 * math.sin(a * 16 + 1.2 * math.sin(a * 3)) + 0.008 * math.sin(a * 7 + 2))
        z = 0.402 + 0.02 * math.sin(a * 4 + 0.7)
        p.tube("brass", [(r * math.cos(a), r * math.sin(a), z), ((r + 0.002) * math.cos(a + 0.004), (r + 0.002) * math.sin(a + 0.004), z - 0.035)], [0.0035, 0.005], sides=4, tint=0.9)
    p.book((-0.15, 0.1, 0.76), 0.5, (0.2, 0.28, 0.05))
    p.book((-0.14, 0.12, 0.81), 0.1, (0.17, 0.24, 0.04))
    # An open one
    for side in (-1, 1):
        p.cushion("paper", (0.15, 0.22, 0.02), (0.14 + side * 0.075, -0.16, 0.776), (0, side * 0.09, 0), puff=0.3, round=0.3, cuts=5)
    p.box("cover", (0.33, 0.24, 0.006), (0.14, -0.16, 0.76), bevel=0.002, tint=(0.5, 0.6, 1))
    p.lathe("brass", [(0.05, 0), (0.05, 0.006), (0.01, 0.02), (0.012, 0.06), (0.024, 0.07), (0.018, 0.08)], (0.2, 0.22, 0.76), sides=16)
    p.candle((0.2, 0.22, 0.84), 0.1)
    return p.done()


# ---- Things of a library ----

def globe():
    p = Piece("globe")
    for i in range(3):
        a = math.tau * i / 3 + math.pi / 6
        p.tube("wood", [(math.cos(a) * r, math.sin(a) * r, z) for r, z in ((0.05, 0.36), (0.16, 0.3), (0.24, 0.14), (0.3, 0.02))], [0.03, 0.026, 0.02, 0.028], sides=10, tint=0.8)
    p.lathe("wood", [(0.03, 0.28), (0.05, 0.34), (0.03, 0.42), (0.045, 0.47), (0.02, 0.52)], tint=0.85)
    p.lathe("wood", [(0.34, 0.8), (0.42, 0.8), (0.43, 0.815), (0.42, 0.83), (0.34, 0.83), (0.34, 0.8)], sides=48, tint=1)
    for i in range(4):
        a = math.tau * i / 4 + 0.3
        p.tube("wood", [(math.cos(a) * r, math.sin(a) * r, z) for r, z in ((0.03, 0.45), (0.25, 0.5), (0.36, 0.65), (0.385, 0.81))], 0.016, tint=0.8)
    ball = bmesh.new()
    bmesh.ops.create_uvsphere(ball, u_segments=40, v_segments=24, radius=0.32)
    p.take(ball, "globe", (0, 0, 0.83), (0.41, 0, 0.6))
    # Its texture runs round it, not from the sides
    slot = p.slot("globe")
    back = Matrix.LocRotScale(Vector((0, 0, 0.83)), Euler((0.41, 0, 0.6)), None).inverted()
    for f in p.bm.faces:
        if f.material_index == slot:
            us = []
            for loop in f.loops:
                q = back @ loop.vert.co
                us.append([math.atan2(q.y, q.x) / math.tau + 0.5, math.asin(max(-1, min(1, q.z / 0.32))) / math.pi + 0.5])
            if max(u[0] for u in us) - min(u[0] for u in us) > 0.5:
                for u in us:
                    u[0] += 1 if u[0] < 0.5 else 0
            for loop, u in zip(f.loops, us):
                loop[p.uv].uv = (u[0], 1 - u[1])
    ring = [Matrix.Rotation(0.6, 3, "Z") @ Vector((0, math.sin(a) * 0.35, 0.83 + math.cos(a) * 0.35)) for a in [math.tau * k / 48 for k in range(49)]]
    p.tube("brass", ring, 0.009, sides=6)
    return p.done()


def ladder():
    """Leans against the shelf behind it (its foot in front)."""
    p = Piece("ladder")
    tall, slant = 2.75, 0.24
    for x in (-0.22, 0.22):
        p.box("wood", (0.035, 0.07, tall), (x, -0.32, 0), (-slant, 0, 0), tint=0.95)
        p.lathe("iron", [(0.035, 0), (0.04, 0.008), (0.04, 0.022), (0.035, 0.03)], (x + 0.015, -0.34, 0.04), (0, -math.pi / 2, 0), sides=16)
    for i in range(9):
        z = 0.28 + i * 0.28
        p.box("wood", (0.42, 0.09, 0.025), (0, -0.32 + z * math.sin(slant), z * math.cos(slant)), tint=1.1)
    p.tube("brass", [(-0.3, -0.32 + tall * math.sin(slant) - 0.02, tall * math.cos(slant) - 0.1), (0.3, -0.32 + tall * math.sin(slant) - 0.02, tall * math.cos(slant) - 0.1)], 0.014)
    return p.done()


def lectern():
    p = Piece("lectern")
    p.box("wood", (0.5, 0.46, 0.06), tint=0.75, bevel=0.02)
    p.lathe("wood", [(0.17, 0.06), (0.18, 0.1), (0.07, 0.18), (0.06, 0.3), (0.085, 0.5), (0.09, 0.62), (0.05, 0.85), (0.06, 0.95), (0.13, 1.02)], sides=8, tint=0.85)
    slant = 0.5
    p.box("wood", (0.62, 0.48, 0.035), (0, 0.02, 1.05), (slant, 0, 0), tint=1.05, bevel=0.012)
    p.box("wood", (0.62, 0.035, 0.05), (0, -0.19, 0.95), (slant, 0, 0), tint=0.9)
    turn = Matrix.Rotation(slant, 3, "X")
    for side in (-1, 1):
        at = Vector((side * 0.125, 0.02, 1.05)) + turn @ Vector((0, 0, 0.055))
        p.cushion("paper", (0.25, 0.34, 0.035), at, (slant, side * 0.1, 0), puff=0.35, round=0.3, cuts=5)
    p.box("cover", (0.54, 0.37, 0.01), Vector((0, 0.02, 1.05)) + turn @ Vector((0, 0, 0.036)), (slant, 0, 0), 0.002, (1, 0.4, 0.3))
    p.box("cover", (0.02, 0.4, 0.002), Vector((0.03, 0.0, 1.05)) + turn @ Vector((0, -0.03, 0.078)), (slant, 0, 0), 0.0005, (3, 0.3, 0.2))
    return p.done()


def clock():
    p = Piece("clock")
    p.box("wood", (0.56, 0.34, 0.12), tint=0.7, bevel=0.015)
    p.box("wood", (0.5, 0.3, 0.42), (0, 0, 0.12), tint=0.85, grain=2)
    p.box("wood", (0.36, 0.02, 0.28), (0, -0.155, 0.19), tint=1, bevel=0.015)
    p.box("wood", (0.54, 0.33, 0.04), (0, 0, 0.54), tint=0.75, bevel=0.015)
    p.box("wood", (0.38, 0.24, 0.98), (0, 0, 0.58), tint=0.85, grain=2)
    p.box("iron", (0.24, 0.01, 0.78), (0, -0.12, 0.68), tint=0.4, bevel=0.002)  # dark behind the glass
    for x in (-0.135, 0.135):
        p.box("wood", (0.035, 0.025, 0.86), (x, -0.125, 0.64), tint=1.05)
    for z in (0.64, 1.465):
        p.box("wood", (0.3, 0.025, 0.035), (0, -0.125, z), tint=1.05)
    p.tube("brass", [(0, -0.128, 1.44), (0.01, -0.128, 0.95)], 0.005)
    p.lathe("brass", [(0.06, 0), (0.068, 0.004), (0.05, 0.012), (0.01, 0.014)], (0.012, -0.124, 0.9), (math.pi / 2, 0, 0), sides=24)
    for x in (-0.07, 0.075):
        p.lathe("brass", [(0.02, 0), (0.022, 0.01), (0.022, 0.15), (0.02, 0.16)], (x, -0.13, 1.1 + x), sides=14)
        p.tube("brass", [(x, -0.13, 1.25 + x), (x, -0.13, 1.44)], 0.002, sides=4)
    p.box("wood", (0.54, 0.33, 0.04), (0, 0, 1.56), tint=0.75, bevel=0.015)
    p.box("wood", (0.48, 0.29, 0.5), (0, 0, 1.6), tint=0.85, grain=2)
    p.lathe("brass", [(0.19, 0), (0.2, 0.008), (0.19, 0.014), (0.175, 0.012)], (0, -0.142, 1.85), (math.pi / 2, 0, 0), sides=40)
    p.lathe("paper", [(0.175, 0), (0.175, 0.012), (0.01, 0.013)], (0, -0.143, 1.85), (math.pi / 2, 0, 0), sides=40)
    for i in range(12):
        a = math.tau * i / 12
        p.box("iron", (0.012 if i % 3 else 0.018, 0.003, 0.03), (math.sin(a) * 0.135, -0.159, 1.85 + math.cos(a) * 0.135), (0, a, 0), 0.0005)
    for a, r in ((-0.35, 0.09), (0.12, 0.14)):
        p.box("iron", (0.012, 0.003, r), (0, -0.161, 1.85), (0, a, 0), 0.0005)
    p.box("wood", (0.58, 0.36, 0.05), (0, 0, 2.1), tint=0.8, bevel=0.018)
    for side in (-1, 1):  # a swan neck on top
        p.tube("wood", [(side * x, -0.12, 2.15 + z) for x, z in ((0.27, 0.01), (0.2, 0.03), (0.13, 0.1), (0.06, 0.16), (0.045, 0.12))], [0.03, 0.03, 0.026, 0.022, 0.016], sides=10, tint=0.95)
        p.lathe("brass", [(0.012, 0), (0.025, 0.03), (0.01, 0.06), (0.002, 0.09)], (side * 0.25, -0.12, 2.17), sides=12)
    return p.done()


def cabinet():
    """Card drawers of an archive."""
    p = Piece("cabinet")
    p.box("wood", (1.0, 0.46, 0.1), tint=0.7, bevel=0.015)
    p.box("wood", (0.96, 0.42, 1.12), (0, 0, 0.1), tint=0.75, grain=2)
    p.box("wood", (1.04, 0.5, 0.04), (0, 0, 1.22), tint=1, bevel=0.014)
    for c in range(5):
        for r in range(7):
            x, z = -0.372 + c * 0.186, 0.13 + r * 0.154
            out = 0.14 if (c, r) in ((3, 4), (1, 5)) else 0
            if out:
                p.box("wood", (0.165, out, 0.1), (x, -0.21 - out / 2, z + 0.01), tint=0.7)
                p.box("paper", (0.14, out * 0.8, 0.09), (x, -0.2 - out / 2, z + 0.03), tint=0.9)
            p.box("wood", (0.172, 0.022, 0.14), (x, -0.212 - out, z), tint=rng.uniform(0.9, 1.15), bevel=0.006, grain=0)
            p.box("brass", (0.07, 0.006, 0.035), (x, -0.224 - out, z + 0.08), bevel=0.002)
            p.box("paper", (0.058, 0.003, 0.024), (x, -0.228 - out, z + 0.085), bevel=0.0005)
            p.lathe("brass", [(0.006, 0), (0.007, 0.012), (0.014, 0.018), (0.01, 0.026)], (x, -0.222 - out, z + 0.045), (math.pi / 2, 0, 0), sides=10)
    p.book((-0.3, 0, 1.26), 0.2, (0.2, 0.28, 0.06))
    p.book((-0.29, 0.01, 1.32), -0.1, (0.18, 0.25, 0.05))
    p.lathe("clay", [(0.05, 0), (0.09, 0.05), (0.1, 0.12), (0.05, 0.2), (0.04, 0.24), (0.06, 0.27)], (0.3, 0.02, 1.26), tint=(0.5, 0.7, 1.4))
    return p.done()


def chest():
    p = Piece("chest")
    p.box("wood", (0.95, 0.52, 0.4), (0, 0, 0.03), tint=0.85, grain=0)
    lid = bmesh.new()
    rows = []
    for x in (-0.485, 0.485):
        rows.append([lid.verts.new((x, -0.27 * math.cos(a), 0.17 * math.sin(a))) for a in [math.pi * k / 12 for k in range(13)]])
    for k in range(12):
        lid.faces.new((rows[0][k], rows[1][k], rows[1][k + 1], rows[0][k + 1]))
    lid.faces.new(rows[0])
    lid.faces.new(rows[1][::-1])
    lid.faces.new((rows[0][0], rows[0][-1], rows[1][-1], rows[1][0]))
    p.take(lid, "wood", (0, 0, 0.44), tint=1, smooth=False)
    for x in (-0.36, 0, 0.36):
        p.tube("iron", [(x, -0.275, 0.03)] + [(x, -0.275 * math.cos(a), 0.44 + 0.176 * math.sin(a)) for a in [math.pi * k / 12 for k in range(13)]] + [(x, 0.275, 0.03)], 0.016, sides=4)
    for x in (-0.47, 0.47):
        for y in (-0.255, 0.255):
            p.box("iron", (0.04, 0.04, 0.4), (x, y, 0.03), bevel=0.005)
    p.box("iron", (0.12, 0.02, 0.15), (0, -0.28, 0.33), bevel=0.005)
    p.lathe("brass", [(0.022, 0), (0.022, 0.006)], (0, -0.29, 0.39), (math.pi / 2, 0, 0), sides=14)
    return p.done()


def fireplace():
    """Its back at y = 0.2; the game lights the fire."""
    p = Piece("fireplace")
    for side in (-1, 1):
        for i in range(5):
            p.box("stone", (0.32, 0.4, 0.236), (side * 0.72, 0, 0.1 + i * 0.24), tint=rng.uniform(0.8, 1.1), bevel=0.018)
        p.lathe("stone", [(0.07, 0), (0.075, 0.05), (0.05, 0.08), (0.055, 0.5), (0.05, 0.95), (0.08, 1.0), (0.085, 1.08)], (side * 0.72, -0.25, 0.1), sides=20, tint=1.1)
        p.box("stone", (0.25, 0.2, 0.07), (side * 0.72, -0.23, 1.18), tint=1.05, bevel=0.02)
        p.lathe("stone", [(0.09, -0.12), (0.1, -0.1), (0.1, 0.1), (0.09, 0.12)], (side * 0.72, -0.21, 1.345), (0, math.pi / 2, 0), sides=24, tint=1.0)
        for end in (-1, 1):
            p.lathe("stone", [(0.055, 0), (0.05, 0.012), (0.02, 0.018)], (side * 0.72 + end * 0.12, -0.21, 1.345), (0, end * math.pi / 2, 0), sides=16, tint=1.1)
    p.box("stone", (2.0, 0.75, 0.1), (0, -0.16, 0), tint=0.75, bevel=0.015)
    for i in range(7):
        a = math.pi * (i + 0.5) / 7
        p.box("stone", (0.27, 0.36, 0.26), (0.62 * math.cos(a), 0, 1.0 + 0.22 * math.sin(a)), (0, math.pi / 2 - a, 0), tint=rng.uniform(0.8, 1.1), bevel=0.018)
    p.box("stone", (1.76, 0.4, 0.2), (0, 0, 1.36), tint=0.9, bevel=0.012)
    p.box("wood", (2.05, 0.56, 0.08), (0, -0.05, 1.55), tint=0.9, bevel=0.02)
    p.box("iron", (1.14, 0.03, 1.25), (0, 0.17, 0.1), tint=0.5)
    # The chimney: cut stones, a cornice where it gets narrower, a shield above the fire
    z, k = 1.63, 0
    while z < 7.2:
        half = 0.8 if z < 3.4 else 0.7
        high = 0.29
        cuts = [-half] + sorted(rng.uniform(-half * 0.45, half * 0.45) + shift for shift in ((-half * 0.45, half * 0.35) if k % 2 else (0,))) + [half]
        for a, b in zip(cuts, cuts[1:]):
            p.box("stone", (b - a - 0.006, 0.3 + rng.uniform(-0.012, 0.012), high - 0.006), ((a + b) / 2, 0.05, z), tint=rng.uniform(0.68, 0.98), bevel=0.012, grain=0)
        z, k = z + high, k + 1
        if k == 6:
            p.box("stone", (1.72, 0.4, 0.07), (0, 0.02, z), tint=0.95, bevel=0.02)
            z += 0.07
    p.box("stone", (1.36, 0.26, 5.5), (0, 0.06, 1.63), tint=0.35, bevel=0.002)
    shield = bmesh.new()
    edge = [(0, -0.3), (0.13, -0.2), (0.21, -0.06), (0.23, 0.12), (0.23, 0.28), (0.12, 0.25), (0, 0.29)]
    edge += [(-x, y) for x, y in edge[1:-1][::-1]]
    rings = [[shield.verts.new((x * m, y, z * m)) for x, z in edge] for m, y in ((1, 0.04), (1, 0), (0.86, -0.03), (0.8, -0.012), (0.4, -0.034))]
    for a, b in zip(rings, rings[1:]):
        for i in range(len(edge)):
            shield.faces.new((a[i], a[(i + 1) % len(edge)], b[(i + 1) % len(edge)], b[i]))
    shield.faces.new(rings[-1])
    p.take(shield, "marble", (0, -0.12, 2.42), tint=0.62)
    for side in (-1, 1):  # an open book and a key on it
        p.cushion("marble", (0.11, 0.02, 0.13), (side * 0.056, -0.155, 2.47), (0, 0, side * 0.25), puff=0.2, tint=0.8, cuts=5)
    p.tube("marble", [(0, -0.155, 2.36), (0, -0.16, 2.23)], 0.009, tint=0.8)
    p.tube("marble", [(0.024 * math.cos(a), -0.157, 2.38 + 0.024 * math.sin(a)) for a in np.linspace(0, math.tau, 11)], 0.007, sides=6, tint=0.8)
    for z in (2.24, 2.265):
        p.box("marble", (0.03, 0.014, 0.011), (0.018, -0.158, z), tint=0.8, bevel=0.002)
    # Grate, logs and embers
    for y in (-0.12, 0.06):
        p.tube("iron", [(-0.36, y, 0.2), (0.36, y, 0.2)], 0.014)
    for x in (-0.3, 0.3):
        p.tube("iron", [(x, -0.2, 0.36), (x, -0.18, 0.2), (x, 0.1, 0.2)], 0.018)
        p.tube("iron", [(x, -0.16, 0.2), (x, -0.16, 0.1)], 0.016)
    for i, (y, z, turn) in enumerate(((-0.1, 0.27, 0.08), (0.05, 0.27, -0.1), (-0.03, 0.375, 0.2))):
        dx, dy = 0.33 * math.cos(turn), 0.33 * math.sin(turn)
        p.tube("wood", [(-dx, y - dy, z), (-dx * 0.3, y - dy * 0.3, z + 0.01), (dx * 0.4, y + dy * 0.4, z - 0.005), (dx, y + dy, z)], [0.055, 0.062, 0.058, 0.05], sides=9, tint=0.35)
    for _ in range(46):
        a, r = rng.random() * math.tau, math.sqrt(rng.random())
        p.box("glow", (0.05, 0.045, 0.035), (0.36 * r * math.cos(a), -0.02 + 0.14 * r * math.sin(a), 0.1), (rng.random(), rng.random(), rng.random() * 3), 0.01, rng.uniform(0.4, 1.2))
    p.flames = [(-0.2, 0, 0.3), (0.02, -0.05, 0.33), (0.21, 0.02, 0.29)]
    p.lathe("brass", [(0.05, 0), (0.052, 0.012), (0.035, 0.025), (0.06, 0.045), (0.085, 0.075), (0.092, 0.11), (0.08, 0.145), (0.05, 0.175), (0.034, 0.2), (0.032, 0.225), (0.045, 0.25), (0.05, 0.255)], (0.42, -0.16, 1.63))
    return p.done()


def column():
    p = Piece("column")
    tall, sides = 7.2, 96
    p.box("stone", (0.8, 0.8, 0.14), tint=0.8, bevel=0.02)
    p.lathe("stone", [(0.38, 0.14), (0.395, 0.17), (0.39, 0.2), (0.335, 0.225), (0.33, 0.25), (0.35, 0.275), (0.345, 0.3), (0.31, 0.33)], sides=48)
    shaft, rows = bmesh.new(), []
    for z, r, cut_ in ((0.33, 0.305, 0), (0.42, 0.302, 0), (0.47, 0.3, 1), (1.6, 0.3, 1), (3.2, 0.288, 1), (4.8, 0.272, 1), (tall - 0.62, 0.255, 1), (tall - 0.57, 0.255, 0), (tall - 0.5, 0.255, 0)):
        rows.append([shaft.verts.new((math.cos(a) * q, math.sin(a) * q, z)) for a in [math.tau * i / sides for i in range(sides)] for q in [r * (1 - 0.085 * cut_ * abs(math.sin(a * 8)) ** 0.7)]])
    for low, high in zip(rows, rows[1:]):
        for i in range(sides):
            shaft.faces.new((low[i], low[(i + 1) % sides], high[(i + 1) % sides], high[i]))
    p.take(shaft, "stone", grain=2)
    p.lathe("stone", [(0.255, tall - 0.52), (0.29, tall - 0.5), (0.29, tall - 0.475), (0.26, tall - 0.45), (0.3, tall - 0.3), (0.37, tall - 0.2), (0.39, tall - 0.16)], sides=48)
    for i in range(8):  # leaves round the capital
        a = math.tau * (i + 0.5) / 8
        out = Vector((math.cos(a), math.sin(a), 0))
        p.leaf([out * r + Vector((0, 0, tall - 0.5 + z)) for r, z in ((0.265, 0), (0.29, 0.1), (0.33, 0.2), (0.4, 0.27), (0.43, 0.25))], [0.06, 0.09, 0.085, 0.05, 0.012], out, (1.1, 1.1, 1.1), 0.3, "stone")
    p.box("stone", (0.84, 0.84, 0.16), (0, 0, tall - 0.16), tint=0.9, bevel=0.02)
    return p.done()


def philosopher():
    """Head and shoulders of somebody with a beard: distances melted together, turned into a mesh by OpenVDB."""
    step = 0.0055
    low, high = np.array([-0.24, -0.2, 1.13]), np.array([0.24, 0.2, 1.8])
    n = ((high - low) / step).astype(int)
    x, y, z = np.meshgrid(*[low[i] + step * np.arange(n[i]) for i in range(3)], indexing="ij")
    ax = np.abs(x)

    def ball(cx, cy, cz, rx, ry, rz, px=ax):
        k = np.sqrt(((px - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 + ((z - cz) / rz) ** 2)
        return (k - 1) * min(rx, ry, rz)

    def cone(a, b, ra, rb, px=ax):
        d = np.subtract(b, a)
        t = np.clip(((px - a[0]) * d[0] + (y - a[1]) * d[1] + (z - a[2]) * d[2]) / (d @ d), 0, 1)
        return np.sqrt((px - a[0] - d[0] * t) ** 2 + (y - a[1] - d[1] * t) ** 2 + (z - a[2] - d[2] * t) ** 2) - ra - (rb - ra) * t

    def join(a, b, k):
        h = np.maximum(k - np.abs(a - b), 0) / k
        return np.minimum(a, b) - h * h * k / 4

    def cut(a, b, k):
        return -join(-a, b, k)

    d = ball(0, 0.012, 1.61, 0.078, 0.098, 0.092)  # skull
    d = join(d, ball(0, -0.03, 1.545, 0.058, 0.064, 0.078), 0.04)  # face
    d = join(d, cone([0.012, -0.088, 1.585], [0.05, -0.07, 1.592], 0.011, 0.009), 0.018)  # brow
    d = join(d, cone([0.044, -0.066, 1.545], [0.066, -0.02, 1.555], 0.012, 0.009), 0.02)  # cheekbone
    d = cut(d, ball(0.031, -0.1, 1.568, 0.017, 0.02, 0.0125), 0.012)  # eye sockets
    d = join(d, ball(0.031, -0.077, 1.567, 0.0125, 0.0125, 0.0115), 0.003)
    d = join(d, cone([0, -0.09, 1.582], [0, -0.116, 1.535], 0.007, 0.0105), 0.01)  # nose
    d = join(d, ball(0.01, -0.101, 1.53, 0.0075, 0.009, 0.007), 0.006)
    d = join(d, cone([0, -0.097, 1.507], [0.019, -0.086, 1.503], 0.006, 0.0035), 0.006)  # lips
    d = join(d, cone([0, -0.095, 1.494], [0.016, -0.086, 1.497], 0.0068, 0.004), 0.004)
    d = join(d, cone([0.079, 0.012, 1.575], [0.076, 0.004, 1.535], 0.013, 0.008), 0.008)  # ears
    curl = np.sin(x * 95 + 3 * np.sin(z * 40)) * np.sin(z * 120 + 2 * np.sin(x * 60 + y * 30)) * np.sin(y * 90 + 2 * np.sin(z * 50))
    beard = join(cone([0.05, -0.045, 1.515], [0, -0.075, 1.44], 0.024, 0.034), cone([0.004, -0.105, 1.516], [0.034, -0.088, 1.492], 0.0065, 0.006), 0.012)
    beard = np.maximum(beard, -ball(0, -0.108, 1.5, 0.021, 0.02, 0.0105)) + 0.006 * curl
    d = join(d, beard, 0.01)
    hair = np.maximum(ball(0, 0.02, 1.618, 0.089, 0.108, 0.1), (-y - 0.045) * 0.7 + (1.632 - z) * 0.7)  # short curls, back from the forehead
    d = join(d, hair + 0.0075 * curl, 0.008)
    d = join(d, cone([0, 0.02, 1.52], [0, 0.015, 1.3], 0.052, 0.062), 0.03)  # neck
    chest = join(cone([0, 0.02, 1.285], [0.13, 0.03, 1.275], 0.075, 0.055), ball(0, 0, 1.235, 0.13, 0.085, 0.09), 0.06)
    fold = np.sin((x * 0.75 + z) * 130 + 2 * np.sin(x * 14))
    toga = np.maximum(chest - 0.012 - 0.0045 * fold, (z - 1.315) + 0.55 * x)  # a cloth over one shoulder
    d = join(join(d, chest, 0.04), toga, 0.006)
    d = np.maximum(d, 1.165 + 0.35 * (ax ** 2) * 4 - z)  # ends in a curve above the pedestal
    grid = vdb.FloatGrid(0.02)
    grid.copyFromArray(np.clip(d, -0.02, 0.02))
    points, triangles, quads = grid.convertToPolygons(isovalue=0.0, adaptivity=0.12)  # fewer where it is flat
    part = bmesh.new()
    corners = [part.verts.new(low + step * c) for c in points]
    for q in [*triangles, *quads]:
        try:
            part.faces.new([corners[i] for i in q[::-1]])
        except ValueError:
            pass  # two of its corners fell together
    bmesh.ops.recalc_face_normals(part, faces=part.faces[:])
    return part


def bust():
    p = Piece("bust")
    p.box("stone", (0.46, 0.46, 0.1), tint=0.8, bevel=0.018)
    p.lathe("stone", [(0.19, 0.1), (0.16, 0.16), (0.14, 0.5), (0.15, 0.95), (0.2, 1.02), (0.21, 1.07)], sides=32, flutes=8)
    p.lathe("marble", [(0.1, 1.07), (0.11, 1.09), (0.07, 1.13), (0.07, 1.17)], sides=24)
    p.take(philosopher(), "marble")
    return p.done()


def candelabrum():
    p = Piece("candelabrum")
    for i in range(3):
        a = math.tau * i / 3
        p.tube("brass", [(math.cos(a) * r, math.sin(a) * r, z) for r, z in ((0.02, 0.2), (0.1, 0.16), (0.17, 0.05), (0.2, 0.015), (0.17, 0.02))], [0.016, 0.014, 0.012, 0.016, 0.01])
    p.lathe("brass", [(0.02, 0.15), (0.03, 0.22), (0.014, 0.28), (0.012, 0.6), (0.026, 0.66), (0.012, 0.72), (0.012, 1.2), (0.03, 1.26), (0.012, 1.32), (0.014, 1.42)], sides=16)
    tops = [(0, 0, 1.42)]
    for i in range(4):
        a = math.tau * i / 4 + 0.4
        p.tube("brass", [(math.cos(a) * r, math.sin(a) * r, z) for r, z in ((0.0, 1.26), (0.08, 1.2), (0.17, 1.22), (0.21, 1.32))], 0.009)
        tops.append((math.cos(a) * 0.21, math.sin(a) * 0.21, 1.32))
    for x, y, z in tops:
        p.lathe("brass", [(0.012, 0), (0.045, 0.012), (0.048, 0.02), (0.02, 0.022), (0.02, 0.045)], (x, y, z), sides=16)
        p.candle((x, y, z + 0.03), rng.uniform(0.1, 0.17))
    return p.done()


# ---- Plants ----

def pot(p, wide=0.2, tall=0.32, look="clay", tint=1.0):
    p.lathe(look, [(wide * 0.62, 0), (wide * 0.68, 0.02), (wide * 0.95, tall * 0.8), (wide * 1.08, tall * 0.82), (wide * 1.1, tall * 0.97), (wide, tall), (wide * 0.92, tall * 0.98), (wide * 0.9, tall * 0.88)], sides=32, tint=tint)
    p.lathe("soil", [(wide * 0.9, tall * 0.86), (wide * 0.5, tall * 0.9), (0.01, tall * 0.93)], sides=18)


def green(low=0.7, high=1.25):
    s = rng.uniform(low, high)
    return (s * rng.uniform(0.8, 1.3), s, s * rng.uniform(0.6, 0.9))


def palm():
    p = Piece("palm")
    pot(p, 0.24, 0.36)
    for k in range(3):
        a0 = math.tau * k / 3
        lean = Vector((math.cos(a0), math.sin(a0), 0)) * 0.12
        tall = 0.75 + 0.25 * k
        trunk = [Vector((math.cos(a0) * 0.05, math.sin(a0) * 0.05, 0.3)) + lean * t * t * 1.6 + Vector((0, 0, tall * t)) for t in [i / 8 for i in range(9)]]
        p.tube("wood", trunk, [0.03 - 0.0015 * i + 0.004 * (i % 2) for i in range(9)], sides=10, tint=(1.3, 1.1, 0.8))
        top = trunk[-1]
        for i in range(9):
            a = math.tau * i / 9 + rng.uniform(-0.2, 0.2)
            out, rise, length = Vector((math.cos(a), math.sin(a), 0)), rng.uniform(0.35, 1.1), rng.uniform(0.5, 0.75)
            stem = [top + out * length * t + Vector((0, 0, rise * 0.55 * t - 0.75 * t * t * length * 1.2)) for t in [j / 9 for j in range(10)]]
            p.tube("leaf", stem, [0.006 * (1 - j / 11) for j in range(10)], sides=4, tint=green())
            shade_ = green()
            for j in range(1, 10):
                along = (stem[j] - stem[j - 1]).normalized()
                side = along.cross(Vector((0, 0, 1))).normalized()
                long = 0.26 * math.sin(math.pi * (0.12 + 0.8 * j / 10))
                for s in (-1, 1):
                    for half in (0, 0.5):
                        root = stem[j - 1].lerp(stem[j], half + 0.5)
                        way = (side * s + along * 0.75).normalized()
                        p.leaf([root + way * long * t - Vector((0, 0, 0.35 * long * t * t)) for t in (0, 0.35, 0.7, 1)], [0.003, 0.013, 0.011, 0.001], tint=shade_)
    return p.done()


def fern():
    p = Piece("fern")
    pot(p, 0.19, 0.26, tint=(0.75, 0.8, 0.8))
    for i in range(34):
        a = math.tau * i * 0.382 + rng.uniform(-0.2, 0.2)
        out, length, rise = Vector((math.cos(a), math.sin(a), 0)), rng.uniform(0.3, 0.55), rng.uniform(0.35, 1.3) if i > 12 else rng.uniform(1.0, 1.7)
        stem = [Vector((0, 0, 0.23)) + out * (0.03 + length * t) + Vector((0, 0, rise * length * t - 1.35 * length * t * t)) for t in [j / 11 for j in range(12)]]
        tint = green(0.75, 1.35)
        for j in range(1, 12):
            along = (stem[j] - stem[j - 1]).normalized()
            side = along.cross(Vector((0, 0, 1))).normalized()
            long = 0.1 * math.sin(math.pi * (0.2 + 0.78 * j / 12))
            for s in (-1, 1):
                p.leaf([stem[j], stem[j] + (side * s + along * 0.4) * long * 0.55, stem[j] + (side * s + along * 0.4) * long - Vector((0, 0, long * 0.25))], [0.009, 0.013, 0.001], tint=tint)
        p.leaf(stem, [0.004] * 12, tint=tint)
    return p.done()


def bigleaf():
    """Large split leaves on long stems."""
    p = Piece("bigleaf")
    pot(p, 0.22, 0.34, "stone", 0.9)
    for i in range(13):
        a = math.tau * i * 0.382
        out, tall, far = Vector((math.cos(a), math.sin(a), 0)), rng.uniform(0.45, 1.15), rng.uniform(0.18, 0.5)
        base = Vector((0, 0, 0.3)) + out * 0.03
        stem = [base + out * far * t * t + Vector((0, 0, tall * (1.25 * t - 0.25 * t * t))) for t in [j / 6 for j in range(7)]]
        p.tube("leaf", stem, 0.009, sides=6, tint=(0.8, 0.9, 0.5))
        size, tint = rng.uniform(0.17, 0.27), green(0.7, 1.2)
        way = (out + Vector((0, 0, -0.55 + rng.uniform(-0.2, 0.4)))).normalized()
        side = way.cross(Vector((0, 0, 1))).normalized()
        up = side.cross(way)
        # A heart, cut in from its edge between the ribs
        part = bmesh.new()
        spine = [part.verts.new(stem[-1] + way * size * 2 * t + up * 0.12 * size * math.sin(math.pi * t)) for t in [k / 12 for k in range(13)]]
        for s in (-1, 1):
            rim = []
            for k in range(13):
                t = k / 12
                w = size * 0.95 * math.sqrt(max(0, math.sin(math.pi * min(1, 0.16 + 0.84 * t)))) * (1 if k in (0, 12) or k % 2 else 0.55)
                rim.append(part.verts.new(stem[-1] + way * (size * 2 * t - 0.25 * w * (1 - t) + 0.1 * w) + side * s * w - up * w * 0.28 + up * 0.12 * size * math.sin(math.pi * t)))
            for k in range(12):
                order = (spine[k], spine[k + 1], rim[k + 1], rim[k])
                part.faces.new(order if s < 0 else order[::-1])
        p.take(part, "leaf", tint=tint)
    return p.done()


def shrub():
    """A small tree cut to a ball."""
    p = Piece("shrub")
    p.box("wood", (0.42, 0.42, 0.36), (0, 0, 0.03), tint=0.8, bevel=0.012)
    for x in (-0.2, 0.2):
        for y in (-0.2, 0.2):
            p.box("wood", (0.05, 0.05, 0.42), (x, y, 0), tint=0.95)
            p.lathe("brass", [(0.008, 0), (0.022, 0.02), (0.004, 0.045)], (x, y, 0.42), sides=10)
    p.box("soil", (0.36, 0.36, 0.02), (0, 0, 0.385), bevel=0.003)
    p.tube("wood", [(0, 0, 0.38), (0.012, 0.01, 0.6), (-0.01, 0, 0.8), (0, 0, 1.05)], [0.022, 0.019, 0.018, 0.012], tint=(1, 0.95, 0.8))
    for i in range(620):
        z = 1 - 2 * (i + 0.5) / 620
        a = i * 2.39996
        r = math.sqrt(1 - z * z)
        n = Vector((r * math.cos(a), r * math.sin(a), z))
        at = Vector((0, 0, 1.12)) + n * rng.uniform(0.2, 0.27)
        side = n.orthogonal().normalized()
        way = (n * 0.7 + Matrix.Rotation(rng.random() * math.tau, 3, n) @ side).normalized()
        p.leaf([at, at + way * 0.035, at + way * 0.07], [0.006, 0.021, 0.001], n, tint=green(0.55, 1.3))
    return p.done()


wanted = sys.argv[sys.argv.index("--") + 2:] if "--" in sys.argv else []
things = [make() for make in (armchair, sofa, loveseat, desk, chair, roundtable, globe, ladder, lectern, clock, cabinet, chest, fireplace, column, bust, candelabrum, palm, fern, bigleaf, shrub)
          if not wanted or make.__name__ in wanted]
for thing in things:
    size = thing.dimensions * UNIT
    print(f"{thing.name}: {len(thing.data.polygons)} triangles, {size.x:.2f} x {size.y:.2f} x {size.z:.2f} m")
if not wanted:
    bpy.ops.export_scene.gltf(filepath=OUT, export_format="GLB", export_yup=True, export_apply=False, export_tangents=True, export_animations=False, export_vertex_color="ACTIVE",
                              export_materials="EXPORT", export_image_format="NONE")
    print("written", os.path.getsize(OUT) // 1024, "KB")

if "--" in sys.argv:
    scene = bpy.context.scene
    for i, thing in enumerate(things):
        thing.location = ((i % 7) * 1.05, -(i // 7) * 2.0, 0)
        thing.rotation_euler = (0, 0, -0.45)
    camera = bpy.data.objects.new("camera", bpy.data.cameras.new("camera"))
    camera.data.type, camera.data.ortho_scale = "ORTHO", 7.6 if not wanted else 1.25 * min(len(wanted), 4)
    camera.location, camera.rotation_euler = (3.15, -12, 7.0), (math.radians(63), 0, 0)
    if wanted:
        for i, thing in enumerate(things):
            thing.location = (i % 4 * 1.15, -(i // 4) * 1.6, 0)
        camera.location = (0.575 * (min(len(wanted), 4) - 1), -12, 6.4)
    scene.collection.objects.link(camera)
    scene.camera = camera
    for at, power, size in (((0, -7, 6), 700, 3), ((8, -5, 4), 250, 3)):
        light = bpy.data.objects.new("light", bpy.data.lights.new("light", "AREA"))
        light.data.energy, light.data.size, light.location = power, size, at
        light.rotation_euler = (Vector((3, -2, 0)) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
        scene.collection.objects.link(light)
    bpy.ops.mesh.primitive_plane_add(size=40)
    scene.world = bpy.data.worlds.new("world")
    scene.world.color = (0.08, 0.08, 0.09)
    scene.render.engine, scene.cycles.samples = "CYCLES", 24
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y, scene.render.filepath = 1700, 1300, os.path.abspath(sys.argv[sys.argv.index("--") + 1])
    bpy.ops.render.render(write_still=True)
