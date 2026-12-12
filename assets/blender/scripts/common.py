"""
Shared Blender 5.3.1 bmesh, UV, material, and FBX export utilities for Schedule 2.
All generated meshes use Shade Flat (poly.use_smooth = False), matte PBR
Principled BSDF materials (except designated metal/glass accents), and
crisp Nearest/Closest image textures from assets/textures/*.png.
"""

import math
import os
import bmesh
import bpy
from mathutils import Matrix, Vector

SCRIPTS_DIR = os.path.dirname(os.path.abspath(__file__))
BLENDER_DIR = os.path.dirname(SCRIPTS_DIR)
ASSETS_DIR = os.path.dirname(BLENDER_DIR)
TEXTURES_DIR = os.path.join(ASSETS_DIR, "textures")
MODELS_DIR = os.path.join(BLENDER_DIR, "models")
EXPORTS_DIR = os.path.join(BLENDER_DIR, "exports")

# Swatch index -> (u_center, v_center) on 4x4 schedule2_palette.png
# PNG top row (y=0..63) maps to Blender UV v in [0.75, 1.0].
PALETTE_SWATCHES = {
    "codeine_purple": (0.125, 0.875),
    "percs_orange": (0.375, 0.875),
    "perc_blue": (0.625, 0.875),
    "morphine_glass": (0.875, 0.875),
    "medical_red": (0.125, 0.625),
    "heroin_wax": (0.375, 0.625),
    "heroin_brick": (0.625, 0.625),
    "heroin_tape": (0.875, 0.625),
    "fent_yellow": (0.125, 0.375),
    "hazard_black": (0.375, 0.375),
    "vinyl_teal": (0.625, 0.375),
    "steel_grey": (0.875, 0.375),
    "off_white": (0.125, 0.125),
    "pure_white": (0.375, 0.125),
    "wood_brown": (0.625, 0.125),
    "brass_gold": (0.875, 0.125),
}


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def load_texture_image(filename):
    path = os.path.join(TEXTURES_DIR, filename)
    if not os.path.isfile(path):
        raise FileNotFoundError(f"Texture not found: {path}")
    for img in bpy.data.images:
        if os.path.abspath(bpy.path.abspath(img.filepath)) == os.path.abspath(path):
            return img
    img = bpy.data.images.load(path)
    return img


def make_material(name, texture_filename="schedule2_palette.png", metallic=0.0, roughness=0.92, alpha=1.0):
    mat = bpy.data.materials.new(name=name)
    if getattr(mat, "node_tree", None) is None:
        mat.use_nodes = True

    nt = mat.node_tree
    bsdf = None
    for node in nt.nodes:
        if node.type == "BSDF_PRINCIPLED":
            bsdf = node
            break
    if bsdf is None:
        bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")

    bsdf.inputs["Metallic"].default_value = float(metallic)
    bsdf.inputs["Roughness"].default_value = float(roughness)
    if "Alpha" in bsdf.inputs:
        bsdf.inputs["Alpha"].default_value = float(alpha)

    tex_node = nt.nodes.new("ShaderNodeTexImage")
    tex_node.image = load_texture_image(texture_filename)
    tex_node.interpolation = "Closest"
    tex_node.extension = "EXTEND"
    tex_node.location = (-320, 260)

    nt.links.new(tex_node.outputs["Color"], bsdf.inputs["Base Color"])
    return mat


def _set_face_swatch_uv(uv_layer, face, swatch_name):
    cu, cv = PALETTE_SWATCHES[swatch_name]
    r = 0.045  # Strictly inside the 0.25x0.25 cell, away from borders
    n = len(face.loops)
    for idx, loop in enumerate(face.loops):
        ang = (2.0 * math.pi * idx) / max(n, 3)
        loop[uv_layer].uv = (cu + r * math.cos(ang), cv + r * math.sin(ang))


def _set_face_rect_uv(uv_layer, face, u0=0.0, v0=0.0, u1=1.0, v1=1.0):
    n = len(face.loops)
    if n == 4:
        coords = [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]
        for loop, uv in zip(face.loops, coords):
            loop[uv_layer].uv = uv
    else:
        cu = 0.5 * (u0 + u1)
        cv = 0.5 * (v0 + v1)
        rx = 0.45 * (u1 - u0)
        ry = 0.45 * (v1 - v0)
        for idx, loop in enumerate(face.loops):
            ang = (2.0 * math.pi * idx) / max(n, 3)
            loop[uv_layer].uv = (cu + rx * math.cos(ang), cv + ry * math.sin(ang))


