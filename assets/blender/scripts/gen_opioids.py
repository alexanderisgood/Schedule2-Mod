"""Nine flat-shaded inventory models. Dimensions are in metres, front is -Y."""

import math
from common import MeshBuilder, reset_scene, save_and_export


def _profile(mesh, sides, rows, **transform):
    """A closed, stepped profile. Each (height, radius, material, colour)
    describes the finish up to the next row. The final finish is the top disc.
    A label material with no swatch prints once across four front facets.
    """
    rings = [(z, radius) for z, radius, _, _ in rows]
    faces = mesh.add_lathe_rings(rings, sides, rows[0][2], rows[0][3], **transform)
    for i, (_, _, mat, colour) in enumerate(rows):
        band = faces[i * sides:(i + 1) * sides] if i < len(rows) - 1 else [faces[-1]]
        if colour is None:
            # The first 20 pixels of these labels contain only the colour bands.
            mesh.label_band(band, mat, 4, edge_width=20 / 256)
        else:
            mesh._apply_uv_and_mat(band, mat, swatch=colour)


def _ink(mesh, mat, colour, z, points):
    """Flat die-cut graphic on an upward-facing surface, CCW in XY."""
    face = mesh.bm.faces.new([mesh.bm.verts.new((x, y, z)) for x, y in points])
    mesh._apply_uv_and_mat([face], mat, swatch=colour)


def _stripe(mesh, mat, colour, z, x, y, width, height):
    dx, dy = width / 2, height / 2
    _ink(mesh, mat, colour, z, [(x - dx, y - dy), (x + dx, y - dy),
                                (x + dx, y + dy), (x - dx, y + dy)])


def build_opioid_codeine_bottle():
    reset_scene()
    mesh = MeshBuilder("opioid_codeine_bottle")
    body = mesh.mat("CodeineBottleMat", roughness=.88)
    cap = mesh.mat("CodeineCapMat")
    cup = mesh.mat("CodeineMeasureCupMat", roughness=.35)
    label = mesh.mat("CodeineLabelMat", "label_codeine.png", roughness=.95)

    # The profile doubles back over the lip to leave a real hollow in the cup.
    _profile(mesh, 10, [
        (0, .035, body, "codeine_purple"),
        (.007, .042, body, "codeine_purple"),
        (.018, .042, label, None),
        (.087, .042, body, "codeine_purple"),
        (.095, .042, body, "codeine_purple"),
        (.114, .024, body, "codeine_purple"),
        (.122, .024, cap, "off_white"),
        (.126, .029, cap, "pure_white"),
        (.141, .029, cap, "off_white"),
        (.145, .027, cup, "morphine_glass"),
        (.145, .030, cup, "morphine_glass"),
        (.170, .034, cup, "pure_white"),
        (.170, .029, cup, "morphine_glass"),
        (.149, .026, cup, "steel_grey"),
    ])
    for i in range(6):
        angle = math.tau * i / 6
        mesh.add_box((.028 * math.cos(angle), .028 * math.sin(angle), .1335),
                     (.007, .006, .016), cap, "pure_white", rot_euler=(0, 0, angle))

    # Short and long raised graduations follow the slope of one cup facet.
    angle = math.pi / 10
    slope = .004 / .025 * math.cos(angle)
    for z, width in ((.153, .016), (.161, .010)):
        radius = .030 * math.cos(angle) + slope * (z - .145)
        mesh.add_box((radius * math.sin(angle), -radius * math.cos(angle), z),
                     (width, .002, .0025), cap, "vinyl_teal",
                     rot_euler=(math.atan(slope), 0, angle))
    return save_and_export(mesh.finalize(), mesh.name)


