"""Exports a weapon .blend from Art/Blender to an .fbx the game can load.

Usage (from the project folder; Tools/export_models.ps1 runs it for every model):
    blender -b Art/Blender/<file>.blend --python Tools/export_gun_fbx.py -- <output .fbx> [--roles "Main=A,B;Grip=C"]
            [--add "<other file>.blend=A,B"] [--copy-textures]

  A weapon's default model:      Assets/Resources/Models/<weapon name>/model.fbx
  A skin that brings its model:  Assets/Resources/Skins/<weapon name>/<skin name>/model.fbx

The game paints a weapon by part: "Main" (body, slide, blade) gets the skin's main texture, "Grip" (grip, stock,
handle) the grip colour, and "Detail" (barrel, magazine, sights...) the detail colour. Parts are named for that:
  --roles "Main=Cube.002,Cube.003;Grip=Cube"  names the listed objects; every other mesh becomes Detail.
  Without --roles the texture names decide:
    "peredr" (in front of the handle) -> Guard     "ruchka" / "rychka" / "wood" -> Grip
    "nogen" (knife blade)             -> Blade     "skin" / "stvol" / "steel" / "ocnova" -> Slide (main)
    anything else                     -> Detail
--add puts parts of another .blend next to this one on the gun, under their own names (the USP's muffler:
"USP_Muffler.blend=Muffler,Muffler Cap"); neither file is changed.
--copy-textures makes the model's own look its default: each part's texture (or colour, glow and transparency)
from Blender is copied next to the .fbx and listed in parts.json (<name>_parts.json for other .fbx names), which
the game reads. (FBX itself cannot carry Blender 5's material
nodes, which is why the look travels separately.)
Flat meshes (reference pictures on a plane) and hidden ones (the eye closed in Blender) are left out, and so are loose points (vertices no face uses: one left
far away would make the model's size, and so the gun in the hand, wrong; the .blend keeps them).
Texture paths are pointed at the copies in Art/Textures when they exist there, and the .blend is saved,
so the file does not depend on a Downloads folder.
"""
import json
import os
import sys

import bmesh
import bpy

args = sys.argv[sys.argv.index("--") + 1:]
out_path = os.path.abspath(args[0])
roles_spec = args[args.index("--roles") + 1] if "--roles" in args else None
added = args[args.index("--add") + 1] if "--add" in args else None
copy_textures = "--copy-textures" in args
blend_dir = os.path.dirname(bpy.data.filepath)
textures_dir = os.path.abspath(os.path.join(blend_dir, "..", "Textures"))

# 1. Point textures at the project's source copies.
relinked = False
for image in bpy.data.images:
    if not image.filepath:
        continue
    local = os.path.join(textures_dir, os.path.basename(bpy.path.abspath(image.filepath)))
    if os.path.exists(local) and os.path.normpath(bpy.path.abspath(image.filepath)) != os.path.normpath(local):
        image.filepath = bpy.path.relpath(local)
        relinked = True
if relinked:
    bpy.ops.wm.save_mainfile()
    print("Relinked textures to", textures_dir)

added_names = []
if added:   # after the save above, so only the export has them
    added_file, _, names = added.partition("=")
    added_names = [name.strip() for name in names.split(",") if name.strip()]
    with bpy.data.libraries.load(os.path.join(blend_dir, added_file), link=False) as (there, here):
        if set(added_names) - set(there.objects):
            raise SystemExit(f"{added_file} has no {sorted(set(added_names) - set(there.objects))}")
        here.objects = list(added_names)
    for obj in here.objects:
        bpy.context.scene.collection.objects.link(obj)
    bpy.context.view_layer.update()
    if sorted(obj.name for obj in here.objects) != sorted(added_names):
        raise SystemExit(f"This file has parts named {added_names} already")
    print("Added", added_names, "from", added_file)

