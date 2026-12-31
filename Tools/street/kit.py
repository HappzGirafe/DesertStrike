"""The building kit of the Street map (Tools/street_map.py): every thing on the map (a car, a sofa, a tree, a piece of
fence) is one Model of its own, made once and then placed as often as needed (the copies share its mesh, so in Blender
a change to one changes them all).

A model's faces are painted with looks, given as text:
    "red"                  a colour of the palette picture (textures.PALETTE); all such faces share one material
    "*red"                 the same, shiny (car paint, glazed tiles, metal)
    "~red"                 the same, but nobody bumps into it and bullets pass (the game gives it no collider)
    "#glass"               dark see-through glass (solid); "#film": a greenhouse's milky film (solid too); "#pane": a
                           window's clear pane (bullets and looks pass)
    "@village_Wood_Planks"      a picture from Art/Textures, tiled every 2 m ("@name/1.5": every 1.5 m;
                                "@name/fit": once on every face; "~@name": without a collider)
Sizes are metres, z is up. Turns are degrees: yaw anticlockwise seen from above. Things with a front face -y at yaw 0
(furniture, houses), vehicles drive towards +x.
"""
import math
import os
from contextlib import contextmanager

import bmesh
import bpy
from mathutils import Matrix, Vector

from blender_build import UP, material, textures_dir

from . import textures

# ------------------------------------------------------------------------------------------------ looks


def _see_through(mat):
    """The picture's alpha is the material's: the exporter writes it down as BLEND."""
    nodes = mat.node_tree.nodes
    picture = next(n for n in nodes if n.type == "TEX_IMAGE")
    bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    mat.node_tree.links.new(picture.outputs["Alpha"], bsdf.inputs["Alpha"])
    mat.surface_render_method = "BLENDED"


def look_of(text):
    """(material, tiling in metres or None for once on a face, the palette's u, v or None) of a look's text."""
    soft = text.startswith("~")
    if soft:
        text = text[1:]
    if text.startswith("#"):
        name = text[1:]
        mat = bpy.data.materials.get(name)
        if mat is None:
            mat = material(name, f"street_{name.capitalize()}.png", roughness=0.15)
            _see_through(mat)
            mat["part"] = {"glass": "Glass", "film": "Glass", "pane": "Clear_Glass"}[name]
        return mat, None, (0.5, 0.5)
    if text.startswith("@"):
        name, _, tiling = text[1:].partition("/")
        key = name + (" soft" if soft else "")
        mat = bpy.data.materials.get(key)
        if mat is None:
            mat = material(key, name + ".png")
            if name.startswith(("industrial_Decal", "street_Decal")):
                _see_through(mat)
            if soft:
                mat["part"] = "Leaves"
        return mat, None if tiling == "fit" else float(tiling or 2.0), None
    shiny = text.startswith("*")
    key = "Palette soft" if soft else "Palette shiny" if shiny else "Palette"
    mat = bpy.data.materials.get(key)
    if mat is None:
        mat = material(key, "street_Palette.png", roughness=0.3 if shiny else 0.85, metallic=0.1 if shiny else 0.0)
        for node in mat.node_tree.nodes:
            if node.type == "TEX_IMAGE":
                node.interpolation = "Closest"
        if soft:
            mat["part"] = "Leaves"
    return mat, None, textures.palette_uv(text.lstrip("*"))


# ------------------------------------------------------------------------------------------------ one model


