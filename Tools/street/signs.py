"""Everything on the Street map that has letters or a drawing on it: one picture, Art/Textures/street_Signs.png (and
the see-through graffiti, street_Decal_Graffiti.png), drawn by Blender itself (flat boards and text objects seen straight from above). The words are Ukrainian, as on a street in
Ukraine; the firms, the number plates and the street's name are made up.
"""
import math
import os

import bpy
from mathutils import Vector

from blender_build import textures_dir

ACROSS, HIGH = 1024, 1024
# name: (left, top, right, bottom) in the picture, pixels
PLACES = {
    "lorry": (0, 0, 1024, 192),            # the lorry's side: 16 : 3
    "police": (0, 200, 384, 296),          # 4 : 1
    "shop": (400, 200, 1008, 296),         # over the shop's door
    "street": (0, 304, 320, 384),          # the street's name plate, 4 : 1
    "number_7": (328, 304, 408, 384),
    "number_9": (416, 304, 496, 384),
    "plate_1": (504, 304, 760, 360), "plate_2": (768, 304, 1024, 360), "plate_3": (504, 368, 760, 424), "plate_4": (768, 368, 1024, 424),
    "stop": (0, 392, 160, 552),            # the bus stop's sign
    "no_entry": (168, 392, 328, 552),
    "road_works": (336, 392, 496, 552),
    "timetable": (504, 432, 664, 656),
    "poster_1": (672, 432, 832, 656), "poster_2": (840, 432, 1000, 656),
    "picture_1": (0, 560, 160, 656), "picture_2": (168, 560, 328, 656), "picture_3": (336, 560, 496, 656),
    "clock": (0, 864, 128, 992), "calendar": (136, 864, 264, 992), "tv": (272, 864, 464, 992), "crate": (472, 864, 664, 992),
    "ambulance": (672, 864, 1008, 992),
}


GRAFFITI = {"graffiti_1": (0, 0, 512, 192), "graffiti_2": (512, 0, 1024, 192)}   # street_Decal_Graffiti.png, see-through


def uv(name):
    """The picture's part as (u0, v0, u1, v1) for Model.card."""
    places, high = (GRAFFITI, 192) if name in GRAFFITI else (PLACES, HIGH)
    x0, y0, x1, y1 = places[name]
    e = 0.75   # just inside, so the neighbours do not show at its edges
    return ((x0 + e) / ACROSS, 1.0 - (y1 - e) / high, (x1 - e) / ACROSS, 1.0 - (y0 + e) / high)


def _colour(code):
    """A colour as seen, as the light Blender counts with."""
    seen = (int(code[i:i + 2], 16) / 255.0 for i in (1, 3, 5))
    return tuple(c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4 for c in seen)


class _Board:
    """A place on the picture to draw on: x to the right and y up from its lower left corner, in pixels."""

    def __init__(self, scene, name):
        self.scene = scene
        places, high = (GRAFFITI, 192) if name in GRAFFITI else (PLACES, HIGH)
        x0, y0, x1, y1 = places[name]
        self.x, self.y, self.w, self.h = x0, high - y1, x1 - x0, y1 - y0
        self.level = 0.0

    def _keep(self, thing, colour):
        r, g, b = _colour(colour)
        thing.color = (r, g, b, 1.0)
        self.level += 0.02
        thing.location.z = self.level
        self.scene.collection.objects.link(thing)
        return thing

    def shape(self, points, colour):
        mesh = bpy.data.meshes.new("sign")
        mesh.from_pydata([(self.x + x, self.y + y, 0.0) for x, y in points], [], [list(range(len(points)))])
        return self._keep(bpy.data.objects.new("sign", mesh), colour)

    def box(self, x0, y0, x1, y1, colour):
        return self.shape([(x0, y0), (x1, y0), (x1, y1), (x0, y1)], colour)

    def fill(self, colour):
        return self.box(0, 0, self.w, self.h, colour)

    def disc(self, x, y, r, colour, squash=1.0, sides=40):
        return self.shape([(x + r * math.cos(2 * math.pi * k / sides), y + r * squash * math.sin(2 * math.pi * k / sides)) for k in range(sides)], colour)

    def text(self, words, x, y, size, colour, align="CENTER", wide=None, turn=0.0, shear=0.0, thick=0.0):
        """Words in the middle of (x, y); wide: squeezed to at most this many pixels."""
        curve = bpy.data.curves.new("sign", "FONT")
        curve.body = words
        curve.size = size
        curve.align_x, curve.align_y = align, "CENTER"
        curve.shear = shear
        curve.offset = thick
        thing = bpy.data.objects.new("sign", curve)
        thing.location = (self.x + x, self.y + y, 0.0)
        thing.rotation_euler.z = math.radians(turn)
        self._keep(thing, colour)
        if wide:
            bpy.context.view_layer.update()
            if thing.dimensions.x > wide:
                thing.scale.x = wide / thing.dimensions.x
        return thing


