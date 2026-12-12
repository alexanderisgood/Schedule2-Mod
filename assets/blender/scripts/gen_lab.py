"""Author the lab products and two freestanding low-poly workstations."""

from math import cos, radians, sin, tau
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))

from mathutils import Vector

from common import MeshBuilder, reset_scene
from gen_supplies import add_packet, save_supply


def _extrude(mesh, outline, offset, material, swatch):
    """Extrude an ordered profile, returning both caps followed by the side faces."""
    lower = [mesh.bm.verts.new(point) for point in outline]
    upper = [mesh.bm.verts.new(v.co + Vector(offset)) for v in lower]
    faces = [mesh.bm.faces.new(list(reversed(lower))), mesh.bm.faces.new(upper)]
    for i in range(len(lower)):
        j = (i + 1) % len(lower)
        faces.append(mesh.bm.faces.new((lower[i], lower[j], upper[j], upper[i])))
    mesh._apply_uv_and_mat(faces, material, swatch=swatch)
    return faces


def build_blotter():
    name = "lsd_blotter"
    reset_scene()
    mesh = MeshBuilder(name)
    stock = mesh.mat("Blotter paper")
    print_face = mesh.mat(f"label_{name}", f"label_{name}.png")
    # One missing square shows the grid in silhouette. Preserve the other
    # fifteen motifs at their original aspect ratio, including at the tear.
    outline = [(-1, -1), (.5, -1), (.5, -.5), (1, -.5), (1, 1), (-1, 1)]
    _extrude(mesh, [(x * .047, y * .047, 0) for x, y in outline],
             (0, 0, .005), stock, "heroin_wax")
    surface = _extrude(mesh, [(x * .046, y * .046, .0045) for x, y in outline],
                       (0, 0, .004), stock, "off_white")[1]
    surface.material_index = print_face
    for loop in surface.loops:
        p = loop.vert.co
        loop[mesh.uv_layer].uv = (.5 + p.x / .092, .5 + p.y / .092)
    return save_supply(mesh, name, (.085, -.25, .40), focus=(0, 0, .004), framing=.134)


def build_tablet(name, swatch, pair=False):
    reset_scene()
    mesh = MeshBuilder(name)
    edge = mesh.mat(name + " chalk")
    stamp = mesh.mat(f"label_{name}", f"label_{name}.png")
    # Each lies flat. A small change of angle separates the two impressions.
    placements = [(-.030, -.017, 21), (.030, .017, -12)] if pair else [(0, 0, 0)]
    for x, y, angle in placements:
        if pair:
            rings = [(0, .025), (.004, .031), (.016, .031), (.021, .026)]
            sides = 10
        else:
            rings = [(0, .026), (.004, .032), (.015, .032), (.021, .028), (.022, .025)]
            sides = 8
        faces = mesh.add_lathe_rings(rings, sides, edge, swatch=swatch,
                                     rot_euler=(0, 0, radians(angle)), offset=(x, y, 0))
        mesh._apply_uv_and_mat(faces[:sides], edge, swatch="heroin_wax" if pair else "vinyl_teal")
        if not pair:
            mesh._apply_uv_and_mat(faces[3 * sides:4 * sides], edge, swatch="morphine_glass")

        # Use the unrotated cap coordinates so the stamp turns with the tablet.
        top = faces[-1]
        top.material_index = stamp
        for i, loop in enumerate(top.loops):
            theta = tau * i / sides
            loop[mesh.uv_layer].uv = (.5 + .5 * sin(theta), .5 - .5 * cos(theta))
    return save_supply(mesh, name, (.045, -.18, .29), focus=(0, 0, .011), framing=.143 if pair else .078)


