"""Makes the Whiteout skins (1.22.8, from the White box): the M4A1, Desert Eagle, USP and AWP in glossy pearl white
with black furniture and small black printed marks. Each becomes a new .blend from the weapon's own (that file is
never saved), which Tools/export_models.ps1 then exports like the Ice M4A1:

    blender -b Art/Blender/M4A1.blend --factory-startup --python Tools/make_whiteout_skins.py -- m4a1 Art/Blender/M4A1_Whiteout.blend
    blender -b Art/Blender/digle.blend --factory-startup --python Tools/make_whiteout_skins.py -- deagle Art/Blender/digle_Whiteout.blend
    blender -b Art/Blender/USP.blend --factory-startup --python Tools/make_whiteout_skins.py -- usp Art/Blender/USP_Whiteout.blend
    blender -b Art/Blender/AWP.blend --factory-startup --python Tools/make_whiteout_skins.py -- awp Art/Blender/AWP_Whiteout.blend
    (add --picture-copy <folder> to also write the picture there, to look at)

The parts keep their names, shapes and places, so the game fits and orients the skin exactly as the default model,
and they get new looks:
  - "white" parts get a new UV layout (each face its own island, laid flat at one size per metre) and one picture:
    pearl white with a faint cool-to-warm sheen along the gun, and the printed marks of Tools/whiteout_marks.py,
    placed in world space on the big flat sides (so they land the same on every face, never stretched);
  - "black" (satin black), "metal" (dark gunmetal) and "pearl" (plain pearl, for small round parts) parts get a plain
    colour.
The picture is packed into the .blend (Art/Textures is left alone); exporting with --copy-textures copies it next to
the model and lists every part's look in parts.json. The game's smoothness is (1 - roughness) * 0.6
(Tools/blender_looks.py), so the pearl's roughness 0 gives 0.6, the black's 0.3 gives 0.42.
"""
import math
import os
import sys
import tempfile

import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import make_usp_muffler as usp_muffler  # noqa: E402
import whiteout_marks as wm  # noqa: E402

# Colours are as the game shows them (gamma space, 0-255); Blender gets them linear (see linear()).
PEARL_STOPS = [   # along the gun, muzzle-top (0) to stock-bottom (1): cool lilac, faint mint, warm white, peach
    (0.00, (231, 237, 247)), (0.35, (237, 243, 241)), (0.68, (244, 242, 239)), (1.00, (248, 238, 231))]
INK = (17, 18, 21)
LOOKS = {   # name: (colour, roughness, metallic)
    "black": ("#141518", 0.30, 0.0),
    "metal": ("#2B2D31", 0.25, 0.5),
    "pearl": ("#EEEDEB", 0.0, 0.0),
}
PEARL_ROUGHNESS = 0.0


def linear(hex_colour):
    """Blender's linear colour for a gamma "#RRGGBB" (the inverse of Tools/blender_looks.py _hex)."""
    h = hex_colour.lstrip("#")
    return tuple((int(h[i:i + 2], 16) / 255) ** 2.2 for i in (0, 2, 4)) + (1.0,)


def world_faces(obj):
    """Each face of the object: (index, world normal, world points)."""
    mw = obj.matrix_world
    normals = mw.to_3x3().inverted().transposed()
    faces = []
    for poly in obj.data.polygons:
        n = (normals @ poly.normal).normalized()
        faces.append((poly.index, np.array(n), [np.array(mw @ obj.data.vertices[i].co) for i in poly.vertices]))
    return faces


def side_of(normal):
    """Which side a face is on ("+X", "-X", "+Z", ...), or None for a slanted one (marks only go on square sides)."""
    for axis, name in enumerate("XYZ"):
        if normal[axis] > 0.97:
            return "+" + name
        if normal[axis] < -0.97:
            return "-" + name
    return None


def side_coords(side, points):
    """A side's 2D (along, up) world coordinates of points (..., 3): (Y, Z) on X sides, (Y, X) on Z, (X, Z) on Y."""
    if side[1] == "X":
        return points[..., 1], points[..., 2]
    if side[1] == "Z":
        return points[..., 1], points[..., 0]
    return points[..., 0], points[..., 2]


