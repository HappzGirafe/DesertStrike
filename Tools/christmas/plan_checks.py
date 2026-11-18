"""The gameplay rules the Christmas decorations must keep, checked against the open village .blend (or one of its
closed versions): nothing solid on the spawns, the bombsites' floors, the paths or in front of a door; no gap
narrower than 3 m between something solid and anything else wide (a house, a wall, a stall); nothing through the
hand-made walls of a closed version; and the walks between both spawns and both sites no longer than before.
Runs inside Blender (numpy); used by Tools/christmas/check_plan.py.
"""
import heapq
import math

import bpy
import numpy as np

import footprints as fp
import geometry as g

NARROW = 3.0         # a gap between two solid things narrower than this (and wider than TOUCHING) is a squeeze
TOUCHING = 0.3       # closer than this counts as standing against it (no passage)
DOOR_DEPTH = 2.5     # the ground in front of a door kept clear, and how much wider than the door it is
DOOR_SPARE = 1.0
CELL = 0.5           # the walking grid, in metres


def hand_walls():
    """The closing walls made by hand in a closed version (objects Cube*), one polygon per straight piece."""
    walls = []
    for obj in bpy.data.objects:
        if obj.type != "MESH" or not obj.name.startswith("Cube") or not obj.visible_get():
            continue
        rot = obj.matrix_world.to_3x3()
        for poly in obj.data.polygons:
            if (rot @ poly.normal).normalized().z > 0.9:
                pts = [tuple((obj.matrix_world @ obj.data.vertices[i].co).to_2d()) for i in poly.vertices]
                walls.append({"name": obj.name, "hull": pts, "z": (0.0, 5.0)})
    return walls


def solid_things(removed, moved=None):
    """Everything solid standing on the map (geometry.obstacles, without the parts the plan removes, the parts it
    moves shifted, and the closed version's walls cut into straight pieces), each marked thin (a trunk or post
    people walk round), low (a doorstep people walk over) or attached (a door or window on a wall, or a chimney
    inside a house: the house itself is measured instead)."""
    moved = moved or {}
    things = [o for o in g.obstacles() if o["name"] not in removed and not o["name"].startswith("Cube")]
    for thing in things:
        if thing["name"] in moved:      # {part: the plan's move (by, turn, about)}
            thing["hull"] = fp.turned(thing["hull"], moved[thing["name"]])
            thing["moved"] = True
    things += hand_walls()
    for thing in things:
        xs, ys = [p[0] for p in thing["hull"]], [p[1] for p in thing["hull"]]
        thing["thin"] = max(max(xs) - min(xs), max(ys) - min(ys)) < 0.9
        thing["low"] = thing["z"][1] < 0.45
        thing["area"] = (max(xs) - min(xs)) * (max(ys) - min(ys))
        thing["box"] = (min(xs), min(ys), max(xs), max(ys))

    def within(a, b):   # a's box inside b's box, give or take 0.15 m
        return a[0] > b[0] - 0.15 and a[1] > b[1] - 0.15 and a[2] < b[2] + 0.15 and a[3] < b[3] + 0.15
    for thing in things:
        thing["attached"] = thing["name"].startswith(("Door", "Window")) or any(
            other["area"] > thing["area"] and within(thing["box"], other["box"])
            and all(g.poly_distance(other["hull"], x, y) < 0.15 for x, y in thing["hull"])
            for other in things if other is not thing and not other["thin"])
    return things


def door_zones(buildings, extra_doors):
    """The ground in front of every door, kept clear: [(door name, polygon)]."""
    zones = []
    doors = [d for b in buildings for d in b["doors"]] + extra_doors
    for door in doors:
        out = door["out"]
        f = math.radians(out)
        cx = door["centre"][0] + math.cos(f) * DOOR_DEPTH / 2
        cy = door["centre"][1] + math.sin(f) * DOOR_DEPTH / 2
        zones.append((door["part"], fp.rect(cx, cy, door["width"] + DOOR_SPARE, DOOR_DEPTH, out)))
    return zones


def ground_problems(item, poly, ground, zones):
    """Where a solid item must not stand: spawn tiles, bombsite floors, paths (posts may stand beside them), door
    fronts, outside the boundary wall."""
    found = []
    for label, key, margin in (("T spawn", "t_spawn", 0.5), ("SWAT spawn", "ct_spawn", 0.5), ("bombsite", "sites", 0.3),
                               ("path", "paths", 0.3)):
        near = min((g.polys_distance(poly, face) for face in ground[key]), default=99.0)
        if near < margin and not (key == "paths" and item.get("on_path_ok")):
            found.append(f"on or {near:.2f} m from the {label}")
    for name, zone in zones:
        if g.polys_distance(poly, zone) < 0.01:
            found.append(f"in front of door {name}")
    x0, x1, y0, y1 = g.INSIDE
    if any(not (x0 + 0.3 < x < x1 - 0.3 and y0 + 0.3 < y < y1 - 0.3) for x, y in poly):
        found.append("against or past the boundary wall")
    return found


