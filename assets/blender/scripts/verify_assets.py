"""
Automated Blender 5.3.1 verification suite for the Schedule 2 assets.
Inspects EVERY .blend file AND re-imports/inspects EVERY .fbx file.
Run via:
  blender -b --factory-startup --python assets/blender/scripts/verify_assets.py
"""

import math
import os
import sys
sys.dont_write_bytecode = True
import bpy
from mathutils import Vector

SCRIPTS_DIR = os.path.dirname(os.path.abspath(__file__))
BLENDER_DIR = os.path.dirname(SCRIPTS_DIR)
ASSETS_DIR = os.path.dirname(BLENDER_DIR)
TEXTURES_DIR = os.path.join(ASSETS_DIR, "textures")
MODELS_DIR = os.path.join(BLENDER_DIR, "models")
EXPORTS_DIR = os.path.join(BLENDER_DIR, "exports")
sys.path.insert(0, SCRIPTS_DIR)
from gen_bunker import FLIGHT_RAIL, RISE, STAIR_CENTRE, STAIR_OPENING, STAIR_STEPS

# Exact individual triangle budgets from SPEC.md & ART_STYLE_GUIDE.md
ASSET_SPECS = {
    "arcade_uzi": {"min_tris": 1700, "max_tris": 3600, "expected_textures": {"arcade_palette.png"}},
    "arcade_rpg": {"min_tris": 1700, "max_tris": 3600, "expected_textures": {"arcade_palette.png"}},
    "opioid_codeine_bottle": {"min_tris": 200, "max_tris": 380, "expected_textures": {"schedule2_palette.png", "label_codeine.png"}},
    "opioid_percs_bottle": {"min_tris": 180, "max_tris": 340, "expected_textures": {"schedule2_palette.png", "label_percs.png"}},
    "perc_pill": {"min_tris": 20, "max_tris": 60, "expected_textures": {"schedule2_palette.png"}},
    "opioid_morphine_vial": {"min_tris": 160, "max_tris": 280, "expected_textures": {"schedule2_palette.png", "label_morphine.png"}},
    "syringe_prop": {"min_tris": 100, "max_tris": 170, "expected_textures": {"schedule2_palette.png"}},
    "opioid_heroin_bag": {"min_tris": 60, "max_tris": 140, "expected_textures": {"schedule2_palette.png"}},
    "heroin_brick": {"min_tris": 60, "max_tris": 160, "expected_textures": {"schedule2_palette.png"}},
    "opioid_fentanyl_vial": {"min_tris": 140, "max_tris": 240, "expected_textures": {"schedule2_palette.png", "label_fentanyl.png"}},
    "fent_pack": {"min_tris": 100, "max_tris": 180, "expected_textures": {"schedule2_palette.png", "label_fentanyl.png"}},
    "clinic_sign_vance": {"min_tris": 150, "max_tris": 300, "expected_textures": {"schedule2_palette.png", "sign_vance_clinic.png"}},
    "clinic_storefront_shell": {"min_tris": 1600, "max_tris": 2200, "expected_textures": {"schedule2_palette.png", "sign_vance_clinic.png"}},
    "clinic_exam_table": {"min_tris": 350, "max_tris": 600, "expected_textures": {"schedule2_palette.png"}},
    "clinic_med_cabinet": {"min_tris": 250, "max_tris": 450, "expected_textures": {"schedule2_palette.png"}},
    "prop_clipboard_rx": {"min_tris": 80, "max_tris": 220, "expected_textures": {"schedule2_palette.png", "label_percs.png"}},
    "prop_reflex_hammer": {"min_tris": 80, "max_tris": 220, "expected_textures": {"schedule2_palette.png"}},
    "prop_eye_chart": {"min_tris": 80, "max_tris": 220, "expected_textures": {"schedule2_palette.png", "eye_chart_snellen.png"}},
    "poppy_seed": {"min_tris": 45, "max_tris": 75, "expected_textures": {"schedule2_palette.png", "label_poppy_seed.png"}},
    "poppy_earlybird_seed": {"min_tris": 45, "max_tris": 75, "expected_textures": {"schedule2_palette.png", "label_poppy_earlybird_seed.png"}},
    "poppy_longbloom_seed": {"min_tris": 45, "max_tris": 75, "expected_textures": {"schedule2_palette.png", "label_poppy_longbloom_seed.png"}},
    "pharmaceutical_cut": {"min_tris": 190, "max_tris": 260, "expected_textures": {"schedule2_palette.png", "label_pharmaceutical_cut.png"}},
    "lsd_blotter": {"min_tris": 20, "max_tris": 45, "expected_textures": {"schedule2_palette.png", "label_lsd_blotter.png"}},
    "two_cb": {"min_tris": 140, "max_tris": 175, "expected_textures": {"schedule2_palette.png", "label_two_cb.png"}},
    "ecstasy": {"min_tris": 45, "max_tris": 80, "expected_textures": {"schedule2_palette.png", "label_ecstasy.png"}},
    "mdma": {"min_tris": 50, "max_tris": 85, "expected_textures": {"schedule2_palette.png", "label_mdma.png"}},
    "pulse_base": {"min_tris": 50, "max_tris": 85, "expected_textures": {"schedule2_palette.png", "label_pulse_base.png"}},
    "cooling_blend": {"min_tris": 50, "max_tris": 85, "expected_textures": {"schedule2_palette.png", "label_cooling_blend.png"}},
    "blotter_cartridge": {"min_tris": 50, "max_tris": 85, "expected_textures": {"schedule2_palette.png", "label_blotter_cartridge.png"}},
    "blotter_station": {"min_tris": 400, "max_tris": 520, "expected_textures": {"schedule2_palette.png", "label_blotter_station.png"}},
    "pill_press": {"min_tris": 360, "max_tris": 480, "expected_textures": {"schedule2_palette.png", "label_pill_press.png"}},
    "bunker_headhouse": {"min_tris": 340, "max_tris": 470, "expected_textures": {"schedule2_palette.png", "label_bunker_site.png", "label_bunker_concrete.png"}},
    # BunkerSigns now creates the editable room and stair signs in game.
    "bunker_interior": {"min_tris": 4000, "max_tris": 5200, "expected_textures": {"schedule2_palette.png", "label_bunker_concrete.png", "label_bunker_receiving_floor.png", "label_bunker_lab_floor.png", "label_bunker_utility_floor.png"}},
    "bunker_fitout": {"min_tris": 2850, "max_tris": 3500, "expected_textures": {"schedule2_palette.png", "label_bunker_concrete.png"}},
    "bunker_lift_car": {"min_tris": 220, "max_tris": 290, "expected_textures": {"schedule2_palette.png"}},
    "bunker_lift_gate": {"min_tris": 210, "max_tris": 280, "expected_textures": {"schedule2_palette.png"}},
    "bunker_lift_panel": {"min_tris": 24, "max_tris": 48, "expected_textures": {"schedule2_palette.png", "label_bunker_lift_panel.png"}},
}

