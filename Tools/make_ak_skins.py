"""Makes the Porcelain and Riptide AK-47 skins (Low Strike 1.22.8: the White box's and the LS box's AK-47) as .blend
files from the AK-47's own model, with pictures painted by this script.

    blender -b Art/Blender/ak47.blend --factory-startup -P Tools/make_ak_skins.py -- porcelain
    blender -b Art/Blender/ak47.blend --factory-startup -P Tools/make_ak_skins.py -- riptide

It opens ak47.blend and never saves it. Every mesh stays exactly as it is, so a skin has the AK-47's own shape, size
and parts (it sits in the hand like the default one and keeps its sticker places). The painted parts (receiver,
magazine, stock, pistol grip, handguard) get a new UV map: each part's sides, its top and bottom, and its ends get their
own place in one 2048 x 2048 picture, each seen straight on, so the pattern is drawn once in the gun's own units and
runs on from part to part. The other parts get plain colours. The script paints the picture (numpy, Tools/paint2d.py),
gives every part a new material and saves Art/Blender/AK47_Porcelain.blend or AK47_Riptide.blend with its pictures
packed in it. Tools/export_models.ps1 then exports it to Assets/Resources/Skins/AK-47/<skin>/ (model.fbx, parts.json
and the pictures), like the Ice M4A1.

Colours are written as the game shows them ("#RRGGBB", Unity's gamma colour space); materials get them in Blender's
linear values (c ** 2.2, which Tools/blender_looks.py turns back into the same "#RRGGBB" for parts.json).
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

SIZE = 2048          # the picture's pixels on a side
PAD = 12             # pixels of picture round each part's place, so a far gun's mipmaps do not bleed in a neighbour
CENTRE_X = 0.288     # the middle of the gun across (Blender x); the AK-47 is modelled along +y with +z up
BLACK = (0.0, 0.0, 0.0)

# The AK-47's objects (Tools/export_models.ps1: Main=Cube.003,Cylinder.001; Grip=Cube.001,Cube.002,Cube.004).
RECEIVER, BARREL, STOCK, PISTOL_GRIP, HANDGUARD = "Cube.003", "Cylinder.001", "Cube.001", "Cube.002", "Cube.004"
MAGAZINE, GAS_BLOCK, FRONT_SIGHT, GAS_TUBE = "Cube.005", "Cube.006", "Cube.007", "Cylinder"
TRIGGER_GUARD = ("Cube.008", "Cube.010", "Cube.011")
PAINTED = (RECEIVER, MAGAZINE, STOCK, PISTOL_GRIP, HANDGUARD)


def linear(color):
    """'#RRGGBB' (as the game shows it) -> Blender's linear RGBA."""
    return tuple(c ** 2.2 for c in p2.hex_color(color)) + (1.0,)


# --------------------------------------------------------------------- where each face goes in the picture

def newell(points):
    n = Vector((0.0, 0.0, 0.0))
    for i, p in enumerate(points):
        q = points[(i + 1) % len(points)]
        n.x += (p.y - q.y) * (p.z + q.z)
        n.y += (p.z - q.z) * (p.x + q.x)
        n.z += (p.x - q.x) * (p.y + q.y)
    return n.normalized() if n.length > 1e-12 else Vector((1.0, 0.0, 0.0))


def face_class(normal):
    """'side' (faces looking left or right), 'top' (up or down) or 'end' (forward or back), by the normal's
    largest part (the sign does not matter: both sides share one place, seen the same way)."""
    axis = max(range(3), key=lambda k: abs(normal[k]))
    return ("side", "end", "top")[axis]


def project(cls, p):
    """A point's 2D place on its kind of face, in the gun's units: sides (y, z), tops (y, x), ends (x, z)."""
    if cls == "side":
        return p.y, p.z
    if cls == "top":
        return p.y, p.x - CENTRE_X
    return p.x - CENTRE_X, p.z


class Place:
    """One part's faces of one kind and their rectangle in the picture."""

    def __init__(self, obj, cls, faces, world, scale):
        self.obj, self.cls, self.faces, self.scale = obj, cls, faces, scale
        pts = [project(cls, world[i]) for poly in faces for i in poly.vertices]
        self.lo = (min(p[0] for p in pts), min(p[1] for p in pts))
        self.hi = (max(p[0] for p in pts), max(p[1] for p in pts))
        self.x = self.y = self.w = self.h = 0
        self.density = 1.0

    def size(self, density):
        d = density * self.scale
        return (int(math.ceil((self.hi[0] - self.lo[0]) * d)) + 2 * PAD,
                int(math.ceil((self.hi[1] - self.lo[1]) * d)) + 2 * PAD)


def pack(places, density):
    """Skyline packing: largest first, each place where its top ends lowest (then furthest left). False when they
    do not fit in the picture."""
    skyline = [(0, 0, SIZE)]                                # (x, height, width) from left to right
    for place in sorted(places, key=lambda p: (-p.size(density)[1] * p.size(density)[0], p.obj.name, p.cls)):
        w, h = place.size(density)
        best = None
        for i, (x, _, _) in enumerate(skyline):
            if x + w > SIZE:
                break
            y, covered, j = 0, 0, i
            while covered < w:
                y = max(y, skyline[j][1])
                covered += skyline[j][2]
                j += 1
            if y + h <= SIZE and (best is None or (y + h, x) < best[:2]):
                best = (y + h, x, y)
        if best is None:
            return False
        top, x, y = best
        place.x, place.y = x, y
        cut = []
        for sx, sy, sw in skyline:
            if sx + sw <= x or sx >= x + w:
                cut.append((sx, sy, sw))
                continue
            if sx < x:
                cut.append((sx, sy, x - sx))
            if sx + sw > x + w:
                cut.append((x + w, sy, sx + sw - x - w))
        cut.append((x, top, w))
        cut.sort()
        skyline = []
        for seg in cut:                                     # join neighbours of the same height
            if skyline and skyline[-1][1] == seg[1] and skyline[-1][0] + skyline[-1][2] == seg[0]:
                skyline[-1] = (skyline[-1][0], seg[1], skyline[-1][2] + seg[2])
            else:
                skyline.append(seg)
    return True


