"""Makes the Birthday RPG (1.22.9), low-poly, as new .blend files (Tools/export_models.ps1 then exports them):

    blender -b --factory-startup --python Tools/make_birthday_rpg.py -- launcher Art/Blender/RPG_Birthday.blend
    blender -b --factory-startup --python Tools/make_birthday_rpg.py -- coin Art/Blender/RPG_Bitcoin.blend

  - The launcher is a giant party popper: a candy-striped tube, a heat shield iced with chocolate and sprinkles, a party hat
    on its tail, a birthday cake with three burning candles on top, bunting underneath, a ribbon with a bow and curly
    streamers round the popper's neck, a gold bitcoin stuck in its mouth, ready to go, and a small one as a rosette on the
    bow, facing whoever holds the launcher (the popper hides the loaded one from him, but for its top edge).
  - The coin is what it fires (the skin's projectile): orange with a gold rim and a raised white bitcoin sign on both
    sides, readable from either. The one in the launcher's mouth is the same coin, smaller.

Everything is given in the game's own metres, as the launcher lies in the hands (x right, y up, z forward, the tube's
axis at y 0; at() turns that into Blender's axes), over exactly the length of the game's box RPG (z -0.425 to 0.76) and
centred on its height, so WeaponModels.BuildFromModel fits it one to one and the grips are where the hands are
(PlayerController.SetGripPositions: the right hand at z 0.05, the left one at about 0.33).

Objects by role (export_models.ps1): BDay_tube is Main and BDay_grip Grip (the tube's middle is ahead of the grip's, which
is how the game knows the front); BDay_coin is "Loaded": the round in the launcher, which the first-person view hides
once it is fired (PlayerController); the rest are details. Small many-coloured things share one part: each of their faces
takes one flat colour of a small palette picture. All pictures are painted here and packed into the .blend.
"""
import math
import os
import random
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import make_pattern_skins as ps  # noqa: E402  (material: a picture or a colour, with a glow)
import make_whiteout_skins as ws  # noqa: E402  (packed_picture)
import paint2d as p2  # noqa: E402  (Canvas, bezier: plain numpy)

BACK, FRONT = -0.425, 0.76      # the box RPG's ends (WeaponModels.BuildFromBoxes "rpg") ...
MIDDLE_Y = -0.0275              # ... and the middle of its height: the model's height is centred there

PINK, SKY, YELLOW, MINT = "#FF4F98", "#35B6F2", "#FFD23F", "#45D69B"
VIOLET, WHITE, ORANGE, DARK = "#6B3FD4", "#FFF9F0", "#FF8A2B", "#2A1650"
PALETTE = [PINK, SKY, YELLOW, MINT, VIOLET, WHITE, ORANGE, DARK]
GOLD = "#F5B731"
CHOCOLATE = "#5A2F1E"
# The coin's own palette: bitcoin orange, the gold rim, the darker gold between the edge's ridges, the white sign.
COIN = ["#F7931A", "#FFC83D", "#C97F10", "#FFFDF4"]


def at(x, y, z):
    """The game's (right, up, forward) as a point in Blender, so that Unity's import gives it back."""
    return Vector((-x, -z, y))


# ------------------------------------------------------------------------------------------------ meshes

