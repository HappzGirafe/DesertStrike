"""The market's decorations (Tools/christmas_dress.py): the big Christmas tree and the little firs, the closed
market huts, the old stalls' garlands and goods, and the crates of goods. Built exactly to the heights plan.json's
"climbing" rules give (tree skirt 2.6 m, gifts on its plinth 0.45 m at most, hut eave 2.6 m with the sign board down
to 2.2 m and a 1.1 m counter, crates 0.8 m). Solid parts go into objects whose names the game gives a collider;
lights, garlands, glows and goods into see-through ones (mats.LOOKS).
"""
import math
import random

from mathutils import Vector

import shapes as sh
from blender_build import UP
from mats import paint, part, remap
from textures_props import gift_uv

BAUBLES = ("bauble_red", "bauble_gold", "bauble_blue", "bauble_silver", "bauble_red", "bauble_purple", "bauble_green")
BULBS = {"warm": ("bulb_warm",), "gold": ("bulb_gold",), "cold": ("bulb_cold",),
         "multi": ("bulb_red", "bulb_green", "bulb_blue", "bulb_gold")}


def fir_tiers(height, skirt, radius, count):
    """The tiers of a fir from `skirt` up to `height`: [(base height, rim radius, tier height)], the last tier's
    point at the fir's height; the lowest rim no wider than radius."""
    step, part_high, shrink = (0.18, 0.3, 0.19) if count >= 5 else (0.27, 0.45, 0.27)
    span = height - skirt
    tiers = []
    for k in range(count):
        base = skirt + span * step * k
        tiers.append((base, radius * (1.0 - shrink * k), height - base if k == count - 1 else span * part_high))
    return tiers


def surface_radius(tiers, z):
    """How far the fir's needles reach from its middle at height z (the widest tier there)."""
    best = 0.0
    for base, r, h in tiers:
        if base - 0.1 <= z <= base + h:
            best = max(best, r * (base + h - z) / h)
    return best


def gift_box(centre, across, depth_dir, size, paper, bow=True, rng=None):
    """A wrapped box (Xmas_Gift, solid): each face shows one whole piece of gift paper `paper` (0..3) with its
    ribbon cross; a bow on top (Xmas_Ribbon_Trim)."""
    b = part("Xmas_Gift")
    faces = sh.upright_box(b, centre, across, depth_dir, size)
    remap(b, faces, lambda u, v: gift_uv(paper, u, v))
    if bow:
        top = centre + UP * size[2]
        t = part("Xmas_Ribbon_Trim")
        colour = ("ribbon_gold", "bow_red", "bow_red", "ribbon_silver")[paper]
        loop = min(size[0], size[1]) * 0.22
        for side in (-1, 1):
            paint(t, sh.sphere(t, top + across * (side * loop * 0.8) + UP * loop * 0.35, loop, 5, 3, (1.0, 0.45, 0.6)), colour)
        paint(t, sh.sphere(t, top + UP * loop * 0.3, loop * 0.35, 4, 3), colour)


def decorate_fir(x, y, z0, tiers, baubles, bauble_r, turns, bulb_spacing, star_d, seed, colour="warm"):
    """Baubles hung over a fir's tiers, a spiral of lights round it from the lowest rim to near the top, and a gold
    star on its point."""
    rng = random.Random(seed)
    glass = part("Xmas_Bauble_Glow")
    for n in range(baubles):
        base, r, h = tiers[min(len(tiers) - 1, int(n * len(tiers) / baubles))]
        f = rng.uniform(0.12, 0.62)
        a = rng.uniform(0, 2 * math.pi)
        z = z0 + base + h * f
        reach = r * (1 - f) + bauble_r * 0.6
        spot = Vector((x + math.cos(a) * reach, y + math.sin(a) * reach, z - bauble_r))
        paint(glass, sh.sphere(glass, spot, bauble_r, 6, 4), BAUBLES[n % len(BAUBLES)])
    low = tiers[0][0] + 0.05
    high = tiers[-1][0] + tiers[-1][2] * 0.75
    points = []
    steps = int(turns * 24)
    for k in range(steps + 1):
        t = k / steps
        z = low + (high - low) * t
        a = 2 * math.pi * turns * t + seed
        r = surface_radius(tiers, z) * 0.97 + 0.05
        points.append(Vector((x + math.cos(a) * r, y + math.sin(a) * r, z0 + z)))
    wire = part("Xmas_Wire_Trim")
    paint(wire, sh.tube(wire, points, 0.012, 3), "wire")
    lights = part("Xmas_Lights_Glow")
    cycle = BULBS[colour]
    for n, (spot, _) in enumerate(sh.along(points, bulb_spacing)):
        paint(lights, sh.bulb(lights, spot, 0.05 if star_d > 0.6 else 0.03), cycle[n % len(cycle)])
    top = z0 + tiers[-1][0] + tiers[-1][2]
    star = part("Xmas_Star_Glow")
    for facing in (Vector((1, 0, 0)), Vector((0, 1, 0))):
        paint(star, sh.star(star, Vector((x, y, top + star_d * 0.42)), facing, star_d / 2, 0.45, star_d * 0.12), "star_gold")