def lay_out(objects, scales):
    """Every painted part's places, packed as large as fits (pixels per unit of the gun), and their UVs set."""
    places = []
    worlds = {}
    for obj in objects:
        world = [obj.matrix_world @ v.co for v in obj.data.vertices]
        worlds[obj.name] = world
        by_class = {}
        for poly in obj.data.polygons:
            cls = face_class(newell([world[i] for i in poly.vertices]))
            by_class.setdefault(cls, []).append(poly)
        for cls, faces in sorted(by_class.items()):
            places.append(Place(obj, cls, faces, world, scales(obj.name, cls)))
    lo, hi = 20.0, 2000.0
    for _ in range(40):
        mid = (lo + hi) / 2
        if pack(places, mid):
            lo = mid
        else:
            hi = mid
    density = math.floor(lo * 10) / 10
    while not pack(places, density):                        # packing is not strictly monotonic: step down
        density -= 0.5
    for place in places:
        place.density = density * place.scale
        place.w, place.h = place.size(density)
        mesh = place.obj.data
        while len(mesh.uv_layers) > 1:
            mesh.uv_layers.remove(mesh.uv_layers[-1])
        if not mesh.uv_layers:
            mesh.uv_layers.new(name="UVMap")
        uv = mesh.uv_layers[0].data
        world = worlds[place.obj.name]
        for poly in place.faces:
            for li in poly.loop_indices:
                a, b = project(place.cls, world[mesh.loops[li].vertex_index])
                uv[li].uv = ((place.x + PAD + (a - place.lo[0]) * place.density) / SIZE,
                             (place.y + PAD + (b - place.lo[1]) * place.density) / SIZE)
    print(f"Laid out {len(places)} places at {density} pixels per unit")
    return places, worlds


def edge_pairs(place, world):
    """The edges (vertex index pairs) of the place's faces where they meet faces of another kind: a side's outline,
    a top's or an end's edges along the sides."""
    mesh = place.obj.data
    classes = {}
    for poly in mesh.polygons:
        classes[poly.index] = face_class(newell([world[i] for i in poly.vertices]))
    users = {}
    for poly in mesh.polygons:
        vs = list(poly.vertices)
        for k in range(len(vs)):
            users.setdefault(tuple(sorted((vs[k], vs[(k + 1) % len(vs)]))), []).append(poly.index)
    pairs = []
    own = {poly.index for poly in place.faces}
    for edge, faces in users.items():
        if not any(f in own for f in faces):
            continue
        others = [classes[f] for f in faces if f not in own]
        if place.cls == "side":
            keep = len(faces) == 1 or any(c != "side" for c in others)   # the outline (or an open edge)
        else:
            keep = any(c == "side" for c in others)
        if keep and (world[edge[0]] - world[edge[1]]).length > 1e-5:
            pairs.append(edge)
    return pairs


def trim_edges(place, world):
    """edge_pairs as 2D lines in the place's own units."""
    return [(project(place.cls, world[a]), project(place.cls, world[b])) for a, b in edge_pairs(place, world)]


def outlines(place, world):
    """A side place's outlines as closed 2D polygons (one for each side of the part; they lie on top of each other)."""
    neighbours = {}
    for a, b in edge_pairs(place, world):
        neighbours.setdefault(a, []).append(b)
        neighbours.setdefault(b, []).append(a)
    loops, seen = [], set()
    for start in sorted(neighbours):
        if start in seen:
            continue
        loop, prev, cur = [start], None, start
        seen.add(start)
        while True:
            nxt = next((v for v in neighbours[cur] if v != prev and v not in seen), None)
            if nxt is None:
                break
            loop.append(nxt)
            seen.add(nxt)
            prev, cur = cur, nxt
        if len(loop) >= 3 and start in neighbours[cur]:     # only loops that close (the other side draws the same)
            loops.append([project(place.cls, world[i]) for i in loop])
    return loops


def inset(polygon, distance):
    """The polygon moved inwards by `distance` (each edge moved in, corners where the moved edges meet; very short
    edges dropped first, and sharp corners kept from shooting out)."""
    P = [np.asarray(p, float) for p in polygon]
    P = [p for k, p in enumerate(P) if np.linalg.norm(p - P[k - 1]) > distance * 0.25]
    n = len(P)
    if n < 3:
        return []
    area = sum(P[k][0] * P[(k + 1) % n][1] - P[(k + 1) % n][0] * P[k][1] for k in range(n)) / 2
    side = 1.0 if area > 0 else -1.0                          # anticlockwise: inwards is to the left
    out = []
    for k in range(n):
        a, b, c = P[k - 1], P[k], P[(k + 1) % n]
        d1, d2 = (b - a) / np.linalg.norm(b - a), (c - b) / np.linalg.norm(c - b)
        n1, n2 = side * np.array([-d1[1], d1[0]]), side * np.array([-d2[1], d2[0]])
        cross = d1[0] * d2[1] - d1[1] * d2[0]
        if abs(cross) < 1e-4:
            q = b + n1 * distance
        else:
            r = (b + n2 * distance) - (a + n1 * distance)
            q = a + n1 * distance + d1 * ((r[0] * d2[1] - r[1] * d2[0]) / cross)
        corner = b + (n1 + n2) / max(np.linalg.norm(n1 + n2), 1e-9) * distance
        if np.linalg.norm(q - b) > distance * 3:
            q = corner
        out.append(q)
    return out


# --------------------------------------------------------------------- drawing a design into a place

def S(points, width, color, glow=None, closed=False, alpha=1.0):
    """A stroke (width: one or one per point; 0 makes a point)."""
    return {"op": "stroke", "pts": np.asarray(points, float), "w": width, "color": color, "glow": glow,
            "closed": closed, "alpha": alpha}


def F(points, color, glow=None, alpha=1.0):
    """A filled shape."""
    return {"op": "fill", "pts": np.asarray(points, float), "color": color, "glow": glow, "alpha": alpha}


def D(center, radius, color, glow=None, alpha=1.0):
    """A dot."""
    return {"op": "disc", "pts": np.asarray(center, float), "r": radius, "color": color, "glow": glow, "alpha": alpha}