def build_pouch(name="mdma"):
    reset_scene()
    mesh = MeshBuilder(name)
    backing = mesh.mat("Packing foil")
    label = mesh.mat(f"label_{name}", f"label_{name}.png")
    # Vary the gusset, shoulder and crimp, so even a back view identifies the pack.
    if name == "pulse_base":
        profile = [(0, .035, .003), (.007, .041, .007), (.021, .042, .013),
                   (.076, .039, .011), (.098, .033, .004), (.106, .034, .002), (.118, .032, .002)]
        accent = "percs_orange"
    elif name == "cooling_blend":
        profile = [(0, .036, .009), (.006, .042, .013), (.020, .044, .014),
                   (.066, .047, .007), (.081, .048, .003), (.090, .050, .004), (.098, .050, .002)]
        accent = "vinyl_teal"
    else:
        profile = [(0, .043, .002), (.008, .044, .003), (.020, .043, .010),
                   (.078, .043, .012), (.092, .044, .004), (.102, .045, .002), (.112, .042, .002)]
        accent = "brass_gold"
    add_packet(mesh, backing, label, profile, "steel_grey",
               {0: accent, 4: "hazard_black", 5: accent}, .005)
    height = profile[-1][0]
    return save_supply(mesh, name, (.14, -.40, .145), focus=(0, 0, height / 2),
                       framing=max(.119, height * 1.16))


def build_cartridge():
    name = "blotter_cartridge"
    reset_scene()
    mesh = MeshBuilder(name)
    casing = mesh.mat("Enamel housing")
    metal = mesh.mat("Brushed station trim")
    label = mesh.mat(f"label_{name}", f"label_{name}.png")
    # Keyed corners, a contact strip and two contrasting retaining rails.
    outline = [(-.052, -.047), (.052, -.047), (.065, -.034),
               (.065, .047), (-.065, .047), (-.065, -.034)]
    _extrude(mesh, [(x, y, 0) for x, y in outline], (0, 0, .035), casing, "hazard_black")
    mesh.add_box((0, 0, .035), (.102, .078, .003), label, swatch="vinyl_teal", top_face_uv_rect=(0, 0, 1, 1))
    mesh.add_box((0, -.047, .016), (.088, .011, .013), metal, swatch="brass_gold")
    mesh.add_box((0, .047, .018), (.106, .009, .020), metal, swatch="steel_grey")
    for x in (-.058, .058):
        mesh.add_box((x, .005, .036), (.010, .076, .008), casing, swatch="vinyl_teal")
    return save_supply(mesh, name, (.11, -.23, .32), focus=(0, 0, .019), framing=.166)


def _stand(mesh, frame, top, steel, paint, colour):
    """Welded bench with splayed legs and steel feet."""
    width, depth = frame
    corners = ((-.044, -.044), (.044, -.044), (.044, .044), (-.044, .044))
    for x in (-width, width):
        for y in (-depth, depth):
            mesh.add_quad_prism([(x + u, y + v, .042) for u, v in corners],
                                [(.95 * x + u, .90 * y + v, .86) for u, v in corners],
                                steel, swatch="hazard_black")
            mesh.add_box((x, y, .033), (.116, .116, .066), steel, swatch="steel_grey")
    mesh.add_box((0, 0, .24), (width * 2, depth * 2, .054), steel, swatch="steel_grey")
    lower, upper = .815, top - .045
    mesh.add_box((0, 0, (lower + upper) / 2), (2 * width + .125, 2 * depth + .125, upper - lower),
                 paint, swatch=colour)
    mesh.add_box((0, 0, top - .024), (2 * width + .18, 2 * depth + .17, .048),
                 steel, swatch="steel_grey")


