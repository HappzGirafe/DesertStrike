"""The closed versions' closing walls, made by hand in village_closedA.blend and village_closedB.blend (objects
Cube*), dressed for Christmas (Tools/christmas_dress.py). They had the village's plain grey scribble picture: the
only things in the closed versions that did not look like Christmas, and a 5 m slab across the screen from the
Terrorists' spawn every round (the visual review, fix round 2). Now:

 - restyle(): they are built of the boundary wall's stone (village_Wall_Stone.png at the boundary wall's scale, a
   tile every 3 m, projected onto each face from the side it faces). Their tops stay bare stone like the boundary
   wall's: a snow cap would hide their dark lines on the radar.
 - dress(): on the side the players are on (the half of the map the Terrorists' spawn is in, found by a flood fill
   that only the closing walls stop), a banked drift of snow lies along the foot of each face, and the long faces
   carry an evergreen garland with warm lights in swags at about 3.5 m and a wreath at every other swag's end.
   Drifts and garlands stop short of whatever stands against a wall there (a house, a fence, a hut, a lamp).

The walls' names and shapes do not change, so their colliders, the closed-site check and the walks stay as they
were. The decorations are see-through (Snow_Drift_Trim, Xmas_Garland_Leaves, Xmas_Lights_Glow, Wreath_Leaves,
Wreath_Trim: no collider), the same objects as the plan's own drifts, garlands and wreaths.
"""
import math
import random

import bmesh
import bpy
import numpy as np
from mathutils import Vector

import footprints as fp
import geometry as g
import lights
import mats
import shapes as sh
from blender_build import UP
from props_market import lit_rope

BRICK = 3.0                  # metres a tile of village_Wall_Stone.png covers on the boundary wall, along and up
T_SPAWN = (90.0, -9.0)       # in the Terrorists' spawn: the flood fill starts here
CELL = 0.25                  # the flood fill's grid (the walls are about 0.9 m thick)
STEP = 0.25                  # how far apart the spots along a wall's foot are tested
DRIFT_MIN, GARLAND_MIN = 0.8, 3.0       # the shortest free run of wall that gets a drift, a garland
DRIFT_HEIGHT, DRIFT_REACH = 0.34, 1.0   # against the wall, and how far out from it the drift lies
GARLAND_Z, SAG, SPAN = 3.75, 0.45, 3.6  # the garland's hooks, how far a swag hangs down, a swag's length
WREATH_Z, WREATH_SIZE = 3.45, 1.0
TALL = 3.0                   # things against a wall reaching higher than this stop a garland too


def walls():
    """The closing walls of this version (none on the full map)."""
    return [o for o in bpy.data.objects if o.type == "MESH" and o.name.startswith("Cube") and o.visible_get()]


def _normal(points):
    """A face's normal from its corners (Newell's way: right for any shape and any object scale)."""
    n = Vector((0.0, 0.0, 0.0))
    for a, b in zip(points, points[1:] + points[:1]):
        n.x += (a.y - b.y) * (a.z + b.z)
        n.y += (a.z - b.z) * (a.x + b.x)
        n.z += (a.x - b.x) * (a.y + b.y)
    return n.normalized() if n.length > 1e-9 else Vector((0.0, 0.0, 1.0))


def restyle():
    """The boundary wall's stone on every closing wall, its UVs projected in the world (the objects are scaled and
    turned) from the side each face looks to: up the wall v = height / BRICK, along it u = distance / BRICK, on the
    top and bottom the ground's x and y."""
    found = walls()
    if not found:
        return
    mat = mats.make_material("Village_Hand_Wall", ("village_Wall_Stone.png", 0.06, 0.0, None))
    for obj in found:
        obj.data.materials.clear()
        obj.data.materials.append(mat)
        world = obj.matrix_world
        bm = bmesh.new()
        bm.from_mesh(obj.data)
        uv = bm.loops.layers.uv.verify()
        for face in bm.faces:
            face.material_index = 0
            corners = [world @ loop.vert.co for loop in face.loops]
            n = _normal(corners)
            along = Vector((-n.y, n.x, 0.0))
            along = along.normalized() if along.length > 1e-6 else Vector((1.0, 0.0, 0.0))
            for loop, p in zip(face.loops, corners):
                loop[uv].uv = (p.x / BRICK, p.y / BRICK) if abs(n.z) > 0.7 else (p.dot(along) / BRICK, p.z / BRICK)
        bm.to_mesh(obj.data)
        bm.free()
        obj.data.update()
    print(f"HAND WALLS: {', '.join(o.name for o in found)} now the boundary wall's stone")


# ------------------------------------------------------------------------------------------------ the players' side

def _inside(px, py, poly):
    """Which of the points (numpy arrays of x and y) lie inside the polygon (by crossings, as geometry.inside)."""
    found = np.zeros(px.shape, dtype=bool)
    for (x1, y1), (x2, y2) in zip(poly, poly[1:] + poly[:1]):
        if y1 != y2:
            found ^= ((y1 > py) != (y2 > py)) & (px < x1 + (py - y1) * (x2 - x1) / (y2 - y1))
    return found