def build_opioid_percs_bottle():
    reset_scene()
    mesh = MeshBuilder("opioid_percs_bottle")
    body = mesh.mat("PercsBottleMat", roughness=.30)
    cap = mesh.mat("PercsCapMat")
    pill = mesh.mat("PercsInnerPillMat", roughness=.90)
    label = mesh.mat("PercsLabelMat", "label_percs.png", roughness=.95)

    # A shadowed amber recess below the paper makes the blue silhouettes
    # visible even when the in-game shader renders the container opaque.
    _profile(mesh, 10, [
        (0, .026, body, "percs_orange"),
        (.004, .030, body, "heroin_brick"),
        (.006, .027, body, "heroin_brick"),
        (.022, .027, body, "percs_orange"),
        (.025, .030, label, None),
        (.083, .030, body, "percs_orange"),
        (.092, .030, cap, "perc_blue"),
        (.095, .031, cap, "off_white"),
        (.098, .035, cap, "pure_white"),
        (.115, .035, cap, "off_white"),
        (.120, .030, cap, "pure_white"),
    ])
    for i in (-3, -1, 1, 3):
        angle = i * math.pi / 10
        mesh.add_prism((.0258 * math.sin(angle), -.0258 * math.cos(angle), .014),
                       .006, .006, .002, 6, pill, "perc_blue",
                       rot_euler=(math.pi / 2, 0, angle))
    for side in (-1, 1):
        mesh.add_box((side * .034, 0, .106), (.008, .019, .016), cap, "off_white")
    _thirty(mesh, cap, .1202, .0045)
    return save_and_export(mesh.finalize(), mesh.name)


def _thirty(mesh, mat, z, unit):
    """A matching block numeral on the cap and tablet, drawn on a 7x7 grid."""
    three = [(0, 0), (3, 0), (3, 5), (0, 5), (0, 4), (2, 4),
             (2, 3), (.5, 3), (.5, 2), (2, 2), (2, 1), (0, 1)]
    _ink(mesh, mat, "vinyl_teal", z, [((x - 3.5) * unit, (y - 1.5) * unit) for x, y in three])
    for y in (-1, 3):
        _stripe(mesh, mat, "vinyl_teal", z, 2 * unit, y * unit, 3 * unit, unit)
    for x in (1, 3):
        _stripe(mesh, mat, "vinyl_teal", z, x * unit, unit, unit, 3 * unit)
    _stripe(mesh, mat, "morphine_glass", z, 0, -3 * unit, 7 * unit, unit)


def build_perc_pill():
    reset_scene()
    mesh = MeshBuilder("perc_pill")
    pill = mesh.mat("PercPillMat", roughness=.90)
    score = mesh.mat("PercPillScoreMat", roughness=.95)
    mesh.add_lathe_rings([(0, .0088), (.006, .009), (.008, .0073)], 7, pill, "perc_blue")
    _thirty(mesh, score, .00808, .0012)
    return save_and_export(mesh.finalize(), mesh.name)


def build_opioid_morphine_vial():
    reset_scene()
    mesh = MeshBuilder("opioid_morphine_vial")
    glass = mesh.mat("MorphineGlassMat", roughness=.18)
    crimp = mesh.mat("MorphineCrimpMat", metallic=.88, roughness=.32)
    cap = mesh.mat("MorphineRedCapMat", roughness=.88)
    label = mesh.mat("MorphineLabelMat", "label_morphine.png", roughness=.94)
    _profile(mesh, 10, [
        (0, .014, glass, "steel_grey"),
        (.003, .017, glass, "morphine_glass"),
        (.008, .017, label, None),
        (.041, .017, glass, "morphine_glass"),
        (.046, .017, glass, "morphine_glass"),
        (.056, .010, glass, "morphine_glass"),
        (.065, .010, crimp, "steel_grey"),
        (.068, .014, crimp, "steel_grey"),
        (.075, .014, crimp, "pure_white"),
        (.077, .012, cap, "medical_red"),
        (.078, .015, cap, "medical_red"),
        (.082, .015, cap, "medical_red"),
        (.084, .013, cap, "medical_red"),
    ])
    cross = [(-1, -3), (1, -3), (1, -1), (3, -1), (3, 1), (1, 1),
             (1, 3), (-1, 3), (-1, 1), (-3, 1), (-3, -1), (-1, -1)]
    _ink(mesh, cap, "pure_white", .08415, [(x * .0032, y * .0032) for x, y in cross])
    return save_and_export(mesh.finalize(), mesh.name)