def bough_fringe(x, y, top, radius, low, points=16):
    """The big tree's lowest boughs drooping out over its skirt, down to `low`: a ragged shell of needles with no
    collider (Xmas_Boughs_Leaves), so the solid skirt underneath stays straight up and down as the plan needs."""
    n = 2 * points
    outer, inner, ring_top = [], [], []
    for k in range(n):
        a = math.pi * k / points
        tip = k % 2 == 0
        r, z = (radius + 0.38, low) if tip else (radius + 0.2, low + 0.22)
        outer.append(Vector((x + math.cos(a) * r, y + math.sin(a) * r, z)))
        inner.append(Vector((x + math.cos(a) * (r - 0.07), y + math.sin(a) * (r - 0.07), z + 0.05)))
        ring_top.append(Vector((x + math.cos(a) * (radius + 0.03), y + math.sin(a) * (radius + 0.03), top - 0.04)))
    faces, face_uvs = [], []
    around = 2 * math.pi * radius / 1.6
    for k in range(n):
        j = (k + 1) % n
        for quad in ((k, j, 2 * n + j, 2 * n + k), (n + j, n + k, 2 * n + k, 2 * n + j), (j, k, n + k, n + j)):
            faces.append(quad)
            face_uvs.append({quad[0]: (around * k / n, 0.0), quad[1]: (around * (k + 1) / n, 0.0),
                             quad[2]: (around * (k + 1) / n, 0.9), quad[3]: (around * k / n, 0.9)})
    part("Xmas_Boughs_Leaves").piece(outer + inner + ring_top, faces, face_uvs=face_uvs)


