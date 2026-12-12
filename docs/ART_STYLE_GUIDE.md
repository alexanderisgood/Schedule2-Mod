# Schedule 2 — 3D Art Style & Blender Pipeline Guide

Every 3D model in **Schedule 2** is crafted to look indistinguishable from native *Schedule I* (TVGS) assets: chunky low-poly silhouettes, faceted shading, matte PBR surfaces, and crisp point-filtered palette/parody textures.

---

## 1. Visual Style Rules

1. **Chunky Low-Poly Silhouettes:** Keep silhouettes bold and readable at third-person and first-person held distances. Avoid high-segment bevels or subdivision smoothing.
2. **Faceted Normals (`Shade Flat`):** Set `poly.use_smooth = False` across all mesh polygons so light breaks crisply across low-poly faces.
3. **Matte PBR Materials:**
   - Standard props, plastics, paper, vinyl, and labels: `Metallic = 0.0`, `Roughness = 0.85–1.0` (Unity `Smoothness = 0.0–0.15`).
   - Designated metallic/glass accents (morphine vial silver crimps, syringe needles, cabinet padlock hasps, translucent pill bottles) use dedicated metallic or specular material slots.
4. **Scale & Pivots:**
   - `1 Blender unit = 1 meter` (matches Unity world scale).
   - World props/furniture pivot at **bottom-center** (`Z = 0` in Blender -> `Y = 0` in Unity).
   - Held/packaged items pivot at **bottom-center or center-of-mass** consistent with *Schedule I* inventory items.

---

## 2. Color Palette & Pure-Python Textures

All textures are `256x256` RGBA PNGs generated reproducibly via `assets/textures/generate_textures.py` using Python standard library (`struct` + `zlib`, no external `PIL`/`Pillow` dependency) and configured in Unity with **Point** filtering and no mip-blur.

### Core Palette Hex Codes

| Role | Hex | Usage |
| :--- | :--- | :--- |
| **Codeine Syrup Purple** | `#6B2985` | `opioid_codeine_bottle` body & purple Rx stripe |
| **Rx Bottle Burnt Orange** | `#D95C14` | `opioid_percs_bottle` translucent container |
| **Perc Tablet Pale Blue** | `#73B8EB` | `perc_pill` pressed `"30"` tablets & `fent_pack` tabs |
| **Morphine Glass Tint** | `#C2E0EB` | `opioid_morphine_vial` ampoule & `clinic_med_cabinet` glass |
| **Medical Red Accent** | `#DB2E2E` | `"MORPH-10"` stripe, `clinic_sign_vance` cross, `prop_reflex_hammer` head |
| **Heroin Wax Cream** | `#DBD1B8` | `opioid_heroin_bag` folded stamp packet |
| **Heroin Brick Tan** | `#9E7047` | `heroin_brick` wrapped brick + `#E0D1A8` masking tape |
| **Fentanyl Hazard Yellow** | `#F2C71F` | `opioid_fentanyl_vial` hazard band (paired with `#1C1E21` stripes) |
| **Clinic Vinyl Teal** | `#24707A` | `clinic_exam_table` padded top |
| **Cabinet Steel Grey** | `#949EA8` | `clinic_med_cabinet` body & `syringe_prop` needle/crimp |
| **Off-White Paper / Label** | `#F2EFE6` | Labels, `prop_clipboard_rx` sheet, `prop_eye_chart` poster |

### Generated Texture Set (`assets/textures/*.png`)
- `schedule2_palette.png` — Shared swatch atlas
- `label_codeine.png` — `"HYLAND COUGH RX"` bold purple-stripe label
- `label_percs.png` — `"OXY-30 RX"` orange-bottle pharmacy label
- `label_morphine.png` — `"MORPH-10"` red-stripe hospital ampoule label
- `label_fentanyl.png` — Hazard-banded micro-vial label
- `sign_vance_clinic.png` — `"VANCE PAIN CLINIC"` backlit sign face
- `eye_chart_snellen.png` — Crisp pixel-art Snellen chart

---

