"""Adds what the game needs to a map made without it, while it is exported (the .blend itself is not saved):
the marked areas it reads by object name (TSpawn_Tiles, CTSpawn_Tiles, Site_Tiles, Decal_A, Decal_B; see ModelMap),
as flat tiles 2 cm under the floor where nobody sees them, and ramps where bots must climb a ledge.

    blender -b -Y <map>.blend --python Tools/map_markers.py --python Tools/export_map_fbx.py -- <out dir> --markers Tools/maps/<map>.json

Tools/maps/<map>.json, in the .blend's own coordinates (metres, z up):
    {"areas": {"TSpawn_Tiles": [[x0, y0, x1, y1, z]], "CTSpawn_Tiles": [...], "Site_Tiles": [[...], [...]]},
     "letters": {"Decal_A": [x, y, z], "Decal_B": [x, y, z]},
     "ramps": [{"top": [x, y, z], "bottom": [x, y, z], "width": w, "look": "<object whose material it takes>"}],
     "settle": {"objects": "<name prefix>", "on": ["<ground or platform object>", ...]},
     "looks": {"<object>": {"called": "<its name in the game>", "colour": "#RRGGBB"}},
     "moves": {"<object>": {"at": [x, y, z], "turn": <radians round z>}},
     "windows": {"<wall>": [[x0, y0, z0, x1, y1, z1], ...]}}
An area's rectangle is a spawn (its tiles hold the spawn points) or a bombsite; each site belongs to the nearer letter
(only Decal_A: one bombsite). "settle" puts things that float or sink (Bone's pumpkins) onto the ground under them,
"looks" gives a plain colour to a block the owner left without a material, and "moves" puts a thing somewhere else
(Street's wall clock, onto the pillar that stands where it hung). "windows" are holes in a wall, in the wall's own
space, that are windows without anything in them (the ruin's): each gets an invisible Window_Hole_.. board across it, as
the game knows by the name what bots do not shoot through (every Window_.. part, see ModelMap).
"""
import json
import os
import sys

