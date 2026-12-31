"""The owner's own additions to a map: models from BlenderKit (a hay bale, a lamp, a fence), made light enough for the game.

A model made for pictures has tens of thousands of faces and several 2048-pixel pictures of its own. Here each one gets a
light copy in the same place (a few hundred faces), and what the model looks like, whatever its materials are made of, is
painted onto one picture that all the copies share, with a little shade in its folds. The .blend itself is not saved.

    blender -b -Y <map>.blend --python Tools/map_props.py --python Tools/export_map_fbx.py -- <out dir> --props none
    blender -b -Y <map>.blend --python Tools/map_props.py --python Tools/export_map_fbx.py -- <out dir> --props only
                              [--except <other .blend>] [--picture <name>] [--size 2048 | 2048x1024] [--save <file.blend>]
                              [--markers Tools/maps/<name>.json]

--props none   the map without them (Maps/<id>)
--props only   nothing but them, as a part the game puts into the map (Maps/<id>/props; parts.json says "adds")
--except       leaves out the models that stand in this other .blend too: what a closed version has and the normal map has
               not (its fences: Maps/<id>/closedA)
--markers      a panel (SPECIAL, "flat") is also put where this file's "fences" say, [[x, y], [x, y]] from end to end: across a
               gap its maker did not see

BlenderKit marks a model it brings in with "asset_data", which is how they are found. Their licence (Royalty Free) allows
them inside a game, but not as open files in a public repository, so what this makes is kept out of it (.gitignore).

A small thing (under 20 cm, or a slim one under 35 cm) is named "... Litter": people and bullets go through it, and bots
do not walk round it. Its flame or bulb becomes "... Glow", its glass the map's own panes ("... Clear_Glass").
"""
import json
import math
import os
import re
import sys
import time

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

args = sys.argv[sys.argv.index("--") + 1:]


def option(name, default=None):
    return args[args.index(name) + 1] if name in args else default


# What the usual rules would not do well, by the model's own name:
#   faces: how many triangles its light copy gets (usually 250 to 1200, by its size)
#   called: its name in the game        skip: parts of it that nobody sees
#   boxes: a heap of equal things: each becomes a box, all with the first one's looks
#   shell: many thin or loose layers: one skin round them all, made of cells this big (metres)
#   sheets: parts as thin as paper: one side of them, seen from both
#   flat: a panel with a front only: its picture is what it looks like from there; it gets a back that is the same
#   straw: its hair (Blender's particles) is part of its looks; blades: that many straws stick out of its light copy
#   light: painted that much lighter (the game's shade is deep, and dark things turn black in it)
#   lit: parts with a light of their own colour: (colour, whether that is all one sees of them)
SPECIAL = {
    "Large Cash Heap": {"boxes": True, "called": "Cash_Heap"},
    "Newspaper Bundle": {"shell": 0.011, "faces": 420},
    "Military Barrel Bag": {"shell": 0.016, "faces": 1000, "reach": 0.045, "light": 1.25},
    "Hay Bale Quader": {"straw": True, "faces": 640, "blades": 520, "light": 1.7, "called": "Hay_Bale"},
    "Concrete Fence Panel": {"flat": True, "faces": 420},
    "Wood Dome Lamp": {"skip": ("FeltRing", "CentralRod", "ThreadSleeve", "ShadeRing", "CapShell", "Lampholder", "Chrome"),
                       "sheets": ("Wood_Shade_LinenDrum",), "faces": 900,
                       "lit": {"Wood_Bulb_Glass": ((1.0, 0.86, 0.62), True), "Wood_Shade_LinenDrum": ((0.2, 0.15, 0.09), False)}},
    "Rusty Metal Trash Can": {"faces": 1200, "light": 1.25},
    "Potato Crisps Bag": {"faces": 500},
    "Candle Lantern": {"faces": 1000},
}
SHADE = 0.6          # how much of the shade in its folds goes onto the picture (0 none, 1 all of it)

scene = bpy.context.scene
started = time.time()


def top_of(thing):
    while thing.parent:
        thing = thing.parent
    return thing


def added(thing):
    return "asset_data" in top_of(thing) or any("asset_data" in home for home in thing.users_collection)


def model_name(name):
    return re.sub(r"\.\d+$", "", name).strip()


def groups_of_added():
    """The added models: {the name of the model's top object: its meshes}."""
    found = {}
    for thing in bpy.data.objects:
        if thing.type == "MESH" and added(thing) and thing.visible_get():
            found.setdefault(top_of(thing).name, []).append(thing)
    return found


