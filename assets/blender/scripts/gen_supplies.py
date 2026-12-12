"""Folded seed packets, the matte jar and shared inventory icon staging."""

import sys
from math import radians
from pathlib import Path

import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))

from common import MeshBuilder, TEXTURES_DIR, reset_scene, save_and_export


def save_supply(mesh, name, camera_position, focus=(0, 0, .08), framing=.205):
    # Keep the export free of the inventory camera and lights.
    bpy.context.preferences.filepaths.save_version = 0
    result = save_and_export(mesh.finalize(), name)
    scene = bpy.context.scene
    target = Vector(focus)
    bpy.ops.object.camera_add(location=camera_position)
    camera = bpy.context.object
    camera.rotation_euler = (target - camera.location).to_track_quat('-Z', 'Y').to_euler()
    camera.data.type = 'ORTHO'
    camera.data.ortho_scale = framing
    scene.camera = camera

    scale = framing / .205
    # Leave headroom on the white labels and add a little fill on the right.
    for position, energy in [((-.27, -.35, .43), 4), ((.26, .05, .28), 1.8),
                             ((.2, -.36, .15), .9)]:
        position = target + (Vector(position) - Vector((0, 0, .08))) * scale
        bpy.ops.object.light_add(type='AREA', location=position)
        lamp = bpy.context.object
        lamp.rotation_euler = (target - lamp.location).to_track_quat('-Z', 'Y').to_euler()
        lamp.data.energy = energy * scale * scale
        lamp.data.shape = 'DISK'
        lamp.data.size = .38 * scale

    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    scene.view_settings.view_transform = 'Standard'
    scene.view_settings.exposure = -.45
    scene.render.film_transparent = True
    scene.render.resolution_x = scene.render.resolution_y = 192
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGBA'
    scene.render.filepath = str(Path(TEXTURES_DIR) / f'icon_{name}.png')
    bpy.ops.render.render(write_still=True)
    return result


def add_packet(mesh, stock, label, profile, swatch, bands, crease):
    """Form a sealed packet from (height, half-width, half-depth) cross sections.

    The narrow sides pinch together. The print follows the bow between the
    bottom and top seals so it can't separate from the packet at grazing angles.
    """
    rings = []
    for z, width, depth in profile:
        flat = width - crease
        outline = [(-width, 0), (-flat, -depth), (flat, -depth),
                   (width, 0), (flat, depth), (-flat, depth)]
        rings.append([mesh.bm.verts.new((x, y, z)) for x, y in outline])

    z0, z1 = profile[1][0], profile[-2][0]
    for i, (lower, upper) in enumerate(zip(rings, rings[1:])):
        for side in range(6):
            nxt = (side + 1) % 6
            face = mesh.bm.faces.new((lower[side], lower[nxt], upper[nxt], upper[side]))
            if side == 1 and 0 < i < len(rings) - 2:
                face.material_index = label
                for loop in face.loops:
                    x, _, z = loop.vert.co
                    loop[mesh.uv_layer].uv = (float(x > 0), (z - z0) / (z1 - z0))
            else:
                mesh._apply_uv_and_mat([face], stock, swatch=bands.get(i, swatch))
    caps = [mesh.bm.faces.new(list(reversed(rings[0]))), mesh.bm.faces.new(rings[-1])]
    mesh._apply_uv_and_mat(caps, stock, swatch=swatch)


def build_seed_packet(name):
    reset_scene()
    mesh = MeshBuilder(name)
    paper = mesh.mat("SeedPacketPaper")
    label = mesh.mat(f"label_{name}", f"label_{name}.png")
    stripe = {"poppy_seed": "medical_red", "poppy_earlybird_seed": "brass_gold",
              "poppy_longbloom_seed": "codeine_purple"}[name]
    profile = [(0, .053, .0018), (.006, .058, .003), (.056, .058, .011),
               (.142, .058, .003), (.152, .050, .0018)]
    add_packet(mesh, paper, label, profile, "heroin_wax", {0: stripe, 3: "heroin_tape"}, .005)
    # A folded return with an overhanging lip on the back.
    mesh.add_box((0, .0037, .140), (.097, .0028, .023), paper, swatch=stripe,
                 rot_euler=(radians(8), 0, 0))
    return save_supply(mesh, name, (.15, -.50, .19), focus=(0, 0, .076), framing=.175)


def build_cut_jar():
    name = "pharmaceutical_cut"
    reset_scene()
    mesh = MeshBuilder(name)
    body = mesh.mat("PharmaCutJar")
    cap = mesh.mat("PharmaCutLid")
    label = mesh.mat(f"label_{name}", f"label_{name}.png")
    barrel = mesh.add_lathe_rings([(0, .052), (.007, .060), (.017, .058), (.099, .058),
                                   (.108, .060), (.127, .043)], 12, body, swatch="off_white")
    # Print directly on the four front facets of the straight barrel.
    mesh.label_band(barrel[24:36], label, 4)

    lid = mesh.add_lathe_rings([(.123, .046), (.130, .047), (.133, .054),
                                (.152, .054), (.157, .048)], 12, cap, swatch="vinyl_teal")
    mesh._apply_uv_and_mat(lid[:12], cap, swatch="hazard_black")
    mesh._apply_uv_and_mat([lid[-1]], cap, swatch="off_white")
    return save_supply(mesh, name, (.075, -.50, .23), framing=.19)


SUPPLY_BUILDERS = [
    ("poppy_seed", lambda: build_seed_packet("poppy_seed")),
    ("poppy_earlybird_seed", lambda: build_seed_packet("poppy_earlybird_seed")),
    ("poppy_longbloom_seed", lambda: build_seed_packet("poppy_longbloom_seed")),
    ("pharmaceutical_cut", build_cut_jar),
]

if __name__ == "__main__":
    for name, build in SUPPLY_BUILDERS:
        _, _, triangles, dimensions = build()
        print(f"{name}: {triangles} triangles, {dimensions}")
