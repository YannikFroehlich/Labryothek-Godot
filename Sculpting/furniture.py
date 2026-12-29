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
    "drape": (0.2, 0.02, 0.03), "steel": (0.5, 0.5, 0.5), "gem": (0.9, 0.5, 0.1), "log": (0.06, 0.04, 0.03), "bone": (0.6, 0.52, 0.38), "glass": (0.3, 0.4, 0.38), "petal": (0.8, 0.75, 0.7), "folio": (0.7, 0.6, 0.42), "brick": (0.25, 0.08, 0.05), "starchart": (0.05, 0.08, 0.2),
}


def material(name):
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.use_backface_culling = name not in ("leaf", "drape", "petal", "folio")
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

    def take(self, part, look, at=(0, 0, 0), turn=(0, 0, 0), tint=1.0, grain=None, smooth=True, lit=0.0, uv=None):
        """Adds a mesh. The texture is laid on from the six sides, its grain along the longest side, or by uv(corner).
        tint: also a function of the corner.
        lit: how much light it gets, instead of finding out."""
        slot = self.slot(look)
        part.normal_update()
        size = [max(v.co[i] for v in part.verts) - min(v.co[i] for v in part.verts) for i in range(3)]
        grain = size.index(max(size)) if grain is None else grain
        shift = (rng.random() * 5, rng.random() * 5)
        place = Matrix.LocRotScale(Vector(at), Euler(turn), None)
        new = {v: self.bm.verts.new(place @ v.co) for v in part.verts}
        look_of = tint if callable(tint) else lambda _, same=tint if isinstance(tint, (tuple, list)) else (tint, tint, tint): same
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
                loop[self.uv].uv = uv(old.vert.co) if uv else (old.vert.co[u] / UNIT + shift[0], old.vert.co[v] / UNIT + shift[1])
                loop[self.tint] = (*look_of(old.vert.co), 1)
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

    def prism(self, look, outline, front, back, at=(0, 0, 0), turn=(0, 0, 0), tint=1.0, bevel=0.008, smooth=True):
        """An outline of (x, z), going round any way, as thick as from front to back."""
        part = bmesh.new()
        ends = [[part.verts.new((x, y, z)) for x, z in outline] for y in (front, back)]
        part.faces.new(ends[0])
        part.faces.new(ends[1][::-1])
        for k in range(len(outline)):
            j = (k + 1) % len(outline)
            part.faces.new((ends[0][j], ends[0][k], ends[1][k], ends[1][j]))
        bmesh.ops.recalc_face_normals(part, faces=part.faces[:])
        if bevel:
            bmesh.ops.bevel(part, geom=part.edges[:], offset=bevel, segments=2, profile=0.5, affect="EDGES")
        self.take(part, look, at, turn, tint, smooth=smooth)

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
        bmesh.ops.recalc_face_normals(self.bm, faces=[f for f in self.bm.faces if self.slots[f.material_index] not in ("leaf", "drape", "petal", "folio")])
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


TABLE = 0.8  # its radius, and how high it is


def roundtable():
    """Large enough to hide below; its cloth is a piece of its own, so the game can lift it."""
    p = Piece("roundtable")
    r = TABLE
    p.lathe("wood", [(0.02, 0.75), (r - 0.05, 0.75), (r - 0.02, 0.765), (r - 0.005, 0.785), (r - 0.02, 0.8), (0.02, 0.8)], sides=56, tint=1.0)
    for i in range(16):  # the frame under it, bent of short pieces
        a = math.tau * (i + 0.5) / 16
        p.box("wood", (0.255, 0.026, 0.09), (math.cos(a) * 0.64, math.sin(a) * 0.64, 0.66), (0, 0, a + math.pi / 2), 0.004, tint=rng.uniform(0.7, 0.85), grain=0)
    for a in (math.pi / 4, 3 * math.pi / 4):
        p.box("wood", (1.24, 0.06, 0.05), (0, 0, 0.7), (0, 0, a), 0.006, tint=0.7, grain=0)
    for i in range(4):  # between them there is room to crawl through
        a = math.tau * (i + 0.5) / 4
        x, y = math.cos(a) * 0.64, math.sin(a) * 0.64
        p.box("wood", (0.075, 0.075, 0.16), (x, y, 0.59), (0, 0, a), 0.008, tint=0.85, grain=2)
        p.lathe("wood", [(0.02, 0), (0.034, 0.012), (0.036, 0.035), (0.02, 0.055), (0.026, 0.08), (0.022, 0.2), (0.036, 0.36), (0.045, 0.44), (0.038, 0.5), (0.022, 0.53), (0.036, 0.555), (0.036, 0.6)], (x, y, 0), sides=18, tint=0.8)
    p.book((-0.35, 0.25, 0.81), 0.5, (0.2, 0.28, 0.05))
    p.book((-0.34, 0.27, 0.86), 0.1, (0.17, 0.24, 0.04))
    p.book((-0.35, 0.26, 0.9), -0.3, (0.15, 0.21, 0.03))
    for side in (-1, 1):  # an open one
        p.cushion("paper", (0.15, 0.22, 0.02), (0.1 + side * 0.075, -0.32, 0.826), (0, side * 0.09, 0), puff=0.3, round=0.3, cuts=5)
    p.box("cover", (0.33, 0.24, 0.006), (0.1, -0.32, 0.81), bevel=0.002, tint=(0.5, 0.6, 1))
    for i in range(4):
        p.box("paper", (0.18, 0.25, 0.0015), (0.42 + rng.uniform(-0.04, 0.04), 0.05 + rng.uniform(-0.04, 0.04), 0.811 + i * 0.0016), (0, 0, rng.uniform(-0.5, 0.5)), 0.0003, rng.uniform(0.8, 1.05))
    p.lathe("brass", [(0.06, 0), (0.06, 0.006), (0.012, 0.02), (0.014, 0.07), (0.028, 0.08), (0.02, 0.09)], (0.12, 0.3, 0.81), sides=16)
    p.candle((0.12, 0.3, 0.9), 0.12)
    return p.done()


def tablecloth():
    """Lies on the table and falls in folds to a hand above the floor; one thin layer, seen from both sides. Its v runs from the edge of the table (0) to the hem (1)."""
    p = Piece("tablecloth")
    sides, r = 208, TABLE
    part, rows, down = bmesh.new(), [], {}
    lines = [(0.02, 0.806, 0, 0), (r * 0.5, 0.806, 0, 0), (r - 0.06, 0.806, 0, 0), (r - 0.012, 0.805, 0.02, 0), (r + 0.004, 0.795, 0.15, 0.02)]
    lines += [(r + 0.006 + 0.03 * t ** 0.7, 0.795 - 0.6 * t, 0.15 + 0.95 * t ** 0.6, t) for t in np.linspace(0.06, 1, 13)]
    for radius, z, fold, t_ in lines:
        ring = []
        for i in range(sides):
            a = math.tau * i / sides
            deep = fold * (0.032 * math.sin(a * 17 + 1.3 * math.sin(a * 3)) + 0.012 * math.sin(a * 8 + 2) + 0.006 * math.sin(a * 41 + 3 * math.sin(a * 5)))
            hem = 0.018 * math.sin(a * 4 + 0.7) * t_
            v = part.verts.new(((radius + deep) * math.cos(a), (radius + deep) * math.sin(a), z + hem))
            down[v] = t_
            ring.append(v)
        rows.append(ring)
    faces = []
    for low, high in zip(rows, rows[1:]):
        for i in range(sides):
            faces.append(part.faces.new((low[i], high[i], high[(i + 1) % sides], low[(i + 1) % sides])))
    part.faces.new(rows[0])
    before = len(p.bm.faces)
    order = [[(math.atan2(v.co.y, v.co.x) / math.tau + 0.5, down[v]) for v in f.verts] for f in part.faces]
    p.take(part, "drape", grain=2)
    p.bm.faces.ensure_lookup_table()
    for f, uvs in zip(p.bm.faces[before:], order):  # round the table, not from the sides
        around = [u for u, _ in uvs]
        for loop, (u, v) in zip(f.loops, uvs):
            loop[p.uv].uv = (u + 1 if max(around) - u > 0.5 else u, 1 - v)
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


def grid(rows):
    """A surface through rows of points."""
    part = bmesh.new()
    rows = [[part.verts.new(q) for q in row] for row in rows]
    for low, high in zip(rows, rows[1:]):
        for k in range(len(low) - 1):
            part.faces.new((low[k], low[k + 1], high[k + 1], high[k]))
    return part