def tree_big(item, refs):
    """The market's Christmas tree: a round stone plinth with snow on it, lower boughs hanging straight down to it
    (a skirt with vertical sides up to item["skirt"]), five snowy tiers, gifts round the skirt, baubles, a spiral of
    warm lights and a gold star."""
    x, y, z0 = item["x"], item["y"], item["z"]
    plinth, radius, skirt, height = item["plinth"], item["radius"], item["skirt"], item["size"]
    top = z0 + plinth["height"]
    part("Xmas_Plinth").cylinder(Vector((x, y, 0.0)), UP, plinth["radius"], top, 24, 1.5)
    snow = part("Snow_Cap_Trim")
    snow.cylinder(Vector((x, y, top)), UP, plinth["radius"] - 0.06, 0.015, 24, 2.0)
    # The skirt: a 24-sided prism with folds (every other corner 6% further in), its widest at the item's radius.
    b = part("Xmas_Fir_Skirt")
    rim = [(math.cos(math.pi * k / 12) * radius * (1.0 if k % 2 == 0 else 0.9),
            math.sin(math.pi * k / 12) * radius * (1.0 if k % 2 == 0 else 0.9)) for k in range(24)]
    low = [Vector((x + cx, y + cy, top - 0.02)) for cx, cy in rim]
    high = [Vector((x + cx, y + cy, z0 + skirt)) for cx, cy in rim]
    faces = [tuple(range(24)), tuple(range(24, 48))] + [(k, (k + 1) % 24, 24 + (k + 1) % 24, 24 + k) for k in range(24)]
    around = 2 * math.pi * radius / 1.6
    v_low, v_high = (top - 0.02) / 1.6, (z0 + skirt) / 1.6
    face_uvs = [{k: (0.5, 0.5) for k in range(24)}, {k: (0.5, 0.5) for k in range(24, 48)}]
    face_uvs += [{k: (around * k / 24, v_low), (k + 1) % 24: (around * (k + 1) / 24, v_low),
                  24 + (k + 1) % 24: (around * (k + 1) / 24, v_high), 24 + k: (around * k / 24, v_high)} for k in range(24)]
    b.piece(low + high, faces, face_uvs=face_uvs)
    bough_fringe(x, y, z0 + skirt, radius, z0 + 1.3)
    tiers = fir_tiers(height, skirt, radius + 0.2, 5)
    fir = part("Xmas_Fir")
    for k, (base, r, h) in enumerate(tiers):
        # The lowest rim sits on the skirt's top (no ledge below it); the higher ones droop a little.
        sh.tier(fir, Vector((x, y, z0 + base)), r, h, 16, 0.16, 0.0 if k == 0 else 0.2, turn=k * 11.0)
    rng = random.Random(item["id"])
    count = item.get("gifts_on_plinth", 8)
    ring = radius + (plinth["radius"] - radius) / 2
    for n in range(count):
        a = 2 * math.pi * (n + rng.uniform(-0.2, 0.2)) / count + math.radians(item.get("rot", 0.0))
        out = Vector((math.cos(a), math.sin(a), 0.0))
        side = Vector((-out.y, out.x, 0.0))
        size = (rng.uniform(0.32, 0.44), rng.uniform(0.3, 0.42), rng.uniform(0.24, item.get("gift_height", 0.45)))
        gift_box(Vector((x, y, top)) + out * ring, side, out, size, n % 4)
    decorate_fir(x, y, z0, tiers, 72, 0.15, 6.0, 0.4, 1.1, 7, "warm")


def tree_small(item, refs):
    """A little snowy fir (three tiers on a short trunk); decorated: a few baubles, warm lights and a little star."""
    x, y, z0, height = item["x"], item["y"], item["z"], item["size"]
    radius = 0.32 * height
    part("Xmas_Fir_Bark").cylinder(Vector((x, y, z0 - 0.05)), UP, 0.07 * height / 1.9, 0.4, 8, 1.0)
    tiers = fir_tiers(height, 0.3, radius, 3)
    fir = part("Xmas_Fir")
    for k, (base, r, h) in enumerate(tiers):
        sh.tier(fir, Vector((x, y, z0 + base)), r, h, 9, 0.2, 0.08, turn=k * 17.0, uv_scale=1.0)
    if item.get("decorated"):
        decorate_fir(x, y, z0, tiers, 9, 0.045, 2.5, 0.17, 0.28, len(item["id"]), "warm")


# ------------------------------------------------------------------------------------------------ the huts

FRONT_OVER, BACK_OVER, SIDE_OVER = 0.5, 0.2, 0.2     # how far the roof's eave reaches past the walls
WALL = 0.1                                            # plank walls' thickness
SIGN_BAND = 0.3                                       # the lit sign: the lowest part of the board over the counter
ROOF = 0.14                                           # the roof's edge, from its underside up (footprints.ROOF_EDGE)


class Frame:
    """An item's own directions: across its front (u, to the right seen from the front), out of its front (v) and
    up (z), from its middle on the ground."""

    def __init__(self, item):
        self.front, left = sh.flat(item.get("rot", 0.0))
        self.across = left
        self.origin = Vector((item["x"], item["y"], item.get("z", 0.0)))

    def at(self, u, v, z):
        return self.origin + self.across * u + self.front * v + UP * z


