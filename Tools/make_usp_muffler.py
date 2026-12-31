"""Makes the USP's muffler (1.22.10): the tube on the barrel of every USP skin, in the place and size of USP.blend.

    blender -b --factory-startup --python Tools/make_usp_muffler.py -- Art/Blender/USP_Muffler.blend

The file holds the muffler alone, so the USP's own file (USP.blend) is never changed. The gun is linked into it to look at
(grey names in the outliner: it cannot be changed there, and is not exported). It has two parts, whose names the game knows
(Assets/Scripts/WeaponModels.cs):
  - "Muffler", the tube: painted like the slide (a wrap's main picture, a colour skin's main colour);
  - "Muffler Cap", the thread, the rings at both ends and the hole: painted like the small parts (detail).
Tools/export_models.ps1 puts it on the default USP (export_gun_fbx.py --add), which most skins are painted on. The two skins
with a model of their own have a muffler with its own picture: Tools/make_pattern_skins.py (Ink Riot) and
Tools/make_whiteout_skins.py (Whiteout) take it from this file with add_to() below. So after a change to the muffler in
Blender, make those two again too.
"""
import math
import os
import sys

import bpy

# In USP.blend's units (about 3.5 cm in the game): the gun lies along Y, its muzzle at -Y, up is Z. The slide's front is at
# y -2.932, and it is 0.62 wide and 0.77 high (z 2.88..3.65): the muffler is as high as the slide, so the front sight shows.
AXIS_X, AXIS_Z = 0.2875, 3.265
SIDES = 24
TUBE_BACK, TUBE_FRONT, RADIUS = -3.30, -6.62, 0.362
RING = 0.377                                       # the end rings stand out a little
END = -6.94
THREAD, HOLE = 0.19, 0.125
TUBE, CAP = "Muffler", "Muffler Cap"

# Each piece: rings of (y, radius) from the back of the outside to the front; a radius of 0 closes it.
CAP_PIECES = [
    [(-2.90, THREAD), (-3.08, THREAD)],                                                    # the thread, out of the slide
    [(-3.05, THREAD), (-3.05, 0.30), (-3.12, RING), (-3.31, RING), (-3.31, RADIUS - 0.02)],  # the ring at the back
    [(-6.61, RADIUS - 0.02), (-6.61, RING), (-6.86, RING), (END, 0.305), (END, HOLE), (-6.72, HOLE), (-6.72, 0.0)],   # front
]


def lathe(name, pieces, uv):
    """A mesh of rings turned round the barrel's line, its faces outwards. uv(y, turn 0..1, distance along the profile) ->
    (u, v)."""
    vertices, faces, uvs = [], [], []

    def point(y, r, k):
        a = 2 * math.pi * k / SIDES - math.pi / 2      # k = 0 is underneath: the picture's seam does not show
        return AXIS_X + r * math.cos(a), y, AXIS_Z + r * math.sin(a)

    for piece in pieces:
        travelled = 0.0
        for (y0, r0), (y1, r1) in zip(piece, piece[1:]):
            step = math.hypot(y1 - y0, r1 - r0)
            for k in range(SIDES):
                t0, t1 = k / SIDES, (k + 1) / SIDES
                corners = [(y0, r0, k, t0, travelled), (y0, r0, k + 1, t1, travelled),
                           (y1, r1, k + 1, t1, travelled + step), (y1, r1, k, t0, travelled + step)]
                if r1 == 0.0:
                    corners = corners[:3]
                if r0 == 0.0:
                    corners = corners[1:]
                start = len(vertices)
                vertices += [point(y, r, n) for y, r, n, _, _ in corners]
                faces.append(tuple(range(start, start + len(corners))))
                uvs += [uv(y, t, s) for y, _, _, t, s in corners]
            travelled += step
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    layer = mesh.uv_layers.new(name="UVMap")
    for loop, at in zip(layer.data, uvs):
        loop.uv = at
    mesh.validate()
    mesh.update()
    return bpy.data.objects.new(name, mesh)


def tube_uv(y, turn, _):
    """The tube unrolled: the picture once round it, at the same size along it (a wrap's picture tiles)."""
    return (TUBE_BACK - y) / (2 * math.pi * RADIUS), turn


