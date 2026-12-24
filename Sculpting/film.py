"""Films how the player's figure stands in the main menu, without opening the game:

  godot --headless --path Labryothek -- --check=<folder> --only=film
  blender --background --python Sculpting/film.py -- <folder> [from] [to] [step]

The first writes <folder>/idle.bin (15 poses a second), the second draws them to <folder>/00000.png and so on.
"""
import json
import os
import struct
import sys

import bpy
import numpy as np
from mathutils import Vector

folder, first, last, step = (sys.argv[sys.argv.index("--") + 1:] + ["0", "900", "1"][len(sys.argv) - sys.argv.index("--") - 2:])[:4]
FIGURES = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Labryothek", "Figures")


def read(name):
    raw = open(os.path.join(FIGURES, name + ".glb"), "rb").read()
    size = struct.unpack("<I", raw[12:16])[0]
    info, data = json.loads(raw[20:20 + size]), raw[28 + size:]

    def values(index):
        a = info["accessors"][index]
        view = info["bufferViews"][a["bufferView"]]
        kind = {5121: "u1", 5123: "<u2", 5125: "<u4", 5126: "<f4"}[a["componentType"]]
        wide = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}[a["type"]]
        start, row = view.get("byteOffset", 0) + a.get("byteOffset", 0), view.get("byteStride") or np.dtype(kind).itemsize * wide
        flat = np.frombuffer(data, "u1", row * (a["count"] - 1) + np.dtype(kind).itemsize * wide, start)
        out = np.ndarray((a["count"], wide), kind, flat, strides=(row, np.dtype(kind).itemsize))
        return out / np.iinfo(kind).max if a.get("normalized") else out
    return info, values


bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def build(name, points, faces, colours):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(np.zeros((len(points), 3)), [], faces.reshape(-1, 3).tolist())
    mesh.shade_smooth()
    paint = mesh.color_attributes.new("paint", "FLOAT_COLOR", "POINT")
    paint.data.foreach_set("color", np.concatenate([np.clip(colours[:, :3] * 2.2, 0, 1), np.ones((len(points), 1))], 1).astype("f4").ravel())
    scene.collection.objects.link(bpy.data.objects.new(name, mesh))
    return mesh


def parts(name):
    info, values = read(name)
    for m in info["meshes"]:
        for i, p in enumerate(m["primitives"]):
            a = p["attributes"]
            points = values(a["POSITION"]).astype("f4")
            tone = np.array(info["materials"][p["material"]].get("pbrMetallicRoughness", {}).get("baseColorFactor", [1, 1, 1, 1]))[:3]
            colours = values(a["COLOR_0"])[:, :3] * tone if "COLOR_0" in a else np.tile(tone, (len(points), 1))
            yield build(f"{m['name']}{i}", points, values(p["indices"]).astype(int), colours), points, (values(a["JOINTS_0"]), values(a["WEIGHTS_0"])) if "JOINTS_0" in a else None
    

info, values = read("spielfigur")
skin = info["skins"][0]
binds = values(skin["inverseBindMatrices"]).reshape(-1, 4, 4).transpose(0, 2, 1)
body, torch = list(parts("spielfigur")), list(parts("fackel"))

raw = open(os.path.join(folder, "idle.bin"), "rb").read()
size, at, shift = 0, 0, 0  # a length in pieces of 7 bits, as .NET writes it
while True:
    size |= (raw[at] & 127) << shift
    at, shift = at + 1, shift + 7
    if raw[at - 1] < 128:
        break
names = raw[at:at + size].decode().split(",")
poses = np.frombuffer(raw, "<f4", offset=at + size).reshape(-1, len(names) + 1, 4, 3).transpose(0, 1, 3, 2)  # rows x, y, z; columns the axes and the place
order = [names.index(info["nodes"][j]["name"]) for j in skin["joints"]]


def show(mesh, points):
    mesh.vertices.foreach_set("co", np.stack([points[:, 0], -points[:, 2], points[:, 1]], 1).astype("f4").ravel())
    mesh.update()


floor = bpy.data.meshes.new("floor")
floor.from_pydata([(-2, -2, 0), (2, -2, 0), (2, 2, 0), (-2, 2, 0)], [], [(0, 1, 2, 3)])
scene.collection.objects.link(bpy.data.objects.new("floor", floor))
camera = bpy.data.objects.new("camera", bpy.data.cameras.new("camera"))
camera.location = (0.5, -2.1, 0.72)
camera.rotation_euler = (Vector((0, 0, 0.5)) - camera.location).to_track_quat("-Z", "Y").to_euler()
camera.data.lens = 62
scene.collection.objects.link(camera)
scene.camera = camera
r, shading = scene.render, scene.display.shading
r.engine, r.resolution_x, r.resolution_y = "BLENDER_WORKBENCH", 480, 640
shading.light, shading.color_type, shading.show_shadows, shading.show_cavity = "STUDIO", "VERTEX", True, True
scene.view_settings.view_transform = "Standard"
for n in range(int(first), min(int(last), len(poses)), int(step)):
    bones = np.einsum("bij,bjk->bik", poses[n][order], binds)
    for mesh, points, (joints, weights) in body:
        whole = np.concatenate([points, np.ones((len(points), 1), "f4")], 1)
        show(mesh, sum(weights[:, k:k + 1] * np.einsum("vij,vj->vi", bones[joints[:, k]], whole) for k in range(4)))
    for mesh, points, _ in torch:
        show(mesh, points @ poses[n][-1][:, :3].T + poses[n][-1][:, 3])
    r.filepath = os.path.join(folder, f"{n:05}.png")
    bpy.ops.render.render(write_still=True)
