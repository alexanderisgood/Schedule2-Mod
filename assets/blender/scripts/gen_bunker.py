"""Generate the service lift entrance and the bunker below it. Blender Z is height."""

from math import atan2, hypot, pi
from pathlib import Path
import sys

import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))

from common import MeshBuilder, reset_scene, save_and_export


RISE = 4.10
HALF_WIDTH = 13.0
HALF_LENGTH = 11.5
# BundleLoader lights just this palette cell on the Bunker fixtures material.
DIFFUSER = "morphine_glass"
# The two flight centres also locate the runtime signs and stair lights.
STAIR_CENTRE = 2.625
INNER_GUARD = 1.25
OUTER_GUARD = 2 * STAIR_CENTRE - INNER_GUARD
FLIGHT_RAIL = 1.21
STAIR_OPENING = (2.64, 8.72)
STAIR_STEPS = 24
B1_LOBBY_EDGE = .10
UPPER_ROOM_WALL = 5.95
DOOR_HALF = 1.25
FRONT_DOORS = (-6.21,)
SHAFT_Y = -9.60
FLOOR_FINISHES = ("utility_floor", "lab_floor", "receiving_floor")
LEVEL_COLOURS = ("medical_red", "brass_gold", "vinyl_teal")


def begin(name):
    reset_scene()
    bpy.context.preferences.filepaths.save_version = 0
    mesh = MeshBuilder(name)
    mesh.mat("Bunker fixtures")
    tiled_material(mesh, "label_bunker_concrete")
    return mesh


def tiled_material(mesh, name):
    index = mesh.mat(name, name + ".png")
    for node in mesh.materials[index].node_tree.nodes:
        if node.type == "TEX_IMAGE":
            node.extension = "REPEAT"
    return index


def box(mesh, x, y, z, width, depth, height, colour):
    return mesh.add_box((x, y, z), (width, depth, height), 0, swatch=colour)


def paint(mesh, center, across, up, colour):
    """One flush quad for paint and stamped slots. Across cross up faces the viewer."""
    center, half_u, half_v = Vector(center), Vector(across) / 2, Vector(up) / 2
    corners = (center - half_u - half_v, center + half_u - half_v,
               center + half_u + half_v, center - half_u + half_v)
    face = mesh.bm.faces.new([mesh.bm.verts.new(point) for point in corners])
    mesh._apply_uv_and_mat([face], 0, swatch=colour)


def concrete(mesh, x, y, z, width, depth, height):
    return concrete_uv(mesh, mesh.add_box((x, y, z), (width, depth, height), 1))


def concrete_uv(mesh, faces):
    for face in faces:
        face.normal_update()
        dominant = max(range(3), key=lambda axis: abs(face.normal[axis]))
        u, v = [axis for axis in range(3) if axis != dominant]
        for loop in face.loops:
            position = loop.vert.co
            loop[mesh.uv_layer].uv = (position[u] / 2.5, position[v] / 2.5)
    return faces


def plate(mesh, label, x, y, z, width, height):
    name = "label_bunker_" + label
    mat = mesh.mat(name, name + ".png")
    box(mesh, x, y + .03, z, width + .08, .07, height + .08, "hazard_black")
    mesh.add_box((x, y, z), (width, .022, height), mat, swatch="steel_grey",
                 front_face_uv_rect=(0, 0, 1, 1))


def slab(mesh, x0, x1, y0, y1, top, depth=.24, finish=None):
    faces = concrete(mesh, (x0 + x1) / 2, (y0 + y1) / 2, top - depth / 2, x1 - x0, y1 - y0, depth)
    if finish is not None:
        face = max(faces, key=lambda f: f.normal.z)
        name = "label_bunker_" + finish
        face.material_index = tiled_material(mesh, name)
        for loop in face.loops:
            x, y, _ = loop.vert.co
            loop[mesh.uv_layer].uv = (x / 4.0, y / 4.0)


def floors(mesh, level):
    z = level * RISE
    finish = FLOOR_FINISHES[level]
    if level == 0:
        slab(mesh, -HALF_WIDTH, HALF_WIDTH, -HALF_LENGTH, HALF_LENGTH, z, finish=finish)
        return
    # The two runs alternate sides. Leave the centre landing and both wings continuous.
    inner, outer = INNER_GUARD + .027, OUTER_GUARD - .027
    x0, x1 = (inner, outer) if level == 1 else (-outer, -inner)
    slab(mesh, -HALF_WIDTH, x0, -HALF_LENGTH, HALF_LENGTH, z, finish=finish)
    slab(mesh, x1, HALF_WIDTH, -HALF_LENGTH, HALF_LENGTH, z, finish=finish)
    slab(mesh, x0, x1, -HALF_LENGTH, STAIR_OPENING[0], z, finish=finish)
    slab(mesh, x0, x1, STAIR_OPENING[1], HALF_LENGTH, z, finish=finish)


