"""Makes the pictures of the boxes of Low Strike 1.22.8 (the Knife box, the White box, the LS box and the Glove box),
drawn like the Ice case's picture: a low-poly crate seen from the front and a little above, on a transparent
background, 1024 x 724 pixels, filling the picture.

    blender -b --factory-startup -P Tools/make_case_pictures.py [-- Gloves ...]

(after "--", only the boxes named are rendered; the .blend still gets them all)

It builds one crate (body, lid band, corner posts, chunky corners, an emblem plate on the front, a dark outline),
saves the scene to Art/Blender/boxes.blend (one collection per box) and renders each box to
Assets/Resources/Cases/KnifeCase.png, WhiteCase.png, LsCase.png and GlovesCase.png (the game loads Cases/<Id>Case).
The emblems are painted by Tools/paint2d.py: red crossed knives, a black printed mark, glowing cyan "LS" letters, a
white cube glove with a teal cuff. All original.
"""
import math
import os
import sys
import tempfile

import bpy
import numpy as np
from mathutils import Vector

sys.path.append(os.path.dirname(os.path.abspath(__file__)))
import paint2d as p2  # noqa: E402

PROJECT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
WIDTH, HEIGHT = 1024, 724        # as Assets/Resources/Cases/IceCase.png
W, D, H = 2.4, 1.25, 1.55        # the crate's width, depth and height (Blender units)


def linear(color):
    return tuple(c ** 2.2 for c in p2.hex_color(color)) + (1.0,)


# --------------------------------------------------------------------- the emblems (512 x 512, y up)

def knife_emblem():
    c = p2.Canvas(512, 512, p2.hex_color("#2B3037"))
    red, dark = p2.hex_color("#E0222C"), p2.hex_color("#6E0C12")
    c.stroke(p2.ellipse((256, 256), 226, 226, n=96), 24, red, closed=True)
    c.stroke(p2.ellipse((256, 256), 196, 196, n=96), 6, dark, closed=True)
    for sign in (-1, 1):                        # two knives crossed, blades up
        a = math.radians(90 + 40 * sign)
        d = np.array([math.cos(a), math.sin(a)])
        n = np.array([-d[1], d[0]])
        centre = np.array([256.0, 262.0])
        tip, heel = centre + d * 200, centre - d * 34
        blade = [heel + n * 36, heel + n * 36 + d * 150, tip, heel - n * 10 + d * 170, heel - n * 36]
        c.fill(blade, red)
        c.stroke([heel + d * 24 - n * 2, tip - d * 40 - n * 2], 8, dark)
        c.fill([heel - n * 62 + d * 8, heel + n * 62 + d * 8, heel + n * 62 - d * 16, heel - n * 62 - d * 16], red)
        grip = [heel - d * 16 + n * 24, heel - d * 16 - n * 24, heel - d * 120 - n * 27, heel - d * 120 + n * 27]
        c.fill(grip, dark)
        c.stroke(grip, 9, red, closed=True)
        c.disc(heel - d * 140, 22, red)
    return c


def white_emblem():
    c = p2.Canvas(512, 512, p2.hex_color("#F4F5F7"))
    black, grey = p2.hex_color("#141518"), p2.hex_color("#C3C8CF")
    c.stroke([(40, 40), (472, 40), (472, 472), (40, 472)], 14, grey, closed=True)
    for k, y in enumerate((150, 235, 320)):     # three printed chevrons, the lowest the boldest
        w = 46 - k * 8
        c.stroke([(130, y + 60), (256, y), (382, y + 60)], w, black)
    c.fill([(240, 400), (272, 400), (272, 432), (240, 432)], black)
    for x in (96, 416):
        c.disc((x, 96), 10, black)
        c.disc((x, 416), 10, black)
    return c


def ls_emblem():
    c = p2.Canvas(512, 512, p2.hex_color("#050607"))
    cyan = p2.hex_color("#00FFE9")
    c.stroke(p2.ellipse((256, 256), 214, 214, n=96), 10, tuple(v * 0.55 for v in cyan), closed=True)
    c.stroke([(128, 372), (124, 170), (226, 162)], 40, cyan)                               # L
    s = p2.smooth([(372, 360), (316, 372), (276, 336), (300, 284), (356, 262), (378, 210), (340, 158), (282, 164)], 16)
    c.stroke(s, 40, cyan)                                                                  # S
    return c


