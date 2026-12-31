"""Makes the Knife box's 1.22.8 knives, low-poly, as new .blend files (Tools/export_models.ps1 then exports them):

    blender -b --factory-startup --python Tools/make_new_knives.py -- bayonet Art/Blender/Bayonet.blend
    blender -b --factory-startup --python Tools/make_new_knives.py -- kukri Art/Blender/Kukri.blend

  - Bayonet: a silver clip-point blade with a sawback spine and a slot near the point, a black guard with a ring
    over the spine, a black ringed grip and pommel.
  - Kukri: a dark steel blade that bends forward and widens to a heavy belly, with a polished edge and a notch by
    the bolster; a steel bolster and butt cap, a black handle with raised rings.

They are laid out like the classic knife (Art/Blender/klasiknogen.blend), which the game fits the same way
(WeaponModels.BuildFromModel): the blade towards -Y, the grip towards +Y, the spine up (+Z), thin across X. The grip
is in line with the blade (its middle within a tenth of the blade's length of the blade's middle), so the game
turns the blade's wide side upright, spine up. Objects: "Blade" (Main), "Grip" and the details (the guard, the
pommel, the bolster, the butt cap).

A blade is its side outline (y, z) filled with triangles, then made solid: thick at the spine and thinning to the
edge (a full flat grind), each point's thickness set by how far it is from the edge towards the spine. Its picture
is a strip that runs from the edge (bright, polished) to the spine (the blade's own steel), which each point picks by
that same distance, so the polished edge follows the blade's curve. The picture is packed into the .blend.
"""
import math
import os
import sys

import bmesh
import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import make_whiteout_skins as ws  # noqa: E402  (linear, packed_picture)
import paint2d as p2  # noqa: E402  (bezier, quadratic, smooth, ellipse: plain numpy curves)


def clear_scene():
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    for block in (bpy.data.meshes, bpy.data.materials, bpy.data.cameras, bpy.data.lights, bpy.data.images):
        for item in list(block):
            block.remove(item)


def material(name, colour="#808080", roughness=0.4, metallic=0.0, image=None):
    mat = bpy.data.materials.new(name)
    if mat.node_tree is None:   # Blender before 5 (since 5.0 every material has its node tree)
        mat.use_nodes = True
    nodes = mat.node_tree.nodes
    bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    if image is not None:
        texture = nodes.new("ShaderNodeTexImage")
        texture.image = image
        texture.location = (bsdf.location.x - 340, bsdf.location.y)
        mat.node_tree.links.new(texture.outputs["Color"], bsdf.inputs["Base Color"])
    else:
        bsdf.inputs["Base Color"].default_value = ws.linear(colour)
    mat.diffuse_color = ws.linear(colour)
    mat.roughness, mat.metallic = roughness, metallic
    return mat


def add_object(name, bm, mat):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    mesh.materials.append(mat)
    return obj


# ------------------------------------------------------------------------------------------------ blades