def stairwell_trim(mesh, level):
    z = level * RISE
    side = 1 if level == 1 else -1
    lower, upper = STAIR_OPENING
    blocked, head = (lower, upper) if level == 1 else (upper, lower)
    for x, stair_x in ((INNER_GUARD, STAIR_CENTRE - FLIGHT_RAIL),
                       (OUTER_GUARD, STAIR_CENTRE + FLIGHT_RAIL)):
        rail(mesh, side * x, lower, z, upper, z)
        box(mesh, side * x, (lower + upper) / 2, z + .05, .094, upper - lower, .10, "steel_grey")
        # Short returns connect the handrail on the flight to the guard at the landing.
        box(mesh, side * (x + stair_x) / 2, head, z + .98, abs(x - stair_x), .072, .071, "fent_yellow")
    for height, colour in ((.45, "steel_grey"), (.98, "fent_yellow")):
        box(mesh, side * STAIR_CENTRE, blocked, z + height, OUTER_GUARD - INNER_GUARD, .075, .065, colour)
    box(mesh, side * STAIR_CENTRE, blocked, z + .49, .083, .085, .98, "steel_grey")
    if level == 2:
        # The text and plate are attached in BunkerSigns.BuildRooms at y=1.95, z=2.75.
        ceiling = RISE - .24
        for x in (-3.06, -2.19):
            box(mesh, x, 1.96, z + (2.96 + ceiling) / 2, .055, .055, ceiling - 2.96, "steel_grey")
            box(mesh, x, 1.96, z + ceiling - .022, .16, .13, .05, "steel_grey")


def front_partition_end(level):
    # B3 needs a full-width landing at the foot of the stairs, just like the B1 lobby.
    return 2.70 if level == 1 else B1_LOBBY_EDGE


def rear_doors(level):
    # Keep the existing room entrances. On B1 and B2 a second opening off
    # the landing lets wide NPCs avoid the narrow aisle beside the rails.
    return (6.66, 9.45) if level else (6.66,)


def wall_sections(y0, y1, doors, trim=0):
    for y in doors:
        yield y0, y - DOOR_HALF - trim
        y0 = y + DOOR_HALF + trim
    yield y0, y1


def side_partition(mesh, x, y0, y1, z, doors, colour):
    for lower, upper in wall_sections(y0, y1, doors):
        concrete(mesh, x, (lower + upper) / 2, z + 1.925, .19, upper - lower, 3.85)
    for y in doors:
        concrete(mesh, x, y, z + 3.15, .19, 2 * DOOR_HALF, 1.4)
        for jamb in (y - DOOR_HALF + .01, y + DOOR_HALF - .01):
            # The shoe covers the bottom of the upright and the lintel closes
            # its top. Leave out the buried caps and the underside of the shoe.
            upright = box(mesh, x, jamb, z + 1.34, .31, .13, 2.08, colour)
            shoe = box(mesh, x, jamb, z + .15, .326, .145, .30, "steel_grey")
            for face in upright:
                if abs(face.normal.z) > .99:
                    mesh.bm.faces.remove(face)
            for face in shoe:
                if face.normal.z < -.99:
                    mesh.bm.faces.remove(face)
        box(mesh, x, y, z + 2.44, .31, 2 * DOOR_HALF + .12, .12, colour)


def rail(mesh, x, bottom_y, bottom_z, top_y, top_z):
    dy, dz = top_y - bottom_y, top_z - bottom_z
    for height, colour in ((.45, "steel_grey"), (.98, "fent_yellow")):
        mesh.add_box((x, bottom_y + dy / 2, bottom_z + dz / 2 + height),
                     (.072, hypot(dy, dz), .071), 0, swatch=colour, rot_euler=(atan2(dz, dy), 0, 0))
    # Centre intermediate posts on treads. Put the end posts on the landings.
    for post in range(5):
        t = post / 4
        foot = bottom_z + t * dz
        if dz and 0 < post < 4:
            t += .5 / STAIR_STEPS
            foot += dz / STAIR_STEPS
        height = bottom_z + t * dz + .98 - foot
        box(mesh, x, bottom_y + t * dy, foot + height / 2, .083, .085, height, "steel_grey")