def underside(v, depth, eave, ridge, front=FRONT_OVER, back=BACK_OVER):
    """The height of a gable roof's underside `v` metres out of the middle (ridge across the width over v = 0)."""
    if v >= 0:
        return eave + (depth / 2 + front - v) / (depth / 2 + front) * (ridge - eave)
    return eave + (v + depth / 2 + back) / (depth / 2 + back) * (ridge - eave)


def gable_roof(fr, width, depth, eave, ridge, obj, front=FRONT_OVER, back=BACK_OVER, side=SIDE_OVER):
    """Two roof slabs meeting at the ridge (christmas_Hut_Roof.png: snow on top, boards under)."""
    b = part(obj)
    half = width / 2 + side
    sh.slab(b, fr.at(-half, depth / 2 + front, eave), fr.at(half, depth / 2 + front, eave),
            fr.at(-half, 0.0, ridge), fr.at(half, 0.0, ridge), ROOF)
    sh.slab(b, fr.at(half, -depth / 2 - back, eave), fr.at(-half, -depth / 2 - back, eave),
            fr.at(half, 0.0, ridge), fr.at(-half, 0.0, ridge), ROOF)


def gable_walls(fr, width, depth, eave, ridge, obj, front=FRONT_OVER, back=BACK_OVER, open_front=True):
    """The back wall and the two gable side walls (planks) up under the roof."""
    b = part(obj)
    top_back = underside(-depth / 2, depth, eave, ridge, front, back) + ROOF * 0.6
    sh.upright_box(b, fr.at(0.0, -depth / 2 + WALL / 2, 0.0), fr.across, fr.front, (width, WALL, top_back), 1.5)
    for side in (-1, 1):
        u = side * (width / 2 - WALL / 2)
        outline = [fr.at(u, -depth / 2, 0.0), fr.at(u, depth / 2, 0.0),
                   fr.at(u, depth / 2, underside(depth / 2, depth, eave, ridge, front, back)),
                   fr.at(u, 0.0, ridge), fr.at(u, -depth / 2, underside(-depth / 2, depth, eave, ridge, front, back))]
        sh.prism(b, outline, fr.across, WALL)


def icicles(start, end, seed, spacing=0.3, longest=0.35):
    """Icicles hanging from a line (an eave's edge): pale blue cones of 0.1 m to `longest`."""
    rng = random.Random(seed)
    ice = part("Icicle_Trim")
    for spot, _ in sh.along([Vector(start), Vector(end)], spacing):
        length = rng.uniform(0.1, longest)
        jitter = Vector((rng.uniform(-0.03, 0.03), rng.uniform(-0.03, 0.03), 0.0))
        ice.cone(spot + jitter, Vector((0, 0, -1)), rng.uniform(0.018, 0.032), length, 4, 1.0)


def lit_rope(points, colour, seed, radius=0.06, spacing=0.3):
    """An evergreen garland along these points (a twisted rope) with bulbs on it."""
    rope = part("Xmas_Garland_Leaves")
    sh.tube(rope, points, radius, 4, 0.5, twist=200.0)
    lights = part("Xmas_Lights_Glow")
    cycle = BULBS[colour]
    for n, (spot, _) in enumerate(sh.along(points, spacing, spacing * (0.3 + (seed % 5) * 0.1))):
        paint(lights, sh.bulb(lights, spot - UP * radius * 0.6, 0.04), cycle[n % len(cycle)])


# What lies on a counter, by what the hut or stall sells: (shape, colour, size), laid out in a row.
GOODS = {"gingerbread hearts": [("slab", "gingerbread", (0.14, 0.11, 0.03)), ("slab", "icing", (0.1, 0.03, 0.035))],
         "mulled wine": [("can", "mug", (0.045, 0.1)), ("can", "wine", (0.04, 0.105)), ("can", "iron", (0.13, 0.22))],
         "glass baubles": [("ball", "bauble_red", 0.05), ("ball", "bauble_gold", 0.05), ("ball", "bauble_blue", 0.05),
                           ("ball", "bauble_silver", 0.05)],
         "candles and stars": [("candle", "candle", (0.03, 0.2)), ("slab", "star_gold", (0.12, 0.12, 0.02))],
         "wooden toys": [("slab", "toy_green", (0.14, 0.1, 0.1)), ("ball", "toy_yellow", 0.06), ("slab", "toy_blue", (0.12, 0.12, 0.12)),
                         ("slab", "lacquer_red", (0.16, 0.08, 0.08))],
         "roasted chestnuts": [("can", "iron", (0.2, 0.06)), ("ball", "chestnut", 0.035), ("cone", "parcel", (0.05, 0.16))],
         "Christmas cookies": [("can", "cookie", (0.05, 0.02)), ("can", "cookie", (0.05, 0.035)), ("slab", "gingerbread", (0.1, 0.1, 0.02))],
         "toffee apples": [("ball", "toffee", 0.045), ("ball", "apple", 0.045)]}