def gloves_emblem():
    c = p2.Canvas(512, 512, p2.hex_color("#1C2430"))
    white, shade, teal = p2.hex_color("#EEF1F4"), p2.hex_color("#B9C1CC"), p2.hex_color("#26BBAE")
    c.stroke(p2.ellipse((256, 256), 222, 222, n=96), 14, teal, closed=True)
    # A cube glove, palm to us, fingers up: the palm, four fingers, the thumb out to the left, a teal cuff.
    c.rect(170, 176, 342, 330, white)
    for k, (x, top) in enumerate(((186, 404), (229, 424), (272, 418), (315, 386))):
        c.rect(x - 16, 300, x + 16, top - 16, white)
        c.disc((x, top - 16), 16, white)
        if k < 3:   # the gap to the next finger
            c.stroke([(x + 21.5, 318), (x + 21.5, top - 40)], 5, shade)
    c.fill([(170, 300), (118, 352), (100, 336), (98, 318), (150, 262), (170, 246)], white)
    c.stroke([(170, 252), (150, 270)], 5, shade)
    c.stroke([(196, 214), (316, 214)], 6, shade)
    c.rect(160, 108, 352, 178, teal)
    for y in (126, 160):
        c.stroke([(166, y), (346, y)], 5, p2.hex_color("#167A72"))
    return c


# --------------------------------------------------------------------- the crate

def material(name, color, rough=0.45, metal=0.0, image=None, glow_image=None, glow=0.0, emission=None):
    mat = bpy.data.materials.new(name)
    if mat.node_tree is None:
        mat.use_nodes = True
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = linear(color)
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    mat.diffuse_color = linear(color)
    if image is not None:
        tex = nodes.new("ShaderNodeTexImage")
        tex.image = image
        links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
        if glow_image is not None:
            links.new(tex.outputs["Color"], bsdf.inputs["Emission Color"])
            bsdf.inputs["Emission Strength"].default_value = glow
    if emission is not None:
        bsdf.inputs["Emission Color"].default_value = linear(emission)
        bsdf.inputs["Emission Strength"].default_value = glow
    return mat


def block(name, size, location, mat, collection, bevel=0.04):
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=location)
    obj = bpy.context.active_object
    obj.name = name
    obj.scale = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    if bevel > 0:
        mod = obj.modifiers.new("Bevel", "BEVEL")
        mod.width, mod.segments, mod.limit_method = bevel, 1, "NONE"
    obj.data.materials.append(mat)
    for c in obj.users_collection:
        c.objects.unlink(obj)
    collection.objects.link(obj)
    return obj


def crate(box_id, look, folder):
    """One crate in its own collection; returns the collection."""
    collection = bpy.data.collections.new(box_id)
    bpy.context.scene.collection.children.link(collection)
    body = material(box_id + " body", *look["body"])
    trim = material(box_id + " trim", *look["trim"])
    corner = material(box_id + " corner", *look["corner"])
    emblem_path = os.path.join(folder, box_id + "_emblem.png")
    look["emblem"]().save_png(emblem_path)
    image = bpy.data.images.load(emblem_path)
    image.pack()
    plate = material(box_id + " emblem", "#FFFFFF", 0.35, 0.1, image, image if look.get("glow") else None, look.get("glow", 0.0))
    outline = material(box_id + " outline", "#0A0B0D", 1.0)
    outline.use_backface_culling = True
    parts = [
        block("Body", (W, D, H), (0, 0, H / 2), body, collection, 0.03),
        block("Lid band", (W + 0.08, D + 0.08, 0.15), (0, 0, H * 0.64), trim, collection),
        block("Top band", (W + 0.06, D + 0.06, 0.12), (0, 0, H - 0.06), trim, collection),
        block("Bottom band", (W + 0.06, D + 0.06, 0.14), (0, 0, 0.07), trim, collection),
        block("Lid top", (W - 0.16, D - 0.16, 0.05), (0, 0, H + 0.01), body, collection, 0.02),
        block("Plate", (0.86, 0.04, 0.86), (0, -D / 2 - 0.07, H * 0.53), plate, collection, 0.0),
        block("Plate frame", (1.02, 0.05, 1.02), (0, -D / 2 - 0.04, H * 0.53), corner, collection, 0.03),
    ]
    for sx in (-1, 1):
        for sy in (-1, 1):
            parts.append(block("Post", (0.2, 0.2, H), (sx * (W / 2 - 0.06), sy * (D / 2 - 0.06), H / 2), trim, collection))
            for z in (0.16, H - 0.16):
                parts.append(block("Corner", (0.36, 0.36, 0.36), (sx * (W / 2 - 0.02), sy * (D / 2 - 0.02), z), corner, collection, 0.07))
    if look.get("lines"):
        line = material(box_id + " light", look["lines"], 0.3, 0.0, emission=look["lines"], glow=2.5)
        for z in (H * 0.64 - 0.045, H * 0.64 + 0.045):
            parts.append(block("Light line", (W - 0.5, 0.02, 0.024), (0, -D / 2 - 0.05, z), line, collection, 0.0))
    # The plate's picture faces the front (-y) the right way up.
    mesh = parts[5].data
    uv = mesh.uv_layers.active.data
    for poly in mesh.polygons:
        if poly.normal.y < -0.9:
            for li in poly.loop_indices:
                co = mesh.vertices[mesh.loops[li].vertex_index].co
                uv[li].uv = (co.x / 0.86 + 0.5, co.z / 0.86 + 0.5)
    # A dark outline round every part (an inverted hull, as a cartoon's ink line).
    for obj in parts:
        obj.data.materials.append(outline)
        mod = obj.modifiers.new("Outline", "SOLIDIFY")
        mod.thickness, mod.offset, mod.use_flip_normals = 0.035, 1.0, True
        mod.material_offset = len(obj.data.materials) - 1
    return collection