def stairs(mesh, level, x, downhill):
    z = level * RISE
    y0, y1 = reversed(STAIR_OPENING) if downhill else STAIR_OPENING
    count = STAIR_STEPS
    run = (y1 - y0) / count
    rise = RISE / count

    # One continuous, closed flight with a pitched underside. The painted nosing is
    # part of each tread, leaving the collision surface at the exact walking height.
    def edge(y, height):
        return [mesh.bm.verts.new((x + side * (FLIGHT_RAIL + .02), y, height)) for side in (-1, 1)]

    def strip(start, end, colour):
        face = mesh.bm.faces.new((start[0], start[1], end[1], end[0]))
        mesh._apply_uv_and_mat([face], 0, swatch=colour)

    base = edge(y0, z - .20)
    tread = edge(y0, z)
    strip(base, tread, "steel_grey")
    for i in range(count):
        y = y0 + i * run
        top = z + (i + 1) * rise
        lip = edge(y, top - .025)
        nose = edge(y, top)
        stripe = edge(y + (.035 if run > 0 else -.035), top)
        next_tread = edge(y + run, top)
        next_base = edge(y + run, top - .20)
        strip(tread, lip, "hazard_black")
        strip(lip, nose, "fent_yellow")
        strip(nose, stripe, "fent_yellow")
        strip(stripe, next_tread, "steel_grey")
        strip(next_base, base, "steel_grey")
        for side in (0, 1):
            wall = mesh.bm.faces.new([pair[side] for pair in
                                      (base, tread, lip, nose, stripe, next_tread, next_base)])
            mesh._apply_uv_and_mat([wall], 0, swatch="steel_grey")
        base, tread = next_base, next_tread
    strip(tread, base, "steel_grey")
    for side in (-1, 1):
        rail(mesh, x + side * FLIGHT_RAIL, y0, z, y1, z + RISE)
        # Tuck steel stringers inside the edges of the opening.
        sx = x + side * (FLIGHT_RAIL + .072)
        edge_points = [(sx - .06, y0, z), (sx + .06, y0, z),
                       (sx + .06, y1, z + RISE), (sx - .06, y1, z + RISE)]
        mesh.add_quad_prism([(px, py, pz - .21) for px, py, pz in edge_points],
                            edge_points, 0, swatch="hazard_black")


def vent_bank(mesh, x, y, z):
    box(mesh, x, y, z + .10, 2.47, .52, .20, "hazard_black")
    box(mesh, x, y, z + 1.42, 2.60, .55, 2.50, "vinyl_teal")
    box(mesh, x, y, z + 3.25, 1.32, .49, 1.22, "steel_grey")
    for height in (2.73, 3.38, 3.78):
        box(mesh, x, y, z + height, 1.42, .55, .093, "hazard_black")
    for local_x in (-.62, .62):
        box(mesh, x + local_x, y - .283, z + 1.50, 1.05, .023, 1.78, "hazard_black")
        for row in range(8):
            mesh.add_box((x + local_x, y - .312, z + .766 + row * .208),
                         (.96, .083, .107), 0, swatch="steel_grey", rot_euler=(-.42, 0, 0))
    box(mesh, x, y - .29, z + 2.53, .40, .036, .065, "fent_yellow")
    box(mesh, x, y - .29, z + .39, 2.34, .048, .19, "steel_grey")
    for offset in (-.91, -.70):
        box(mesh, x + offset, y - .332, z + .39, .12, .05, .10, "medical_red")


def service_pipes(mesh):
    # B3 maintenance, tight against the back wall and well behind the last furniture row.
    for x, colour in ((8.11, "steel_grey"), (9.36, "medical_red"), (10.61, "steel_grey")):
        mesh.add_prism((x, 11.03, 1.93), .191, .191, 3.86, 8, 0, swatch=colour)
        for height in (.31, 2.11, 3.61):
            box(mesh, x, 11.07, height, .47, .61, .14, "hazard_black")
        box(mesh, x, 10.92, 1.33, .42, .49, .49, "brass_gold")
        mesh.add_prism((x, 10.62, 1.33), .14, .14, .15, 8, 0,
                       swatch="hazard_black", rot_euler=(pi / 2, 0, 0))
        mesh.add_box((x, 10.54, 1.33), (.61, .12, .14), 0, swatch="medical_red",
                     rot_euler=(0, pi / 2 if colour == "medical_red" else 0, 0))


