"""Build the loose Unpressed MDMA item and render its inventory icon.

blender --background --factory-startup -t 2 --python-exit-code 1 -P assets/blender/scripts/gen_mdma_rock.py
The same flat faces, coordinates and palette go into Blender and the embedded S2M.
The existing pouch in the Unity bundle is still used by the press-only mix.
"""
import random
import struct
from pathlib import Path

import bmesh
import bpy
from mathutils import Vector

OUT = Path(__file__).resolve().parents[3] / "src/Schedule2/Resources/Lab"
NAME = "mdma_rock"
# Honeyed fractures under a chalky surface. Cooler greys mark the broken edges.
PALETTE = (
    "8e5b41", "a86b49", "bd8054", "c9956e", "dba473", "e2b385",
    "e5c19a", "f0c78c", "eccbab", "f4d9af", "f5dfc6", "f7e8d4",
    "fff0d6", "fff7ed", "d4c1ba", "ede0da",
)
rng = random.Random(129)
points, triangles = [], []


def shard(coords, tone=0, bevel=.63):
    """Intersecting cleaved pieces share one mesh, one material and one game collider."""
    bm = bmesh.new()
    verts = [bm.verts.new(p) for p in coords]
    bmesh.ops.convex_hull(bm, input=verts, use_existing_faces=False)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    bmesh.ops.dissolve_limit(bm, angle_limit=.11, verts=list(bm.verts), edges=list(bm.edges))
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.normal_update()
    for face in bm.faces:
        h = face.calc_center_median().z
        grade = round(4.2 + h * .128 + face.normal.z * 2.7) + rng.randint(-2, 2) + tone
        face.material_index = min(12, max(0, grade))
    # Thin cut edges catch light even at a small icon size.
    edges = [e for e in bm.edges if e.calc_face_angle() > .48]
    if bevel and edges:
        cut = bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=1,
                              clamp_overlap=True, affect='EDGES')
        bm.normal_update()
        for face in cut['faces']:
            face.material_index = rng.choice((10, 11, 12, 13, 15) if face.normal.z > -.23 else (2, 5, 6, 14))
    bmesh.ops.triangulate(bm, faces=list(bm.faces))
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.verts.index_update()
    start = len(points)
    assert all(e.is_manifold for e in bm.edges)
    points.extend(tuple(v.co * .001) for v in bm.verts)
    for f in bm.faces:
        assert f.calc_area() > 1e-6
        triangles.append((tuple(start + v.index for v in f.verts), f.material_index))
    bm.free()


# Asymmetric, squat silhouette. A cleft on the right exposes the caramel interior.
shard([(-18,-8,0), (-4,-14,0), (12,-7,0), (13,8,0), (-12,13,0),
       (-25,-4,9), (-17,-16,8), (1,-15,6), (13,-11,12), (15,10,14),
       (-21,9,17), (-11,17,20), (6,15,27), (11,7,31), (4,-7,29),
       (-17,-10,18), (-13,2,26), (-5,0,29)], bevel=.9)
shard([(6,-13,1), (17,-11,1), (23,3,3), (13,13,6), (6,6,4),
       (8,-12,12), (15,-10,16), (25,-2,12), (22,8,16),
       (15,10,22), (9,4,23), (10,-5,18)], tone=-1, bevel=.65)
shard([(-14,-14,4), (-6,-18,5), (6,-15,2), (8,-12,8), (1,-13,12),
       (-7,-16,14), (-14,-13,9), (-5,-10,10)], tone=2, bevel=.45)
shard([(-13,-8,21), (-6,-12,19), (2,-9,21), (-2,-6,26), (-9,-2,27),
       (-6,-6,27), (-11,-8,25)], tone=2, bevel=.32)
shard([(11,-9,9), (18,-11,7), (22,-6,7), (16,-10,11), (15,-7,15),
       (12,-8,13)], tone=3, bevel=.25)


