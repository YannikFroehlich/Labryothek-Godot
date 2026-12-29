"""Builds what stands in the observatory, and Balthasar himself: a clockwork of rigid parts that hang on each other.

  blender --background --python Sculpting/stargazer.py [-- preview.png [piece ...]]

As furniture.py, but written to Labryothek/Figures/sternwarte.glb. Every part of Balthasar (b_...) has the joint it hangs on as its origin;
Labryothek/BrassFigure.cs puts them together and moves them.
"""
import math
import os
import sys

import bmesh
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from furniture import HERE, Piece, finish, rng, skull_part  # noqa: E402

OUT = os.path.join(HERE, "..", "Labryothek", "Figures", "sternwarte.glb")


def circle(radius, at=(0, 0, 0), flat=1.0, tilt=0.0, turn=0.0, sides=48):
    """Points of a ring round the z axis; flat = how deep it is for its width, tilt = round x, then turn = round z."""
    points = []
    for i in range(sides + 1):
        a = math.tau * i / sides
        v = Vector((radius * math.cos(a), radius * flat * math.sin(a), 0))
        v = Vector((v.x, v.y * math.cos(tilt) - v.z * math.sin(tilt), v.y * math.sin(tilt) + v.z * math.cos(tilt)))
        points.append(Vector((v.x * math.cos(turn) - v.y * math.sin(turn), v.x * math.sin(turn) + v.y * math.cos(turn), v.z)) + Vector(at))
    return points


def ball(p, look, radius, at, tint=1.0, sides=16):
    p.lathe(look, [(radius * math.sin(math.pi * k / 10), -radius * math.cos(math.pi * k / 10)) for k in range(11)], at, sides=sides, tint=tint)


def wheel(p, look, radius, teeth, deep, at=(0, 0, 0), tint=1.0):
    """A toothed wheel that looks to the front, with spokes."""
    x0, y0, z0 = at
    outline = []
    for i in range(teeth):
        for part, r in ((0.0, 0.88), (0.28, 0.88), (0.38, 1.0), (0.62, 1.0), (0.72, 0.88)):
            a = math.tau * (i + part) / teeth
            outline.append((radius * r * math.cos(a), radius * r * math.sin(a)))
    part = bmesh.new()
    n, inner = len(outline), 0.68 * radius
    rings = []
    for y in (-deep / 2, deep / 2):
        for hole in (False, True):
            ring = []
            for x, z in outline:
                far = inner / math.hypot(x, z) if hole else 1
                ring.append(part.verts.new((x * far, y, z * far)))
            rings.append(ring)
    for a, b in ((0, 2), (2, 3), (3, 1), (1, 0)):
        for k in range(n):
            part.faces.new((rings[a][k], rings[a][(k + 1) % n], rings[b][(k + 1) % n], rings[b][k]))
    bmesh.ops.recalc_face_normals(part, faces=part.faces[:])
    p.take(part, look, at, tint=tint, smooth=False)
    for i in range(4):
        a = math.pi * i / 4
        x, z = 0.75 * radius * math.cos(a), 0.75 * radius * math.sin(a)
        if i < 2 or teeth > 20:
            p.tube(look, [(x0 - x, y0, z0 - z), (x0 + x, y0, z0 + z)], radius * 0.05, sides=6, tint=tint)
    p.lathe(look, [(radius * 0.2, -deep), (radius * 0.2, deep), (radius * 0.09, deep * 1.2), (radius * 0.09, deep * 2)], at, (math.pi / 2, 0, 0), sides=14, tint=tint)


# ---- Instruments ----