LOOKS = {
    "Knife": {"body": ("#525A65", 0.36, 0.5), "trim": ("#C3151E", 0.4, 0.2), "corner": ("#6A727D", 0.32, 0.55),
              "emblem": knife_emblem},
    "White": {"body": ("#F1F3F6", 0.32, 0.0), "trim": ("#C2C7CF", 0.35, 0.1), "corner": ("#DADDE2", 0.3, 0.15),
              "emblem": white_emblem},
    "Ls": {"body": ("#0C0E11", 0.4, 0.3), "trim": ("#1A1F26", 0.38, 0.4), "corner": ("#2A3038", 0.35, 0.45),
           "emblem": ls_emblem, "glow": 2.0, "lines": "#00FFE9"},
    "Gloves": {"body": ("#3B4757", 0.4, 0.25), "trim": ("#1FA89C", 0.38, 0.15), "corner": ("#5C6878", 0.34, 0.4),
               "emblem": gloves_emblem},
}


def main():
    for obj in list(bpy.data.objects):          # the factory scene's cube, camera and light
        bpy.data.objects.remove(obj)
    scene = bpy.context.scene
    folder = tempfile.mkdtemp(prefix="cases_")
    collections = {box: crate(box, look, folder) for box, look in LOOKS.items()}

    scene.render.engine = "BLENDER_EEVEE"
    scene.eevee.taa_render_samples = 64
    scene.view_settings.view_transform = "Standard"
    scene.render.film_transparent = True
    scene.render.resolution_x, scene.render.resolution_y = WIDTH, HEIGHT
    scene.render.image_settings.color_mode = "RGBA"
    world = bpy.data.worlds.new("World")
    scene.world = world
    if world.node_tree is None:
        world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.32, 0.34, 0.38, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.6
    for name, rot, energy in (("Key", (math.radians(48), 0, math.radians(-32)), 3.4),
                              ("Fill", (math.radians(62), 0, math.radians(40)), 1.2),
                              ("Rim", (math.radians(-55), 0, math.radians(10)), 1.6)):
        light = bpy.data.lights.new(name, "SUN")
        light.energy, light.angle = energy, math.radians(6)
        obj = bpy.data.objects.new(name, light)
        obj.rotation_euler = rot
        scene.collection.objects.link(obj)

    cam_data = bpy.data.cameras.new("Camera")
    cam_data.type = "ORTHO"
    cam = bpy.data.objects.new("Camera", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam
    tilt = math.radians(12)
    cam.location = (0, -20 * math.cos(tilt), H / 2 + 20 * math.sin(tilt))
    cam.rotation_euler = (Vector((0, 0, H / 2)) - Vector(cam.location)).to_track_quat("-Z", "Y").to_euler()

    # Frame the crate: its corners seen by the camera, a little margin, centred.
    bpy.context.view_layer.update()
    inv = cam.matrix_world.inverted()
    pts = []
    for obj in collections["Knife"].objects:
        for v in obj.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh().vertices:
            pts.append(inv @ (obj.matrix_world @ v.co))
    xs, ys = [p.x for p in pts], [p.y for p in pts]
    span_x, span_y = max(xs) - min(xs), max(ys) - min(ys)
    scale = max(span_x, span_y * WIDTH / HEIGHT) * 1.015
    cam_data.ortho_scale = scale
    cam_data.shift_x = (max(xs) + min(xs)) / 2 / scale
    cam_data.shift_y = (max(ys) + min(ys)) / 2 / scale

    out_dir = os.path.join(PROJECT, "Assets", "Resources", "Cases")
    only = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    for box, collection in collections.items():
        if only and box not in only:
            continue
        for other in collections.values():
            other.hide_render = other is not collection
        scene.render.filepath = os.path.join(out_dir, box + "Case.png")
        bpy.ops.render.render(write_still=True)
        print("Rendered", scene.render.filepath)
    for collection in collections.values():
        collection.hide_render = False
    for i, collection in enumerate(collections.values()):   # side by side in the .blend
        for obj in collection.objects:
            obj.location.x += (i - 1.5) * 3.2
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(PROJECT, "Art", "Blender", "boxes.blend"), check_existing=False)
    print("Saved Art/Blender/boxes.blend")


main()