def _tops(found):
    """Each closing wall's top faces as 2D polygons (one a straight piece, as plan_checks.hand_walls reads them)."""
    tops = []
    for obj in found:
        world = obj.matrix_world
        for poly in obj.data.polygons:
            corners = [world @ obj.data.vertices[i].co for i in poly.vertices]
            if abs(_normal(corners).z) > 0.9 and min(p.z for p in corners) > 0.0:
                tops.append([(p.x, p.y) for p in corners])
    return tops


def _area(poly):
    return abs(sum(x1 * y2 - x2 * y1 for (x1, y1), (x2, y2) in zip(poly, poly[1:] + poly[:1]))) / 2


def players_side(tops):
    """Whether a point (x, y) is on the players' side of the closing walls: a grid over the inside of the boundary
    wall, flooded from the Terrorists' spawn; only the closing walls and the buildings stop it (the walls run into
    the boundary wall or into a house at both ends, so together they cut the map in two)."""
    x0, x1, y0, y1 = g.INSIDE
    px, py = np.meshgrid(np.arange(x0 + CELL / 2, x1, CELL), np.arange(y0 + CELL / 2, y1, CELL))   # [y row, x column]
    houses = [o["hull"] for o in g.obstacles(skip=("Ground", "Cube")) if o["z"][1] >= 2.5 and _area(o["hull"]) >= 4.0]
    blocked = np.zeros(px.shape, dtype=bool)
    for poly in tops + houses:
        blocked |= _inside(px, py, poly)
    reached = np.zeros(px.shape, dtype=bool)
    reached[int((T_SPAWN[1] - y0) / CELL), int((T_SPAWN[0] - x0) / CELL)] = True
    while True:
        grown = reached.copy()
        grown[1:, :] |= reached[:-1, :]
        grown[:-1, :] |= reached[1:, :]
        grown[:, 1:] |= reached[:, :-1]
        grown[:, :-1] |= reached[:, 1:]
        grown &= ~blocked
        if (grown == reached).all():
            break
        reached = grown
    print(f"HAND WALLS: the players' side is {reached.sum() / (~blocked).sum():.0%} of the map")

    def test(x, y):
        row, col = int((y - y0) / CELL), int((x - x0) / CELL)
        return 0 <= row < reached.shape[0] and 0 <= col < reached.shape[1] and bool(reached[row, col])
    return test


def faces_of(found, tops):
    """The closing walls' upright faces: [(name, a, c, out)], a and c the ends of the face's foot (2D, from a to c
    along the wall) and out the flat direction it looks to, away from the wall (the side whose spot 0.3 m off the
    face is not inside a piece of wall)."""
    result = []
    for obj in found:
        world = obj.matrix_world
        for poly in obj.data.polygons:
            corners = [world @ obj.data.vertices[i].co for i in poly.vertices]
            n = _normal(corners)
            if abs(n.z) > 0.3:
                continue
            out = Vector((n.x, n.y)).normalized()
            along = Vector((-out.y, out.x))
            s = [along.dot(p.to_2d()) for p in corners]
            d = sum(out.dot(p.to_2d()) for p in corners) / len(corners)
            a, c = along * min(s) + out * d, along * max(s) + out * d
            mid = (a + c) / 2
            walled = [any(g.inside(top, *(mid + out * k * 0.3)) for top in tops) for k in (1, -1)]
            if walled[0] == walled[1]:
                continue            # between two pieces, or a sliver: nobody sees it
            result.append((obj.name, a, c, -out if walled[0] else out))
    return result


def blockers(items):
    """What stands where a drift or a garland could go, each as (outline seen from above, top): the village's solid
    things (houses, the barn, fences, garden walls, crates; not the closing walls themselves) and this version's
    decorations that stand on the ground (huts, lamps, trees, snowmen...; the plan's own drifts may overlap)."""
    found = [(o["hull"], o["z"][1]) for o in g.obstacles(skip=("Ground", "Cube"))]
    for item in items:
        poly = fp.footprint(item)
        if poly is None or item["kind"] == "snow_drift":
            continue
        size = item.get("size", 1.0)
        found.append((poly, size[2] if isinstance(size, list) else size))
    return found


def _near(poly, a, c, margin):
    """Whether an outline comes within about `margin` of the segment a-c (by their boxes)."""
    xs, ys = [p[0] for p in poly], [p[1] for p in poly]
    return (min(xs) - margin <= max(a.x, c.x) and max(xs) + margin >= min(a.x, c.x)
            and min(ys) - margin <= max(a.y, c.y) and max(ys) + margin >= min(a.y, c.y))


def _in_map(p, margin=0.05):
    x0, x1, y0, y1 = g.INSIDE
    return x0 + margin <= p.x <= x1 - margin and y0 + margin <= p.y <= y1 - margin