COMBINED_BUDGETS = [
    ("opioid_percs_bottle", "perc_pill", 220, 400),
    ("opioid_morphine_vial", "syringe_prop", 260, 450),
    ("opioid_heroin_bag", "heroin_brick", 120, 300),
    ("opioid_fentanyl_vial", "fent_pack", 240, 420),
]

# Designated non-matte materials (metallic caps/needles/hasps/frames or glass/translucent containers)
DESIGNATED_SPECULAR_OR_METAL_KEYWORDS = (
    "glass",
    "cup",
    "percsbottle",
    "barrel",
    "crimp",
    "needle",
    "steel",
    "conduit",
    "padlock",
    "clip",
    "bracket",
)


def is_designated_metal_or_glass(mat_name):
    low = mat_name.lower()
    return any(k in low for k in DESIGNATED_SPECULAR_OR_METAL_KEYWORDS)


def first_hit(obj, start, end):
    """Trace a world-space segment, including FBX axis and scale transforms."""
    inverse = obj.matrix_world.inverted()
    origin = inverse @ start
    segment = inverse @ end - origin
    hit, point, _, _ = obj.ray_cast(origin, segment.normalized(), distance=segment.length)
    return obj.matrix_world @ point if hit else None


def inspect_stairs(obj):
    # MeshBuilder grounds the shell at the bottom of the 24 cm base slab.
    # Check the walking lanes and the tread edges just inside each handrail.
    # The widest native profile has a one metre radius.
    if FLIGHT_RAIL - .042 <= 1.0:
        yield "bunker_interior: the flight is too narrow for the wide navigation profile"
    lane = FLIGHT_RAIL - .32
    edge = FLIGHT_RAIL - .075
    up = Vector((0, 0, 1))
    for level, direction in ((0, 1), (1, -1)):
        start, end = STAIR_OPENING[::direction]
        for step in range(STAIR_STEPS):
            z = .24 + RISE * (level + (step + 1) / STAIR_STEPS)
            for offset in (-edge, -lane, 0, lane, edge):
                for fraction in (.05, .50, .95):
                    y = start + (end - start) * (step + fraction) / STAIR_STEPS
                    point = Vector((direction * STAIR_CENTRE + offset, y, z))
                    found = first_hit(obj, point + up * 2.18, point - up * .02)
                    if found is None or abs(found.z - z) > .0002:
                        yield (f"bunker_interior: blocked or missing tread on flight {level + 1}, "
                               f"step {step + 1} at {point}, first hit {found}")
                        break