class Model:
    """A mesh being made; its methods add closed pieces (or single faces: card), painted with a look."""

    def __init__(self, name):
        self.name = name
        self.points, self.faces, self.uvs, self.slots = [], [], [], []
        self.materials = []
        self.turn = Matrix.Identity(4)

    @contextmanager
    def at(self, x=0.0, y=0.0, z=0.0, yaw=0.0, pitch=0.0, roll=0.0):
        """What is added inside goes there, turned (roll about x, then pitch about y, then yaw about z)."""
        before = self.turn
        self.turn = before @ placed(x, y, z, yaw, pitch, roll)
        yield self
        self.turn = before

    def add(self, look, points, faces, uvs=None):
        """Faces (point numbers, anticlockwise seen from outside) with a look; uvs: for every face its corners' u, v."""
        mat, tiling, cell = look_of(look)
        if mat not in self.materials:
            self.materials.append(mat)
        slot = self.materials.index(mat)
        points = [Vector(p) for p in points]
        base = len(self.points)
        self.points += [self.turn @ p for p in points]
        for f, corners in enumerate(faces):
            self.faces.append([base + c for c in corners])
            self.slots.append(slot)
            if cell is not None:
                self.uvs += [cell] * len(corners)
            elif uvs is not None:
                self.uvs += [tuple(uv) for uv in uvs[f]]
            else:
                self.uvs += flat_uvs([points[c] for c in corners], tiling)

    # ---- boxes and boards

    def box(self, look, x0, y0, z0, x1, y1, z1, open_faces=""):
        """A box between two corners. open_faces: sides left out ("b" bottom, "t" top, "x" "X" "y" "Y" low and high
        ends), where nobody can look."""
        x0, x1, y0, y1, z0, z1 = min(x0, x1), max(x0, x1), min(y0, y1), max(y0, y1), min(z0, z1), max(z0, z1)
        points = [(x, y, z) for x in (x0, x1) for y in (y0, y1) for z in (z0, z1)]
        sides = {"x": (0, 1, 3, 2), "X": (4, 6, 7, 5), "y": (0, 4, 5, 1), "Y": (2, 3, 7, 6), "b": (0, 2, 6, 4), "t": (1, 5, 7, 3)}
        self.add(look, points, [face for side, face in sides.items() if side not in open_faces])

    def block(self, look, x, y, z, sx, sy, sz, yaw=0.0, pitch=0.0, roll=0.0):
        """A box standing on (x, y, z), turned about that point."""
        with self.at(x, y, z, yaw, pitch, roll):
            self.box(look, -sx / 2, -sy / 2, 0.0, sx / 2, sy / 2, sz)

    def beam(self, look, start, end, width, depth, up=UP):
        """A board from start to end, `width` across (sideways) and `depth` thick along `up`."""
        start, end = Vector(start), Vector(end)
        x = (end - start).normalized()
        side = Vector(up).cross(x)
        side = side.normalized() if side.length > 1e-5 else Vector((0, 1, 0))
        top = x.cross(side)
        points = [p + side * (sy * width / 2) + top * (sz * depth / 2) for p in (start, end) for sy in (-1, 1) for sz in (-1, 1)]
        faces = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
        self.add(look, points, faces)

    def slab(self, look, a, b, c, d, thick, under=None):
        """A sheet with these four corners on top (anticlockwise seen from above), `thick` deep downwards; the picture's
        u runs from a to b and its v from a to d (tiles on a roof). under: another look for its underside and edges."""
        a, b, c, d = (Vector(p) for p in (a, b, c, d))
        down = -(b - a).cross(d - a).normalized() * thick
        _, tiling, _ = look_of(look)
        u = (b - a).normalized()
        v = (d - a - u * (d - a).dot(u)).normalized()
        t = tiling or 1.0
        uv = [((p - a).dot(u) / t, (p - a).dot(v) / t) for p in (a, b, c, d)]
        self.add(look, (a, b, c, d), [(0, 1, 2, 3)], [uv])
        points = [a, b, c, d, a + down, b + down, c + down, d + down]
        self.add(under or look, points, [(7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)])

    def card(self, look, centre, right, up, width, height, uv=(0.0, 0.0, 1.0, 1.0), both=False):
        """One upright picture: `right` and `up` are its directions as its reader sees them."""
        centre, r, u = Vector(centre), Vector(right).normalized() * (width / 2), Vector(up).normalized() * (height / 2)
        points = [centre - r - u, centre + r - u, centre + r + u, centre - r + u]
        u0, v0, u1, v1 = uv
        self.add(look, points, [(0, 1, 2, 3)], [[(u0, v0), (u1, v0), (u1, v1), (u0, v1)]])
        if both:
            self.add(look, points, [(3, 2, 1, 0)], [[(u0, v1), (u1, v1), (u1, v0), (u0, v0)]])

    def leaf(self, look, points):
        """One flat face seen from both sides."""
        points = list(points)
        self.add(look, points, [tuple(range(len(points)))])
        self.add(look, points[::-1], [tuple(range(len(points)))])

    # ---- round things

    def cylinder(self, look, base, axis, radius, length, sides=10, top=None, caps=(True, True), turn=0.0):
        """From `base` along `axis`; top: the radius at the other end (0: a cone)."""
        base, axis = Vector(base), Vector(axis).normalized()
        a = (UP if abs(axis.dot(UP)) < 0.9 else Vector((1, 0, 0))).cross(axis).normalized()
        b = axis.cross(a)
        top = radius if top is None else top
        _, tiling, _ = look_of(look)
        t = tiling or 1.0
        around = [a * math.cos(w) + b * math.sin(w) for w in (2 * math.pi * k / sides + math.radians(turn) for k in range(sides))]
        points = [base + d * radius for d in around]
        points += [base + axis * length + d * top for d in around] if top > 1e-4 else [base + axis * length]
        faces, uvs = [], []
        width = 2 * math.pi * max(radius, top) / t
        for k in range(sides):
            n = (k + 1) % sides
            u0, u1 = k / sides * width, (k + 1) / sides * width
            if top > 1e-4:
                faces.append((k, n, sides + n, sides + k))
                uvs.append([(u0, 0), (u1, 0), (u1, length / t), (u0, length / t)])
            else:
                faces.append((k, n, sides))
                uvs.append([(u0, 0), (u1, 0), ((u0 + u1) / 2, length / t)])
        if caps[0]:
            faces.append(tuple(reversed(range(sides))))
            uvs.append([(math.cos(2 * math.pi * k / sides) * radius / t, math.sin(2 * math.pi * k / sides) * radius / t) for k in reversed(range(sides))])
        if caps[1] and top > 1e-4:
            faces.append(tuple(range(sides, 2 * sides)))
            uvs.append([(math.cos(2 * math.pi * k / sides) * top / t, math.sin(2 * math.pi * k / sides) * top / t) for k in range(sides)])
        self.add(look, points, faces, uvs)

    def lathe(self, look, profile, sides=10, base=(0.0, 0.0, 0.0)):
        """A turned thing round the vertical: profile is a list of (radius, height) from the bottom up (radius 0: a point)."""
        base = Vector(base)
        points, rings = [], []
        for r, z in profile:
            if r < 1e-4:
                rings.append([len(points)])
                points.append(base + Vector((0, 0, z)))
            else:
                rings.append(list(range(len(points), len(points) + sides)))
                points += [base + Vector((math.cos(2 * math.pi * k / sides) * r, math.sin(2 * math.pi * k / sides) * r, z)) for k in range(sides)]
        faces = []
        for low, high in zip(rings, rings[1:]):
            for k in range(sides):
                n = (k + 1) % sides
                if len(low) == 1 and len(high) == 1:
                    continue
                if len(low) == 1:
                    faces.append((low[0], high[n], high[k]))
                elif len(high) == 1:
                    faces.append((low[k], low[n], high[0]))
                else:
                    faces.append((low[k], low[n], high[n], high[k]))
        if len(rings[0]) > 1:
            faces.append(tuple(reversed(rings[0])))
        if len(rings[-1]) > 1:
            faces.append(tuple(rings[-1]))
        self.add(look, points, faces)

    def tube(self, look, points, radius, sides=5):
        """A pipe or a wire along a line."""
        points = [Vector(p) for p in points]
        rings = []
        last = None
        for i, p in enumerate(points):
            t = (points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]).normalized()
            n = last - t * last.dot(t) if last is not None else t.cross(UP if abs(t.dot(UP)) < 0.9 else Vector((1, 0, 0)))
            n.normalize()
            last = n
            b = t.cross(n)
            r = radius[i] if isinstance(radius, (list, tuple)) else radius
            rings.append([p + (n * math.cos(2 * math.pi * k / sides) + b * math.sin(2 * math.pi * k / sides)) * r for k in range(sides)])
        faces = [(i * sides + k, i * sides + (k + 1) % sides, (i + 1) * sides + (k + 1) % sides, (i + 1) * sides + k)
                 for i in range(len(rings) - 1) for k in range(sides)]
        faces.append(tuple(reversed(range(sides))))
        faces.append(tuple(range((len(rings) - 1) * sides, len(rings) * sides)))
        self.add(look, [p for ring in rings for p in ring], faces)

    def hull(self, look, points):
        """The skin stretched over these points."""
        bm = bmesh.new()
        for p in points:
            bm.verts.new(Vector(p))
        made = bmesh.ops.convex_hull(bm, input=bm.verts)
        loose = {g for g in made["geom_interior"] + made["geom_unused"] if isinstance(g, bmesh.types.BMVert)}
        bmesh.ops.delete(bm, geom=list(loose), context="VERTS")
        bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(2.0), verts=bm.verts, edges=bm.edges)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.verts.index_update()
        self.add(look, [v.co.copy() for v in bm.verts], [[v.index for v in face.verts] for face in bm.faces])
        bm.free()

    def disc(self, look, centre, axis, radius, sides=6, turn=0.0):
        """One flat round face, seen from where `axis` points."""
        centre, axis = Vector(centre), Vector(axis).normalized()
        a = (UP if abs(axis.dot(UP)) < 0.9 else Vector((1, 0, 0))).cross(axis).normalized()
        b = axis.cross(a)
        angles = [2 * math.pi * k / sides + math.radians(turn) for k in range(sides)]
        self.add(look, [centre + (a * math.cos(w) + b * math.sin(w)) * radius for w in angles], [tuple(range(sides))])

    def ball(self, look, centre, radius, detail=1, squash=(1.0, 1.0, 1.0), rough=0.0, seed=0, hide=None):
        """A ball of triangles (detail 1: 20 of them, 2: 80), its points pushed in and out by up to `rough` of the
        radius. hide: a test for points; triangles with all their corners in it are left out (in the ground, inside
        another ball: where nobody can see them)."""
        import random
        dice = random.Random(seed)
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=detail, radius=1.0)
        bm.verts.index_update()
        points = [Vector(centre) + Vector((v.co.x * squash[0], v.co.y * squash[1], v.co.z * squash[2])) * radius * (1.0 + dice.uniform(-rough, rough))
                  for v in bm.verts]
        faces = [[v.index for v in face.verts] for face in bm.faces]
        bm.free()
        if hide:
            hidden = [hide(p) for p in points]
            faces = [face for face in faces if not all(hidden[i] for i in face)]
            used = sorted({i for face in faces for i in face})
            now = {i: n for n, i in enumerate(used)}
            points, faces = [points[i] for i in used], [[now[i] for i in face] for face in faces]
        self.add(look, points, faces)

    def prism(self, look, outline, y0, y1, sides=None):
        """An outline in the x-z plane (anticlockwise seen from the front, -y) pushed from y0 back to y1. sides: another
        look for the strip round it."""
        area = sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(outline, outline[1:] + outline[:1]))
        if area < 0:
            outline = outline[::-1]
        n = len(outline)
        points = [(x, y0, z) for x, z in outline] + [(x, y1, z) for x, z in outline]
        self.add(look, points, [tuple(range(n)), tuple(reversed(range(n, 2 * n)))])
        self.add(sides or look, points, [(k, n + k, n + (k + 1) % n, (k + 1) % n) for k in range(n)])

    def floor(self, look, outline, z, thick=0.0, edge=None):
        """A flat floor with this outline (x, y); thick: how deep its edge goes."""
        area = sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(outline, outline[1:] + outline[:1]))
        if area < 0:
            outline = outline[::-1]
        n = len(outline)
        points = [(x, y, z) for x, y in outline]
        self.add(look, points, [tuple(range(n))])
        if thick:
            points += [(x, y, z - thick) for x, y in outline]
            self.add(edge or look, points, [(k, n + k, n + (k + 1) % n, (k + 1) % n) for k in range(n)])

    # ---- walls

    def wall(self, start, end, thick, z0, z1, holes=(), outside="white", inside=None, edge=None, caps=(True, True)):
        """An upright wall whose outer face runs from start to end (x, y), with the room on its left; holes are
        (from, to, bottom, top) along it: doors, windows, broken-out bricks. One closed piece however many holes.
        caps: whether its two ends are closed (not where it runs on into another wall)."""
        start, end = Vector((*start, 0.0)), Vector((*end, 0.0))
        length = (end - start).length
        along = (end - start) / length
        inwards = Vector((-along.y, along.x, 0.0)) * thick
        us = sorted({0.0, length} | {round(min(max(u, 0.0), length), 4) for hole in holes for u in hole[:2]})
        zs = sorted({z0, z1} | {round(min(max(z, z0), z1), 4) for hole in holes for z in hole[2:]})

        def solid(i, k):
            if i < 0 or k < 0 or i >= len(us) - 1 or k >= len(zs) - 1:
                return False
            u, z = (us[i] + us[i + 1]) / 2, (zs[k] + zs[k + 1]) / 2
            return not any(a < u < b and c < z < d for a, b, c, d in holes)

        def spot(u, z, depth):
            return start + along * u + inwards * depth + UP * z

        def runs(i, wanted):
            """The heights (from, to) of column i where wanted(k) holds, cells above each other as one."""
            found, begun = [], None
            for k in range(len(zs)):
                if k < len(zs) - 1 and wanted(k):
                    begun = zs[k] if begun is None else begun
                elif begun is not None:
                    found.append((begun, zs[k]))
                    begun = None
            return found

        for look, depth in ((outside, 0.0), (inside or outside, 1.0)):
            _, tiling, _ = look_of(look)
            t = tiling or 1.0
            for i in range(len(us) - 1):
                for c, d in runs(i, lambda k: solid(i, k)):
                    a, b = us[i], us[i + 1]
                    corners = [spot(a, c, depth), spot(b, c, depth), spot(b, d, depth), spot(a, d, depth)]
                    uv = [(a / t, c / t), (b / t, c / t), (b / t, d / t), (a / t, d / t)]
                    if depth > 0.0:   # the room's side: seen from the other way
                        corners, uv = corners[::-1], uv[::-1]
                    self.add(look, corners, [(0, 1, 2, 3)], [uv])
        for i in range(len(us) - 1):
            a, b = us[i], us[i + 1]
            rim = []
            if i > 0 or caps[0]:
                rim += [[spot(a, c, 1.0), spot(a, c, 0.0), spot(a, d, 0.0), spot(a, d, 1.0)] for c, d in runs(i, lambda k: solid(i, k) and not solid(i - 1, k))]
            if i < len(us) - 2 or caps[1]:
                rim += [[spot(b, c, 0.0), spot(b, c, 1.0), spot(b, d, 1.0), spot(b, d, 0.0)] for c, d in runs(i, lambda k: solid(i, k) and not solid(i + 1, k))]
            for c, d in runs(i, lambda k: solid(i, k)):
                rim.append([spot(a, d, 0.0), spot(b, d, 0.0), spot(b, d, 1.0), spot(a, d, 1.0)])
                rim.append([spot(a, c, 1.0), spot(b, c, 1.0), spot(b, c, 0.0), spot(a, c, 0.0)])
            for corners in rim:
                self.add(edge or outside, corners, [(0, 1, 2, 3)])

    def side(self, axis, at, start, end, thick, z0, z1, holes=(), low="white", high=None, edge=None, caps=(True, True)):
        """A wall along x or y, from start to end and `at`..`at + thick` across; low and high: the looks of its faces
        towards the smaller and the greater coordinate; holes: (from, to, bottom, top) in the model's coordinates."""
        holes = [(a - start, b - start, c, d) for a, b, c, d in holes]
        if axis == "x":
            self.wall((start, at), (end, at), thick, z0, z1, holes, low, high or low, edge, caps)
        else:
            self.wall((at + thick, start), (at + thick, end), thick, z0, z1, holes, high or low, low, edge, caps)

    # ---- done

    def mesh(self):
        mesh = bpy.data.meshes.new(self.name)
        mesh.from_pydata([tuple(p) for p in self.points], [], self.faces)
        for mat in self.materials:
            mesh.materials.append(mat)
        mesh.polygons.foreach_set("material_index", self.slots)
        layer = mesh.uv_layers.new(name="UVMap")
        layer.data.foreach_set("uv", [c for uv in self.uvs for c in uv])
        mesh.validate()
        if any(len(p.vertices) > 4 for p in mesh.polygons):
            bm = bmesh.new()
            bm.from_mesh(mesh)
            bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
            bm.to_mesh(mesh)
            bm.free()
        mesh.update()
        return mesh


