"""Low-poly fittings and desk props for the Vance Pain Clinic."""

import math

from mathutils import Euler, Matrix, Vector

from common import MeshBuilder, reset_scene, save_and_export


FRONT = (math.pi / 2, 0, 0)
ACROSS = (0, math.pi / 2, 0)
CREAM, WHITE, TEAL = "off_white", "pure_white", "vinyl_teal"
STEEL, DARK, RED = "steel_grey", "hazard_black", "medical_red"
ICE = "morphine_glass"


def _panel(mesh, center, size, cut, material, swatch, rotation=(0, 0, 0), bevel=0):
    """A clipped-corner panel with an optional single bevel around its top."""
    width, length, thickness = size
    transform = Matrix.Translation(center) @ Euler(rotation).to_matrix().to_4x4()
    rings = []

    def outline(z, inset):
        x, y = width / 2 - inset, length / 2 - inset
        c = cut - inset * .5
        corners = [(-x + c, -y), (x - c, -y), (x, -y + c), (x, y - c),
                   (x - c, y), (-x + c, y), (-x, y - c), (-x, -y + c)]
        rings.append([mesh.bm.verts.new(transform @ Vector((a, b, z))) for a, b in corners])

    outline(-thickness / 2, 0)
    if bevel:
        outline(thickness / 2 - bevel, 0)
    outline(thickness / 2, bevel)
    faces = [mesh.bm.faces.new(list(reversed(rings[0]))), mesh.bm.faces.new(rings[-1])]
    for lower, upper in zip(rings, rings[1:]):
        for i in range(8):
            faces.append(mesh.bm.faces.new((lower[i - 1], lower[i], upper[i], upper[i - 1])))
    mesh._apply_uv_and_mat(faces, material, swatch)


def _print(mesh, material, swatch, corners):
    """One outward-facing ink or enamel mark. Corners wind CCW on the visible face."""
    face = mesh.bm.faces.new([mesh.bm.verts.new(point) for point in corners])
    mesh._apply_uv_and_mat([face], material, swatch)


def build_clinic_sign_vance():
    """Stepped, slightly crooked light box with a raised cross. 150–300 tris."""
    reset_scene()
    mesh = MeshBuilder("clinic_sign_vance")
    enamel = mesh.mat("SignFrameMat")
    lettering = mesh.mat("SignFaceMat", "sign_vance_clinic.png")
    hardware = mesh.mat("SignConduitMat", metallic=.50, roughness=.56)

    _panel(mesh, (0, 0, .35), (2.62, .70, .14), .065, enamel, DARK, FRONT)
    _panel(mesh, (0, -.076, .35), (2.59, .675, .06), .064, enamel, CREAM, FRONT, .018)
    _panel(mesh, (0, -.106, .35), (2.48, .56, .026), .042, enamel, TEAL, FRONT)

    # Two bands cut from the square window plaque keep the letters in proportion.
    for z, height, v0, v1 in ((.445, .298, .41, .65), (.204, .182, .25, .41)):
        mesh.add_box((.27, -.121, z), (1.78, .008, height), lettering,
                     swatch=TEAL, front_face_uv_rect=(.05, v0, .95, v1))
    _panel(mesh, (-.925, -.13, .35), (.476, .476, .033), .052, enamel, WHITE, FRONT)
    mesh.add_box((-.925, -.16, .35), (.128, .04, .36), enamel, RED)
    mesh.add_box((-.925, -.161, .35), (.36, .042, .128), enamel, RED)

    # Rain hood and rolled edge, two mounting channels, junction and conduit.
    mesh.add_box((0, -.058, .705), (2.68, .263, .036), enamel, TEAL, (.085, 0, 0))
    mesh.add_box((0, -.186, .678), (2.68, .022, .045), enamel, DARK)
    for x in (-.95, .95):
        mesh.add_box((x, .095, .35), (.092, .093, .56), hardware, STEEL)
    mesh.add_prism((1.327, -.01, .47), .024, .024, .36, 6, hardware, STEEL)
    mesh.add_box((1.329, -.01, .24), (.105, .104, .132), hardware, DARK)
    mesh.add_box((1.318, -.01, .62), (.068, .077, .046), hardware, DARK)

    # Rotate the assembly about a single pivot, including the lettering and mounts.
    tilt = Matrix.Rotation(.031, 3, "Y")
    for vertex in mesh.bm.verts:
        vertex.co = tilt @ vertex.co
    return save_and_export(mesh.finalize(), mesh.name)