def gap_problems(item, poly, things, others):
    """Squeezes: gaps narrower than NARROW (but not touching) between this solid item and the wide solid things
    round it (houses, walls, fences, stalls, other decorations). Posts and trunks make no passage."""
    found = []
    if fp.is_pole(item):
        return found
    for thing in things:
        if thing["thin"] or thing["low"] or thing["attached"]:
            continue
        gap = g.polys_distance(poly, thing["hull"])
        if gap == 0.0:
            found.append(f"overlaps {thing['name']}")
        elif TOUCHING < gap < NARROW:
            found.append(f"{gap:.2f} m from {thing['name']}")
    for other, other_poly in others:
        if other is item or fp.is_pole(other) or other.get("group") and other.get("group") == item.get("group"):
            continue
        gap = g.polys_distance(poly, other_poly)
        if gap == 0.0:
            found.append(f"overlaps item {other['id']}")
        elif TOUCHING < gap < NARROW:
            found.append(f"{gap:.2f} m from item {other['id']}")
    return found


def moved_problems(before, after):
    """Squeezes made by the village parts the plan moves (or turns): a moved part closer than NARROW (but not
    touching) to a wide solid thing of the village, unless that pair was already at least that close before the
    move. (Each decoration's own gap check already measures it against the moved parts where they end up.)"""
    found = []
    old = {t["name"]: t for t in before}
    moved = [t for t in after if t.get("moved")]
    for part in moved:
        for thing in after:
            if thing.get("moved") or thing["thin"] or thing["low"] or thing["attached"]:
                continue
            gap = g.polys_distance(part["hull"], thing["hull"])
            was = g.polys_distance(old[part["name"]]["hull"], thing["hull"])     # the thing itself did not move
            if gap < NARROW and gap < was - 0.01 and (gap > TOUCHING or gap == 0.0):
                found.append(f"moved {part['name']}: {gap:.2f} m from {thing['name']} (was {was:.2f})")
    return found


def wall_problems(item, walls):
    """In a closed version: decorations (solid or not) must not stand in or hang through a closing wall (5 m high:
    lights hung higher pass over it)."""
    heights = [p[2] for p in item.get("points", [])] or [item.get("z", 0.0)]
    if min(heights) > 5.2:
        return []
    poly = fp.footprint(item)
    if poly is None and item.get("points"):
        pts = [tuple(p[:2]) for p in item["points"]]
        poly = pts if len(pts) > 2 else pts + [pts[-1]]
    if poly is None:
        poly = fp.circle(item["x"], item["y"], max(0.3, (item["size"] if isinstance(item.get("size"), (int, float)) else 0.6) / 2), 8)
    near = min((g.polys_distance(poly, w["hull"]) for w in walls), default=99.0)
    return [f"{near:.2f} m from a closing wall"] if near < 0.3 else []


# ------------------------------------------------------------------------------------------------ the walks

def blocked_grid(polys):
    """The map in CELL squares (x 0..100, y -100..0), True where something solid stands."""
    n = int(100 / CELL)
    cx = (np.arange(n) + 0.5) * CELL
    cy = -(np.arange(n) + 0.5) * CELL
    grid = np.zeros((n, n), dtype=bool)       # [row (y going south), column (x)]
    for poly in polys:
        xs, ys = [p[0] for p in poly], [p[1] for p in poly]
        c0, c1 = max(0, int(min(xs) / CELL) - 1), min(n, int(max(xs) / CELL) + 2)
        r0, r1 = max(0, int(-max(ys) / CELL) - 1), min(n, int(-min(ys) / CELL) + 2)
        if c0 >= c1 or r0 >= r1:
            continue
        X, Y = np.meshgrid(cx[c0:c1], cy[r0:r1])
        hit = np.zeros(X.shape, dtype=bool)
        for i in range(len(poly)):
            (x1, y1), (x2, y2) = poly[i][:2], poly[(i + 1) % len(poly)][:2]
            if y1 != y2:
                hit ^= ((y1 > Y) != (y2 > Y)) & (X < x1 + (Y - y1) * (x2 - x1) / (y2 - y1))
        grid[r0:r1, c0:c1] |= hit
    border = int(math.ceil(0.6 / CELL))       # the boundary wall
    grid[:border, :] = grid[-border:, :] = grid[:, :border] = grid[:, -border:] = True
    return grid


