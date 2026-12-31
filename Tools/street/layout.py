"""Laying out a map with the kit's models: lines from west to east along a road, and what stands along them (pavements,
fences, walls, tape, wires). Used by Tools/street_bigger.py.
"""
import math

from .kit import group, place, recipe

ROAD = -0.12                    # the street lies a kerb's height under the yards
PAVEMENT = 2.2


# ------------------------------------------------------------------------------------------------ lines

def way(a, b):
    size = math.hypot(b[0] - a[0], b[1] - a[1])
    return (b[0] - a[0]) / size, (b[1] - a[1]) / size


def yaw_of(a, b):
    return math.degrees(math.atan2(b[1] - a[1], b[0] - a[0]))


def aside(line, by):
    """The line moved to its left by this much (metres)."""
    moved = []
    for i, p in enumerate(line):
        a, b = line[max(i - 1, 0)], line[min(i + 1, len(line) - 1)]
        if 0 < i < len(line) - 1:
            d0, d1 = way(a, p), way(p, b)
            n = (-(d0[1] + d1[1]), d0[0] + d1[0])
            size = math.hypot(*n)
            n = (n[0] / size, n[1] / size)
            much = by / (n[0] * -d0[1] + n[1] * d0[0])
        else:
            d = way(a, b) if i == 0 else way(a, p)
            n, much = (-d[1], d[0]), by
        moved.append((p[0] + n[0] * much, p[1] + n[1] * much))
    return moved


def at(line, x):
    """The point of a west-to-east line at this x."""
    for a, b in zip(line, line[1:]):
        if x <= b[0] or b is line[-1]:
            return x, a[1] + (b[1] - a[1]) * (x - a[0]) / (b[0] - a[0])


def slope_at(line, x):
    """Which way a west-to-east line runs at this x (degrees)."""
    for a, b in zip(line, line[1:]):
        if x <= b[0] or b is line[-1]:
            return yaw_of(a, b)


def part(line, x0, x1):
    """The line's stretch between two x."""
    return [at(line, x0)] + [p for p in line if x0 < p[0] < x1] + [at(line, x1)]


def strip(points, wide):
    """The outline of a path of this width along the points."""
    left, right = [], []
    for i, p in enumerate(points):
        a, b = points[max(i - 1, 0)], points[min(i + 1, len(points) - 1)]
        d = way(a, b)
        left.append((p[0] - d[1] * wide / 2, p[1] + d[0] * wide / 2))
        right.append((p[0] + d[1] * wide / 2, p[1] - d[0] * wide / 2))
    return left + right[::-1]


# ------------------------------------------------------------------------------------------------ one-off pieces

def one(name, build, z=0.0, **more):
    """A model that stands on the map once, in the map's own coordinates."""
    recipe(name, build)
    return place(name, z=z, alone=True, **more)


def patch(look, points, z):
    def build(m):
        m.floor(look, points, z)
    return build


def patches(look, outlines, z):
    """Several pieces of the same ground in one thing."""
    def build(m):
        for points in outlines:
            m.floor(look, points, z)
    return build


def mark(look, long, wide=None):
    """A picture lying on the ground."""
    def build(m):
        a, b = long / 2, (wide or long) / 2
        m.add(look, [(-a, -b, 0), (a, -b, 0), (a, b, 0), (-a, b, 0)], [(0, 1, 2, 3)], [[(0, 0), (1, 0), (1, 1), (0, 1)]])
    return build


def pavement(line, side):
    def build(m):
        far = aside(line, side * PAVEMENT)
        for a, b, c, d in zip(line, line[1:], far, far[1:]):
            yaw, long = yaw_of(a, b), math.hypot(b[0] - a[0], b[1] - a[1])
            with m.at(*a, 0.0, yaw=yaw):
                turn = math.radians(-yaw)
                across = [((p[0] - a[0]) * math.cos(turn) - (p[1] - a[1]) * math.sin(turn), (p[0] - a[0]) * math.sin(turn) + (p[1] - a[1]) * math.cos(turn)) for p in (c, d)]
                m.floor("@street_Paving/2.4", [(0.0, 0.0), (long, 0.0), across[1], across[0]], 0.015)
                m.box("kerb", 0.0, 0.0, ROAD - 0.05, long, side * 0.17, 0.03, "xX")
    return build


def road_marks(north, south, crossings, stripes=13):
    """The line in the middle, broken where wrecks lie, and the zebra crossings at these x."""
    def build(m):
        middle = [((a[0] + b[0]) / 2, (a[1] + b[1]) / 2) for a, b in zip(north, south)]
        z = ROAD + 0.012
        for a, b in zip(middle, middle[1:]):
            long = math.hypot(b[0] - a[0], b[1] - a[1])
            with m.at(*a, 0.0, yaw=yaw_of(a, b)):
                for n in range(int(long / 5.0)):
                    x = 1.0 + n * 5.0
                    m.floor("road_white", [(x, -0.07), (x + 2.6, -0.07), (x + 2.6, 0.07), (x, 0.07)], z)
        for x in crossings:
            with m.at(*at(middle, x), 0.0, yaw=slope_at(middle, x)):
                for n in range(stripes):
                    y = (n - (stripes - 1) / 2) * 1.1
                    m.floor("road_white", [(-1.6, y - 0.28), (1.6, y - 0.28), (1.6, y + 0.28), (-1.6, y + 0.28)], z + 0.002)
    return build