def blade(name, outline, holes, spine, edge, thick, thin, mat):
    """The blade: `outline` and `holes` closed (y, z) loops; `spine` and `edge` the heights of the spine and of the
    edge along the blade, as (y, z) lines; `thick` at the spine, `thin` at the edge."""
    spine = np.array(sorted(spine)), np.array(sorted(edge))
    (spine_line, edge_line) = spine

    def towards_spine(y, z):   # 0 at the edge, 1 at the spine (and above it, on the teeth)
        top = np.interp(y, spine_line[:, 0], spine_line[:, 1])
        bottom = np.interp(y, edge_line[:, 0], edge_line[:, 1])
        return float(np.clip((z - bottom) / max(top - bottom, 1e-6), 0.0, 1.0))

    flat = bmesh.new()
    border = []
    for loop in [outline] + holes:
        verts = [flat.verts.new((0.0, float(y), float(z))) for y, z in loop]
        for a, b in zip(verts, verts[1:] + verts[:1]):
            border.append(flat.edges.new((a, b)))
    bmesh.ops.triangle_fill(flat, use_beauty=True, use_dissolve=False, edges=border, normal=(1.0, 0.0, 0.0))
    flat.verts.index_update()

    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    level = [towards_spine(v.co.y, v.co.z) for v in flat.verts]
    width = [thin + (thick - thin) * t for t in level]
    near = [bm.verts.new((w / 2, v.co.y, v.co.z)) for v, w in zip(flat.verts, width)]
    far = [bm.verts.new((-w / 2, v.co.y, v.co.z)) for v, w in zip(flat.verts, width)]

    def face(indices, side):
        f = bm.faces.new([side[i] for i in indices])
        for loop, i in zip(f.loops, indices):
            loop[uv].uv = (0.5, 0.03 + 0.94 * level[i])   # kept off the strip's ends: it repeats

    for f in flat.faces:
        ids = [v.index for v in f.verts]
        face(ids, near)
        face(ids[::-1], far)
    for e in flat.edges:
        if e.is_boundary:
            a, b = e.verts[0].index, e.verts[1].index
            f = bm.faces.new([near[a], near[b], far[b], far[a]])
            for loop, i in zip(f.loops, (a, b, b, a)):
                loop[uv].uv = (0.5, 0.03 + 0.94 * level[i])
    flat.free()
    return add_object(name, bm, mat)


def edge_picture(name, steel, polished, band):
    """The blade's strip: polished at the edge (the bottom rows), its own steel from `band` up, a soft step between."""
    rows = 256
    t = (np.arange(rows) + 0.5) / rows
    mix = np.clip(((t - 0.03) / 0.94 - band) / 0.06, 0.0, 1.0)[:, None]   # t as the blade's UVs give it
    colour = np.array(p2.hex_color(polished)) * (1 - mix) + np.array(p2.hex_color(steel)) * mix
    strip = np.repeat(colour[:, None, :], 16, axis=1)            # rows from the bottom, as UVs count
    return ws.packed_picture(name, np.clip(np.round(strip[::-1] * 255), 0, 255).astype(np.uint8))


# ------------------------------------------------------------------------------------------------ round parts

def lathe(name, profile, mat, sides=10, squash=0.78, centre=(0.0, 0.0), tilt=0.0):
    """A round part along +Y: `profile` [(y, radius)], an oval section (`squash` across X), closed at both ends;
    `tilt` (radians) turns its axis down towards +Y about its first point."""
    bm = bmesh.new()
    y0 = profile[0][0]
    rings = []
    for y, r in profile:
        ring = []
        for k in range(sides):
            a = 2 * math.pi * (k + 0.5) / sides
            x, z = r * squash * math.cos(a), r * math.sin(a)
            dy, dz = y - y0, z
            ring.append(bm.verts.new((x, centre[0] + y0 + dy * math.cos(tilt) + dz * math.sin(tilt),
                                      centre[1] - dy * math.sin(tilt) + dz * math.cos(tilt))))
        rings.append(ring)
    for a, b in zip(rings, rings[1:]):
        for k in range(sides):
            bm.faces.new([a[k], a[(k + 1) % sides], b[(k + 1) % sides], b[k]])
    bm.faces.new(rings[0][::-1])
    bm.faces.new(rings[-1])
    return add_object(name, bm, mat)


def plate(name, outline_xz, y0, y1, mat):
    """A flat part across the blade (in X and Z), from y0 to y1."""
    bm = bmesh.new()
    front = [bm.verts.new((x, y0, z)) for x, z in outline_xz]
    back = [bm.verts.new((x, y1, z)) for x, z in outline_xz]
    n = len(outline_xz)
    bm.faces.new(front)
    bm.faces.new(back[::-1])
    for k in range(n):
        bm.faces.new([front[k], back[k], back[(k + 1) % n], front[(k + 1) % n]])
    return add_object(name, bm, mat)