class Island:
    """One face laid flat: its plane axes e1, e2 (world), origin, and its 2D box in world units."""

    def __init__(self, obj, index, normal, points):
        self.obj, self.index, self.normal = obj, index, normal
        self.origin = points[0]
        axes = []
        for axis in np.eye(3):
            v = axis - normal * float(axis @ normal)
            if np.linalg.norm(v) > 0.2:
                axes.append(v / np.linalg.norm(v))
        if not axes:   # cannot happen for a real face; any direction in the plane will do
            axes.append(np.cross(normal, [0.0, 0.0, 1.0]) / max(1e-9, np.linalg.norm(np.cross(normal, [0.0, 0.0, 1.0]))))
        best = max(axes, key=lambda e: np.ptp([float((p - self.origin) @ e) for p in points]))
        e1 = best
        e2 = np.cross(normal, e1)
        e2 /= max(1e-12, np.linalg.norm(e2))
        xy = np.array([[(p - self.origin) @ e1, (p - self.origin) @ e2] for p in points])
        if np.ptp(xy[:, 1]) > np.ptp(xy[:, 0]):        # keep islands wide: they pack better on shelves
            e1, e2 = e2, e1
            xy = xy[:, ::-1].copy()
        self.e1, self.e2 = e1, e2
        self.xy = xy
        self.lo = xy.min(axis=0)
        self.size = np.maximum(xy.max(axis=0) - self.lo, 1e-6)
        self.cell = None   # (x, y, width, height) in pixels, set by pack()


def pack(islands, width, height, bleed):
    """Puts the islands on shelves (tallest first) at the largest scale (pixels per metre) that fits; each island
    gets `bleed` pixels round it. Returns the scale."""
    order = sorted(islands, key=lambda i: (-i.size[1], -i.size[0]))

    def place(scale, commit):
        x = y = shelf = 0
        for island in order:
            w = int(math.ceil(island.size[0] * scale)) + 2 * bleed
            h = int(math.ceil(island.size[1] * scale)) + 2 * bleed
            if w > width:
                return False
            if x + w > width:
                x, y, shelf = 0, y + shelf, 0
            if y + h > height:
                return False
            if commit:
                island.cell = (x, y, w, h)
            x += w
            shelf = max(shelf, h)
        return True

    lo, hi = 1.0, 100000.0
    for _ in range(60):
        mid = (lo + hi) / 2
        lo, hi = (mid, hi) if place(mid, False) else (lo, mid)
    scale = math.floor(lo * 0.999 * 100) / 100
    assert place(scale, True), "the islands do not fit"
    return scale


def set_uvs(islands, scale, bleed, width, height):
    """Writes each face's corners into the first UV layer: the exact inverse of paint()'s pixel -> world."""
    for island in islands:
        mesh = island.obj.data
        layer = mesh.uv_layers[0]
        x0, y0 = island.cell[0] + bleed, island.cell[1] + bleed
        poly = mesh.polygons[island.index]
        for corner, loop in enumerate(poly.loop_indices):
            u = (x0 + (island.xy[corner, 0] - island.lo[0]) * scale) / width
            v = (y0 + (island.xy[corner, 1] - island.lo[1]) * scale) / height
            layer.data[loop].uv = (u, v)


def pearl(points, bounds):
    """The pearl white at world points (..., 3): cool at the muzzle and top, warm at the stock and bottom, with a
    faint slow luster across it (gamma colour, 0-255)."""
    (y0, y1), (z0, z1) = bounds
    along = np.clip((points[..., 1] - y0) / (y1 - y0), 0.0, 1.0)
    up = np.clip((points[..., 2] - z0) / (z1 - z0), 0.0, 1.0)
    mix = np.clip(0.8 * along + 0.2 * (1.0 - up), 0.0, 1.0)
    stops = np.array([s for s, _ in PEARL_STOPS])
    colours = np.array([c for _, c in PEARL_STOPS], dtype=np.float64)
    rgb = np.stack([np.interp(mix, stops, colours[:, k]) for k in range(3)], axis=-1)
    phase = (points[..., 1] * 0.92 + points[..., 2] * 0.38) / (y1 - y0) * 2.6 * 2 * math.pi
    return rgb + 2.0 * np.sin(phase)[..., None]