def telescope():
    p = Piece("telescope")
    top = Vector((0, 0, 0.98))
    for i in range(3):
        a = math.tau * i / 3 + math.pi / 2
        foot = Vector((0.27 * math.cos(a), 0.27 * math.sin(a), 0.0))
        side = Vector((-math.sin(a), math.cos(a), 0)) * 0.022
        for s in (-1, 1):
            p.tube("wood", [top + side * s * 1.4 - Vector((0, 0, 0.03)), foot + side * s * 0.4 + Vector((0, 0, 0.03))], [0.012, 0.010], tint=0.9)
        p.tube("brass", [foot + Vector((0, 0, 0.07)), foot], [0.02, 0.006], tint=0.8)
        middle = top.lerp(foot, 0.55)
        p.tube("brass", [Vector((0, 0, middle.z)), middle], 0.006, tint=0.7)
    p.lathe("brass", [(0.05, 0.93), (0.055, 0.95), (0.055, 0.97), (0.03, 0.99), (0.022, 1.02), (0.028, 1.06)], tint=0.9)
    wheel(p, "brass", 0.075, 28, 0.012, (0, 0.05, 1.06), 0.8)
    # The tube, up to the front
    lean, at = math.radians(52), Vector((0, 0, 1.10))
    way = Vector((0, -math.sin(lean), math.cos(lean)))
    def along(look, profile, tint=1.0):
        p.lathe(look, profile, at, (lean, 0, 0), sides=28, tint=tint)
    along("leather", [(0.050, -0.30), (0.052, -0.29), (0.056, 0.40), (0.054, 0.41)], (0.5, 0.55, 0.9))
    for z, r in ((-0.31, 0.058), (-0.02, 0.062), (0.40, 0.066)):
        along("brass", [(r - 0.004, z), (r, z + 0.006), (r, z + 0.032), (r - 0.004, z + 0.038)], 0.95)
    along("brass", [(0.062, 0.43), (0.064, 0.44), (0.07, 0.56), (0.075, 0.575), (0.07, 0.58), (0.062, 0.575)], 0.95)
    along("glass", [(0.061, 0.555), (0.045, 0.566), (0.01, 0.571)])
    along("brass", [(0.036, -0.44), (0.038, -0.43), (0.038, -0.30)], 0.85)
    along("brass", [(0.022, -0.53), (0.03, -0.525), (0.03, -0.505), (0.02, -0.49), (0.02, -0.43)], 0.8)
    finder = Vector((0, 0.0, 0)) + at + Vector((0, math.cos(lean), math.sin(lean))) * 0.078
    p.tube("brass", [finder - way * 0.22, finder + way * 0.12], 0.012, tint=0.9)
    p.tube("brass", [finder + way * 0.12, finder + way * 0.16], [0.012, 0.018], tint=0.9)
    return p.done()


def armillary():
    p = Piece("armillary")
    p.lathe("wood", [(0.17, 0), (0.175, 0.02), (0.165, 0.045), (0.12, 0.06), (0.055, 0.1), (0.04, 0.16), (0.045, 0.3), (0.062, 0.42), (0.05, 0.52), (0.035, 0.58), (0.05, 0.63), (0.085, 0.66), (0.085, 0.68)], sides=30, tint=0.85)
    p.lathe("brass", [(0.03, 0.68), (0.034, 0.69), (0.012, 0.72), (0.012, 0.79)], tint=0.9)
    middle = (0, 0, 1.03)
    p.tube("brass", circle(0.25, middle, tilt=math.pi / 2, turn=0.3), 0.010, tint=0.95)
    p.tube("brass", circle(0.265, middle, tilt=0.05), 0.012, tint=0.85)
    p.tube("brass", circle(0.232, middle, tilt=math.pi / 2, turn=1.6), 0.007, tint=1.05)
    p.tube("brass", circle(0.232, middle, tilt=0.42), 0.007, tint=1.05)
    p.tube("brass", circle(0.215, middle, tilt=-0.35, turn=0.4), 0.009, tint=0.8)
    p.tube("brass", circle(0.12, (0, 0.05, 1.03 + 0.2), tilt=0.42), 0.004, tint=1.05)
    axis = Vector((0, math.sin(0.42), math.cos(0.42))) * 0.28
    p.tube("iron", [Vector(middle) - axis, Vector(middle) + axis], 0.005)
    ball(p, "globe", 0.07, middle, sides=24)
    for a, r in ((0.6, 0.019), (2.4, 0.014), (4.4, 0.024)):
        ball(p, "steel", r, circle(0.215, middle, tilt=-0.35, turn=0.4)[int(a / math.tau * 48)], 1.2)
    for a in (0.8, 2.4, 3.9, 5.5): # what holds the wide ring
        p.tube("brass", [(0.02 * math.cos(a), 0.02 * math.sin(a), 0.76), (0.18 * math.cos(a), 0.18 * math.sin(a), 0.86), (0.262 * math.cos(a), 0.262 * math.sin(a), 1.02)], 0.007, tint=0.85)
    return p.done()