def open_book(p, at, slant):
    """Two thick halves that bend down into the fold, written on (Sculpting/folio.py), with a ribbon."""
    wide, tall, turn = 0.262, 0.36, (slant, 0, 0)

    def high(x):  # of the pages, from the fold outwards
        t = min(1, abs(x) / wide)
        return 0.008 + (0.05 if x < 0 else 0.042) * (1 - math.exp(-t * 9)) * (1 - 0.55 * t ** 1.6)

    p.box("leather", (0.555, 0.39, 0.007), at, turn, 0.003, 0.75)
    for sx in (-1, 1):
        for sy in (-1, 1):  # metal on the corners of the cover
            p.box("brass", (0.045, 0.045, 0.0095), Vector(at) + Matrix.Rotation(slant, 3, "X") @ Vector((sx * 0.257, sy * 0.175, -0.001)), turn, 0.002, 0.7)
    across = [wide * (k / 22) ** 1.5 for k in range(23)]
    for side in (-1, 1):
        xs = [side * x for x in across]
        # Read from the front, so the lines run from left to right
        order = xs if side > 0 else xs[::-1]
        p.take(grid([[(x, y, high(x)) for x in order] for y in np.linspace(-tall / 2, tall / 2, 9)]), "folio", at, turn, lit=1.0,
               uv=lambda q: ((q.x + wide) / (2 * wide), (q.y + tall / 2) / tall), tint=lambda q: (0.45 + 0.55 * min(1, abs(q.x) / 0.035),) * 3)
        # The cut edges: many sheets, seldom flush
        sheets = 14
        for edge in ("out", "low", "up"):
            rows = []
            for k in range(sheets + 1):
                t = k / sheets
                off = 0 if k == sheets else -0.0012 * (k % 2) + 0.004 * (1 - t) * (edge == "out")
                if edge == "out":
                    rows.append([(side * (wide + off), y, 0.007 + (high(wide * side) - 0.007) * t) for y in (-tall / 2, tall / 2)])
                else:
                    s = -1 if edge == "low" else 1
                    rows.append([(x, s * (tall / 2 + off), 0.007 + (high(x) - 0.007) * t) for x in order])
            p.take(grid(rows), "folio", at, turn, lit=0.8, uv=lambda q: (0.06, 0.5), tint=lambda q, r=random.Random(3): (0.62 + 0.3 * (round(q.z * 2000) % 3 == 0),) * 3)
    # One sheet does not lie flat
    p.take(grid([[(x, y, high(x) + 0.03 * math.sin(math.pi * min(1, x / wide) * 0.62) ** 2 * (0.75 + 0.6 * y / tall) + 0.0008) for x in [wide * 0.985 * (k / 16) ** 1.3 for k in range(17)]] for y in np.linspace(-tall / 2 + 0.002, tall / 2 - 0.002, 9)]),
           "folio", at, turn, lit=1.0, uv=lambda q: ((q.x + wide) / (2 * wide), (q.y + tall / 2) / tall), tint=lambda q: (0.45 + 0.55 * min(1, abs(q.x) / 0.035),) * 3)
    # The ribbon comes out of the fold, lies over the left page and hangs over the edge
    line = [Vector((-0.004 - 0.05 * t + 0.012 * math.sin(6 * t), tall / 2 - (tall + 0.012) * t, 0)) for t in np.linspace(0, 1, 26)]
    line = [Vector((q.x, q.y, high(q.x) + 0.0015)) for q in line] + [line[-1] + Vector((-0.002 * k + 0.004 * math.sin(k), -0.006 - 0.004 * k, high(line[-1].x) - 0.004 - 0.017 * k)) for k in range(1, 9)]
    band = bmesh.new()
    rows = []
    for k, q in enumerate(line):
        way = (line[min(k + 1, len(line) - 1)] - line[max(k - 1, 0)]).normalized()
        flat = way.cross(Vector((0, -0.35 if k > 24 else 0, 1))).normalized() * 0.0085
        thick = flat.cross(way).normalized() * 0.0007
        rows.append([band.verts.new(q + s * flat + u * thick) for s, u in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
    for low, up in zip(rows, rows[1:]):
        for k in range(4):
            band.faces.new((low[k], low[(k + 1) % 4], up[(k + 1) % 4], up[k]))
    band.faces.new(rows[0][::-1])
    band.faces.new(rows[-1])
    p.take(band, "wine", at, turn, tint=1.5)


def lectern():
    p = Piece("lectern")
    p.box("wood", (0.5, 0.46, 0.06), tint=0.75, bevel=0.02)
    p.lathe("wood", [(0.17, 0.06), (0.18, 0.1), (0.07, 0.18), (0.06, 0.3), (0.085, 0.5), (0.09, 0.62), (0.05, 0.85), (0.06, 0.95), (0.13, 1.02)], sides=8, tint=0.85)
    slant = 0.5
    p.box("wood", (0.62, 0.48, 0.035), (0, 0.02, 1.05), (slant, 0, 0), tint=1.05, bevel=0.012)
    p.box("wood", (0.62, 0.035, 0.05), (0, -0.19, 0.95), (slant, 0, 0), tint=0.9)
    open_book(p, (0, 0.02, 1.086), slant)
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


def volute(p, x, y, z, size, wide, look="stone", tint=1.0):
    """A bracket that rolls up below what it carries, seen from the side."""
    line = [(math.cos(a) * size * (0.42 - 0.052 * a), math.sin(a) * size * (0.42 - 0.052 * a)) for a in np.linspace(0, math.tau * 1.15, 30)]
    for part in range(3):
        off = (part - 1) * wide * 0.33
        p.tube(look, [(x + off, y - size * 0.35 - u, z - size * 0.42 + v) for u, v in line], [wide * (0.2 - 0.004 * k) for k in range(30)], sides=8, tint=tint)
    p.tube(look, [(x, y - size * 0.62, z - size * 0.5), (x, y - size * 0.4, z - size * 1.05), (x, y - size * 0.12, z - size * 1.7), (x, y, z - size * 2.3)], [wide * 0.48, wide * 0.42, wide * 0.33, wide * 0.2], sides=12, tint=tint * 0.95)


def log(p, a, b, thick, knots=3):
    """Split and burnt wood: its bark is torn, its ends are cut."""
    a, b = Vector(a), Vector(b)
    part, rows, around, along = bmesh.new(), [], 18, 22
    way = (b - a).normalized()
    side = way.orthogonal().normalized()
    up = way.cross(side)
    seed = rng.uniform(0, 50)
    for i in range(along + 1):
        t = i / along
        row = []
        for k in range(around):
            c = math.tau * k / around
            r = thick * (1 + 0.13 * math.sin(3 * c + seed) + 0.09 * math.sin(7 * c + 5 * t + seed) + 0.1 * math.sin(9 * t + 2 * c + seed) - 0.16 * max(0, math.sin(13 * c + 2 * math.sin(6 * t))) ** 4)
            r *= 0.94 if i in (0, along) else 1
            bend = up * 0.03 * math.sin(math.pi * t + seed)
            row.append(part.verts.new(a.lerp(b, t) + bend + (side * math.cos(c) + up * math.sin(c)) * r))
        rows.append(row)
    for low, high in zip(rows, rows[1:]):
        for k in range(around):
            part.faces.new((low[k], low[(k + 1) % around], high[(k + 1) % around], high[k]))
    part.faces.new(rows[0][::-1])
    part.faces.new(rows[-1])
    p.take(part, "log", tint=1.0, lit=0.9)


def fireplace():
    """Its back at y = 0.2; the game lights the fire. A carved mantel on two brackets, a deep hearth of old bricks, the fire on iron dogs."""
    p = Piece("fireplace")
    # The hearth: two steps
    p.box("stone", (2.1, 0.86, 0.06), (0, -0.2, 0), tint=0.7, bevel=0.018)
    for i in range(5):
        p.box("stone", (0.385, 0.7, 0.05), (-0.78 + i * 0.39, -0.14, 0.055), tint=rng.uniform(0.75, 0.95), bevel=0.01)
    # Its inside: bricks in rows, drawn together towards the back
    for row in range(17):
        z = 0.105 + row * 0.073
        for side in (-1, 1):
            for k in range(2):
                p.box("brick", (0.17, 0.05, 0.066), (side * (0.545 - 0.03 - k * 0.06), -0.06 + k * 0.17 + (0.04 if row % 2 else 0), z), (0, 0, math.pi / 2 + side * 0.33), 0.006, tint=rng.uniform(0.5, 0.95) * (1 - 0.03 * row), grain=0)
        for k in range(-4, 5):
            if abs(k * 0.125 + (0.0625 if row % 2 else 0)) < 0.5:
                p.box("brick", (0.119, 0.05, 0.066), (k * 0.125 + (0.0625 if row % 2 else 0), 0.17 + rng.uniform(-0.006, 0.006), z), (0, 0, 0), 0.006, tint=rng.uniform(0.4, 0.85) * (1 - 0.035 * row), grain=0)
    p.box("brick", (1.3, 0.03, 1.4), (0, 0.19, 0.08), tint=0.1, bevel=0.002)
    p.box("brick", (1.2, 0.36, 0.04), (0, 0.02, 1.33), tint=0.06, bevel=0.002)
    # An iron plate behind the fire with a sun on it
    p.box("iron", (0.6, 0.025, 0.5), (0, 0.13, 0.12), tint=0.6, bevel=0.01)
    p.lathe("iron", [(0.09, 0), (0.085, 0.015), (0.05, 0.022), (0.01, 0.026)], (0, 0.118, 0.38), (math.pi / 2, 0, 0), sides=24, tint=0.7)
    for i in range(12):
        a = math.tau * i / 12
        p.tube("iron", [(math.cos(a) * r, 0.112, 0.38 + math.sin(a) * r) for r in (0.1, 0.15, 0.19 if i % 2 else 0.17)], [0.012, 0.008, 0.002], sides=5, tint=0.7)
    # The jambs: panelled, on a foot
    for side in (-1, 1):
        x = side * 0.76
        p.box("stone", (0.4, 0.44, 0.17), (x, -0.02, 0.1), tint=0.85, bevel=0.022)
        p.box("stone", (0.36, 0.4, 0.05), (x, -0.02, 0.265), tint=0.95, bevel=0.018)
        p.box("stone", (0.32, 0.36, 1.12), (x, 0, 0.3), tint=0.88, bevel=0.012, grain=2)
        for dx, w, z, h in ((-0.115, 0.04, 0.36, 0.66), (0.115, 0.04, 0.36, 0.66), (0, 0.27, 0.34, 0.04), (0, 0.27, 1.0, 0.04)):
            p.box("stone", (w, 0.03, h), (x + dx, -0.185, z), tint=1.05, bevel=0.012)
        for k in range(5):  # leaves climb up in the panel
            z = 0.44 + k * 0.115
            for s in (-1, 1):
                p.leaf([(x, -0.186, z), (x + s * 0.035, -0.2, z + 0.045), (x + s * 0.065, -0.196, z + 0.085), (x + s * 0.06, -0.186, z + 0.12)], [0.006, 0.022, 0.017, 0.002], Vector((0, -1, 0)), (1.1, 1.1, 1.1), 0.35, "stone")
        p.tube("stone", [(x, -0.188, 0.4), (x, -0.192, 0.98)], 0.007, sides=6, tint=1.1)
        volute(p, x, -0.17, 1.44, 0.2, 0.24, tint=1.05)
    # The arch over the opening, with a keystone
    for i in range(9):
        key = i == 4
        a, b = math.pi * i / 9 + 0.006, math.pi * (i + 1) / 9 - 0.006
        inner, outer = (0.56, 0.17 if not key else 0.15), (0.74, 0.31 if not key else 0.335)
        p.prism("stone", [(r[0] * math.cos(c), 1.06 + r[1] * math.sin(c)) for r, c in ((inner, b), (inner, (a + b) / 2), (inner, a), (outer, a), (outer, b))], -0.215 if key else -0.19, 0.16, tint=1.05 if key else rng.uniform(0.82, 1.0), bevel=0.01)
    for side in (-1, 1):
        p.box("stone", (0.22, 0.3, 0.32), (side * 0.52, 0.02, 1.16), tint=0.8, bevel=0.006)
    # The frieze: a wreath between two garlands
    p.box("stone", (1.72, 0.36, 0.24), (0, 0, 1.4), tint=0.92, bevel=0.012)
    p.tube("stone", [(0.085 * math.cos(a), -0.195, 1.52 + 0.085 * math.sin(a)) for a in np.linspace(0, math.tau, 25)], 0.016, sides=8, tint=1.1)
    for i in range(18):
        a = math.tau * i / 18
        p.leaf([(0.085 * math.cos(a), -0.2, 1.52 + 0.085 * math.sin(a)), (0.105 * math.cos(a + 0.2), -0.218, 1.52 + 0.105 * math.sin(a + 0.2)), (0.115 * math.cos(a + 0.42), -0.205, 1.52 + 0.115 * math.sin(a + 0.42))], [0.012, 0.016, 0.002], Vector((0, -1, 0)), (1.1, 1.1, 1.1), 0.35, "stone")
    p.lathe("stone", [(0.05, 0), (0.045, 0.014), (0.02, 0.022), (0.004, 0.03)], (0, -0.18, 1.52), (math.pi / 2, 0, 0), sides=20, tint=1.1)
    for side in (-1, 1):
        for swag in range(2):
            x0, x1 = side * (0.13 + swag * 0.22), side * (0.35 + swag * 0.22)
            line = [(x0 + (x1 - x0) * t, -0.192, 1.575 - 0.32 * t * (1 - t)) for t in np.linspace(0, 1, 12)]
            p.tube("stone", line, [0.008 + 0.018 * math.sin(math.pi * t) for t in np.linspace(0, 1, 12)], sides=8, tint=1.05)
            for t in range(1, 11):
                p.lathe("stone", [(0.013, 0), (0.012, 0.008), (0.003, 0.014)], Vector(line[t]) + Vector((rng.uniform(-0.006, 0.006), -0.012, rng.uniform(-0.01, 0.01))), (math.pi / 2, 0, 0), sides=8, tint=1.12)
            p.lathe("stone", [(0.018, 0), (0.015, 0.014), (0.003, 0.02)], (x1, -0.186, 1.58), (math.pi / 2, 0, 0), sides=12, tint=1.1)
    # The mantel in three steps, with teeth below
    p.box("stone", (1.84, 0.44, 0.045), (0, -0.03, 1.635), tint=0.98, bevel=0.014)
    for i in range(27):
        p.box("stone", (0.038, 0.05, 0.042), (-0.884 + i * 0.068, -0.245, 1.643), tint=1.05, bevel=0.005)
    p.box("stone", (1.98, 0.54, 0.05), (0, -0.06, 1.68), tint=1.0, bevel=0.02)
    p.box("wood", (2.1, 0.6, 0.055), (0, -0.07, 1.73), tint=0.95, bevel=0.022)
    # The chimney: a framed panel with a shield, above it cut stones
    p.box("stone", (1.5, 0.3, 0.08), (0, 0.05, 1.785), tint=0.85, bevel=0.015)
    p.box("stone", (1.34, 0.24, 1.35), (0, 0.08, 1.86), tint=0.8, bevel=0.01, grain=2)
    for side in (-1, 1):
        p.lathe("stone", [(0.075, 0), (0.08, 0.05), (0.055, 0.075), (0.058, 0.55), (0.05, 1.1), (0.075, 1.14), (0.085, 1.2), (0.085, 1.25)], (side * 0.6, -0.03, 1.9), sides=24, tint=1.0, flutes=8)
        p.box("stone", (0.06, 0.03, 1.0), (side * 0.43, -0.045, 2.0), tint=1.0, bevel=0.012)
    for z in (1.98, 2.98):
        p.box("stone", (0.92, 0.03, 0.06), (0, -0.045, z), tint=1.0, bevel=0.012)
    p.box("stone", (1.56, 0.36, 0.06), (0, 0.03, 3.17), tint=0.95, bevel=0.015)
    p.box("stone", (1.66, 0.42, 0.06), (0, 0.02, 3.225), tint=1.0, bevel=0.022)
    z, k = 3.285, 0
    while z < 7.2:
        half, high = 0.68, 0.29
        cuts = [-half] + sorted(rng.uniform(-half * 0.45, half * 0.45) + shift for shift in ((-half * 0.45, half * 0.35) if k % 2 else (0,))) + [half]
        for a, b in zip(cuts, cuts[1:]):
            p.box("stone", (b - a - 0.006, 0.3 + rng.uniform(-0.012, 0.012), high - 0.006), ((a + b) / 2, 0.05, z), tint=rng.uniform(0.68, 0.98), bevel=0.012, grain=0)
        z, k = z + high, k + 1
    p.box("stone", (1.3, 0.2, 5.4), (0, 0.09, 1.78), tint=0.35, bevel=0.002)
    shield = bmesh.new()
    edge = [(0, -0.3), (0.13, -0.2), (0.21, -0.06), (0.23, 0.12), (0.23, 0.28), (0.12, 0.25), (0, 0.29)]
    edge += [(-x, y) for x, y in edge[1:-1][::-1]]
    rings = [[shield.verts.new((x * m, y, z * m)) for x, z in edge] for m, y in ((1, 0.04), (1, 0), (0.86, -0.03), (0.8, -0.012), (0.4, -0.034))]
    for a, b in zip(rings, rings[1:]):
        for i in range(len(edge)):
            shield.faces.new((a[i], a[(i + 1) % len(edge)], b[(i + 1) % len(edge)], b[i]))
    shield.faces.new(rings[-1])
    p.take(shield, "marble", (0, -0.07, 2.52), tint=0.7)
    for side in (-1, 1):  # an open book and a key on it
        p.cushion("marble", (0.11, 0.02, 0.13), (side * 0.056, -0.105, 2.57), (0, 0, side * 0.25), puff=0.2, tint=0.85, cuts=5)
    p.tube("marble", [(0, -0.105, 2.46), (0, -0.11, 2.33)], 0.009, tint=0.85)
    p.tube("marble", [(0.024 * math.cos(a), -0.107, 2.48 + 0.024 * math.sin(a)) for a in np.linspace(0, math.tau, 11)], 0.007, sides=6, tint=0.85)
    # Fire dogs with brass heads, the logs across them, more behind and on top
    for x in (-0.27, 0.27):
        p.tube("iron", [(x, 0.09, 0.105), (x, 0.09, 0.19), (x, -0.16, 0.19), (x, -0.22, 0.17), (x, -0.23, 0.21)], 0.016, sides=8)
        for s in (-1, 1):
            p.tube("iron", [(x, -0.23, 0.2), (x + s * 0.05, -0.24, 0.17), (x + s * 0.085, -0.25, 0.112)], 0.014, sides=8)
        p.tube("iron", [(x, -0.23, 0.2), (x, -0.23, 0.4)], [0.014, 0.011], sides=10)
        p.lathe("brass", [(0.012, 0), (0.024, 0.012), (0.014, 0.024), (0.036, 0.05), (0.04, 0.075), (0.03, 0.1), (0.01, 0.115), (0.013, 0.125), (0.003, 0.14)], (x, -0.23, 0.39), sides=18)
    log(p, (-0.4, -0.07, 0.262), (0.38, -0.1, 0.258), 0.062)
    log(p, (-0.36, 0.06, 0.258), (0.41, 0.03, 0.262), 0.058)
    log(p, (-0.31, -0.05, 0.365), (0.3, 0.05, 0.375), 0.053)
    log(p, (-0.18, -0.1, 0.17), (0.12, 0.08, 0.47), 0.034)
    log(p, (0.24, -0.09, 0.14), (0.03, 0.05, 0.5), 0.03)
    # A bed of ash and embers
    ash, steps = bmesh.new(), 26
    grid = [[ash.verts.new((-0.46 + 0.92 * i / steps, -0.2 + 0.36 * j / steps, 0.1 + 0.055 * max(0, 1 - (2 * i / steps - 1) ** 2) * max(0, 1 - (2 * j / steps - 1) ** 2) * rng.uniform(0.75, 1.2))) for j in range(steps + 1)] for i in range(steps + 1)]
    for i in range(steps):
        for j in range(steps):
            ash.faces.new((grid[i][j], grid[i + 1][j], grid[i + 1][j + 1], grid[i][j + 1]))
    p.take(ash, "glow", tint=0.75, lit=0.9)
    for _ in range(90):
        a, r = rng.random() * math.tau, math.sqrt(rng.random())
        size = rng.uniform(0.02, 0.05)
        p.box("glow", (size, size * 0.9, size * 0.7), (0.4 * r * math.cos(a), -0.02 + 0.14 * r * math.sin(a), 0.115 + 0.045 * (1 - r)), (rng.random(), rng.random(), rng.random() * 3), size * 0.25, rng.uniform(0.4, 1.2))
    p.flames = [(-0.25, -0.02, 0.24), (-0.08, -0.05, 0.27), (0.1, -0.01, 0.29), (0.26, -0.03, 0.23), (0.0, 0.05, 0.32)]
    # What stands about: a vase, a pair of candlesticks that nobody lit, books, and the irons
    p.lathe("clay", [(0.05, 0), (0.052, 0.012), (0.035, 0.025), (0.06, 0.045), (0.085, 0.075), (0.092, 0.11), (0.08, 0.145), (0.05, 0.175), (0.034, 0.2), (0.032, 0.225), (0.045, 0.25), (0.05, 0.255)], (0.52, -0.16, 1.785), tint=(0.5, 0.7, 1.4))
    for x in (-0.86, 0.86):
        p.lathe("brass", [(0.055, 0), (0.055, 0.008), (0.016, 0.025), (0.012, 0.06), (0.024, 0.08), (0.012, 0.1), (0.012, 0.19), (0.034, 0.21), (0.022, 0.23)], (x, -0.15, 1.785), sides=18)
        p.lathe("wax", [(0.016, 0), (0.017, 0.05), (0.013, 0.11)], (x, -0.15, 2.01), sides=10)
    p.book((-0.5, -0.14, 1.785), 0.2, (0.17, 0.24, 0.045))
    p.book((-0.49, -0.15, 1.83), -0.15, (0.15, 0.21, 0.035))
    p.lathe("iron", [(0.1, 0), (0.1, 0.012), (0.02, 0.03), (0.012, 0.05), (0.012, 0.62), (0.02, 0.64), (0.012, 0.68)], (0.88, -0.42, 0.06), sides=16)
    for i, a in enumerate((0.5, 2.6, 4.4)):
        x, y = 0.88 + math.cos(a) * 0.06, -0.42 + math.sin(a) * 0.06
        p.tube("iron", [(x, y, 0.13), (x, y, 0.68)], 0.007, sides=7)
        p.lathe("brass", [(0.006, 0), (0.014, 0.01), (0.012, 0.05), (0.018, 0.065), (0.004, 0.085)], (x, y, 0.67), sides=10)
        if i < 2:
            p.box("iron", ((0.09, 0.012, 0.13), (0.03, 0.012, 0.05))[i], (x, y, 0.1), (0, 0, a), 0.004)
    p.tube("brass", [(0.88 + 0.06 * math.cos(a), -0.42 + 0.06 * math.sin(a), 0.62) for a in np.linspace(0, math.tau, 17)], 0.006, sides=6)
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
        # A heart, split between the ribs into fingers with round tips
        long, half = size * 1.75, size * 0.95
        hang, roll = rng.uniform(0.25, 0.5), rng.uniform(-0.25, 0.25)

        def on(t, s, sign, puff):  # t along the middle rib, s outwards, 0 to 1
            w = half * 1.18 * max(0, 1 - t ** 1.5) ** 0.85 * (0.78 + 0.22 * min(1, t * 4))
            fore = long * (t + s ** 1.3 * (0.3 * min(1, t * 2.2) * (1 - t * 0.6) - 0.24 * (1 - t) ** 4))
            bend = -hang * size * (fore / long) ** 2 - 0.3 * w * s * s + 0.16 * w * s + puff * size * 0.045 + roll * sign * w * s
            return stem[-1] + way * fore + side * sign * w * s + up * bend

        fingers = 5
        for sign in (-1, 1):
            for f in range(fingers):
                t0, t1 = 0.94 * f / fingers, 0.94 * (f + 1) / fingers
                split, far = rng.uniform(0.38, 0.55), rng.uniform(0.93, 1.02)
                rows = []
                for k in range(13):
                    s = far * k / 12
                    slim = 1 - 0.17 * min(1, max(0, (s - split) / 0.12)) if s < 0.8 * far else 0.83 * math.sqrt(max(0.0004, 1 - ((s / far - 0.8) / 0.2) ** 2))
                    row = []
                    for v in (-1, -0.6, -0.1, 0, 0.1, 0.6, 1):
                        t = (t0 + t1) / 2 + v * slim * (t1 - t0) / 2
                        row.append(on(t, s, sign, (1 - v * v) * min(1, s * 4) - (0.35 if v == 0 else 0)))
                    rows.append(row if sign > 0 else row[::-1])
                near = [r_[3].copy() for r_ in rows]
                p.take(grid(rows), "leaf", tint=lambda q, near=near, tint=tint: tuple(c * (1 + 0.55 * max(0, 1 - min((q - n).length for n in near) / 0.006)) for c in tint))
            tip = [[on(t, s, sign, 0.0) for t in (0.94, 0.965, 0.985, 1.0)] for s in (0, 0.35, 0.7, 1)]
            p.take(grid(tip if sign > 0 else tip[::-1]), "leaf", tint=tint)
        p.tube("leaf", [on(t, 0, 1, -0.2) for t in np.linspace(0, 0.98, 9)], [0.0055 * (1 - 0.8 * k / 9) for k in range(9)], sides=5, tint=(0.95, 1.0, 0.6))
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


def snakeplant():
    """Stiff blades that stand upright."""
    p = Piece("snakeplant")
    pot(p, 0.17, 0.26, "stone", 0.75)
    for i in range(26):
        a, r = i * 2.39996, 0.012 + 0.11 * math.sqrt(i / 26)
        out, tall = Vector((math.cos(a), math.sin(a), 0)), rng.uniform(0.45, 0.95) * (1.1 - r * 2)
        face = Matrix.Rotation(rng.uniform(-0.8, 0.8), 3, "Z") @ out
        lean, twist = rng.uniform(0.05, 0.22), rng.uniform(-0.03, 0.03)
        line = [Vector((0, 0, 0.21)) + out * (r + lean * t * t * tall) + Vector((-out.y, out.x, 0)) * twist * math.sin(3 * t) + Vector((0, 0, tall * t)) for t in np.linspace(0, 1, 9)]
        p.leaf(line, [0.02, 0.03, 0.036, 0.038, 0.037, 0.034, 0.028, 0.017, 0.001], face, green(0.55, 0.95), 0.3)
        for s in (-1, 1):  # a pale rim
            side = Vector((-face.y, face.x, 0)) * s
            p.tube("leaf", [q + side * w + face * w * 0.3 for q, w in zip(line, (0.02, 0.03, 0.036, 0.038, 0.037, 0.034, 0.028, 0.017, 0.001))], 0.0022, sides=3, tint=(3.2, 2.0, 1.2))
    return p.done()


def ficus():
    """A small tree with a braided trunk."""
    p = Piece("ficus")
    p.lathe("clay", [(0.17, 0), (0.19, 0.02), (0.235, 0.3), (0.25, 0.32), (0.25, 0.36), (0.23, 0.37), (0.22, 0.32)], sides=28, tint=(0.8, 0.95, 1.05))
    p.lathe("soil", [(0.22, 0.32), (0.01, 0.35)], sides=16)
    for k in range(3):
        p.tube("wood", [(0.028 * math.cos(math.tau * k / 3 + 5.5 * t), 0.028 * math.sin(math.tau * k / 3 + 5.5 * t), 0.33 + 0.85 * t) for t in np.linspace(0, 1, 26)], 0.021, sides=9, tint=(1.5, 1.3, 1.05))
    tips = []
    for i in range(17):
        a, rise = i * 2.39996, rng.uniform(0.1, 1.2)
        out, long = Vector((math.cos(a), math.sin(a), 0)), rng.uniform(0.25, 0.42)
        line = [Vector((0, 0, 1.08 + 0.01 * i)) + out * long * t * math.cos(rise * 0.8) + Vector((0, 0, long * 1.5 * t * math.sin(rise) - 0.12 * t * t)) for t in np.linspace(0, 1, 6)]
        p.tube("wood", line, [0.009, 0.008, 0.007, 0.005, 0.004, 0.002], sides=5, tint=(1.2, 1.1, 0.9))
        tips += [(line[j].lerp(line[j + 1], rng.random()), out) for j in range(1, 5) for _ in range(9)]
    for at, out in tips:
        way = (out * rng.uniform(0.2, 1) + Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.6, 0.5)))).normalized()
        size = rng.uniform(0.055, 0.09)
        p.leaf([at, at + way * size * 0.35, at + way * size * 0.75 - Vector((0, 0, 0.006)), at + way * size * 1.25 - Vector((0, 0, 0.022))], [0.003, size * 0.3, size * 0.26, 0.001], tint=green(0.6, 1.3))
    return p.done()