for mesh in bpy.data.meshes:   # after the save above, so only the export loses them
    used = {index for polygon in mesh.polygons for index in polygon.vertices}
    if len(used) < len(mesh.vertices):
        bm = bmesh.new()
        bm.from_mesh(mesh)
        loose = [vertex for vertex in bm.verts if not vertex.link_faces]
        bmesh.ops.delete(bm, geom=loose, context="VERTS")
        bm.to_mesh(mesh)
        bm.free()
        mesh.update()
        print(f"Left out {len(loose)} loose point(s) of {mesh.name}")

meshes = [obj for obj in bpy.data.objects if obj.type == "MESH" and min(obj.dimensions) > 1e-4 and obj.visible_get()]
hidden = [obj.name for obj in bpy.data.objects if obj.type == "MESH" and not obj.visible_get()]
if hidden:
    print("Hidden, not exported:", hidden)


# 2. Name the parts by their role.
def images_of(obj):
    names = set()
    for slot in obj.material_slots:
        material = slot.material
        if material and material.node_tree:
            for node in material.node_tree.nodes:
                if node.type == "TEX_IMAGE" and node.image:
                    names.add(node.image.name.lower())
    return names


def role_by_texture(obj):
    images = images_of(obj)
    if any("peredr" in name for name in images):
        return "Guard"
    if any(key in name for name in images for key in ("ruchk", "rychk", "wood")):
        return "Grip"
    if any("nogen" in name for name in images):
        return "Blade"
    if any(key in name for name in images for key in ("skin", "stvol", "steel", "ocnov", "osnov")):
        return "Slide"
    return "Detail"


roles = {}
if roles_spec:
    for part in roles_spec.split(";"):
        role, _, names = part.partition("=")
        for name in names.split(","):
            if name.strip():
                roles[name.strip()] = role.strip()
roles.update({name: name for name in added_names})
assigned = {obj.name: roles.get(obj.name, "Detail") if roles_spec or obj.name in added_names else role_by_texture(obj)
            for obj in meshes}
for obj in meshes:
    obj.name = assigned[obj.name]

# 3. Export only those meshes, with axes and scale baked for Unity (barrel = +Z, up = +Y).
if bpy.context.object and bpy.context.object.mode != "OBJECT":
    bpy.ops.object.mode_set(mode="OBJECT")
for obj in bpy.data.objects:
    try:
        obj.select_set(obj in meshes)
    except RuntimeError:
        pass   # not in the view layer
os.makedirs(os.path.dirname(out_path), exist_ok=True)
bpy.ops.export_scene.fbx(
    filepath=out_path,
    use_selection=True,
    object_types={"MESH"},
    apply_unit_scale=True,
    apply_scale_options="FBX_SCALE_ALL",
    axis_forward="-Z",
    axis_up="Y",
    bake_space_transform=True,
    mesh_smooth_type="FACE",
    path_mode="STRIP",
    embed_textures=False,
)
print("Exported", out_path, "parts:", sorted(obj.name for obj in meshes))


# 4. The model's own look, for the game's Default skin (texture or colour, glow, transparency per part).
# model.fbx gets parts.json; another model in the same folder (a skin's projectile.fbx) gets <name>_parts.json.
if copy_textures:
    sys.path.append(os.path.dirname(os.path.abspath(__file__)))
    from blender_looks import look_of

    looks = [look_of(obj, os.path.dirname(out_path)) for obj in meshes]
    base = os.path.splitext(os.path.basename(out_path))[0]
    parts_file = "parts.json" if base == "model" else base + "_parts.json"
    with open(os.path.join(os.path.dirname(out_path), parts_file), "w") as file:
        json.dump({"parts": looks}, file, indent=2)
    print(f"Wrote {parts_file}:", ", ".join(f"{l['name']}={l['texture'] or l['color']}" + (" glow" if l["emission"] else "")
                                           + ("" if l["alpha"] == "OPAQUE" else " " + l["alpha"]) for l in looks))