def build_syringe_prop():
    reset_scene()
    mesh = MeshBuilder("syringe_prop")
    barrel = mesh.mat("SyringeBarrelMat", roughness=.22)
    plunger = mesh.mat("SyringePlungerMat", roughness=.90)
    rubber = mesh.mat("SyringeRubberMat", roughness=.95)
    metal = mesh.mat("SyringeNeedleMat", metallic=.92, roughness=.25)

    # Turn the local axis towards +Y and rest a flat facet on the table.
    _profile(mesh, 6, [
        (-.097, .011, plunger, "off_white"),
        (-.091, .011, plunger, "pure_white"),
        (-.091, .004, plunger, "pure_white"),
        (-.056, .004, plunger, "pure_white"),
        (-.054, .010, rubber, "hazard_black"),
        (-.046, .010, barrel, "morphine_glass"),
        (.048, .010, barrel, "morphine_glass"),
        (.055, .007, rubber, "medical_red"),
        (.057, .005, rubber, "medical_red"),
        (.068, .003, rubber, "medical_red"),
        (.068, .0016, metal, "steel_grey"),
        (.109, .0003, metal, "steel_grey"),
    ], rot_euler=(-math.pi / 2, math.pi / 6, 0))
    mesh.add_box((0, -.056, 0), (.036, .005, .019), plunger, "pure_white")
    for i in range(8):
        width = .008 if i % 2 == 0 else .0045
        _stripe(mesh, rubber, "hazard_black", .0088, width / 2 - .004,
                -.036 + .011 * i, width, .0026)
    return save_and_export(mesh.finalize(), mesh.name)


def _packet(mesh, mat, colour, rows):
    """Loft octagonal cross sections into the pinched edges of a soft pack."""
    rings = []
    for z, x, y, cut in rows:
        outline = [(-x + cut, -y), (x - cut, -y), (x, -y + cut), (x, y - cut),
                   (x - cut, y), (-x + cut, y), (-x, y - cut), (-x, -y + cut)]
        rings.append([mesh.bm.verts.new((a, b, z)) for a, b in outline])
    faces = [mesh.bm.faces.new(list(reversed(rings[0]))), mesh.bm.faces.new(rings[-1])]
    for bottom, top in zip(rings, rings[1:]):
        for i in range(8):
            faces.append(mesh.bm.faces.new((bottom[i - 1], bottom[i], top[i], top[i - 1])))
    mesh._apply_uv_and_mat(faces, mat, swatch=colour)


def _seal(mesh, mat, z, radius):
    """Matching red diamond and four-point star on both sizes of parcel."""
    _ink(mesh, mat, "medical_red", z, [(0, -radius), (radius, 0), (0, radius), (-radius, 0)])
    star = [(0, -4), (1, -1), (4, 0), (1, 1), (0, 4), (-1, 1), (-4, 0), (-1, -1)]
    _ink(mesh, mat, "pure_white", z + .00015, [(x * radius / 6, y * radius / 6) for x, y in star])


def build_opioid_heroin_bag():
    reset_scene()
    mesh = MeshBuilder("opioid_heroin_bag")
    wax = mesh.mat("HeroinWaxMat")
    crease = mesh.mat("HeroinCreaseMat", roughness=.95)
    stamp = mesh.mat("HeroinStampMat", roughness=.95)

    _packet(mesh, wax, "heroin_wax", [
        (0, .030, .017, .003), (.006, .038, .023, .005),
        (.010, .038, .023, .005), (.016, .030, .018, .004),
    ])
    # Folded side seams, then two overlapping envelope flaps.
    for side in (-1, 1):
        mesh.add_box((side * .037, 0, .008), (.006, .035, .005), crease, "heroin_tape")
    for z, colour, points in [
        (.0169, "heroin_tape", [(-.028, -.017), (.028, -.017), (.006, .005), (-.006, .005)]),
        (.0178, "off_white", [(-.005, -.008), (.005, -.008), (.029, .017), (-.029, .017)]),
    ]:
        mesh.add_quad_prism([(x, y, .015) for x, y in points], [(x, y, z) for x, y in points],
                            crease, colour)
    mesh.add_box((0, 0, .0173), (.014, .031, .002), crease, "heroin_tape")
    _seal(mesh, stamp, .0185, .011)
    return save_and_export(mesh.finalize(), mesh.name)