# ---------------------------------------------------------------- the light copies


def world_mesh(thing, bare=False):
    """The thing's mesh in the world, with its modifiers on (bare: without the ones that only round its edges)."""
    off = [m for m in thing.modifiers if m.show_viewport and (m.type == "PARTICLE_SYSTEM" or bare and m.type == "BEVEL")]
    for modifier in off:
        modifier.show_viewport = False
    look = thing.evaluated_get(bpy.context.evaluated_depsgraph_get())
    mesh = bpy.data.meshes.new_from_object(look, preserve_all_data_layers=True, depsgraph=bpy.context.evaluated_depsgraph_get())
    mesh.transform(thing.matrix_world)
    if thing.matrix_world.determinant() < 0:
        mesh.flip_normals()
    for modifier in off:
        modifier.show_viewport = True
    return mesh


def area_of(mesh):
    return sum(polygon.area for polygon in mesh.polygons)


def through(mesh, *modifiers):
    """The mesh after these modifiers: (type, {setting: value})."""
    thing = bpy.data.objects.new("in work", mesh)
    scene.collection.objects.link(thing)
    for kind, settings in modifiers:
        modifier = thing.modifiers.new(kind, kind)
        for key, value in settings.items():
            setattr(modifier, key, value)
    bpy.context.view_layer.update()
    dg = bpy.context.evaluated_depsgraph_get()
    result = bpy.data.meshes.new_from_object(thing.evaluated_get(dg), depsgraph=dg)
    bpy.data.objects.remove(thing)
    return result


def welded(mesh, distance=0.0002):
    """Without doubled points and without the normals the model came with."""
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=distance)
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=distance / 2)
    clean = bpy.data.meshes.new(mesh.name)
    bm.to_mesh(clean)
    bm.free()
    return clean


def triangles(mesh):
    return sum(len(polygon.vertices) - 2 for polygon in mesh.polygons)


def lighter(mesh, faces):
    """The same shape with at most this many triangles: first flat places lose their inner points, then the rest."""
    mesh = welded(mesh)
    if triangles(mesh) > faces * 6:
        mesh = through(mesh, ("DECIMATE", {"decimate_type": "DISSOLVE", "angle_limit": math.radians(2.0)}), ("TRIANGULATE", {}))
    if triangles(mesh) > faces:
        mesh = through(mesh, ("DECIMATE", {"decimate_type": "COLLAPSE", "ratio": faces / triangles(mesh), "use_collapse_triangulate": True}))
    return mesh