class Pen:
    """Draws ops given in the gun's own units (a place's 2D coordinates, see project) into one place of the picture,
    and of the glow picture when the skin has one (what an op does not make glow is painted black there, so a
    shape on top hides the glow under it)."""

    def __init__(self, place, color, glow=None):
        self.place, self.color, self.glow = place, color, glow
        self.d = place.density
        clip = (place.x, place.y, place.x + place.w, place.y + place.h)
        for canvas in (color, glow):
            if canvas is not None:
                canvas.clip = clip

    def P(self, pts):
        a = np.asarray(pts, float).reshape(-1, 2)
        return np.stack([self.place.x + PAD + (a[:, 0] - self.place.lo[0]) * self.d,
                         self.place.y + PAD + (a[:, 1] - self.place.lo[1]) * self.d], axis=1)

    def draw(self, ops):
        for op in ops:
            for canvas, color in ((self.color, op["color"]), (self.glow, op["glow"] or BLACK)):
                if canvas is None:
                    continue
                if op["op"] == "stroke":
                    width = np.asarray(op["w"], float) * self.d
                    canvas.stroke(self.P(op["pts"]), width, color, op["alpha"], op["closed"])
                elif op["op"] == "fill":
                    canvas.fill(self.P(op["pts"]), color, op["alpha"])
                else:
                    canvas.disc(self.P(op["pts"])[0], op["r"] * self.d, color, op["alpha"])

    def base(self, color, top=None, glow=BLACK):
        """Fills the whole place (and its border) with a colour, shading to `top` at its upper edge if given."""
        x0, y0, x1, y1 = self.place.x, self.place.y, self.place.x + self.place.w, self.place.y + self.place.h
        if top is None:
            self.color.rect(x0, y0, x1, y1, color)
        else:
            self.color.gradient(x0, y0 + PAD, x1, y1 - PAD, color, top)
            self.color.rect(x0, y0, x1, y0 + PAD, color)
            self.color.rect(x0, y1 - PAD, x1, y1, top)
        if self.glow is not None:
            self.glow.rect(x0, y0, x1, y1, glow)


# --------------------------------------------------------------------- motifs (all in the gun's units)

def along(line, t):
    """Point, direction and left normal at fraction t of a line."""
    pt, d = p2.point_at(line, t)
    return pt, d, np.array([-d[1], d[0]])


def vine(points, w0, w1, color, glow=None, step=0.01):
    """A stem through the points, `w0` thick at its start tapering to `w1`; returns (its line, its ops)."""
    line = p2.resample(p2.smooth(points, 16), step)
    return line, [S(line, np.linspace(w0, w1, len(line)), color, glow)]


def leaf_on(line, t, side, length, width, line_color, fill, line_w, angle=0.85, bend=0.18, glow=None):
    """A leaf growing from a line at fraction t to its left (side 1) or right (-1), outlined, with a vein."""
    pt, d, n = along(line, t)
    direction = d * math.cos(angle) + n * side * math.sin(angle)
    tip = pt + direction * length
    poly = p2.leaf(pt, tip, width, bend=bend * side)
    vein = [pt + (tip - pt) * 0.1, pt + (tip - pt) * 0.55 + n * side * width * 0.08, pt + (tip - pt) * 0.82]
    return [F(poly, fill, glow), S(poly, line_w, line_color, glow, closed=True),
            S(p2.quadratic(*vein, 10), np.linspace(line_w * 0.9, line_w * 0.2, 10), line_color, glow)]


def tendril(line, t, side, size, color, width, turns=1.3, glow=None):
    """A curling tendril springing from a line: a spiral that starts on the line and winds inwards."""
    pt, d, n = along(line, t)
    centre = pt + n * side * size + d * size * 0.35
    r0 = float(np.linalg.norm(pt - centre))
    a0 = math.atan2(pt[1] - centre[1], pt[0] - centre[0])
    tangent = np.array([-math.sin(a0), math.cos(a0)])
    sign = 1.0 if tangent @ d > 0 else -1.0
    curl = p2.spiral(centre, r0, r0 * 0.18, a0, a0 + sign * turns * 2 * math.pi, 60)
    return [S(curl, np.linspace(width, width * 0.35, len(curl)), color, glow)]


def flower(centre, radius, petals, turn, line_color, fills, line_w, heart, heart_line=None, glow=None, inner=0.17,
           petal_width=0.42, layers=1, inner_fill=None):
    """A flower seen from the front: rounded petals with a vein each, and a round heart with a ring of dots; with
    layers=2 a second, smaller ring of petals (in inner_fill) sits between the first ones."""
    c = np.asarray(centre, float)
    ops = []
    for k in range(petals):
        a = turn + 2 * math.pi * k / petals
        poly = p2.petal(c, a, radius * inner, radius, radius * petal_width)
        ops += [F(poly, fills[k % len(fills)], glow), S(poly, line_w, line_color, glow, closed=True)]
        d = np.array([math.cos(a), math.sin(a)])
        ops.append(S([c + d * radius * 0.34, c + d * radius * 0.74], [line_w * 0.85, line_w * 0.15], line_color, glow))
    if layers > 1:
        for k in range(petals):
            a = turn + math.pi / petals + 2 * math.pi * k / petals
            poly = p2.petal(c, a, radius * inner, radius * 0.64, radius * petal_width * 0.62)
            ops += [F(poly, inner_fill or fills[-1], glow), S(poly, line_w * 0.85, line_color, glow, closed=True)]
    ops += [D(c, radius * 0.23, heart, glow), S(p2.ellipse(c, radius * 0.23, radius * 0.23), line_w * 0.8,
                                                 heart_line or line_color, glow, closed=True)]
    for k in range(petals):
        a = turn + math.pi / petals + 2 * math.pi * k / petals
        ops.append(D(c + np.array([math.cos(a), math.sin(a)]) * radius * 0.33, line_w * 0.75, heart_line or line_color, glow))
    return ops


