"""The Village's layout as the Christmas scripts need it, read from the open .blend (Art/Blender/village_map.blend or
one of its closed versions; nothing is changed): the ground's areas (paths, the market's cobbles, the bombsites' and
spawns' tiles), everything solid seen from above, and each building's walls, roof eaves, doors and windows.

Positions are Blender metres in the village file's own frame: x 0..100 (east), y -100..0 (north), z up. The game
turns the map round (see ModelMap), so "north" here means up in Blender's top view.
"""
import math

import bmesh
import bpy
from mathutils import Vector

from blender_build import corners, loose_parts

# Name parts the game gives no collider (ModelMap.IsSolid), and the markings (ModelMap.IsMarking).
SEE_THROUGH = ("Leaves", "Web", "Glow", "Ghost", "Water", "Trim", "Shutter", "Ridge", "Chimney_Cap")
INSIDE = (0.6, 99.4, -99.4, -0.6)   # inside the boundary wall: x from, x to, y from, y to


def is_marking(name):
    return name.startswith("Decal_") or name.endswith("_Tiles")


def is_solid(name):
    return not is_marking(name) and not any(word in name for word in SEE_THROUGH)


# ------------------------------------------------------------------------------------------------ flat shapes

def hull(points):
    """The convex hull of 2D points, anticlockwise."""
    pts = sorted(set((round(x, 3), round(y, 3)) for x, y in points))
    if len(pts) < 3:
        return pts

    def cross(o, a, b):
        return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])
    lower, upper = [], []
    for p in pts:
        while len(lower) >= 2 and cross(lower[-2], lower[-1], p) <= 0:
            lower.pop()
        lower.append(p)
    for p in reversed(pts):
        while len(upper) >= 2 and cross(upper[-2], upper[-1], p) <= 0:
            upper.pop()
        upper.append(p)
    return lower[:-1] + upper[:-1]


def min_rect(points):
    """The smallest turned rectangle round 2D points: (centre x, centre y, length, width, yaw of the long side in
    degrees, 0..180)."""
    poly = hull(points)
    best = None
    for i in range(len(poly)):
        (x1, y1), (x2, y2) = poly[i], poly[(i + 1) % len(poly)]
        angle = math.atan2(y2 - y1, x2 - x1)
        c, s = math.cos(angle), math.sin(angle)
        us = [x * c + y * s for x, y in poly]
        vs = [-x * s + y * c for x, y in poly]
        area = (max(us) - min(us)) * (max(vs) - min(vs))
        if best is None or area < best[0]:
            u, v = (max(us) + min(us)) / 2, (max(vs) + min(vs)) / 2
            best = (area, u * c - v * s, u * s + v * c, max(us) - min(us), max(vs) - min(vs), math.degrees(angle))
    _, cx, cy, a, b, yaw = best
    if b > a:
        a, b, yaw = b, a, yaw + 90.0
    return cx, cy, a, b, yaw % 180.0


def rect_corners(cx, cy, length, width, yaw):
    """The four corners of a turned rectangle (yaw in degrees, along its length)."""
    c, s = math.cos(math.radians(yaw)), math.sin(math.radians(yaw))
    return [(cx + c * u - s * v, cy + s * u + c * v)
            for u, v in ((-length / 2, -width / 2), (length / 2, -width / 2), (length / 2, width / 2), (-length / 2, width / 2))]


def inside(poly, x, y):
    """Whether a point lies in a polygon (any shape, by crossings)."""
    hit = False
    for i in range(len(poly)):
        (x1, y1), (x2, y2) = poly[i], poly[(i + 1) % len(poly)]
        if (y1 > y) != (y2 > y) and x < x1 + (y - y1) * (x2 - x1) / (y2 - y1):
            hit = not hit
    return hit


def segment_distance(x, y, a, b):
    """How far a point is from the segment a-b."""
    (x1, y1), (x2, y2) = a, b
    dx, dy = x2 - x1, y2 - y1
    t = 0.0 if dx == dy == 0 else max(0.0, min(1.0, ((x - x1) * dx + (y - y1) * dy) / (dx * dx + dy * dy)))
    return math.hypot(x - (x1 + t * dx), y - (y1 + t * dy))