def flat_uvs(corners, tiling):
    """u, v of a flat face by its own size: upright faces keep the picture upright; tiling None: the picture once."""
    normal = Vector((0, 0, 0))
    for a, b in zip(corners, corners[1:] + corners[:1]):
        normal += a.cross(b)
    normal = normal.normalized() if normal.length > 1e-12 else UP.copy()
    if abs(normal.z) > 0.75:
        pairs = [(p.x, p.y) for p in corners]
    else:
        across = UP.cross(normal).normalized()
        up = normal.cross(across)
        pairs = [(p.dot(across), p.dot(up)) for p in corners]
    if tiling:
        return [(u / tiling, v / tiling) for u, v in pairs]
    u0, u1 = min(p[0] for p in pairs), max(p[0] for p in pairs)
    v0, v1 = min(p[1] for p in pairs), max(p[1] for p in pairs)
    return [((u - u0) / max(u1 - u0, 1e-6), (v - v0) / max(v1 - v0, 1e-6)) for u, v in pairs]


def placed(x=0.0, y=0.0, z=0.0, yaw=0.0, pitch=0.0, roll=0.0):
    return (Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.radians(yaw), 4, "Z")
            @ Matrix.Rotation(math.radians(pitch), 4, "Y") @ Matrix.Rotation(math.radians(roll), 4, "X"))