def bud(base, direction, length, line_color, fill, line_w, glow=None):
    """A closed bud: a pointed oval with two small sepals."""
    base = np.asarray(base, float)
    d = np.asarray(direction, float) / np.linalg.norm(direction)
    n = np.array([-d[1], d[0]])
    tip = base + d * length
    body = p2.leaf(base + d * length * 0.15, tip, length * 0.32, bend=0.0)
    ops = [F(body, fill, glow), S(body, line_w, line_color, glow, closed=True)]
    for side in (-1, 1):
        sepal = p2.leaf(base, base + d * length * 0.45 + n * side * length * 0.22, length * 0.08, bend=0.1 * side)
        ops += [F(sepal, line_color, glow)]
    return ops


def berries(centre, size, color, glow=None):
    """Three little dots."""
    c = np.asarray(centre, float)
    return [D(c + np.array([math.cos(a), math.sin(a)]) * size, size * 0.62, color, glow)
            for a in (math.pi / 2, math.pi / 2 + 2.1, math.pi / 2 + 4.2)]


def branch(start, end, bulge, width, color, glow=None):
    """A short curved stem from start to end (a flower's stalk), `bulge` bending it sideways."""
    start, end = np.asarray(start, float), np.asarray(end, float)
    d = end - start
    mid = start + d / 2 + np.array([-d[1], d[0]]) * bulge
    line = p2.quadratic(start, mid, end, 16)
    return [S(line, np.linspace(width, width * 0.7, len(line)), color, glow)]


# --------------------------------------------------------------------- Porcelain: cobalt flowers on white glaze