def export():
    # Check the maximum span in any orientation and the convex collision budget.
    # The display mesh has more triangles than the hull used for station physics.
    span = max((Vector(a)-Vector(b)).length for a in points for b in points)
    assert span < .052 and max(p[2] for p in points) < .0315
    hull = bmesh.new()
    bmesh.ops.convex_hull(hull, input=[hull.verts.new(p) for p in points], use_existing_faces=False)
    bmesh.ops.triangulate(hull, faces=list(hull.faces))
    assert 3 < len(hull.faces) < 255
    print(f"Collision hull: {len(hull.faces)} triangles, maximum span {span*1000:.2f} mm before scaling")
    hull.free()
    OUT.mkdir(parents=True, exist_ok=True)
    with (OUT / (NAME + ".s2m")).open("wb") as out:
        out.write(struct.pack("<4sHHB", b"S2M1", len(points), len(triangles), len(PALETTE)))
        for color in PALETTE:
            out.write(bytes.fromhex(color))
        for x, y, z in points:
            out.write(struct.pack("<fff", x, z, y))
        for (a, b, c), tint in triangles:
            out.write(struct.pack("<HHHB", a, c, b, tint))
    print(f"{NAME}: {len(points)} points and {len(triangles)} faces")


def render():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    mesh = bpy.data.meshes.new(NAME)
    mesh.from_pydata([tuple(Vector(p)*20) for p in points], [], [f for f, _ in triangles])
    obj = bpy.data.objects.new(NAME, mesh)
    scene.collection.objects.link(obj)
    for tint in PALETTE:
        mat = bpy.data.materials.new(tint)
        rgb = [((c/255 + .055) / 1.055) ** 2.4 for c in bytes.fromhex(tint)]
        if not mat.node_tree:
            mat.use_nodes = True
        surface = mat.node_tree.nodes.get("Principled BSDF")
        surface.inputs["Base Color"].default_value = (*rgb, 1)
        surface.inputs["Roughness"].default_value = .58
        mesh.materials.append(mat)
    for face, (_, index) in zip(mesh.polygons, triangles):
        face.material_index = index
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 80
    scene.cycles.max_bounces = 3
    scene.cycles.use_denoising = False
    scene.render.resolution_x = scene.render.resolution_y = 320
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGBA'
    scene.render.image_settings.color_depth = '8'
    scene.view_settings.view_transform = 'Standard'
    scene.world = bpy.data.worlds.new("Sky")
    scene.world.color = (.28, .32, .40)
    center = Vector((0, 0, .29))
    for at, power, color in [((-2,-2,3.4), 130, (1,.93,.82)),
                             ((2,-1,.9), 30, (.72,.81,1)), ((.6,2,2.3), 70, (1,.90,.72))]:
        bpy.ops.object.light_add(type='AREA', location=at)
        lamp = bpy.context.object
        lamp.rotation_euler = (center - lamp.location).to_track_quat('-Z', 'Y').to_euler()
        lamp.data.energy, lamp.data.color, lamp.data.size = power, color, 2.1
    bpy.ops.object.camera_add(location=(1.55,-4.1,2.75))
    cam = scene.camera = bpy.context.object
    cam.data.type = 'ORTHO'
    cam.rotation_euler = (center - cam.location).to_track_quat('-Z', 'Y').to_euler()
    bpy.context.view_layer.update()
    coords = [cam.matrix_world.inverted() @ v.co for v in mesh.vertices]
    extents = [(min(p[i] for p in coords), max(p[i] for p in coords)) for i in (0,1)]
    cam.location += cam.rotation_euler.to_matrix() @ Vector([sum(b)/2 for b in extents] + [0])
    cam.data.ortho_scale = 1.13 * max(hi-lo for lo, hi in extents)
    scene.render.filepath = str(OUT / (NAME + ".png"))
    bpy.ops.render.render(write_still=True)


export()
render()