def ivystand():
    """Ivy that hangs down from a slender column."""
    p = Piece("ivystand")
    p.lathe("wood", [(0.17, 0), (0.17, 0.03), (0.12, 0.05), (0.05, 0.09), (0.045, 0.2), (0.065, 0.32), (0.04, 0.45), (0.045, 0.75), (0.06, 0.82), (0.16, 0.86), (0.17, 0.88), (0.17, 0.9), (0.02, 0.9)], sides=24, tint=0.85)
    p.lathe("clay", [(0.08, 0.9), (0.09, 0.91), (0.125, 1.03), (0.135, 1.05), (0.125, 1.08), (0.115, 1.05)], sides=24)
    p.lathe("soil", [(0.115, 1.05), (0.01, 1.07)], sides=14)
    for i in range(24):
        a, falls, far = i * 2.39996, rng.uniform(0.15, 0.95) ** 1.3, rng.uniform(0.15, 0.26)
        out = Vector((math.cos(a), math.sin(a), 0))
        line = []
        for t in np.linspace(0, 1, 16):
            over = min(1, t / 0.25)
            line.append(Vector((0, 0, 1.06)) + out * (far * math.sin(over * math.pi / 2) + 0.03 * math.sin(7 * t + i)) + Vector((-out.y, out.x, 0)) * 0.05 * math.sin(4 * t + 2 * i) + Vector((0, 0, 0.09 * math.sin(math.pi * min(1, t / 0.3)) - falls * max(0, t - 0.2))))
        p.tube("leaf", line, 0.0035, sides=4, tint=(1.0, 0.8, 0.5))
        for q in line[2:]:
            for _ in range(2):
                way = (out * rng.uniform(0.2, 1) + Vector((rng.uniform(-0.8, 0.8), rng.uniform(-0.8, 0.8), rng.uniform(-1, 0.2)))).normalized()
                s = rng.uniform(0.028, 0.05)
                p.leaf([q, q + way * s * 0.4, q + way * s, q + way * s * 1.7], [0.003, s * 0.75, s * 0.5, 0.001], tint=green(0.5, 1.2))
    return p.done()


