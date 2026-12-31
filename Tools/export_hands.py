"""Blender -b -P Tools/export_hands.py [-- <names>]: the first-person hands of the characters (CharacterSkins).

In first person a character other than the default has hands made of cubes like the default gloves (CharacterHands):
its hand a cube and its forearm a box like the team's sleeve, each painted with the look of that part of its model
(Art/Blender/<name>.blend, the rig export_characters.py uses), and a band at the wrist where the forearm has a cuff
of its own (Santa's white fur), with a trim on it where the cuff has one (the elf's gold). This picks those looks from
the model and writes them for CharacterHands (Assets/Resources/Hands/<name>.bytes), with the pictures they use
(Assets/Resources/Hands/<image>.png, at most TEXTURE_SIZE pixels). It prints what it chose for each character.

- the hand: the material that covers most of the right hand (by area);
- the sleeve: the material that covers most of the right forearm (by area);
- the cuff: the material seen most from outside (rays from all round toward the forearm's bone) on the forearm's
  first CUFF_REACH from the wrist, if it is not the sleeve's;
- the trim: a material that is the one seen most in some slice of the forearm's first TRIM_REACH, other than the
  sleeve's and the cuff's (only with a cuff).

File (little-endian): int32 version 2, then four looks: the hand, the sleeve, the cuff and the trim. Each: int32 1
(0: none, and nothing else follows), 3 floats colour (linear, as Blender has it; for a look with a picture, the
picture's average colour, which the game shows if the picture is missing), float smoothness, float metallic, int32
byte length + UTF-8 name of its picture (0: none).
"""
import struct
import sys
from collections import Counter
from pathlib import Path

import bpy
import numpy as np
from mathutils.bvhtree import BVHTree

ROOT = Path(__file__).resolve().parents[1]
DEST = ROOT / "Assets/Resources/Hands"
CHARACTERS = ("SantaClaus", "ChristmasElf", "Grinch", "IceMummy")
TEXTURE_SIZE = 512
VERSION = 2
CUFF_REACH = 0.2      # of the forearm's length, from the wrist
TRIM_REACH = 0.35
SLICES = 50           # steps along the forearm, and rays round it at each step
RAYS = 24


def dominant_groups(obj):
    names = []
    for vertex in obj.data.vertices:
        group = max(vertex.groups, key=lambda g: g.weight) if vertex.groups else None
        names.append(obj.vertex_groups[group.group].name if group else "")
    return names


def triangles_of(obj, groups, part):
    """The loop triangles most of whose corners belong to `part` (as export_characters.py sorts them)."""
    found = []
    for tri in obj.data.loop_triangles:
        names = [groups[i] for i in tri.vertices]
        if max(set(names), key=names.count) == part:
            found.append(tri)
    return found


saved_textures = {}


def to_linear(srgb):
    return np.where(srgb <= 0.04045, srgb / 12.92, ((srgb + 0.055) / 1.055) ** 2.4)


def save_texture(image, name):
    """A copy of a (packed) picture, at most TEXTURE_SIZE across, next to the hands; returns its average colour
    (linear)."""
    if name in saved_textures:
        return saved_textures[name]
    copy = image.copy()
    try:
        width, height = copy.size
        if max(width, height) > TEXTURE_SIZE:
            scale = TEXTURE_SIZE / max(width, height)
            copy.scale(max(1, round(width * scale)), max(1, round(height * scale)))
        width, height = copy.size
        pixels = np.empty(width * height * 4, dtype=np.float32)
        copy.pixels.foreach_get(pixels)
        out = bpy.data.images.new(name + " (hands)", width, height, alpha=True)
        out.pixels.foreach_set(pixels)
        out.filepath_raw = str(DEST / (name + ".png"))
        out.file_format = "PNG"
        out.save()
        bpy.data.images.remove(out)
        # A byte picture's pixels are as the file has them (sRGB).
        average = tuple(float(c) for c in to_linear(pixels.reshape(-1, 4)[:, :3].astype(np.float64)).mean(axis=0))
    finally:
        bpy.data.images.remove(copy)
    saved_textures[name] = average
    return average