def porcelain():
    """White glaze with cobalt-blue flowers, leaves and curling vines on the receiver and the magazine; the stock,
    pistol grip and handguard dark navy with gold flowers; thin gold edges and a fine line inside them; glossy.
    An original pattern."""
    glaze, glaze_shade = p2.hex_color("#F7F9FC"), p2.hex_color("#E6EBF3")
    cobalt, cobalt_deep = p2.hex_color("#1F3D98"), p2.hex_color("#14297A")
    wash, wash_light, wash_mid = p2.hex_color("#7392DA"), p2.hex_color("#B3C5EF"), p2.hex_color("#3F62C0")
    navy, navy_top = p2.hex_color("#111B44"), p2.hex_color("#1B2A62")
    gold, gold_dark, gold_light = p2.hex_color("#DDB04A"), p2.hex_color("#8F6924"), p2.hex_color("#F4DA8C")
    lw = 0.0095   # cobalt line width
    fills = (wash, wash_mid, wash_light)

    # The receiver: one stem from the stock to the front, with flowers above and below its waves.
    body = []
    stem, ops = vine([(-2.24, 2.58), (-1.98, 2.70), (-1.72, 2.92), (-1.42, 2.97), (-1.12, 2.80), (-0.84, 2.58),
                      (-0.52, 2.52), (-0.18, 2.62), (0.14, 2.84), (0.44, 3.01), (0.80, 3.09)], 0.03, 0.014, cobalt_deep)
    body += branch((-1.66, 2.93), (-1.50, 2.66), -0.25, 0.016, cobalt_deep)
    body += branch((-0.62, 2.53), (-0.38, 2.86), 0.3, 0.016, cobalt_deep)
    body += branch((-1.13, 2.79), (-0.98, 2.98), 0.2, 0.012, cobalt_deep)
    body += branch((0.05, 2.76), (0.24, 2.6), 0.3, 0.011, cobalt_deep)
    body += branch((-1.95, 2.72), (-2.0, 2.97), -0.25, 0.011, cobalt_deep)
    body += ops
    for k, (t, side, length, width) in enumerate(((0.05, 1, 0.13, 0.052), (0.13, -1, 0.14, 0.054), (0.21, 1, 0.12, 0.048),
                                                  (0.29, -1, 0.14, 0.054), (0.37, 1, 0.13, 0.05), (0.45, -1, 0.12, 0.048),
                                                  (0.53, 1, 0.14, 0.054), (0.61, -1, 0.13, 0.05), (0.69, 1, 0.12, 0.048),
                                                  (0.78, -1, 0.13, 0.05), (0.86, 1, 0.11, 0.044), (0.93, -1, 0.09, 0.038))):
        body += leaf_on(stem, t, side, length, width, cobalt, fills[k % 3], lw)
    for t, side, size in ((0.17, -1, 0.05), (0.41, -1, 0.045), (0.57, 1, 0.048), (0.74, 1, 0.045)):
        body += tendril(stem, t, side, size, cobalt, 0.01)
    body += bud((-0.99, 2.97), (0.15, 1.0), 0.14, cobalt, wash_mid, lw)
    body += flower((-1.50, 2.66), 0.205, 6, 0.3, cobalt, (wash_light, wash), lw, gold, cobalt, layers=2, inner_fill=wash_mid)
    body += flower((-0.38, 2.88), 0.215, 7, -0.2, cobalt, (wash, wash_light), lw, gold, cobalt, layers=2, inner_fill=wash_mid)
    body += flower((0.84, 3.095), 0.115, 5, 0.6, cobalt, (wash_light, wash), lw * 0.9, gold, cobalt)
    body += flower((-2.0, 2.99), 0.075, 5, 0.2, cobalt, (wash_light,), lw * 0.8, gold, cobalt)
    body += flower((0.26, 2.59), 0.08, 5, 0.9, cobalt, (wash,), lw * 0.8, gold, cobalt)
    body += berries((-1.82, 2.53), 0.018, cobalt) + berries((-0.92, 2.50), 0.017, cobalt) + berries((0.52, 2.80), 0.016, cobalt)
    body += berries((-0.95, 3.12), 0.014, cobalt)

    # The magazine: a stem down its curve with flowers, leaves and a bud.
    mag, ops = vine([(-0.36, 2.40), (-0.33, 2.10), (-0.26, 1.80), (-0.08, 1.48), (0.18, 1.18), (0.44, 0.92),
                     (0.66, 0.70)], 0.024, 0.012, cobalt_deep)
    body += branch((-0.27, 1.95), (0.0, 1.92), 0.15, 0.014, cobalt_deep)
    body += branch((0.17, 1.19), (0.47, 1.19), -0.2, 0.012, cobalt_deep)
    body += ops
    for k, (t, side, length, width) in enumerate(((0.1, -1, 0.11, 0.044), (0.22, 1, 0.1, 0.04), (0.33, -1, 0.12, 0.046),
                                                  (0.45, 1, 0.11, 0.044), (0.57, -1, 0.12, 0.046), (0.69, 1, 0.1, 0.04),
                                                  (0.8, -1, 0.1, 0.04), (0.9, 1, 0.08, 0.034))):
        body += leaf_on(mag, t, side, length, width, cobalt, fills[(k + 1) % 3], lw)
    body += tendril(mag, 0.27, 1, 0.042, cobalt, 0.009) + tendril(mag, 0.62, -1, 0.04, cobalt, 0.009)
    body += flower((0.0, 1.92), 0.155, 6, 0.1, cobalt, (wash_light, wash), lw, gold, cobalt, layers=2, inner_fill=wash_mid)
    body += flower((0.5, 1.19), 0.085, 5, 0.4, cobalt, (wash_light,), lw * 0.85, gold, cobalt)
    body += bud((0.58, 0.84), (0.9, 0.55), 0.11, cobalt, wash_mid, lw)
    body += berries((-0.2, 1.55), 0.015, cobalt) + berries((0.3, 1.6), 0.015, cobalt)

    # The top of the receiver: a running scroll down the middle with leaves and little flowers.
    receiver_top = []
    ys = np.arange(-2.3, 1.2, 0.004)
    scroll = np.stack([ys, 0.09 * np.sin((ys + 2.3) * 2 * math.pi / 0.56)], axis=1)
    receiver_top.append(S(scroll, 0.016, cobalt_deep))
    for k, y in enumerate(np.arange(-2.3 + 0.14, 1.2, 0.28)):
        t = (y - ys[0]) / (ys[-1] - ys[0])
        receiver_top += leaf_on(scroll, t, 1 if k % 2 else -1, 0.1, 0.04, cobalt, fills[k % 3], lw * 0.9, angle=0.75)
        if k % 2 == 0:
            receiver_top += flower((y + 0.14, 0.0), 0.05, 5, 0.3, cobalt, (wash_light,), lw * 0.7, gold, cobalt)
    receiver_top += [S([(-2.4, 0.22), (1.3, 0.22)], 0.007, cobalt), S([(-2.4, -0.22), (1.3, -0.22)], 0.007, cobalt)]

    # The stock, pistol grip and handguard: gold flowers and vines on navy.
    wood = []
    stem, ops = vine([(-4.62, 2.05), (-4.35, 2.12), (-4.05, 2.22), (-3.70, 2.40), (-3.35, 2.40), (-3.00, 2.30),
                      (-2.65, 2.40), (-2.35, 2.55), (-2.10, 2.60)], 0.024, 0.012, gold)
    wood += branch((-2.6, 2.41), (-2.52, 2.63), -0.3, 0.012, gold)
    wood += ops
    for k, (t, side, length, width) in enumerate(((0.38, -1, 0.12, 0.046), (0.44, 1, 0.13, 0.05), (0.52, -1, 0.12, 0.046),
                                                  (0.6, 1, 0.13, 0.05), (0.68, -1, 0.12, 0.046), (0.77, 1, 0.11, 0.044),
                                                  (0.86, -1, 0.11, 0.042), (0.94, 1, 0.09, 0.036))):
        wood += leaf_on(stem, t, side, length, width, gold, gold_dark, lw)
    wood += tendril(stem, 0.56, -1, 0.055, gold, 0.01) + tendril(stem, 0.73, 1, 0.045, gold, 0.009)
    wood += flower((-4.02, 2.24), 0.25, 8, 0.2, gold, (gold_dark, navy_top), lw, gold_light, gold, layers=2,
                   inner_fill=gold_dark)
    wood += flower((-2.52, 2.66), 0.075, 5, 0.5, gold, (gold_dark,), lw * 0.85, gold_light, gold)
    for base, tip in (((-4.3, 2.4), (-4.5, 2.58)), ((-4.25, 2.38), (-4.3, 2.62)), ((-4.25, 2.05), (-4.5, 1.92))):
        wood += [F(p2.leaf(base, tip, 0.05, bend=0.15), gold_dark), S(p2.leaf(base, tip, 0.05, bend=0.15), lw, gold, closed=True)]
    wood += berries((-3.3, 2.16), 0.018, gold) + berries((-3.75, 2.6), 0.018, gold) + berries((-2.9, 2.52), 0.016, gold)
    grip, ops = vine([(-1.62, 2.36), (-1.72, 2.05), (-1.82, 1.75), (-1.90, 1.45)], 0.018, 0.01, gold)
    wood += ops
    for t, side in ((0.2, 1), (0.36, -1), (0.52, 1), (0.68, -1)):
        wood += leaf_on(grip, t, side, 0.1, 0.038, gold, gold_dark, lw * 0.9)
    wood += flower((-1.90, 1.45), 0.11, 6, 0.3, gold, (gold_dark,), lw * 0.9, gold_light, gold)
    guard, ops = vine([(0.48, 2.60), (0.80, 2.70), (1.10, 2.64), (1.40, 2.70), (1.72, 2.70), (2.02, 2.76),
                       (2.34, 2.72)], 0.02, 0.012, gold)
    wood += branch((1.38, 2.70), (1.50, 2.97), -0.2, 0.013, gold)
    wood += branch((0.92, 2.67), (0.80, 2.88), 0.25, 0.011, gold)
    wood += ops
    for k, (t, side, length, width) in enumerate(((0.06, 1, 0.1, 0.04), (0.15, -1, 0.11, 0.042), (0.26, 1, 0.1, 0.04),
                                                  (0.36, -1, 0.11, 0.042), (0.58, -1, 0.11, 0.042), (0.68, 1, 0.1, 0.04),
                                                  (0.78, -1, 0.11, 0.042), (0.9, 1, 0.1, 0.04))):
        wood += leaf_on(guard, t, side, length, width, gold, gold_dark, lw)
    wood += tendril(guard, 0.47, -1, 0.048, gold, 0.009)
    wood += flower((1.50, 2.97), 0.165, 6, 0.0, gold, (gold_dark, navy_top), lw, gold_light, gold, layers=2,
                   inner_fill=gold_dark)
    wood += flower((0.80, 2.90), 0.07, 5, 0.3, gold, (gold_dark,), lw * 0.8, gold_light, gold)
    wood += berries((2.06, 3.0), 0.016, gold) + berries((2.15, 2.58), 0.015, gold)

    # Tops of the stock and handguard: a gold laurel down the middle.
    laurel = [S([(-4.8, 0.0), (2.4, 0.0)], 0.011, gold)]
    for y in np.arange(-4.7, 2.4, 0.2):
        for side in (-1, 1):
            base = np.array([y, 0.0])
            laurel.append(F(p2.leaf(base, base + np.array([0.08, 0.06 * side]), 0.03, bend=0.1 * side), gold))

    return {
        "name": "Porcelain",
        "groups": {RECEIVER: "body", MAGAZINE: "body", STOCK: "wood", PISTOL_GRIP: "wood", HANDGUARD: "wood"},
        "base": {"body": (glaze_shade, glaze), "wood": (navy, navy_top)},
        "ops": {("body", "side"): body, ("wood", "side"): wood, (RECEIVER, "top"): receiver_top,
                (STOCK, "top"): laurel, (HANDGUARD, "top"): laurel},
        "trim": (gold, 0.044),
        "inset": {"body": (cobalt, 0.055, 0.008, None), "wood": (gold, 0.055, 0.007, None)},
        "surface": {"body": (0.08, 0.0), "wood": (0.16, 0.3)},     # roughness, metallic
        "plain": {                                                  # colour, roughness, metallic
            BARREL: ("#1D2338", 0.3, 0.7), GAS_TUBE: ("#1B2A62", 0.16, 0.3), GAS_BLOCK: ("#D9AE4C", 0.15, 0.85),
            FRONT_SIGHT: ("#D9AE4C", 0.15, 0.85), TRIGGER_GUARD[0]: ("#D9AE4C", 0.15, 0.85),
            TRIGGER_GUARD[1]: ("#D9AE4C", 0.15, 0.85), TRIGGER_GUARD[2]: ("#D9AE4C", 0.15, 0.85),
        },
        "glow": None,
    }