def build_clinic_exam_table():
    """Adjustable two-piece vinyl couch with a paper dispenser. 350–600 tris."""
    reset_scene()
    mesh = MeshBuilder("clinic_exam_table")
    base = mesh.mat("ExamBaseMat")
    vinyl = mesh.mat("ExamVinylMat", roughness=.88)
    paper = mesh.mat("ExamPaperMat", roughness=.96)
    steel = mesh.mat("ExamSteelMat", metallic=.48, roughness=.55)
    rubber = mesh.mat("ExamRubberMat", roughness=.96)

    for x in (-.289, .289):
        for y in (-.645, .645):
            mesh.add_box((x, y, .031), (.094, .104, .062), rubber, DARK)
    mesh.add_box((0, 0, .092), (.64, 1.39, .089), rubber, TEAL)
    _panel(mesh, (0, 0, .403), (.692, 1.46, .56), .035, base, CREAM)
    mesh.add_box((0, 0, .669), (.718, 1.50, .05), steel, STEEL)

    # Dark reveals make recessed white drawers legible from the exam aisle.
    mesh.add_box((.346, 0, .398), (.012, 1.32, .431), base, TEAL)
    for y in (-.432, 0, .432):
        mesh.add_box((.36, y, .398), (.027, .413, .394), base, WHITE)
        mesh.add_box((.381, y, .528), (.038, .167, .038), steel, STEEL)
    mesh.add_box((0, -.732, .393), (.53, .026, .306), base, WHITE)
    mesh.add_box((0, -.755, .464), (.19, .041, .038), steel, STEEL)

    # Pull-out step with an anti-slip pad and inset tread marks.
    _panel(mesh, (0, -.83, .168), (.54, .30, .074), .042, steel, STEEL)
    mesh.add_box((0, -.852, .212), (.462, .206, .022), rubber, DARK)
    for y in (-.90, -.85, -.80):
        _print(mesh, rubber, STEEL, [(-.19, y, .224), (.19, y, .224),
                                     (.19, y + .01, .224), (-.19, y + .01, .224)])

    # Coordinates on each pad are relative to the top surface at the hinge.
    # The paper, metal supports and roller all follow the backrest inclination.
    hinge = Vector((0, .295, .864))
    angle = .41
    rotation = (angle, 0, 0)
    tilt = Matrix.Rotation(angle, 3, "X")

    def back(x, y, z):
        return hinge + tilt @ Vector((x, y, z))

    for length, rot, position in ((1.13, (0, 0, 0), lambda y, z: hinge + Vector((0, -y, z))),
                                  (.577, rotation, lambda y, z: back(0, y, z))):
        _panel(mesh, position(length / 2, -.158), (.764, length, .032),
               .052, rubber, DARK, rot)
        _panel(mesh, position(length / 2, -.072), (.78, length, .144),
               .056, vinyl, TEAL, rot, .027)
        sheet = length + (.058 if rot == rotation else 0)
        mesh.add_box(position(sheet / 2, .002), (.50, sheet, .009), paper, CREAM, rot)

    # Turn the paper over the bevel at the foot and let a short piece hang free.
    mesh.add_box((0, -.821, hinge.z - .010), (.50, .044, .009), paper, CREAM, (.78, 0, 0))
    mesh.add_box((0, -.836, .782), (.50, .009, .116), paper, CREAM)
    mesh.add_prism((0, .346, .746), .049, .049, .788, 8, steel, STEEL, rot_euler=ACROSS)
    for side in (-1, 1):
        mesh.add_box((side * .31, .607, .753), (.035, .048, .182), steel, STEEL)
        mesh.add_box(back(side * .336, .56, -.083), (.034, .195, .072), steel, STEEL, rotation)
    mesh.add_prism(back(0, .632, -.056), .017, .017, .745, 6, steel, STEEL, rot_euler=ACROSS)
    mesh.add_prism(back(0, .632, -.056), .062, .062, .504, 10, paper, WHITE, rot_euler=ACROSS)
    return save_and_export(mesh.finalize(), mesh.name)