def inspect_print(obj, textures):
    """Check print winding and visibility from the authored front or top view."""
    mesh = obj.data
    matrix = obj.matrix_world
    normals = matrix.to_3x3().inverted().transposed()
    uv = mesh.uv_layers[0].data
    for tri in mesh.loop_triangles:
        texture = textures.get(tri.material_index)
        if not texture:
            continue
        a, b, c = (uv[i].uv for i in tri.loops)
        area = (b - a).cross(c - a)
        if area <= 0:
            yield f"{obj.name}: mirrored or degenerate print on {texture}, triangle {tri.index}"
            continue
        if area < .014:
            continue  # Narrow unprinted margins can wrap around a curved container.
        normal = (normals @ tri.normal).normalized()
        top = normal.z > .94
        if not top and normal.y >= -.19:
            continue
        p, q, r = (matrix @ mesh.vertices[i].co for i in tri.vertices)
        right = (q - p) * (c.y - a.y) - (r - p) * (b.y - a.y)
        up = (r - p) * (b.x - a.x) - (q - p) * (c.x - a.x)
        if right.x <= 0 or (up.y if top else up.z) <= 0:
            yield f"{obj.name}: rotated print on {texture}, triangle {tri.index}"
        centre = (p + q + r) / 3
        view = Vector((0, 0, 1)) if top else Vector((0, -1, 0))
        found = first_hit(obj, centre + view * 3, centre - view * .005)
        if found is None or (found - centre).length > .0002:
            yield f"{obj.name}: obscured print on {texture}, triangle {tri.index}"


