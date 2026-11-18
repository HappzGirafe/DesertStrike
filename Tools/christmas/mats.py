"""Materials and objects for the Christmas decorations (Tools/christmas_dress.py).

Every new thing goes into an object named for what it is ("Xmas_Fir", "Xmas_Lights_Glow", ...), one material each,
because the game reads the name: names with Leaves, Glow or Trim (and the other words in geometry.SEE_THROUGH) get
no collider, every other name is solid (ModelMap.IsSolid). part(name) gives the Builder that adds pieces to that
object; finish() writes them all back and removes objects that stayed empty (an item left out of this version).
"""
import os

import bpy

import palette
from blender_build import Builder, material, new_object, textures_dir
from geometry import is_solid

WHITE = (1.0, 1.0, 1.0)
GLOW = ("christmas_Palette.png", WHITE)                     # bulbs, lanterns, stars: each glows in its own colour
# The snow on the big tree's lowest boughs catches the light of its bulbs, and the huts' pale planks the light of
# their eave lights: a faint warm glow (on the skirt its own picture times this colour, so snow glows more than
# needles). It lights only the background, not a player standing in front of it: at night players were dark on dark
# there (the gameplay review asked for 2:1; ContrastTest measured 1.3-1.5:1 for a Terrorist with snow and pale planks
# alone). The huts' glow is a plain colour: a glow picture of their own would be exported as Xmas_Hut_glow.png, the
# same file on Windows as the shelves' Xmas_Hut_Glow.png.
SKIRT_GLOW = ("christmas_Fir_Skirt.png", (0.15, 0.14, 0.12))
HUT_GLOW = (0.1, 0.092, 0.078)
# The crib's figures, its straw and its manger glow faintly in their own colours (the palette times this colour),
# the same trick as the skirt's and the huts' glow: under the crib's roof only the dim sky light reached them, so
# Mary and Joseph were dark-blue blocks in a dark shed (the visual review, fix round 2). The crib's walls are the
# huts' pale planks with the huts' glow, and inside, panels on the back and side walls glow warm as if the lantern
# lit them, so the figures stand in front of warm lit wood as darker shapes.
FIGURE_GLOW = ("christmas_Palette.png", (0.3, 0.27, 0.22))
CRIB_GLOW = ("christmas_Hut_Planks.png", (0.55, 0.42, 0.26))
# Behind the bombsites at night (the gameplay review, fix round 2): the church's south side behind site B (the moon,
# from the west-north-west, never reaches it), the barn's north and west walls behind site A and the crates on the
# sites were about as dark as a player's clothes, so whoever held still or planted there was nearly invisible. Those
# faces get looks of their own (dress_village.edit splits them off, as the hay's snowy tops) that glow faintly in
# their own picture's colours, as if floodlit for Christmas: the stone's and the planks' light and shade stay, a
# player in front of them is about twice as dark as they are (measured in the game with Tools/christmas/
# ContrastTest.cs). The barn's red planks also get some hoarfrost (textures_props.barn_frost): red alone would have
# to glow a vivid red to be that bright.
CHURCH_GLOW = (0.36, 0.31, 0.24)          # times village_Wall_Stone.png (the church's south and east faces, the tower's south)
BARN_GLOW = (0.36, 0.32, 0.27)            # times christmas_Barn_Frost.png (the barn's north and west walls)
CRATE_GLOW = (0.33, 0.29, 0.24)           # times christmas_Crate_Wood.png (every crate: one look for them all)

