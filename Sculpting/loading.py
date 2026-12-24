"""Renders what one sees while a maze is made: an open book by candlelight in which a labyrinth is drawn.

  blender --background --python Sculpting/loading.py [-- preview]

Writes Labryothek/Pictures/laden_*.webp: the scene lit by the candle from two places (between which loading.gdshader sways),
by the moon, and the ink (red = when it is drawn, green = where). It prints where the wick is. "preview": small and quick.
"""
import math
import os
import random
import sys

import bmesh
import bpy
from bpy_extras.object_utils import world_to_camera_view
from mathutils import Vector, noise

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "Labryothek", "Pictures")
QUICK = "preview" in sys.argv
rng = random.Random(7)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

# ---- Looks ----


def look(name, colour, rough=0.6, metal=0.0, grain=None, bump=0.0, scale=20.0, through=0.0):
    """grain: another colour, streaked (wood) or in spots."""
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nodes, links = m.node_tree.nodes, m.node_tree.links
    s = nodes["Principled BSDF"]
    s.inputs["Base Color"].default_value, s.inputs["Roughness"].default_value, s.inputs["Metallic"].default_value = (*colour, 1), rough, metal
    s.inputs["Transmission Weight"].default_value = through
    if grain or bump:
        place, map_, wool = nodes.new("ShaderNodeTexCoord"), nodes.new("ShaderNodeMapping"), nodes.new("ShaderNodeTexNoise")
        map_.inputs["Scale"].default_value = (scale * (0.06 if name == "wood" else 1), scale, scale)
        wool.inputs["Detail"].default_value = 8
        links.new(place.outputs["Object"], map_.inputs[0])
        links.new(map_.outputs[0], wool.inputs["Vector"])
        if grain:
            ramp = nodes.new("ShaderNodeValToRGB")
            ramp.color_ramp.elements[0].position, ramp.color_ramp.elements[1].position = 0.35, 0.68
            ramp.color_ramp.elements[0].color, ramp.color_ramp.elements[1].color = (*colour, 1), (*grain, 1)
            links.new(wool.outputs[0], ramp.inputs[0])
            links.new(ramp.outputs[0], s.inputs["Base Color"])
        if bump:
            b = nodes.new("ShaderNodeBump")
            b.inputs["Strength"].default_value, b.inputs["Distance"].default_value = bump, 0.002
            links.new(wool.outputs[0], b.inputs["Height"])
            links.new(b.outputs[0], s.inputs["Normal"])
    return m


LOOKS = {
    "wood": look("wood", (0.03, 0.012, 0.006), 0.38, grain=(0.13, 0.05, 0.02), bump=0.35, scale=55), "brass": look("brass", (0.65, 0.4, 0.12), 0.28, 1, bump=0.1, scale=60),
    "iron": look("iron", (0.06, 0.055, 0.05), 0.5, 1), "steel": look("steel", (0.5, 0.48, 0.45), 0.3, 1), "bone": look("bone", (0.34, 0.25, 0.14), 0.55, grain=(0.62, 0.5, 0.33), bump=0.4, scale=45),
    "glass": look("glass", (0.85, 0.95, 0.9), 0.03, through=1), "gem": look("gem", (0.45, 0.2, 0.75), 0.08, through=0.6), "clay": look("clay", (0.2, 0.09, 0.05), 0.7),
    "paper": look("paper", (0.5, 0.37, 0.2), 0.8, grain=(0.68, 0.54, 0.34), bump=0.12, scale=22), "leather": look("leather", (0.1, 0.012, 0.01), 0.42, grain=(0.2, 0.03, 0.02), bump=0.5, scale=70),
    "stone": look("stone", (0.3, 0.27, 0.22), 0.7, bump=0.4), "marble": look("marble", (0.6, 0.57, 0.5), 0.35), "cover": look("cover", (0.05, 0.03, 0.02), 0.5),
}
wax = look("wax", (0.85, 0.68, 0.42), 0.4)
wax.node_tree.nodes["Principled BSDF"].inputs["Subsurface Weight"].default_value = 0.8
wax.node_tree.nodes["Principled BSDF"].inputs["Subsurface Radius"].default_value = (0.03, 0.012, 0.004)
LOOKS["wax"] = wax


def add(name, bm, material, at=(0, 0, 0), turn=0.0, smooth=True, size=1.0):
    mesh = bpy.data.meshes.new(name)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(material)
    for f in mesh.polygons:
        f.use_smooth = smooth
    thing = bpy.data.objects.new(name, mesh)
    thing.location, thing.rotation_euler, thing.scale = at, (0, 0, turn), (size,) * 3
    scene.collection.objects.link(thing)
    return thing