def inspect_scene_meshes(asset_name, spec, check_material_pbr=True):
    errors = []
    mesh_objs = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    if not mesh_objs:
        return 0, (0.0, 0.0, 0.0), [f"{asset_name}: no MESH objects in scene"]

    total_tris = 0
    found_textures = set()
    min_pt = [float("inf"), float("inf"), float("inf")]
    max_pt = [float("-inf"), float("-inf"), float("-inf")]

    for obj in mesh_objs:
        mesh = obj.data
        mesh.calc_loop_triangles()
        total_tris += len(mesh.loop_triangles)

        # Verify flat shading on all polygons
        smooth_polys = [p.index for p in mesh.polygons if p.use_smooth]
        if smooth_polys:
            errors.append(f"{asset_name} ({obj.name}): {len(smooth_polys)} polygons have use_smooth=True")

        # Verify UV layer exists and has valid, non-degenerate UV coordinates
        if len(mesh.uv_layers) == 0:
            errors.append(f"{asset_name} ({obj.name}): missing UV layer")
        else:
            uv_data = mesh.uv_layers[0].data
            nonzero_uv_polys = 0
            for poly in mesh.polygons:
                uvs = [uv_data[li].uv for li in poly.loop_indices]
                for uv in uvs:
                    if math.isnan(uv.x) or math.isnan(uv.y) or math.isinf(uv.x) or math.isinf(uv.y):
                        errors.append(f"{asset_name} ({obj.name}): NaN/Inf UV coordinate")
                        break
                us = [u.x for u in uvs]
                vs = [u.y for u in uvs]
                if (max(us) - min(us)) > 1e-6 and (max(vs) - min(vs)) > 1e-6:
                    nonzero_uv_polys += 1
            if nonzero_uv_polys == 0:
                errors.append(f"{asset_name} ({obj.name}): all polygon UVs are degenerate (zero area)")

        # World-space bounding box
        for corner in obj.bound_box:
            wc = obj.matrix_world @ Vector(corner)
            for axis in range(3):
                min_pt[axis] = min(min_pt[axis], float(wc[axis]))
                max_pt[axis] = max(max_pt[axis], float(wc[axis]))

        # Material & texture checks
        if len(mesh.materials) == 0:
            errors.append(f"{asset_name} ({obj.name}): no materials assigned")
        prints = {}
        for slot, mat in enumerate(mesh.materials):
            if mat is None:
                errors.append(f"{asset_name} ({obj.name}): None material slot")
                continue
            nt = getattr(mat, "node_tree", None)
            if nt is None:
                errors.append(f"{asset_name} ({mat.name}): missing node_tree")
                continue
            bsdf = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
            if bsdf is None:
                errors.append(f"{asset_name} ({mat.name}): missing Principled BSDF")
            elif check_material_pbr:
                metallic = float(bsdf.inputs["Metallic"].default_value)
                roughness = float(bsdf.inputs["Roughness"].default_value)
                if not is_designated_metal_or_glass(mat.name):
                    if abs(metallic) > 1e-4:
                        errors.append(f"{asset_name} ({mat.name}): matte material has Metallic={metallic}")
                    if not (0.85 <= roughness <= 1.0):
                        errors.append(f"{asset_name} ({mat.name}): matte material has Roughness={roughness} outside [0.85, 1.0]")

            tex_nodes = [n for n in nt.nodes if n.type == "TEX_IMAGE"]
            if not tex_nodes:
                errors.append(f"{asset_name} ({mat.name}): no Image Texture node linked")
            for tn in tex_nodes:
                if tn.image is None:
                    errors.append(f"{asset_name} ({mat.name}): Image Texture has no image")
                    continue
                img_path = os.path.abspath(bpy.path.abspath(tn.image.filepath))
                base_name = os.path.basename(img_path)
                found_textures.add(base_name)
                if base_name not in ("schedule2_palette.png", "arcade_palette.png") and not base_name.endswith(("_floor.png", "_concrete.png")):
                    prints[slot] = base_name
                expected_disk = os.path.join(TEXTURES_DIR, base_name)
                if not os.path.isfile(img_path):
                    errors.append(f"{asset_name} ({mat.name}): linked texture missing on disk: {img_path}")
                elif os.path.realpath(img_path) != os.path.realpath(expected_disk):
                    errors.append(f"{asset_name} ({mat.name}): texture outside assets/textures: {img_path}")
        if prints and mesh.uv_layers:
            errors.extend(inspect_print(obj, prints))
        if asset_name == "bunker_interior":
            errors.extend(inspect_stairs(obj))

    dims = tuple(round(max_pt[i] - min_pt[i], 4) for i in range(3))
    if any(d <= 1e-5 for d in dims):
        errors.append(f"{asset_name}: zero bounding box dimension dims={dims}")

    if not (spec["min_tris"] <= total_tris <= spec["max_tris"]):
        errors.append(
            f"{asset_name}: triangle count {total_tris} outside budget [{spec['min_tris']}, {spec['max_tris']}]"
        )

    missing_tex = spec["expected_textures"] - found_textures
    if missing_tex:
        errors.append(f"{asset_name}: missing expected texture link(s) {sorted(missing_tex)} (found {sorted(found_textures)})")

    return total_tris, dims, errors