def _apple(board, x, y, r, colour="#C8281F"):
    board.disc(x - 0.33 * r, y, 0.72 * r, colour, 1.15)
    board.disc(x + 0.33 * r, y, 0.72 * r, colour, 1.15)
    board.shape([(x - 0.06 * r, y + 0.55 * r), (x + 0.06 * r, y + 0.55 * r), (x + 0.16 * r, y + 1.25 * r), (x + 0.02 * r, y + 1.25 * r)], "#5B3C23")
    board.shape([(x + 0.1 * r, y + 0.85 * r), (x + 0.45 * r, y + 0.78 * r), (x + 0.85 * r, y + 1.15 * r), (x + 0.42 * r, y + 1.22 * r)], "#58A03C")
    board.disc(x - 0.55 * r, y + 0.3 * r, 0.16 * r, "#EE8A7E", 1.5)


def _bus(board, x, y, w, colour, windows):
    h = w * 0.5
    board.box(x - w / 2, y - h / 2, x + w / 2, y + h / 2, colour)
    for k in range(4):
        a = x - w / 2 + w * (0.05 + 0.235 * k)
        board.box(a, y + h * 0.02, a + w * 0.19, y + h * 0.36, windows)
    for k in (-0.3, 0.3):
        board.disc(x + k * w, y - h / 2, w * 0.09, colour)
        board.disc(x + k * w, y - h / 2, w * 0.045, windows)


def draw():
    """Makes both pictures."""
    scene = bpy.data.scenes.new("Signs")
    _signs(scene)
    _picture(scene, "street_Signs.png", HIGH, False)
    scene = bpy.data.scenes.new("Graffiti")
    _graffiti(scene)
    _picture(scene, "street_Decal_Graffiti.png", 192, True)


def _graffiti(scene):
    b = _Board(scene, "graffiti_1")
    for colour, thick in (("#1B1C20", 6.0), ("#3FA7D6", 1.5)):
        b.text("LOW", 128, 104, 128, colour, turn=6, shear=0.2, thick=thick, wide=226)
    for colour, thick in (("#1B1C20", 6.0), ("#F27A2C", 1.5)):
        b.text("STRIKE", 368, 92, 112, colour, turn=6, shear=0.2, thick=thick, wide=256)
    b = _Board(scene, "graffiti_2")
    b.text("ТУТ БУВ КІТ", 196, 96, 84, "#26282D", turn=-4, thick=2.0, wide=350)
    b.disc(436, 90, 42, "#26282D")
    b.shape([(398, 104), (406, 158), (430, 130)], "#26282D")
    b.shape([(474, 104), (466, 158), (442, 130)], "#26282D")
    b.disc(420, 98, 8, "#D6E04A")
    b.disc(452, 98, 8, "#D6E04A")