def lily():
    """White flowers on long stems, the only bright thing here."""
    p = Piece("lily")
    pot(p, 0.17, 0.28, "clay", (0.45, 0.6, 1.1))
    for i in range(20):
        a, long = i * 2.39996, rng.uniform(0.35, 0.6)
        out, rise = Vector((math.cos(a), math.sin(a), 0)), rng.uniform(0.9, 1.7)
        line = [Vector((0, 0, 0.24)) + out * (0.03 + long * 0.75 * t) + Vector((0, 0, long * (rise * t - 1.0 * t * t))) for t in np.linspace(0, 1, 8)]
        p.leaf(line, [0.004, 0.006, 0.02, 0.036, 0.042, 0.036, 0.02, 0.001], tint=green(0.6, 1.05), fold=0.3)
    for i in range(7):
        a, tall = i * 2.39996 + 0.5, rng.uniform(0.6, 0.9)
        out = Vector((math.cos(a), math.sin(a), 0))
        line = [Vector((0, 0, 0.24)) + out * (0.02 + 0.2 * t * t) + Vector((0, 0, tall * t)) for t in np.linspace(0, 1, 7)]
        p.tube("leaf", line, 0.005, sides=5, tint=(0.8, 1, 0.6))
        way = (out * 0.8 + Vector((0, 0, 0.6))).normalized()
        side = way.orthogonal().normalized()
        for k in range(6):
            turned = Matrix.Rotation(math.tau * k / 6, 3, way) @ side
            p.leaf([line[-1], line[-1] + way * 0.035 + turned * 0.012, line[-1] + way * 0.075 + turned * 0.04, line[-1] + way * 0.085 + turned * 0.085], [0.004, 0.014, 0.017, 0.001], way, (1, 1, 1), 0.3, "petal")
        p.tube("petal", [line[-1], line[-1] + way * 0.07], [0.003, 0.004], sides=5, tint=(1.2, 0.8, 0.1))
    return p.done()


