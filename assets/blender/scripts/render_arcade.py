"""Render the two native inventory sprites from authored meshes with a transparent backdrop.
Use 'blender -b -t 3 --python-exit-code 1 -P assets/blender/scripts/render_arcade.py'.
Optional '-- previews <folder>' produces alternative views, leaving inventory sprites alone.
"""
from pathlib import Path
import sys
import math

import bpy
from mathutils import Quaternion, Vector

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))
from gen_arcade import ARCADE_BUILDERS, RUNTIME
from common import MODELS_DIR

args = sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else []
preview = Path(args[1]) if args and args[0] == "previews" else None


def area(at, col, size, energy):
    bpy.ops.object.light_add(type="AREA",location=at)
    lamp = bpy.context.object
    lamp.rotation_euler = (-lamp.location).to_track_quat("-Z","Y").to_euler()
    lamp.data.energy = energy
    lamp.data.color = col
    lamp.data.shape = 'DISK'
    lamp.data.size = size


def render(name, view, direction, roll):
    bpy.ops.wm.open_mainfile(filepath=str(Path(MODELS_DIR) / (name+".blend")))
    obj = next(o for o in bpy.context.scene.objects if o.type=="MESH")
    centre = Vector((0,0,obj.dimensions.z*.5))
    stretch = 1/obj.dimensions.y
    obj.scale *= stretch
    obj.location = -centre*stretch

    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 48 if preview else 64
    scene.cycles.max_bounces = 3
    scene.cycles.use_denoising = False
    scene.view_settings.view_transform = "Standard"
    scene.render.film_transparent = True
    scene.render.resolution_x = 864 if preview else 320
    scene.render.resolution_y = 600 if preview else 320
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.color_depth = "8"

    scene.world = bpy.data.worlds.new("Workshop")
    scene.world.color = (.48,.54,.65)
    area((-2,1.2,3.3),(1,.89,.77),3.1,182)
    area((1.6,-.4,1.4),(.68,.85,1),2.2,98)
    area((-2,-1.2,.6),(.85,.95,1),3.0,33)
    bpy.ops.object.camera_add()
    cam = bpy.context.object
    scene.camera = cam
    cam.data.type = "ORTHO"
    cam.location = Vector(direction).normalized()*3
    cam.rotation_mode = "QUATERNION"
    cam.rotation_quaternion = ((-cam.location).to_track_quat("-Z","Y") @
                               Quaternion((0,0,1), math.radians(roll)))
    bpy.context.view_layer.update()
    view_to = cam.matrix_world.inverted() @ obj.matrix_world
    coords = [view_to @ v.co for v in obj.data.vertices]
    corners = [(min(v[n] for v in coords), max(v[n] for v in coords)) for n in (0,1)]
    cam.location += cam.rotation_quaternion @ Vector((sum(corners[0])/2,sum(corners[1])/2,0))
    spans = [hi-lo for lo,hi in corners]
    cam.data.ortho_scale = max(spans[0], spans[1]*scene.render.resolution_x/scene.render.resolution_y)*1.10
    path = (preview / (name+"_"+view+".png") if preview else RUNTIME / (name+".png"))
    path.parent.mkdir(parents=True,exist_ok=True)
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)


for prop, _ in ARCADE_BUILDERS:
    if preview:
        render(prop, "side", (-4,1,1.0), 0)
        render(prop, "held", (-.85,-2,.8), -8)
    else:
        render(prop, "icon", (-4,1.45,1.23), 28 if prop.endswith("uzi") else 37)
