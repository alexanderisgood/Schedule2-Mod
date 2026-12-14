"""Build the unpressed 2C-B pouch and its inventory render from one mesh.

blender -b --factory-startup -t 2 --python-exit-code 1 -P assets/blender/scripts/gen_2cb_mix.py
"""
from pathlib import Path
import struct

import bpy
from mathutils import Vector

OUT = Path(__file__).resolve().parents[3] / "src/Schedule2/Resources/Lab"
NAME = "two_cb_mix"
INKS = ("182039", "303a58", "505c7a", "a0b2bf", "e8efef", "00b5be",
        "64eee0", "ffeecd", "ff629d", "ea397c", "ff93af", "ffbdca",
        "a93f72", "752c62", "fff8ef", "576786")
points, faces = [], []


def panel(color, *verts):
    start = len(points)
    points.extend(verts)
    for i in range(1, len(verts) - 1):
        faces.append(((start, start+i, start+i+1), color))


def strip(x0, x1, y, z0, z1, color):
    panel(color, (x0, y, z0), (x1, y, z0), (x1, y, z1), (x0, y, z1))


# Offset seams and a folded base give the foil a wide, filled silhouette.
levels = [(0, 39, 5), (4, 42, 9), (13, 44, 15), (54, 43, 15),
          (84, 42, 11), (93, 43, 3), (97, 44, 4), (100, 44, 2), (108, 43, 2)]
rings = []
for z, w, depth in levels:
    rings.append([(x, y, z) for x, y in ((-w+7, -depth), (w-7, -depth),
                  (w, -1), (w, 1), (w-7, depth), (-w+7, depth), (-w, 1), (-w, -1))])
for i, (a, b) in enumerate(zip(rings, rings[1:])):
    for j in range(8):
        c = (0, 5, 1, 0, 2, 6, 0, 5)[i] if j in (0, 4) else (2, 3, 4, 3, 2, 4, 3, 2)[i]
        if j == 4 and i in (2, 3):
            c = 9 if i == 2 else 1
        k = (j+1) % 8
        panel(c, a[j], a[k], b[k], b[j])
for ring, color in ((rings[0][::-1], 0), (rings[-1], 6)):
    for i in range(8):
        panel(color, (0, 0, ring[0][2]), ring[i], ring[(i+1) % 8])
for x in range(-34, 35, 5):
    strip(x, x+1.8, -2.3, 102, 107, 6)
strip(-35, 35, -15.2, 13, 54, 0)
strip(-33, 33, -15.4, 15, 52, 15)

# The dark window shows a sloped mound with hard candy-pink facets.
low = [(-33, 15), (-16, 15), (1, 15), (19, 15), (33, 15)]
mid = [(-33, 27), (-17, 33), (4, 24), (20, 32), (33, 27)]
high = [(-33, 34), (-13, 45), (0, 42), (21, 36), (33, 35)]
for row, (bottom, top) in enumerate(((low, mid), (mid, high))):
    colors = ((12, 9, 9, 8, 9, 8, 12, 9), (8, 10, 10, 11, 8, 10, 10, 8))[row]
    for i in range(4):
        a, b, c, d = [(x, -15.6, z) for x, z in (bottom[i], bottom[i+1], top[i+1], top[i])]
        panel(colors[2*i], a, b, c)
        panel(colors[2*i+1], a, c, d)
for x, z, s in ((-23, 26, 1.8), (-10, 38, 2), (11, 32, 1.5), (22, 22, 1.4),
                (-17, 49, 1), (16, 43, 1.5), (25, 39, 1), (3, 19, 1)):
    panel(11 if z > 40 else 7, (x-s, -16, z), (x, -16, z-s), (x+s, -16, z), (x, -16, z+s))
panel(4, (-31, -16.2, 42), (-29, -16.2, 42), (-25, -16.2, 50), (-28, -16.2, 50))
strip(-34, 34, -15.3, 54, 56, 6)

# A slanted block wordmark follows the incline of the top half of the foil.
glyphs = ["1111/0001/1111/1000/1111", "1111/1000/1000/1000/1111",
          "000/000/111/000/000", "1110/1001/1110/1001/1110"]
left = -32
for glyph in glyphs:
    for r, line in enumerate(glyph.split("/")):
        for i, cell in enumerate(line):
            if cell == "1":
                x, z = left + i * 3.5, 60 + (4-r) * 4.15
                def pt(dx, dz):
                    return (x + dx + (z+dz-60) * .12, -15.6 + (z+dz-54) * 4/30, z + dz)
                panel(14, pt(0, 0), pt(3.5, 0), pt(3.5, 4.15), pt(0, 4.15))
    left += len(line) * 3.5 + 3.4

OUT.mkdir(parents=True, exist_ok=True)
with (OUT / (NAME + ".s2m")).open("wb") as out:
    out.write(struct.pack("<4sHHB", b"S2M1", len(points), len(faces), len(INKS)))
    for ink in INKS:
        out.write(bytes.fromhex(ink))
    for x, y, z in points:
        out.write(struct.pack("<fff", x*.001, z*.001, y*.001))
    for (a, b, c), tint in faces:
        out.write(struct.pack("<HHHB", a, c, b, tint))

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
mesh = bpy.data.meshes.new(NAME)
mesh.from_pydata([Vector(v)*.01 for v in points], [], [f for f, _ in faces])
obj = bpy.data.objects.new(NAME, mesh)
scene.collection.objects.link(obj)
for color in INKS:
    material = bpy.data.materials.new(color)
    if not material.node_tree:
        material.use_nodes = True
    shader = material.node_tree.nodes.get("Principled BSDF")
    rgb = [((v/255 + .055) / 1.055)**2.4 for v in bytes.fromhex(color)]
    shader.inputs["Base Color"].default_value = (*rgb, 1)
    shader.inputs["Roughness"].default_value = .52
    mesh.materials.append(material)
for face, (_, index) in zip(mesh.polygons, faces):
    face.material_index = index
    assert face.area > 0
scene.render.engine = "CYCLES"
scene.cycles.device = "CPU"
scene.cycles.samples = 24
scene.cycles.max_bounces = 2
scene.cycles.use_denoising = False
scene.render.resolution_x = scene.render.resolution_y = 256
scene.render.resolution_percentage = 100
scene.render.film_transparent = True
scene.render.image_settings.file_format = "PNG"
scene.render.image_settings.color_mode = "RGBA"
scene.render.use_stamp = False
scene.view_settings.view_transform = "Standard"
scene.world = bpy.data.worlds.new("Sky")
scene.world.color = (.26, .3, .36)
center = Vector((0, 0, .54))
for xyz, power in (((-2, -3, 3.3), 195), ((2, -2, 1), 48), ((1, 1, 3), 95)):
    bpy.ops.object.light_add(type="AREA", location=xyz)
    lamp = bpy.context.object
    lamp.rotation_euler = (center-lamp.location).to_track_quat("-Z", "Y").to_euler()
    lamp.data.energy, lamp.data.size = power, 2.1
bpy.ops.object.camera_add(location=(1.55, -4.6, 1.74))
cam = scene.camera = bpy.context.object
cam.data.type = "ORTHO"
cam.rotation_euler = (center-cam.location).to_track_quat("-Z", "Y").to_euler()
cam.data.ortho_scale = 1.23
scene.render.filepath = str(OUT / (NAME + ".png"))
bpy.ops.render.render(write_still=True)