def build_blotter_station():
    name = "blotter_station"
    reset_scene()
    mesh = MeshBuilder(name)
    painted = mesh.mat("Enamel housing")
    metal = mesh.mat("Brushed station trim")
    plate = mesh.mat(f"label_{name}", f"label_{name}.png")
    casing = "vinyl_teal"
    _stand(mesh, (.56, .29), .994, metal, painted, casing)
    mesh.add_box((-.25, -.355, .880), (.345, .012, .108), plate, swatch="hazard_black",
                 front_face_uv_rect=(0, 0, 1, 1))
    mesh.add_box((.330, -.356, .892), (.40, .015, .095), metal, swatch="hazard_black")
    for x, colour in [(.225, "fent_yellow"), (.315, "perc_blue"), (.432, "medical_red")]:
        mesh.add_box((x, -.368, .893), (.060, .025, .046), painted, swatch=colour)

    # Sloping printer hood, dark inspection glass and a stripe of reflected light.
    hood = [(-.244, .990), (.302, .990), (.302, 1.337), (.228, 1.404),
            (-.081, 1.404), (-.237, 1.277), (-.237, 1.13), (-.177, 1.09), (-.244, 1.063)]
    _extrude(mesh, [(-.61, y, z) for y, z in hood], (.72, 0, 0), painted, casing)
    slope = (radians(39), 0, 0)
    mesh.add_box((-.25, -.159, 1.341), (.602, .165, .023), metal, swatch="hazard_black", rot_euler=slope)
    mesh.add_box((-.25, -.167, 1.352), (.544, .110, .012), painted, swatch="perc_blue", rot_euler=slope)
    mesh.add_box((-.25, -.150, 1.376), (.542, .019, .006), painted, swatch="morphine_glass", rot_euler=slope)
    for z in (1.16, 1.21):
        mesh.add_box((.111, .096, z), (.012, .240, .024), metal, swatch="hazard_black")
        mesh.add_box((-.25, .303, z), (.512, .012, .024), metal, swatch="hazard_black")

    # The raised paper guide and the page in the front slot read even in profile.
    guide = (radians(-19), 0, 0)
    mesh.add_box((-.25, .184, 1.454), (.536, .039, .205), metal, swatch="hazard_black", rot_euler=guide)
    mesh.add_box((-.25, .171, 1.484), (.443, .015, .187), painted, swatch="off_white", rot_euler=guide)
    mesh.add_box((-.25, -.236, 1.193), (.570, .038, .114), metal, swatch="hazard_black")
    mesh.add_box((-.25, -.304, 1.168), (.444, .133, .017), painted, swatch="off_white",
                 rot_euler=(radians(14), 0, 0))
    mesh.add_box((-.25, -.336, 1.170), (.389, .023, .007), painted, swatch=casing,
                 rot_euler=(radians(14), 0, 0))

    # A rail-edged tray and one large contrasting, faceted canister.
    mesh.add_box((.384, -.095, 1.015), (.406, .439, .051), metal, swatch="hazard_black")
    for x in (.198, .57):
        mesh.add_box((x, -.097, 1.053), (.032, .427, .056), painted, swatch=casing)
    for y in (-.232, -.103, .026):
        mesh.add_box((.384, y, 1.042), (.328, .031, .018), metal, swatch="steel_grey")
    canister = mesh.add_lathe_rings([(.990, .099), (1.027, .112), (1.265, .112),
                                     (1.304, .082), (1.359, .082)], 8, painted,
                                    swatch="morphine_glass", offset=(.384, .241, 0))
    mesh._apply_uv_and_mat(canister[:8], metal, swatch="hazard_black")
    mesh._apply_uv_and_mat(canister[24:32], painted, swatch="brass_gold")
    mesh._apply_uv_and_mat([canister[-1]], metal, swatch="hazard_black")
    return save_supply(mesh, name, (1.68, -3.85, 2.62), focus=(0, 0, .760), framing=2.03)