def poly_distance(poly, x, y):
    """How far a point is from a polygon (0 inside it)."""
    if len(poly) >= 3 and inside(poly, x, y):
        return 0.0
    if len(poly) == 1:
        return math.hypot(x - poly[0][0], y - poly[0][1])
    return min(segment_distance(x, y, poly[i], poly[(i + 1) % len(poly)]) for i in range(len(poly)))


def polys_distance(a, b):
    """The gap between two polygons (0 when they overlap): the closest corner of one to the edges of the other."""
    if any(inside(b, x, y) for x, y in a) or any(inside(a, x, y) for x, y in b):
        return 0.0

    def crosses(p, q, r, s):
        def side(o, u, v):
            return (u[0] - o[0]) * (v[1] - o[1]) - (u[1] - o[1]) * (v[0] - o[0])
        return side(p, q, r) * side(p, q, s) < 0 and side(r, s, p) * side(r, s, q) < 0
    for i in range(len(a)):
        for j in range(len(b)):
            if crosses(a[i], a[(i + 1) % len(a)], b[j], b[(j + 1) % len(b)]):
                return 0.0
    return min(min(poly_distance(b, x, y) for x, y in a), min(poly_distance(a, x, y) for x, y in b))


# ------------------------------------------------------------------------------------------------ reading meshes

def world_bmesh(obj):
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.transform(obj.matrix_world)
    return bm


def face_polygons(name):
    """Each face of a (flat) object as a 2D polygon: paths, cobbles, tiles."""
    obj = bpy.data.objects.get(name)
    if obj is None:
        return []
    return [[tuple((obj.matrix_world @ obj.data.vertices[v].co).to_2d()) for v in p.vertices] for p in obj.data.polygons]


def pieces(name):
    """An object's loose parts as lists of distinct corner positions (world space), in the order the dumps number
    them (Name#0, Name#1, ...)."""
    obj = bpy.data.objects.get(name)
    if obj is None:
        return []
    bm = world_bmesh(obj)
    found = [corners(verts) for verts in loose_parts(bm)]
    bm.free()
    return found


def ground_areas():
    """The ground's marked areas as polygons: dirt paths, the market's cobbles, both sites' tiles, both spawns."""
    return {"paths": face_polygons("Ground_Dirt"), "cobbles": face_polygons("Ground_Cobble"),
            "sites": face_polygons("Site_Tiles"), "t_spawn": face_polygons("TSpawn_Tiles"),
            "ct_spawn": face_polygons("CTSpawn_Tiles")}


def obstacles(skip=("Ground",)):
    """Everything solid standing on the map, seen from above: [{"name": "Wall_Stone#3", "hull": [(x, y), ...],
    "z": (bottom, top)}]. The boundary wall is left out (see INSIDE); so are parts starting high up (over 2.2 m:
    roofs, which overhang walls that are listed anyway)."""
    found = []
    for obj in bpy.data.objects:
        if obj.type != "MESH" or not obj.visible_get() or not is_solid(obj.name) or obj.name.startswith(skip):
            continue
        for i, pts in enumerate(pieces(obj.name)):
            xs, ys = [p.x for p in pts], [p.y for p in pts]
            if max(xs) - min(xs) > 90 and max(ys) - min(ys) > 90:
                continue   # the boundary wall all round the map
            z0, z1 = min(p.z for p in pts), max(p.z for p in pts)
            if z0 > 2.2:
                continue
            found.append({"name": f"{obj.name}#{i}", "hull": hull([(p.x, p.y) for p in pts]), "z": (z0, z1)})
    return found


# ------------------------------------------------------------------------------------------------ buildings

BODIES = ("House_Plaster", "House_Plaster_Ochre", "House_Timber", "Barn_Red")
ROOFS = ("Roof_Red", "Roof_Brown", "Roof_Slate")


