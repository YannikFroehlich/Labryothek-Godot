"""Renders the logo of the game, Labryothek/Pictures/logo.png: a round labyrinth of gold with the open book in its middle, and the name below.

  blender --background --python Sculpting/logo.py [-- preview]
"""
import math
import os
import sys

import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
QUICK = "preview" in sys.argv
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def look(name, colour, rough, metal=1.0, scratches=0.0, glow=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nodes, links = m.node_tree.nodes, m.node_tree.links
    s = nodes["Principled BSDF"]
    s.inputs["Base Color"].default_value, s.inputs["Roughness"].default_value, s.inputs["Metallic"].default_value = (*colour, 1), rough, metal
    if glow:
        s.inputs["Emission Color"].default_value, s.inputs["Emission Strength"].default_value = (*colour, 1), glow
    if scratches:  # hammered and worn a little
        place, wool, b = nodes.new("ShaderNodeTexCoord"), nodes.new("ShaderNodeTexNoise"), nodes.new("ShaderNodeBump")
        wool.inputs["Scale"].default_value, wool.inputs["Detail"].default_value = 9, 6
        b.inputs["Strength"].default_value, b.inputs["Distance"].default_value = scratches, 0.02
        links.new(place.outputs["Object"], wool.inputs["Vector"])
        links.new(wool.outputs[0], b.inputs["Height"])
        links.new(b.outputs[0], s.inputs["Normal"])
    return m


GOLD, BRONZE = look("gold", (0.95, 0.58, 0.17), 0.2, scratches=0.1), look("bronze", (0.62, 0.31, 0.1), 0.28, scratches=0.15)
DARK = look("dark", (0.2, 0.085, 0.03), 0.4, scratches=0.5)
PAPER = look("paper", (1, 0.5, 0.12), 0.35, 0.7, glow=0.35)


def wire(points, material, thick, high, closed=False, z=0.0):
    """A wall with rounded edges along a line."""
    c = bpy.data.curves.new("wall", "CURVE")
    c.dimensions, c.resolution_u = "3D", 2
    s = c.splines.new("POLY")
    s.points.add(len(points) - 1)
    for p, (x, y) in zip(s.points, points):
        p.co = (x, y, z, 1)
    s.use_cyclic_u = closed
    # The section: a rounded rectangle
    d = bpy.data.curves.new("section", "CURVE")
    d.dimensions = "2D"
    r = thick * 0.32
    corner = [(sx * (thick / 2 - r) + r * math.cos(a), sy * (high / 2 - r) + r * math.sin(a))
              for sx, sy, start in ((1, 1, 0), (-1, 1, 90), (-1, -1, 180), (1, -1, 270)) for a in (math.radians(start + 15 * i) for i in range(7))]
    e = d.splines.new("POLY")
    e.points.add(len(corner) - 1)
    for p, (x, y) in zip(e.points, corner):
        p.co = (x, y, 0, 1)
    e.use_cyclic_u = True
    section = bpy.data.objects.new("section", d)
    scene.collection.objects.link(section)
    section.hide_render = True
    c.bevel_mode, c.bevel_object, c.use_fill_caps, c.twist_mode = "OBJECT", section, True, "Z_UP"
    c.materials.append(material)
    o = bpy.data.objects.new("wall", c)
    scene.collection.objects.link(o)


def arc(r, a, b):
    n = max(3, int(abs(b - a) / 2))
    return [(r * math.cos(math.radians(a + (b - a) * i / n)), r * math.sin(math.radians(a + (b - a) * i / n))) for i in range(n + 1)]


# ---- The labyrinth: rings with gaps, joined by short walls. The way in is below, the last gap opens above the book ----
wire(arc(3.0, -90 + 9, 270 - 9), GOLD, 0.3, 0.5)
for r, gaps in ((2.55, (62, 196)), (2.1, (128, 318)), (1.65, (20, 238))):
    turn = sorted(gaps)
    for a, b in ((turn[0], turn[1]), (turn[1], turn[0] + 360)):
        half = math.degrees(0.29 / r)
        wire(arc(r, a + half, b - half), BRONZE, 0.2, 0.34)
for a, low, high in ((95, 2.55, 3.0), (245, 2.55, 3.0), (-22, 2.55, 3.0), (30, 2.1, 2.55), (165, 2.1, 2.55), (282, 2.1, 2.55), (75, 1.65, 2.1), (190, 1.65, 2.1), (350, 1.65, 2.1)):
    wire([(q * math.cos(math.radians(a)), q * math.sin(math.radians(a))) for q in (low, high)], BRONZE, 0.2, 0.32)


# ---- The book ----
def sheet(side, lift, wide, deep, material, thick, fall=0.0):
    """Half of an open book, seen from above and a little from the front."""
    n, verts, faces = 24, [], []
    for i in range(n + 1):
        u = i / n
        x, arch = side * u * wide, 0.27 * math.sin(math.pi * min(1, u * 1.15) ** 0.62) * (1 - 0.35 * u)
        for y in (-deep / 2, deep / 2):
            verts.append((x, y + 0.75 * arch - fall, lift + arch))
    for i in range(n):
        q = (2 * i, 2 * i + 2, 2 * i + 3, 2 * i + 1)
        faces.append(q if side > 0 else q[::-1])
    mesh = bpy.data.meshes.new("sheet")
    mesh.from_pydata(verts, [], faces)
    mesh.materials.append(material)
    for f in mesh.polygons:
        f.use_smooth = True
    o = bpy.data.objects.new("sheet", mesh)
    scene.collection.objects.link(o)
    m = o.modifiers.new("thick", "SOLIDIFY")
    m.thickness, m.offset = thick, -1
    b = o.modifiers.new("edge", "BEVEL")
    b.width, b.segments, b.limit_method = 0.018, 3, "ANGLE"


for side in (-1, 1):
    sheet(side, 0.05, 1.13, 1.36, BRONZE, 0.08, 0.07)
    sheet(side, 0.19, 1.04, 1.24, GOLD, 0.08, 0.035)
    sheet(side, 0.28, 1.0, 1.2, PAPER, 0.05)


# ---- The name ----
def text(words, size, at, material, deep, edge):
    c = bpy.data.curves.new(words, "FONT")
    c.font = bpy.data.fonts.load(os.path.join(HERE, "..", "Labryothek", "Font", "Jaro-Regular.ttf"))
    c.body, c.size, c.align_x, c.align_y = words, size, "CENTER", "CENTER"
    c.extrude, c.bevel_depth, c.bevel_resolution, c.space_character = deep, edge, 4, 1.04
    c.materials.append(material)
    o = bpy.data.objects.new(words, c)
    o.location = at
    scene.collection.objects.link(o)
    return o


text("Labryothek", 2.6, (0, -4.55, 0), GOLD, 0.14, 0.06)
text("Labryothek", 2.6, (0, -4.6, -0.16), DARK, 0.12, 0.15)  # a darker rim round it


# ---- Light: a warm window for the gold to mirror, the candle below and the cold moon on the edges ----
def lamp(at, aim, size, power, colour):
    l = bpy.data.lights.new("lamp", "AREA")
    l.shape, l.size, l.size_y, l.energy, l.color = "RECTANGLE", *size, power, colour
    o = bpy.data.objects.new("lamp", l)
    o.location, o.rotation_euler = at, (Vector(aim) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
    scene.collection.objects.link(o)
    return o


lamp((-5, 5, 9), (0, -1, 0), (7, 2.5), 900, (1, 0.8, 0.55))
lamp((6, -9, 5), (0, -3, 0), (8, 1.5), 420, (1, 0.45, 0.16))
lamp((9, 6, 3), (0, 0, 0), (2, 7), 380, (0.45, 0.62, 1))
lamp((-10, -4, 3), (0, -2, 0), (1.5, 8), 260, (1, 0.6, 0.3))
lamp((0, 5.2, 40), (0, 5.2, 0), (34, 19), 3300, (1, 0.84, 0.58)).rotation_euler = (0, 0, 0)  # what the faces turned to the camera mirror, the lower half of the name less
world = bpy.data.worlds.new("dark")
scene.world = world
world.use_nodes = True
world.node_tree.nodes["Background"].inputs[0].default_value = (0.05, 0.028, 0.016, 1)

camera = bpy.data.objects.new("camera", bpy.data.cameras.new("camera"))
camera.location, camera.rotation_euler = (0, -4.6, 30), (math.radians(6.5), 0, 0)
camera.data.type, camera.data.lens = "PERSP", 85
camera.location.y = -1.45 - 30 * math.tan(math.radians(6.5))
scene.collection.objects.link(camera)
scene.camera = camera
r = scene.render
r.engine, r.film_transparent, r.resolution_x, r.resolution_y, r.resolution_percentage = "CYCLES", True, 1800, 1520, 40 if QUICK else 100
scene.cycles.samples, scene.cycles.use_denoising = 48 if QUICK else 300, True
scene.view_settings.view_transform, scene.view_settings.look = "Standard", "Medium High Contrast"
prefs = bpy.context.preferences.addons["cycles"].preferences
prefs.compute_device_type = "OPTIX"
prefs.get_devices()
for d in prefs.devices:
    d.use = d.type != "CPU"
scene.cycles.device = "GPU"
r.image_settings.file_format, r.image_settings.color_mode, r.image_settings.compression = "PNG", "RGBA", 90
r.filepath = os.environ.get("LOGO") or os.path.join(HERE, "..", "Labryothek", "Pictures", "logo.png")
bpy.ops.render.render(write_still=True)