def build_interior():
    name = "bunker_interior"
    mesh = begin(name)
    for level, colour in enumerate(LEVEL_COLOURS):
        z = level * RISE
        floors(mesh, level)
        for side in (-1, 1):
            concrete(mesh, side * HALF_WIDTH, 0, z + 1.94, .28, 2 * HALF_LENGTH + .26, 3.88)
            concrete(mesh, 0, side * HALF_LENGTH, z + 1.94, 26.0, .28, 3.88)
            paint(mesh, (side * (HALF_WIDTH - .15), 0, z + 1.012),
                  (0, -side * (2 * HALF_LENGTH - .14), 0), (0, 0, .17), colour)
            partition_end = front_partition_end(level)
            side_partition(mesh, side * 2.1, -HALF_LENGTH, partition_end, z, FRONT_DOORS, colour)
            side_partition(mesh, side * UPPER_ROOM_WALL, 2.70, HALF_LENGTH, z, rear_doors(level), colour)
            concrete(mesh, side * (HALF_WIDTH + UPPER_ROOM_WALL) / 2, 2.70, z + 1.94,
                     HALF_WIDTH - UPPER_ROOM_WALL, .22, 3.88)
            # Line the perimeter beneath the colour band. The rear wall stays one
            # unbroken 26 m mesh box for BunkerWorld.OpenGarageDoorway to identify.
            lining = ("steel_grey", "off_white", "vinyl_teal")[level]
            box(mesh, side * 12.845, 0, z + .46, .042, 22.74, .92, lining)
            for y in (-11.345, 11.345):
                box(mesh, side * 9.45, y, z + .54, 6.84, .045, 1.08, lining)
            box(mesh, side * 9.45, 2.576, z + .54, 6.84, .046, 1.08, lining)
            # Colour returns and a steel rib frame each landing without crossing the stairs.
            box(mesh, side * 5.11, 11.29, z + 1.93, .38, .18, 3.86, "steel_grey")
            box(mesh, side * 3.71, 11.318, z + 1.18, 4.04, .10, .12, colour)
            box(mesh, side * 2.10, partition_end - .065, z + 1.926, .254, .146, 3.852, "steel_grey")
            box(mesh, side * UPPER_ROOM_WALL, 2.735, z + 1.926, .247, .20, 3.852, "steel_grey")
        if level > 0:
            stairwell_trim(mesh, level)
    vent_bank(mesh, -10.77, 10.42, 0)
    vent_bank(mesh, -7.70, 10.42, 0)
    service_pipes(mesh)
    stairs(mesh, 0, STAIR_CENTRE, False)
    stairs(mesh, 1, -STAIR_CENTRE, True)
    for x0, x1 in ((-HALF_WIDTH, -1.53), (1.53, HALF_WIDTH)):
        slab(mesh, x0, x1, -HALF_LENGTH, HALF_LENGTH, RISE * 3)
    slab(mesh, -1.53, 1.53, -HALF_LENGTH, SHAFT_Y - 1.53, RISE * 3)
    slab(mesh, -1.53, 1.53, SHAFT_Y + 1.53, HALF_LENGTH, RISE * 3)
    return save_and_export(mesh.finalize(), name)