# ---- Balthasar ----

def b_pelvis():
    p = Piece("b_pelvis")
    p.lathe("brass", [(0.03, -0.09), (0.075, -0.075), (0.105, -0.02), (0.105, 0.03), (0.07, 0.055), (0.03, 0.06)], sides=28, tint=0.75)
    for z in (-0.02, 0.026):
        p.tube("brass", circle(0.108, (0, 0, z)), 0.006, tint=1.05)
    p.tube("iron", [(-0.12, 0, -0.03), (0.12, 0, -0.03)], 0.02)
    for i in range(12): # rivets
        a = math.tau * i / 12
        ball(p, "steel", 0.006, (0.106 * math.cos(a), 0.106 * math.sin(a), 0.004), 0.9, sides=8)
    return p.done()


def limb(p, long, thick, look="brass"):
    """Two rods side by side from joint to joint, and a brace between them."""
    ball(p, "steel", thick * 1.5, (0, 0, 0), 0.8)
    for s in (-1, 1):
        p.tube(look, [(s * thick, 0, -0.01), (s * thick * 1.15, 0, -long * 0.3), (s * thick * 0.9, 0, -long * 0.75), (s * thick * 0.7, 0, -long)], [thick * 0.5, thick * 0.62, thick * 0.5, thick * 0.45], tint=0.9)
    for part in (0.22, 0.72):
        p.box("iron", (thick * 3.1, thick * 1.1, thick * 0.6), (0, 0, -long * part), bevel=0.002, tint=0.9)


def b_thigh():
    p = Piece("b_thigh")
    limb(p, 0.5, 0.026)
    p.tube("steel", [(0, 0.012, -0.06), (0, 0.03, -0.26)], 0.012, tint=0.9) # a piston behind it
    p.tube("steel", [(0, 0.03, -0.26), (0, 0.012, -0.47)], 0.006, tint=1.2)
    return p.done()


def b_shin():
    """The leg of a pair of dividers: it ends in a needle."""
    p = Piece("b_shin")
    wheel(p, "brass", 0.05, 18, 0.03, tint=0.9)
    p.lathe("brass", [(0.012, -0.36), (0.02, -0.34), (0.021, -0.3), (0.016, -0.22), (0.024, -0.1), (0.02, -0.02)], sides=14, tint=0.95)
    p.lathe("brass", [(0.026, -0.335), (0.03, -0.33), (0.03, -0.315), (0.026, -0.31)], sides=20, tint=0.75)
    p.lathe("steel", [(0.0008, -0.62), (0.006, -0.55), (0.012, -0.42), (0.012, -0.35)], sides=12, tint=0.9)
    p.tube("iron", [(-0.05, 0, -0.17), (0.05, 0, -0.17)], 0.005) # the screw that sets how wide they stand
    return p.done()