def build_heroin_brick():
    reset_scene()
    mesh = MeshBuilder("heroin_brick")
    paper = mesh.mat("HeroinBrickMat", roughness=.94)
    tape = mesh.mat("HeroinTapeMat", roughness=.88)

    # Integrate the bands into the wrapper so the tape follows the chamfers.
    rings = []
    for x, inset in [(-.094, .007), (-.058, 0), (-.035, 0), (.033, 0), (.057, 0), (.094, .007)]:
        y, z = .055 - inset, .044 - inset
        outline = [(-y + .008, -z), (-.012, -z), (.012, -z), (y - .008, -z),
                   (y, -z + .008), (y, z - .008), (y - .008, z), (.012, z),
                   (-.012, z), (-y + .008, z), (-y, z - .008), (-y, -z + .008)]
        rings.append([mesh.bm.verts.new((x, a, b)) for a, b in outline])
    for i, (left, right) in enumerate(zip(rings, rings[1:])):
        for j in range(12):
            k = (j + 1) % 12
            face = mesh.bm.faces.new((left[j], left[k], right[k], right[j]))
            if i in (1, 3) or j in (1, 7):
                mesh._apply_uv_and_mat([face], tape, "heroin_tape")
            else:
                mesh._apply_uv_and_mat([face], paper, "heroin_brick")

    # Pinch the end folds in toward a small central dimple.
    for side, ring in [(-1, rings[0]), (1, rings[-1])]:
        centre = mesh.bm.verts.new((side * .090, 0, 0))
        for i in range(12):
            edge = (ring[i - 1], ring[i])
            face = mesh.bm.faces.new((*edge[::side], centre))
            colour = "wood_brown" if i in (0, 4, 6, 10) else "heroin_brick"
            mesh._apply_uv_and_mat([face], paper, colour)
    _seal(mesh, paper, .0443, .022)
    return save_and_export(mesh.finalize(), mesh.name)


def build_opioid_fentanyl_vial():
    reset_scene()
    mesh = MeshBuilder("opioid_fentanyl_vial")
    white = mesh.mat("FentVialWhiteMat", roughness=.88)
    crimp = mesh.mat("FentCrimpMat", metallic=.86, roughness=.32)
    cap = mesh.mat("FentCapMat", roughness=.86)
    label = mesh.mat("FentLabelMat", "label_fentanyl.png", roughness=.94)

    _profile(mesh, 10, [
        (0, .012, cap, "hazard_black"),
        (.002, .014, cap, "hazard_black"),
        (.006, .014, label, None),
        (.036, .014, white, "pure_white"),
        (.040, .014, white, "pure_white"),
        (.048, .009, white, "pure_white"),
        (.054, .009, crimp, "steel_grey"),
        (.056, .011, crimp, "steel_grey"),
        (.061, .011, cap, "hazard_black"),
        (.062, .013, cap, "fent_yellow"),
        (.067, .013, cap, "fent_yellow"),
        (.069, .011, cap, "fent_yellow"),
    ])
    _ink(mesh, cap, "hazard_black", .06912, [(-.008, -.005), (.008, -.005), (0, .009)])
    return save_and_export(mesh.finalize(), mesh.name)


def build_fent_pack():
    reset_scene()
    mesh = MeshBuilder("fent_pack")
    pouch = mesh.mat("FentPouchMat", roughness=.88)
    pill = mesh.mat("FentBlueTabMat", roughness=.90)
    label = mesh.mat("FentPackHazardMat", "label_fentanyl.png", roughness=.94)

    _packet(mesh, pouch, "steel_grey", [
        (0, .038, .026, .004), (.005, .044, .033, .004), (.010, .039, .027, .004),
    ])
    for side in (-1, 1):
        mesh.add_box((0, side * .033, .005), (.080, .008, .003), pouch, "off_white")
    face = mesh.bm.faces.new([mesh.bm.verts.new((x, y, .0102)) for x, y in
                              [(-.024, -.003), (.024, -.003), (.024, .026), (-.024, .026)]])
    mesh._apply_uv_and_mat([face], label, rect_uv=(0, 0, 1, 1))
    for x in (-.024, 0, .024):
        mesh.add_lathe_rings([(.009, .009), (.014, .009), (.016, .007)], 6,
                             pill, "perc_blue", offset=(x, -.015, 0))
        _stripe(mesh, pill, "morphine_glass", .01615, x, -.015, .010, .0018)
    return save_and_export(mesh.finalize(), mesh.name)


OPIOID_BUILDERS = [
    ("opioid_codeine_bottle", build_opioid_codeine_bottle),
    ("opioid_percs_bottle", build_opioid_percs_bottle),
    ("perc_pill", build_perc_pill),
    ("opioid_morphine_vial", build_opioid_morphine_vial),
    ("syringe_prop", build_syringe_prop),
    ("opioid_heroin_bag", build_opioid_heroin_bag),
    ("heroin_brick", build_heroin_brick),
    ("opioid_fentanyl_vial", build_opioid_fentanyl_vial),
    ("fent_pack", build_fent_pack),
]