def dragontree():
    """Bare stems, each with a head of narrow leaves."""
    p = Piece("dragontree")
    p.box("wood", (0.38, 0.38, 0.32), (0, 0, 0.02), tint=0.7, bevel=0.012)
    for z in (0.05, 0.27):
        p.box("brass", (0.392, 0.392, 0.022), (0, 0, z), tint=0.8, bevel=0.003)
    p.box("soil", (0.34, 0.34, 0.02), (0, 0, 0.33), bevel=0.003)
    for k, (tall, a0) in enumerate(((1.35, 0.4), (0.95, 2.6), (0.6, 4.5))):
        lean = Vector((math.cos(a0), math.sin(a0), 0))
        trunk = [lean * (0.05 + 0.13 * t * t) + Vector((0, 0, 0.33 + (tall - 0.33) * t)) + Vector((0.012 * math.sin(9 * t), 0, 0)) for t in np.linspace(0, 1, 12)]
        p.tube("wood", trunk, [0.021 - 0.0005 * j + 0.002 * (j % 2) for j in range(12)], sides=9, tint=(1.6, 1.4, 1.2))
        for i in range(44):
            a, rise = i * 2.39996, 1.5 - 1.7 * i / 44
            out, long = Vector((math.cos(a), math.sin(a), 0)), rng.uniform(0.28, 0.42)
            line = [trunk[-1] - Vector((0, 0, 0.0025 * i)) + out * long * t * math.cos(rise * 0.7) + Vector((0, 0, long * (math.sin(rise) * t - 0.75 * t * t))) for t in np.linspace(0, 1, 7)]
            p.leaf(line, [0.006, 0.011, 0.013, 0.012, 0.01, 0.006, 0.001], tint=green(0.5, 1.15), fold=0.35)
    return p.done()


def withered():
    """Nobody has watered this one for a hundred years."""
    p = Piece("withered")
    pot(p, 0.2, 0.3, "stone", 0.65)
    def grow(at, way, thick, long, left):
        line = [at]
        for _ in range(5):
            way = (way + Vector((rng.uniform(-0.3, 0.3), rng.uniform(-0.3, 0.3), rng.uniform(-0.12, 0.2)))).normalized()
            line.append(line[-1] + way * long / 5)
        p.tube("wood", line, [thick * (1 - 0.09 * i) for i in range(6)], sides=6, tint=(1.1, 1.05, 1.0))
        if left:
            for _ in range(3 if left > 1 else 2):
                grow(line[rng.randint(3, 5)], (way + Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.2, 0.7))) * 0.9).normalized(), thick * 0.55, long * 0.72, left - 1)
        elif rng.random() < 0.55:
            q = line[-1]
            p.leaf([q, q + Vector((0.01, 0, -0.03)), q + Vector((0.0, 0.012, -0.065)), q + Vector((-0.008, 0, -0.085))], [0.002, 0.014, 0.011, 0.001], Vector((0, 1, 0)), (2.6, 1.1, 0.5), 0.6)
    grow(Vector((0, 0, 0.26)), Vector((0.05, 0, 1)), 0.026, 0.5, 3)
    grow(Vector((0.03, 0.02, 0.26)), Vector((0.5, 0.3, 1)).normalized(), 0.017, 0.4, 2)
    for _ in range(9):  # what fell
        a, r = rng.random() * math.tau, rng.uniform(0.2, 0.34)
        q = Vector((r * math.cos(a), r * math.sin(a), 0.006))
        p.leaf([q, q + Vector((0.02, 0.01, 0.006)), q + Vector((0.045, 0.025, 0.004))], [0.002, 0.013, 0.001], tint=(2.4, 1.0, 0.45))
    return p.done()


# ---- Curiosities, for the cabinets in the walls ----