def b_torso():
    p = Piece("b_torso")
    p.tube("iron", [(0, 0.05, 0), (0, 0.075, 0.2), (0, 0.06, 0.4), (0, 0.01, 0.55)], 0.018)
    for i in range(9): # its spine
        t = (i + 0.5) / 9
        p.lathe("steel", [(0.012, -0.012), (0.03, -0.006), (0.03, 0.006), (0.012, 0.012)], (0, 0.055 + 0.02 * math.sin(math.pi * t), 0.02 + 0.5 * t), sides=10, tint=0.7)
    ribs = ((0.09, 0.115), (0.17, 0.155), (0.25, 0.178), (0.33, 0.185), (0.41, 0.17))
    for z, r in ribs: # hoops for ribs, broken in front
        ring = circle(r, (0, 0.0, z), 0.78, tilt=0.16)
        gap = 0 if z > 0.38 else 3
        front = 36 # where y is lowest
        order = [ring[(front + gap + k) % 48] for k in range(48 - 2 * gap + 1)]
        p.tube("brass", order, 0.0085, tint=rng.uniform(0.75, 1.05))
    for x in (-0.12, 0.12):
        p.tube("brass", [(x * 0.75, 0.05, 0.05), (x * 1.25, 0.07, 0.25), (x * 1.1, 0.05, 0.47)], 0.007, tint=0.8)
    # The drum with the spring, and the yoke of the shoulders
    p.lathe("brass", [(0.082, -0.045), (0.088, -0.04), (0.088, 0.04), (0.082, 0.045)], (0, 0.0, 0.2), (math.pi / 2, 0, 0), sides=32, tint=0.65)
    coil = [(0.012 + 0.062 * k / 90) for k in range(91)]
    p.tube("steel", [(r * math.cos(k * 0.45), -0.05, 0.2 + r * math.sin(k * 0.45)) for k, r in enumerate(coil)], 0.0028, sides=5, tint=1.1)
    p.tube("iron", [(-0.235, 0, 0.485), (0, 0.02, 0.5), (0.235, 0, 0.485)], 0.02)
    for s in (-1, 1):
        ball(p, "brass", 0.043, (0.235 * s, 0, 0.485), 0.9)
        wheel(p, "brass", 0.052, 20, 0.012, (0.235 * s, -0.045, 0.485), 1.0)
    # A dial on its chest: it shows no hour
    p.lathe("brass", [(0.072, 0), (0.08, 0.004), (0.08, 0.014), (0.07, 0.018)], (0, -0.128, 0.36), (math.pi / 2, 0, 0), sides=32, tint=1.0)
    p.lathe("paper", [(0.069, 0.012), (0.069, 0.0165)], (0, -0.128, 0.36), (math.pi / 2, 0, 0), sides=32, tint=0.9)
    for i in range(12):
        a = math.tau * i / 12
        p.box("iron", (0.004, 0.002, 0.012), (0.058 * math.sin(a), -0.146, 0.36 + 0.058 * math.cos(a) - 0.006 * math.cos(a)), (0, a, 0), 0.0005, 0.8)
    p.tube("iron", [(0, -0.148, 0.36), (0.03, -0.148, 0.392)], [0.004, 0.0012])
    p.tube("iron", [(0, -0.149, 0.36), (-0.052, -0.149, 0.345)], [0.004, 0.001])
    return p.done()


def b_gear():
    p = Piece("b_gear")
    wheel(p, "brass", 0.06, 24, 0.012, tint=1.0)
    return p.done()


def b_arm():
    p = Piece("b_arm")
    limb(p, 0.42, 0.02)
    return p.done()


def b_forearm():
    p = Piece("b_forearm")
    wheel(p, "brass", 0.036, 16, 0.024, tint=0.95)
    limb(p, 0.44, 0.015)
    p.tube("steel", [(0, 0.016, -0.05), (0, 0.022, -0.36)], 0.005, tint=1.1)
    return p.done()


def b_hand():
    """Four fingers and a thumb, with needles for nails. It hangs down, its palm to the back."""
    p = Piece("b_hand")
    ball(p, "steel", 0.02, (0, 0, 0), 0.8)
    p.box("brass", (0.066, 0.02, 0.075), (0, 0, -0.09), bevel=0.008, tint=0.8)
    for i in range(4):
        x, long = (i - 1.5) * 0.019, (0.125, 0.15, 0.145, 0.115)[i]
        at, bend = Vector((x, 0, -0.088)), 0.12
        for k, part in enumerate((0.42, 0.33, 0.25)):
            to = at + Vector((x * 0.35 * part * 4, math.sin(bend) * long * part, -math.cos(bend) * long * part))
            p.tube("brass" if k < 2 else "steel", [at, to], [0.0072 - 0.0012 * k, 0.0062 - 0.0012 * k] if k < 2 else [0.0052, 0.0007], sides=8, tint=1.0 - 0.1 * k)
            ball(p, "steel", 0.0085 - 0.001 * k, at, 0.75, sides=10)
            at, bend = to, bend + 0.42
    at = Vector((0.034, 0.0, -0.03))
    for k, step in enumerate((Vector((0.03, 0.016, -0.036)), Vector((0.012, 0.022, -0.036)), Vector((-0.002, 0.016, -0.034)))):
        p.tube("brass" if k < 2 else "steel", [at, at + step], [0.0075, 0.006] if k < 2 else [0.0055, 0.0007], sides=8, tint=0.95)
        ball(p, "steel", 0.0085, at, 0.75, sides=10)
        at = at + step
    return p.done()