def paint(islands, scale, bleed, width, height, bounds, sides, bands):
    """The picture (rows from the bottom, as UVs count): each island's pixels are turned back into world points,
    which get the pearl colour and the ink of the marks on their side (and of the object's painted bands); the
    bleed round an island continues its face, so filtering never shows a seam."""
    atlas = np.empty((height, width, 3))
    atlas[:] = PEARL_STOPS[2][1]
    pixel = 1.0 / scale
    for island in islands:
        x, y, w, h = island.cell
        lx = island.lo[0] + (np.arange(w) + 0.5 - bleed) / scale
        ly = island.lo[1] + (np.arange(h) + 0.5 - bleed) / scale
        gx, gy = np.meshgrid(lx, ly)
        points = island.origin + gx[..., None] * island.e1 + gy[..., None] * island.e2
        rgb = pearl(points, bounds)
        cover = np.zeros((h, w))
        side = side_of(island.normal)
        marks = sides.get((island.obj.name, side)) if side else None
        if marks is not None:
            along, up = side_coords(side, points)
            cover = np.maximum(cover, wm.ink(along, up, marks, pixel))
        for axis, lo, hi in bands.get(island.obj.name, ()):
            inside = np.maximum(lo - points[..., axis], points[..., axis] - hi)
            cover = np.maximum(cover, np.clip(0.5 - inside / pixel, 0.0, 1.0))
        atlas[y:y + h, x:x + w] = rgb * (1.0 - cover[..., None]) + np.array(INK, dtype=np.float64) * cover[..., None]
    return atlas


# ------------------------------------------------------------------------------------------------ the four guns
# Marks are in world units of the weapon's own .blend (the gun lies along Y, muzzle at -Y, up Z; first person
# sees the +X side). Each side gets the same marks at the same places along the gun; text reads right on both.

def m4a1_marks(side):
    # The stock's bottom edge slants from (1.524, 1.702) to (3.940, 0.948): a double pinstripe runs along it.
    (ya, za), (yb, zb) = (1.524, 1.702), (3.940, 0.948)
    dy, dz = (yb - ya), (zb - za)
    length = math.hypot(dy, dz)
    ny, nz = -dz / length, dy / length           # into the stock (up)

    def along_edge(t, offset):
        return ya + dy * t + ny * offset, za + dz * t + nz * offset

    for s in ("+X", "-X"):
        receiver = side("Cube.002", s)          # its side: y -0.04..1.60, z 1.48..2.32
        receiver.line(0.10, 2.215, 1.36, 2.215, 0.016)
        receiver.rect(1.395, 2.19, 1.445, 2.24)
        receiver.target(0.62, 1.93, 0.062, 0.014)
        receiver.barcode(0.12, 0.50, 1.56, 1.71, seed=3)
        receiver.text("W-556", 1.18, 1.64, 0.105)
        stock = side("Cube.008", s)             # its side: y 1.52..3.94 (the receiver covers up to 1.60)
        stock.text("WHITEOUT", 2.42, 2.075, 0.085)
        stock.ticks(1.70, 3.50, 1.955, 0.06, 0.03, 0.06, 0.011)
        stock.line(*along_edge(0.08, 0.10), *along_edge(0.88, 0.10), 0.018)
        stock.line(*along_edge(0.08, 0.135), *along_edge(0.88, 0.135), 0.008)
        stock.squares(3.62, 1.80, 0.06, towards=-1)


def deagle_marks(side):
    for s in ("+X", "-X"):
        slide = side("Cube.007", s)             # its side: y -3.55..2.71, z 3.10..4.16
        slide.chevrons(-3.22, 3.33, 0.12, 0.022, count=2)
        slide.line(-2.95, 3.33, 0.55, 3.33, 0.022)
        slide.rect(0.60, 3.30, 0.66, 3.36)
        slide.text("W-50", 1.05, 3.33, 0.13)
        slide.slashes(1.62, 2.12, 3.45, 3.98, 7, 0.028, lean=0.3)
        slide.barcode(-3.05, -2.30, 3.80, 3.98, seed=5)
        slide.target(-1.55, 3.86, 0.085, 0.018)
    top = side("Cube.007", "+Z")                # along y, across x (the slide is 0.61 wide, its middle at 0.288)
    top.line(-2.95, 0.288, 1.55, 0.288, 0.03)
    top.disc(1.74, 0.13, 0.022)
    top.disc(1.74, 0.446, 0.022)