## 3. Complete 15-Asset Manifest & Triangle Budgets

| Category | Asset Name | Target Tris | Key Visual Notes |
| :--- | :--- | :--- | :--- |
| **Tier 1** | `opioid_codeine_bottle` | `200–380` | Squat amber/purple bottle, ribbed white cap, snap-on mini measuring cup |
| **Tier 2** | `opioid_percs_bottle` + `perc_pill` | `220–400` combined (`180–340` / `20–60`) | Burnt-orange Rx bottle, oversized flat-sided child-proof cap, pale-blue round tablets |
| **Tier 3** | `opioid_morphine_vial` + `syringe_prop` | `260–450` combined (`160–280` / `100–170`) | Glass ampoule with silver crimp & red stripe; chunky low-poly syringe |
| **Tier 4** | `opioid_heroin_bag` + `heroin_brick` | `120–300` combined (`60–140` / `60–160`) | Folded wax stamp packet + tan-brown brick with masking tape bands |
| **Tier 5** | `opioid_fentanyl_vial` + `fent_pack` | `240–420` combined (`140–240` / `100–180`) | White micro-vial with yellow/black hazard band + pouch & pressed blue tabs |
| **Clinic Exterior** | `clinic_sign_vance` | `150–300` | Slightly crooked backlit strip-mall box sign with medical cross |
| **Clinic Interior** | `clinic_exam_table` | `350–600` | Padded teal/navy vinyl table, paper roll bar, bottom drawers |
| **Clinic Interior** | `clinic_med_cabinet` | `250–450` | Wall-mounted steel Rx cabinet, glass pane, padlock hasp, interior bottles |
| **Clinic Prop** | `prop_clipboard_rx` | `80–220` | Clipboard backing, Rx pad sheet, metal clip |
| **Clinic Prop** | `prop_reflex_hammer` | `80–220` | Slim metal handle + triangular red rubber head |
| **Clinic Prop** | `prop_eye_chart` | `80–220` | Framed Snellen chart wall poster |

---

## 4. Blender 5.3.1 Generation & FBX Export Settings

All models are authored via reproducible `bpy` scripts under `assets/blender/scripts/` (using Blender `5.3.1` `Principled BSDF` inputs `'Base Color'`, `'Metallic'`, `'Roughness'`).

Canonical `.fbx` export call:
```python
bpy.ops.export_scene.fbx(
    filepath=out_path,
    use_selection=True,
    global_scale=1.0,
    apply_scale_options='FBX_SCALE_ALL',
    bake_space_transform=True,
    mesh_smooth_type='FACE',
    embed_textures=False,
    path_mode='AUTO',
    axis_forward='-Z',
    axis_up='Y',
)
```

---

## 5. Unity AssetBundle & Runtime Shader Remapping

1. Import `.fbx` meshes and Point-filtered `.png` textures into `assets/unity/`.
2. Assign URP/Standard Lit materials matching the target *Schedule I* Unity runtime, build `schedule2.bundle`, and place it in `src/Schedule2/Resources/schedule2.bundle` (embedded) or `UserData/Schedule2/schedule2.bundle` (disk override).
3. At runtime, `Schedule2.Assets.BundleLoader` automatically remaps missing/unsupported shaders to `Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")` (preserving `_BaseColor`/`_Color` and `_BaseMap`/`_MainTex`) and generates procedural primitive fallbacks for all 15 assets whenever the bundle is absent.

## 6. Arcade equipment

`gen_arcade.py` builds the Blender sources, FBX exports and compact `.s2m` meshes from the same geometry. Both props use one flat-shaded material and share the 32 colours in `arcade_palette.png`. The Uzi uses a teal lightning motif and the RPG has amber chevrons. Leave the back of each model clear for the charge strip that Unity adds when equipped.

`render_arcade.py` renders transparent inventory icons from the saved Blender models. Rebuild the DLL after regenerating the meshes and icons in `src/Schedule2/Resources/Arcade/`. These four files are embedded directly. They do not require a separate Unity bundle rebuild.