import bmesh
import bpy
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:]
spec_path = args[args.index("--markers") + 1] if "--markers" in args else None
if spec_path:
    with open(spec_path, encoding="utf-8") as file:
        spec = json.load(file)
    collection = bpy.data.collections.new("Game markers")
    bpy.context.scene.collection.children.link(collection)

    def add(name, vertices, faces, material=None):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(vertices, [], faces)
        mesh.update()
        thing = bpy.data.objects.new(name, mesh)
        collection.objects.link(thing)
        if material is not None:
            mesh.materials.append(material)
        return thing

    for name, rects in spec.get("areas", {}).items():
        vertices, faces = [], []
        for x0, y0, x1, y1, z in rects:
            z -= 0.02   # under the floor
            base = len(vertices)
            vertices += [(x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z)]
            faces.append((base, base + 1, base + 2, base + 3))
        add(name, vertices, faces)
    for name, (x, y, z) in spec.get("letters", {}).items():
        z -= 0.02
        add(name, [(x - 0.25, y - 0.25, z), (x + 0.25, y - 0.25, z), (x + 0.25, y + 0.25, z), (x - 0.25, y + 0.25, z)], [(0, 1, 2, 3)])
    for i, ramp in enumerate(spec.get("ramps", [])):
        top, bottom = Vector(ramp["top"]), Vector(ramp["bottom"])
        along = Vector((bottom.x - top.x, bottom.y - top.y, 0.0)).normalized()
        across = Vector((-along.y, along.x, 0.0)) * (ramp["width"] / 2.0)
        top -= along * 0.4   # a little onto the ledge, so there is no seam
        low = Vector((top.x, top.y, bottom.z))   # under the ramp's top edge
        vertices = [top - across, top + across, bottom + across, bottom - across, low - across, low + across]
        faces = [(0, 3, 2, 1), (0, 1, 5, 4), (3, 4, 5, 2), (0, 4, 3), (1, 2, 5)]
        look = bpy.data.objects.get(ramp.get("look", ""))
        material = look.material_slots[0].material if look is not None and look.material_slots else None
        thing = add(f"Ramp_{i + 1}", [tuple(v) for v in vertices], faces, material)
        # Faces turned outwards.
        bm = bmesh.new()
        bm.from_mesh(thing.data)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(thing.data)
        bm.free()
        # The ledge's texture runs the same way on the ramp (planar UVs, 4 m a tile like a box's faces).
        uv = thing.data.uv_layers.new()
        for loop in thing.data.loops:
            v = thing.data.vertices[loop.vertex_index].co
            uv.data[loop.index].uv = (v.x / 4.0, v.y / 4.0)
    # Things that float above the ground or sink into it (Bone's pumpkins): each is moved up or down until its lowest
    # point rests on the highest of the "on" objects under its middle. Only those standing over one are moved.
    settle = spec.get("settle")
    moved = []
    if settle:
        supports = [bpy.data.objects[name] for name in settle["on"] if name in bpy.data.objects]
        prefix = settle["objects"]
        for thing in [o for o in bpy.data.objects if o.type == "MESH" and (o.name == prefix or o.name.startswith(prefix + "."))]:
            points = [thing.matrix_world @ v.co for v in thing.data.vertices]
            if not points:
                continue
            middle = sum(points, Vector()) / len(points)
            lowest = min(p.z for p in points)
            heights = []
            for support in supports:
                # A ray straight down through the middle, in the support's own space.
                inverse = support.matrix_world.inverted()
                start = inverse @ Vector((middle.x, middle.y, max(p.z for p in points) + 100.0))
                direction = (inverse.to_3x3() @ Vector((0.0, 0.0, -1.0))).normalized()
                hit, location, _, _ = support.ray_cast(start, direction)
                if hit:
                    heights.append((support.matrix_world @ location).z)
            if not heights:
                continue
            lift = max(heights) - lowest
            if abs(lift) > 0.01:
                thing.matrix_world.translation.z += lift
                moved.append(f"{thing.name} {lift:+.2f} m")
    for name, wish in spec.get("looks", {}).items():
        thing = bpy.data.objects.get(name)
        if thing is None:
            print("map markers: no object called", name)
            continue
        colour = [int(wish["colour"][i:i + 2], 16) / 255 for i in (1, 3, 5)]
        material = bpy.data.materials.new(wish["called"])
        material.use_nodes = True
        surface = next(n for n in material.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        surface.inputs["Base Color"].default_value = (*(c ** 2.2 for c in colour), 1.0)
        surface.inputs["Roughness"].default_value = 0.8
        thing.data.materials.clear()
        thing.data.materials.append(material)
        thing.name = wish["called"]
        moved.append(f"{name} is {thing.name}")
    for name, place in spec.get("moves", {}).items():
        thing = bpy.data.objects.get(name)
        if thing is None:
            print("map markers: no object called", name)
            continue
        thing.location = place["at"]
        thing.rotation_euler = (0.0, 0.0, place["turn"])
        moved.append(name)
    holes = 0
    for name, boxes in spec.get("windows", {}).items():
        wall = bpy.data.objects.get(name)
        if wall is None:
            print("map markers: no object called", name)
            continue
        for x0, y0, z0, x1, y1, z1 in boxes:
            holes += 1
            thing = add(f"Window_Hole_{holes:02d}", [(x, y, z) for z in (z0, z1) for x, y in ((x0, y0), (x1, y0), (x1, y1), (x0, y1))],
                        [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], bpy.data.materials.new("Window hole"))
            thing.matrix_world = wall.matrix_world.copy()
    print(f"map markers: {len(spec.get('areas', {}))} areas, {len(spec.get('letters', {}))} letters, "
          f"{len(spec.get('ramps', []))} ramps, {holes} window holes from {os.path.basename(spec_path)}"
          + (f"; settled {', '.join(moved)}" if moved else ""))