def counter_goods(middle, across, depth_dir, width, depth, goods, seed):
    """Goods (Xmas_Goods_Trim, see-through) in a row along a counter whose top's middle is `middle`."""
    rng = random.Random(seed)
    t = part("Xmas_Goods_Trim")
    recipe = GOODS[goods]
    count = max(3, int(width / 0.22))
    for n in range(count):
        shape, colour, size = recipe[n % len(recipe)]
        spot = middle + across * (((n + 0.5) / count - 0.5) * width) + depth_dir * (rng.uniform(-0.3, 0.3) * depth)
        if shape == "slab":
            turn = rng.uniform(-0.5, 0.5)
            a = across * math.cos(turn) + depth_dir * math.sin(turn)
            paint(t, sh.upright_box(t, spot, a, a.cross(UP) * -1, size), colour)
        elif shape == "ball":
            paint(t, sh.sphere(t, spot + UP * size, size, 6, 4), colour)
            if goods == "toffee apples":
                paint(t, t.cylinder(spot + UP * size * 1.8, UP, 0.006, 0.12, 4, 1.0), "wood_dark")
        elif shape == "can":
            paint(t, t.cylinder(spot, UP, size[0], size[1], 8, 1.0), colour)
        elif shape == "cone":
            paint(t, t.cone(spot + UP * size[1], Vector((0, 0, -1)), size[0], size[1], 6, 1.0), colour)
        elif shape == "candle":
            tall = size[1] * rng.uniform(0.6, 1.0)
            paint(t, t.cylinder(spot, UP, size[0], tall, 6, 1.0), colour)
            flame = part("Xmas_Lights_Glow")
            paint(flame, sh.bulb(flame, spot + UP * (tall + 0.05), 0.02), "lantern")


def stall(item, refs):
    """A closed Christmas market hut (see plan.json kinds.stall): plank walls on three sides up under a steep gable
    roof whose ridge runs across the width, a solid counter in front and a lit sign board from sign_bottom up to the
    roof, the lit shelves inside seen through the gap between them, a garland with lights and icicles along the
    front eave and goods on the counter."""
    from textures_signs import WOOD_V, goods_index, shelves_v, sign_v
    fr = Frame(item)
    w, d, ridge = item["size"]
    eave, counter, sign_bottom = item["eave"], item["counter"], item["sign_bottom"]
    inner = w - 2 * WALL
    gable_walls(fr, w, d, eave, ridge, "Xmas_Hut")
    sh.upright_box(part("Xmas_Hut"), fr.at(0.0, d / 2 - 0.225, 0.0), fr.across, fr.front, (inner, 0.45, counter), 1.5)
    k = goods_index(item["goods"])
    top = underside(d / 2, d, eave, ridge) + ROOF * 0.5
    # The board: its lowest 0.3 m is the lit sign (all a player sees of it under the overhang and the garland),
    # the rest plain boards up into the roof.
    sign = part("Xmas_Hut_Sign")
    v0, v1 = sign_v(k)
    band = sign_bottom + SIGN_BAND
    wood = lambda u, v: (0.5 * u, WOOD_V[0] + (WOOD_V[1] - WOOD_V[0]) * v)
    for face in sh.upright_box(sign, fr.at(0.0, d / 2 - 0.04, sign_bottom), fr.across, fr.front, (inner, 0.08, SIGN_BAND)):
        if face.normal.dot(fr.front) > 0.9:
            remap(sign, [face], lambda u, v: (0.005 + 0.99 * u, v0 + (v1 - v0) * (0.02 + 0.96 * v)))
        else:
            remap(sign, [face], wood)
    remap(sign, sh.upright_box(sign, fr.at(0.0, d / 2 - 0.04, band), fr.across, fr.front, (inner, 0.08, top - band)), wood)
    glow = part("Xmas_Hut_Glow")
    s0, s1 = shelves_v(k)
    low = counter - 0.15
    remap(glow, sh.upright_box(glow, fr.at(0.0, -d / 2 + WALL + 0.015, low), fr.across, fr.front,
                               (inner - 0.02, 0.02, sign_bottom + 0.3 - low)), lambda u, v: (u, s0 + (s1 - s0) * v))
    gable_roof(fr, w, d, eave, ridge, "Xmas_Hut_Roof")
    half = w / 2 + SIDE_OVER
    edge = d / 2 + FRONT_OVER - 0.04
    lit_rope(sh.loops(fr.at(-half, edge, eave - 0.04), fr.at(half, edge, eave - 0.04), 0.07, loop=2 * half / 3, step=0.2),
             "warm", k, radius=0.05)
    icicles(fr.at(-half + 0.1, edge + 0.02, eave), fr.at(half - 0.1, edge + 0.02, eave), item["id"], 0.4, 0.16)
    counter_goods(fr.at(0.0, d / 2 - 0.2, counter), fr.across, fr.front, inner - 0.3, 0.3, item["goods"], k)


