"""Hung and laid decorations (Tools/christmas_dress.py), all see-through (no collider): strings of lights along the
houses' eaves (with icicles) and between points (the market tree's strings, the church spire's edges), garlands
with lights on the fences, the gold star on the spire, wreaths on the doors, snow drifts and the snow along the
garden walls' tops.
"""
import math
import random

from mathutils import Vector

import shapes as sh
from blender_build import UP
from mats import paint, part
from props_market import BULBS, icicles, lit_rope


def bulbs_on(points, colour, spacing, radius=0.045, hang=0.03):
    """Bulbs every `spacing` metres along a wire, hanging just under it, the colours in turn."""
    lights = part("Xmas_Lights_Glow")
    cycle = BULBS[colour]
    for n, (spot, _) in enumerate(sh.along(points, spacing)):
        paint(lights, sh.bulb(lights, spot - UP * hang, radius), cycle[n % len(cycle)])


def wire(points, radius=0.012):
    w = part("Xmas_Wire_Trim")
    paint(w, sh.tube(w, points, radius, 3), "wire")


def lights_eave(item, refs):
    """A string of bulbs in shallow loops (one a metre, `sag` deep) under an eave, icicles under the eave's edge.
    (No wire drawn: under an eave it is a line thinner than a pixel from the street, and costs many triangles.)"""
    a, c = (Vector(p) for p in item["points"])
    points = sh.loops(a, c, item.get("sag", 0.12))
    bulbs_on(points, item.get("colour", "warm"), 1.0 / 3.0)
    if item.get("icicles"):
        along = (c - a).normalized()
        icicles(a + along * 0.15 + UP * 0.03, c - along * 0.15 + UP * 0.03, item["id"], 0.3, 0.42)


def lights_string(item, refs):
    """A string of bulbs on a wire between points, sagging `sag` in the middle of each span (0: taut)."""
    points = sh.sagging(item["points"], item.get("sag", 0.0), 0.3)
    wire(points, 0.014)
    tall = max(p[2] for p in item["points"]) > 12.0
    bulbs_on(points, item.get("colour", "warm"), 0.45 if tall else 0.38, 0.07 if tall else 0.05, 0.02)


def garland(item, refs):
    """An evergreen garland with warm lights along a fence's top rail, in shallow swags."""
    a, c = Vector(item["points"][0]), Vector(item["points"][-1])
    span = (c - a).length
    points = sh.loops(a + UP * 0.03, c + UP * 0.03, item.get("sag", 0.08), loop=span / max(1, round(span / 1.6)), step=0.25)
    lit_rope(points, item.get("colour", "warm"), len(item["id"]), radius=0.06, spacing=0.35)


def star(item, refs):
    """A glowing gold star standing upright (two crossed stars, so it reads from every side)."""
    centre = Vector((item["x"], item["y"], item["z"]))
    radius = item["size"] / 2
    s = part("Xmas_Star_Glow")
    for facing in (Vector((1, 0, 0)), Vector((0, 1, 0))):
        paint(s, sh.star(s, centre, facing, radius, 0.45, radius * 0.22), "star_gold")