class Shape:
    """A mesh being built: closed pieces added one after another, each face with its UVs."""

    def __init__(self):
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")

    def face(self, points, uvs):
        """A face of its own corners (nothing is shared, so every face stays flat); `uvs` one per corner, or one for all."""
        f = self.bm.faces.new([self.bm.verts.new(p) for p in points])
        for k, loop in enumerate(f.loops):
            loop[self.uv].uv = uvs if isinstance(uvs, tuple) else uvs[k]
        return f

    def piece(self, build, first=None):
        """Runs `build(face)` and turns the faces it made to look outwards. Blender guesses that right for a closed piece
        only: for an open one `first` is the way its first face has to look (the game draws a face from its front only)."""
        made = []
        build(lambda points, uvs: made.append(self.face(points, uvs)))
        verts = list({v for f in made for v in f.verts})
        bmesh.ops.remove_doubles(self.bm, verts=verts, dist=1e-6)   # joined, so the next line sees one piece
        made = [f for f in made if f.is_valid]
        bmesh.ops.recalc_face_normals(self.bm, faces=made)
        if first is not None:
            made[0].normal_update()
            if made[0].normal.dot(first) < 0:
                bmesh.ops.reverse_faces(self.bm, faces=made)

    def object(self, name, mat):
        mesh = bpy.data.meshes.new(name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        mesh.materials.append(mat)
        return obj


def cell(index, count):
    """The UV of a palette picture's colour: the middle of its square."""
    return ((index + 0.5) / count, 0.5)


def colour(name):
    return cell(PALETTE.index(name), len(PALETTE))


def along_z(x, y, z):
    return at(x, y, z)


def upright(cx, cz):
    """Turned parts that stand upright (the cake, the candles): the axis along y at (cx, cz)."""
    return lambda a, b, h: at(cx + a, h, cz + b)


def turned(shape, profile, sides, place=along_z, uv=None, caps=(True, True), turn=0.5, inside=False):
    """A turned part: `profile` [(h, r)] along its axis; `place(a, b, h)` puts a point of it. `uv`: one flat colour, or
    None for the part's own picture (across: along the profile, up: round it). `inside`: seen from within (the hollows
    of the hat and of the popper)."""
    lengths = np.concatenate([[0.0], np.cumsum([math.dist(a, b) for a, b in zip(profile, profile[1:])])])
    lengths = lengths / lengths[-1]

    def ring(h, r):
        return [place(r * math.cos(2 * math.pi * (k + turn) / sides), r * math.sin(2 * math.pi * (k + turn) / sides), h)
                for k in range(sides)]

    def build(face):
        rings = [ring(h, r) for h, r in profile]
        for i in range(len(profile) - 1):
            for k in range(sides):
                n = (k + 1) % sides
                corners = [rings[i][k], rings[i][n], rings[i + 1][n], rings[i + 1][k]]
                uvs = uv or [(lengths[i], k / sides), (lengths[i], (k + 1) / sides),
                             (lengths[i + 1], (k + 1) / sides), (lengths[i + 1], k / sides)]
                face(corners, uvs)
        for end, capped in ((0, caps[0]), (-1, caps[1])):
            if capped:
                face(rings[end], uv or (float(lengths[end]), 0.02))
    h, a = profile[0][0], 2 * math.pi * (0.5 + turn) / sides
    out = place(math.cos(a), math.sin(a), h) - place(0.0, 0.0, h)
    shape.piece(build, -out if inside else out)


def between(a, b, steps):
    """A cone's profile in several steps: its picture would look skewed on faces much wider at one end."""
    return [(a[0] + (b[0] - a[0]) * k / steps, a[1] + (b[1] - a[1]) * k / steps) for k in range(steps + 1)]


def tube_ring(shape, z0, z1, outer, inner, sides, uv):
    """A flat ring round the axis with a hole (the popper's rim)."""
    def build(face):
        def p(r, k, z):
            a = 2 * math.pi * (k + 0.5) / sides
            return at(r * math.cos(a), r * math.sin(a), z)
        for k in range(sides):
            n = k + 1
            face([p(outer, k, z0), p(outer, n, z0), p(outer, n, z1), p(outer, k, z1)], uv)
            face([p(inner, k, z0), p(inner, n, z0), p(inner, n, z1), p(inner, k, z1)], uv)
            for z in (z0, z1):
                face([p(inner, k, z), p(inner, n, z), p(outer, n, z), p(outer, k, z)], uv)
    shape.piece(build)


def box(shape, x0, x1, y0, y1, z0, z1, uv):
    def build(face):
        c = [[(x, y, z) for x in (x0, x1)] for y in (y0, y1) for z in (z0, z1)]   # [y,z][x]
        a, b, d, e = c
        for quad in ([a[0], a[1], b[1], b[0]], [d[0], d[1], e[1], e[0]], [a[0], b[0], e[0], d[0]],
                     [a[1], b[1], e[1], d[1]], [a[0], a[1], d[1], d[0]], [b[0], b[1], e[1], e[0]]):
            face([at(*p) for p in quad], uv)
    shape.piece(build)


def strip(shape, middle, wide, thick, uv):
    """A ribbon: a line of points (game metres), at each a half width vector and a half thickness vector."""
    def build(face):
        rings = []
        for p, w, t in zip(middle, wide, thick):
            p, w, t = Vector(p), Vector(w), Vector(t)
            rings.append([at(*(p + w + t)), at(*(p - w + t)), at(*(p - w - t)), at(*(p + w - t))])
        for a, b in zip(rings, rings[1:]):
            for k in range(4):
                n = (k + 1) % 4
                face([a[k], a[n], b[n], b[k]], uv)
        face(rings[0], uv)
        face(rings[-1], uv)
    shape.piece(build)


def plate(shape, outline, x0, x1, uv):
    """A flat piece in the launcher's upright plane (y, z), from x0 to x1."""
    def build(face):
        n = len(outline)
        face([at(x0, y, z) for y, z in outline], uv)
        face([at(x1, y, z) for y, z in outline], uv)
        for k in range(n):
            (ya, za), (yb, zb) = outline[k], outline[(k + 1) % n]
            face([at(x0, ya, za), at(x0, yb, zb), at(x1, yb, zb), at(x1, ya, za)], uv)
    shape.piece(build)


# ------------------------------------------------------------------------------------------------ the coin

def bitcoin_sign():
    """The bitcoin sign, upright: its outline (counter-clockwise) and its two holes, about 1 high, middle at (0, 0)."""
    h, prong = 0.43, 0.15

    def curve(*points):
        return [tuple(p) for p in p2.bezier(*points, 6)][1:]

    outline = [(-0.42, -h), (-0.17, -h), (-0.17, -h - prong), (-0.07, -h - prong), (-0.07, -h),
               (0.03, -h), (0.03, -h - prong), (0.13, -h - prong), (0.13, -h)]
    outline += curve((0.13, -h), (0.35, -h), (0.44, -0.33), (0.44, -0.2))
    outline += curve((0.44, -0.2), (0.44, -0.07), (0.36, 0.0), (0.25, 0.03))
    outline += curve((0.25, 0.03), (0.33, 0.07), (0.38, 0.14), (0.38, 0.22))
    outline += curve((0.38, 0.22), (0.38, 0.35), (0.29, h), (0.13, h))
    outline += [(0.13, h + prong), (0.03, h + prong), (0.03, h), (-0.07, h), (-0.07, h + prong), (-0.17, h + prong),
                (-0.17, h), (-0.42, h), (-0.42, h - 0.12), (-0.3, h - 0.12), (-0.3, -h + 0.12), (-0.42, -h + 0.12)]
    upper = [(-0.12, 0.1), (0.06, 0.1)] + curve((0.06, 0.1), (0.15, 0.1), (0.19, 0.14), (0.19, 0.205)) \
        + curve((0.19, 0.205), (0.19, 0.27), (0.15, 0.31), (0.06, 0.31)) + [(-0.12, 0.31)]
    lower = [(-0.12, -0.31), (0.08, -0.31)] + curve((0.08, -0.31), (0.19, -0.31), (0.24, -0.27), (0.24, -0.195)) \
        + curve((0.24, -0.195), (0.24, -0.12), (0.19, -0.08), (0.08, -0.08)) + [(-0.12, -0.08)]
    return outline, [upper, lower]


def coin(shape, centre, radius, facing, up, sides=36, half=0.095):
    """A coin at `centre` (Blender): one face towards `facing`, the other away, the sign upright to `up` on both."""
    facing = Vector(facing).normalized()
    right = Vector(up).cross(facing).normalized()
    up = facing.cross(right)
    orange, gold, dark, white = (cell(k, len(COIN)) for k in range(4))
    rim, floor = 0.85, half - 0.035       # the raised rim's inner radius, and how far out the face inside it lies
    lean = Matrix.Rotation(math.radians(-14), 2)
    loops = [[lean @ Vector((x * 1.22, y * 1.22)) for x, y in loop] for loop in (lambda o, h: [o] + h)(*bitcoin_sign())]

    # The sign as triangles, once: the same for both sides.
    flat = bmesh.new()
    border = []
    for loop in loops:
        verts = [flat.verts.new((p.x, p.y, 0.0)) for p in loop]
        border += [flat.edges.new((a, b)) for a, b in zip(verts, verts[1:] + verts[:1])]
    bmesh.ops.triangle_fill(flat, use_beauty=True, use_dissolve=False, edges=border, normal=(0.0, 0.0, 1.0))
    triangles = [[tuple(v.co[:2]) for v in f.verts] for f in flat.faces]
    flat.free()

    def point(side, a, b, c):   # `side` 1: the face towards `facing`; -1: the other one, turned about `up`
        return Vector(centre) + radius * (right * (a * side) + up * b + facing * (c * side))

    def ring(side, r, c):
        return [point(side, r * math.cos(2 * math.pi * k / sides), r * math.sin(2 * math.pi * k / sides), c)
                for k in range(sides)]

    def body(face):
        front, back = ring(1, 1.0, half), ring(1, 1.0, -half)
        for k in range(sides):   # the edge: its ridges are painted
            n = (k + 1) % sides
            face([front[k], front[n], back[n], back[k]], gold if k % 2 else dark)
        for side in (1, -1):
            outer, inner, low = ring(side, 1.0, half), ring(side, rim, half), ring(side, rim, floor)
            for k in range(sides):
                n = (k + 1) % sides
                face([outer[k], outer[n], inner[n], inner[k]], gold)
                face([inner[k], inner[n], low[n], low[k]], dark)
            face(low, orange)
    shape.piece(body)

    for side in (1, -1):
        def sign(face, side=side):
            top, bottom = half + 0.012, floor - 0.01
            for triangle in triangles:
                face([point(side, x, y, top) for x, y in triangle], white)
                face([point(side, x, y, bottom) for x, y in triangle], white)
            for loop in loops:
                for a, b in zip(loop, loop[1:] + loop[:1]):
                    face([point(side, a.x, a.y, top), point(side, b.x, b.y, top),
                          point(side, b.x, b.y, bottom), point(side, a.x, a.y, bottom)], gold)
        shape.piece(sign)


# ------------------------------------------------------------------------------------------------ pictures

def packed(name, canvas):
    return ws.packed_picture(name, canvas.to_bytes())


def palette_picture(name, colours, size=32):
    canvas = p2.Canvas(size * len(colours), size)
    for k, c in enumerate(colours):
        canvas.rect(k * size, 0, (k + 1) * size, size, p2.hex_color(c))
    return packed(name, canvas)


class Wrap:
    """A picture for a turned part, drawn in metres: s along the profile (0 to `length`), t round it (0 to 1, a turn);
    `radius(s)` keeps shapes round where the part gets wider. What crosses t 0 is drawn on the other side too."""

    def __init__(self, width, height, length, radius, base):
        self.canvas = p2.Canvas(width, height, p2.hex_color(base))
        self.width, self.height, self.length, self.radius = width, height, length, radius

    def fill(self, s, t, points, c):
        """A polygon of (along, round) metres about (s, t)."""
        for wrap in (-1, 0, 1):
            self.canvas.fill([((s + a) / self.length * self.width,
                               (t + wrap + b / (2 * math.pi * self.radius(s + a))) * self.height) for a, b in points],
                             p2.hex_color(c))

    def disc(self, s, t, r, c):
        self.fill(s, t, [(r * math.cos(a), r * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 24, endpoint=False)], c)

    def star(self, s, t, r, c, turn=0.0):
        self.fill(s, t, [((r if k % 2 == 0 else r * 0.45) * math.cos(turn + math.pi * k / 5),
                          (r if k % 2 == 0 else r * 0.45) * math.sin(turn + math.pi * k / 5)) for k in range(10)], c)

    def sprinkle(self, s, t, length, width, angle, c):
        """A short bar with round ends."""
        ca, sa = math.cos(angle), math.sin(angle)
        ends = [(length / 2 * sign + width / 2 * math.cos(a), width / 2 * math.sin(a))
                for sign, start in ((1, -math.pi / 2), (-1, math.pi / 2)) for a in np.linspace(start, start + math.pi, 7)]
        self.fill(s, t, [(x * ca - y * sa, x * sa + y * ca) for x, y in ends], c)


def stripes_picture(length):
    """The candy stripes, winding round the tube: twice round while they move on by two of their widths."""
    w, h = 512, 256
    canvas = p2.Canvas(w, h, p2.hex_color(WHITE))
    X, Y = np.meshgrid((np.arange(w) + 0.5) / w * length, (np.arange(h) + 0.5) / h)
    period = 0.086
    phase = np.mod(X / period + 2 * Y, 1.0)
    soft = length / w / period          # a pixel, as a share of the period: the bands' smooth edges
    for start, end, c in ((0.0, 0.38, PINK), (0.56, 0.74, SKY)):
        middle, reach = (start + end) / 2, (end - start) / 2
        away = np.abs(np.mod(phase - middle + 0.5, 1.0) - 0.5)
        canvas.blend((0, 0, w, h), np.clip((reach - away) / (1.5 * soft) + 0.5, 0, 1), p2.hex_color(c))
    return packed("bday_stripes", canvas)


def sprinkles_picture(length, radius, rng):
    """Chocolate icing full of sprinkles: spread evenly (each new one keeps away from the ones before). Dark, because
    the letters a player sticks on the launcher sit here, and they are nearly white."""
    wrap = Wrap(512, 512, length, lambda s: radius, CHOCOLATE)
    round_ = 2 * math.pi * radius
    placed = []
    colours = [PINK, SKY, YELLOW, MINT, WHITE, ORANGE]
    for _ in range(6000):
        s, t = rng.uniform(0.004, length - 0.004), rng.random()
        near = min((math.hypot(s - a, (abs(t - b + 0.5) % 1.0 - 0.5) * round_) for a, b in placed), default=1.0)
        if near < 0.0145:
            continue
        placed.append((s, t))
        c = colours[len(placed) % len(colours)]
        if len(placed) % 7 == 0:
            wrap.star(s, t, 0.0062, c, rng.uniform(0, 6))
        else:
            wrap.sprinkle(s, t, 0.0115, 0.0038, rng.uniform(0, math.pi), c)
    return packed("bday_sprinkles", wrap.canvas)


def hat_picture(length, radius):
    """Dots in rows round the hat: as many as fit there, smaller towards the point."""
    wrap = Wrap(512, 512, length, radius, SKY)
    rows = 6
    for row in range(rows):
        s = length * (row + 0.5) / rows
        round_ = 2 * math.pi * radius(s)
        around = max(2, round(round_ / 0.046))
        for k in range(around):
            wrap.disc(s, (k + 0.5 * (row % 2)) / around, min(0.0088, 0.2 * round_ / around), [WHITE, YELLOW, PINK][(k + row) % 3])
    return packed("bday_hat", wrap.canvas)


def popper_picture(length, radius):
    wrap = Wrap(512, 512, length, radius, VIOLET)
    rows = 4
    for row in range(rows):
        s = length * (0.2 + 0.78 * (row + 0.35) / rows)
        around = 6
        for k in range(around):
            t = (k + 0.5 * (row % 2)) / around
            wrap.star(s, t, 0.0085 + 0.007 * row / (rows - 1), YELLOW, 0.3 * k)
            wrap.disc(s + 0.004, t + 0.5 / around, 0.0024 + 0.0012 * row, [WHITE, PINK, SKY][(k + row) % 3])
    return packed("bday_popper", wrap.canvas)


def cake_picture(rng):
    """The cake's side in the upper half (round it across, its height up) with the icing running down it, and the
    icing from above in the lower half."""
    w, h = 512, 256
    canvas = p2.Canvas(w, h, p2.hex_color("#FFE0AE"))
    side = h // 2
    canvas.rect(0, side + 44, w, side + 56, p2.hex_color("#FFF8EA"))         # the cream between the layers
    canvas.rect(0, 0, w, side, p2.hex_color("#FF7DB4"))
    x = (np.arange(w) + 0.5) / w
    drips = 9
    run = np.full(w, 0.2)
    for k in range(drips):
        away = np.abs(np.mod(x - (k + 0.5) / drips + 0.5, 1.0) - 0.5) * drips / 0.5   # 0 at its middle, 1 at its side
        run = np.maximum(run, rng.uniform(0.42, 0.78) * np.sqrt(np.clip(1 - away ** 2.6, 0, 1)))
    X, Y = np.meshgrid(np.arange(w), np.arange(side) + 0.5)
    canvas.blend((0, side, w, h), np.clip(Y - (side - run[X] * side) + 0.5, 0, 1), p2.hex_color("#FF7DB4"))
    colours = [WHITE, YELLOW, SKY, MINT, VIOLET]
    for k in range(70):          # sprinkles on the icing, above and at the top of the sides
        px, py = rng.uniform(8, w - 8), rng.uniform(8, side - 8) if k % 3 else rng.uniform(h - 20, h - 8)
        a = rng.uniform(0, math.pi)
        d = (6 * math.cos(a), 6 * math.sin(a))
        canvas.stroke([(px - d[0], py - d[1]), (px + d[0], py + d[1])], 5.0, p2.hex_color(colours[k % len(colours)]))
    return packed("bday_cake", canvas)


def coin_material():
    """The coin's look: its palette, glowing a little (it is seen on dark maps, and flying)."""
    picture = palette_picture("bday_coin", COIN)
    return ps.material("BDay_Coin", image=picture, roughness=0.45, metallic=0.15, glow_image=picture, glow="#4A4A4A")


# ------------------------------------------------------------------------------------------------ the launcher

def launcher():
    rng = random.Random(29)
    gold_uv = (0.5, 0.5)
    party, gold, grips = Shape(), Shape(), Shape()       # the many-coloured bits, the gold trim, the violet handles

    # The tube, and the heat shield behind it.
    tube_length = 0.42
    tube = Shape()
    turned(tube, [(0.02, 0.034), (0.02 + tube_length, 0.034)], 16)
    shield_profile = [(-0.226, 0.037), (-0.218, 0.044), (0.008, 0.044), (0.016, 0.037)]
    shield = Shape()
    turned(shield, shield_profile, 16)
    shield_length = sum(math.dist(a, b) for a, b in zip(shield_profile, shield_profile[1:]))

    # The party hat, put on the launcher's tail: a frill round its brim, the point at the back with a pom-pom on it. (The
    # other way round, open at the back like an exhaust, it filled a third of the view while the launcher is reloaded.)
    hat = Shape()
    hat_front, hat_back = (-0.240, 0.068), (-0.396, 0.010)
    turned(hat, between(hat_front, hat_back, 7), 20, caps=(True, False))
    ball = 0.021
    turned(party, [(BACK + ball - ball * math.cos(a), max(0.004, ball * math.sin(a))) for a in np.linspace(0, math.pi, 7)],
           12, uv=colour(PINK))
    frill = 28
    for k in range(frill):
        a0, a1 = 2 * math.pi * k / frill, 2 * math.pi * (k + 1) / frill
        am = (a0 + a1) / 2
        points = [(0.056, a0), (0.056, a1), (0.080, am)]

        def tooth(face, points=points, c=colour([PINK, YELLOW, WHITE][k % 3])):
            flat = [[at(r * math.cos(a), r * math.sin(a), z) for r, a in points] for z in (-0.245, -0.233)]
            face(flat[0], c)
            face(flat[1], c)
            for i in range(3):
                n = (i + 1) % 3
                face([flat[0][i], flat[0][n], flat[1][n], flat[1][i]], c)
        party.piece(tooth)

    # The popper: a cone that opens to the front, dark inside, with a gold rim.
    popper = Shape()
    neck, mouth = (0.440, 0.039), (0.590, 0.086)
    turned(popper, between(neck, mouth, 4), 20, caps=(True, False))
    turned(party, [(0.598, 0.081), (0.520, 0.030)], 20, uv=colour(DARK), caps=(False, True), inside=True)
    tube_ring(gold, 0.584, 0.604, 0.0905, 0.0795, 20, gold_uv)

    def band(shape, z0, z1, r, uv, sides=16, lip=0.004):
        turned(shape, [(z0, r - lip), (z0 + lip * 0.7, r), (z1 - lip * 0.7, r), (z1, r - lip)], sides, uv=uv)

    band(gold, -0.244, -0.222, 0.0475, gold_uv)
    band(gold, 0.006, 0.026, 0.0455, gold_uv)
    band(gold, 0.424, 0.446, 0.0450, gold_uv)

    # Paper strips sticking out of the mouth above and below the coin (at its sides they would hide the sign).
    colours = [YELLOW, PINK, MINT, SKY, WHITE, ORANGE]
    for k, degrees in enumerate((22, 40, 57, 125, 143, 160, 200, 217, 235, 303, 320, 338)):
        a = math.radians(degrees)                       # from straight up, clockwise from behind
        out = Vector((math.sin(a), math.cos(a), 0.0))
        side = Vector((math.cos(a), -math.sin(a), 0.0))
        r, tip = rng.uniform(0.050, 0.060), rng.uniform(0.640, 0.680)
        bend = rng.uniform(0.012, 0.024)
        middle = [out * r + Vector((0, 0, 0.555)), out * (r + 0.007) + Vector((0, 0, 0.612)), out * (r + 0.007 + bend) + Vector((0, 0, tip))]
        strip(party, middle, [side * 0.0065] * 3, [out * 0.0009] * 3, colour(colours[k % len(colours)]))

    # The cake on its gold plate, on a saddle on the tube.
    cz = 0.215
    box(gold, -0.020, 0.020, 0.018, 0.036, cz - 0.026, cz + 0.026, gold_uv)
    turned(gold, [(0.034, 0.055), (0.0385, 0.059)], 18, place=upright(0, cz), uv=gold_uv)
    cake = Shape()

    def tier(y0, y1, r, sides):
        """Its side takes the picture's upper half (a turn across it), its top the lower one."""
        def build(face):
            def p(k, y):
                a = 2 * math.pi * k / sides
                return at(r * math.sin(a), y, cz + r * math.cos(a))
            for k in range(sides):
                u0, u1 = k / sides, (k + 1) / sides
                face([p(k, y0), p(k + 1, y0), p(k + 1, y1), p(k, y1)], [(u0, 0.505), (u1, 0.505), (u1, 0.995), (u0, 0.995)])
            top = [2 * math.pi * k / sides for k in range(sides)]
            for y in (y1, y0):
                face([p(k, y) for k in range(sides)], [(0.25 + 0.2 * math.sin(a), 0.25 + 0.22 * math.cos(a)) for a in top])
        cake.piece(build)

    tier(0.0385, 0.0735, 0.050, 18)
    tier(0.0735, 0.1005, 0.032, 14)
    for k in range(12):          # dabs of cream round the lower tier's edge
        a = 2 * math.pi * k / 12
        x, z = 0.0425 * math.sin(a), cz + 0.0425 * math.cos(a)
        turned(party, [(0.0725, 0.0056), (0.0765, 0.0062), (0.0815, 0.0012)], 6, place=upright(x, z), uv=colour(WHITE))
    flame = Shape()
    top = 0.0
    for k, c in enumerate((SKY, YELLOW, MINT)):
        a = 2 * math.pi * k / 3 + 0.5
        x, z = 0.0175 * math.sin(a), cz + 0.0175 * math.cos(a)
        high = (0.128, 0.131, 0.126)[k]
        turned(party, [(0.099, 0.0042), (high, 0.0042)], 7, place=upright(x, z), uv=colour(c))
        turned(party, [(high - 0.001, 0.0009), (high + 0.005, 0.0009)], 4, place=upright(x, z), uv=colour(DARK))
        turned(flame, [(high + 0.002, 0.0012), (high + 0.007, 0.0054), (high + 0.012, 0.0036), (high + 0.0185, 0.0004)], 7,
               place=upright(x, z), uv=(0.5, 0.5))
        top = max(top, high + 0.0185)

    # A ribbon round the popper's neck with a bow on top; the rosette stands before it, on the knot.
    bz, neck_r = 0.474, 0.0525
    turned(party, [(bz - 0.012, neck_r - 0.004), (bz - 0.010, neck_r - 0.001), (bz + 0.010, neck_r + 0.004), (bz + 0.012, neck_r + 0.001)],
           20, uv=colour(YELLOW))
    knot = neck_r + 0.008
    box(party, -0.0085, 0.0085, knot - 0.007, knot + 0.008, bz - 0.013, bz + 0.013, colour(ORANGE))
    box(party, -0.0070, 0.0070, 0.041, 0.060, bz - 0.027, bz - 0.012, colour(ORANGE))
    coins = Shape()
    rosette = Vector((0, 0.092, bz - 0.022))
    eye = Vector((-0.2, 0.2, -0.52))      # the first-person camera, from the launcher (PlayerController.ViewModelOffset)
    coin(coins, at(*rosette), 0.037, at(*(eye - rosette)), (0, 0, 1), sides=24)
    for s in (-1, 1):
        loop = [(0.006, -0.001), (0.026, 0.016), (0.047, 0.022), (0.057, 0.012), (0.050, 0.000), (0.028, -0.004), (0.006, -0.002)]
        widths = [0.007, 0.012, 0.0145, 0.015, 0.0145, 0.012, 0.007]
        middle = [(s * x, knot + y, bz) for x, y in loop]
        # Its thickness points away from the loop's middle.
        thick = [Vector((s * (x - 0.032), y - 0.008, 0)).normalized() * 0.0014 for x, y in loop]
        strip(party, middle, [(0, 0, w) for w in widths], thick, colour(YELLOW))
        tail = [(0.007, knot - 0.004), (0.036, knot - 0.012), (0.057, knot - 0.032), (0.066, knot - 0.058)]
        strip(party, [(s * x, y, bz + 0.004 * i) for i, (x, y) in enumerate(tail)], [(0, 0, 0.0085)] * 4,
              [Vector((s * 0.6, 0.8, 0)) * 0.0012] * 4, colour(YELLOW))

    # The handles: the one the right hand holds, leaning back, and the round one in front for the left.
    grip = Shape()

    def handle(face):
        rings = []
        for y, z0, z1, half in ((-0.026, 0.026, 0.078, 0.0150), (-0.060, 0.026, 0.074, 0.0175), (-0.108, 0.018, 0.064, 0.0175),
                                (-0.142, 0.010, 0.060, 0.0185), (-0.150, 0.014, 0.056, 0.0140)):
            c = 0.008
            rings.append([at(x, y, z) for x, z in ((half, z0 + c), (half, z1 - c), (half - c, z1), (c - half, z1),
                                                   (-half, z1 - c), (-half, z0 + c), (c - half, z0), (half - c, z0))])
        for a, b in zip(rings, rings[1:]):
            for k in range(8):
                face([a[k], a[(k + 1) % 8], b[(k + 1) % 8], b[k]], gold_uv)
        face(rings[0], gold_uv)
        face(rings[-1], gold_uv)
    grip.piece(handle)
    turned(grips, [(-0.028, 0.017), (-0.046, 0.0175), (-0.050, 0.0145), (-0.094, 0.0145), (-0.098, 0.0175), (-0.112, 0.0175), (-0.118, 0.012)],
           10, place=upright(0, 0.332), uv=gold_uv)
    # The trigger and its guard.
    strip(gold, [(0, -0.030, 0.094), (0, -0.046, 0.091), (0, -0.060, 0.097)], [(0.0035, 0, 0)] * 3, [(0, 0, 0.002)] * 3, gold_uv)
    guard = [(-0.076, 0.070), (-0.080, 0.090), (-0.076, 0.112), (-0.056, 0.122), (-0.030, 0.122)]
    normals = [(-1, 0), (-1, 0.1), (-0.8, 0.6), (-0.1, 1), (0, 1)]
    strip(gold, [(0, y, z) for y, z in guard], [(0.0055, 0, 0)] * 5, [Vector((0, a, b)).normalized() * 0.0014 for a, b in normals], gold_uv)

    # Bunting under the tube: two strings of flags, one on each side of the grip.
    for z0, z1, y0, sag, flags, first in ((-0.206, 0.018, -0.044, 0.012, 6, 0), (0.132, 0.306, -0.034, 0.012, 5, 3)):
        def string(z):
            t = (z - z0) / (z1 - z0)
            return y0 - sag * 4 * t * (1 - t)
        zs = [z0 + (z1 - z0) * k / 10 for k in range(11)]
        strip(party, [(0, string(z), z) for z in zs], [(0.0012, 0, 0)] * 11, [(0, 0.0012, 0)] * 11, colour(WHITE))
        wide = (z1 - z0) / flags
        for k in range(flags):
            a, b = z0 + wide * (k + 0.09), z0 + wide * (k + 0.91)
            middle = (a + b) / 2
            plate(party, [(string(a), a), (string(b), b), (string(middle) - 0.034, middle)], -0.0011, 0.0011,
                  colour([PINK, YELLOW, SKY, MINT, ORANGE, VIOLET][(k + first) % 6]))

    # Curly streamers down from the ribbon, as long as the model needs to stay centred on the box RPG's height.
    bottom = 2 * MIDDLE_Y - top
    for x, c, turns, start in ((-0.024, PINK, 5, 0.0), (0.024, SKY, 5, math.pi)):
        y0, steps = -0.040, turns * 8
        end = bottom if x < 0 else bottom + 0.016
        middle, wide, thick = [], [], []
        for k in range(steps + 1):
            t = k / steps
            a = start + 2 * math.pi * turns * t
            grow = 0.0045 + 0.0050 * t
            across = Vector((math.cos(a), 0, math.sin(a)))
            middle.append(Vector((x, y0 + (end + 0.004 - y0) * t, bz)) + across * grow)
            wide.append(Vector((0, 0.004, 0)))
            thick.append(across * 0.0007)
        strip(party, middle, wide, thick, colour(c))

    # The bitcoin in the mouth, turned a little, so it is seen from the sides and from behind too; a bit high, so its
    # top edge shows over the rim in the first-person view until it is fired.
    loaded = Shape()
    size, turn = 0.104, math.radians(35)
    reach = size * (math.cos(turn) + 0.095 * math.sin(turn))   # how far forward it reaches from its middle
    coin(loaded, at(0, 0.010, FRONT - reach), size, at(-math.cos(turn), 0, -math.sin(turn)), (0, 0, 1))

    slant = math.dist(hat_front, hat_back)
    popper_slant = math.dist(neck, mouth)
    palette, metal = palette_picture("bday_palette", PALETTE), coin_material()
    objects = [
        tube.object("BDay_tube", ps.material("BDay_Stripes", image=stripes_picture(tube_length), roughness=0.55)),
        shield.object("BDay_shield", ps.material("BDay_Sprinkles", image=sprinkles_picture(shield_length, 0.044, rng), roughness=0.6)),
        hat.object("BDay_hat", ps.material("BDay_Hat", roughness=0.7, image=hat_picture(
            slant, lambda s: hat_front[1] + (hat_back[1] - hat_front[1]) * s / slant))),
        popper.object("BDay_popper", ps.material("BDay_Popper", roughness=0.55, image=popper_picture(
            popper_slant, lambda s: neck[1] + (mouth[1] - neck[1]) * s / popper_slant))),
        cake.object("BDay_cake", ps.material("BDay_Cake", image=cake_picture(rng), roughness=0.75)),
        party.object("BDay_party", ps.material("BDay_Party", image=palette, roughness=0.7)),
        gold.object("BDay_gold", ps.material("BDay_Gold", GOLD, roughness=0.35, metallic=0.25)),
        grip.object("BDay_grip", ps.material("BDay_Grip", "#5631B4", roughness=0.6)),
        grips.object("BDay_foregrip", ps.material("BDay_Foregrip", "#5631B4", roughness=0.6)),
        flame.object("BDay_flame", ps.material("BDay_Flame", "#FFC24A", roughness=1.0, emission=1.0)),
        coins.object("BDay_rosette", metal),
        loaded.object("BDay_coin", metal),
    ]
    return objects


def projectile():
    """The coin that flies: its axis along Blender's X, so the game sends it face first (WeaponModels.BuildProjectile) and a
    game without PartyRocket still flips it end over end (Rocket turns a projectile about its own Z)."""
    shape = Shape()
    coin(shape, (0, 0, 0), 1.0, (1, 0, 0), (0, 0, 1))
    return [shape.object("Bitcoin", coin_material())]


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    kind, out = args[0].lower(), os.path.abspath(args[1])
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    for block in (bpy.data.meshes, bpy.data.materials, bpy.data.cameras, bpy.data.lights, bpy.data.images):
        for item in list(block):
            block.remove(item)

    objects = {"launcher": launcher, "coin": projectile}[kind]()
    low, high = [1e9] * 3, [-1e9] * 3
    for obj in objects:
        mesh = obj.data
        mesh.calc_loop_triangles()
        open_edges = 0
        bm = bmesh.new()
        bm.from_mesh(mesh)
        open_edges = sum(1 for e in bm.edges if not e.is_manifold)
        bm.free()
        for v in mesh.vertices:
            game = (-v.co.x, v.co.z, -v.co.y)
            for i in range(3):
                low[i], high[i] = min(low[i], game[i]), max(high[i], game[i])
        print(f"  {obj.name:14s} {len(mesh.loop_triangles):5d} triangles, {open_edges} open edges")
    print("PARTS", len(objects), "TRIANGLES", sum(len(o.data.loop_triangles) for o in objects))
    print("SIZE x %.4f..%.4f  y %.4f..%.4f (middle %.4f)  z %.4f..%.4f" % (
        low[0], high[0], low[1], high[1], (low[1] + high[1]) / 2, low[2], high[2]))
    bpy.ops.wm.save_as_mainfile(filepath=out)
    print("SAVED", out)


main()