# --------------------------------------------------------------------- Riptide: cyan and white waves on black and teal

def wave_curl(centre, radius, width, color, highlight, glow=None, turns=1.35, tail=3.0):
    """A breaking wave rolling forward (+y): a tail rising from behind and below, the lip curling over the top and
    winding inwards (clockwise), thickest where they meet; a thin highlight inside it."""
    c = np.asarray(centre, float)
    a0 = 0.75 * math.pi                                     # where the lip leaves the tail (upper back)
    coil = p2.spiral(c, radius, radius * 0.16, a0, a0 - turns * 2 * math.pi, 120)
    join = coil[0]
    start = c + np.array([-tail * radius, -0.95 * radius])
    rise = p2.bezier(start, start + np.array([1.3 * radius, 0.05 * radius]), join - np.array([0.55, 0.55]) * radius, join, 40)
    line = p2.resample(np.vstack([rise[:-1], coil]), 0.006)
    s = p2.arc_lengths(line)
    k = len(rise) / (len(rise) + len(coil))                 # roughly where the coil starts
    w = width * np.where(s < k, (s / k) ** 0.7, np.clip((1 - s) / (1 - k), 0, 1) ** 0.85)
    inner = p2.offset_line(line, -width * 0.32)
    keep = (s > k * 0.45) & (s < 0.86)
    wi = width * 0.38 * np.sin(np.clip((s - k * 0.45) / (0.86 - k * 0.45), 0, 1) * math.pi) ** 0.8
    return [S(line, w, color, glow), S(inner[keep], wi[keep], highlight)]


def swoosh(points, width, color, glow=None, peak=0.3, hook=0.0):
    """A tribal swoosh: a smooth line pointed at both ends, thickest at `peak`; `hook` (> 0) ends it in a small
    curl of that size, turning clockwise."""
    line = p2.smooth(points, 16)
    if hook > 0:
        end, before = line[-1], line[-2]
        d = (end - before) / np.linalg.norm(end - before)
        n = np.array([d[1], -d[0]])                         # to the right: a clockwise curl
        c = end + n * hook
        a0 = math.atan2(end[1] - c[1], end[0] - c[0])
        line = np.vstack([line, p2.spiral(c, hook, hook * 0.25, a0, a0 - 1.6 * math.pi, 40)[1:]])
    line = p2.resample(line, 0.006)
    s = p2.arc_lengths(line)
    w = width * np.where(s < peak, (s / peak) ** 0.6, ((1 - s) / (1 - peak)) ** 0.9)
    return line, [S(line, w, color, glow)]