def build_clinic_med_cabinet():
    """Wall-mounted enamel dispensary with a glazed door and lower locker. 250–450 tris."""
    reset_scene()
    mesh = MeshBuilder("clinic_med_cabinet")
    enamel = mesh.mat("MedCabInteriorMat")
    steel = mesh.mat("MedCabSteelMat", metallic=.36, roughness=.64)
    brass = mesh.mat("MedCabPadlockMat", metallic=.54, roughness=.48)
    glass = mesh.mat("MedCabGlassMat", roughness=.35)

    # Set the rear face 19 cm behind the pivot to meet the pharmacy wall.
    mesh.add_box((0, .114, .55), (.891, .032, 1.066), glass, ICE)
    for z in (.021, 1.079):
        mesh.add_box((0, -.024, z), (.90, .292, .042), steel, STEEL)
    for x in (-.428, .428):
        mesh.add_box((x, -.024, .55), (.044, .292, 1.016), steel, STEEL)
    for z in (.296, .646):
        mesh.add_box((0, -.034, z), (.812, .262, .035), enamel, CREAM)

    # Staggered inventory on both shelves. Paper bands wrap around the two
    # forward facets of each bottle without an extra cylindrical shell.
    for x, y, shelf, radius, height, color in (
        (-.244, -.034, .3135, .072, .172, "percs_orange"),
        (-.065, -.021, .3135, .062, .154, "percs_orange"),
        (.177, .004, .3135, .085, .231, "codeine_purple"),
        (-.195, -.023, .6635, .09, .226, "codeine_purple"),
        (.069, -.06, .6635, .073, .171, "percs_orange"),
    ):
        # Leave the hidden bottom and the covered neck uncapped.
        mesh.add_lathe_rings([(0, radius), (height, radius)], 6, enamel, color,
                             cap_bottom=False, cap_top=False, offset=(x, y, shelf))
        mesh.add_prism((x, y, shelf + height + .018), radius * 1.06, radius * 1.06,
                       .036, 6, enamel, WHITE)
        def corner(index, h):
            a = math.pi / 3 * index
            return (x + radius * math.sin(a), y - radius * math.cos(a) - .002,
                    shelf + height * h)

        for i in (-1, 0):
            _print(mesh, enamel, CREAM, [corner(i, .23), corner(i + 1, .23),
                                         corner(i + 1, .75), corner(i, .75)])

    mesh.add_box((.253, .011, .7335), (.143, .124, .14), enamel, CREAM)
    mesh.add_box((.253, .011, .758), (.145, .127, .023), enamel, TEAL)

    # The bundle shader is opaque. Use an ice-blue recess and two specular
    # streaks at the glass surface so that the stock remains visible in Unity.
    for x in (-.382, .382):
        mesh.add_box((x, -.178, .682), (.056, .034, .732), enamel, TEAL)
    for z in (.29, 1.031):
        mesh.add_box((0, -.177, z), (.82, .038, .058), enamel, TEAL)
    for x, w in ((.165, .037), (.227, .016)):
        _print(mesh, glass, WHITE, [(x, -.179, .739), (x + w, -.179, .739),
                                    (x + w + .099, -.179, 1.002), (x + .099, -.179, 1.002)])

    mesh.add_box((0, -.176, .151), (.818, .035, .213), enamel, CREAM)
    for w, h in ((.139, .047), (.047, .139)):
        _print(mesh, enamel, RED, [(-.29 + x * w, -.1945 - h * .005, .151 + z * h)
                                  for x, z in ((-.5, -.5), (.5, -.5), (.5, .5), (-.5, .5))])
    for z in (.119, .151, .183):
        _print(mesh, enamel, STEEL, [(.058, -.195, z), (.33, -.195, z),
                                     (.33, -.195, z + .011), (.058, -.195, z + .011)])
    for z in (.425, .90):
        mesh.add_box((-.407, -.18, z), (.062, .052, .102), steel, DARK)

    # The hasp, open shackle and brass lock project beyond the glazing.
    mesh.add_box((.385, -.201, .662), (.104, .032, .042), steel, DARK)
    for x in (.356, .406):
        mesh.add_box((x, -.223, .65), (.016, .026, .083), steel, STEEL)
    mesh.add_box((.381, -.223, .69), (.066, .026, .016), steel, STEEL)
    mesh.add_box((.381, -.222, .579), (.102, .054, .092), brass, "brass_gold")
    _print(mesh, enamel, DARK, [(.376, -.25, .56), (.386, -.25, .56),
                                (.391, -.25, .595), (.371, -.25, .595)])
    return save_and_export(mesh.finalize(), mesh.name)


