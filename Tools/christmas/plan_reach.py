"""Where players can climb, before and after the Christmas decorations (run inside Blender by check_plan.py).

Unity's CharacterController does not slide off slopes steeper than its slopeLimit (50 degrees): a player who lands on
a steep roof, a fir's tiers or a snowball stays there and can jump again from it. So nothing here trusts steepness:
every solid surface is a place to stand, and only height and distance keep players off it. A jump lifts the feet
1.09 m (6.6 m/s against gravity 20) and the controller then steps up 0.45 m onto an edge, so a player gets onto an
edge at most 1.54 m above his feet; how far a running jump carries him (6.2 m/s, the knife) depends on how much
higher the edge is (reach). Starting from the ground, every surface people can get onto is found for the village as
it is and for the village with the decorations; whatever only the decorations make reachable and is higher than
PERCH is a new perch (a roof, a fir's tip, a lamp post's top...).
"""
import math

import bpy

import footprints as fp
import geometry as g
import plan_checks as pc

JUMP, STEP, SPEED, RADIUS = 1.09, 0.45, 6.2, 0.35
UP = JUMP + STEP      # the highest edge a player gets onto, above his feet
PERCH = 2.0           # a newly reachable place higher than this is reported
BOUNDARY = 5.0        # the boundary wall's top (it is measured from the map's edge, not as a part)


def reach(rise):
    """How far apart (edge to edge, metres) two surfaces may be for a running jump from one onto the other, when the
    second is `rise` metres higher (negative: lower); 0 when it is too high."""
    if rise > UP:
        return 0.0
    need = rise - STEP     # how high the feet must still be on reaching the edge (the step does the rest)
    t = (6.6 + math.sqrt(max(0.0, 6.6 ** 2 - 40.0 * need))) / 20.0     # the last moment they are that high
    return SPEED * t + 2 * RADIUS    # the body may lean past the take-off edge and past the landing edge


def village_surfaces(removed, moved):
    """Every solid part of the village as a surface (the form footprints.surfaces gives), without the parts the
    plan removes and with the parts it moves where they end up. Left out: house bodies (their tops are under their
    roofs), doors and windows (thin boxes on walls, under the eaves) and the ground. A roof is entered at its eave's
    outer edge and climbed to its ridge. A closed version's hand walls are added piece by piece."""
    bodies = {b["body"] for b in g.buildings()}
    found = []
    for obj in bpy.data.objects:
        if (obj.type != "MESH" or not obj.visible_get() or not g.is_solid(obj.name) or g.is_marking(obj.name)
                or obj.name.startswith(("Ground", "Window", "Door", "Cube"))):
            continue
        for i, pts in enumerate(g.pieces(obj.name)):
            name = f"{obj.name}#{i}"
            xs, ys = [p.x for p in pts], [p.y for p in pts]
            if name in removed or name in bodies or (max(xs) - min(xs) > 90 and max(ys) - min(ys) > 90):
                continue
            hull = g.hull(list(zip(xs, ys)))
            if name in moved:
                hull = fp.turned(hull, moved[name])
            z0, z1 = min(p.z for p in pts), max(p.z for p in pts)
            entry = z0 + fp.ROOF_EDGE if obj.name.startswith(g.ROOFS) else z1
            found.append({"poly": hull, "entry": round(entry, 2), "top": round(z1, 2), "part": name, "bottom": z0})
    for wall in pc.hand_walls():
        found.append({"poly": wall["hull"], "entry": 5.04, "top": 5.04, "part": wall["name"]})
    return found


def _covered(surfaces, boxes):
    """Which surfaces have no room on top: something solid lies over all of it lower than a crouching player
    (1.2 m), like the tops of a stall's posts under its cloth."""
    found = []
    for i, s in enumerate(surfaces):
        found.append(any(
            j != i and s["top"] - 0.05 <= t.get("bottom", 0.0) < s["top"] + 1.2 and _box_gap(boxes[i], boxes[j]) == 0.0
            and all(g.poly_distance(t["poly"], x, y) < 0.05 for x, y in s["poly"])
            for j, t in enumerate(surfaces)))
    return found


def _box(poly):
    xs, ys = [p[0] for p in poly], [p[1] for p in poly]
    return min(xs), min(ys), max(xs), max(ys)


def _box_gap(a, b):
    return math.hypot(max(0.0, a[0] - b[2], b[0] - a[2]), max(0.0, a[1] - b[3], b[1] - a[3]))


def _under(a, b):
    """Whether a lies under b (b higher, and a's outline inside b's give or take a body's width): a player on a has
    b overhead and cannot jump up onto it (a stall's counter under its cloth)."""
    return b["entry"] > a["top"] and all(g.poly_distance(b["poly"], x, y) < RADIUS for x, y in a["poly"])