def skull_part():
    step = 0.0032
    low, high = np.array([-0.09, -0.12, -0.002]), np.array([0.09, 0.11, 0.2])
    n = ((high - low) / step).astype(int)
    x, y, z = np.meshgrid(*[low[i] + step * np.arange(n[i]) for i in range(3)], indexing="ij")
    ax = np.abs(x)
    ball = lambda cx, cy, cz, rx, ry, rz: (np.sqrt(((ax - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 + ((z - cz) / rz) ** 2) - 1) * min(rx, ry, rz)
    def join(a, b, k):
        h = np.maximum(k - np.abs(a - b), 0) / k
        return np.minimum(a, b) - h * h * k / 4
    cut = lambda a, b, k: -join(-a, b, k)
    d = ball(0, 0.015, 0.125, 0.068, 0.085, 0.066)
    d = join(d, ball(0, -0.045, 0.085, 0.045, 0.04, 0.045), 0.03)
    d = join(d, ball(0.048, -0.045, 0.085, 0.017, 0.03, 0.009), 0.012)  # cheekbones
    d = join(d, ball(0, -0.055, 0.045, 0.031, 0.027, 0.022), 0.016)  # upper jaw
    d = join(d, ball(0.025, -0.072, 0.116, 0.022, 0.01, 0.007), 0.012)  # brow
    d = cut(d, ball(0.027, -0.085, 0.097, 0.0175, 0.026, 0.0155), 0.006)
    d = cut(d, ball(0.005, -0.092, 0.071, 0.0065, 0.02, 0.011), 0.004)
    jaw = np.maximum(ball(0, -0.028, 0.02, 0.043, 0.06, 0.019), -ball(0, -0.012, 0.028, 0.032, 0.05, 0.03))
    d = np.minimum(d, jaw)
    teeth = np.maximum(np.abs(np.sqrt((x / 0.027) ** 2 + ((y + 0.052) / 0.027) ** 2) - 1) * 0.027 - 0.0035, np.maximum(np.abs(z - 0.031) - 0.009, y + 0.055))
    teeth = np.maximum(teeth, 0.0011 - np.abs(((np.arctan2(x, -(y + 0.052)) / 0.29) % 1) - 0.5) * 0.008 - 0.0) 
    d = np.minimum(d, teeth)
    grid = vdb.FloatGrid(0.012)
    grid.copyFromArray(np.clip(d, -0.012, 0.012))
    points, triangles, quads = grid.convertToPolygons(isovalue=0.0, adaptivity=0.25)
    part = bmesh.new()
    corners = [part.verts.new(low + step * c) for c in points]
    for q in [*triangles, *quads]:
        try:
            part.faces.new([corners[i] for i in q[::-1]])
        except ValueError:
            pass
    bmesh.ops.recalc_face_normals(part, faces=part.faces[:])
    return part


def skull():
    p = Piece("skull")
    p.take(skull_part(), "bone")
    return p.done()


def jar():
    """Something in spirit."""
    p = Piece("jar")
    p.lathe("wood", [(0.07, 0), (0.072, 0.012), (0.065, 0.018)], sides=24, tint=0.7)
    p.tube("bone", [(0.0, 0, 0.035), (0.02, 0.006, 0.06), (0.012, -0.012, 0.09), (-0.015, -0.006, 0.105), (-0.02, 0.012, 0.13), (0.0, 0.012, 0.15), (0.012, 0, 0.165)], [0.006, 0.013, 0.016, 0.015, 0.014, 0.016, 0.006], sides=10, tint=(1.1, 0.8, 0.65))
    p.lathe("glass", [(0.058, 0.018), (0.06, 0.03), (0.06, 0.17), (0.05, 0.188), (0.044, 0.2)], sides=28)
    p.lathe("brass", [(0.046, 0.196), (0.05, 0.2), (0.05, 0.215), (0.02, 0.222), (0.012, 0.236), (0.003, 0.24)], sides=24)
    return p.done()


def hourglass():
    p = Piece("hourglass")
    for z in (0, 0.2):
        p.lathe("wood", [(0.06, z), (0.066, z + 0.006), (0.066, z + 0.014), (0.056, z + 0.02)], sides=24, tint=0.9)
    for i in range(3):
        a = math.tau * i / 3 + 0.5
        p.lathe("brass", [(0.004, 0.02), (0.006, 0.05), (0.004, 0.08), (0.008, 0.11), (0.004, 0.14), (0.006, 0.17), (0.004, 0.2)], (0.053 * math.cos(a), 0.053 * math.sin(a), 0), sides=8)
    p.lathe("paper", [(0.034, 0.024), (0.036, 0.04), (0.02, 0.058), (0.002, 0.068)], sides=20)
    p.lathe("paper", [(0.003, 0.118), (0.016, 0.135), (0.024, 0.15), (0.002, 0.147)], sides=20)
    p.lathe("glass", [(0.036, 0.022), (0.041, 0.045), (0.036, 0.075), (0.012, 0.1), (0.005, 0.11), (0.012, 0.12), (0.036, 0.145), (0.041, 0.175), (0.036, 0.198)], sides=24)
    return p.done()


def ammonite():
    """A snail turned to stone, on a stand."""
    p = Piece("ammonite")
    p.box("wood", (0.13, 0.08, 0.022), tint=0.7, bevel=0.006)
    p.tube("brass", [(0, 0.012, 0.02), (0, 0.015, 0.05)], 0.004, sides=6)
    line = [(0.09 * math.exp(-0.115 * a) * math.cos(a), 0, 0.125 + 0.09 * math.exp(-0.115 * a) * math.sin(a)) for a in np.linspace(0, 19, 170)]
    p.tube("bone", line, [0.031 * math.exp(-0.115 * a) * (1 + 0.1 * (k % 4 < 2)) for k, a in enumerate(np.linspace(0, 19, 170))], sides=12, tint=(0.75, 0.6, 0.48))
    return p.done()


def crystal():
    p = Piece("crystal")
    p.lathe("stone", [(0.07, 0), (0.08, 0.012), (0.066, 0.03), (0.02, 0.04)], sides=9, tint=0.5)
    for i in range(9):
        a, lean, tall, r = i * 2.39996, rng.uniform(0.1, 0.75) if i else 0.05, rng.uniform(0.07, 0.15) if i else 0.19, rng.uniform(0.011, 0.02)
        way = Vector((math.cos(a) * math.sin(lean), math.sin(a) * math.sin(lean), math.cos(lean)))
        turn = Vector((0, 0, 1)).rotation_difference(way).to_euler()
        part = bmesh.new()
        rows = [[part.verts.new((rad * math.cos(math.tau * k / 6), rad * math.sin(math.tau * k / 6), z)) for k in range(6)] for rad, z in ((r * 0.8, 0), (r, tall * 0.75), (0.0008, tall))]
        for lo, hi in zip(rows, rows[1:]):
            for k in range(6):
                part.faces.new((lo[k], lo[(k + 1) % 6], hi[(k + 1) % 6], hi[k]))
        p.take(part, "gem", way * 0.02 + Vector((way.x, way.y, 0)) * 0.03 + Vector((0, 0, 0.015)), turn, (0.55, 0.45, 0.9), smooth=False)
    return p.done()


def graveslab():
    """Stands in a niche: a pointed arch, a sword, and lines nobody can read any more. Its back at y = 0, 0.9 x 2.9 m."""
    p = Piece("graveslab")
    p.box("stone", (1.0, 0.16, 0.16), (0, -0.08, 0), tint=0.75, bevel=0.02)
    def pointed(w, z0, spring, y0, y1, tint, bevel):
        rise = w * 0.95
        arc = [(w / 2 - w * (1 - math.cos(a)), spring + rise * math.sin(a) / math.sin(math.pi / 3)) for a in np.linspace(0, math.pi / 3, 9)]
        p.prism("stone", [(-w / 2, z0), (w / 2, z0)] + arc[:-1] + [(0, spring + rise)] + [(-x, z) for x, z in arc[:-1][::-1]], y0, y1, tint=tint, bevel=bevel)
        return arc, spring + rise
    pointed(0.92, 0.16, 1.95, -0.09, 0, 0.72, 0.014)
    arc, top = pointed(0.74, 0.3, 1.85, -0.1, -0.02, 0.6, 0.006)
    for s in (-1, 1):  # a round moulding along its edge, with small leaves
        line = [(s * 0.4, -0.1, 0.24), (s * 0.4, -0.1, 1.9)] + [(s * x * 1.08, -0.1, z + 0.05) for x, z in arc[1:]]
        p.tube("stone", line, 0.022, sides=10, tint=0.95)
        for k, (x, z) in enumerate(arc[2::2]):
            p.lathe("stone", [(0.03, 0), (0.035, 0.02), (0.012, 0.045)], (s * (x * 1.12 + 0.05), -0.06, z + 0.1), (0, s * 0.8, 0), sides=10, tint=0.9)
    # The sword, point down
    p.prism("stone", [(-0.034, 1.5), (-0.024, 0.78), (0, 0.68), (0.024, 0.78), (0.034, 1.5)], -0.135, -0.09, tint=0.98, bevel=0.012)
    p.tube("stone", [(-0.17, -0.115, 1.48), (-0.09, -0.125, 1.515), (0.09, -0.125, 1.515), (0.17, -0.115, 1.48)], [0.018, 0.024, 0.024, 0.018], sides=10, tint=0.98)
    p.tube("stone", [(0, -0.12, 1.52), (0, -0.12, 1.72)], 0.019, sides=10, tint=0.95)
    p.lathe("stone", [(0.045, -0.02), (0.05, 0), (0.045, 0.02)], (0, -0.12, 1.76), (math.pi / 2, 0, 0), sides=20, tint=0.98)
    # A rose above it
    for ring, count, size in ((0.085, 8, 0.036), (0.045, 5, 0.026)):
        for i in range(count):
            a = math.tau * i / count
            p.lathe("stone", [(size, 0), (size * 0.9, 0.014), (size * 0.3, 0.022)], (ring * math.cos(a), -0.1, 2.12 + ring * math.sin(a)), (math.pi / 2, 0, 0), sides=12, tint=0.98)
    p.lathe("stone", [(0.022, 0), (0.018, 0.024), (0.004, 0.03)], (0, -0.1, 2.12), (math.pi / 2, 0, 0), sides=12, tint=1.0)
    for row in range(4):  # writing
        x = -0.28
        while x < 0.27:
            w = rng.uniform(0.018, 0.04)
            if rng.random() < 0.82:
                p.box("stone", (0.007, 0.012, 0.045), (x, -0.102, 0.36 + row * 0.075), (0, rng.choice((0, 0, 0.5, -0.5)), 0), 0.002, 0.35)
                if rng.random() < 0.6:
                    p.box("stone", (w * 0.7, 0.012, 0.007), (x + w * 0.35, -0.102, 0.36 + row * 0.075 + rng.choice((0.0, 0.02, 0.038))), (0, 0, 0), 0.002, 0.35)
            x += w + 0.008
    return p.done()


# ---- Doors ----

def doorleaf(name, to):
    """One leaf of a double door, its hinge at x = 0, 0.787 m wide and 3.355 m tall: carved frames, iron that branches out over it. to: which way it reaches."""
    p = Piece(name)
    wide, tall, half = 0.784, 3.35, 0.036
    X = lambda x: to * x
    for i in range(4):  # planks behind
        p.box("wood", (wide / 4 - 0.004, 0.044, tall - 0.02), (X(wide * (i + 0.5) / 4), 0, 0.015), tint=rng.uniform(0.62, 0.85), bevel=0.006, grain=2)
    for front in (-1, 1):
        y = front * 0.03
        for x, w in ((0.055, 0.11), (wide - 0.06, 0.12)):
            p.box("wood", (w, 0.03, tall - 0.02), (X(x), y, 0.012), tint=rng.uniform(0.9, 1.05), bevel=0.009, grain=2)
        for z, h in ((0.012, 0.24), (1.22, 0.13), (1.74, 0.13), (2.62, 0.12), (tall - 0.15, 0.14)):
            p.box("wood", (wide - 0.23, 0.03, h), (X(wide / 2 - 0.005), y, z), tint=rng.uniform(0.9, 1.05), bevel=0.009, grain=0)
        mid, w = wide / 2 - 0.005, wide - 0.23
        def moulding(points, tint=1.0):
            p.tube("wood", [(X(mid + a), front * 0.042, b) for a, b in points], 0.012, sides=6, tint=tint)
        # Below: a panel with folds like linen
        moulding([(-w / 2, 0.262), (w / 2, 0.262), (w / 2, 1.21), (-w / 2, 1.21), (-w / 2, 0.262)])
        for k in range(5):
            x = mid + (k - 2) * w / 5.6
            p.tube("wood", [(X(x), front * 0.024, z) for z in (0.31, 0.36, 1.1, 1.16)], [0.012, 0.034, 0.034, 0.012], sides=10, tint=0.95)
        # The middle belongs to the sign; above it pointed arches
        moulding([(-w / 2, 1.36), (w / 2, 1.36), (w / 2, 1.73), (-w / 2, 1.73), (-w / 2, 1.36)])
        for s in (-1, 1):
            moulding([(s * w / 2, 1.88)] + [(s * (w / 2 - w * (1 - math.cos(a))), 2.2 + 0.36 * math.sin(a) / math.sin(math.pi / 3)) for a in np.linspace(0, math.pi / 3, 8)])
            for c in (-1, 1):
                moulding([(c * w / 4 + s * w / 4, 1.88)] + [(c * w / 4 + s * (w / 4 - w / 2 * (1 - math.cos(a))), 2.05 + 0.18 * math.sin(a) / math.sin(math.pi / 3)) for a in np.linspace(0, math.pi / 3, 6)], 0.95)
        ring = [(0.075 * math.cos(a), 2.33 + 0.075 * math.sin(a)) for a in np.linspace(0, math.tau, 17)]
        moulding(ring)
        for k in range(4):
            a = math.tau * k / 4 + math.pi / 4
            p.lathe("wood", [(0.026, 0), (0.022, 0.012), (0.006, 0.018)], (X(mid + 0.035 * math.cos(a)), front * 0.026, 2.33 + 0.035 * math.sin(a)), (front * -math.pi / 2, 0, 0), sides=10, tint=1.05)
        moulding([(-w / 2, 2.75), (w / 2, 2.75), (w / 2, tall - 0.17), (-w / 2, tall - 0.17), (-w / 2, 2.75)])
        for a, b in (((-w / 2, 2.75), (w / 2, tall - 0.17)), ((w / 2, 2.75), (-w / 2, tall - 0.17))):
            moulding([a, b], 0.9)
        # Iron: straps that end in curls
        for z in (0.13, 1.285, 1.805, tall - 0.08):
            p.box("iron", (0.5, 0.012, 0.05), (X(0.25), front * 0.049, z - 0.025), tint=1, bevel=0.004, grain=0)
            for s in (-1, 1):
                p.tube("iron", [(X(0.47), front * 0.05, z), (X(0.53), front * 0.05, z + s * 0.02), (X(0.575), front * 0.05, z + s * 0.055), (X(0.55), front * 0.05, z + s * 0.085), (X(0.515), front * 0.05, z + s * 0.07), (X(0.53), front * 0.05, z + s * 0.052)], [0.012, 0.012, 0.011, 0.009, 0.008, 0.009], sides=6)
            p.prism("iron", [(X(0.5), z - 0.018), (X(0.6), z - 0.022), (X(0.655), z), (X(0.6), z + 0.022), (X(0.5), z + 0.018)], front * 0.043, front * 0.056, bevel=0.003)
            for x in (0.05, 0.15, 0.25, 0.35, 0.45):
                p.lathe("iron", [(0.016, 0), (0.014, 0.008), (0.005, 0.014)], (X(x), front * 0.054, z), (front * -math.pi / 2, 0, 0), sides=8, tint=1.3)
        p.tube("iron", [(X(0.012), front * 0.03, z) for z in (0.09, 0.17)], 0.018, sides=8)
        # The plate of the lock
        plate = [(-0.045, 1.42), (0.0, 1.385), (0.045, 1.42), (0.05, 1.5), (0.04, 1.58), (0.05, 1.66), (0.045, 1.73), (0.0, 1.765), (-0.045, 1.73), (-0.05, 1.66), (-0.04, 1.58), (-0.05, 1.5)]
        p.prism("iron", [(X(wide - 0.0532) + a, b) for a, b in plate], front * 0.044, front * 0.054, bevel=0.004, tint=1.2)
        for z in (1.41, 1.74):
            p.lathe("brass", [(0.009, 0), (0.008, 0.005), (0.002, 0.008)], (X(wide - 0.0532), front * 0.053, z), (front * -math.pi / 2, 0, 0), sides=8)
        p.lathe("iron", [(0.012, 0), (0.012, 0.012), (0.004, 0.016)], (X(wide - 0.0532), front * 0.052, 1.5), (front * -math.pi / 2, 0, 0), sides=10)
        p.tube("iron", [(X(wide - 0.0532) + 0.036 * math.cos(a), front * (0.072 - 0.01 * math.sin(a)), 1.462 + 0.04 * math.sin(a)) for a in np.linspace(0, math.tau, 19)], 0.007, sides=7, tint=1.2)
    return p.done()


def doorleaf_left():
    return doorleaf("doorleaf_left", 1)


def doorleaf_right():
    return doorleaf("doorleaf_right", -1)


def keyhole():
    """The colour round the hole itself."""
    p = Piece("keyhole")
    for front in (-1, 1):
        ring = [(0.026 * math.cos(a), front * 0.055, 0.03 * math.sin(a)) for a in np.linspace(0, math.tau, 25)]
        p.tube("gem", ring, 0.0065, sides=8)
        p.lathe("iron", [(0.012, 0), (0.0115, 0.002)], (0, front * 0.054, 0.008), (front * -math.pi / 2, 0, 0), sides=14, tint=0.05)
        p.box("iron", (0.009, 0.004, 0.03), (0, front * 0.0545, -0.022), tint=0.05, bevel=0.0005)
    return p.done()


def sign(name, outline):
    """The colour of a lock in glass, held by iron: a boss with rays. Its middle is the origin, it shows on both sides of a leaf."""
    p = Piece(name)
    for front in (-1, 1):
        turn = (front * -math.pi / 2, 0, 0)
        y = front * 0.04
        p.lathe("iron", [(0.158, 0), (0.162, 0.008), (0.15, 0.018), (0.142, 0.001)], (0, y, 0), turn, sides=44, tint=1.0)
        p.lathe("brass", [(0.142, 0), (0.144, 0.014), (0.138, 0.02), (0.13, 0.005)], (0, y, 0), turn, sides=44, tint=0.8)
        for i in range(16):
            a = math.tau * (i + 0.5) / 16
            p.lathe("iron", [(0.01, 0), (0.008, 0.007), (0.002, 0.01)], (0.151 * math.cos(a), y + front * 0.014, 0.151 * math.sin(a)), turn, sides=8, tint=1.4)
        # The glass: cut with a rim, in the shape of the colour
        rings = [(1, 0.004), (0.8, 0.028), (0.55, 0.038), (0.0, 0.042)]  # nothing lies in one plane with the plate: from afar it would flicker
        part = bmesh.new()
        rows = [[part.verts.new((x * m, y + front * up, z * m)) for x, z in outline] for m, up in rings[:3]]
        for a, b in zip(rows, rows[1:]):
            for k in range(len(outline)):
                part.faces.new((a[k], a[(k + 1) % len(outline)], b[(k + 1) % len(outline)], b[k]))
        top = part.verts.new((0, y + front * rings[3][1], 0))
        for k in range(len(outline)):
            part.faces.new((rows[-1][k], rows[-1][(k + 1) % len(outline)], top))
        p.take(part, "gem", tint=1.0, smooth=False, lit=1.0)
        p.tube("iron", [(x * 1.03, y + front * 0.012, z * 1.03) for x, z in outline + outline[:1]], 0.01, sides=7)
        # Iron leaves between glass and ring
        for i in range(8):
            a = math.tau * i / 8 + math.pi / 8
            inner = 0.1
            p.leaf([(r * math.cos(a), y + front * 0.008, r * math.sin(a)) for r in (inner - 0.01, inner + 0.012, inner + 0.032, 0.14)], [0.004, 0.016, 0.012, 0.002], Vector((0, front, 0)), (0.9, 0.9, 0.9), 0.4, "iron")
    return p.done()


def sign_gold():
    return sign("sign_gold", [(0.09 * math.cos(a), 0.09 * math.sin(a)) for a in np.linspace(0, math.tau, 21)[:-1]])


def sign_blue():
    return sign("sign_blue", [(-0.078, -0.078), (0.078, -0.078), (0.078, 0.078), (-0.078, 0.078)])


def sign_purple():
    return sign("sign_purple", [(0, -0.112), (0.112, 0), (0, 0.112), (-0.112, 0)])


def doorframe():
    """Round both leaves: posts with rings, a lintel with a carved crown. 1.944 m wide, 3.6 m tall."""
    p = Piece("doorframe")
    for s in (-1, 1):
        x = s * 0.882
        p.box("wood", (0.18, 0.28, 3.36), (x, 0, 0), tint=0.75, bevel=0.012, grain=2)
        for front in (-1, 1):
            y = front * 0.135
            p.box("wood", (0.2, 0.09, 0.3), (x, y, 0), tint=0.85, bevel=0.018)
            p.lathe("wood", [(0.05, 0.3), (0.06, 0.33), (0.04, 0.37), (0.042, 1.0), (0.055, 1.03), (0.04, 1.06), (0.042, 2.0), (0.055, 2.03), (0.04, 2.06), (0.04, 3.0), (0.06, 3.04), (0.045, 3.08), (0.07, 3.17), (0.075, 3.22)], (x, y, 0), sides=16, tint=1.0)
            p.box("wood", (0.2, 0.1, 0.08), (x, y, 3.22), tint=0.9, bevel=0.012)
    p.box("wood", (1.95, 0.3, 0.27), (0, 0, 3.36), tint=0.8, bevel=0.012, grain=0)
    for front in (-1, 1):
        y = front * 0.15
        for z, d in ((3.36, 0.035), (3.58, 0.05)):
            p.box("wood", (1.95, d * 2, 0.045), (0, y, z), tint=0.95, bevel=0.012, grain=0)
        for i in range(12):
            for s in (-1, 1):
                x = s * (0.2 + i * 0.06)
                p.leaf([(x, y, 3.44), (x + s * 0.03, y + front * 0.014, 3.47), (x + s * 0.055, y + front * 0.012, 3.51), (x + s * 0.05, y, 3.55)], [0.005, 0.02, 0.015, 0.001], Vector((0, front, 0)), (1.05, 1.05, 1.05), 0.35, "wood")
        p.lathe("wood", [(0.11, 0), (0.115, 0.02), (0.09, 0.035), (0.08, 0.025)], (0, y, 3.48), (front * -math.pi / 2, 0, 0), sides=28, tint=1.0)
    return p.done()


# ---- The lighter: its middle at the foot, in the size it has in the game's shelves (a little larger than life) ----

def lighter_body():
    p = Piece("lighter_body")
    p.box("brass", (0.088, 0.034, 0.104), (0, 0, 0), bevel=0.0075, tint=1.0, segments=4)
    p.box("brass", (0.0895, 0.0355, 0.005), (0, 0, 0.098), bevel=0.002, tint=0.7)
    p.box("brass", (0.0895, 0.0355, 0.004), (0, 0, 0.008), bevel=0.0018, tint=0.7)
    for front in (-1, 1):  # engraved: an open book under a flame
        y, turn = front * 0.0172, (front * -math.pi / 2, 0, 0)
        p.tube("steel", [(0.028 * math.cos(a), y, 0.054 + 0.034 * math.sin(a)) for a in np.linspace(0, math.tau, 33)], 0.0011, sides=6)
        for s in (-1, 1):
            p.tube("steel", [(0, y, 0.036), (s * 0.009, y, 0.0395), (s * 0.018, y, 0.037), (s * 0.018, y, 0.049), (s * 0.009, y, 0.0515), (0, y, 0.048)], 0.001, sides=5)
            p.tube("steel", [(0, y, 0.054), (s * 0.006, y, 0.06), (s * 0.0045, y, 0.068), (0, y, 0.078)], [0.0012, 0.0016, 0.0013, 0.0004], sides=5)
        p.tube("steel", [(0, y, 0.036), (0, y, 0.048)], 0.001, sides=5)
    # What sticks out: a chimney with holes round the wick, the arms of the wheel, the cam
    p.box("steel", (0.082, 0.029, 0.006), (0, 0, 0.1035), bevel=0.002, tint=0.8)
    for front in (-1, 1):
        p.box("steel", (0.05, 0.0022, 0.036), (-0.008, front * 0.0112, 0.108), bevel=0.0008, tint=1.0)
        for i in range(4):
            for r in range(2):
                p.lathe("iron", [(0.0033, 0), (0.0031, 0.0004)], (-0.026 + i * 0.0105, front * 0.0123, 0.118 + r * 0.0125), (front * -math.pi / 2, 0, 0), sides=10, tint=0.04)
    p.box("steel", (0.0022, 0.0225, 0.036), (-0.032, 0, 0.108), bevel=0.0008, tint=0.95)
    p.tube("paper", [(-0.012, 0, 0.108), (-0.012, 0.001, 0.136)], 0.0048, sides=8, tint=(0.5, 0.4, 0.32))
    p.tube("iron", [(-0.012, 0.001, 0.134), (-0.0115, 0.0015, 0.142)], [0.0048, 0.003], sides=8, tint=0.15)
    p.box("steel", (0.012, 0.004, 0.012), (0.036, 0, 0.108), bevel=0.0015, tint=0.7)
    return p.done()


def lighter_lid():
    """Its hinge is the origin."""
    p = Piece("lighter_lid")
    p.box("brass", (0.088, 0.034, 0.047), (-0.044, 0, 0.0015), bevel=0.0075, tint=1.0, segments=4)
    p.box("brass", (0.0895, 0.0355, 0.004), (-0.044, 0, 0.002), bevel=0.0018, tint=0.7)
    p.box("iron", (0.078, 0.024, 0.0012), (-0.044, 0, 0.0), bevel=0.0003, tint=0.1)
    for k in range(3):
        p.tube("brass", [(0.0015, -0.011 + k * 0.008, 0), (0.0015, -0.005 + k * 0.008, 0)], 0.0028, sides=8, tint=0.8)
    return p.done()


def lighter_wheel():
    """Turns about its middle."""
    p = Piece("lighter_wheel")
    p.lathe("steel", [(0.0085, -0.0045), (0.0098, -0.004), (0.0098, 0.004), (0.0085, 0.0045)], (0, 0, 0), (math.pi / 2, 0, 0), sides=22, tint=0.55)
    for i in range(22):
        a = math.tau * i / 22
        p.box("steel", (0.0012, 0.0085, 0.0022), (0.0094 * math.cos(a), 0, 0.0094 * math.sin(a)), (0, math.pi / 2 - a, 0), 0.0003, 0.8)
    p.lathe("brass", [(0.0032, -0.0075), (0.0032, 0.0075)], (0, 0, 0), (math.pi / 2, 0, 0), sides=10)
    return p.done()


def finish(things, wanted, out):
    """Writes them to a file, or with pieces wanted only shows these; and makes the picture somebody asked for."""
    for thing in things:
        size = thing.dimensions * UNIT
        print(f"{thing.name}: {len(thing.data.polygons)} triangles, {size.x:.2f} x {size.y:.2f} x {size.z:.2f} m")
    if not wanted:
        bpy.ops.export_scene.gltf(filepath=out, export_format="GLB", export_yup=True, export_apply=False, export_tangents=True, export_animations=False, export_vertex_color="ACTIVE",
                                  export_materials="EXPORT", export_image_format="NONE")
        print("written", os.path.getsize(out) // 1024, "KB")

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
                thing.scale = [1 / max(thing.dimensions)] * 3  # all as large as each other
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
        scene.render.engine, scene.cycles.samples = "CYCLES", 12
        scene.cycles.use_denoising = True
        scene.render.resolution_x, scene.render.resolution_y, scene.render.filepath = 1700, 1300, os.path.abspath(sys.argv[sys.argv.index("--") + 1])
        bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    wanted = sys.argv[sys.argv.index("--") + 2:] if "--" in sys.argv else []
    things = [make() for make in (armchair, sofa, loveseat, desk, chair, roundtable, tablecloth, globe, ladder, lectern, clock, cabinet, chest, fireplace, column, bust, candelabrum, palm, fern, bigleaf, shrub,
                                  snakeplant, ficus, ivystand, lily, dragontree, withered, skull, jar, hourglass, ammonite, crystal, graveslab,
                                  doorleaf_left, doorleaf_right, doorframe, keyhole, sign_gold, sign_blue, sign_purple, lighter_body, lighter_lid, lighter_wheel)
              if not wanted or make.__name__ in wanted]
    finish(things, wanted, OUT)