def build_prop_clipboard_rx():
    """Masonite clipboard with a filled-in form and capped pen. 80–220 tris."""
    reset_scene()
    mesh = MeshBuilder("prop_clipboard_rx")
    board = mesh.mat("ClipboardWoodMat")
    paper = mesh.mat("ClipboardPaperMat", roughness=.96)
    header = mesh.mat("ClipboardRxHeaderMat", "label_percs.png")
    steel = mesh.mat("ClipboardClipMat", metallic=.48, roughness=.54)
    ink = mesh.mat("ClipboardInkMat")

    _panel(mesh, (0, 0, .006), (.24, .33, .012), .014, board, "wood_brown")
    mesh.add_box((0, -.013, .014), (.21, .274, .005), paper, "heroin_wax", (0, 0, -.042))
    mesh.add_box((.001, -.011, .018), (.207, .269, .004), paper, CREAM)
    mesh.add_box((0, .084, .0203), (.176, .044, .001), header, swatch=CREAM,
                 top_face_uv_rect=(.05, .65, .95, .95))

    # Ink marks stay flat on the page. Keep the right margin clear for the pen.
    def line(x, y, length, thickness, color, rise=0):
        _print(mesh, ink, color, [(x, y, .02055), (x + length, y + rise, .02055),
                                  (x + length, y + rise + thickness, .02055),
                                  (x, y + thickness, .02055)])

    for y, width in ((.032, .137), (-.006, .116), (-.045, .14)):
        line(-.084, y, .015, .012, TEAL)
        line(-.06, y, width - .024, .003, STEEL)
        line(-.060, y + .008, width * .43, .005, DARK)
    line(-.084, -.119, .135, .003, STEEL)
    for x, y, dx, dy in ((-.067, -.105, .029, .022), (-.038, -.083, .008, -.023),
                         (-.03, -.106, .026, .018), (-.004, -.088, .018, -.011),
                         (.014, -.099, .029, .006)):
        line(x, y, dx, .0045, TEAL, dy)

    # Spring jaw, steel hinge and ridged thumb plate.
    mesh.add_box((0, .14, .018), (.097, .036, .012), steel, STEEL)
    mesh.add_box((0, .122, .023), (.108, .024, .009), steel, STEEL, (.25, 0, 0))
    mesh.add_prism((0, .135, .027), .006, .006, .086, 5, steel, DARK, rot_euler=ACROSS)
    mesh.add_box((0, .15, .032), (.065, .024, .006), steel, STEEL, (.24, 0, 0))

    # A blue ballpoint at a slight angle with a dark cap and pocket clip.
    rotation = (math.pi / 2, 0, -.136)
    tip = Vector((.072, -.123, .026))
    axis = Euler(rotation).to_matrix() @ Vector((0, 0, -1))
    mesh.add_prism(tip + axis * .068, .0065, .005, .112, 6, ink, "perc_blue", rot_euler=rotation)
    mesh.add_prism(tip + axis * .006, .005, .001, .013, 5, steel, STEEL, rot_euler=rotation)
    mesh.add_prism(tip + axis * .14, .0075, .0075, .038, 6, ink, DARK, rot_euler=rotation)
    mesh.add_box(tip + axis * .134 + Vector((0, 0, .0075)), (.005, .042, .004),
                 steel, STEEL, (0, 0, rotation[2]))
    return save_and_export(mesh.finalize(), mesh.name)


