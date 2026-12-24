"""Paints the pictures on the walls: small scenes rendered in Blender, then turned into brush strokes and old varnish.

  blender --background --python Sculpting/paintings.py -- <folder> [scene ...]      renders the scenes into a folder
  blender --background --python Sculpting/paintings.py -- <folder> paint            paints them

The result is Labryothek/Pictures/gemaelde.png: 4 x 3 squares, the pictures stretched into them. The first eight are upright (3:4),
the others lie (4:3); Labryothek/portrait.gdshader and MazeMesh.Painting know that order.
"""
import math
import os
import random
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
FIGURES = os.path.join(HERE, "..", "Labryothek", "Figures")
UPRIGHT = ["ghost", "keeper", "still", "tower", "ravens", "corridor", "chair", "door"]
LYING = ["ship", "lighthouse", "graves", "ruin"]


# ---- The scenes ----

def render(folder, wanted):
    import bpy
    import bmesh
    from mathutils import Euler, Vector, noise

    rng = random.Random(3)

    def look(name, colour, rough=0.8, glow=0.0, metal=0.0):
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        shader = m.node_tree.nodes["Principled BSDF"]
        shader.inputs["Base Color"].default_value = (*colour, 1)
        shader.inputs["Roughness"].default_value, shader.inputs["Metallic"].default_value = rough, metal
        if glow:
            shader.inputs["Emission Color"].default_value = (*colour, 1)
            shader.inputs["Emission Strength"].default_value = glow
        return m

    def put(mesh, material, at=(0, 0, 0), turn=(0, 0, 0), size=(1, 1, 1), smooth=False):
        data = bpy.data.meshes.new("part")
        if smooth:
            for f in mesh.faces:
                f.smooth = True
        mesh.to_mesh(data)
        mesh.free()
        data.materials.append(material)
        thing = bpy.data.objects.new("part", data)
        thing.location, thing.rotation_euler, thing.scale = at, turn, size
        bpy.context.scene.collection.objects.link(thing)
        return thing

    def box(material, at, size, turn=(0, 0, 0)):
        mesh = bmesh.new()
        bmesh.ops.create_cube(mesh, size=1)
        return put(mesh, material, at, turn, size)

    def cone(material, at, low, high, tall, sides=24, turn=(0, 0, 0)):
        mesh = bmesh.new()
        bmesh.ops.create_cone(mesh, cap_ends=True, segments=sides, radius1=low, radius2=high, depth=tall)
        return put(mesh, material, at, turn)

    def ball(material, at, size):
        mesh = bmesh.new()
        bmesh.ops.create_uvsphere(mesh, u_segments=24, v_segments=16, radius=size)
        return put(mesh, material, at, smooth=True)

    def land(material, height, half=20, cells=130, at=(0, 0, 0)):
        mesh = bmesh.new()
        bmesh.ops.create_grid(mesh, x_segments=cells, y_segments=cells, size=half)
        for v in mesh.verts:
            v.co.z = height(v.co.x + at[0], v.co.y + at[1])
        return put(mesh, material, at, smooth=True)

    def lamp(at, colour, power, size=0.1, kind="POINT", aim=None):
        data = bpy.data.lights.new("lamp", kind)
        data.color, data.energy = colour, power
        if kind == "AREA":
            data.size = size
        elif kind == "SPOT":
            data.spot_size, data.shadow_soft_size = size, 0.05
        elif kind == "SUN":
            data.angle = size
        else:
            data.shadow_soft_size = size
        thing = bpy.data.objects.new("lamp", data)
        thing.location = at
        if aim:
            thing.rotation_euler = (Vector(aim) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
        bpy.context.scene.collection.objects.link(thing)

    def view(at, aim, lens=50):
        camera = bpy.data.objects.new("camera", bpy.data.cameras.new("camera"))
        camera.data.lens, camera.location = lens, at
        camera.rotation_euler = (Vector(aim) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
        bpy.context.scene.collection.objects.link(camera)
        bpy.context.scene.camera = camera

    def sky(low, high, power=1.0):
        world = bpy.data.worlds.new("sky")
        bpy.context.scene.world = world
        world.use_nodes = True
        nodes, links = world.node_tree.nodes, world.node_tree.links
        where, split, ramp, clouds, mix = (nodes.new(k) for k in ("ShaderNodeTexCoord", "ShaderNodeSeparateXYZ", "ShaderNodeValToRGB", "ShaderNodeTexNoise", "ShaderNodeMath"))
        clouds.inputs["Scale"].default_value, clouds.inputs["Detail"].default_value = 3.5, 6
        mix.operation = "MULTIPLY_ADD"
        mix.inputs[1].default_value, mix.inputs[2].default_value = 0.55, -0.27
        add = nodes.new("ShaderNodeMath")
        ramp.color_ramp.elements[0].color, ramp.color_ramp.elements[1].color = (*low, 1), (*high, 1)
        ramp.color_ramp.elements[0].position, ramp.color_ramp.elements[1].position = 0.0, 0.5
        links.new(where.outputs["Generated"], split.inputs[0])
        links.new(where.outputs["Generated"], clouds.inputs["Vector"])
        links.new(clouds.outputs[0], mix.inputs[0])
        links.new(split.outputs[2], add.inputs[0])
        links.new(mix.outputs[0], add.inputs[1])
        links.new(add.outputs[0], ramp.inputs[0])
        links.new(ramp.outputs[0], nodes["Background"].inputs[0])
        nodes["Background"].inputs[1].default_value = power

    def mist(thick, at=(0, 0, 3), size=(60, 60, 8), colour=(0.8, 0.85, 1)):
        m = bpy.data.materials.new("mist")
        m.use_nodes = True
        nodes, links = m.node_tree.nodes, m.node_tree.links
        nodes.remove(nodes["Principled BSDF"])
        scatter = nodes.new("ShaderNodeVolumeScatter")
        scatter.inputs["Color"].default_value, scatter.inputs["Density"].default_value = (*colour, 1), thick
        links.new(scatter.outputs[0], nodes["Material Output"].inputs["Volume"])
        box(m, at, size)

    known = {}

    def figure(file, at=(0, 0, 0), turn=0.0, size=1.0, piece=None, turns=None):
        """A model of the game. turns: bones and how far they are turned."""
        if file not in known:
            before = set(bpy.data.objects)
            bpy.ops.import_scene.gltf(filepath=os.path.join(FIGURES, file + ".glb"))
            new = set(bpy.data.objects) - before
            for thing in [o for o in new if o.name.startswith("Icosphere")]:
                new.remove(thing)
                bpy.data.objects.remove(thing)
            known[file] = new
            for thing in new:
                thing.hide_render = True
            colours = {"wood": (0.16, 0.07, 0.03), "leather": (0.25, 0.03, 0.02), "cloth": (0.05, 0.12, 0.07), "wine": (0.2, 0.02, 0.03), "brass": (0.7, 0.45, 0.13), "iron": (0.05, 0.05, 0.05), "stone": (0.35, 0.32, 0.28),
                       "marble": (0.7, 0.68, 0.62), "paper": (0.75, 0.65, 0.45), "glow": (1, 0.35, 0.05), "globe": (0.5, 0.4, 0.2), "wax": (0.8, 0.7, 0.5), "cover": (0.2, 0.05, 0.05)}
            for material in {s.material for o in new if o.type == "MESH" for s in o.material_slots} if file == "einrichtung" else ():
                nodes, links = material.node_tree.nodes, material.node_tree.links
                tint, mix = nodes.new("ShaderNodeVertexColor"), nodes.new("ShaderNodeMix")
                tint.layer_name = "Color"
                mix.data_type, mix.blend_type = "RGBA", "MULTIPLY"
                mix.inputs[0].default_value = 1
                mix.inputs[7].default_value = (*colours.get(material.name.split(".")[0], (0.1, 0.2, 0.05)), 1)
                links.new(tint.outputs[0], mix.inputs[6])
                links.new(mix.outputs[2], nodes["Principled BSDF"].inputs["Base Color"])
        for thing in known[file]:
            if thing.parent is None and (piece is None or thing.name == piece):
                thing.location, thing.scale = at, (size,) * 3
                thing.rotation_mode, thing.rotation_euler = "XYZ", (0, 0, turn)
                for part in [thing] + list(thing.children_recursive):
                    part.hide_render = False
                for bone, (x, y, z) in (turns or {}).items():
                    bent = thing.pose.bones.get(bone)
                    if bent:
                        bent.rotation_mode, bent.rotation_euler = "XYZ", (x, y, z)

    def shelf(x, y, turn, long, tall=2.4):
        """A wall of books."""
        wood = bpy.data.materials.get("shelf") or look("shelf", (0.06, 0.028, 0.012))
        out, way = Vector((math.cos(turn), math.sin(turn), 0)), Vector((-math.sin(turn), math.cos(turn), 0))
        middle = Vector((x, y, 0))
        box(wood, middle - out * 0.2 + Vector((0, 0, tall / 2)), (0.05, long, tall), (0, 0, turn))
        for k in range(6):
            box(wood, middle + Vector((0, 0, 0.08 + k * (tall - 0.1) / 5)), (0.42, long, 0.05), (0, 0, turn))
        for k in range(int(long / 1.2) + 1):
            box(wood, middle + way * (k * 1.2 - long / 2) + Vector((0, 0, tall / 2)), (0.44, 0.06, tall), (0, 0, turn))
        covers = [bpy.data.materials.get(f"cover{i}") or look(f"cover{i}", c, 0.6) for i, c in enumerate(((0.2, 0.03, 0.02), (0.05, 0.09, 0.05), (0.04, 0.05, 0.13), (0.22, 0.13, 0.04), (0.3, 0.24, 0.13)))]
        for k in range(5):
            at = -long / 2 + 0.05
            while at < long / 2 - 0.08:
                wide, high = rng.uniform(0.03, 0.08), rng.uniform(0.24, 0.38)
                if rng.random() < 0.93:
                    box(rng.choice(covers), middle + way * (at + wide / 2) + out * 0.05 + Vector((0, 0, 0.1 + k * (tall - 0.1) / 5 + high / 2)), (0.24, wide * 0.94, high), (0, 0, turn))
                at += wide

    def tree(material, at, tall, spread=1.0, seed=1):
        """A bare one."""
        source = random.Random(seed)
        lines, tips = [], []

        def grow(p, way, long, thick, left):
            points = [p]
            for _ in range(4):
                way = (way + Vector([source.uniform(-0.3, 0.3) for _ in range(3)]) * 0.8 + Vector((0, 0, 0.05))).normalized()
                p = p + way * long / 4
                points.append(p)
            lines.append((points, thick))
            if left == 0:
                tips.append(p)
                return
            for _ in range(3 if left > 1 else 2):
                aside = Vector((source.uniform(-1, 1), source.uniform(-0.6, 0.6), source.uniform(-0.1, 0.8))).normalized() * spread
                grow(points[source.randint(2, 4)], (way + aside).normalized(), long * source.uniform(0.55, 0.8), thick * 0.55, left - 1)

        grow(Vector(at), Vector((0.1, 0, 1)), tall * 0.42, tall * 0.035, 4)
        curve = bpy.data.curves.new("tree", "CURVE")
        curve.dimensions, curve.bevel_depth, curve.bevel_resolution = "3D", 1, 1
        for points, thick in lines:
            line = curve.splines.new("POLY")
            line.points.add(len(points) - 1)
            for i, q in enumerate(points):
                line.points[i].co, line.points[i].radius = (*q, 1), thick * (1 - 0.12 * i)
        curve.materials.append(material)
        thing = bpy.data.objects.new("tree", curve)
        bpy.context.scene.collection.objects.link(thing)
        return tips

    def raven(material, at, turn, size=1.0, flies=False):
        s = size
        ball(material, at, 0.13 * s).scale = (0.8, 1.7, 0.85)
        here, ahead = Vector(at), Euler((0, 0, turn)).to_matrix() @ Vector((1, 0, 0))
        bpy.context.scene.collection.objects[-1].rotation_euler = (0.5, 0, turn - math.pi / 2)
        ball(material, here + ahead * 0.2 * s + Vector((0, 0, 0.16 * s)), 0.085 * s)
        cone(material, here + ahead * 0.33 * s + Vector((0, 0, 0.15 * s)), 0.035 * s, 0.002, 0.16 * s, 8, (0, math.pi / 2, turn))
        if flies:
            for side in (-1, 1):
                box(material, here + Vector((side * 0.32 * s * ahead.y, -side * 0.32 * s * ahead.x, 0.1 * s)), (0.2 * s, 0.6 * s, 0.015), (side * 0.45, 0, turn))
        else:
            box(material, here - ahead * 0.27 * s - Vector((0, 0, 0.1 * s)), (0.3 * s, 0.09 * s, 0.03 * s), (0, -0.5, turn))

    def bumpy(x, y, scale, high, seed=0.0):
        return high * noise.fractal(Vector((x * scale + seed, y * scale, seed)), 0.9, 2.0, 5)

    # -- upright --

    def ghost():
        stone = look("stone", (0.12, 0.11, 0.1))
        box(stone, (0, 0, -0.05), (8, 12, 0.1))
        for side in (-1, 1):
            box(stone, (side * 1.7, 0.5, 1.6), (0.7, 0.7, 3.4))
            cone(stone, (side * 1.12, 0.4, 1.0), 0.13, 0.12, 2.2)
        for i in range(9):
            a = math.pi * (i + 0.5) / 9
            box(stone, (1.25 * math.cos(a), 0.45, 2.1 + 0.95 * math.sin(a)), (0.5, 0.6, 0.42), (0, math.pi / 2 - a, 0))
        box(look("back", (0.02, 0.022, 0.025)), (0, 4, 2), (8, 0.1, 6))
        figure("geist", (0, 0.15, 0), 0)
        lamp((-1.4, -1.6, 0.7), (1, 0.5, 0.18), 45, 0.05)
        lamp((0.5, 3, 2.6), (0.35, 0.5, 0.8), 160, 0.4)
        lamp((0, -3, 2.4), (0.8, 0.75, 0.6), 22, 0.6)
        mist(0.05, (0, 1.5, 2), (8, 6, 5))
        sky((0.01, 0.01, 0.012), (0.01, 0.01, 0.012))
        view((0.15, -3.4, 1.5), (0, 0, 1.28), 46)

    def keeper():
        box(look("back", (0.05, 0.035, 0.02)), (0, 2.2, 2), (8, 0.1, 6))
        figure("spielfigur", (0, 0, 0), 0.45)
        lamp((-1.0, -1.7, 1.9), (1, 0.66, 0.36), 95, 0.12)
        lamp((1.4, 1.2, 1.9), (0.4, 0.5, 0.8), 30, 0.2)
        lamp((0.4, -2.4, 1.3), (1, 0.8, 0.6), 9, 0.5)
        sky((0.01, 0.008, 0.006), (0.01, 0.008, 0.006))
        view((0.0, -2.35, 1.42), (0.02, 0, 1.2), 62)

    def still():
        cloth = look("cloth", (0.16, 0.015, 0.02))
        land(cloth, lambda x, y: 0.03 * math.sin(x * 9 + y * 3) * max(0, y - 0.1) + bumpy(x, y, 3, 0.012), 1.2, 90, (0, 0, 0))
        box(look("back", (0.035, 0.025, 0.015)), (0, 1.3, 1), (6, 0.1, 5))
        bone = look("bone", (0.52, 0.42, 0.26), 0.5)
        # A skull
        skull = bmesh.new()
        bmesh.ops.create_uvsphere(skull, u_segments=60, v_segments=40, radius=0.2)
        for v in skull.verts:
            x, y, z = v.co
            face = max(0, -y / 0.2)
            v.co = Vector((x * (1 - 0.25 * face * max(0, -z / 0.2 + 0.3)), y * 1.22, z * (0.95 if z > 0 else 0.86)))
            for ex in (-0.075, 0.075):
                d = math.hypot((x - ex) / 0.06, (z + 0.02) / 0.056)
                if y < 0:
                    v.co.y += 0.13 * math.exp(-d ** 4)
            if y < 0:
                v.co.y += 0.05 * math.exp(-(math.hypot(x / 0.026, (z + 0.1) / 0.036)) ** 4)
        put(skull, bone, (-0.17, -0.02, 0.17), (-0.05, 0, 0.3), (0.82,) * 3, smooth=True)
        for i, (c, w) in enumerate((((0.05, 0.09, 0.06), 0.5), ((0.2, 0.05, 0.02), 0.44))):
            box(look(f"book{i}", c), (0.3, 0.12, 0.05 + i * 0.09), (w, 0.36, 0.08), (0, 0, 0.2 - i * 0.35))
            box(look(f"page{i}", (0.6, 0.5, 0.32)), (0.3, 0.115, 0.05 + i * 0.09), (w * 0.98, 0.365, 0.06), (0, 0, 0.2 - i * 0.35))
        # An hourglass on the books
        brass, sand = look("brass", (0.6, 0.35, 0.09), 0.3, metal=1), look("sand", (0.6, 0.42, 0.2))
        for z in (0.2, 0.52):
            cone(brass, (0.32, 0.1, z), 0.1, 0.1, 0.02)
        for a in (0.3, 2.4, 4.5):
            cone(brass, (0.32 + 0.085 * math.cos(a), 0.1 + 0.085 * math.sin(a), 0.36), 0.007, 0.007, 0.32, 8)
        cone(sand, (0.32, 0.1, 0.25), 0.07, 0.006, 0.08)
        cone(sand, (0.32, 0.1, 0.42), 0.008, 0.045, 0.08)
        wax = look("wax", (0.75, 0.62, 0.4), 0.5)
        cone(brass, (-0.42, 0.28, 0.06), 0.11, 0.03, 0.08)
        cone(wax, (-0.42, 0.28, 0.25), 0.035, 0.03, 0.32)
        ball(look("flame", (1, 0.55, 0.15), glow=14), (-0.42, 0.28, 0.47), 0.024).scale = (0.8, 0.8, 2)
        lamp((-0.42, 0.2, 0.55), (1, 0.55, 0.2), 9, 0.03)
        lamp((-1.1, -1.6, 0.9), (1, 0.75, 0.5), 26, 0.15)
        sky((0.008, 0.007, 0.006), (0.008, 0.007, 0.006))
        view((0, -1.85, 0.55), (0, 0.02, 0.3), 55)

    def tower():
        sky((0.12, 0.16, 0.2), (0.008, 0.014, 0.035), 0.9)
        earth, stone = look("earth", (0.03, 0.035, 0.025)), look("stone", (0.1, 0.1, 0.105))
        land(earth, lambda x, y: 5.5 * math.exp(-((x - 0.8) ** 2 + (y - 9) ** 2) / 22) + bumpy(x, y, 0.22, 0.7) - 0.4, 24, 160, (0, 12, 0))
        cone(stone, (0.8, 9, 8.5), 1.35, 1.1, 8)
        for i in range(10):
            a = math.tau * i / 10
            box(stone, (0.8 + 1.25 * math.cos(a), 9 + 1.25 * math.sin(a), 12.9), (0.4, 0.4, 0.7), (0, 0, a))
        cone(stone, (0.8, 9, 12.5), 1.2, 1.4, 0.5)
        cone(look("roof", (0.03, 0.03, 0.045)), (0.8, 9, 14.6), 1.15, 0.02, 3.2)
        cone(stone, (2.3, 9.2, 6.6), 0.8, 0.75, 4)
        cone(look("roof2", (0.03, 0.03, 0.045)), (2.3, 9.2, 9.5), 0.95, 0.02, 2)
        warm = look("window", (1, 0.45, 0.1), glow=9)
        for x, z in ((0.62, 11.2), (1.05, 8.2)):
            box(warm, (x, 7.86 - (11.2 - z) * 0.035, z), (0.2, 0.12, 0.5))
        ball(look("moon", (0.9, 0.93, 0.8), glow=2.2), (-9, 40, 25), 2.6)
        lamp((-14, 18, 26), (0.6, 0.75, 1), 2.2, 0.01, "SUN", (1, 9, 8))
        dark = look("bark", (0.012, 0.011, 0.012))
        tree(dark, (-3.0, 2.0, 0.2), 6.5, 1.1, 5)
        tree(dark, (4.1, 4.5, 0.8), 4.6, 1.0, 8)
        for i in range(5):
            raven(dark, (-1.8 + i * 0.8, 6, 10.8 + math.sin(i * 2.1) * 1.3), rng.uniform(0, 1), 1.2, True)
        mist(0.018, (0, 14, 2), (50, 40, 5), (0.6, 0.75, 1))
        view((0, -9, 3.2), (0.1, 9, 7.6), 34)

    def ravens():
        sky((0.35, 0.16, 0.06), (0.03, 0.025, 0.03), 0.8)
        dark = look("bark", (0.014, 0.011, 0.01))
        land(look("earth", (0.03, 0.022, 0.014)), lambda x, y: bumpy(x, y, 0.3, 0.6), 20, 120, (0, 10, 0))
        tips = tree(dark, (0.1, 3, 0), 6.0, 1.15, 12)
        for tip in rng.sample(tips, 9):
            raven(dark, tip + Vector((0, -0.05, 0.1)), rng.choice((0.3, 2.8, -0.5, 3.5)), 1.35)
        for i in range(6):
            raven(dark, (rng.uniform(-3, 3), 7, rng.uniform(4, 7)), rng.uniform(0, 6), 1.5, True)
        ball(look("sun", (1, 0.28, 0.06), glow=2.2), (2.4, 30, 5.0), 2.4)
        rope = look("rope", (0.2, 0.15, 0.08))
        lamp((-4, -6, 5), (0.6, 0.6, 0.8), 260, 1)
        mist(0.012, (0, 12, 1.2), (40, 30, 2.4), (1, 0.7, 0.5))
        view((0, -7.5, 1.6), (0.1, 3, 3.2), 38)

    def corridor():
        sky((0.004, 0.004, 0.005), (0.004, 0.004, 0.005))
        box(look("floor", (0.07, 0.06, 0.05), 0.5), (0, 6, -0.05), (4, 22, 0.1))
        box(look("ceiling", (0.03, 0.018, 0.01)), (0, 6, 2.65), (4, 22, 0.1))
        for side in (-1, 1):
            shelf(side * 1.25, 5, 0 if side < 0 else math.pi, 14.4)
        box(look("end", (0.03, 0.028, 0.025)), (0, 13, 1.3), (4, 0.1, 3))
        box(look("carpet", (0.16, 0.015, 0.015)), (0, 5, 0.006), (0.95, 16, 0.012))
        figure("geist", (0.1, 8.2, 0), 0, 0.92)
        lamp((0, 11, 1.9), (0.55, 0.7, 1), 130, 0.15)
        for y, x in ((1.2, -0.85), (4.6, 0.85)):
            lamp((x, y, 1.3), (1, 0.5, 0.18), 15, 0.03)
            cone(look("wax", (0.8, 0.65, 0.4)), (x, y, 1.05), 0.03, 0.03, 0.2, 10)
            ball(look("flame", (1, 0.6, 0.2), glow=12), (x, y, 1.2), 0.02).scale = (1, 1, 2)
        mist(0.05, (0, 6, 1.3), (3, 14, 2.6))
        view((0, -2.6, 1.45), (0, 6, 1.25), 40)

    def chair():
        sky((0.006, 0.005, 0.004), (0.006, 0.005, 0.004))
        box(look("floor", (0.09, 0.045, 0.02), 0.5), (0, 0, -0.05), (8, 8, 0.1))
        wall = look("wall", (0.05, 0.055, 0.04))
        box(wall, (0, 1.5, 1.5), (8, 0.1, 4))
        for x in (-1.2, -0.4, 0.4, 1.2):
            box(look("panel", (0.06, 0.028, 0.012)), (x, 1.42, 0.55), (0.7, 0.05, 1.0))
        figure("einrichtung", (0.1, 0.35, 0), 0.35, 1.8, "armchair")
        # A shadow on the wall, though nobody sits there
        shade = look("shade", (0.004, 0.004, 0.004))
        ball(shade, (0.62, 1.4, 1.74), 0.15).scale = (0.85, 0.06, 1.5)
        ball(shade, (0.64, 1.4, 1.0), 0.33).scale = (0.95, 0.03, 1.7)
        for side in (-1, 1):
            cone(shade, (0.62 + side * 0.12, 1.4, 2.06), 0.022, 0.003, 0.34, 8, (0, side * 0.35, 0))
        lamp((-1.3, -1.2, 0.65), (1, 0.45, 0.14), 60, 0.06)
        lamp((-0.6, -2.4, 2.2), (0.9, 0.75, 0.55), 26, 0.4)
        view((-0.2, -3.6, 1.35), (0.2, 0.4, 0.98), 50)

    def door():
        sky((0.004, 0.004, 0.005), (0.004, 0.004, 0.005))
        stone, wood = look("stone", (0.1, 0.095, 0.085)), look("wood", (0.09, 0.04, 0.017))
        for x in (-1.75, 1.75):
            box(stone, (x, 0, 1.6), (2.3, 0.35, 3.4))
        box(stone, (0, 0, 2.9), (4, 0.35, 1.3))
        for k in range(9):  # steps down to the viewer
            box(stone, (0, -0.35 - k * 0.32, -0.09 - k * 0.16), (4 if k > 2 else 1.7 + k * 0.3, 0.34, 0.18))
        box(look("light", (1, 0.62, 0.2), glow=5), (0, 2.2, 1.2), (3, 0.05, 3))
        hinge = Vector((-0.6, 0.0, 0))
        for i in range(5):
            at = hinge + Vector((math.cos(-0.95), math.sin(-0.95), 0)) * (0.12 + i * 0.232)
            box(wood, at + Vector((0, 0, 1.13)), (0.222, 0.07, 2.24), (0, 0, -0.95))
        for z in (0.4, 1.8):
            box(look("iron", (0.02, 0.02, 0.02), 0.5), hinge + Vector((math.cos(-0.95), math.sin(-0.95), 0)) * 0.55 + Vector((0.03, -0.03, z)), (1.1, 0.07, 0.09), (0, 0, -0.95))
        # A hand's shadow, and somebody who waits behind it
        figure("geist", (0.3, 1.0, 0), 0.1, 0.86)
        lamp((0.5, 1.9, 2.2), (1, 0.6, 0.25), 90, 0.1)
        lamp((-1.6, -3.4, 2.6), (0.4, 0.5, 0.75), 42, 0.4)
        mist(0.06, (0, -0.8, 1), (4, 5, 4), (1, 0.85, 0.7))
        view((0.35, -4.4, 0.5), (0.02, 0, 0.98), 44)

    # -- lying --

    def ship():
        sky((0.2, 0.23, 0.2), (0.015, 0.02, 0.028), 0.9)
        wave = lambda x, y: 0.95 * math.sin(x * 0.55 + 0.9 * math.sin(y * 0.35)) * math.cos(y * 0.4 + 0.5) + 0.35 * abs(math.sin(x * 1.3 + y * 0.6)) + bumpy(x, y, 0.8, 0.28)
        sea = land(look("sea", (0.012, 0.04, 0.045), 0.18), wave, 26, 230, (0, 14, 0))
        wood, sail = look("wood", (0.05, 0.025, 0.012)), look("sail", (0.42, 0.36, 0.24))
        hull = bmesh.new()
        rows = []
        for i in range(17):
            t = i / 16 * 2 - 1
            half = 0.95 * (1 - abs(t) ** 3.2) ** 0.7 + 0.03
            high = 0.9 + 0.75 * t * t + (0.5 if t < -0.62 else 0)
            rows.append([hull.verts.new((t * 3.1 * (1 if z < 0 else 1.06), y, z)) for y, z in ((-half, high), (-half * 0.95, 0.35), (-half * 0.5, -0.5), (half * 0.5, -0.5), (half * 0.95, 0.35), (half, high))])
        for a, b in zip(rows, rows[1:]):
            for k in range(5):
                hull.faces.new((a[k], b[k], b[k + 1], a[k + 1]))
            hull.faces.new((a[5], b[5], b[0], a[0]))
        parent = bpy.data.objects.new("ship", None)
        bpy.context.scene.collection.objects.link(parent)
        parts = [put(hull, wood)]
        for x, tall in ((-1.7, 4.2), (0.1, 5.2), (1.7, 4.2)):
            parts.append(cone(wood, (x, 0, tall / 2 + 0.4), 0.08, 0.04, tall, 10))
            for k, wide in enumerate((1.7, 1.35, 0.95)):
                z = 1.55 + k * tall * 0.27
                parts.append(box(wood, (x, 0, z + tall * 0.24), (0.06, wide * 1.5, 0.06), (0, 0, 0.9)))
                if (x, k) == (1.7, 2):
                    continue  # this one is torn off
                cloth = bmesh.new()
                bmesh.ops.create_grid(cloth, x_segments=12, y_segments=12, size=0.5)
                for v in cloth.verts:
                    u, w = v.co.x * 2, v.co.y * 2
                    v.co = Vector((0.42 * (1 - u * u) * (1 - w * w * 0.6), v.co.x * wide * 1.45 * (1.08 - 0.1 * w), v.co.y * tall * 0.24))
                parts.append(put(cloth, sail, (x, 0, z + tall * 0.12), (0, 0, 0.9), smooth=True))
        parts.append(cone(wood, (3.7, 0, 2.15), 0.06, 0.02, 2.2, 8, (0, 1.15, 0)))
        for x in (-2.4, -2.05):
            parts.append(box(look("lantern", (1, 0.5, 0.12), glow=9), (x, -0.72, 1.35), (0.16, 0.05, 0.16)))
        for part in parts:
            part.parent = parent
        parent.location, parent.rotation_euler = (0.3, 7, 0.45), (0.24, -0.2, 0.25)
        lamp((8, 22, 16), (0.75, 0.85, 0.8), 2.6, 0.02, "SUN", (0, 7, 0))
        lamp((-9, -7, 16), (0.6, 0.7, 0.8), 1100, 2)
        foam = look("foam", (0.6, 0.65, 0.6))
        for _ in range(420):
            x, y = rng.uniform(-9, 9), rng.uniform(2, 16)
            if wave(x, y) > 0.85:
                ball(foam, (x, y, wave(x, y) + 0.02), rng.uniform(0.02, 0.09)).scale = (3.2, 1, 0.5)
        view((-0.5, -7, 1.9), (0.3, 7, 2.6), 36)

    def lighthouse():
        sky((0.16, 0.2, 0.28), (0.01, 0.014, 0.035), 0.8)
        land(look("sea", (0.01, 0.025, 0.04), 0.15), lambda x, y: 0.12 * math.sin(x * 1.1 + y * 0.4) + bumpy(x, y, 0.7, 0.16), 40, 220, (0, 30, 0))
        rock = look("rock", (0.045, 0.042, 0.045))
        land(rock, lambda x, y: max(-1, 3.6 * math.exp(-((x - 3.4) ** 2 / 9 + (y - 11) ** 2 / 14)) + bumpy(x, y, 0.55, 0.9, 3.0) - 0.8), 9, 130, (3.4, 11, 0))
        white, red = look("white", (0.55, 0.52, 0.47)), look("red", (0.3, 0.03, 0.02))
        for i in range(5):
            cone(white if i % 2 == 0 else red, (3.2, 10.5, 3.2 + i * 1.05), 0.75 - i * 0.07, 0.68 - i * 0.07, 1.05)
        cone(rock, (3.2, 10.5, 7.95), 0.62, 0.62, 0.1)
        ball(look("fire", (1, 0.75, 0.35), glow=30), (3.2, 10.5, 8.3), 0.25)
        cone(red, (3.2, 10.5, 8.9), 0.5, 0.02, 0.6)
        lamp((3.2, 10.0, 8.35), (1, 0.8, 0.45), 9000, math.radians(9), "SPOT", (-14, 4, 5.2))
        lamp((3.2, 10.0, 8.35), (1, 0.75, 0.4), 60, 0.2)
        ball(look("moon", (0.9, 0.92, 0.85), glow=1.6), (-13, 60, 17), 2.0)
        lamp((-12, 40, 14), (0.6, 0.72, 1), 1.6, 0.01, "SUN", (0, 10, 0))
        house = look("house", (0.14, 0.12, 0.1))
        box(house, (4.5, 10.2, 2.3), (1.3, 1, 1.9))
        box(look("window", (1, 0.45, 0.1), glow=7), (4.4, 9.67, 2.85), (0.2, 0.05, 0.25))
        mist(0.022, (-3, 12, 5), (40, 26, 12), (0.7, 0.8, 1))
        view((-1.2, -5, 2.6), (0.4, 10, 4.4), 34)

    def graves():
        sky((0.14, 0.17, 0.19), (0.015, 0.02, 0.03), 0.8)
        land(look("grass", (0.022, 0.03, 0.018)), lambda x, y: bumpy(x, y, 0.35, 0.5) + 0.05 * y, 18, 150, (0, 10, 0))
        stone, dark = look("stone", (0.13, 0.13, 0.125)), look("bark", (0.01, 0.01, 0.011))
        for i in range(26):
            x, y = rng.uniform(-6.5, 6.5), rng.uniform(0.2, 13)
            z = bumpy(x, y, 0.35, 0.5) + 0.05 * y
            lean = (rng.uniform(-0.16, 0.16), rng.uniform(-0.2, 0.2), rng.uniform(-0.4, 0.4))
            if i % 3 == 0:
                box(stone, (x, y, z + 0.55), (0.15, 0.13, 1.3), lean)
                box(stone, (x + 0.75 * lean[1], y, z + 0.8), (0.65, 0.12, 0.15), lean)
            else:
                box(stone, (x, y, z + 0.32), (0.58, 0.15, 0.8), lean)
                cone(stone, (x + 0.72 * lean[1], y - 0.72 * lean[0], z + 0.72), 0.29, 0.29, 0.15, 24, (math.pi / 2 + lean[0], lean[1], lean[2]))
        # A chapel in ruins
        box(stone, (2.6, 14, 2.2), (2.6, 3, 3.4))
        for side in (-1, 1):
            box(dark, (2.6 + side * 0.72, 14, 4.35), (1.95, 3.2, 0.12), (0, side * 0.72, 0))
        box(look("window", (1, 0.5, 0.14), glow=3.5), (2.6, 12.45, 2.6), (0.4, 0.05, 1.0))
        box(stone, (1.2, 13.2, 3.4), (1, 1, 6))
        cone(dark, (1.2, 13.2, 7.5), 0.85, 0.02, 2.4, 4)
        tree(dark, (-4.2, 5, 0.2), 6.5, 1.1, 21)
        raven(dark, (0.4, 1.4, bumpy(0.4, 1.4, 0.35, 0.5) + 0.9), 2.7, 0.9)
        box(stone, (0.4, 1.5, bumpy(0.4, 1.4, 0.35, 0.5) + 0.35), (0.62, 0.17, 0.9))
        figure("geist", (-1.0, 9.5, 0.55), 0.2, 0.9)
        ball(look("moon", (0.92, 0.93, 0.85), glow=1.9), (-8, 50, 19), 2.6)
        lamp((-9, 26, 15), (0.6, 0.72, 0.95), 2.4, 0.01, "SUN", (0, 6, 0))
        lamp((-3, -5, 4), (0.5, 0.6, 0.75), 150, 1)
        mist(0.035, (0, 9, 1.2), (30, 24, 2.4), (0.75, 0.85, 1))
        view((0, -5.2, 1.75), (0, 8, 2.7), 33)

    def ruin():
        sky((0.55, 0.32, 0.13), (0.06, 0.08, 0.12), 0.9)
        for k, (far, high, tint) in enumerate(((46, 13, 0.2), (30, 7, 0.11), (18, 3.4, 0.05))):
            land(look(f"hill{k}", (tint * 1.0, tint * 0.8, tint * 0.72)), lambda x, y, f=far, h=high, s=k * 9.1: h * max(0, 0.55 + 0.6 * noise.fractal(Vector((x * 0.09 + s, 0.05 * y, s)), 0.8, 2, 5)) * math.exp(-((y - f) / 7) ** 2) - 0.6, 34, 150, (0, far, 0))
        land(look("grass", (0.07, 0.065, 0.03)), lambda x, y: bumpy(x, y, 0.3, 0.5) - 0.2, 14, 110, (0, 8, 0))
        water = look("lake", (0.05, 0.05, 0.05), 0.06)
        box(water, (-3.5, 11, -0.12), (12, 6, 0.1))
        stone = look("stone", (0.2, 0.16, 0.11))
        for i in range(5):  # arches that carry nothing any more
            x = 0.4 + i * 1.65
            tall = (2.4, 3.6, 3.6, 3.1, 1.2)[i]
            cone(stone, (x, 7.4 + i * 0.35, tall / 2), 0.26, 0.23, tall, 14)
            box(stone, (x, 7.4 + i * 0.35, tall), (0.65, 0.65, 0.2))
            if i in (1, 2):
                for j in range(7):
                    a = math.pi * (j + 0.5) / 7
                    box(stone, (x + 0.825 + 0.82 * math.cos(a), 7.57 + i * 0.35, tall + 0.1 + 0.8 * math.sin(a)), (0.4, 0.5, 0.36), (0, math.pi / 2 - a, 0))
        for i in range(16):
            box(stone, (rng.uniform(-1.5, 7), rng.uniform(3, 8), 0.1), [rng.uniform(0.2, 0.6) for _ in range(3)], [rng.uniform(-1, 1) for _ in range(3)])
        tree(look("bark", (0.025, 0.018, 0.012)), (-4.6, 5.2, 0), 5.6, 1.1, 33)
        ball(look("sun", (1, 0.6, 0.25), glow=5), (-9, 64, 9), 1.9)
        lamp((-10, 40, 13), (1, 0.62, 0.3), 4.5, 0.02, "SUN", (2, 6, 0))
        lamp((4, -6, 6), (0.6, 0.7, 0.9), 420, 2)
        mist(0.012, (0, 22, 2), (60, 40, 5), (1, 0.8, 0.6))
        view((0, -5.5, 1.9), (0.3, 9, 2.5), 34)

    scenes = {f.__name__: f for f in (ghost, keeper, still, tower, ravens, corridor, chair, door, ship, lighthouse, graves, ruin)}
    for name in wanted or scenes:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        known.clear()
        scenes[name]()
        scene = bpy.context.scene
        scene.render.engine, scene.cycles.samples, scene.cycles.use_denoising = "CYCLES", 40, True
        scene.cycles.volume_bounces, scene.render.threads_mode, scene.render.threads = 0, "FIXED", 5
        scene.view_settings.view_transform = "AgX"
        scene.render.resolution_x, scene.render.resolution_y = (576, 768) if name in UPRIGHT else (768, 576)
        scene.render.filepath = os.path.join(os.path.abspath(folder), name + ".png")
        bpy.ops.render.render(write_still=True)
        print("PAINTED", name)


# ---- The brush ----

def paint(folder):
    import bpy
    import numpy as np

    def blur(a, size):
        """The mean of a square of 2 * size + 1."""
        for axis in (0, 1):
            pad = [(0, 0)] * a.ndim
            pad[axis] = (size + 1, size)
            c = np.cumsum(np.pad(a, pad, mode="edge"), axis=axis)
            a = (np.take(c, range(2 * size + 1, c.shape[axis]), axis) - np.take(c, range(0, c.shape[axis] - 2 * size - 1), axis)) / (2 * size + 1)
        return a

    def kuwahara(a, size):
        """Every spot takes the colour of its calmest quarter: that gives flat dabs with hard edges."""
        mean, half = [], size // 2
        middle, square = blur(a, half), blur((a ** 2).mean(2), half)
        best = None
        for dy in (-half, half):
            for dx in (-half, half):
                rows, columns = (np.clip(np.arange(n) - d, 0, n - 1) for n, d in zip(square.shape, (dy, dx)))
                m = middle[rows][:, columns]
                v = square[rows][:, columns] - (m ** 2).mean(2)
                best = (m, v) if best is None else (np.where((v < best[1])[..., None], m, best[0]), np.minimum(v, best[1]))
        return best[0]

    sheet = np.ones((1536, 2048, 4), np.float32)
    source = np.random.default_rng(5)
    for i, name in enumerate(UPRIGHT + LYING):
        picture = bpy.data.images.load(os.path.join(os.path.abspath(folder), name + ".png"))
        a = np.array(picture.pixels[:], np.float64).reshape(picture.size[1], picture.size[0], 4)[::-1, :, :3]
        bright = np.percentile(a.mean(2), 97)
        a = np.clip(a * min(1.9, 0.78 / max(bright, 0.05)), 0, 1)
        a = kuwahara(kuwahara(a, 4), 2)
        # Strokes: noise drawn along the edges of the picture, so they follow what is painted
        grey = blur(a.mean(2), 3)
        gy, gx = np.gradient(grey)
        angle = np.arctan2(blur(gx * gx - gy * gy, 6), blur(2 * gx * gy, 6))
        angle = (np.pi / 2 - angle) / 2 + np.pi / 2
        h, w = grey.shape
        ys, xs = np.mgrid[0:h, 0:w].astype(np.float64)
        rough = blur(source.random((h, w)), 1)
        drawn = np.zeros((h, w))
        for step in range(-9, 10):
            drawn += rough[np.clip(ys + step * np.sin(angle), 0, h - 1).astype(int), np.clip(xs + step * np.cos(angle), 0, w - 1).astype(int)]
        drawn = (drawn - drawn.mean()) / drawn.std()
        relief = np.clip(np.gradient(drawn, axis=0) * 0.5 + drawn * 0.35, -1.5, 1.5)
        a = a * (1 + 0.11 * relief[..., None]) + 0.006 * relief[..., None]
        # Few colours and brown varnish, darker towards the rim
        light = a.mean(2, keepdims=True)
        a = light + (a - light) * 0.88
        a = a * np.array([1.05, 0.95, 0.74]) + np.array([0.02, 0.013, 0.004])
        rim = np.maximum(np.abs(xs / w * 2 - 1), np.abs(ys / h * 2 - 1))
        a *= (1 - 0.5 * np.clip((rim - 0.72) / 0.28, 0, 1) ** 2)[..., None]
        for axis in (0, 1):  # to 512, between the two nearest rows
            at = np.linspace(0, a.shape[axis] - 1, 512)
            low, part = np.floor(at).astype(int), (at % 1).reshape((-1, 1, 1) if axis == 0 else (1, -1, 1))
            a = np.take(a, low, axis) * (1 - part) + np.take(a, np.minimum(low + 1, a.shape[axis] - 1), axis) * part
        sheet[i // 4 * 512:i // 4 * 512 + 512, i % 4 * 512:i % 4 * 512 + 512, :3] = np.clip(a, 0, 1)
    out = os.path.abspath(os.path.join(HERE, "..", "Labryothek", "Pictures", "gemaelde.png"))
    done = bpy.data.images.new("sheet", 2048, 1536, alpha=False)
    done.pixels.foreach_set(sheet[::-1].ravel())
    done.filepath_raw, done.file_format = out, "PNG"
    done.save()
    print("written", os.path.getsize(out) // 1024, "KB")


names = sys.argv[sys.argv.index("--") + 1:]
if names[1:] == ["paint"]:
    paint(names[0])
else:
    render(names[0], names[1:])