# Object name: (picture in Art/Textures or a plain sRGB colour, smoothness, metallic, glow). A glow is
# (glow picture, colour it is multiplied by) or a plain colour.
LOOKS = {
    # solid
    "Xmas_Fir": ("christmas_Fir.png", 0.08, 0.0, None),
    "Xmas_Fir_Skirt": ("christmas_Fir_Skirt.png", 0.08, 0.0, SKIRT_GLOW),
    "Xmas_Fir_Bark": ("christmas_Tree_Bark.png", 0.05, 0.0, None),
    "Xmas_Plinth": ("village_Wall_Stone.png", 0.08, 0.0, None),
    "Xmas_Gift": ("christmas_Gift.png", 0.25, 0.0, None),
    "Xmas_Hut": ("christmas_Hut_Planks.png", 0.06, 0.0, HUT_GLOW),
    "Xmas_Hut_Roof": ("christmas_Hut_Roof.png", 0.15, 0.0, None),
    "Xmas_Hut_Sign": ("christmas_Hut_Sign.png", 0.1, 0.0, ("christmas_Hut_Sign_glow.png", WHITE)),
    "Snowman": ("christmas_Snow.png", 0.2, 0.0, None),
    "Snowman_Hat": ("christmas_Palette.png", 0.15, 0.0, None),
    "Candy_Cane": ("christmas_Candy_Cane.png", 0.45, 0.0, None),
    "Sleigh": ("christmas_Palette.png", 0.35, 0.0, None),
    "Reindeer": ("christmas_Palette.png", 0.1, 0.0, None),
    "Lamp_Post": ("christmas_Palette.png", 0.3, 0.4, None),
    "Nativity": ("christmas_Hut_Planks.png", 0.06, 0.0, HUT_GLOW),
    "Nativity_Roof": ("christmas_Hut_Roof.png", 0.15, 0.0, None),
    "Nativity_Figures": ("christmas_Palette.png", 0.1, 0.0, FIGURE_GLOW),
    # see-through (no collider)
    "Xmas_Lights_Glow": ("christmas_Palette.png", 0.3, 0.0, GLOW),
    "Xmas_Star_Glow": ("christmas_Palette.png", 0.3, 0.0, GLOW),
    "Lamp_Glow": ("christmas_Palette.png", 0.3, 0.0, GLOW),
    "Nativity_Glow": ("christmas_Palette.png", 0.3, 0.0, GLOW),
    "Nativity_Wall_Glow": ("christmas_Hut_Planks.png", 0.06, 0.0, CRIB_GLOW),
    "Reindeer_Nose_Glow": ("christmas_Palette.png", 0.3, 0.0, GLOW),
    "Xmas_Bauble_Glow": ("christmas_Palette.png", 0.5, 0.2, ("christmas_Palette.png", (0.4, 0.4, 0.4))),
    "Xmas_Hut_Glow": ("christmas_Hut_Shelves.png", 0.1, 0.0, ("christmas_Hut_Shelves_glow.png", (0.8, 0.8, 0.8))),
    "Xmas_Wire_Trim": ("christmas_Palette.png", 0.2, 0.0, None),
    "Xmas_Garland_Leaves": ("christmas_Fir_Needles.png", 0.08, 0.0, None),
    "Xmas_Boughs_Leaves": ("christmas_Fir_Skirt.png", 0.08, 0.0, SKIRT_GLOW),
    "Wreath_Leaves": ("christmas_Fir_Needles.png", 0.08, 0.0, None),
    "Wreath_Trim": ("christmas_Palette.png", 0.3, 0.0, None),
    "Icicle_Trim": ((0.81, 0.9, 0.96), 0.55, 0.0, None),
    "Xmas_Goods_Trim": ("christmas_Palette.png", 0.2, 0.0, None),
    "Xmas_Ribbon_Trim": ("christmas_Palette.png", 0.35, 0.0, None),
    "Snowman_Trim": ("christmas_Palette.png", 0.15, 0.0, None),
    "Candy_Cane_Trim": ("christmas_Candy_Cane.png", 0.45, 0.0, None),
    "Reindeer_Trim": ("christmas_Palette.png", 0.15, 0.0, None),
    "Lamp_Trim": ("christmas_Palette.png", 0.3, 0.4, None),
    "Nativity_Trim": ("christmas_Palette.png", 0.1, 0.0, FIGURE_GLOW),
    "Snow_Drift_Trim": ("christmas_Snow.png", 0.2, 0.0, None),
    "Snow_Cap_Trim": ("christmas_Snow.png", 0.2, 0.0, None),
}
SOLID = {name for name in LOOKS if is_solid(name)}
assert SOLID == {n for n in LOOKS if not n.endswith(("_Glow", "_Trim", "_Leaves"))}, "a name's collider is not as meant"


def roughness(smoothness):
    """Blender's roughness for the smoothness the game should get (blender_looks: smoothness = (1 - roughness) * 0.6)."""
    return max(0.0, 1.0 - smoothness / 0.6)


def linear(srgb):
    return tuple(c ** 2.2 for c in srgb)


def _image(file):
    image = bpy.data.images.load(os.path.join(textures_dir(), file), check_existing=True)
    image.reload()
    return image


def add_glow(mat, glow):
    """Makes a material glow: (picture, colour) = the picture times the colour (a Multiply node, which
    blender_looks reads back as the emission colour), or a plain sRGB colour."""
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Emission Strength"].default_value = 1.0
    if isinstance(glow[0], str):
        tex = nodes.new("ShaderNodeTexImage")
        tex.image = _image(glow[0])
        if all(c >= 0.999 for c in glow[1]):
            links.new(tex.outputs["Color"], bsdf.inputs["Emission Color"])
            return
        mix = nodes.new("ShaderNodeMix")
        mix.data_type = "RGBA"
        mix.blend_type = "MULTIPLY"
        mix.inputs["Factor"].default_value = 1.0
        a, b = [s for s in mix.inputs if s.type == "RGBA"][:2]
        links.new(tex.outputs["Color"], a)
        b.default_value = (*linear(glow[1]), 1.0)
        links.new(next(o for o in mix.outputs if o.type == "RGBA"), bsdf.inputs["Emission Color"])
    else:
        bsdf.inputs["Emission Color"].default_value = (*linear(glow), 1.0)


def make_material(name, look):
    picture, smoothness, metallic, glow = look
    if isinstance(picture, str):
        mat = material(name + "_Mat", picture, metallic=metallic, roughness=roughness(smoothness))
    else:
        mat = material(name + "_Mat", None, picture, metallic=metallic, roughness=roughness(smoothness))
    if glow is not None:
        add_glow(mat, glow)
    return mat


_parts = {}


def part(name):
    """The Builder of the object `name` (made, with its material, the first time it is asked for)."""
    if name not in _parts:
        _parts[name] = Builder(new_object(name, make_material(name, LOOKS[name])))
    return _parts[name]


def finish():
    """Writes every object's pieces back; objects nothing went into are removed. Returns {name: faces}."""
    counts = {}
    for name, builder in _parts.items():
        builder.finish()
        obj = builder.obj
        counts[name] = len(obj.data.polygons)
        if counts[name] == 0:
            bpy.data.objects.remove(obj, do_unlink=True)
    _parts.clear()
    return counts


def paint(builder, faces, colour):
    """Points every corner of these faces at one colour of the palette."""
    u, v = palette.uv(colour)
    for face in faces:
        for loop in face.loops:
            loop[builder.uv].uv = (u, v)
    return faces


def remap(builder, faces, fn):
    """Moves these faces' UVs through fn(u, v) -> (u, v) (e.g. into one quarter of the gift paper)."""
    for face in faces:
        for loop in face.loops:
            loop[builder.uv].uv = fn(*loop[builder.uv].uv)
    return faces


def existing(name):
    """The Builder of an object the village already has (its material stays): new pieces are added to it."""
    if name not in _parts:
        _parts[name] = Builder(bpy.data.objects[name])
    return _parts[name]