class MeshBuilder:
    """Helper accumulating low-poly geometry with material slots and UVs."""

    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()
        self.uv_layer = self.bm.loops.layers.uv.verify()
        self.materials = []
        self._mat_map = {}
        self._paper_mat = None

    def mat(self, mat_name, texture_filename="schedule2_palette.png", metallic=0.0, roughness=0.92, alpha=1.0):
        if mat_name in self._mat_map:
            return self._mat_map[mat_name]
        m = make_material(mat_name, texture_filename=texture_filename, metallic=metallic, roughness=roughness, alpha=alpha)
        idx = len(self.materials)
        self.materials.append(m)
        self._mat_map[mat_name] = idx
        if (self._paper_mat is None and texture_filename == "schedule2_palette.png"
                and metallic == 0 and roughness >= 0.85 and alpha == 1):
            self._paper_mat = idx
        return idx

    def _paper(self):
        """Reuse a matte atlas slot for the unprinted sides of a decal."""
        if self._paper_mat is None:
            self._paper_mat = self.mat("LabelBacking")
        return self._paper_mat

    def _apply_uv_and_mat(self, faces, mat_idx, swatch=None, rect_uv=None):
        for f in faces:
            f.material_index = mat_idx
            f.smooth = False
            if swatch is not None:
                _set_face_swatch_uv(self.uv_layer, f, swatch)
            elif rect_uv is not None:
                _set_face_rect_uv(self.uv_layer, f, *rect_uv)
            else:
                _set_face_rect_uv(self.uv_layer, f, 0.05, 0.05, 0.95, 0.95)

    def add_box(
        self,
        center,
        size,
        mat_idx,
        swatch=None,
        rot_euler=(0.0, 0.0, 0.0),
        front_face_uv_rect=None,
        top_face_uv_rect=None,
    ):
        sx, sy, sz = size
        mat_xform = (
            Matrix.Translation(Vector(center))
            @ Matrix.Rotation(rot_euler[2], 4, "Z")
            @ Matrix.Rotation(rot_euler[1], 4, "Y")
            @ Matrix.Rotation(rot_euler[0], 4, "X")
            @ Matrix.Diagonal((sx, sy, sz, 1.0))
        )
        # Map artwork in the unit cube's local space, so rotating a thin sign
        # never moves its print onto an edge or turns the lettering upside down.
        verts = bmesh.ops.create_cube(self.bm, size=1.0)["verts"]
        faces = list(dict.fromkeys(f for v in verts for f in v.link_faces))
        if front_face_uv_rect is None and top_face_uv_rect is None:
            self._apply_uv_and_mat(faces, mat_idx, swatch=swatch)
        else:
            self._apply_uv_and_mat(faces, self._paper(), swatch=swatch or "off_white")
            for f in faces:
                if front_face_uv_rect is not None and f.normal.y < -0.5:
                    rect, up = front_face_uv_rect, 2
                elif top_face_uv_rect is not None and f.normal.z > 0.5:
                    rect, up = top_face_uv_rect, 1
                else:
                    continue
                f.material_index = mat_idx
                u0, v0, u1, v1 = rect
                for loop in f.loops:
                    p = loop.vert.co
                    loop[self.uv_layer].uv = (u1 if p.x > 0 else u0, v1 if p[up] > 0 else v0)

        bmesh.ops.transform(self.bm, matrix=mat_xform, verts=verts)
        for f in faces:
            f.normal_update()
        return faces

    def add_prism(self, center, radius1, radius2, depth, segments, mat_idx, swatch=None, cap_ends=True, rot_euler=(0.0, 0.0, 0.0)):
        mat_xform = (
            Matrix.Translation(Vector(center))
            @ Matrix.Rotation(rot_euler[2], 4, "Z")
            @ Matrix.Rotation(rot_euler[1], 4, "Y")
            @ Matrix.Rotation(rot_euler[0], 4, "X")
        )
        res = bmesh.ops.create_cone(
            self.bm,
            cap_ends=cap_ends,
            cap_tris=False,
            segments=segments,
            radius1=radius1,
            radius2=radius2,
            depth=depth,
            matrix=mat_xform,
        )
        faces = list(dict.fromkeys(f for v in res["verts"] for f in v.link_faces))
        self._apply_uv_and_mat(faces, mat_idx, swatch=swatch)
        return faces

    def add_lathe_rings(self, rings, segments, mat_idx, swatch=None, cap_bottom=True, cap_top=True, rot_euler=(0.0, 0.0, 0.0), offset=(0.0, 0.0, 0.0)):
        """rings: list of (z, radius) ordered bottom to top."""
        rot_m = (
            Matrix.Translation(Vector(offset))
            @ Matrix.Rotation(rot_euler[2], 4, "Z")
            @ Matrix.Rotation(rot_euler[1], 4, "Y")
            @ Matrix.Rotation(rot_euler[0], 4, "X")
        )
        ring_verts = []
        for z, r in rings:
            rv = []
            for i in range(segments):
                ang = (2.0 * math.pi * i) / segments
                # Vertex 0 is the front (-Y) ridge. Label sleeves share this phase.
                ang -= 0.5 * math.pi
                p = rot_m @ Vector((r * math.cos(ang), r * math.sin(ang), z))
                rv.append(self.bm.verts.new(p))
            ring_verts.append(rv)

        new_faces = []
        for r_idx in range(len(ring_verts) - 1):
            r0 = ring_verts[r_idx]
            r1 = ring_verts[r_idx + 1]
            for i in range(segments):
                ni = (i + 1) % segments
                f = self.bm.faces.new((r0[i], r0[ni], r1[ni], r1[i]))
                new_faces.append(f)

        if cap_bottom:
            new_faces.append(self.bm.faces.new(list(reversed(ring_verts[0]))))
        if cap_top:
            new_faces.append(self.bm.faces.new(ring_verts[-1]))

        self._apply_uv_and_mat(new_faces, mat_idx, swatch=swatch)
        return new_faces

    def label_band(self, faces, mat_idx, front_arc_segments, backing="off_white", edge_width=0):
        """Print one continuous image across the front of a lathe strip.

        Pass a single row of side faces from add_lathe_rings. The row starts at
        -Y, so half the print falls either side of the seam at vertex zero.
        For bordered artwork, edge_width is the texture fraction reserved
        for extending the unlettered border around the back of the container.
        """
        if not 0 < front_arc_segments <= len(faces) or front_arc_segments % 2:
            raise ValueError("A centered label needs an even number of front facets")
        half = front_arc_segments // 2
        rear = faces[half:-half]
        if edge_width:
            for i, face in enumerate(rear):
                u0 = edge_width * i / len(rear)
                u1 = edge_width * (i + 1) / len(rear)
                self._apply_uv_and_mat([face], mat_idx, rect_uv=(u0, 0, u1, 1))
        else:
            self._apply_uv_and_mat(rear, self._paper(), swatch=backing)

        # Match horizontal distances in the front view. Equal UV widths on
        # angled facets would squeeze the first and last letters of each line.
        def u(i):
            if front_arc_segments * 2 <= len(faces):
                step = math.tau / len(faces)
                return 0.5 + 0.5 * math.sin(step * i) / math.sin(step * half)
            return 0.5 + i / front_arc_segments

        for i in range(-half, half):
            face = faces[i]
            face.material_index = mat_idx
            _set_face_rect_uv(self.uv_layer, face, u(i), 0, u(i + 1), 1)

    def add_label_sleeve(self, z0, z1, radius, segments, mat_idx, front_arc_segments=None, offset=(0.0, 0.0, 0.0)):
        """Separate wrap for jars. Keep every facet parallel to the body."""
        if front_arc_segments is None:
            front_arc_segments = max(2, segments // 2)
        if not 0 < front_arc_segments <= segments:
            raise ValueError("Label arc must fit the circumference")

        # Odd-width artwork ends partway along two facets. Split at the
        # midpoints instead of turning the whole sleeve through half a facet,
        # which would allow the corners of the jar to poke through the paper.
        half = front_arc_segments / 2
        stops = set(range(segments + 1))
        stops.update((half, segments - half))
        rows = []
        for step in sorted(stops):
            angle = math.tau * step / segments
            r = radius if step == int(step) else radius * math.cos(math.pi / segments)
            x = offset[0] + r * math.sin(angle)
            y = offset[1] - r * math.cos(angle)
            rows.append((step, x, y))
        rim = [(self.bm.verts.new((x, y, offset[2] + z0)),
                self.bm.verts.new((x, y, offset[2] + z1))) for _, x, y in rows[:-1]]
        for i, (bottom, top) in enumerate(rim):
            next_bottom, next_top = rim[(i + 1) % len(rim)]
            face = self.bm.faces.new((bottom, next_bottom, next_top, top))
            start, end = rows[i][0], rows[i + 1][0]
            if start >= half and end <= segments - half:
                self._apply_uv_and_mat([face], self._paper(), swatch="off_white")
            else:
                origin = 0 if end <= half else segments
                u0 = 0.5 + (start - origin) / front_arc_segments
                u1 = 0.5 + (end - origin) / front_arc_segments
                self._apply_uv_and_mat([face], mat_idx, rect_uv=(u0, 0, u1, 1))

    def add_quad_prism(self, verts_bottom, verts_top, mat_idx, swatch=None):
        """Extruded 4-point prism given 4 bottom Vector coords and 4 top Vector coords (CCW from above)."""
        vb = [self.bm.verts.new(Vector(p)) for p in verts_bottom]
        vt = [self.bm.verts.new(Vector(p)) for p in verts_top]
        faces = [
            self.bm.faces.new(list(reversed(vb))),
            self.bm.faces.new(vt),
        ]
        for i in range(4):
            ni = (i + 1) % 4
            faces.append(self.bm.faces.new((vb[i], vb[ni], vt[ni], vt[i])))
        self._apply_uv_and_mat(faces, mat_idx, swatch=swatch)
        return faces

    def finalize(self, center_xy=True, ground_z=True):
        # Blender's volume heuristic can flip isolated print and sleeve faces.
        # Keep the authored winding on open edges and orient closed solids.
        solids = [face for face in self.bm.faces if all(edge.is_manifold for edge in face.edges)]
        if solids:
            bmesh.ops.recalc_face_normals(self.bm, faces=solids)
        self.bm.normal_update()

        if center_xy or ground_z:
            xs = [v.co.x for v in self.bm.verts]
            ys = [v.co.y for v in self.bm.verts]
            zs = [v.co.z for v in self.bm.verts]
            dx = -0.5 * (min(xs) + max(xs)) if center_xy else 0.0
            dy = -0.5 * (min(ys) + max(ys)) if center_xy else 0.0
            dz = -min(zs) if ground_z else 0.0
            for v in self.bm.verts:
                v.co.x += dx
                v.co.y += dy
                v.co.z += dz

        mesh = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(mesh)
        self.bm.free()

        for m in self.materials:
            mesh.materials.append(m)

        for poly in mesh.polygons:
            poly.use_smooth = False

        mesh.update()

        obj = bpy.data.objects.new(self.name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        bpy.context.view_layer.objects.active = obj
        obj.select_set(True)
        return obj


def save_and_export(obj, name):
    os.makedirs(MODELS_DIR, exist_ok=True)
    os.makedirs(EXPORTS_DIR, exist_ok=True)

    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj

    blend_path = os.path.join(MODELS_DIR, f"{name}.blend")
    fbx_path = os.path.join(EXPORTS_DIR, f"{name}.fbx")

    # Store links relative to each output file. Both source models and FBX
    # exports must travel with the textures when the project moves machines.
    for image in bpy.data.images:
        if image.source == "FILE" and image.filepath:
            image.filepath = bpy.path.relpath(bpy.path.abspath(image.filepath), start=MODELS_DIR)
    bpy.ops.wm.save_as_mainfile(filepath=blend_path, relative_remap=False)
    bpy.ops.export_scene.fbx(
        filepath=fbx_path,
        use_selection=True,
        global_scale=1.0,
        apply_scale_options="FBX_SCALE_ALL",
        bake_space_transform=True,
        mesh_smooth_type="FACE",
        embed_textures=False,
        path_mode="RELATIVE",
        axis_forward="-Z",
        axis_up="Y",
    )

    obj.data.calc_loop_triangles()
    tri_count = len(obj.data.loop_triangles)
    dims = tuple(round(float(d), 4) for d in obj.dimensions)
    return blend_path, fbx_path, tri_count, dims