def _runs(spots, free, shortest):
    """The stretches of consecutive free spots at least `shortest` long: [(first spot, last spot)]."""
    runs, start = [], None
    for k, ok in enumerate(free + [False]):
        if ok and start is None:
            start = k
        elif not ok and start is not None:
            if (spots[k - 1] - spots[start]).length >= shortest:
                runs.append((spots[start], spots[k - 1]))
            start = None
    return runs


# ------------------------------------------------------------------------------------------------ the decorations

# The drift's cross-section, from the wall's foot outwards: (part of its reach, part of its height). Highest against
# the wall and rounded off, down to the ground at its reach.
BANK = [(0.0, 0.0), (0.0, 1.0), (0.18, 0.96), (0.42, 0.75), (0.66, 0.44), (0.86, 0.16), (1.0, 0.0)]


def bank(a, c, out, seed):
    """A drift of snow banked against a wall from a to c (2D, on the face's foot), lying out along `out`: lumpy along
    its length, its ends sloping down to under half its height (it can stop at a house or a fence)."""
    rng = random.Random(seed)
    length = (c - a).length
    along = (c - a) / length
    count = max(2, int(length / 0.5))
    pts, faces = [], []
    for k in range(count + 1):
        s = length * k / count
        taper = min(1.0, 0.4 + min(s, length - s) / 0.9)
        lump = 1.0 + rng.uniform(-0.15, 0.15) if 0 < k < count else 1.0
        height = DRIFT_HEIGHT * taper * lump
        reach = DRIFT_REACH * (0.75 + 0.25 * taper) * (1.0 + rng.uniform(-0.08, 0.08))
        foot = a + along * s
        for part_out, part_up in BANK:
            p = foot + out * (0.02 + part_out * reach)
            pts.append(Vector((p.x, p.y, -0.03 + part_up * (height + 0.03))))
    n = len(BANK)
    for k in range(count):
        for j in range(n):
            faces.append((k * n + j, k * n + (j + 1) % n, (k + 1) * n + (j + 1) % n, (k + 1) * n + j))
    faces += [tuple(range(n)), tuple(count * n + j for j in range(n))]
    mats.part("Snow_Drift_Trim").piece(pts, faces, sh.planar_uv(8.0))


def hang(a, c, out, seed):
    """An evergreen garland with warm lights in swags along a wall face from a to c (2D), hooked up at GARLAND_Z
    every SPAN metres or so, and a wreath at every other hook (the first and the last among them). Returns how many
    wreaths it hung."""
    length = (c - a).length
    along = (c - a) / length
    spans = max(1, round(length / SPAN))
    hooks = [a + along * (length * k / spans) for k in range(spans + 1)]
    lift = lambda p, z: Vector((p.x + out.x * 0.1, p.y + out.y * 0.1, z))
    for k, (p, q) in enumerate(zip(hooks, hooks[1:])):
        swag = sh.loops(lift(p, GARLAND_Z), lift(q, GARLAND_Z), SAG, loop=length / spans, step=0.2)
        lit_rope(swag, "warm", seed + k, radius=0.06, spacing=0.35)
    turn = math.degrees(math.atan2(out.y, out.x))
    hung = [k for k in range(spans + 1) if k % 2 == 0 or k == spans]
    for k in hung:
        lights.wreath({"id": f"hand_wall_{seed}_{k}", "x": hooks[k].x, "y": hooks[k].y, "z": WREATH_Z,
                       "rot": turn, "size": WREATH_SIZE}, None)
    return len(hung)


def dress(plan, version):
    """Drifts along the foot of every closing wall face on the players' side, garlands and wreaths on the long ones,
    each stopping short of what stands against the wall there."""
    found = walls()
    if not found:
        return
    tops = _tops(found)
    side = players_side(tops)
    things = blockers([item for item in plan["items"] if fp.in_version(item, version)])
    drifts = garlands = wreaths = 0
    for n, (name, a, c, out) in enumerate(faces_of(found, tops)):
        if not side(*((a + c) / 2 + out * 0.8)):
            continue
        length = (c - a).length
        along = (c - a) / length
        near = [(poly, top) for poly, top in things if _near(poly, a, c, DRIFT_REACH + 1.0)]
        spots = [a + along * min(length, STEP * k) for k in range(int(length / STEP) + 2)]
        snow_free = [_in_map(p) and _in_map(p + out * DRIFT_REACH) and
                     all(g.poly_distance(poly, *(p + out * r)) > 0.1 for poly, _ in near for r in (0.15, 0.55, 0.95))
                     for p in spots]
        hook_free = [_in_map(p, 0.5) and all(top <= TALL or g.poly_distance(poly, *(p + out * 0.2)) > 0.6 for poly, top in near)
                     for p in spots]
        for k, (p, q) in enumerate(_runs(spots, snow_free, DRIFT_MIN)):
            bank(p, q, out, f"{name}_{n}_{k}")
            drifts += 1
        for k, (p, q) in enumerate(_runs(spots, hook_free, GARLAND_MIN)):
            wreaths += hang(p, q, out, 1000 * n + 10 * k)
            garlands += 1
    print(f"HAND WALLS ({version}): {drifts} drifts, {garlands} garlands with {wreaths} wreaths on the players' side")