def usp_marks(side):
    for s in ("+X", "-X"):
        slide = side("Cube.002", s)             # its side: y -2.93..2.76, z 2.88..3.65
        slide.chevrons(-2.70, 3.10, 0.10, 0.018, count=2)
        slide.line(-2.45, 3.10, 0.35, 3.10, 0.018)
        slide.rect(0.40, 3.075, 0.45, 3.125)
        slide.text("W-45", 0.84, 3.10, 0.11)
        slide.slashes(1.62, 2.10, 3.18, 3.56, 7, 0.024, lean=0.3)
        slide.barcode(-2.62, -2.02, 3.40, 3.54, seed=11)
        slide.target(-1.30, 3.45, 0.065, 0.014)
    top = side("Cube.002", "+Z")                # the slide is 0.62 wide, its middle at 0.2875
    top.line(-2.35, 0.2875, 1.55, 0.2875, 0.026)
    top.disc(1.72, 0.14, 0.02)
    top.disc(1.72, 0.435, 0.02)


def usp_muffler_marks(tube):
    """One side of the muffler (1.22.10), unrolled: along world y, up from the middle of its side. Its ends are black."""
    tube.chevrons(-6.25, 0.0, 0.16, 0.026, count=2)
    tube.line(-5.90, 0.0, -5.60, 0.0, 0.02)
    tube.text("WHITEOUT", -4.93, 0.0, 0.17)
    tube.line(-4.24, 0.0, -3.94, 0.0, 0.02)
    tube.barcode(-3.82, -3.46, -0.07, 0.07, seed=23)
    tube.ticks(-6.30, -3.60, 0.30, 0.09, 0.035, 0.07, 0.012)
    tube.line(-6.45, -0.30, -3.47, -0.30, 0.012)


def awp_marks(side):
    for s in ("+X", "-X"):
        chassis = side("Cube.001", s)           # visible behind the front block: y -0.4..7.1, z 4.0..6.5
        chassis.chevrons(-0.10, 5.00, 0.22, 0.04, count=3)
        chassis.line(0.70, 5.00, 2.90, 5.00, 0.04)
        chassis.line(3.05, 5.00, 4.55, 5.00, 0.04)
        chassis.rect(4.62, 4.95, 4.72, 5.05)
        chassis.barcode(0.15, 1.20, 6.00, 6.30, seed=13)
        chassis.target(1.75, 5.70, 0.13, 0.03)
        chassis.text("W-338", 3.95, 5.55, 0.22)
        stock = side("Cube.008", s)             # its side: y 7.03..13.6, z 3.4..5.8 above the thumb notch
        stock.text("WHITEOUT", 10.55, 5.30, 0.26)
        stock.ticks(8.10, 12.90, 4.90, 0.16, 0.07, 0.15, 0.024)
        stock.line(7.45, 3.80, 12.55, 3.80, 0.035)
        stock.squares(12.75, 3.80, 0.10, towards=1)
        stock.target(8.20, 4.30, 0.15, 0.03)
    top = side("Cube.003", "+Z")                # the forend's top: y -3.26..1.96, 1.1 wide, its middle at 0.2875
    top.chevrons(-3.08, 0.2875, 0.26, 0.045, count=2)
    top.line(-2.55, 0.2875, 0.30, 0.2875, 0.05)