def widen(grid, clearance):
    """Cells closer than `clearance` metres to something solid (where a body that wide cannot stand)."""
    r = int(round(clearance / CELL))
    out = grid.copy()
    n = grid.shape[0]
    for dr in range(-r, r + 1):
        for dc in range(-r, r + 1):
            if dr * dr + dc * dc > r * r or (dr == 0 and dc == 0):
                continue
            src = grid[max(0, -dr):n - max(0, dr), max(0, -dc):n - max(0, dc)]
            out[max(0, dr):n - max(0, -dr), max(0, dc):n - max(0, -dc)] |= src
    return out


def walk(grid, start, goal):
    """The shortest walk (metres) between two points through free cells, or None when there is none."""
    n = grid.shape[0]

    def cell(p):
        return min(n - 1, max(0, int(-p[1] / CELL))), min(n - 1, max(0, int(p[0] / CELL)))

    s, t = cell(start), cell(goal)
    if grid[s] or grid[t]:
        return None
    best = {s: 0.0}
    queue = [(0.0, s)]
    steps = [(dr, dc, math.hypot(dr, dc) * CELL) for dr in (-1, 0, 1) for dc in (-1, 0, 1) if dr or dc]
    while queue:
        d, (r, c) = heapq.heappop(queue)
        if (r, c) == t:
            return d
        if d > best.get((r, c), 1e9):
            continue
        for dr, dc, cost in steps:
            rr, cc = r + dr, c + dc
            if 0 <= rr < n and 0 <= cc < n and not grid[rr, cc] and d + cost < best.get((rr, cc), 1e9):
                best[(rr, cc)] = d + cost
                heapq.heappush(queue, (d + cost, (rr, cc)))
    return None


# Where the walks start and end; "market" is on the cobbles south-west of the tree, free in every version.
PLACES = {"T spawn": (90.4, -8.4), "SWAT spawn": (9.6, -91.6), "site A": (80.0, -72.0), "site B": (20.0, -30.0),
          "market": (46.5, -51.5)}


WALKS = [("T spawn", "site A"), ("T spawn", "site B"), ("T spawn", "SWAT spawn"), ("SWAT spawn", "site A"),
         ("SWAT spawn", "site B"), ("market", "site A"), ("market", "site B"), ("site A", "site B")]


def walks(before, after, version):
    """The walks between the spawns, the market and the sites, before and after the decorations, for a 1 m wide
    body (the bots) and a 3 m wide one (a comfortable lane): lines of text, and whether any got worse (longer by
    more than 2% and a metre)."""
    lines, worse = [], False
    shut = {"closedA": "site A", "closedB": "site B"}.get(version)
    for clearance in (0.5, 1.5):
        b, a = widen(before, clearance), widen(after, clearance)
        for start, goal in WALKS:
            if shut in (start, goal):
                continue
            d0, d1 = walk(b, PLACES[start], PLACES[goal]), walk(a, PLACES[start], PLACES[goal])
            bad = d0 is not None and (d1 is None or d1 > d0 * 1.02 + 1.0)
            worse |= bad
            lines.append(f"  {2 * clearance:.0f} m wide, {start} -> {goal}: "
                         f"{'none' if d0 is None else f'{d0:.1f} m'} -> {'none' if d1 is None else f'{d1:.1f} m'}"
                         f"{'   WORSE' if bad else ''}")
    return lines, worse


def reach(grid, starts):
    """The free cells a 1 m wide body can walk to from the starts (the spawns): in a closed version, the shut side
    is what it cannot reach."""
    free = ~widen(grid, 0.5)
    n = grid.shape[0]
    seen = np.zeros(grid.shape, dtype=bool)
    stack = []
    for x, y in starts:
        r, c = min(n - 1, int(-y / CELL)), min(n - 1, int(x / CELL))
        if free[r, c]:
            seen[r, c] = True
            stack.append((r, c))
    while stack:
        r, c = stack.pop()
        for rr, cc in ((r + 1, c), (r - 1, c), (r, c + 1), (r, c - 1)):
            if 0 <= rr < n and 0 <= cc < n and free[rr, cc] and not seen[rr, cc]:
                seen[rr, cc] = True
                stack.append((rr, cc))
    return seen


def in_play(seen, poly):
    """Whether people can walk up to a footprint: any reachable cell within 1.5 m of its corners or edges."""
    n = seen.shape[0]
    cx = sum(p[0] for p in poly) / len(poly)
    cy = sum(p[1] for p in poly) / len(poly)
    for i in range(len(poly)):
        (x1, y1), (x2, y2) = poly[i], poly[(i + 1) % len(poly)]
        for t in (0.0, 0.5):
            x, y = x1 + (x2 - x1) * t, y1 + (y2 - y1) * t
            d = math.hypot(x - cx, y - cy) or 1.0
            for push in (0.5, 1.0, 1.5):
                px, py = x + (x - cx) / d * push, y + (y - cy) / d * push
                r, c = int(-py / CELL), int(px / CELL)
                if 0 <= r < n and 0 <= c < n and seen[r, c]:
                    return True
    return False
