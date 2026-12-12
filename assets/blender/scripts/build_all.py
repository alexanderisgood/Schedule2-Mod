"""
Master Blender 5.3.1 generator script for all Schedule 2 assets.
Run via:
  blender -b --factory-startup --python assets/blender/scripts/build_all.py
"""

import os
import sys
sys.dont_write_bytecode = True

SCRIPTS_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPTS_DIR not in sys.path:
    sys.path.insert(0, SCRIPTS_DIR)

from gen_opioids import OPIOID_BUILDERS
from gen_clinic import CLINIC_BUILDERS
from gen_storefront import NAME as STOREFRONT_NAME, build_storefront
from gen_supplies import SUPPLY_BUILDERS
from gen_lab import LAB_BUILDERS
from gen_bunker import BUNKER_BUILDERS
from gen_arcade import ARCADE_BUILDERS


def main():
    all_builders = OPIOID_BUILDERS + CLINIC_BUILDERS + [(STOREFRONT_NAME, build_storefront)]
    all_builders += SUPPLY_BUILDERS + LAB_BUILDERS + BUNKER_BUILDERS + ARCADE_BUILDERS
    print(f"[build_all] Building {len(all_builders)} Schedule 2 assets...")
    results = []
    for name, builder_fn in all_builders:
        blend_path, fbx_path, tri_count, dims = builder_fn()
        results.append((name, tri_count, dims, blend_path, fbx_path))
        print(
            f"[build_all] OK  {name:<24} tris={tri_count:>4}  dims={dims}  "
            f"blend={os.path.basename(blend_path)}  fbx={os.path.basename(fbx_path)}"
        )

    print(f"[build_all] Completed {len(results)} / {len(all_builders)} assets.")


if __name__ == "__main__":
    main()