def material_look(material):
    """A Blender material's look: colour (linear), smoothness, metallic and the name of its picture ("" for none)."""
    color = tuple(material.diffuse_color[:3]) if material else (0.8, 0.8, 0.8)
    roughness, metallic, texture = 0.5, 0.0, ""
    if material and material.node_tree:
        bsdf = next((n for n in material.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if bsdf:
            roughness = bsdf.inputs["Roughness"].default_value
            metallic = bsdf.inputs["Metallic"].default_value
            base = bsdf.inputs["Base Color"]
            if base.is_linked and base.links[0].from_node.type == "TEX_IMAGE" and base.links[0].from_node.image:
                image = base.links[0].from_node.image
                texture = Path(image.name).stem
                color = save_texture(image, texture)
            elif not base.is_linked:
                color = tuple(base.default_value[:3])
    return {"name": material.name if material else "(none)", "color": color, "smoothness": 1.0 - roughness,
            "metallic": metallic, "texture": texture}


def area_by_material(points, tris):
    """Each material's area (square metres) on these triangles."""
    areas = Counter()
    for tri in tris:
        a, b, c = (points[i] for i in tri.vertices)
        areas[tri.material_index] += (b - a).cross(c - a).length / 2
    return areas


def seen_along(points, forearm, wrist, elbow):
    """What is seen of the forearm from outside, step by step from the wrist (0) to the elbow (1): at each step the
    materials that rays from all round, toward the bone, hit first, and how many rays hit each."""
    tree = BVHTree.FromPolygons(points, [tuple(tri.vertices) for tri in forearm])
    axis = elbow - wrist
    length = axis.length
    axis.normalize()
    side = axis.orthogonal().normalized()
    other = axis.cross(side).normalized()
    steps = []
    for step in range(SLICES):
        t = (step + 0.5) / SLICES
        centre = wrist + axis * (t * length)
        seen = Counter()
        for k in range(RAYS):
            angle = 2 * np.pi * k / RAYS
            direction = side * np.cos(angle) + other * np.sin(angle)
            hit, _, index, _ = tree.ray_cast(centre + direction * 0.5, -direction, 0.6)
            if hit is not None:
                seen[forearm[index].material_index] += 1
        steps.append((t, seen))
    return steps


def pack_look(look):
    if look is None:
        return struct.pack("<i", 0)
    name = look["texture"].encode("utf-8")
    return struct.pack("<i5fi", 1, *look["color"], look["smoothness"], look["metallic"], len(name)) + name


def describe(part, look):
    if look is None:
        return f"  {part:6s} none"
    gamma = tuple(round(c ** (1 / 2.2), 3) for c in look["color"])   # as the game shows it (Color.gamma)
    picture = f", picture {look['texture']}" if look["texture"] else ""
    return (f"  {part:6s} {look['name']}: colour {gamma} (gamma), smoothness {look['smoothness']:.2f}, "
            f"metallic {look['metallic']:.2f}{picture}")


def export(name):
    bpy.ops.wm.open_mainfile(filepath=str(ROOT / "Art/Blender" / (name + ".blend")), use_scripts=False)
    obj = next(o for o in bpy.context.scene.objects if o.type == "MESH" and o.find_armature())
    rig = obj.find_armature()
    bones = {b.name: rig.matrix_world @ b.head_local for b in rig.data.bones}
    mesh = obj.data
    mesh.calc_loop_triangles()
    groups = dominant_groups(obj)
    hand = triangles_of(obj, groups, "Hand.R")
    forearm = triangles_of(obj, groups, "Forearm.R")
    if not hand or not forearm:
        raise ValueError(f"{name}: no right hand or forearm")
    points = [obj.matrix_world @ v.co for v in mesh.vertices]
    materials = mesh.materials

    def look_of(index):
        return material_look(materials[index] if index is not None and index < len(materials) else None)

    hand_index = area_by_material(points, hand).most_common(1)[0][0]
    sleeve_index = area_by_material(points, forearm).most_common(1)[0][0]
    steps = seen_along(points, forearm, bones["Hand.R"], bones["Forearm.R"])

    at_wrist = Counter()
    for t, seen in steps:
        if t < CUFF_REACH:
            at_wrist.update(seen)
    cuff_index = at_wrist.most_common(1)[0][0] if at_wrist else None
    if cuff_index == sleeve_index:
        cuff_index = None
    trim_index = None
    if cuff_index is not None:
        bands = Counter(seen.most_common(1)[0][0] for t, seen in steps if t < TRIM_REACH and seen)
        others = [(count, index) for index, count in bands.items() if index not in (sleeve_index, cuff_index)]
        trim_index = max(others)[1] if others else None

    looks = [look_of(hand_index), look_of(sleeve_index),
             look_of(cuff_index) if cuff_index is not None else None,
             look_of(trim_index) if trim_index is not None else None]
    DEST.mkdir(parents=True, exist_ok=True)
    data = struct.pack("<i", VERSION) + b"".join(pack_look(look) for look in looks)
    (DEST / (name + ".bytes")).write_bytes(data)
    print(f"{name}: {len(data)} bytes")
    for part, look in zip(("hand", "sleeve", "cuff", "trim"), looks):
        print(describe(part, look))


if __name__ == "__main__":
    only = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    for character in only or CHARACTERS:
        export(character)