def ring(name, centre_z, outer, inner, y0, y1, mat, sides=12):
    """A short tube along Y over the spine (the bayonet's muzzle ring)."""
    bm = bmesh.new()
    loops = []
    for y in (y0, y1):
        for r in (outer, inner):
            loops.append([bm.verts.new((r * math.cos(2 * math.pi * k / sides), y,
                                        centre_z + r * math.sin(2 * math.pi * k / sides))) for k in range(sides)])
    out0, in0, out1, in1 = loops
    for k in range(sides):
        j = (k + 1) % sides
        bm.faces.new([out0[k], out0[j], out1[j], out1[k]])
        bm.faces.new([in0[j], in0[k], in1[k], in1[j]])
        bm.faces.new([out0[j], out0[k], in0[k], in0[j]])
        bm.faces.new([out1[k], out1[j], in1[j], in1[k]])
    return add_object(name, bm, mat)


def rounded_rect(x, z0, z1, r, n=4):
    """An (x, z) outline: x half-width, from z0 to z1, corners rounded by r."""
    pts = []
    for cx, cz, a0 in ((x - r, z1 - r, 0.0), (-x + r, z1 - r, 0.5 * math.pi), (-x + r, z0 + r, math.pi), (x - r, z0 + r, 1.5 * math.pi)):
        for k in range(n + 1):
            a = a0 + 0.5 * math.pi * k / n
            pts.append((cx + r * math.cos(a), cz + r * math.sin(a)))
    return pts


# ------------------------------------------------------------------------------------------------ the knives

def bayonet():
    steel = edge_picture("Bayonet_Blade", "#AEB4BB", "#E4E8EC", 0.13)
    blade_look = material("Bayonet Steel", "#B8BEC5", 0.2, 0.5, steel)
    black = material("Bayonet Black", "#161618", 0.5, 0.0)
    black_metal = material("Bayonet Black Steel", "#1E1F22", 0.35, 0.4)

    # The spine: straight, a sawback from near the guard, then a clip down to the point.
    spine = [(0.0, 0.40), (-0.5, 0.40)]
    teeth = []
    for k in range(9):
        y = -0.5 - k * 0.19
        teeth += [(y - 0.055, 0.49), (y - 0.19, 0.40)]
    clip = [tuple(p) for p in p2.quadratic((-3.15, 0.40), (-3.92, 0.16), (-4.55, 0.0), 12)]
    belly = [tuple(p) for p in p2.quadratic((-4.55, 0.0), (-4.42, -0.40), (-3.7, -0.42), 12)]
    outline = spine + teeth + [(-3.15, 0.40)] + clip[1:] + belly[1:] + [(-0.3, -0.42), (0.0, -0.42)]
    slot = [tuple(p) for p in p2.ellipse((-2.7, 0.06), 0.24, 0.085, 0.0, 18)]
    obj = blade("Blade", outline, [slot], [(0.0, 0.40), (-3.15, 0.40)] + clip[1:], belly + [(0.0, -0.42)],
                0.13, 0.012, blade_look)

    plate("Guard", rounded_rect(0.24, -0.86, 0.56, 0.1), -0.02, 0.18, black_metal)
    ring("Guard Ring", 0.82, 0.3, 0.19, -0.02, 0.18, black_metal)
    grip = [(0.18, 0.31), (0.3, 0.345)]
    for k in range(12):
        grip.append((0.45 + k * 0.22, 0.365 if k % 2 == 0 else 0.33))
    grip += [(2.95, 0.36), (3.0, 0.35)]
    lathe("Grip", grip, black)
    lathe("Pommel", [(3.0, 0.38), (3.08, 0.41), (3.28, 0.39), (3.34, 0.3)], black_metal, sides=10, squash=0.8)
    return obj