# Every mesh of the weapon's .blend has a look; the export's roles stay the weapon's own (Tools/export_models.ps1).
SPECS = {
    "m4a1": {   # pearl receiver, carry handle and stock (black butt); black handguard, grip, magazine, sights
        "picture": "Whiteout_M4A1", "size": (2048, 2048), "bleed": 6, "marks": m4a1_marks,
        "bands": {"Cube.008": [(1, 3.80, 3.96)]},
        "white": ["Cube.002", "Cube.008", "Cube.004", "Cube.005", "Cube.007"],
        "black": ["Cube.001", "Cube.003", "Cube.006", "Cube.009", "Cube.010"],
        "metal": ["Cylinder"], "pearl": [],
    },
    "deagle": {   # pearl slide; gunmetal frame, trigger guard and hammer; black grip panels and sights
        "picture": "Whiteout_DesertEagle", "size": (2048, 1024), "bleed": 5, "marks": deagle_marks, "bands": {},
        "white": ["Cube.007"],
        "black": ["Cube.004", "Cube.005", "Cube.008"],
        "metal": ["Cube.001", "Cube.002", "Cube.003", "Cube.006", "Cube.009", "Cube.011"], "pearl": [],
    },
    "usp": {   # pearl slide; black frame, grip, trigger guard and sights
        "picture": "Whiteout_USP", "size": (2048, 1024), "bleed": 5, "marks": usp_marks, "bands": {},
        "white": ["Cube.002"],
        "black": ["Cube.001", "Cube.003", "Cube.004", "Cube.005", "Cube.006", "Cube.008"],
        "metal": [], "pearl": [],
        "muffler": usp_muffler_marks,   # a pearl tube with black ends
    },
    "awp": {   # pearl chassis, forend and stock, pearl scope bells; black pads, magazine, scope, bipod; gunmetal action
        "picture": "Whiteout_AWP", "size": (2048, 2048), "bleed": 6, "marks": awp_marks, "bands": {},
        "white": ["Cube.001", "Cube.003", "Cube.008"],
        "black": ["Cube.005", "Cube.006", "Cube.007", "Cube.009", "Cube.010", "Cube.011", "Cube.012", "Cube.013",
                  "Cube.014", "Cube.015", "Cylinder.001", "Cylinder.002", "Cylinder.003", "Cylinder.004",
                  "Cylinder.007", "Cylinder.008", "Cylinder.009"],
        "metal": ["Cube.004", "Cylinder"], "pearl": ["Cylinder.005", "Cylinder.006"],
    },
}


def material(name, colour, roughness, metallic, image=None):
    """A Principled material: the picture as its base colour, else a plain colour."""
    mat = bpy.data.materials.new(name)
    if hasattr(mat, "use_nodes"):
        mat.use_nodes = True
    nodes = mat.node_tree.nodes
    bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    if image is not None:
        texture = nodes.new("ShaderNodeTexImage")
        texture.image = image
        texture.interpolation = "Linear"
        texture.location = (bsdf.location.x - 340, bsdf.location.y)
        mat.node_tree.links.new(texture.outputs["Color"], bsdf.inputs["Base Color"])
        colour = "#EFEEEE"
    else:
        bsdf.inputs["Base Color"].default_value = linear(colour)
    mat.diffuse_color = linear(colour)   # the viewport's solid view
    mat.roughness, mat.metallic = roughness, metallic
    return mat


def packed_picture(name, rgb, copy_dir=None):
    """The picture (top row first) as a PNG packed into the .blend, its path pointing where Art/Textures would
    keep it (export_gun_fbx.py copies the packed bytes next to the model as <name>.png)."""
    with tempfile.TemporaryDirectory() as folder:
        path = os.path.join(folder, name + ".png")
        wm.write_png(path, rgb)
        image = bpy.data.images.load(path)
        image.pack()
    image.name = name
    # _raw: no reload (which would look for the temporary file); the packed copy unpacks to the same place.
    image.filepath_raw = "//../Textures/" + name + ".png"
    image.packed_files[0].filepath = image.filepath_raw
    if copy_dir:
        os.makedirs(copy_dir, exist_ok=True)
        wm.write_png(os.path.join(copy_dir, name + ".png"), rgb)
    return image