def build_prop_reflex_hammer():
    """Taylor reflex hammer with a tapered rubber head and flared grip. 80–220 tris."""
    reset_scene()
    mesh = MeshBuilder("prop_reflex_hammer")
    steel = mesh.mat("HammerSteelMat", metallic=.58, roughness=.49)
    rubber = mesh.mat("HammerRubberMat")

    # A broad end and a blunt, narrow end give the head its offset wedge profile.
    _panel(mesh, (0, .081, .012), (.095, .047, .022), .008, rubber, RED, bevel=.004)
    for vertex in mesh.bm.verts:
        vertex.co.y = .081 + (vertex.co.y - .081) * (.69 - 6.4 * vertex.co.x)

    # The folded cuff wraps over the head with a circular rivet on top.
    mesh.add_box((0, .078, .012), (.018, .038, .023), steel, STEEL)
    mesh.add_prism((0, .08, .024), .0053, .0041, .0025, 6, steel, DARK)
    along = (-math.pi / 2, 0, 0)
    mesh.add_lathe_rings([(-.124, .006), (-.12, .009), (.043, .005),
                          (.049, .009), (.062, .009)], 6, steel, STEEL,
                         rot_euler=along, offset=(0, 0, .012))
    mesh.add_lathe_rings([(-.115, .0075), (-.111, .012), (-.095, .012),
                          (-.047, .009), (-.036, .011), (-.031, .008)], 8, rubber, DARK,
                         cap_bottom=False, rot_euler=along, offset=(0, 0, .012))
    return save_and_export(mesh.finalize(), mesh.name)


def build_prop_eye_chart():
    """Wall-mounted Snellen light box with a switch and vented lower rail. 80–220 tris."""
    reset_scene()
    mesh = MeshBuilder("prop_eye_chart")
    frame = mesh.mat("EyeChartFrameMat")
    poster = mesh.mat("EyeChartPosterMat", "eye_chart_snellen.png", roughness=.95)
    bracket = mesh.mat("EyeChartBracketMat", metallic=.41, roughness=.62)

    # The chart origin sits 6 cm from the back wall. A deep cleat meets the wall.
    mesh.add_box((0, .042, .38), (.34, .036, .438), bracket, STEEL)
    _panel(mesh, (0, -.003, .352), (.51, .704, .06), .037, frame, TEAL, FRONT, .012)
    _panel(mesh, (0, -.034, .366), (.47, .614, .013), .017, frame, CREAM, FRONT)
    mesh.add_box((0, -.041, .366), (.454, .011, .597), poster, swatch=CREAM,
                 front_face_uv_rect=(0, 0, 1, 1))

    mesh.add_box((0, -.039, .674), (.45, .042, .024), frame, TEAL)
    mesh.add_box((0, -.051, .658), (.405, .014, .011), frame, WHITE)
    mesh.add_box((.168, -.037, .035), (.064, .021, .031), frame, DARK)
    mesh.add_box((.168, -.048, .035), (.042, .012, .022), frame, RED, (0, -.16, 0))
    for x in (-.20, -.18, -.16, -.14, -.12, -.10, -.08, -.06):
        _print(mesh, frame, DARK, [(x, -.034, .026), (x + .01, -.034, .026),
                                   (x + .01, -.034, .046), (x, -.034, .046)])
    for x in (-.242, .242):
        mesh.add_prism((x, -.033, .36), .006, .006, .006, 6, bracket, STEEL,
                       rot_euler=FRONT)
    return save_and_export(mesh.finalize(), mesh.name)


CLINIC_BUILDERS = [
    ("clinic_sign_vance", build_clinic_sign_vance),
    ("clinic_exam_table", build_clinic_exam_table),
    ("clinic_med_cabinet", build_clinic_med_cabinet),
    ("prop_clipboard_rx", build_prop_clipboard_rx),
    ("prop_reflex_hammer", build_prop_reflex_hammer),
    ("prop_eye_chart", build_prop_eye_chart),
]