# ------------------------------------------------------------------------------------------------ the models and their places

RECIPES = {}     # model name -> (function that makes it, its arguments)
MESHES = {}      # model name -> the mesh, once made
COUNTS = {}      # model name -> how many of it stand on the map
_frame = [Matrix.Identity(4)]
_group = ["Street"]


def recipe(name, function, /, **arguments):
    """The model `name` is made by function(m, **arguments)."""
    RECIPES[name] = (function, arguments)


def mesh_of(name):
    if name not in MESHES:
        function, arguments = RECIPES[name]
        m = Model(name)
        function(m, **arguments)
        MESHES[name] = m.mesh()
    return MESHES[name]


@contextmanager
def frame(x=0.0, y=0.0, z=0.0, yaw=0.0):
    """Places inside are given in this corner's own coordinates (a house's rooms)."""
    _frame.append(_frame[-1] @ placed(x, y, z, yaw))
    yield
    _frame.pop()


@contextmanager
def group(name):
    """The collection what is placed inside goes to."""
    _group.append(name)
    yield
    _group.pop()


def collection(name):
    found = bpy.data.collections.get(name)
    if found is None:
        found = bpy.data.collections.new(name)
        bpy.context.scene.collection.children.link(found)
    return found


def place(name, x=0.0, y=0.0, z=0.0, yaw=0.0, pitch=0.0, roll=0.0, alone=False):
    """Puts one more of the model there; alone: the only one of its kind (it keeps the model's plain name)."""
    COUNTS[name] = COUNTS.get(name, 0) + 1
    thing = bpy.data.objects.new(name if alone else f"{name}_{COUNTS[name]:02d}", mesh_of(name))
    thing.matrix_world = _frame[-1] @ placed(x, y, z, yaw, pitch, roll)
    collection(_group[-1]).objects.link(thing)
    return thing


__all__ = ["Model", "UP", "Vector", "Matrix", "collection", "frame", "group", "look_of", "mesh_of", "place", "placed",
           "recipe", "textures_dir", "COUNTS", "MESHES", "RECIPES"]