def corridor(mesh, level, colour):
    z = level * RISE
    for side in (-1, 1):
        # Keep the trim below or behind the dynamic 1.9 m room signs.
        partition_end = front_partition_end(level) - .13
        for wall, ranges in ((1.985, wall_sections(-11.34, partition_end, FRONT_DOORS, .064)),
                             (UPPER_ROOM_WALL - .115, wall_sections(2.83, 11.34, rear_doors(level), .064))):
            for start, end in ranges:
                box(mesh, side * wall, (start + end) / 2, z + .15, .041, end - start, .30, "steel_grey")
                box(mesh, side * wall, (start + end) / 2, z + 1.18, .042, end - start, .12, colour)
        # Run the trunking all the way to the back wall. B1 ends at the shaft wall.
        start = -7.82 if level == 2 else -11.36
        conduit = ("medical_red", "off_white", "steel_grey")[level]
        box(mesh, side * .60, (11.36 + start) / 2, z + 3.70, .21, 11.36 - start, .135, conduit)
        for y in (-7.5, -3.6, .33, 4.38, 8.62):
            box(mesh, side * .60, y, z + 3.74, .27, .12, .245, "hazard_black")
        # Break the lane at the two doors and return both lines across their thresholds.
        for y0, y1 in wall_sections(-7.80, 10.66, FRONT_DOORS):
            paint(mesh, (side * .69, (y0 + y1) / 2, z + .004), (.078, 0, 0), (0, y1 - y0, 0), colour)
        for y in (FRONT_DOORS[0] - DOOR_HALF + .04, FRONT_DOORS[0] + DOOR_HALF - .04):
            paint(mesh, (side * 1.36, y, z + .004), (1.34, 0, 0), (0, .08, 0), colour)
        edge = OUTER_GUARD + .18
        stop = UPPER_ROOM_WALL - .02
        for door in rear_doors(level):
            for y in (door - DOOR_HALF + .06, door + DOOR_HALF - .06):
                paint(mesh, (side * (stop + edge) / 2, y, z + .004), (stop - edge, 0, 0), (0, .08, 0), colour)
    if level > 0:
        direction = 1 if level == 1 else -1
        x = direction * STAIR_CENTRE
        y = (STAIR_OPENING[1] if level == 1 else STAIR_OPENING[0]) + direction * .21
        paint(mesh, (x, y, z + .004), (2 * FLIGHT_RAIL, 0, 0), (0, .18, 0), "hazard_black")
        for i in range(-4, 5):
            paint(mesh, (x + i * .27, y, z + .006), (.133, 0, 0), (.135, .18, 0), "fent_yellow")


def lighting_and_vents(mesh, level, colour):
    # Each case bolts to the underside of the slab, directly above its BunkerWorld light.
    z = level * RISE
    for side in (-1, 1):
        for y in (-7.1, 6.9):
            box(mesh, side * 12.74, y, z + 2.14, .246, 1.56, .88, "steel_grey")
            for row in range(4):
                paint(mesh, (side * 12.614, y, z + 1.91 + .154 * row),
                      (0, -side * 1.26, 0), (0, 0, .087), "hazard_black")
            paint(mesh, (side * 12.614, y, z + 2.49), (0, -side * 1.25, 0), (0, 0, .07), colour)
        for y in (-4.1, 7.35):
            box(mesh, side * 8.38, y, z + 3.775, 2.20, .43, .18, "hazard_black")
            box(mesh, side * 8.38, y, z + 3.66, 1.94, .31, .061, DIFFUSER)
            paint(mesh, (side * 8.38, y, z + 3.626), (1.94, 0, 0), (0, -.047, 0), "steel_grey")
    for y in (-7.45, -3.65, .35, 4.40, 8.63):
        # The lift shaft starts immediately behind B1's first ceiling light.
        length = .65 if y == -7.45 and level == 2 else 1.66
        box(mesh, 0, y, z + 3.79, .46, length, .15, "steel_grey")
        box(mesh, 0, y, z + 3.69, .32, length - .20, .064, DIFFUSER)
    if level > 0:
        x = STAIR_CENTRE if level == 1 else -STAIR_CENTRE
        box(mesh, x, 6.05, z + 3.77, 1.82, .42, .19, "hazard_black")
        box(mesh, x, 6.05, z + 3.65, 1.51, .32, .08, DIFFUSER)