def cap_uv(_, turn, travelled):
    return turn * 2.0, travelled / (2 * math.pi * RADIUS) * 2.0


def build():
    return lathe(TUBE, [[(TUBE_BACK, RADIUS), (TUBE_FRONT, RADIUS)]], tube_uv), lathe(CAP, CAP_PIECES, cap_uv)


def add_to(folder):
    """The muffler of <folder>/USP_Muffler.blend, put into the file that is open: its two parts by name."""
    path = os.path.join(folder, "USP_Muffler.blend")
    with bpy.data.libraries.load(path, link=False) as (there, here):
        missing = {TUBE, CAP} - set(there.objects)
        if missing:
            raise SystemExit(f"{path} has no {sorted(missing)}")
        here.objects = [TUBE, CAP]
    for obj in here.objects:
        bpy.context.scene.collection.objects.link(obj)
    bpy.context.view_layer.update()
    return {obj.name: obj for obj in here.objects}


# ---------------------------------------------------------------------------- a tube with a picture of its own

def own_picture(tube):
    """Lays the tube on the whole of one picture: x 0..1 from the back to the front, y 0..1 once round it."""
    length = (TUBE_BACK - TUBE_FRONT) / (2 * math.pi * RADIUS)
    for loop in tube.data.uv_layers[0].data:
        loop.uv = (loop.uv[0] / length, loop.uv[1])


def picture_grid(width, height):
    """For each pixel of that picture (rows from the bottom, as UVs count): its y along the gun, whether it is on the +X
    side (the one first person sees), how high up its side it is (measured along the curve, 0 in the middle), and its
    point in the world."""
    import numpy as np
    across, round_ = np.meshgrid((np.arange(width) + 0.5) / width, (np.arange(height) + 0.5) / height)
    along = TUBE_BACK - across * (TUBE_BACK - TUBE_FRONT)
    angle = 2 * math.pi * round_ - math.pi / 2
    near = angle < math.pi / 2
    up = np.where(near, angle, math.pi - angle) * RADIUS
    world = np.stack([AXIS_X + RADIUS * np.cos(angle), along, AXIS_Z + RADIUS * np.sin(angle)], axis=-1)
    return along, near, up, world


def plain(name, colour, roughness, metallic):
    material = bpy.data.materials.new(name)
    if material.node_tree is None:   # Blender before 5 (since 5.0 every material has its node tree)
        material.use_nodes = True
    bsdf = next(n for n in material.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    rgb = tuple((int(colour[i:i + 2], 16) / 255) ** 2.2 for i in (1, 3, 5)) + (1.0,)
    bsdf.inputs["Base Color"].default_value = rgb
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    material.diffuse_color, material.roughness, material.metallic = rgb, roughness, metallic
    return material


def main():
    out = os.path.abspath(sys.argv[sys.argv.index("--") + 1])
    if os.path.basename(out) != "USP_Muffler.blend":
        raise SystemExit("The output must be USP_Muffler.blend")
    for obj in list(bpy.data.objects):   # the start-up cube, camera and light
        bpy.data.objects.remove(obj)
    tube, cap = build()
    tube.data.materials.append(plain("Muffler", "#202226", 0.35, 0.3))
    cap.data.materials.append(plain("Muffler Cap", "#3A3D42", 0.3, 0.5))
    for obj in (tube, cap):
        bpy.context.scene.collection.objects.link(obj)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=out)
    # The gun, linked: only to look at.
    gun = os.path.join(os.path.dirname(out), "USP.blend")
    if os.path.exists(gun):
        with bpy.data.libraries.load(gun, link=True, relative=True) as (there, here):
            here.objects = list(there.objects)
        shown = bpy.data.collections.new("The USP (from USP.blend, to look at)")
        bpy.context.scene.collection.children.link(shown)
        for obj in here.objects:
            if obj is not None and obj.type == "MESH":
                shown.objects.link(obj)
    bpy.ops.wm.save_as_mainfile(filepath=out)
    print(f"Muffler: {len(tube.data.polygons)} + {len(cap.data.polygons)} faces, "
          f"{-TUBE_FRONT + TUBE_BACK:.2f} long tube, ends at y {END}; saved {out}")


if __name__ == "__main__":
    main()