def wreath(item, refs):
    """An evergreen wreath flat on a wall or door (`size` across), red berries and a red bow at the bottom."""
    out, _ = sh.flat(item.get("rot", 0.0))
    side = Vector((-out.y, out.x, 0.0))
    size = item["size"]
    tube_r = 0.14 * size
    ring_r = size / 2 - tube_r
    centre = Vector((item["x"], item["y"], item["z"])) + out * (tube_r * 0.6 + 0.02)
    ring = [centre + (side * math.cos(2 * math.pi * k / 14) + UP * math.sin(2 * math.pi * k / 14)) * ring_r for k in range(15)]
    sh.tube(part("Wreath_Leaves"), ring, tube_r, 5, 0.4, twist=150.0, radii=[tube_r * (1.0 if k % 2 else 0.85) for k in range(15)])
    trim = part("Wreath_Trim")
    rng = random.Random(item["id"])
    for k in range(5):
        a = 2 * math.pi * (k + rng.uniform(-0.2, 0.2)) / 5 + 0.4
        spot = centre + (side * math.cos(a) + UP * math.sin(a)) * ring_r + out * (tube_r * 0.8)
        paint(trim, sh.sphere(trim, spot, 0.025 * size / 0.55, 4, 3), "berry")
    bow = centre - UP * ring_r + out * (tube_r * 0.9)
    loop = 0.09 * size / 0.55
    for s in (-1, 1):
        paint(trim, sh.sphere(trim, bow + side * (s * loop * 0.9) + UP * loop * 0.2, loop, 5, 3, (1.0, 1.0, 0.6)), "bow_red")
        paint(trim, sh.tube(trim, [bow, bow + side * (s * loop * 0.7) - UP * loop * 2.4], loop * 0.25, 3), "bow_red")
    paint(trim, sh.sphere(trim, bow, loop * 0.4, 5, 3), "bow_red")


def snow_drift(item, refs):
    """A soft, low drift of snow (a flattened half-oval with lumps), [length, width, height] along `rot`."""
    length, width, height = item["size"]
    along, side = sh.flat(item.get("rot", 0.0))
    centre = Vector((item["x"], item["y"], item.get("z", 0.0) - 0.03))
    rng = random.Random(item["id"])
    segments, rings = 14, 4
    pts = [centre]
    for r in range(1, rings + 1):
        phi = math.pi / 2 * (1 - r / rings)             # from the top down to the ground
        for s in range(segments):
            th = 2 * math.pi * s / segments
            lump = 1.0 + rng.uniform(-0.12, 0.12)
            pts.append(centre + along * (math.cos(phi) * math.cos(th) * length / 2) + side * (math.cos(phi) * math.sin(th) * width / 2)
                       + UP * (math.sin(phi) * (height + 0.03) * lump))
    pts[0] = centre + UP * (height + 0.03)
    faces = [(0, 1 + s, 1 + (s + 1) % segments) for s in range(segments)]
    for r in range(rings - 1):
        for s in range(segments):
            a, c = 1 + r * segments + s, 1 + r * segments + (s + 1) % segments
            faces.append((a, a + segments, c + segments, c))
    faces.append(tuple(1 + (rings - 1) * segments + s for s in range(segments)))
    part("Snow_Drift_Trim").piece(pts, faces, sh.planar_uv(8.0))


def snow_cap(item, refs):
    """A rounded ridge of snow along the middle of a garden wall's top, narrower than the wall."""
    a, c = Vector(item["points"][0]), Vector(item["points"][-1])
    width, thick = item.get("width", 0.36), item.get("thickness", 0.12)
    along = (c - a).normalized()
    side = along.cross(UP).normalized()
    rng = random.Random(item["id"])
    count = max(2, int((c - a).length / 0.6))
    profile = [(-1.0, 0.0), (-0.75, 0.55), (0.0, 1.0), (0.75, 0.55), (1.0, 0.0)]
    pts, faces = [], []
    for k in range(count + 1):
        p = a + (c - a) * (k / count) - UP * 0.01
        lump = 1.0 + rng.uniform(-0.25, 0.2) if 0 < k < count else 0.3
        for x, z in profile:
            pts.append(p + side * (x * width / 2) + UP * (z * thick * lump))
    n = len(profile)
    for k in range(count):
        for j in range(n - 1):
            faces.append((k * n + j, k * n + j + 1, (k + 1) * n + j + 1, (k + 1) * n + j))
        faces.append((k * n, (k + 1) * n, (k + 1) * n + n - 1, k * n + n - 1))       # its flat underside
    faces.append(tuple(range(n)))
    faces.append(tuple(count * n + j for j in range(n)))
    part("Snow_Cap_Trim").piece(pts, faces, sh.planar_uv(8.0))