def _signs(scene):
    b = _Board(scene, "lorry")
    b.fill("#2C5F9C")
    b.shape([(0, 0), (420, 0), (300, 192), (0, 192)], "#244E82")
    b.shape([(430, 0), (452, 0), (332, 192), (310, 192)], "#F2C81E")
    _apple(b, 132, 84, 58)
    b.text("ЯБЛУКА", 716, 112, 112, "#F4F1E6", wide=500, thick=1.5)
    b.text("із саду на вулиці Садовій", 716, 38, 38, "#F2C81E", wide=500)

    b = _Board(scene, "police")
    b.fill("#1D3E8C")
    b.text("ПОЛІЦІЯ", 192, 48, 84, "#F4F6F8", wide=350, thick=1.0)
    b = _Board(scene, "ambulance")
    b.fill("#F2F4F3")
    b.box(18, 44, 98, 84, "#D2382E")
    b.box(38, 24, 78, 104, "#D2382E")
    b.text("ШВИДКА", 218, 64, 62, "#D2382E", wide=220, thick=0.8)
    b = _Board(scene, "shop")
    b.fill("#2E6B45")
    b.box(6, 6, 602, 90, "#357A50")
    b.text("ПРОДУКТИ", 304, 48, 78, "#F5EFD8", wide=560, thick=0.8)
    b = _Board(scene, "street")
    b.fill("#F0F2F4")
    b.box(4, 4, 316, 76, "#1C4FA8")
    b.text("вул. Садова", 160, 40, 46, "#F4F6F8", wide=290)
    for name, words in (("number_7", "7"), ("number_9", "9")):
        b = _Board(scene, name)
        b.fill("#F0F2F4")
        b.box(4, 4, 76, 76, "#1C4FA8")
        b.text(words, 40, 40, 64, "#F4F6F8")
    for name, words in (("plate_1", "AP 7 LOW ST"), ("plate_2", "AP 9 RIKE"), ("plate_3", "SAD 0 VA"), ("plate_4", "YAB 1 UKO")):
        b = _Board(scene, name)
        b.fill("#1A1C20")
        b.box(3, 3, 253, 53, "#EEF1F3")
        b.box(3, 28, 30, 53, "#2A66C8")
        b.box(3, 3, 30, 28, "#F2C81E")
        b.text(words, 142, 28, 40, "#17181B", wide=206, thick=0.4)

    b = _Board(scene, "stop")
    b.fill("#1C4FA8")
    b.box(6, 6, 154, 154, "#F0F2F4")
    b.box(12, 12, 148, 148, "#1C4FA8")
    b.box(26, 44, 134, 140, "#F0F2F4")
    _bus(b, 80, 96, 86, "#17181B", "#F0F2F4")
    b.text("ЗУПИНКА", 80, 27, 25, "#F0F2F4", wide=124)
    b = _Board(scene, "no_entry")
    b.fill("#8B9096")
    b.disc(80, 80, 78, "#F0F2F4")
    b.disc(80, 80, 73, "#C8261F")
    b.box(28, 66, 132, 94, "#F0F2F4")
    b = _Board(scene, "road_works")
    b.fill("#8B9096")
    b.shape([(4, 12), (156, 12), (80, 152)], "#C8261F")
    b.shape([(24, 24), (136, 24), (80, 128)], "#F4E9A8")
    b.shape([(56, 32), (112, 32), (86, 58)], "#17181B")
    b.disc(72, 84, 8, "#17181B")
    b.shape([(62, 34), (70, 34), (76, 74), (66, 76)], "#17181B")
    b.shape([(72, 70), (76, 62), (102, 46), (104, 50)], "#17181B")

    b = _Board(scene, "timetable")
    b.fill("#E9E6DA")
    b.box(0, 186, 160, 224, "#1C4FA8")
    b.text("7   12   40", 80, 205, 26, "#F0F2F4", wide=140)
    for k in range(9):
        b.box(12, 164 - k * 18, 52, 172 - k * 18, "#55585E")
        b.box(64, 164 - k * 18, 148, 172 - k * 18, "#A3A6AA")
    b = _Board(scene, "poster_1")
    b.fill("#E8B83A")
    b.box(0, 0, 160, 60, "#9C2B2B")
    _apple(b, 80, 128, 40)
    b.text("СВЯТО\nЯБЛУК", 80, 30, 26, "#F5EFD8", wide=140)
    b = _Board(scene, "poster_2")
    b.fill("#24303C")
    b.disc(80, 142, 50, "#D8473A")
    b.shape([(0, 60), (52, 128), (92, 86), (124, 118), (160, 74), (160, 60)], "#141C24")
    b.text("LOW STRIKE", 80, 34, 30, "#F2C81E", wide=140)

    b = _Board(scene, "picture_1")     # a field of sunflowers under a blue sky
    b.fill("#6A4529")
    b.box(7, 7, 153, 89, "#8CC0E6")
    b.box(7, 7, 153, 44, "#5E8F3A")
    for k in range(22):
        x, y = 14 + (k * 37) % 134, 12 + (k * 23) % 30
        b.disc(x, y, 5, "#EDB421", sides=9)
        b.disc(x, y, 2.2, "#5B3C23", sides=8)
    b = _Board(scene, "picture_2")     # mountains and a lake
    b.fill("#C9973F")
    b.box(7, 7, 153, 89, "#F2C79A")
    b.shape([(7, 34), (46, 74), (78, 44), (112, 80), (153, 38), (153, 34)], "#6C6F9A")
    b.box(7, 7, 153, 34, "#5D8FB0")
    b.disc(118, 70, 0.1, "#F2C79A")
    b = _Board(scene, "picture_3")     # a cat
    b.fill("#4F6B8A")
    b.box(7, 7, 153, 89, "#E8DCC4")
    b.disc(80, 34, 30, "#D98E3C", 0.9)
    b.disc(80, 58, 20, "#D98E3C")
    b.shape([(62, 66), (64, 88), (78, 76)], "#D98E3C")
    b.shape([(98, 66), (96, 88), (82, 76)], "#D98E3C")
    b.disc(73, 60, 3, "#26282D")
    b.disc(87, 60, 3, "#26282D")

    b = _Board(scene, "clock")
    b.fill("#C9B28A")
    b.disc(64, 64, 62, "#6A4529")
    b.disc(64, 64, 54, "#F4F1E6")
    for k in range(12):
        a = math.radians(30 * k)
        b.disc(64 + 45 * math.sin(a), 64 + 45 * math.cos(a), 3, "#26282D", sides=8)
    b.shape([(61, 60), (67, 60), (65, 98), (63, 98)], "#26282D")
    b.shape([(62, 61), (66, 67), (92, 78), (92, 75)], "#26282D")
    b = _Board(scene, "calendar")
    b.fill("#F4F1E6")
    b.box(0, 96, 128, 128, "#C8261F")
    b.text("СЕРПЕНЬ", 64, 112, 24, "#F4F1E6", wide=110)
    for k in range(31):
        x, y = 12 + (k % 7) * 16, 80 - (k // 7) * 16
        b.box(x, y, x + 10, y + 9, "#C8261F" if k % 7 == 6 else "#6C7076")
    b = _Board(scene, "tv")            # what is on: the evening news about the crash
    b.fill("#1E3A5C")
    b.box(0, 0, 192, 34, "#C8261F")
    b.text("ДТП НА САДОВІЙ", 96, 17, 24, "#F4F6F8", wide=176)
    b.box(28, 48, 104, 66, "#D9A92A")
    b.shape([(44, 66), (54, 84), (82, 84), (92, 66)], "#D9A92A")
    b.disc(46, 48, 9, "#17181B")
    b.disc(86, 48, 9, "#17181B")
    b.box(100, 56, 170, 90, "#DDE0E2")
    b.disc(116, 54, 9, "#17181B")
    b.disc(154, 54, 9, "#17181B")
    b = _Board(scene, "crate")
    b.fill("#B58A56")
    _apple(b, 96, 66, 34)
    b.text("САД", 96, 18, 26, "#5B3C23")


def _picture(scene, name, high, see_through):
    """Photographs the scene from straight above, in flat colours, and throws it away."""
    window = bpy.context.window
    before = window.scene if window else None
    if window:
        window.scene = scene
    eye = bpy.data.cameras.new("Signs")
    eye.type = "ORTHO"
    eye.ortho_scale = ACROSS
    eye.clip_end = 200.0
    camera = bpy.data.objects.new("Signs", eye)
    camera.location = Vector((ACROSS / 2, high / 2, 100.0))
    scene.collection.objects.link(camera)
    scene.camera = camera
    render = scene.render
    render.engine = "BLENDER_WORKBENCH"
    render.resolution_x, render.resolution_y, render.resolution_percentage = ACROSS, high, 100
    render.film_transparent = see_through
    render.dither_intensity = 0.0
    shading = scene.display.shading
    shading.light, shading.color_type = "FLAT", "OBJECT"
    scene.display.render_aa = "16"
    scene.view_settings.view_transform = "Standard"
    render.image_settings.file_format = "PNG"
    render.image_settings.color_mode = "RGBA" if see_through else "RGB"
    render.filepath = os.path.join(textures_dir(), name)
    bpy.ops.render.render(write_still=True, scene=scene.name)
    if window:
        window.scene = before
    for thing in list(scene.collection.objects):
        bpy.data.objects.remove(thing, do_unlink=True)
    bpy.data.scenes.remove(scene)
