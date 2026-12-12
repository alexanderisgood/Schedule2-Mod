"""Vance's walk-in storefront, including both sides of the clinic shell.

Blender -Y faces the street. Keep the origin on the floor at the center of
the building so ClinicBuilding's invisible wall colliders align with the mesh.
"""
import math
import os
import sys

import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import MeshBuilder, PALETTE_SWATCHES, reset_scene, save_and_export
from gen_clinic import FRONT, _panel, _print

NAME = "clinic_storefront_shell"


def build_storefront():
    """Enamel shopfront, awnings and service walls. 1,600–2,200 tris."""
    reset_scene()
    bpy.context.preferences.filepaths.save_version = 0
    mesh = MeshBuilder(NAME)
    finish = mesh.mat("S2_StorefrontEnamel")
    glazing = mesh.mat("S2_StorefrontGlazing", roughness=.88)
    plaque = mesh.mat("S2_VanceSignFace", "sign_vance_clinic.png")
    cream, biscuit, teal = "off_white", "heroin_wax", "vinyl_teal"
    brick, ochre, steel = "wood_brown", "heroin_brick", "steel_grey"
    ice, white, dark = "morphine_glass", "pure_white", "hazard_black"

    def box(x, y, z, w, d, h, color, tilt=0, slot=finish):
        return mesh.add_box((x, y, z), (w, d, h), slot, swatch=color, rot_euler=(tilt, 0, 0))

    # The slab, side walls and rear wall meet the colliders in BuildShell.
    box(0, 3, 1.40, 10, .16, 2.80, biscuit)
    box(0, 0, 2.84, 10.12, 6.12, .16, steel)
    box(0, 2.916, .15, 9.89, .042, .128, teal)
    box(0, 3.077, .30, 10.16, .056, .60, brick)
    box(0, 3.084, .62, 10.18, .066, .062, cream)
    box(0, 3.072, 2.871, 10.20, .135, .16, teal)

    def course(side, height, outside):
        """Cross section of a single board on a side or the rear wall."""
        if side == 0:
            return [(-5, 3.067, height), (5, 3.067, height),
                    (5, outside - 2, height), (-5, outside - 2, height)]
        a, b = sorted((side * 5.067, side * outside))
        return [(a, -2.98, height), (b, -2.98, height),
                (b, 3.045, height), (a, 3.045, height)]

    # The exposed lower edge of each clapboard casts a real shadow.
    for side in (-1, 0, 1):
        for row in range(8):
            z = .61 + row * .276
            mesh.add_quad_prism(course(side, z, 5.111), course(side, z + .271, 5.084),
                                finish, biscuit)

    for side in (-1, 1):
        box(side * 5, 0, 1.40, .16, 6.0, 2.80, biscuit)
        box(side * 4.918, 0, .15, .042, 5.88, .128, teal)
        box(side * 5.08, 0, .30, .078, 6.04, .60, brick)
        box(side * 5.088, 0, .62, .088, 6.055, .062, cream)
        box(side * 5.063, 0, 2.872, .125, 6.13, .16, teal)
        box(side * 5.038, 2.999, 1.718, .164, .242, 2.196, cream)
        box(side * 5.058, -2.958, 1.718, .139, .179, 2.196, cream)

        # Fluted corner pilasters on projecting masonry bases.
        x = side * 4.815
        box(x, -2.998, 1.475, .59, .19, 2.95, biscuit)
        box(x, -3.064, 1.49, .395, .112, 2.94, cream)
        for offset in (-.106, 0, .106):
            box(x + offset, -3.125, 1.49, .041, .028, 1.63, biscuit)
        box(x, -3.055, .272, .63, .228, .544, ochre)
        box(x, -3.061, .565, .653, .232, .072, cream)
        box(x, -3.055, 2.537, .623, .209, .356, teal)
        box(x, -3.06, 2.802, .65, .248, .181, cream)

        # Porcelain lower panels, recessed sash and a two-tone transom.
        cx = side * 2.91
        box(cx, -2.998, .38, 3.32, .15, .76, teal)
        for offset in (-1.07, 0, 1.07):
            box(cx + offset, -3.079, .384, .99, .03, .465, biscuit)
            box(cx + offset, -3.1, .384, .911, .024, .39, cream)
        box(cx, -3.01, 2.245, 3.34, .15, .19, biscuit)
        box(cx, -3.005, 1.47, 3.28, .09, 1.38, ice, slot=glazing)
        box(cx, -3.006, 1.984, 3.27, .104, .37, steel, slot=glazing)
        for offset in (-1.62, -.54, .54, 1.62):
            box(cx + offset, -3.024, 1.48, .058, .172, 1.45, teal)
        for height in (.77, 1.80, 2.17):
            box(cx, -3.027, height, 3.31, .178, .056, teal)
        # Etching lines up with the safety stripes on the sliding doors.
        for height, width in ((1.39, .04), (1.311, .018)):
            box(cx, -3.055, height, 3.24, .012, width, cream)
        for offset in (-1.08, 0, 1.08):
            if side == 1 and offset > 0:
                continue  # Window plaque.
            for start, span in ((-.41, .108), (-.233, .038)):
                a = cx + offset + start
                _print(mesh, glazing, white, [(a, -3.053, 1.414), (a + span, -3.053, 1.414),
                                              (a + span + .212, -3.053, 1.776),
                                              (a + .212, -3.053, 1.776)])
        box(cx, -3.079, .755, 3.40, .19, .065, biscuit)
        # Keep jambs forward of the fully opened door handles (Y = -2.9305).
        box(side * 1.23, -3.032, 1.18, .12, .18, 2.36, teal)

        # Folded metal canopies with raised seams and cream rolled hems.
        box(cx, -3.351, 2.176, 3.39, .647, .066, teal, .353)
        for offset in (-1.66, -.55, .55, 1.66):
            box(cx + offset, -3.363, 2.209, .044, .649, .03, cream, .353)
        box(cx, -3.656, 2.018, 3.406, .054, .135, teal)
        box(cx, -3.665, 1.967, 3.421, .061, .042, cream)
        for offset in (-1.64, 1.64):
            # Solid triangular returns support the canopy at both ends.
            x = cx + offset
            corners = [(x - .024, -3.65), (x + .024, -3.65),
                       (x + .024, -3.05), (x - .024, -3.05)]
            mesh.add_quad_prism([(u, v, 2.018) for u, v in corners],
                                [(u, v, 2.064 + .367 * (v + 3.65)) for u, v in corners],
                                finish, teal)

    # Shallow lintel closes the gap between the fascia and the moving door rail.
    box(0, -3.011, 2.26, 2.38, .17, .186, teal)
    box(0, -3.086, 2.247, 2.34, .064, .08, cream)
    box(0, -3.12, 2.249, .206, .072, .063, dark)

    # Framed name board and stepped crown. Enamel crosses echo the window logo.
    box(0, -3.012, 2.625, 9.42, .193, .59, cream)
    box(0, -3.105, 2.628, 9.25, .049, .512, teal)
    box(0, -3.08, 2.937, 10.24, .18, .087, biscuit)
    box(0, -3.07, 3.012, 10.27, .21, .076, cream)
    _panel(mesh, (0, -3.125, 2.679), (5.94, .878, .102), .14, finish, cream, FRONT)
    _panel(mesh, (0, -3.173, 2.679), (5.806, .756, .066), .111, finish, teal, FRONT)
    for side in (-1, 1):
        x = side * 3.794
        _panel(mesh, (x, -3.149, 2.625), (.54, .54, .079), .089, finish, cream, FRONT)
        box(x, -3.20, 2.625, .136, .054, .408, "medical_red")
        box(x, -3.202, 2.625, .408, .055, .136, "medical_red")
        for offset in (-.519, .519):
            for height in (2.574, 2.676):
                _print(mesh, finish, cream, [(x + offset + u, -3.132, height + v)
                                              for u, v in ((-.206, -.02), (.206, -.02),
                                                           (.206, .02), (-.206, .02))])

    box(3.99, -3.076, 1.457, .604, .063, .604, teal)
    mesh.add_box((3.99, -3.112, 1.457), (.56, .017, .56), plaque,
                 swatch=cream, front_face_uv_rect=(0, 0, 1, 1))

    # Service side with louvred vent and two clamped rear downpipes.
    box(5.123, 1.77, 1.65, .069, .862, .522, steel)
    box(5.157, 1.77, 1.65, .023, .764, .424, dark)
    for i in range(5):
        box(5.17, 1.77, 1.50 + i * .078, .061, .75, .046, steel)
    for x in (-4.679, 4.679):
        mesh.add_prism((x, 3.146, 1.465), .055, .055, 2.786, 6, finish, steel)
        for z in (.78, 2.46):
            box(x, 3.139, z, .137, .149, .056, teal)
        box(x, 3.15, 2.795, .203, .194, .138, teal)

    shell = mesh.finalize(center_xy=False, ground_z=False)
    # Cut letters remain legible at street distance without sampling a small decal.
    font = bpy.data.curves.new("Cut enamel letters", "FONT")
    font.body = "VANCE  PAIN  CLINIC"
    font.align_x = "CENTER"
    font.align_y = "CENTER"
    font.space_character = 1.115
    font.offset = .017
    font.resolution_u = 3
    obj = bpy.data.objects.new("Fascia lettering", font)
    bpy.context.scene.collection.objects.link(obj)
    obj.location = (0, -3.215, 2.679)
    obj.rotation_euler.x = math.pi / 2
    bpy.context.view_layer.update()
    obj.scale = (5.23 / obj.dimensions.x, .57, 1)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.convert(target="MESH")
    for polygon in obj.data.polygons:
        polygon.use_smooth = False
    obj.data.materials.append(shell.data.materials[finish])
    uv = obj.data.uv_layers.active or obj.data.uv_layers.new()
    uv.name = shell.data.uv_layers.active.name
    u, v = PALETTE_SWATCHES[cream]
    for loop in obj.data.loops:
        point = obj.data.vertices[loop.vertex_index].co
        uv.data[loop.index].uv = (u + point.x * .012, v + point.y * .12)
    shell.select_set(True)
    bpy.context.view_layer.objects.active = shell
    bpy.ops.object.join()
    for image in bpy.data.images:
        if image.source == "FILE":
            image.pack()
    return save_and_export(shell, NAME)


if __name__ == "__main__":
    print(build_storefront())