def stall_dress(item, refs):
    """An old village stall dressed: a garland with lights round its cloth roof's four edges, goods on its counter."""
    import geometry as g
    counter_part, cloth_part = item["parts"]
    cloth, counter = refs[cloth_part], refs[counter_part]
    cx, cy, length, width, yaw = g.min_rect([(p.x, p.y) for p in cloth["corners"]])
    ring = g.rect_corners(cx, cy, length, width, yaw)
    z = cloth["box"][2] - 0.04
    for n, (a, c) in enumerate(zip(ring, ring[1:] + ring[:1])):
        span = math.dist(a, c)
        lit_rope(sh.loops(Vector((a[0], a[1], z)), Vector((c[0], c[1], z)), 0.12, loop=span / max(1, round(span / 0.9)), step=0.25),
                 "warm", n, radius=0.05)
    kx, ky, kl, kw, kyaw = g.min_rect([(p.x, p.y) for p in counter["corners"]])
    along, side = sh.flat(kyaw)
    counter_goods(Vector((kx, ky, counter["box"][3])), along, side, kl - 0.3, kw - 0.2, item["goods"], len(item["id"]))


def crate(item, refs):
    """A 0.8 m market crate where a 1.2 m village crate stood (the village crate picture at its own scale, so its
    sides show the lower two thirds of it), with apples, a parcel and a fir branch on top."""
    from mats import existing
    w, d, h = item["size"]
    front, side = sh.flat(item.get("rot", 0.0))
    b = existing("Crate_Wood")
    for face in sh.upright_box(b, Vector((item["x"], item["y"], 0.0)), front, side, (w, d, h)):
        if abs(face.normal.z) < 0.5:
            remap(b, [face], lambda u, v: (u, v * h / w))
    rng = random.Random(item["id"])
    t = part("Xmas_Goods_Trim")
    top = Vector((item["x"], item["y"], h))
    for n in range(6):
        spot = top + front * rng.uniform(-0.35, 0.35) + side * rng.uniform(-0.35, 0.1)
        paint(t, sh.sphere(t, spot + UP * 0.06, 0.07, 6, 4), "apple")
    paint(t, sh.upright_box(t, top + side * 0.3 + front * 0.15, front, side, (0.3, 0.22, 0.14)), "parcel")
    branch = [top + side * 0.3 - front * 0.4 + UP * 0.04, top + side * 0.1 - front * 0.1 + UP * 0.07, top + front * 0.25 + UP * 0.05]
    paint(t, sh.tube(t, branch, 0.035, 4), "garland")