def kukri():
    steel = edge_picture("Kukri_Blade", "#3D434A", "#CDD2D8", 0.12)
    blade_look = material("Kukri Steel", "#4A5058", 0.2, 0.5, steel)
    black = material("Kukri Black", "#141416", 0.5, 0.0)
    metal = material("Kukri Metal", "#6A7078", 0.3, 0.5)

    spine = [tuple(p) for p in p2.smooth([(0.0, 0.26), (-0.6, 0.32), (-1.3, 0.36), (-2.0, 0.32), (-2.6, 0.18), (-3.2, -0.05),
                                          (-3.7, -0.32), (-4.15, -0.62), (-4.48, -0.88), (-4.66, -1.02)], 4)]
    edge = [tuple(p) for p in p2.smooth([(-4.66, -1.02), (-4.62, -1.12), (-4.42, -1.22), (-4.1, -1.25), (-3.7, -1.18),
                                         (-3.2, -1.02), (-2.6, -0.80), (-2.0, -0.60), (-1.4, -0.44), (-0.8, -0.32),
                                         (-0.48, -0.28)], 4)]
    notch = [(-0.42, -0.27), (-0.36, -0.37), (-0.31, -0.27), (0.0, -0.22)]   # the little notch by the bolster
    outline = spine + edge[1:] + notch
    obj = blade("Blade", outline, [], spine, edge + [(-0.36, -0.27), (0.0, -0.22)], 0.16, 0.014, blade_look)

    lathe("Bolster", [(-0.02, 0.27), (0.04, 0.31), (0.14, 0.31), (0.18, 0.28)], metal, sides=8, squash=0.7)
    handle = [(0.18, 0.27), (0.3, 0.3), (0.55, 0.33), (0.7, 0.33), (0.75, 0.38), (0.85, 0.38), (0.9, 0.33),
              (1.35, 0.35), (1.5, 0.35), (1.55, 0.39), (1.65, 0.39), (1.7, 0.34), (2.0, 0.36), (2.22, 0.42), (2.3, 0.44)]
    tilt = math.radians(6)
    lathe("Grip", handle, black, sides=10, squash=0.72, tilt=tilt)
    end = 2.3 - 0.18
    lathe("Butt Cap", [(2.3, 0.45), (2.34, 0.47), (2.42, 0.44)], metal, sides=10, squash=0.72,
          centre=(-end * (1 - math.cos(tilt)) + 0.0, -end * math.sin(tilt)), tilt=tilt)
    return obj


KNIVES = {"bayonet": ("Bayonet.blend", bayonet), "kukri": ("Kukri.blend", kukri)}


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    key, out = args[0].lower(), os.path.abspath(args[1])
    file_name, make = KNIVES[key]
    if os.path.basename(out) != file_name:
        raise SystemExit(f"The output must be {file_name}")
    clear_scene()
    make()
    for obj in bpy.data.objects:
        for poly in obj.data.polygons:
            poly.use_smooth = False
    blade_obj = bpy.data.objects["Blade"]
    grip_obj = bpy.data.objects["Grip"]
    corners = lambda o: np.array([tuple(v.co) for v in o.data.vertices])   # noqa: E731
    b, g = corners(blade_obj), corners(grip_obj)
    middle_b, middle_g = (b.min(0) + b.max(0)) / 2, (g.min(0) + g.max(0)) / 2
    length = np.ptp(b[:, 1])
    off = math.hypot(middle_b[0] - middle_g[0], middle_b[2] - middle_g[2])
    print(f"{key}: blade {length:.2f} long, {np.ptp(b[:, 2]):.2f} wide; the grip's middle is {off:.3f} off the blade's "
          f"({100 * off / length:.1f}% of its length; the game wants under 10% for a knife held in line)")
    if off >= 0.08 * length:
        raise SystemExit("The grip is too far off the blade's line")
    bpy.context.scene["knife"] = f"Made by Tools/make_new_knives.py {key}"
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=out)
    print(f"saved {out}")


if __name__ == "__main__":
    main()