def _edge_gap(poly):
    """How far a surface is from the boundary wall's inner face."""
    x0, x1, y0, y1 = g.INSIDE
    return max(0.0, min(min(x - x0, x1 - x, y - y0, y1 - y) for x, y in poly))


def _takeoffs(s):
    """Where a player on a surface can jump from: (height, how far inside its outline). A flat top: its height at
    its edge. A slope (a roof, a fir): its low edge at its outline, and higher up further in, up to its top in the
    middle (half the outline's narrower side in), so a ridge does not count as if it stood at the eaves."""
    if s["top"] - s["entry"] < 0.3:
        return [(s["top"], 0.0)]
    inset = g.min_rect(s["poly"])[3] / 2
    return [(s["entry"] + (s["top"] - s["entry"]) * f, inset * f) for f in (0.0, 0.25, 0.5, 0.75, 1.0)]


def climb(surfaces, seen):
    """Which surfaces people can get onto, starting from the ground they can walk on (seen, plan_checks.reach):
    {index: the index it is reached from, None for the ground, "wall" for the boundary wall's top}."""
    boxes = [_box(s["poly"]) for s in surfaces]
    covered = _covered(surfaces, boxes)
    play = [pc.in_play(seen, s["poly"]) and not covered[i] for i, s in enumerate(surfaces)]
    reached = {i: None for i, s in enumerate(surfaces) if play[i] and s["entry"] <= UP}
    takeoffs = [_takeoffs(s) for s in surfaces]
    queue = list(reached)
    while queue:
        i = queue.pop()
        a = surfaces[i]
        wall = max(reach(BOUNDARY - h) - x for h, x in takeoffs[i])
        if "wall" not in reached and wall > 0.0 and _edge_gap(a["poly"]) <= wall:
            reached["wall"] = i
        for j, b in enumerate(surfaces):
            if j in reached or not play[j]:
                continue
            far = max(reach(b["entry"] - h) - x for h, x in takeoffs[i])
            if far <= 0.0 or _box_gap(boxes[i], boxes[j]) > far or _under(a, b):
                continue
            if g.polys_distance(a["poly"], b["poly"]) <= far:
                reached[j] = i
                queue.append(j)
    return reached


def _chain(reached, surfaces, j):
    """The way up to surface j, from the ground: [surface, ...]."""
    found = []
    while j is not None:
        found.append(surfaces[j])
        j = reached[j]
    return found[::-1]


def village_perches(seen_before):
    """The perches (PERCH and higher) players can already climb onto in the village as it is, each with its way up:
    lines of text (check_plan.py --perches)."""
    old = village_surfaces(set(), {})
    before = climb(old, seen_before)
    lines = []
    for j in sorted((k for k in before if k != "wall"), key=lambda k: -old[k]["top"]):
        if old[j]["top"] >= PERCH:
            lines.append(f"  {old[j]['part']} up to {old[j]['top']:.2f} m: ground -> "
                         + " -> ".join(c["part"] for c in _chain(before, old, j)))
    if "wall" in before:
        lines.append("  the boundary wall's top")
    return lines


def perch_problems(removed, moved, items, seen_before, seen_after):
    """The new perches the decorations make: [(the decoration to blame, text)], the decoration being the first one
    on the way up (for a village roof it makes reachable), so its "accepted" notes can name the perch."""
    old = village_surfaces(set(), {})
    before = climb(old, seen_before)
    was = {old[i]["part"] for i in before if i != "wall"} | ({"wall"} if "wall" in before else set())
    now = village_surfaces(removed, moved)
    for item in items:
        if item.get("solid"):
            now += [dict(s, item=item, part=f"{item['id']} ({s['part']})") for s in fp.surfaces(item)]
    reached = climb(now, seen_after)
    found = []
    for j in reached:
        if j == "wall":
            continue
        s = now[j]
        if s["top"] < PERCH or s["part"] in was:
            continue
        chain = _chain(reached, now, j)
        blame = next((c["item"] for c in chain if "item" in c), None)
        steps = " -> ".join(f"{c['part']} {c['entry']:.2f}..{c['top']:.2f}" for c in chain)
        found.append((blame, f"new perch {s['part']} up to {s['top']:.2f} m: ground -> {steps}"))
    if "wall" in reached and "wall" not in was:
        chain = _chain(reached, now, reached["wall"])
        blame = next((c["item"] for c in chain if "item" in c), None)
        found.append((blame, "the boundary wall's top is reachable: ground -> " + " -> ".join(c["part"] for c in chain)))
    return found