def box(name, size, at, material, turn=0.0, bevel=0.002):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1)
    for v in bm.verts:
        v.co = Vector((v.co.x * size[0], v.co.y * size[1], (v.co.z + 0.5) * size[2]))
    bmesh.ops.bevel(bm, geom=bm.edges[:], offset=bevel, segments=3, profile=0.5, affect="EDGES")
    return add(name, bm, material, at, turn, smooth=False)


def lathe(name, profile, at, material, sides=64, wobble=0.0):
    bm = bmesh.new()
    rings = [[bm.verts.new((r * (1 + wobble * noise.noise(Vector((3 * math.cos(math.tau * i / sides), 3 * math.sin(math.tau * i / sides), z * 9)))) * math.cos(math.tau * i / sides),
                            r * (1 + wobble * noise.noise(Vector((3 * math.cos(math.tau * i / sides), 3 * math.sin(math.tau * i / sides), z * 9)))) * math.sin(math.tau * i / sides), z)) for i in range(sides)] for r, z in profile]
    for a, b in zip(rings, rings[1:]):
        for i in range(sides):
            bm.faces.new((a[i], a[(i + 1) % sides], b[(i + 1) % sides], b[i]))
    bm.faces.new(rings[0][::-1])
    bm.faces.new(rings[-1])
    return add(name, bm, material, at)


# ---- What is written in the book: a round labyrinth on the right page, old writing on the left ----
WIDE, DEEP = 2048, 1400  # of both pages together