def dispatch(mesh):
    z = 2 * RISE
    # The writable dispatch board is centred at (-8.85, 2.53, z + 1.93).
    box(mesh, -8.85, 2.406, z + 1.13, 2.77, .386, .082, "wood_brown")
    for x in (-10.02, -7.68):
        box(mesh, x, 2.465, z + .96, .091, .25, .31, "steel_grey")
    for i, colour in enumerate(("brass_gold", "off_white", "medical_red", "vinyl_teal")):
        x = -9.95 + .142 * i
        box(mesh, x, 2.398, z + 1.356, .125, .27, .37, colour)
        paint(mesh, (x, 2.26, z + 1.43), (.095, 0, 0), (0, 0, .046), "hazard_black")
    box(mesh, -8.36, 2.387, z + 1.22, .43, .296, .10, "off_white")
    box(mesh, -8.36, 2.38, z + 1.284, .46, .31, .028, "brass_gold")
    # Receiving shelf with taped cartons. The front build grid ends at y=.65.
    box(mesh, 8.84, 2.302, z + 1.06, 2.92, .61, .088, "steel_grey")
    for x in (7.59, 10.09):
        box(mesh, x, 2.424, z + .86, .115, .35, .34, "hazard_black")
    for x, width, height in ((7.99, .87, .58), (8.90, .76, .39), (9.74, .76, .50)):
        box(mesh, x, 2.308, z + 1.104 + height / 2, width, .516, height, "heroin_brick")
        paint(mesh, (x, 2.308, z + 1.107 + height), (.113, 0, 0), (0, .516, 0), "heroin_tape")
        paint(mesh, (x, 2.047, z + .996 + height), (.113, 0, 0), (0, 0, .216), "heroin_tape")
        paint(mesh, (x + .196, 2.047, z + 1.26), (.222, 0, 0), (0, 0, .13), "off_white")
    # Recessed locker fronts on a common plinth.
    for middle in (8.30, 10.69):
        box(mesh, middle, 11.057, z + 1.36, 2.23, .626, 2.72, "steel_grey")
        box(mesh, middle, 10.73, z + .118, 2.22, .065, .236, "hazard_black")
        for x in (middle - .74, middle, middle + .74):
            box(mesh, x, 10.735, z + 1.48, .668, .086, 2.38, "vinyl_teal")
            box(mesh, x + .20, 10.67, z + 1.50, .048, .068, .20, "off_white")
            paint(mesh, (x, 10.689, z + 2.40), (.234, 0, 0), (0, 0, .095), "off_white")
            for height in (.49, .59, .69, 2.10, 2.20):
                paint(mesh, (x, 10.689, z + height), (.366, 0, 0), (0, 0, .043), "hazard_black")
    # Break-room coffee shelf opposite the lockers.
    box(mesh, -9.54, 11.019, z + 1.05, 2.38, .68, .095, "wood_brown")
    for x in (-10.42, -8.66):
        box(mesh, x, 11.14, z + .87, .11, .44, .28, "steel_grey")
    box(mesh, -10.06, 11.146, z + 1.43, .55, .22, .67, "steel_grey")
    for height in (1.15, 1.69):
        box(mesh, -10.06, 11.00, z + height, .59, .50, .105, "hazard_black")
    mesh.add_prism((-10.06, 10.91, z + 1.35), .18, .14, .30, 8, 0, swatch="wood_brown")
    box(mesh, -9.876, 10.91, z + 1.436, .092, .095, .24, "hazard_black")
    for x, colour in ((-9.37, "off_white"), (-9.12, "vinyl_teal")):
        mesh.add_prism((x, 10.84, z + 1.19), .083, .096, .185, 8, 0, swatch=colour)
        box(mesh, x + .104, 10.84, z + 1.203, .062, .044, .09, colour)


def laboratories(mesh):
    z = RISE
    for side in (-1, 1):
        x = side * 10.8
        # Suspended intake hoods in the washdown and packing rooms.
        box(mesh, x, 10.97, z + 3.32, 1.56, .66, 1.09, "off_white")
        box(mesh, x, 10.96, z + 2.46, 2.92, .81, .87, "steel_grey")
        box(mesh, x, 10.55, z + 2.46, 2.72, .12, .69, "hazard_black")
        for height in (2.23, 2.39, 2.55, 2.71):
            box(mesh, x, 10.468, z + height, 2.54, .10, .077, "off_white")
        box(mesh, x, 10.64, z + 2.006, 2.56, .11, .066, DIFFUSER)
        # Clean white wall cabinets in the two lab wings. Keep their lower edge above the trim.
        x = side * 8.76
        box(mesh, x, 2.402, z + 2.07, 3.42, .39, 1.12, "steel_grey")
        for dx in (-1.23, -.41, .41, 1.23):
            paint(mesh, (x + dx, 2.202, z + 2.07), (.79, 0, 0), (0, 0, 1.02), "off_white")
            paint(mesh, (x + dx, 2.199, z + 1.69), (.24, 0, 0), (0, 0, .053), "vinyl_teal")
        box(mesh, x, 2.392, z + 1.484, 3.26, .19, .065, DIFFUSER)
    # A wall-hung wash trough sits beneath the west intake.
    box(mesh, -10.80, 10.995, z + .914, 2.66, .735, .32, "steel_grey")
    box(mesh, -10.80, 10.99, z + 1.08, 2.72, .78, .064, "off_white")
    for x in (-11.46, -10.14):
        paint(mesh, (x, 10.94, z + 1.115), (1.14, 0, 0), (0, .464, 0), "hazard_black")
        box(mesh, x, 11.247, z + 1.27, .071, .075, .34, "steel_grey")
        box(mesh, x, 11.095, z + 1.42, .071, .33, .069, "steel_grey")
        for offset, colour in ((-.142, "medical_red"), (.142, "perc_blue")):
            box(mesh, x + offset, 11.24, z + 1.162, .106, .098, .106, colour)