def riptide():
    """Black and deep teal with big swirling cyan and white waves (cyan as on the owner's LS gloves, #00FFE9) and cyan
    edges; the cyan glows a little. An original pattern, one picture along the whole gun."""
    ink, teal_deep, teal, teal_light = (p2.hex_color(c) for c in ("#05070A", "#053B42", "#0A5F67", "#108A90"))
    cyan, cyan_dim, white = p2.hex_color("#00FFE9"), p2.hex_color("#00B9AB"), p2.hex_color("#F2FFFD")
    glow_cyan, glow_dim = cyan, tuple(c * 0.6 for c in cyan)

    # The sea: under a wave line that runs the length of the gun, lighter teal near its surface.
    surface = p2.smooth([(-4.95, 1.9), (-4.35, 2.02), (-3.65, 1.95), (-3.0, 2.18), (-2.45, 2.24), (-1.9, 2.5),
                         (-1.3, 2.47), (-0.75, 2.55), (-0.15, 2.5), (0.45, 2.62), (1.05, 2.6), (1.6, 2.7),
                         (2.45, 2.64)], 16)
    side = []
    for drop, color in ((0.0, teal_light), (0.07, teal), (0.34, teal_deep)):
        band = surface - np.array([0.0, drop])
        side.append(F(np.vstack([band, [[2.6, -0.5], [-5.1, -0.5]]]), color))
    side.append(S(surface, 0.02, cyan, glow_cyan))
    side.append(S(surface - np.array([0.0, 0.22]), 0.01, cyan_dim, glow_dim, alpha=0.7))

    # Broad swooshes behind the waves: white and teal currents sweeping to the muzzle.
    for pts, width, color, glow in (
            ([(-4.7, 2.62), (-4.0, 2.72), (-3.2, 2.66), (-2.5, 2.55)], 0.11, teal, None),
            ([(-4.6, 2.55), (-3.9, 2.6), (-3.3, 2.52), (-2.7, 2.42)], 0.05, white, None),
            ([(-2.15, 2.98), (-1.6, 3.1), (-0.9, 3.1), (-0.3, 3.02)], 0.1, teal, None),
            ([(-2.05, 2.92), (-1.55, 3.02), (-1.05, 3.0)], 0.045, white, None),
            ([(0.05, 2.98), (0.6, 3.12), (1.2, 3.16), (1.5, 3.1)], 0.09, teal, None),
            ([(0.15, 2.92), (0.6, 3.03), (1.05, 3.04)], 0.04, white, None),
            ([(1.95, 3.12), (2.2, 3.17), (2.42, 3.1)], 0.05, white, None)):
        side += swoosh(pts, width, color, glow)[1]
    # Breaking waves on the stock, the receiver, the handguard, the magazine and the grip: a teal shadow under
    # each, then the cyan lip with a white highlight inside it.
    for centre, radius, width, tail, color, glow in (((-3.95, 2.27), 0.36, 0.14, 2.6, cyan, glow_cyan),
                                                     ((-0.78, 2.79), 0.3, 0.12, 2.8, cyan, glow_cyan),
                                                     ((1.68, 2.88), 0.27, 0.11, 2.5, cyan, glow_cyan),
                                                     ((0.22, 1.5), 0.23, 0.09, 2.2, cyan, glow_cyan),
                                                     ((-1.86, 1.78), 0.15, 0.06, 2.0, cyan_dim, glow_dim)):
        c = np.asarray(centre)
        side.append(D(c, radius * 0.75, teal_deep))
        shadow = wave_curl(c + np.array([0.035, -0.035]), radius, width * 1.25, teal, teal, None, tail=tail)
        side += shadow[:1]
        side += wave_curl(c, radius, width, color, white, glow, tail=tail)
    # Currents under the water and on the magazine and grip: pointed cyan and white streaks.
    for pts, width, color, glow in (
            ([(-0.38, 2.25), (-0.32, 1.9), (-0.16, 1.55), (0.12, 1.15), (0.5, 0.75)], 0.05, white, None),
            ([(-0.2, 2.3), (-0.1, 2.0), (0.12, 1.75)], 0.035, cyan_dim, glow_dim),
            ([(-1.62, 2.3), (-1.72, 2.0), (-1.84, 1.62), (-1.98, 1.3)], 0.04, white, None),
            ([(-3.5, 1.96), (-3.0, 2.05), (-2.45, 2.07)], 0.05, white, None),
            ([(-4.55, 1.78), (-4.1, 1.85), (-3.7, 1.82)], 0.035, cyan_dim, glow_dim),
            ([(0.7, 2.52), (1.2, 2.56), (1.6, 2.6)], 0.035, cyan_dim, glow_dim)):
        side += swoosh(pts, width, color, glow, peak=0.4)[1]
    for (y, z), r in (((0.02, 2.12), 0.035), ((0.16, 1.98), 0.02), ((0.62, 1.0), 0.025), ((-1.74, 1.55), 0.025),
                      ((-4.35, 1.75), 0.028), ((-2.75, 2.13), 0.022), ((1.25, 2.5), 0.02)):
        side.append(S(p2.ellipse((y, z), r, r, n=24), 0.009, cyan, glow_cyan, closed=True))
    # Foam: white dots flying off the crests.
    for (y, z), r in (((-3.5, 2.66), 0.022), ((-3.4, 2.55), 0.013), ((-0.4, 3.08), 0.02), ((-0.32, 2.98), 0.012),
                      ((2.02, 3.08), 0.018), ((2.1, 3.0), 0.011), ((0.52, 1.72), 0.016)):
        side.append(D((y, z), r, white))

    # Tops: a teal band down the middle with cyan chevrons pointing to the muzzle.
    top = [F([(-5.0, -0.11), (2.6, -0.11), (2.6, 0.11), (-5.0, 0.11)], teal)]
    for y in np.arange(-4.8, 2.5, 0.3):
        top.append(S([(y - 0.07, -0.08), (y + 0.04, 0.0), (y - 0.07, 0.08)], 0.026, cyan, glow_cyan))
    top += [S([(-5.0, 0.17), (2.6, 0.17)], 0.008, cyan_dim, glow_dim), S([(-5.0, -0.17), (2.6, -0.17)], 0.008, cyan_dim, glow_dim)]

    group = "all"
    return {
        "name": "Riptide",
        "groups": {name: group for name in PAINTED},
        "base": {group: (ink, ink)},
        "ops": {(group, "side"): side, (RECEIVER, "top"): top, (STOCK, "top"): top, (HANDGUARD, "top"): top},
        "trim": (cyan_dim, 0.03),
        "trim_glow": glow_dim,
        "surface": {group: (0.22, 0.15)},
        "plain": {
            BARREL: ("#121519", 0.3, 0.6), GAS_TUBE: ("#0A5F67", 0.25, 0.3),
            GAS_BLOCK: ("#00FFE9", 0.2, 0.1, 0.2), FRONT_SIGHT: ("#00FFE9", 0.2, 0.1, 0.2),
            TRIGGER_GUARD[0]: ("#00D9C8", 0.25, 0.1), TRIGGER_GUARD[1]: ("#00D9C8", 0.25, 0.1),
            TRIGGER_GUARD[2]: ("#00D9C8", 0.25, 0.1),
        },
        "glow": "#4D4D4D",       # how strongly the glow picture shines (parts.json "emission")
    }


# --------------------------------------------------------------------- pictures, materials and the new .blend

def scales(name, cls):
    """How sharp each place is, relative to the rest: the receiver and handguard are what a player sees most."""
    if cls == "end":
        return 0.5
    if name == RECEIVER:
        return 1.3
    if name == HANDGUARD:
        return 1.15
    return 0.9 if cls == "top" else 1.0