def main():
    all_errors = []
    blend_tris = {}
    blend_dims = {}
    for directory, suffix in [(MODELS_DIR, ".blend"), (EXPORTS_DIR, ".fbx")]:
        for filename in os.listdir(directory):
            stem, extension = os.path.splitext(filename)
            if extension == suffix and stem not in ASSET_SPECS:
                all_errors.append(f"{filename}: missing verification spec")

    print("=== Verifying .blend source files ===")
    for name, spec in ASSET_SPECS.items():
        blend_path = os.path.join(MODELS_DIR, f"{name}.blend")
        if not os.path.isfile(blend_path):
            all_errors.append(f"{name}: missing .blend file at {blend_path}")
            continue
        bpy.ops.wm.open_mainfile(filepath=blend_path)
        tris, dims, errs = inspect_scene_meshes(name, spec, check_material_pbr=True)
        blend_tris[name] = tris
        blend_dims[name] = dims
        all_errors.extend(errs)
        status = "PASS" if not errs else "FAIL"
        print(f"  [BLEND {status}] {name:<24} tris={tris:>4} [{spec['min_tris']}..{spec['max_tris']}]  dims={dims}")

    print("=== Verifying combined pair triangle budgets ===")
    for a, b, cmin, cmax in COMBINED_BUDGETS:
        comb = blend_tris.get(a, 0) + blend_tris.get(b, 0)
        ok = cmin <= comb <= cmax
        if not ok:
            all_errors.append(f"Combined {a} + {b} = {comb} tris outside [{cmin}, {cmax}]")
        print(f"  [{'PASS' if ok else 'FAIL'}] {a} + {b} = {comb} tris [{cmin}..{cmax}]")

    print("=== Verifying re-imported .fbx exports ===")
    for name, spec in ASSET_SPECS.items():
        fbx_path = os.path.join(EXPORTS_DIR, f"{name}.fbx")
        if not os.path.isfile(fbx_path):
            all_errors.append(f"{name}: missing .fbx file at {fbx_path}")
            continue
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.fbx(filepath=fbx_path)
        # Note: FBX import can map Specular/Roughness via FBX importer defaults, so check tris, flat normals, UVs, bounds, and texture links
        tris, dims, errs = inspect_scene_meshes(name, spec, check_material_pbr=False)
        if name in blend_tris and tris != blend_tris[name]:
            errs.append(f"{name}: FBX tri count {tris} != BLEND tri count {blend_tris[name]}")
        if name in blend_dims and any(abs(a - b) > .0002 for a, b in zip(dims, blend_dims[name])):
            errs.append(f"{name}: FBX dimensions {dims} != BLEND dimensions {blend_dims[name]}")
        all_errors.extend(errs)
        status = "PASS" if not errs else "FAIL"
        print(f"  [FBX   {status}] {name:<24} tris={tris:>4}  dims={dims}")

    if all_errors:
        print("\n=== VERIFICATION FAILED ===")
        for e in all_errors:
            print("  ERROR:", e)
        sys.exit(1)

    print(f"\n=== ALL {len(ASSET_SPECS)} ASSETS PASSED (.blend + .fbx + budgets + flat normals + UVs + textures + labels + stairs) ===")


if __name__ == "__main__":
    main()