def two_sided(mesh, faces):
    """A thin upright sheet (a lamp's shade): its outer side, light, and the same again turned inwards."""
    middle = sum((v.co for v in mesh.vertices), Vector()) / len(mesh.vertices)
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.normal_update()
    inner = [face for face in bm.faces if (face.calc_center_median() - middle).to_2d().dot(face.normal.to_2d()) <= 0.0]
    bmesh.ops.delete(bm, geom=inner, context="FACES")
    outside = bpy.data.meshes.new("outside")
    bm.to_mesh(outside)
    bm.free()
    outside = lighter(outside, faces // 2)
    inside = outside.copy()
    inside.flip_normals()
    return [outside, inside]


def joined(meshes, name):
    bm = bmesh.new()
    for mesh in meshes:
        bm.from_mesh(mesh)
    result = bpy.data.meshes.new(name)
    bm.to_mesh(result)
    bm.free()
    result.materials.clear()
    for polygon in result.polygons:
        polygon.material_index = 0
    for layer in list(result.uv_layers):   # its points on the pictures it had
        result.uv_layers.remove(layer)
    result.uv_layers.new(name="UVMap")
    return result


def size_of(meshes):
    points = [v.co for mesh in meshes for v in mesh.vertices]
    low = Vector([min(p[k] for p in points) for k in range(3)])
    high = Vector([max(p[k] for p in points) for k in range(3)])
    return high - low


def box_round(low, high):
    """A box without its underside."""
    x0, y0, z0 = low
    x1, y1, z1 = high
    corners = [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)]
    mesh = bpy.data.meshes.new("box")
    mesh.from_pydata(corners, [], [(4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    return mesh


def surface(material):
    """The node behind the material's surface (through a mix of shaders), and whether light goes through it."""
    out = next((n for n in material.node_tree.nodes if n.type == "OUTPUT_MATERIAL" and n.is_active_output), None)
    node = out.inputs["Surface"].links[0].from_node if out and out.inputs["Surface"].is_linked else None
    kinds, stack = set(), [node]
    while stack:
        n = stack.pop()
        if n is None:
            continue
        kinds.add(n.type)
        if n.type in ("MIX_SHADER", "ADD_SHADER"):
            stack += [i.links[0].from_node for i in n.inputs if i.type == "SHADER" and i.is_linked]
    clear = "BSDF_GLASS" in kinds or node is not None and node.type == "BSDF_PRINCIPLED" and node.inputs["Transmission Weight"].default_value > 0.9
    return node, clear


def straws(thing):
    """The thing's hair as a mesh of thin straws (what is painted onto the copy is taken from meshes only)."""
    for modifier in thing.modifiers:
        if modifier.type != "PARTICLE_SYSTEM":
            continue
        settings = modifier.particle_system.settings
        settings.display_step = 3
        settings.child_percent = settings.rendered_child_count
    bpy.context.view_layer.update()
    look = thing.evaluated_get(bpy.context.evaluated_depsgraph_get())
    points, faces, shades = [], [], []
    random = np.random.default_rng(7)
    for system in look.particle_systems:
        thick = system.settings.root_radius * system.settings.radius_scale
        for number in range(len(system.particles) + len(system.child_particles)):
            line = [system.co_hair(object=look, particle_no=number, step=step) for step in range(2 ** 3 + 1)]
            line = [p for p in line if p.length > 0.0]
            if len(line) < 3 or (line[-1] - line[0]).length < 0.004:
                continue
            bright, base = random.uniform(0.75, 1.5), len(points)
            for step, point in enumerate(line):
                along = (line[min(step + 1, len(line) - 1)] - line[max(step - 1, 0)]).normalized()
                side = along.cross(Vector((0.31, 0.52, 0.79))).normalized()
                other = along.cross(side)
                for corner in range(3):
                    turn = corner * math.tau / 3
                    points.append(point + (side * math.cos(turn) + other * math.sin(turn)) * thick)
                    shades.append((bright, step / (len(line) - 1)))
                if step:
                    for corner in range(3):
                        a, b = base + (step - 1) * 3 + corner, base + (step - 1) * 3 + (corner + 1) % 3
                        faces.append((a, b, b + 3, a + 3))
    mesh = bpy.data.meshes.new("straws")
    mesh.from_pydata(points, [], faces)
    dark, light = np.array((0.13, 0.09, 0.03)), np.array((0.26, 0.19, 0.06))   # the hay's own two colours
    colours = mesh.color_attributes.new("straw", "FLOAT_COLOR", "POINT")
    values = np.ones((len(points), 4), np.float32)
    for i, (bright, along) in enumerate(shades):
        values[i, :3] = (dark + (light - dark) * max(0.0, along * 2 - 1)) * bright
    colours.data.foreach_set("color", values.ravel())
    material = bpy.data.materials.new("straws")
    material.use_nodes = True
    node = material.node_tree.nodes.new("ShaderNodeVertexColor")
    node.layer_name = "straw"
    material.node_tree.links.new(node.outputs["Color"], next(n for n in material.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"])
    mesh.materials.append(material)
    print(f"Straws: {len(points) // 27}")
    result = bpy.data.objects.new("straws", mesh)
    scene.collection.objects.link(result)
    return result


def blades(copy, number, image):
    """Straws that stick out of a light copy: thin triangles seen from both sides, each in one colour of its picture (one of
    the lighter ones), and lit like the side it stands on."""
    mesh = copy.data
    dots = values(image)
    mesh.calc_loop_triangles()
    random = np.random.default_rng(11)
    layer = mesh.uv_layers.active.data
    low = min(v.co.z for v in mesh.vertices)
    sides = [t for t in mesh.loop_triangles if t.normal.z > -0.5]
    share = np.array([t.area for t in sides])
    points, faces, uvs, normals = [], [], [], []

    def somewhere():
        side = sides[random.choice(len(sides), p=share / share.sum())]
        a, b = sorted(random.random(2))
        parts = (a, b - a, 1 - b)
        foot = sum((mesh.vertices[v].co * k for v, k in zip(side.vertices, parts)), Vector())
        spot = sum((layer[l].uv * k for l, k in zip(side.loops, parts)), Vector((0.0, 0.0)))
        dot = dots[min(dots.shape[0] - 1, int(spot.y * dots.shape[0])), min(dots.shape[1] - 1, int(spot.x * dots.shape[1])), :3]
        return side, foot, spot, float(dot.sum())

    while len(points) < number * 3:
        side, foot, _, _ = somewhere()
        spot = max((somewhere() for _ in range(5)), key=lambda s: s[3])[2]
        out = side.normal.copy()
        slant = out.cross(Vector(random.normal(size=3))).normalized()
        way = (out * random.uniform(0.08, 0.5) + slant).normalized()
        tip = foot + way * random.uniform(0.06, 0.15)
        if tip.z < low + 0.01:
            continue
        across = way.cross(out).normalized() * random.uniform(0.003, 0.006)
        n = len(points)
        points += [foot - across, foot + across, tip]
        faces += [(n, n + 1, n + 2), (n, n + 2, n + 1)]
        uvs += [spot] * 6
        normals += [out] * 6
    straw = bpy.data.meshes.new("blades")
    straw.from_pydata(points, [], faces)
    for uv, spot in zip(straw.uv_layers.new(name="UVMap").data, uvs):
        uv.uv = spot
    straw.materials.append(mesh.materials[0])
    straw.normals_split_custom_set(normals)
    return straw


def same_mesh(thing):
    """What a mesh is, so that a copy of it is known again (a fence put down four times)."""
    mesh = thing.data
    spots = np.empty(len(mesh.vertices) * 3, np.float32)
    mesh.vertices.foreach_get("co", spots)
    return len(mesh.vertices), len(mesh.polygons), hash(np.round(spots, 4).tobytes())


# ---------------------------------------------------------------- one picture for all of them


def plain(material):
    """Colours only: metal, glass and wax have none of their own when they are painted onto a picture."""
    trees, seen = [material.node_tree], set()
    while trees:
        tree = trees.pop()
        if tree is None or tree.name in seen:
            continue
        seen.add(tree.name)
        for node in tree.nodes:
            if node.type == "GROUP":
                trees.append(node.node_tree)
            if node.type != "BSDF_PRINCIPLED":
                continue
            for name in ("Metallic", "Transmission Weight", "Subsurface Weight", "Coat Weight", "Sheen Weight"):
                socket = node.inputs.get(name)
                if socket is None:
                    continue
                for link in list(socket.links):
                    tree.links.remove(link)
                socket.default_value = 0.0


def in_edit_mode(things, work):
    bpy.ops.object.select_all(action="DESELECT")
    for thing in things:
        thing.select_set(True)
    bpy.context.view_layer.objects.active = things[0]
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.select_all(action="SELECT")
    work()
    bpy.ops.object.mode_set(mode="OBJECT")


def seen_from_the_front(copy, axis):
    """A panel's points on the picture: as seen from the front, back and front alike."""
    mesh = copy.data
    layer = mesh.uv_layers.active
    along = 1 - axis
    low = Vector([min(v.co[k] for v in mesh.vertices) for k in range(3)])
    high = Vector([max(v.co[k] for v in mesh.vertices) for k in range(3)])
    for loop in mesh.loops:
        point = mesh.vertices[loop.vertex_index].co
        layer.data[loop.index].uv = ((point[along] - low[along]) / (high[along] - low[along]), (point.z - low.z) / (high.z - low.z))


def places_for(squares, wide, high, cell=64):
    """Where each square goes on the picture ([(x, y)], in points), or None when they do not all fit."""
    taken = np.zeros((high // cell, wide // cell), bool)
    places = [None] * len(squares)
    for i in sorted(range(len(squares)), key=lambda i: -squares[i]):
        n = squares[i] // cell
        spot = next(((x, y) for y in range(taken.shape[0] - n + 1) for x in range(taken.shape[1] - n + 1)
                     if not taken[y:y + n, x:x + n].any()), None)
        if spot is None:
            return None
        taken[spot[1]:spot[1] + n, spot[0]:spot[0] + n] = True
        places[i] = (spot[0] * cell, spot[1] * cell)
    return places


def values(image):
    flat = np.empty(image.size[0] * image.size[1] * 4, np.float32)
    image.pixels.foreach_get(flat)
    return flat.reshape(image.size[1], image.size[0], 4)


def painted(copies, picture, wide, high):
    """Paints what each model looks like onto one picture: copies = [(copy, the model's own things, options)]."""
    # How much of the picture each gets: by its surface, and more for a small thing, which is looked at from close by.
    want = []
    for copy, _, options in copies:
        across = size_of([copy.data]).length
        want.append(math.sqrt(area_of(copy.data) / 0.62) * 380 * min(2.6, max(0.75, (1.0 / across) ** 0.6)) * options.get("sharp", 1.0))
    if len(copies) == 1 and copies[0][2].get("flat"):
        squares, places = [(wide, high)], [(0, 0)]
    else:
        # As sharp as fits: the squares together are a little less than the picture.
        share, places = math.sqrt(1.1 * wide * high / sum(w * w for w in want)), None
        while places is None:
            share *= 0.97
            squares = [int(min(768, max(128, math.ceil(w * share / 64) * 64))) for w in want]
            places = places_for(squares, wide, high)
        squares = [(side, side) for side in squares]

    paint = bpy.data.materials.new("paint")
    paint.use_nodes = True
    target = paint.node_tree.nodes.new("ShaderNodeTexImage")
    paint.node_tree.nodes.active = target
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.use_denoising = False
    scene.world = bpy.data.worlds.new("white")
    for thing in bpy.data.objects:
        thing.hide_render = thing.hide_viewport = True
    whole = np.zeros((high, wide, 3), np.float32)
    used = 0
    for (copy, own, options), (w, h), (x, y) in zip(copies, squares, places):
        for thing in own + [copy]:
            thing.hide_render = thing.hide_viewport = False
        bpy.context.view_layer.update()
        for thing in own + [copy]:
            thing.hide_set(False)
        copy.data.materials.clear()
        copy.data.materials.append(paint)
        if not options.get("flat"):
            in_edit_mode([copy], lambda: (
                bpy.ops.uv.smart_project(angle_limit=math.radians(58), island_margin=0.002, area_weight=0.5, correct_aspect=True, scale_to_bounds=False),
                bpy.ops.uv.select_all(action="SELECT"), bpy.ops.uv.average_islands_scale(),
                bpy.ops.uv.pack_islands(rotate=True, rotate_method="AXIS_ALIGNED", scale=True, margin_method="ADD", margin=3.0 / w, shape_method="CONVEX")))
        for thing in own:
            for slot in thing.material_slots:
                if slot.material:
                    plain(slot.material)
        bpy.ops.object.select_all(action="DESELECT")
        for thing in own + [copy]:
            thing.select_set(True)
        bpy.context.view_layer.objects.active = copy
        reach = options.get("reach") or max(0.006, min(0.05, size_of([copy.data]).length * 0.03))
        found = []
        for kind, passes, samples, finer in (("DIFFUSE", {"COLOR"}, 2, 1 if options.get("flat") else 2), ("AO", set(), 16, 1)):
            image = bpy.data.images.new(kind, w * finer, h * finer, alpha=True, float_buffer=True)
            image.colorspace_settings.name = "Non-Color"
            image.generated_color = (0.0, 0.0, 0.0, 0.0)
            target.image = image
            scene.cycles.samples = samples
            bpy.ops.object.bake(type=kind, pass_filter=passes, use_selected_to_active=True, cage_extrusion=reach, max_ray_distance=reach * 3,
                                margin=6 * finer, margin_type="EXTEND", use_clear=False, target="IMAGE_TEXTURES")
            found.append(values(image))
            target.image = None
            bpy.data.images.remove(image)
        for thing in own + [copy]:
            thing.hide_render = thing.hide_viewport = True

        fine, shade = found
        there = np.clip(fine[..., 3:4], 0.0, 1.0)
        four = lambda a: a if a.shape[0] == h else a[0::2, 0::2] + a[1::2, 0::2] + a[0::2, 1::2] + a[1::2, 1::2]   # four points become one
        weight = four(there)
        colour = four(fine[..., :3] * there) / np.maximum(weight, 1e-6)
        light = np.where(shade[..., 3:4] > 0.0, shade[..., :3].mean(axis=2, keepdims=True), 1.0)
        colour = np.clip(colour * (1.0 - SHADE * (1.0 - np.clip(light, 0.0, 1.0))) * options.get("light", 1.0), 0.0, 1.0)
        empty = weight[..., 0] <= 0.0
        colour[empty] = colour[~empty].mean(axis=0) if (~empty).any() else 0.5   # no dark seams on far-off, blurred copies
        whole[y:y + h, x:x + w] = colour
        used += w * h
        if not options.get("flat"):
            for uv in copy.data.uv_layers.active.data:
                uv.uv = ((uv.uv.x * w + x) / wide, (uv.uv.y * h + y) / high)
        print(f"Painted {copy.name}: {triangles(copy.data)} triangles, {w} x {h} points, {time.time() - started:.0f} s")
    for thing in bpy.data.objects:
        thing.hide_viewport = False

    result = np.ones((high, wide, 4), np.float32)
    result[..., :3] = np.where(whole <= 0.0031308, whole * 12.92, 1.055 * np.power(np.maximum(whole, 1e-9), 1 / 2.4) - 0.055)
    image = bpy.data.images.new(picture, wide, high, alpha=False)
    image.pixels.foreach_set(result.ravel())
    path = os.path.join(bpy.app.tempdir, picture + ".png")
    image.filepath_raw = path
    image.file_format = "PNG"
    image.save()
    print(f"Picture {picture}: {wide} x {high}, {100 * used / (wide * high):.0f} % used")
    return path


def both_sides(copy):
    """A panel made with a front only is not there at all from behind: the same again, turned round."""
    mesh = copy.data
    back = mesh.copy()
    back.flip_normals()
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.from_mesh(back)
    bm.to_mesh(mesh)
    bm.free()


def piece(copy, own, start, end):
    """A piece of a panel, as long as the way from one place to another, put up there: its own first metres."""
    low, high = Vector(own.bound_box[0]), Vector(own.bound_box[6])
    middle = (low + high) / 2
    along = max((0, 1), key=lambda k: (own.matrix_world.to_3x3().col[k] * (high[k] - low[k])).length)
    ends = []
    for value in (low[along], high[along]):
        point = middle.copy()
        point[along], point.z = value, low.z
        ends.append(own.matrix_world @ point)

    def frame(a, b):
        way = Vector((b.x - a.x, b.y - a.y, 0.0)).normalized()
        up = Vector((0.0, 0.0, 1.0))
        side = up.cross(way)
        return Matrix(((way.x, side.x, up.x, a.x), (way.y, side.y, up.y, a.y), (way.z, side.z, up.z, a.z), (0.0, 0.0, 0.0, 1.0)))

    a, b = Vector((*start, ends[0].z)), Vector((*end, ends[0].z))
    mesh = copy.data.copy()
    mesh.transform(frame(*ends).inverted())
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=((b - a).length, 0.0, 0.0), plane_no=(1.0, 0.0, 0.0), clear_outer=True)
    bmesh.ops.triangulate(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()
    mesh.transform(frame(a, b))
    return mesh


def glass():
    """Nearly clear glass: the game takes how see-through a thing is from its picture."""
    image = bpy.data.images.new("Props_Glass", 8, 8, alpha=True)
    image.pixels.foreach_set(np.tile(np.array((0.86, 0.93, 0.96, 0.16), np.float32), 64))
    path = os.path.join(bpy.app.tempdir, "Props_Glass.png")
    image.filepath_raw = path
    image.file_format = "PNG"
    image.save()
    image = bpy.data.images.load(path)
    image.pack()
    material = look("clear glass", image=image, rough=0.1)
    texture = next(n for n in material.node_tree.nodes if n.type == "TEX_IMAGE")
    node = next(n for n in material.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    material.node_tree.links.new(texture.outputs["Alpha"], node.inputs["Alpha"])
    material.surface_render_method = "BLENDED"
    return material


def look(name, image=None, colour=None, glow=None, rough=0.75):
    material = bpy.data.materials.new(name)
    material.use_nodes = True
    node = next(n for n in material.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    node.inputs["Roughness"].default_value = rough
    if image is not None:
        texture = material.node_tree.nodes.new("ShaderNodeTexImage")
        texture.image = image
        material.node_tree.links.new(texture.outputs["Color"], node.inputs["Base Color"])
    elif colour is not None:
        node.inputs["Base Color"].default_value = (*colour, 1.0)
    if glow is not None:
        node.inputs["Emission Color"].default_value = (*glow, 1.0)
        node.inputs["Emission Strength"].default_value = 1.0
    return material


# ---------------------------------------------------------------- the work


def leave_out():
    gone = [thing for thing in bpy.data.objects if added(thing)]
    print(f"Added models left out: {sorted(groups_of_added())} ({len(gone)} objects)")
    for thing in gone:
        bpy.data.objects.remove(thing)


def only_added():
    groups = groups_of_added()
    other = option("--except")
    if other:
        with bpy.data.libraries.load(os.path.abspath(other)) as (there, _):
            names = set(there.objects)
        groups = {name: things for name, things in groups.items() if name not in names}
    print("Added models:", {name: len(things) for name, things in sorted(groups.items())})
    if not groups:
        sys.exit("Error: no added models found")
    chosen = {thing for things in groups.values() for thing in things}
    for thing in list(bpy.data.objects):   # the map itself is only in the way here
        if thing.type != "EMPTY" and thing not in chosen:
            bpy.data.objects.remove(thing)
    home = bpy.data.collections.new("Light copies")
    scene.collection.children.link(home)

    def put(name, mesh, material=None):
        thing = bpy.data.objects.new(name, mesh)
        home.objects.link(thing)
        if material is not None:
            mesh.materials.clear()
            mesh.materials.append(material)
        mesh.shade_smooth()
        mesh.set_sharp_from_angle(angle=math.radians(38))
        return thing

    def lit_evenly(thing):
        """Big flat faces are lit as flat ones, not bent by the narrow ones at their edges."""
        thing.data = through(thing.data, ("WEIGHTED_NORMAL", {"mode": "FACE_AREA", "weight": 60, "keep_sharp": True}))

    report, copies, twins, finished, known, names = {}, [], [], [], {}, {}
    for name, things in sorted(groups.items()):
        options = dict(SPECIAL.get(model_name(name), {}))
        whole = size_of([world_mesh(t, bare=True) for t in things] if len(things) < 40 else [world_mesh(t) for t in things])
        slim = whole.x * whole.y < 0.06
        called = options.get("called") or model_name(name).replace(" ", "_")
        names[called] = names.get(called, 0) + 1
        if names[called] > 1 or sum(model_name(n) == model_name(name) for n in groups) > 1:
            called += f"_{names[called]}"
        litter = " Litter" if whole.z < 0.2 or slim and whole.z < 0.35 else ""
        report[called] = {"size": [round(v, 2) for v in whole], "before": 0}

        # The same model put down again: the first one's light copy, moved to this one's place.
        key = tuple(sorted(same_mesh(t) for t in things)) if len(things) == 1 else None
        if key is not None and key in known:
            first, own = known[key]
            twins.append((called + litter, first, things[0].matrix_world @ own.matrix_world.inverted()))
            continue

        kept, lit, clear = [], {}, []
        for thing in things:
            mesh = world_mesh(thing, bare=True)
            report[called]["before"] += triangles(world_mesh(thing)) if len(things) < 40 else triangles(mesh)
            own_name = model_name(thing.name)
            glow = next((v for k, v in options.get("lit", {}).items() if own_name.startswith(k)), None)
            node, see = surface(thing.material_slots[0].material) if thing.material_slots and thing.material_slots[0].material else (None, False)
            if glow is None and node is not None and node.type == "EMISSION":
                glow = (tuple(node.inputs["Color"].default_value[:3]), True)
            if any(word in own_name for word in options.get("skip", ())) or glow is None and size_of([mesh]).length < whole.length * 0.08:
                continue
            if glow is not None:
                lit.setdefault(glow, []).append((thing, mesh))
            elif see:
                clear.append((thing, mesh))
            else:
                kept.append((thing, mesh))

        faces = options.get("faces") or int(min(1200, max(250, 250 + 500 * whole.length)))
        shapes, own = [], [thing for thing, _ in kept]
        if options.get("boxes"):
            # One box is painted, and a box stands for every bundle (each fitted to its own bundle's size).
            first = kept[0][0]
            low, high = Vector(first.bound_box[0]), Vector(first.bound_box[6])
            mesh = box_round(low, high)
            mesh.transform(first.matrix_world)
            shapes, own = [mesh], [first]
            options["reach"], options["sharp"] = 0.008, 1.5
            copy = put(called + litter, joined(shapes, called))
            copies.append((copy, own, options))
            middle, across = (low + high) / 2, high - low
            places = []
            for thing, _ in kept[1:]:
                a, b = Vector(thing.bound_box[0]), Vector(thing.bound_box[6])
                fit = Matrix.LocRotScale((a + b) / 2, None, Vector([(b[k] - a[k]) / across[k] for k in range(3)])) @ Matrix.Translation(-middle)
                places.append(thing.matrix_world @ fit @ first.matrix_world.inverted())
            finished.append((copy, places))
            continue
        if options.get("shell"):
            cell = options["shell"]
            mesh = through(joined([m for _, m in kept], called), ("REMESH", {"mode": "VOXEL", "voxel_size": cell}))
            shapes = [lighter(mesh, faces)]
            options.setdefault("reach", cell * 2)
        else:
            weights = [math.sqrt(area_of(m)) for _, m in kept]
            for (thing, mesh), weight in zip(kept, weights):
                shapes.append(lighter(mesh, max(12, int(faces * weight / sum(weights)))))
        if options.get("straw"):
            for shape in shapes:
                for vertex, normal in zip(shape.vertices, [n.vector.copy() for n in shape.vertex_normals]):
                    vertex.co += normal * 0.012   # out to where the straws are thick
            own += [straws(thing) for thing, _ in kept if any(m.type == "PARTICLE_SYSTEM" for m in thing.modifiers)]
            options["reach"] = 0.035
        copy = put(called + litter, joined(shapes, called))
        if options.get("flat"):
            deep = min((0, 1), key=lambda k: size_of([copy.data])[k])
            seen_from_the_front(copy, deep)
        copies.append((copy, own, options))
        if key is not None:
            known[key] = (copy, things[0])
        for (colour, alone), found in lit.items():
            sheets = [t for t, _ in found if model_name(t.name).startswith(options.get("sheets", ("?",)))]
            mesh = joined([piece for t, m in found for piece in (two_sided(m, 200) if t in sheets else [lighter(m, 60 if alone else 120)])], called)
            if alone:
                put(f"{called} Glow", mesh, look(f"{called} glow", colour=colour, glow=colour))
            else:
                copies.append((put(f"{called} Lit", mesh), [t for t, _ in found], {"glow": colour, **options}))
        if clear:
            put(f"{called} Clear_Glass", joined([lighter(m, 60) for _, m in clear], called), glass())

    size, picture = [int(n) for n in option("--size", "2048").split("x")], option("--picture", "Props")
    path = painted(copies, picture, size[0], size[-1])
    image = bpy.data.images.load(path)
    image.pack()
    shared = look(picture, image=image)
    for copy, _, options in copies:
        if options.get("flat"):
            both_sides(copy)
        copy.data.materials.clear()
        copy.data.materials.append(look(f"{picture} lit", image=image, glow=options["glow"]) if "glow" in options else shared)
        lit_evenly(copy)
    for copy, _, options in copies:
        if options.get("blades"):   # nobody stumbles over them
            home.objects.link(bpy.data.objects.new(copy.name.split(" ")[0] + " Straws_Litter", blades(copy, options["blades"], image)))
    for copy, places in finished:   # the rest of a heap
        meshes = [copy.data]
        for place in places:
            mesh = copy.data.copy()
            mesh.transform(place)
            meshes.append(mesh)
        whole = joined(meshes, copy.name)
        points = [tuple(uv.uv) for mesh in meshes for uv in mesh.uv_layers.active.data]
        for uv, point in zip(whole.uv_layers.active.data, points):
            uv.uv = point
        whole.materials.append(shared)
        whole.shade_flat()
        copy.data = whole
    for name, first, place in twins:
        mesh = first.data.copy()
        mesh.transform(place)
        thing = bpy.data.objects.new(name, mesh)
        home.objects.link(thing)
    if option("--markers"):
        with open(option("--markers"), encoding="utf-8") as spec:
            fences = json.load(spec).get("fences", [])
        panel = next(((copy, own[0]) for copy, own, options in copies if options.get("flat")), None)
        for number, (start, end) in enumerate(fences, 1):
            home.objects.link(bpy.data.objects.new(f"Fence_Piece_{number}", piece(*panel, start, end)))
            print(f"Light copy: Fence_Piece_{number}: {start} to {end}")
    for thing in [t for t in bpy.data.objects if home not in t.users_collection]:
        bpy.data.objects.remove(thing)
    for thing in home.objects:
        thing.hide_render = False
    scene["models"] = True   # shared looks, and the faces are the right way out already (export_map_fbx.py)
    scene["adds"] = True
    for thing in sorted(home.objects, key=lambda t: t.name):
        entry = report.get(thing.name.split(" ")[0])
        if entry is not None:
            entry["after"] = entry.get("after", 0) + triangles(thing.data)
    for name, entry in sorted(report.items()):
        print(f"Light copy: {name}: {entry['before']} -> {entry.get('after', 0)} triangles, {entry['size']} m")
    print(f"Added models: {sum(e['before'] for e in report.values())} -> {sum(e.get('after', 0) for e in report.values())} triangles, {time.time() - started:.0f} s")


if bpy.context.object and bpy.context.object.mode != "OBJECT":
    bpy.ops.object.mode_set(mode="OBJECT")
wanted = option("--props")
if wanted == "none":
    leave_out()
elif wanted == "only":
    only_added()
if option("--save"):
    bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(option("--save")), copy=True)