def add_muffler(spec, folder, bounds, copy_dir):
    """The USP's muffler (USP_Muffler.blend): the tube in the gun's pearl with marks of its own, on a picture of its own.
    """
    parts, size = usp_muffler.add_to(folder), 1024
    along, near, up, world = usp_muffler.picture_grid(size, size)
    rgb = pearl(world, bounds)
    pixel = 2 * math.pi * usp_muffler.RADIUS / size
    cover = np.zeros(along.shape)
    for reads, here in ((1, near), (-1, ~near)):
        marks = wm.Side(reads)
        spec["muffler"](marks)
        cover = np.where(here, wm.ink(along, up, marks, pixel), cover)
    rgb = rgb * (1.0 - cover[..., None]) + np.array(INK, dtype=np.float64) * cover[..., None]
    image = packed_picture(spec["picture"] + "_Muffler", np.clip(np.round(rgb), 0, 255).astype(np.uint8)[::-1], copy_dir)
    usp_muffler.own_picture(parts[usp_muffler.TUBE])
    for name, look in ((usp_muffler.TUBE, material("Whiteout Muffler", None, PEARL_ROUGHNESS, 0.0, image)),
                       (usp_muffler.CAP, bpy.data.materials["Whiteout Black"])):
        parts[name].data.materials.clear()
        parts[name].data.materials.append(look)


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    key, out = args[0].lower(), os.path.abspath(args[1])
    copy_dir = os.path.abspath(args[args.index("--picture-copy") + 1]) if "--picture-copy" in args else None
    spec = SPECS[key]
    source = os.path.abspath(bpy.data.filepath)
    if not out.endswith("_Whiteout.blend") or os.path.normcase(out) == os.path.normcase(source):
        raise SystemExit("The output must be a new <weapon>_Whiteout.blend, not the weapon's own file")

    meshes = {obj.name: obj for obj in bpy.data.objects if obj.type == "MESH"}
    looks = {name: look for look in ("white", "black", "metal", "pearl") for name in spec[look]}
    if set(meshes) != set(looks):
        raise SystemExit(f"The parts are not the expected ones: no look for {sorted(set(meshes) - set(looks))}, "
                         f"missing {sorted(set(looks) - set(meshes))}")
    for obj in meshes.values():
        if obj.data.users > 1:
            obj.data = obj.data.copy()   # one part's look must not change another's
        if not obj.data.uv_layers:
            obj.data.uv_layers.new(name="UVMap")

    # The white parts' faces, laid out on the picture, and the picture.
    islands = [Island(meshes[name], *face) for name in spec["white"] for face in world_faces(meshes[name])]
    width, height = spec["size"]
    scale = pack(islands, width, height, spec["bleed"])
    set_uvs(islands, scale, spec["bleed"], width, height)
    corners = np.array([p for obj in meshes.values() for _, _, pts in world_faces(obj) for p in pts])
    bounds = ((corners[:, 1].min(), corners[:, 1].max()), (corners[:, 2].min(), corners[:, 2].max()))
    sides = {}

    def side(name, which):
        if name not in spec["white"]:
            raise SystemExit(f"Marks on {name}, which is not a white part")
        return sides.setdefault((name, which), wm.Side(-1 if which == "-X" else 1))

    spec["marks"](side)
    atlas = paint(islands, scale, spec["bleed"], width, height, bounds, sides, spec["bands"])
    image = packed_picture(spec["picture"], np.clip(np.round(atlas), 0, 255).astype(np.uint8)[::-1], copy_dir)

    # The looks, then the file (only the new one is saved).
    materials = {"white": material("Whiteout Pearl", None, PEARL_ROUGHNESS, 0.0, image)}
    for look, name in (("black", "Whiteout Black"), ("metal", "Whiteout Metal"), ("pearl", "Whiteout Pearl Plain")):
        materials[look] = material(name, *LOOKS[look])
    for name, obj in meshes.items():
        obj.data.materials.clear()
        obj.data.materials.append(materials[looks[name]])
        for poly in obj.data.polygons:
            poly.material_index = 0
    if "muffler" in spec:
        add_muffler(spec, os.path.dirname(source), bounds, copy_dir)
    bpy.data.orphans_purge(do_local_ids=True, do_linked_ids=True, do_recursive=True)
    bpy.context.scene["whiteout_skin"] = f"Made by Tools/make_whiteout_skins.py {key} from {os.path.basename(source)}"
    bpy.context.preferences.filepaths.save_version = 0   # making it again leaves no .blend1 behind
    bpy.ops.wm.save_as_mainfile(filepath=out)
    print(f"Whiteout {key}: {len(islands)} faces on a {width}x{height} picture at {scale:.1f} px per metre, "
          f"marks on {sorted(sides)}; saved {out}")


if __name__ == "__main__":   # Tools/make_pattern_skins.py imports the island helpers
    main()