def build_fitout():
    name = "bunker_fitout"
    mesh = begin(name)
    for level, colour in enumerate(LEVEL_COLOURS):
        corridor(mesh, level, colour)
        lighting_and_vents(mesh, level, colour)
    dispatch(mesh)
    laboratories(mesh)
    return save_and_export(mesh.finalize(center_xy=False, ground_z=False), name)


def build_headhouse():
    name = "bunker_headhouse"
    mesh = begin(name)
    slab(mesh, -2.70, 2.70, -3.9, -1.48, .10, .46)
    concrete_uv(mesh, mesh.add_quad_prism(
        [(-1.57, -4.9, -.37), (1.57, -4.9, -.37), (1.57, -3.9, -.37), (-1.57, -3.9, -.37)],
        [(-1.57, -4.9, -.15), (1.57, -4.9, -.15), (1.57, -3.9, .10), (-1.57, -3.9, .10)], 1))
    slab(mesh, -2.70, 2.70, 1.48, 2.40, .10, .46)
    for side in (-1, 1):
        slab(mesh, min(side * 2.70, side * 1.48), max(side * 2.70, side * 1.48),
             -1.48, 1.48, .10, .46)
        concrete(mesh, side * 2.10, .36, 1.52, 1.20, 3.9, 3.00)
        # Keep the approach footprint. Batter the inside of each wing clear of the call panel.
        foot = [(side * 1.72, -1.59, -.35), (side * 2.74, -1.59, -.35),
                (side * 2.74, -4.2, -.35), (side * 2.48, -4.2, -.35)]
        crown = [(side * 1.90, -1.59, 2.28), (side * 2.74, -1.59, 2.28),
                 (side * 2.74, -4.2, .40), (side * 2.53, -4.2, .40)]
        concrete_uv(mesh, mesh.add_quad_prism(foot, crown, 1))
        mesh.add_quad_prism(crown, [(x, y, z + .077) for x, y, z in crown], 0, swatch="steel_grey")
        box(mesh, side * 1.32, -1.57, 1.51, .16, .26, 2.86, "hazard_black")
        for z in (.42, .64, 2.12, 2.34):
            paint(mesh, (side * 1.32, -1.703, z), (.156, 0, side * .078), (0, 0, .116), "fent_yellow")
        # Armoured vents on the outside walls, above the apron.
        box(mesh, side * 2.70, .47, 1.58, .11, 1.48, 1.04, "steel_grey")
        for row in range(5):
            paint(mesh, (side * 2.758, .47, 1.25 + row * .165),
                  (0, side * 1.25, 0), (0, 0, .105), "hazard_black")
        paint(mesh, (side * 1.28, -2.88, .103), (.09, 0, 0), (0, 1.92, 0), "fent_yellow")
    concrete(mesh, 0, 1.71, 1.52, 3.24, .45, 3.0)
    concrete(mesh, 0, 0, 2.88, 5.55, 4.18, .44)
    box(mesh, 0, -2.13, 2.91, 5.54, .20, .34, "vinyl_teal")
    box(mesh, 0, -2.14, 3.11, 5.55, .27, .084, "steel_grey")
    box(mesh, 0, -2.12, 2.70, 1.60, .31, .13, "hazard_black")
    box(mesh, 0, -2.16, 2.64, 1.39, .235, .075, DIFFUSER)
    plate(mesh, "site", -2.16, -2.34, 2.85, .83, .83)
    box(mesh, -2.16, -2.26, 2.88, .55, .15, .50, "steel_grey")
    # Low extractor bonnet on a louvred upstand.
    box(mesh, 1.18, .67, 3.16, 1.24, 1.15, .19, "hazard_black")
    box(mesh, 1.18, .67, 3.274, 1.42, 1.30, .078, "steel_grey")
    for x in (.70, 1.02, 1.34, 1.66):
        paint(mesh, (x, .091, 3.18), (.10, 0, 0), (0, 0, .15), "steel_grey")
    return save_and_export(mesh.finalize(center_xy=False, ground_z=False), name)