def b_head():
    """What he kept of himself. One eye is an eyepiece."""
    p = Piece("b_head")
    p.tube("iron", [(0, 0.01, -0.04), (0, 0.02, 0.05), (0, 0.012, 0.13)], 0.016)
    for z in (0.0, 0.035, 0.07):
        p.lathe("steel", [(0.014, -0.012), (0.028, -0.005), (0.028, 0.005), (0.014, 0.012)], (0, 0.014, z), sides=12, tint=0.7)
    part = skull_part()
    for v in part.verts:
        v.co *= 1.25
    p.take(part, "bone", (0, 0, 0.09))
    # A band round the forehead with screws, and the tube in the right socket
    p.tube("brass", circle(0.1, (0, 0.017, 0.09 + 0.172), 1.1, tilt=-0.12), 0.007, tint=0.95)
    for i in range(6):
        ball(p, "steel", 0.0095, circle(0.106, (0, 0.017, 0.09 + 0.172), 1.09, tilt=-0.12)[i * 8 + 4], 0.9, sides=10)
    eye = (0.034, -0.075, 0.09 + 0.121)
    p.lathe("brass", [(0.027, 0), (0.028, 0.012), (0.024, 0.016), (0.024, 0.05), (0.026, 0.052), (0.026, 0.06), (0.02, 0.063), (0.02, 0.098), (0.024, 0.1), (0.025, 0.112), (0.021, 0.115)], eye, (math.pi / 2, 0, 0), sides=24, tint=0.95)
    p.tube("iron", [(-0.034, -0.03, 0.09 + 0.121), (-0.034, -0.06, 0.09 + 0.121)], 0.017, tint=0.05) # the other one is dark
    return p.done()


def b_lens():
    p = Piece("b_lens")
    p.lathe("glass", [(0.0205, 0), (0.019, 0.004), (0.012, 0.008), (0.002, 0.0095)], turn=(math.pi / 2, 0, 0), sides=20)
    return p.done()


def b_ring():
    """One ring of the spheres his head sits in, with a planet on it."""
    p = Piece("b_ring")
    ring = circle(0.235, sides=64)
    p.tube("brass", ring, 0.0065, tint=0.95)
    for i in range(0, 64, 4):
        out = ring[i].normalized()
        p.tube("brass", [out * 0.235, out * 0.249], [0.003, 0.0015], sides=5, tint=1.1)
    ball(p, "steel", 0.018, ring[9], 1.1)
    ball(p, "brass", 0.012, ring[40], 1.2)
    return p.done()


def b_cloak():
    """His last map of the sky, hung round his shoulders. The torn hem is in starchart.gdshader."""
    p = Piece("b_cloak")
    part = bmesh.new()
    wide, down = 60, 26
    place = {}
    grid = []
    for r in range(down + 1):
        v, row = r / down, []
        for c in range(wide + 1):
            a = c / wide * 2 - 1
            turn = a * (2.05 - 0.45 * v)
            far = 0.17 + 0.19 * v ** 0.8 + (0.012 + 0.032 * v) * math.cos(a * 21 + 1.3 * math.sin(3 * v)) + 0.02 * v * math.sin(a * 9 + 2)
            across = 1.52 - 0.35 * v
            vert = part.verts.new((far * across * math.sin(turn), 0.03 + far * 0.9 * math.cos(turn), 0.535 - 0.09 * abs(math.sin(turn)) * (1 - v) - 1.36 * v))
            place[tuple(round(x, 5) for x in vert.co)] = (c / wide, v)
            row.append(vert)
        grid.append(row)
    for low, high in zip(grid, grid[1:]):
        for c in range(wide):
            part.faces.new((low[c], low[c + 1], high[c + 1], high[c]))
    p.take(part, "starchart", uv=lambda co: place[tuple(round(x, 5) for x in co)])
    p.tube("brass", chain(), 0.004, tint=0.9)
    return p.done()


def chain():
    """What holds the cloak in front."""
    return [(-0.215 + 0.43 * t, -0.075 - 0.075 * math.sin(math.pi * t), 0.475 - 0.075 * math.sin(math.pi * t)) for t in [i / 12 for i in range(13)]]


if __name__ == "__main__":
    wanted = sys.argv[sys.argv.index("--") + 2:] if "--" in sys.argv else []
    finish([make() for make in (telescope, armillary, b_pelvis, b_thigh, b_shin, b_torso, b_gear, b_arm, b_forearm, b_hand, b_head, b_lens, b_ring, b_cloak) if not wanted or make.__name__ in wanted], wanted, OUT)