def build_press():
    name = "pill_press"
    reset_scene()
    mesh = MeshBuilder(name)
    enamel = mesh.mat("Press Cast Enamel")
    steel = mesh.mat("Press Tool Steel")
    plate = mesh.mat(f"label_{name}", f"label_{name}.png")
    casing = "percs_orange"
    _stand(mesh, (.55, .28), .963, steel, enamel, casing)
    mesh.add_box((0, -.344, .864), (.366, .040, .041), steel, swatch="hazard_black")

    # Chamfered cast frame with a deeper opening to keep the steelwork visible.
    profile = [(-.24, .958), (.284, .958), (.284, 1.56), (.218, 1.642),
               (-.14, 1.642), (-.246, 1.577), (-.246, 1.451), (.039, 1.451),
               (.101, 1.389), (.101, 1.117), (.040, 1.056), (-.198, 1.056), (-.24, 1.016)]
    _extrude(mesh, [(-.403, y, z) for y, z in profile], (.504, 0, 0), enamel, casing)
    mesh.add_box((-.151, -.249, 1.514), (.426, .014, .103), plate,
                 swatch="hazard_black", front_face_uv_rect=(0, 0, 1, 1))

    # The stepped wheel is visible over the controls from the service side.
    wheel = mesh.add_lathe_rings([(.091, .193), (.147, .193), (.162, .17), (.162, .068), (.201, .053)],
                                 8, steel, swatch="hazard_black", offset=(0, .079, 1.431),
                                 rot_euler=(0, radians(90), 0))
    mesh._apply_uv_and_mat(wheel[8:16], steel, swatch="steel_grey")
    mesh._apply_uv_and_mat(wheel[24:32], enamel, swatch=casing)
    mesh._apply_uv_and_mat([wheel[-1]], steel, swatch="brass_gold")
    mesh.add_prism((.212, .021, 1.312), .027, .034, .107, 6, steel,
                   swatch="steel_grey", rot_euler=(0, radians(90), 0))

    axis = (-.151, -.118, 0)
    ram = mesh.add_lathe_rings([(1.264, .05), (1.4, .05), (1.416, .087), (1.457, .087)],
                               6, steel, swatch="steel_grey", offset=axis)
    mesh._apply_uv_and_mat(ram[6:18], steel, swatch="hazard_black")
    die = mesh.add_lathe_rings([(1.048, .115), (1.106, .115), (1.127, .092)],
                               6, steel, swatch="steel_grey", offset=axis)
    mesh._apply_uv_and_mat([die[-1]], steel, swatch="hazard_black")
    mesh.add_box((-.151, -.292, .977), (.257, .144, .036), steel, swatch="hazard_black")
    for x in (-.266, -.036):
        mesh.add_box((x, -.293, .998), (.026, .142, .046), steel, swatch="steel_grey")

    # Angled control pod with an inset display and two chunky rocker switches.
    console = [(-.198, .960), (.131, .960), (.131, 1.177), (-.095, 1.177), (-.198, 1.074)]
    _extrude(mesh, [(.227, y, z) for y, z in console], (.305, 0, 0), steel, "hazard_black")
    tilt = (radians(45), 0, 0)
    mesh.add_box((.38, -.150, 1.130), (.274, .132, .019), steel, swatch="steel_grey", rot_euler=tilt)
    mesh.add_box((.38, -.135, 1.163), (.224, .035, .014), enamel, swatch="perc_blue", rot_euler=tilt)
    for x, colour in [(.326, "vinyl_teal"), (.435, "medical_red")]:
        mesh.add_box((x, -.183, 1.121), (.068, .044, .029), enamel, swatch=colour, rot_euler=tilt)
    return save_supply(mesh, name, (2.95, -4.1, 2.42), focus=(0, 0, .781), framing=2.025)


LAB_BUILDERS = [
    ("lsd_blotter", build_blotter),
    ("two_cb", lambda: build_tablet("two_cb", "off_white", pair=True)),
    ("ecstasy", lambda: build_tablet("ecstasy", "perc_blue")),
    ("mdma", build_pouch),
    ("pulse_base", lambda: build_pouch("pulse_base")),
    ("cooling_blend", lambda: build_pouch("cooling_blend")),
    ("blotter_cartridge", build_cartridge),
    ("blotter_station", build_blotter_station),
    ("pill_press", build_press),
]


if __name__ == "__main__":
    for name, build in LAB_BUILDERS:
        _, _, triangles, dimensions = build()
        print(f"{name}: {triangles} triangles, {dimensions}")