def build_lift_car():
    name = "bunker_lift_car"
    mesh = begin(name)
    # These floor, wall and canopy dimensions match the moving box colliders in BunkerLift.
    box(mesh, 0, 0, -.10, 2.92, 2.94, .20, "hazard_black")
    box(mesh, 0, 0, -.012, 2.82, 2.83, .026, "steel_grey")
    box(mesh, 0, 0, 2.50, 2.92, 2.94, .21, "steel_grey")
    for side in (-1, 1):
        box(mesh, side * 1.42, 0, 1.24, .10, 2.93, 2.48, "vinyl_teal")
        for y in (-1.31, 1.31):
            box(mesh, side * 1.31, y, 1.20, .14, .21, 2.40, "steel_grey")
        box(mesh, side * 1.35, 0, .17, .08, 2.44, .33, "steel_grey")
        box(mesh, side * 1.34, 0, .92, .085, 2.46, .21, "hazard_black")
        box(mesh, side * 1.285, 0, .93, .091, 2.47, .092, "fent_yellow")
        paint(mesh, (0, side * 1.37, .004), (2.55, 0, 0), (0, .087, 0), "fent_yellow")
        for y in (-.83, .83):
            paint(mesh, (side * 1.367, y, 1.70), (0, -side * .026, 0), (0, 0, 1.36), "hazard_black")
        box(mesh, side * .87, 0, 2.38, .42, 2.09, .083, "hazard_black")
        box(mesh, side * .87, 0, 2.33, .30, 1.88, .060, DIFFUSER)
    # Back the live controls where they project from the starboard wall.
    box(mesh, 1.326, .02, 1.41, .105, .56, .68, "steel_grey")
    for i in range(-5, 6):
        paint(mesh, (0, i * .21, .004), (2.30, 0, 0), (0, .034, 0), "hazard_black")
    return save_and_export(mesh.finalize(center_xy=False, ground_z=False), name)


def build_lift_gate():
    name = "bunker_lift_gate"
    mesh = begin(name)
    # Two identical leaves meet at the centre. Both faces are seen as the shutter opens.
    box(mesh, 0, 0, 1.21, 1.25, .10, 2.42, "hazard_black")
    for side in (-1, 1):
        box(mesh, 0, side * .06, 1.214, 1.20, .03, 2.32, "steel_grey")
        for z in (.565, 1.130, 2.09):
            box(mesh, 0, side * .078, z, 1.09, .035, .482, "vinyl_teal")
        box(mesh, 0, side * .078, 1.61, 1.09, .035, .31, "hazard_black")
        for z in (1.55, 1.67):
            box(mesh, 0, side * .092, z, .96, .022, .052, "steel_grey")
        box(mesh, 0, side * .078, .17, 1.16, .035, .184, "fent_yellow")
        for i in range(-2, 3):
            paint(mesh, (.22 * i, side * .098, .17), (-side * .109, 0, 0),
                  (.11, 0, .184), "hazard_black")
        for x in (-.48, .48):
            for z in (.847, 1.416, 1.805):
                paint(mesh, (x, side * .078, z), (-side * .036, 0, 0), (0, 0, .036), "hazard_black")
    return save_and_export(mesh.finalize(center_xy=False, ground_z=False), name)


def build_lift_panel():
    name = "bunker_lift_panel"
    mesh = begin(name)
    mat = mesh.mat("label_bunker_lift_panel", "label_bunker_lift_panel.png")
    box(mesh, 0, 0, 0, .48, .10, .59, "hazard_black")
    mesh.add_box((0, -.068, 0), (.445, .038, .553), mat, swatch="steel_grey",
                 front_face_uv_rect=(0, 0, 1, 1))
    # Leave the status window at z=.016 bare for the runtime readout at y=-.092.
    cap = mesh.add_prism((0, -.092, -.16), .047, .042, .014, 8, 0, swatch="brass_gold",
                         rot_euler=(pi / 2, 0, 0))
    mesh.bm.faces.remove(max(cap, key=lambda face: face.calc_center_median().y))
    paint(mesh, (0, -.10, -.16), (.044, 0, 0), (0, 0, .008), "hazard_black")
    return save_and_export(mesh.finalize(center_xy=False, ground_z=False), name)


BUNKER_BUILDERS = [
    ("bunker_headhouse", build_headhouse),
    ("bunker_interior", build_interior),
    ("bunker_lift_car", build_lift_car),
    ("bunker_lift_gate", build_lift_gate),
    ("bunker_fitout", build_fitout),
    ("bunker_lift_panel", build_lift_panel),
]


if __name__ == "__main__":
    for name, build in BUNKER_BUILDERS:
        _, _, triangles, dimensions = build()
        print(f"{name}: {triangles} triangles, {dimensions}")