def writing():
    """Two pictures as big as both pages: the ink that is there already, and the labyrinth."""
    old, ink = [bpy.data.images.new(n, WIDE, DEEP, float_buffer=True, is_data=True) for n in ("old", "ink")]
    import numpy as np
    ys, xs = np.mgrid[0:DEEP, 0:WIDE].astype(np.float32)

    def stroke(on, a, b, thick):
        """The nearer to the line from a to b, the more ink."""
        low = [int(max(0, min(p, q) - thick - 2)) for p, q in zip(a, b)]
        high = [int(max(p, q) + thick + 3) for p, q in zip(a, b)]
        part = (slice(low[1], min(high[1], DEEP)), slice(low[0], min(high[0], WIDE)))
        px, py = xs[part] - a[0], ys[part] - a[1]
        dx, dy = b[0] - a[0], b[1] - a[1]
        t = np.clip((px * dx + py * dy) / max(dx * dx + dy * dy, 1e-6), 0, 1)
        away = np.hypot(px - t * dx, py - t * dy)
        on[part] = np.maximum(on[part], np.clip(thick - away + 0.5, 0, 1))

    maze = np.zeros((DEEP, WIDE), np.float32)
    centre, rings, step = (1545, 700), 9, 47
    counts = [1] + [max(8, 8 * 2 ** int(math.log2(max(1, r / 1.6)))) if r > 1 else 8 for r in range(1, rings + 1)]
    # Every cell (ring, place) is opened to a neighbour once: a maze without loops
    seen, stack, opened = {(0, 0)}, [(0, 0)], set()
    def near(ring, k):
        n = counts[ring]
        if ring:
            yield ring, (k + 1) % n
            yield ring, (k - 1) % n
            yield ring - 1, k * counts[ring - 1] // n
        if ring < rings:
            m = counts[ring + 1]
            for j in range(m):
                if j * n // m == k:
                    yield ring + 1, j
    while stack:
        way = [c for c in near(*stack[-1]) if c not in seen]
        if not way:
            stack.pop()
            continue
        to = rng.choice(way)
        opened |= {(stack[-1], to), (to, stack[-1])}
        seen.add(to)
        stack.append(to)
    def point(r, a):
        shake = 1.6 * noise.noise(Vector((r * 0.02, a * 5, 0)))
        return centre[0] + (r + shake) * math.cos(a), centre[1] + (r + shake) * math.sin(a)
    door = rng.randrange(counts[rings])
    for ring in range(1, rings + 1):
        n = counts[ring]
        for k in range(n):
            a, b, inner, outer = math.tau * k / n, math.tau * (k + 1) / n, ring * step, (ring + 1) * step
            inner, outer = inner - step * 0.35, outer - step * 0.35
            if ((ring, k), (ring - 1, k * counts[ring - 1] // n)) not in opened:
                pieces = max(2, int((b - a) * inner / 14))
                for i in range(pieces):
                    stroke(maze, point(inner, a + (b - a) * i / pieces), point(inner, a + (b - a) * (i + 1) / pieces), 3.4 + noise.noise(Vector((i, ring, k))))
            if ((ring, k), (ring, (k - 1) % n)) not in opened:
                stroke(maze, point(inner, a), point(outer, a), 3.3)
            if ring == rings and k != door:
                for i in range(6):
                    stroke(maze, point(outer, a + (b - a) * i / 6), point(outer, a + (b - a) * (i + 1) / 6), 4.6)
    for i in range(24):  # a frame of rays round it
        a = math.tau * i / 24
        r = (rings + 1) * step - step * 0.35
        stroke(maze, point(r + 14, a), point(r + (34 if i % 2 else 52), a), 2.6)
    for i in range(10):  # the goal in its middle
        stroke(maze, point(15, math.tau * i / 10), point(15, math.tau * (i + 1) / 10), 5)

    text = np.zeros((DEEP, WIDE), np.float32)
    for row in range(23):
        y = 1230 - row * 46
        x = 130 + (190 if row < 4 else 0)
        end = 890 - (rng.random() * 90 if row % 6 == 5 else 0)
        while x < end:  # loops that run on, like a hand in a hurry
            long, last, phase = rng.randrange(3, 10) * 9, None, rng.random() * 6
            highs = [rng.choice((6, 6, 7, 6, 15, 7, 13, 6)) for _ in range(12)]
            for i in range(long * 2 // 3):
                a = phase + i * 0.7
                high = highs[int(a / math.tau) % 12]
                now = (x + i * 1.5 + 3.2 * math.cos(a), y + high * (1 + math.sin(a)) * 0.9 - (9 if high == 13 else 0) + 2 * math.sin(i * 0.05 + row))
                if last:
                    stroke(text, last, now, 0.9 + 0.7 * max(0, -math.cos(a)))
                last = now
            x += long + 20
    # A large first letter in a box of leaves
    for a, b in (((130, 1080), (290, 1080)), ((290, 1080), (290, 1260)), ((290, 1260), (130, 1260)), ((130, 1260), (130, 1080)), ((170, 1110), (170, 1235)), ((170, 1112), (250, 1112))):
        stroke(text, a, b, 6 if a[0] in (170,) else 2.5)
    for i in range(60):
        t = i / 60 * math.tau * 3
        r = 8 + 20 * i / 60
        stroke(text, (225 + r * math.cos(t), 1185 + r * math.sin(t)), (225 + r * math.cos(t + 0.32), 1185 + r * math.sin(t + 0.32)), 1.8)

    order = np.hypot(xs - centre[0], ys - centre[1]) / ((rings + 1.3) * step)
    for image, r, g in ((old, text, text), (ink, np.clip(order, 0, 1), maze)):
        pixels = np.ones((DEEP, WIDE, 4), np.float32)
        pixels[..., 0], pixels[..., 1], pixels[..., 2] = r, g, 0
        image.pixels.foreach_set(pixels.ravel())
        image.pack()
    return old, ink


def page_height(u):
    """u: -1 at the left edge, 0 in the fold, 1 at the right edge."""
    a = abs(u)
    return 0.012 + 0.036 * (1 - math.exp(-a * 9)) * (1 - 0.42 * a * a)


def book(old):
    half, deep = 0.235, 0.32
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    cuts, rows = 96, 24
    grid = [[bm.verts.new((half * u, deep * (v - 0.5), page_height(u) + 0.0012 * noise.noise(Vector((u * 4, v * 3, 2))))) for u in (i / cuts * 2 - 1 for i in range(cuts + 1))] for v in (k / rows for k in range(rows + 1))]
    for k in range(rows):
        for i in range(cuts):
            f = bm.faces.new((grid[k][i], grid[k][i + 1], grid[k + 1][i + 1], grid[k + 1][i]))
            for loop, (a, b) in zip(f.loops, ((i, k), (i + 1, k), (i + 1, k + 1), (i, k + 1))):
                loop[uv].uv = (a / cuts, b / rows)
    paper = look("page", (0.5, 0.37, 0.2), 0.75, grain=(0.7, 0.56, 0.35), bump=0.1, scale=9)
    nodes, links = paper.node_tree.nodes, paper.node_tree.links
    s = nodes["Principled BSDF"]
    was = s.inputs["Base Color"].links[0].from_socket
    picture, mix = nodes.new("ShaderNodeTexImage"), nodes.new("ShaderNodeMix")
    picture.image = old
    mix.data_type = "RGBA"
    mix.inputs[7].default_value = (0.05, 0.025, 0.012, 1)
    scale = nodes.new("ShaderNodeMath")
    scale.operation = "MULTIPLY"
    scale.inputs[1].default_value = 0.8
    links.new(picture.outputs[0], scale.inputs[0])
    links.new(scale.outputs[0], mix.inputs[0])
    links.new(was, mix.inputs[6])
    links.new(mix.outputs[2], s.inputs["Base Color"])
    pages = add("pages", bm, paper)
    # The other leaves below it, a little uneven
    for i in range(16):
        bm = bmesh.new()
        down = (i + 1) / 17
        grow = 0.004 * noise.noise(Vector((i * 0.9, 1, 1))) + 0.004 * down
        rims = [[bm.verts.new(((half + grow) * u, y * (deep / 2 + grow * 0.6), page_height(u) * (1 - down) + 0.007 * down)) for u in (k / 48 * 2 - 1 for k in range(49))] for y in (-1, 1)]
        for k in range(48):
            bm.faces.new((rims[0][k], rims[0][k + 1], rims[1][k + 1], rims[1][k]))
        add("leaf", bm, LOOKS["paper"])
    box("binding", (2 * half + 0.03, deep + 0.022, 0.006), (0, 0, 0), LOOKS["leather"], bevel=0.0025)
    # A ribbon out of the fold
    bm = bmesh.new()
    line = [(0.004, 0.16, 0.03), (0.0, 0.05, 0.02), (0.004, -0.1, 0.02), (0.012, -0.17, 0.018), (0.02, -0.2, 0.004), (0.035, -0.235, 0.003), (0.03, -0.27, 0.003)]
    for a, b in zip(line, line[1:]):
        bm.faces.new([bm.verts.new((x + s_, y, z)) for (x, y, z), s_ in ((a, -0.004), (a, 0.004), (b, 0.004), (b, -0.004))])
    add("ribbon", bm, look("ribbon", (0.35, 0.02, 0.02), 0.5))
    return pages


old, ink = writing()
pages = book(old)
# The table and what lies on it
box("table", (2.4, 1.1, 0.05), (0, 0.0, -0.05), LOOKS["wood"], bevel=0.006)
bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, "..", "Labryothek", "Figures", "einrichtung.glb"))
imported = {o.name: o for o in bpy.context.selected_objects}
places = {"skull": ((-0.33, 0.27, 0), 0.75, 1.15), "hourglass": ((0.46, 0.27, 0), 0.3, 1.1), "ammonite": ((0.45, -0.02, 0), -0.6, 0.6), "crystal": ((0.1, 0.33, 0), 0.4, 0.8), "jar": ((0.64, 0.4, 0), 0.0, 1.2)}
for name, thing in imported.items():
    if name not in places:
        bpy.data.objects.remove(thing)
        continue
    at, turn, size = places[name]
    thing.rotation_mode = "XYZ"
    thing.location, thing.rotation_euler, thing.scale = at, (thing.rotation_euler.x, thing.rotation_euler.y, turn), (1.8 * size,) * 3
    for slot in thing.material_slots:
        slot.material = LOOKS.get(slot.material.name.split(".")[0], LOOKS["stone"])
leathers = [look(f"back{i}", c, 0.5, bump=0.3, scale=60) for i, c in enumerate([(0.15, 0.02, 0.015), (0.03, 0.06, 0.035), (0.02, 0.035, 0.09), (0.16, 0.08, 0.025), (0.07, 0.03, 0.06), (0.05, 0.04, 0.035), (0.22, 0.15, 0.08)])]


def closed_book(at, size, turn):
    """Lies flat; size: along its back, deep, thick."""
    long, deep, thick = size
    cover = rng.choice(leathers)
    from mathutils import Matrix
    around = Matrix.Rotation(turn, 3, "Z")
    for z in (0, thick - 0.004):
        box("board", (long, deep, 0.004), Vector(at) + Vector((0, 0, z)), cover, turn, 0.0015)
    box("block", (long - 0.012, deep - 0.01, thick - 0.008), Vector(at) + around @ Vector((0, 0.003, 0)) + Vector((0, 0, 0.004)), LOOKS["paper"], turn, 0.001)
    box("back", (long, 0.012, thick), Vector(at) + around @ Vector((0, -deep / 2, 0)), cover, turn, 0.005)
    for x in (-0.36, -0.2, 0.2, 0.36):
        box("band", (0.004, 0.0135, thick + 0.001), Vector(at) + around @ Vector((x * long, -deep / 2 - 0.0008, -0.0004)), LOOKS["brass"], turn, 0.001)


z = 0
for thick, turn in ((0.045, 0.12), (0.035, -0.08), (0.05, 0.2)):
    closed_book((-0.6, 0.42, z), (0.29, 0.2, thick), turn)
    z += thick
# The candle: burnt down, wax has run over its dish
CANDLE = Vector((0.31, 0.12, 0))
lathe("dish", [(0.062, 0), (0.066, 0.004), (0.07, 0.012), (0.074, 0.014), (0.071, 0.009), (0.03, 0.007), (0.021, 0.012), (0.024, 0.03), (0.027, 0.032), (0.022, 0.034)], CANDLE, LOOKS["brass"])
tall = 0.115
lathe("candle", [(0.026, 0.01), (0.022, 0.03), (0.0205, 0.07), (0.021, tall - 0.012), (0.0215, tall - 0.004), (0.0195, tall), (0.016, tall - 0.004), (0.004, tall - 0.007)], CANDLE, wax, wobble=0.12)
for i in range(9):
    a = rng.random() * math.tau
    long, r = 0.02 + rng.random() * 0.05, 0.0028 + rng.random() * 0.002
    lathe("drop", [(0.0005, 0), (r, 0.003), (r * 1.15, 0.007), (r * 0.7, 0.02), (r * 0.6, long), (0.0005, long + 0.004)], CANDLE + Vector((0.0205 * math.cos(a), 0.0205 * math.sin(a), tall - 0.006 - long)), wax, 16)
lathe("wick", [(0.0011, tall - 0.01), (0.001, tall + 0.009), (0.0004, tall + 0.011)], CANDLE, look("wick", (0.01, 0.008, 0.006), 0.9), 12)
WICK = CANDLE + Vector((0, 0, tall + 0.008))
# A quill in its ink beside the book, and a key
lathe("ink", [(0.026, 0), (0.028, 0.004), (0.028, 0.026), (0.02, 0.034), (0.012, 0.037), (0.012, 0.044), (0.015, 0.046), (0.011, 0.047), (0.009, 0.03)], (-0.34, -0.06, 0), look("inkglass", (0.02, 0.03, 0.05), 0.08))
bm = bmesh.new()
stem = [Vector((-0.34, -0.06, 0.02)) + Vector((-0.055 * t - 0.05 * t * t, 0.05 * t, 0.25 * t)) for t in (i / 40 for i in range(41))]
for i, (a, b) in enumerate(zip(stem, stem[1:])):
    t = i / 40
    for side in (-1, 1):
        w0, w1 = [0 if q < 0.28 else 0.024 * math.sin(math.pi * min(1, (q - 0.28) / 0.72) ** 0.6) * (1 if side < 0 else 0.6) for q in (t, t + 1 / 40)]
        off = Vector((0.8, 0.5, 0.25)) * side
        if w1:
            bm.faces.new([bm.verts.new(p) for p in (a, b, b + off * w1 + Vector((0, 0, 0.012)), a + off * w0 + Vector((0, 0, 0.012)))])
    n = [bm.verts.new(p + Vector(o) * 0.0014 * (1.3 - t)) for p in (a, b) for o in ((1, 0, 0), (-0.5, 0.86, 0), (-0.5, -0.86, 0))]
    for k in range(3):
        bm.faces.new((n[k], n[(k + 1) % 3], n[3 + (k + 1) % 3], n[3 + k]))
add("quill", bm, look("feather", (0.62, 0.55, 0.45), 0.7))
# Behind it, out of focus: shelves full of books
for row in range(4):
    z = -0.35 + row * 0.42
    box("shelf", (4.4, 0.3, 0.03), (0, 1.75, z), LOOKS["wood"])
    x = -2.1
    while x < 2.1:
        if rng.random() < 0.06:
            x += 0.1
        thick, high = 0.03 + rng.random() * 0.035, 0.26 + rng.random() * 0.09
        box("old", (thick, 0.2, high), (x, 1.7 + rng.random() * 0.03, z + 0.03), rng.choice(leathers), 0, 0.006)
        for up in (0.2, 0.75):
            box("gold", (thick + 0.001, 0.2, 0.006), (x, 1.698, z + 0.03 + high * up), LOOKS["brass"], 0, 0.001)
        x += thick + 0.003
box("behind", (4.6, 0.02, 2.4), (0, 1.92, -0.6), LOOKS["wood"])
for x in (-1.15, 0.1, 1.3):
    box("post", (0.07, 0.34, 2.4), (x, 1.74, -0.6), LOOKS["wood"])

# ---- The picture ----
camera = bpy.data.objects.new("camera", bpy.data.cameras.new("camera"))
camera.location = (0.045, -0.66, 0.5)
camera.rotation_euler = (Vector((0.045, 0.13, 0.06)) - camera.location).to_track_quat("-Z", "Y").to_euler()
camera.data.lens = 34
camera.data.dof.use_dof, camera.data.dof.focus_distance, camera.data.dof.aperture_fstop = True, (Vector((0.1, 0, 0.04)) - camera.location).length, 3.2
scene.collection.objects.link(camera)
scene.camera = camera
scene.world = bpy.data.worlds.new("world")
scene.world.use_nodes = True
scene.world.node_tree.nodes["Background"].inputs[0].default_value = (0, 0, 0, 1)
scene.render.engine = "CYCLES"
bpy.context.preferences.addons["cycles"].preferences.compute_device_type = "OPTIX"
bpy.context.preferences.addons["cycles"].preferences.get_devices()
for device in bpy.context.preferences.addons["cycles"].preferences.devices:
    device.use = device.type == "OPTIX"
scene.cycles.device, scene.cycles.samples, scene.cycles.use_denoising = "GPU", 48 if QUICK else 400, True
scene.cycles.sample_clamp_indirect = 3
scene.render.resolution_x, scene.render.resolution_y = (960, 540) if QUICK else (1920, 1080)
scene.render.image_settings.file_format, scene.render.image_settings.color_mode, scene.render.image_settings.quality = "WEBP", "RGB", 93
scene.view_settings.view_transform = "Standard"


def light(kind, at, colour, power, size, to=None):
    lamp = bpy.data.objects.new("lamp", bpy.data.lights.new("lamp", kind))
    lamp.data.energy, lamp.data.color, lamp.location = power, colour, at
    if kind == "AREA":
        lamp.data.size = size
        lamp.rotation_euler = (Vector(to) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
    else:
        lamp.data.shadow_soft_size = size
    scene.collection.objects.link(lamp)
    return lamp


def shoot(name):
    scene.render.filepath = os.path.join(OUT, f"laden_{name}.webp")
    bpy.ops.render.render(write_still=True)


warm = (1, 0.52, 0.2)
for name, side in (("kerze1", -1), ("kerze2", 1)):
    lamps = [light("POINT", WICK + Vector((side * 0.008, -0.002, 0.022)), warm, 5.5, 0.008),
             light("AREA", (-0.9, 0.9, 1.3), warm, 7, 0.5, (0, 1.8, 0.2)),  # another one somewhere far behind
             light("AREA", (0.3, -1.3, 0.5), warm, 1.1, 0.8, (0, 0, 0))]  # what the room throws back
    shoot(name)
    for lamp in lamps:
        bpy.data.objects.remove(lamp)
lamps = [light("AREA", (-1.5, 0.7, 1.35), (0.38, 0.58, 1), 34, 0.22, (0.05, 0.05, 0))]
shoot("mond")
for lamp in lamps:
    bpy.data.objects.remove(lamp)

# The ink alone: everything else is black
black, shine = bpy.data.materials.new("black"), bpy.data.materials.new("shine")
for m, picture in ((black, None), (shine, ink)):
    m.use_nodes = True
    nodes, links = m.node_tree.nodes, m.node_tree.links
    nodes.clear()
    out, glow = nodes.new("ShaderNodeOutputMaterial"), nodes.new("ShaderNodeEmission")
    glow.inputs[0].default_value = (0, 0, 0, 1)
    links.new(glow.outputs[0], out.inputs[0])
    if picture:
        source = nodes.new("ShaderNodeTexImage")
        source.image = picture
        links.new(source.outputs[0], glow.inputs[0])
for thing in scene.objects:
    for slot in thing.material_slots:
        slot.material = shine if thing == pages else black
scene.view_settings.view_transform = "Raw"
scene.cycles.use_denoising, scene.cycles.samples = False, 64 if QUICK else 256
shoot("tinte")
bpy.context.view_layer.update()
at = world_to_camera_view(scene, camera, WICK)
print(f"WICK {at.x:.4f} {1 - at.y:.4f}")
