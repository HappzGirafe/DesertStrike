"""Saves every model of the Street map as a .blend of its own: the model alone, in the middle of an empty scene, in colour.

    "<blender>" -b --factory-startup --python Tools/street_models.py -- "Art/Blender/Street models" [part of]

The models are taken from Art/Blender/street_built.blend (made by Tools/street_map.py). "1 3" at the end does the first of
three thirds, so that three Blenders can share the work. The pictures stay in Art/Textures: the files point to them.
"""
import os
import sys

import bpy

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
MAP = os.path.join(ROOT, "Art", "Blender", "street_built.blend")

args = sys.argv[sys.argv.index("--") + 1:]
folder = os.path.abspath(args[0])
part, of = (int(args[1]), int(args[2])) if len(args) > 2 else (1, 1)
os.makedirs(folder, exist_ok=True)

with bpy.data.libraries.load(MAP) as (source, _):
    names = sorted(n for n in source.meshes if not n.startswith("Block_"))   # not the invisible walls
mine = names[part - 1::of]
for name in mine:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version = 0      # no .blend1 beside it
    with bpy.data.libraries.load(MAP) as (source, target):
        target.meshes = [name]
    mesh = target.meshes[0]
    thing = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(thing)
    bpy.context.view_layer.objects.active = thing
    size = max(max(thing.dimensions), 0.3)
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type == "VIEW_3D":
                view = area.spaces[0]
                view.shading.type = "MATERIAL"      # its colours and pictures show at once
                view.region_3d.view_location = (0.0, 0.0, thing.dimensions.z / 2)
                view.region_3d.view_distance = size * 2.2
    for image in bpy.data.images:
        if image.filepath:
            image.filepath = bpy.path.relpath(bpy.path.abspath(image.filepath, library=image.library), start=folder)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(folder, name + ".blend"), compress=True, relative_remap=False)
print(f"STREET MODELS part {part} of {of}: {len(mine)} of {len(names)} saved to {folder}")