def _eaves(pts):
    """A gable roof slab's two eave lines (each from one corner to the other, at the slab's underside) and its
    ridge height, or None for a roof of another shape (the church spire)."""
    low = min(p.z for p in pts)
    top = max(p.z for p in pts)
    bottom = [p for p in pts if abs(p.z - low) < 0.02]
    ridge = [p for p in pts if abs(p.z - top) < 0.02]
    if len(bottom) != 4 or len(ridge) != 2:
        return None
    a, b = ridge[0].to_2d(), ridge[1].to_2d()
    along = (b - a).normalized()
    sides = {}
    for p in bottom:
        offset = p.to_2d() - a
        sides.setdefault(along.x * offset.y - along.y * offset.x > 0, []).append(p)
    lines = []
    for side in sides.values():
        side.sort(key=lambda p: (p.to_2d() - a).dot(along))
        lines.append([tuple(side[0]), tuple(side[1])])
    return {"eaves": lines, "ridge": [tuple(ridge[0]), tuple(ridge[1])], "eave_z": low, "ridge_z": top}


def buildings():
    """Every house, the barn and the church: [{"id", "body", "centre", "length", "width", "yaw", "wall_top",
    "corners", "roof": {"part", "eaves", "ridge", ...}, "doors": [...], "windows": [...]}], numbered H0, H1, ...
    from north-west to south-east. The church is its nave (Wall_Stone#2) with the tower (Wall_Stone#3) beside it."""
    found = []
    for name in BODIES:
        for i, pts in enumerate(pieces(name)):
            found.append((f"{name}#{i}", pts))
    stone = pieces("Wall_Stone")
    found.append(("Wall_Stone#2", stone[2]))   # the church's nave; its tower is Wall_Stone#3
    roofs = [(f"{name}#{i}", pts) for name in ROOFS for i, pts in enumerate(pieces(name))]
    result = []
    for body, pts in found:
        cx, cy, length, width, yaw = min_rect([(p.x, p.y) for p in pts])
        roof = None
        for part, rpts in roofs:
            rx = sum(p.x for p in rpts) / len(rpts)
            ry = sum(p.y for p in rpts) / len(rpts)
            if math.hypot(rx - cx, ry - cy) < 1.0 and _eaves(rpts):
                roof = dict(part=part, **_eaves(rpts))
        result.append({"body": body, "centre": (cx, cy), "length": length, "width": width, "yaw": yaw,
                       "wall_top": max(p.z for p in pts), "corners": rect_corners(cx, cy, length, width, yaw),
                       "roof": roof, "doors": [], "windows": []})
    result.sort(key=lambda b: (round(-b["centre"][1] / 20), b["centre"][0]))
    for n, building in enumerate(result):
        building["id"] = f"H{n}"
    _add_openings(result)
    return result


def _facing(pts, building):
    """A thin box on a wall (door, window): its middle, width along the wall and the outward direction in degrees."""
    cx, cy, length, width, yaw = min_rect([(p.x, p.y) for p in pts])
    out = math.radians(yaw + 90.0)
    bx, by = building["centre"]
    if math.cos(out) * (cx - bx) + math.sin(out) * (cy - by) < 0:
        out += math.pi
    return {"centre": (cx, cy), "z": (min(p.z for p in pts), max(p.z for p in pts)), "width": length,
            "out": math.degrees(out) % 360.0}


def _add_openings(result):
    """Gives each building its doors and windows (the nearest building to each)."""
    def nearest(x, y):
        return min(result, key=lambda b: poly_distance(b["corners"], x, y))
    for kind, name in (("doors", "Door"), ("windows", "Window")):
        for i, pts in enumerate(pieces(name)):
            x, y = sum(p.x for p in pts) / len(pts), sum(p.y for p in pts) / len(pts)
            building = nearest(x, y)
            opening = _facing(pts, building)
            opening["part"] = f"{name}#{i}"
            building[kind].append(opening)