def tape(posts, high=0.92):
    """Red and white tape from post to post (one runs through it)."""
    def build(m):
        for a, b in zip(posts, posts[1:]):
            n = 8
            line = [(a[0] + (b[0] - a[0]) * k / n, a[1] + (b[1] - a[1]) * k / n, ROAD + high - 0.09 * math.sin(math.pi * k / n)) for k in range(n + 1)]
            for k in range(n):
                p, q = line[k], line[k + 1]
                m.leaf("~tape_red" if k % 2 else "~white", [(p[0], p[1], p[2]), (q[0], q[1], q[2]), (q[0], q[1], q[2] + 0.08), (p[0], p[1], p[2] + 0.08)])
    return build


def wires(posts, high=7.03):
    """Four wires from pole to pole."""
    def build(m):
        for k, (a, b) in enumerate(zip(posts, posts[1:])):
            for side in (-0.7, -0.25, 0.25, 0.7):
                ends = []
                for p, i in ((a, k), (b, k + 1)):
                    turn = math.radians(yaw_of(posts[max(i - 1, 0)], posts[min(i + 1, len(posts) - 1)]) + 90)
                    ends.append((p[0] + math.cos(turn) * side, p[1] + math.sin(turn) * side))
                n = 7
                line = [(ends[0][0] + (ends[1][0] - ends[0][0]) * t / n, ends[0][1] + (ends[1][1] - ends[0][1]) * t / n, high - 1.0 * math.sin(math.pi * t / n)) for t in range(n + 1)]
                m.tube("~black", line, 0.012, 3)
    return build


# ------------------------------------------------------------------------------------------------ fences and walls

def fence(line, kinds, back=False):
    """Fence pieces along a line from west to east, pickets to its right (the street, seen from the north); back: to
    its left. kinds: (up to this x, model), or one model."""
    kinds = [(math.inf, kinds)] if isinstance(kinds, str) else kinds
    points = line[::-1] if back else line
    for a, b in zip(points, points[1:]):
        long = math.hypot(b[0] - a[0], b[1] - a[1])
        if long < 0.3:
            continue
        n = math.ceil(long / 2.0 - 0.02)
        go = way(a, b)
        for k in range(n):
            x, y = a[0] + go[0] * long * k / n, a[1] + go[1] * long * k / n
            kind = next(model for to, model in kinds if x <= to)
            place(kind, x, y, 0.0, yaw_of(a, b))
    place("Fence_Post", *points[-1], 0.0, yaw_of(points[-2], points[-1]))


def panels(model, start, end, long=3.0):
    """Wall panels from start to end, their faces to the right of that way."""
    size = math.hypot(end[0] - start[0], end[1] - start[1])
    n = math.ceil(size / long - 0.01)
    go = way(start, end)
    for k in range(n):
        place(model, start[0] + go[0] * size * k / n, start[1] + go[1] * size * k / n, 0.0, yaw_of(start, end))


def block(name, outline, low=-1.0, high=14.0):
    """An invisible wall, for people only (ModelMap.cs): upright walls along this outline (anticlockwise), without a
    top the bots could take for a floor."""
    if sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(outline, outline[1:] + outline[:1])) < 0:
        outline = outline[::-1]

    def build(m):
        for (x0, y0), (x1, y1) in zip(outline, outline[1:] + outline[:1]):
            m.add("tape_red", [(x0, y0, low), (x1, y1, low), (x1, y1, high), (x0, y0, high)], [(0, 1, 2, 3)])
    with group("Invisible walls"):
        one(name, build).display_type = "WIRE"      # in Blender they do not hide the map


# ------------------------------------------------------------------------------------------------ where a point lies

def inside(outline, x, y):
    found = False
    for (x0, y0), (x1, y1) in zip(outline, outline[1:] + outline[:1]):
        if (y0 > y) != (y1 > y) and x < x0 + (x1 - x0) * (y - y0) / (y1 - y0):
            found = not found
    return found


def corners(x, y, yaw, x0, y0, x1, y1):
    """The outline on the map of a rectangle given in a frame's own coordinates."""
    c, s = math.cos(math.radians(yaw)), math.sin(math.radians(yaw))
    return [(x + px * c - py * s, y + px * s + py * c) for px, py in ((x0, y0), (x1, y0), (x1, y1), (x0, y1))]


__all__ = ["ROAD", "PAVEMENT", "way", "yaw_of", "aside", "at", "slope_at", "part", "strip", "one", "patch", "patches", "mark", "pavement", "road_marks",
           "tape", "wires", "fence", "panels", "block", "inside", "corners"]