def paint(skin, places, worlds):
    """The skin's picture (and glow picture): every place's base colour, its design and its edges."""
    color = p2.Canvas(SIZE, SIZE, (0.5, 0.5, 0.5))
    glow = p2.Canvas(SIZE, SIZE, BLACK) if skin["glow"] else None
    trim_color, trim_width = skin["trim"]
    for place in places:
        group = skin["groups"][place.obj.name]
        world = worlds[place.obj.name]
        pen = Pen(place, color, glow)
        low, high = skin["base"][group]
        pen.base(low, high) if place.cls == "side" else pen.base(high if place.cls == "top" else low)
        # The part's own design for this kind of face, else its group's.
        pen.draw(skin["ops"].get((place.obj.name, place.cls), skin["ops"].get((group, place.cls), [])))
        frame = skin.get("inset", {}).get(group)
        if frame and place.cls == "side":                   # a thin line round each side panel, inside its edge
            line_color, distance, width, line_glow = frame
            for loop in outlines(place, world):
                ring = inset(loop, distance)
                if ring:
                    pen.draw([S(ring, width, line_color, line_glow, closed=True)])
        pen.draw([S([a, b], trim_width, trim_color, skin.get("trim_glow")) for a, b in trim_edges(place, world)])
    for canvas in (color, glow):
        if canvas is not None:
            canvas.clip = None
    return color, glow


def picture(canvas, name, folder):
    """The canvas as a PNG packed in the .blend (its path, //<name>.png, only names it: Tools/export_gun_fbx.py copies
    it next to the exported model under that name)."""
    path = os.path.join(folder, name + ".png")
    canvas.save_png(path)
    image = bpy.data.images.load(path)
    image.pack()
    image.name = name
    image.filepath_raw = "//" + name + ".png"
    return image


def material(name, color="#808080", rough=0.5, metal=0.0, image=None, glow_image=None, glow="#000000", emission=0.0):
    mat = bpy.data.materials.new(name)
    if mat.node_tree is None:   # Blender before 5 (since 5.0 every material has its node tree)
        mat.use_nodes = True
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    bsdf = next((n for n in nodes if n.type == "BSDF_PRINCIPLED"), None)
    if bsdf is None:
        bsdf = nodes.new("ShaderNodeBsdfPrincipled")
        out = next((n for n in nodes if n.type == "OUTPUT_MATERIAL"), None) or nodes.new("ShaderNodeOutputMaterial")
        links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    bsdf.inputs["Base Color"].default_value = linear(color)
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    mat.diffuse_color = linear(color)
    mat.roughness, mat.metallic = rough, metal
    if image is not None:
        tex = nodes.new("ShaderNodeTexImage")
        tex.image = image
        tex.location = (-420, 260)
        links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    if glow_image is not None:
        # The glow picture times a colour (Tools/blender_looks.py reads that colour as the part's "emission").
        tex = nodes.new("ShaderNodeTexImage")
        tex.image = glow_image
        tex.location = (-640, -200)
        mix = nodes.new("ShaderNodeMix")
        mix.data_type, mix.blend_type = "RGBA", "MULTIPLY"
        mix.location = (-300, -200)
        mix.inputs["Factor"].default_value = 1.0
        a = next(i for i in mix.inputs if i.type == "RGBA" and i.name == "A")
        b = next(i for i in mix.inputs if i.type == "RGBA" and i.name == "B")
        b.default_value = linear(glow)
        links.new(tex.outputs["Color"], a)
        links.new(next(o for o in mix.outputs if o.type == "RGBA"), bsdf.inputs["Emission Color"])
        bsdf.inputs["Emission Strength"].default_value = 1.0
    elif emission > 0:
        bsdf.inputs["Emission Color"].default_value = linear(color)
        bsdf.inputs["Emission Strength"].default_value = emission
    return mat


def give(obj, mat):
    """The object's only material, on every face."""
    obj.data.materials.clear()
    obj.data.materials.append(mat)
    for slot in obj.material_slots:
        slot.link = "DATA"
    for poly in obj.data.polygons:
        poly.material_index = 0


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    makers = {"porcelain": porcelain, "riptide": riptide}
    if len(args) != 1 or args[0].lower() not in makers:
        raise SystemExit("Usage: blender -b Art/Blender/ak47.blend --factory-startup -P Tools/make_ak_skins.py -- porcelain|riptide")
    source = bpy.data.filepath
    if os.path.basename(source).lower() != "ak47.blend" or any(n not in bpy.data.objects for n in PAINTED + (BARREL, GAS_TUBE)):
        raise SystemExit("Open Art/Blender/ak47.blend (the AK-47's own model) with this script.")
    skin = makers[args[0].lower()]()
    name = "AK47_" + skin["name"]
    out_path = os.path.join(os.path.dirname(source), name + ".blend")

    places, worlds = lay_out([bpy.data.objects[n] for n in PAINTED], scales)
    color, glow = paint(skin, places, worlds)
    folder = tempfile.mkdtemp(prefix="ak_skin_")
    image = picture(color, name, folder)
    glow_image = picture(glow.half(), name + "_glow", folder) if glow is not None else None

    old_materials, old_images = set(bpy.data.materials), set(bpy.data.images) - {image, glow_image}
    for part in PAINTED:
        group = skin["groups"][part]
        rough, metal = skin["surface"][group]
        give(bpy.data.objects[part], material(f"{skin['name']} {group} {part}", "#FFFFFF", rough, metal, image,
                                              glow_image, skin["glow"] or "#000000"))
    for part, look in skin["plain"].items():
        hexcolor, rough, metal = look[:3]
        give(bpy.data.objects[part], material(f"{skin['name']} {part}", hexcolor, rough, metal,
                                              emission=look[3] if len(look) > 3 else 0.0))
    for mat in old_materials:
        bpy.data.materials.remove(mat)
    for img in old_images:
        if img.name not in ("Render Result", "Viewer Node"):
            bpy.data.images.remove(img)
    bpy.data.orphans_purge(do_local_ids=True, do_linked_ids=False, do_recursive=True)

    bpy.context.preferences.filepaths.save_version = 0      # no .blend1 copies next to it
    bpy.ops.wm.save_as_mainfile(filepath=out_path, check_existing=False)
    print("Saved", out_path, "pictures:", [i.name for i in bpy.data.images if i.packed_file])


main()
