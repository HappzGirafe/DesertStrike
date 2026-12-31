"""What the bigger Street (Tools/street_bigger.py, 1.22.18) has behind its houses: the barn with a hay loft one climbs to over
the bales, a tractor and its cart, haystacks, the vegetable garden with a greenhouse, a summer house, an outhouse, hedges,
corn and birches, and the heap's new vehicles (the old kinds in other colours). Fronts are -y at yaw 0, vehicles drive
towards +x. A roof over a place one can go to is a model of its own with "Ceiling" in its name (not on the radar).
"""
import math
import random

from .kit import UP, Vector, recipe
from .nature import _within
from .vehicles import box_truck, bus, car, van

HAY = "@village_Hay/1.3"

# ------------------------------------------------------------------------------------------------ the barn

# From its south-west corner: x along it (the gable ends are west and east), y to the back.
BARN_LONG, BARN_WIDE, BARN_LOW, BARN_FLOOR = 11.0, 8.0, 3.6, 0.05
BARN_WALL = 0.16
BARN_GATE = (2.5, 5.5, 2.45)              # in both gable ends: from, to, how high
BARN_SIDE = (7.2, 8.6)                    # the small door in the south wall
BARN_WINDOWS = [("S", 1.6, 2.8, 1.0, 2.0), ("N", 2.0, 3.2, 1.0, 2.0)]      # openings: side, from, to, bottom, top
LOFT, LOFT_LONG = 2.6, 5.2                # the loft over the western half
HATCH = (3.2, 4.8, 4.5)                   # the loft's hay door in the western gable: from, to, top
STEPS_FROM = 4.9                          # the bales one climbs lie from this y to the northern wall
SLOPE = 0.75


def barn_walls(m):
    out, inside, edge, t = "@village_Barn_Red/2", "@village_Wood_Planks/1.8", "wood_dark", BARN_WALL
    y0, y1, gate = BARN_GATE
    holes = {s: [(a, b, c, d) for w, a, b, c, d in BARN_WINDOWS if w == s] for s in "SN"}
    m.side("x", 0.0, 0.0, BARN_LONG, t, -0.12, BARN_LOW, holes["S"] + [(*BARN_SIDE, BARN_FLOOR, 2.3)], out, inside, edge, (False, False))
    m.side("x", BARN_WIDE - t, 0.0, BARN_LONG, t, -0.12, BARN_LOW, holes["N"], inside, out, edge, (False, False))
    m.side("y", 0.0, 0.0, BARN_WIDE, t, -0.12, BARN_LOW, [(y0, y1, BARN_FLOOR, gate), (HATCH[0], HATCH[1], LOFT, BARN_LOW)], out, inside, edge, (False, False))
    m.side("y", BARN_LONG - t, 0.0, BARN_WIDE, t, -0.12, BARN_LOW, [(y0, y1, BARN_FLOOR, gate)], inside, out, edge, (False, False))
    top = BARN_LOW + BARN_WIDE / 2 * SLOPE - 0.02
    west = [(0.0, BARN_LOW), (HATCH[0], BARN_LOW), (HATCH[0], HATCH[2]), (HATCH[1], HATCH[2]), (HATCH[1], BARN_LOW), (BARN_WIDE, BARN_LOW), (BARN_WIDE / 2, top)]
    with m.at(yaw=90):      # along y, seen from the west (and the east)
        m.prism(out, west, -t, 0.0, edge)
        m.prism(out, [(0.0, BARN_LOW), (BARN_WIDE, BARN_LOW), (BARN_WIDE / 2, top)], -BARN_LONG, -BARN_LONG + t, edge)
        # an air hole with slats in the eastern gable
        m.box("trim", 3.5, -BARN_LONG - 0.03, 4.7, 4.5, -BARN_LONG, 5.5)
        for n in range(5):
            m.box("wood_dark", 3.58, -BARN_LONG - 0.05, 4.78 + n * 0.14, 4.42, -BARN_LONG - 0.03, 4.87 + n * 0.14)
    # white boards: the corners and round the openings
    for x0, x1 in ((-0.03, 0.12), (BARN_LONG - 0.12, BARN_LONG + 0.03)):
        m.box("trim", x0, -0.03, -0.12, x1, 0.0, BARN_LOW, "Y")
        m.box("trim", x0, BARN_WIDE, -0.12, x1, BARN_WIDE + 0.03, BARN_LOW, "y")
    a, b = BARN_SIDE
    for x0, x1, z0, z1 in ((a - 0.12, a, -0.1, 2.42), (b, b + 0.12, -0.1, 2.42), (a, b, 2.3, 2.42)):
        m.box("trim", x0, -0.03, z0, x1, 0.0, z1, "Y")
    for side, a, b, c, d in BARN_WINDOWS:
        y0w, y1w, hidden = (-0.03, 0.0, "Y") if side == "S" else (BARN_WIDE, BARN_WIDE + 0.03, "y")
        for x0, x1, z0, z1 in ((a - 0.1, a, c - 0.1, d + 0.1), (b, b + 0.1, c - 0.1, d + 0.1), (a, b, d, d + 0.1), (a, b, c - 0.1, c)):
            m.box("trim", x0, y0w, z0, x1, y1w, z1, hidden)
    for end, way in ((0.0, -1), (BARN_LONG, 1)):
        low, high = min(end, end + way * 0.03), max(end, end + way * 0.03)
        hidden = "X" if way < 0 else "x"
        for a, b, c, d in ((y0 - 0.12, y0, -0.1, gate + 0.12), (y1, y1 + 0.12, -0.1, gate + 0.12), (y0, y1, gate, gate + 0.12)):
            m.box("trim", low, a, c, high, b, d, hidden)
        m.box("trim", low, -0.03, -0.12, high, 0.12, BARN_LOW, hidden)
        m.box("trim", low, BARN_WIDE - 0.12, -0.12, high, BARN_WIDE + 0.03, BARN_LOW, hidden)
        # the gate's two leaves, wide open against the wall
        for a, b in ((y0 - 1.66, y0 - 0.14), (y1 + 0.14, y1 + 1.66)):
            _leaf(m, end, way, a, b, 0.04, gate - 0.06)
    for a, b in ((HATCH[0] - 0.86, HATCH[0] - 0.04), (HATCH[1] + 0.04, HATCH[1] + 0.86)):
        _leaf(m, 0.0, -1, a, b, LOFT + 0.05, 4.05)
    m.beam("wood_dark", (0.3, 4.0, HATCH[2] + 0.9), (-0.9, 4.0, HATCH[2] + 0.9), 0.12, 0.14)      # the beam to pull the bales up
    m.tube("~sand", [(-0.75, 4.0, HATCH[2] + 0.84), (-0.75, 4.0, HATCH[2] - 0.2)], 0.012, 4)


def _leaf(m, end, way, a, b, z0, z1):
    """A leaf of boards lying against a gable's outside, a white frame and a cross on it."""
    near, far = end + way * 0.035, end + way * 0.075
    front = end + way * 0.095
    m.box("@village_Barn_Red/1.6", near, a, z0, far, b, z1)
    for y0, y1, c, d in ((a, a + 0.1, z0, z1), (b - 0.1, b, z0, z1), (a, b, z0, z0 + 0.1), (a, b, z1 - 0.1, z1)):
        m.box("trim", far, y0, c, front, y1, d, "x" if way > 0 else "X")
    for c, d in ((z0 + 0.05, z1 - 0.05), (z1 - 0.05, z0 + 0.05)):
        m.beam("trim", ((far + front) / 2, a + 0.05, c), ((far + front) / 2, b - 0.05, d), 0.09, abs(front - far) * 0.8, up=(1, 0, 0))


def barn_roof(m):
    tiles, under, t, over = "@village_Roof_Slate/2.2", "wood_dark", 0.12, 0.45
    eaves = BARN_LOW + t * math.sqrt(1 + SLOPE * SLOPE)
    low, ridge, middle = eaves - over * SLOPE, eaves + BARN_WIDE / 2 * SLOPE, BARN_WIDE / 2
    x0, x1 = -over, BARN_LONG + over
    m.slab(tiles, (x0, -over, low), (x1, -over, low), (x1, middle, ridge), (x0, middle, ridge), t, under)
    m.slab(tiles, (x1, BARN_WIDE + over, low), (x0, BARN_WIDE + over, low), (x0, middle, ridge), (x1, middle, ridge), t, under)
    m.cylinder("slate", (x0, middle, ridge - 0.02), (1, 0, 0), 0.12, x1 - x0, sides=6)
    for x in (x0, x1):
        for y in (-over, BARN_WIDE + over):
            m.beam("trim", (x, y, low - 0.09), (x, middle, ridge - 0.09), 0.05, 0.22)
    for n in range(5):      # rafters
        x = 1.0 + n * 2.25
        for y in (0.1, BARN_WIDE - 0.1):
            m.beam("wood_dark", (x, y, BARN_LOW + 0.0), (x, middle, BARN_LOW + (middle - 0.1) * SLOPE), 0.09, 0.14)


def barn_floor(m):
    a, b = BARN_LONG - 0.05, BARN_WIDE - 0.05
    m.floor("@village_Ground_Dirt/2.5", [(0.05, 0.05), (a, 0.05), (a, b), (0.05, b)], BARN_FLOOR, 0.2, "soil")
    dice = random.Random(4)
    for x, y, r in ((2.0, 6.3, 1.3), (3.4, 1.6, 1.1), (9.6, 1.5, 1.2), (6.3, 3.9, 1.0)):     # straw
        m.floor(HAY, [(x + math.cos(k * math.pi / 5) * r * dice.uniform(0.7, 1.1), y + math.sin(k * math.pi / 5) * r * dice.uniform(0.7, 1.1)) for k in range(10)], BARN_FLOOR + 0.012)


def barn_loft(m):
    t = BARN_WALL
    m.box("@village_Wood_Planks/1.6", t, t, LOFT - 0.1, LOFT_LONG, BARN_WIDE - t, LOFT)
    for x in (1.35, 2.65, 3.95, LOFT_LONG - 0.08):
        m.box("wood_dark", x - 0.06, t, LOFT - 0.26, x + 0.06, BARN_WIDE - t, LOFT - 0.1, "tyY")
    for x in (2.65, LOFT_LONG - 0.08):
        for y in (2.15, 5.85):
            m.box("wood_dark", x - 0.08, y - 0.08, BARN_FLOOR, x + 0.08, y + 0.08, LOFT - 0.26, "tb")
            for s in (-1, 1):
                m.beam("wood_dark", (x, y, LOFT - 0.85), (x, y + s * 0.6, LOFT - 0.28), 0.09, 0.09)
    # the rail, as far as the bales
    for n in range(5):
        y = t + 0.06 + n * (STEPS_FROM - 0.12 - t) / 4
        m.box("wood_light", LOFT_LONG - 0.1, y - 0.04, LOFT, LOFT_LONG - 0.02, y + 0.04, LOFT + 0.95, "b")
    for z in (0.42, 0.85):
        m.box("wood_light", LOFT_LONG - 0.12, t, LOFT + z, LOFT_LONG - 0.09, STEPS_FROM, LOFT + z + 0.12)


def barn_steps(m):
    """Bales piled up like stairs along the northern wall; the last is as high as the loft."""
    n, back = 7, BARN_WIDE - BARN_WALL - 0.02
    go, rise = (10.0 - LOFT_LONG) / n, (LOFT - BARN_FLOOR) / n
    dice = random.Random(7)
    for k in range(n):
        x0, x1, z = 10.0 - (k + 1) * go, 10.0 - k * go, BARN_FLOOR + (k + 1) * rise
        cut = STEPS_FROM + (1.45 if k % 2 else 1.0)
        for y0, y1 in ((STEPS_FROM, cut), (cut, cut + 1.0), (cut + 1.0, back)):
            m.box(HAY, x0, y0 + 0.008, BARN_FLOOR, x1 + dice.uniform(-0.02, 0.02), y1 - 0.008, z, "b")
            for y in (y0 + 0.24, y1 - 0.26):
                m.box("wood_pale", x0 + 0.02, y, z - rise, x1 + 0.026, y + 0.02, z + 0.006, "bx")


def _bale(m, x, y, z, yaw=0.0, long=1.1, wide=0.55, high=0.5):
    with m.at(x, y, z, yaw):
        m.box(HAY, -long / 2, -wide / 2, 0.0, long / 2, wide / 2, high)
        for a in (-0.27, 0.25):
            m.box("wood_pale", a, -wide / 2 - 0.006, 0.0, a + 0.02, wide / 2 + 0.006, high + 0.006, "bxX")


def hay_stack(m, along=2, across=2, layers=2, seed=1):
    """Bales in a pile, each layer lying across the one below."""
    dice = random.Random(seed)
    long, deep = along * 1.1, across * 0.55
    for layer in range(layers):
        turned = layer % 2 and abs(round(deep / 1.1) * 1.1 - deep) < 0.01
        nx, ny, yaw = (along * 2, across // 2, 90) if turned else (along, across, 0)
        for i in range(nx):
            for k in range(ny):
                _bale(m, (i + 0.5) / nx * long - long / 2 + dice.uniform(-0.02, 0.02), (k + 0.5) / ny * deep - deep / 2 + dice.uniform(-0.02, 0.02), layer * 0.5, yaw + dice.uniform(-2, 2))


def hay_round(m, r=0.72, long=1.25):
    """A round bale lying on its side."""
    m.cylinder(HAY, (-long / 2, 0, r - 0.03), (1, 0, 0), r, long, sides=14)
    for x in (-0.4, -0.13, 0.14, 0.41):
        m.cylinder("wood_pale", (x, 0, r - 0.03), (1, 0, 0), r + 0.006, 0.02, sides=14, caps=(False, False))


def haystack(m, seed=3):
    """Loose hay heaped round a pole, higher than a person."""
    dice = random.Random(seed)
    rings, sides = [], 11
    for r, z in ((1.25, -0.03), (1.5, 0.45), (1.32, 1.15), (0.85, 1.85), (0.3, 2.3)):
        rings.append([Vector((math.cos(2 * math.pi * k / sides) * r * dice.uniform(0.93, 1.07), math.sin(2 * math.pi * k / sides) * r * dice.uniform(0.93, 1.07), z + dice.uniform(-0.04, 0.04))) for k in range(sides)])
    for low, high in zip(rings, rings[1:]):
        for k in range(sides):
            n = (k + 1) % sides
            m.add(HAY, [low[k], low[n], high[n], high[k]], [(0, 1, 2), (0, 2, 3)])
    m.add(HAY, rings[-1], [tuple(range(sides))])
    m.tube("wood_dark", [(0, 0, 2.2), (0.04, 0.02, 2.95)], 0.04, 5)


# ------------------------------------------------------------------------------------------------ the tractor and its cart

def _farm_wheel(m, x, y, r, side, width, sides=16, lugs=0):
    m.cylinder("tyre", (x, y - side * width, r), (0, side, 0), r, width, sides=sides)
    m.cylinder("flower_yellow", (x, y - side * 0.03, r), (0, side, 0), r * 0.56, 0.05, sides=10, top=r * 0.46, caps=(False, True))
    m.disc("rim_dark", (x, y + side * 0.022, r), (0, side, 0), r * 0.17, 6)
    for k in range(lugs):
        with m.at(x, y - side * width / 2, r, pitch=k * 360 / lugs):
            m.box("tyre", -0.05, -width / 2, r - 0.02, 0.05, width / 2, r + 0.04, "b")


def tractor(m, paint="car_blue"):
    """A blue tractor as every village has one, 3.9 m long."""
    body = "*" + paint
    for s in (-1, 1):
        _farm_wheel(m, -0.95, s * 1.0, 0.78, s, 0.4, 16, 16)
        _farm_wheel(m, 1.45, s * 0.82, 0.42, s, 0.22, 13)
        # mudguards
        m.hull(body, [(x, s * y, z) for y in (0.55, 1.02) for x, z in ((-1.78, 1.3), (-1.45, 1.6), (-0.5, 1.66), (-0.16, 1.4), (-1.42, 1.54), (-0.52, 1.6))])
        m.box("*taillight", -1.72, s * 0.72, 1.36, -1.68, s * 0.94, 1.46)
        m.beam("dark", (1.45, 0.0, 0.42), (1.45, s * 0.62, 0.42), 0.14, 0.12)
        m.box("*headlight", 1.98, s * 0.27, 1.12, 2.02, s * 0.1, 1.27)
    m.box("dark", -1.35, -0.26, 0.5, 1.7, 0.26, 0.86)
    m.beam("dark", (-0.95, -0.62, 0.78), (-0.95, 0.62, 0.78), 0.3, 0.3)
    m.hull(body, [(x, y, z) for x, z, w in ((0.3, 0.86, 0.34), (1.9, 0.8, 0.31), (0.3, 1.5, 0.3), (1.8, 1.42, 0.27), (1.98, 1.3, 0.27)) for y in (-w, w)])
    m.box("black", 1.94, -0.24, 0.82, 2.0, 0.24, 1.1)
    for s in (-1, 1):
        for n in range(3):
            m.box("dark", 0.62 + n * 0.4, s * 0.3, 1.0, 0.9 + n * 0.4, s * 0.335, 1.28)
    m.cylinder("dark", (1.05, 0.17, 1.42), (0, 0, 1), 0.035, 0.95, sides=7)
    m.cylinder("dark", (1.05, 0.17, 1.6), (0, 0, 1), 0.06, 0.45, sides=7)
    # the cab: floor, posts, roof, glass all round, a seat and the wheel
    m.box("dark", -1.4, -0.55, 0.9, 0.32, 0.55, 1.0)
    for x, y in ((0.3, 0.56), (0.3, -0.56), (-0.45, 0.62), (-0.45, -0.62), (-1.38, 0.62), (-1.38, -0.62)):
        m.box(body, x - 0.035, y - 0.035, 1.0, x + 0.035, y + 0.035, 2.55)
    m.hull(body, [(x, y, z) for x, y, z in ((-1.5, -0.72, 2.55), (-1.5, 0.72, 2.55), (0.44, -0.66, 2.55), (0.44, 0.66, 2.55), (-1.4, -0.6, 2.7), (-1.4, 0.6, 2.7), (0.3, -0.55, 2.7), (0.3, 0.55, 2.7))])
    m.box("#glass", 0.31, -0.52, 1.52, 0.325, 0.52, 2.52)
    m.box("#glass", -1.4, -0.58, 1.6, -1.385, 0.58, 2.52)
    for s in (-1, 1):
        m.box("#glass", -0.41, s * 0.6, 1.1, 0.26, s * 0.585, 2.52)
        m.box("#glass", -1.34, s * 0.63, 1.68, -0.49, s * 0.615, 2.52)
    m.block("seat", -0.85, 0, 1.0, 0.46, 0.48, 0.42)
    m.block("seat", -1.1, 0, 1.4, 0.1, 0.46, 0.5, pitch=-8)
    with m.at(-0.2, 0, 1.55, pitch=-55):
        m.cylinder("black", (0, 0, 0), (0, 0, 1), 0.2, 0.03, sides=10)
    m.beam("black", (0.15, 0, 1.1), (-0.19, 0, 1.56), 0.05, 0.05)
    m.beam("steel", (-1.3, 0, 0.55), (-1.85, 0, 0.52), 0.1, 0.06)


def cart_hay(m):
    """The tractor's cart, piled with hay; its hitch at x = 0."""
    for s in (-1, 1):
        m.beam("rust", (0.0, 0, 0.52), (-1.15, s * 0.45, 0.66), 0.07, 0.07)
        for x in (-1.85, -4.15):
            _farm_wheel(m, x, s * 0.98, 0.4, s, 0.22, 13)
        m.box("@village_Wood_Planks/1.2", -1.05, s * 1.05, 0.82, -4.95, s * 1.1, 1.38)
        for x in (-1.1, -3.0, -4.9):
            m.box("rust", x - 0.04, s * 1.1, 0.72, x + 0.04, s * 1.13, 1.42)
        m.box("*taillight", -5.0, s * 1.02, 0.68, -4.96, s * 0.8, 0.78)
    for x in (-1.85, -4.15):
        m.beam("dark", (x, -0.85, 0.4), (x, 0.85, 0.4), 0.1, 0.1)
        m.box("dark", x - 0.1, -0.5, 0.4, x + 0.1, 0.5, 0.74)
    m.box("wood_dark", -1.05, -1.1, 0.72, -4.95, 1.1, 0.84)
    for x in (-1.05, -4.95):
        m.box("@village_Wood_Planks/1.2", x - 0.025, -1.1, 0.82, x + 0.025, 1.1, 1.38)
    points = [(x, y, 1.34) for x in (-1.12, -4.88) for y in (-1.04, 1.04)] + [(x, y, 1.95) for x in (-0.95, -3.0, -5.05) for y in (-1.24, 1.2)]
    m.hull(HAY, points + [(-1.6, -0.55, 2.42), (-1.7, 0.6, 2.38), (-3.1, -0.6, 2.62), (-3.0, 0.55, 2.58), (-4.4, -0.55, 2.4), (-4.35, 0.6, 2.45)])
    m.beam("wood_light", (-1.75, 0.35, 2.3), (-1.2, 0.75, 3.35), 0.035, 0.035)      # a fork left in it


# ------------------------------------------------------------------------------------------------ the vegetable garden

GREEN_LONG, GREEN_WIDE, GREEN_HIGH = 8.0, 3.8, 2.4


def greenhouse(m):
    """A tunnel of milky film on steel hoops, open at both ends; x along it from 0 to 8, y = 0 its middle."""
    h, top = GREEN_WIDE / 2, GREEN_HIGH
    line = [(-h, -0.05), (-h, 1.25), (-h * 0.7, 2.0), (-h * 0.26, top), (h * 0.26, top), (h * 0.7, 2.0), (h, 1.25), (h, -0.05)]
    for n in range(5):
        x = n * GREEN_LONG / 4
        m.tube("silver", [(min(max(x, 0.03), GREEN_LONG - 0.03), y * 0.985, z - (0.02 if z > 1 else 0.0)) for y, z in line], 0.028, 5)
    for (y0, z0), (y1, z1) in zip(line, line[1:]):
        m.slab("#film", (0, y0, z0), (GREEN_LONG, y0, z0), (GREEN_LONG, y1, z1), (0, y1, z1), 0.015)
    for x in (0.0, GREEN_LONG):       # the ends: film beside the way in and over it
        for s in (-1, 1):
            m.leaf("#film", [(x, s * h, 0.0), (x, s * 0.75, 0.0), (x, s * 0.75, 2.08), (x, s * h * 0.7, 2.0), (x, s * h, 1.25)][::s])
            m.box("wood_light", x - 0.035, s * 0.75, -0.05, x + 0.035, s * 0.82, 2.1)
        m.leaf("#film", [(x, -0.75, 2.1), (x, 0.75, 2.1), (x, h * 0.26, top), (x, -h * 0.26, top)])
        m.box("wood_light", x - 0.035, -0.82, 2.08, x + 0.035, 0.82, 2.15)


def _bed(m, long, wide, high=0.18):
    h, w = long / 2, wide / 2
    for s in (-1, 1):
        m.box("wood_grey", -h, s * w, -0.05, h, s * (w - 0.04), high)
        m.box("wood_grey", s * h, -w + 0.04, -0.05, s * (h - 0.04), w - 0.04, high)
    m.floor("@village_Ground_Dirt/1.7", [(-h + 0.04, -w + 0.04), (h - 0.04, -w + 0.04), (h - 0.04, w - 0.04), (-h + 0.04, w - 0.04)], high - 0.05)


def bed(m, crop="cabbage", long=3.0, wide=1.0, seed=1):
    """A vegetable bed between boards."""
    dice = random.Random(seed)
    _bed(m, long, wide)
    z = 0.12
    if crop == "cabbage":
        for i in range(6):
            for k in range(2):
                x, y = (i + 0.5) / 6 * long - long / 2, (k + 0.5) / 2 * wide - wide / 2
                m.ball("~apple_green", (x, y, z + 0.11), 0.12, 1, (1, 1, 0.9), 0.06, i * 2 + k)
                for n in range(4):
                    a = n * math.pi / 2 + dice.uniform(0, 1.2)
                    c, s = math.cos(a), math.sin(a)
                    m.leaf("~leaf", [(x + c * 0.07, y + s * 0.07, z + 0.03), (x + c * 0.17 - s * 0.1, y + s * 0.17 + c * 0.1, z + 0.1), (x + c * 0.27, y + s * 0.27, z + 0.13), (x + c * 0.17 + s * 0.1, y + s * 0.17 - c * 0.1, z + 0.1)])
    elif crop == "carrots":
        for i in range(12):
            for k in range(3):
                x, y = (i + 0.5) / 12 * long - long / 2 + dice.uniform(-0.03, 0.03), (k + 0.5) / 3 * wide - wide / 2
                m.cylinder("~cone", (x, y, z), (0, 0, 1), 0.025, 0.04, sides=5, caps=(False, True))
                for n in range(3):
                    a = dice.uniform(0, 2 * math.pi)
                    c, s = math.cos(a), math.sin(a)
                    m.leaf("~leaf", [(x - s * 0.03, y + c * 0.03, z + 0.03), (x + s * 0.03, y - c * 0.03, z + 0.03), (x + c * 0.13, y + s * 0.13, z + dice.uniform(0.24, 0.34))])
    else:       # pumpkins
        for i, (x, y, r) in enumerate(((-1.1, 0.1, 0.24), (-0.35, -0.18, 0.2), (0.4, 0.16, 0.27), (1.12, -0.1, 0.22))):
            m.ball("cone", (x, y, z + r * 0.7), r, 2, (1, 1, 0.78), 0.03, i)
            m.tube("~leaf_dark", [(x, y, z + r * 1.4), (x + 0.04, y + 0.02, z + r * 1.4 + 0.1)], 0.02, 4)
        for n in range(12):
            x, y, a = dice.uniform(-long / 2 + 0.2, long / 2 - 0.2), dice.uniform(-0.38, 0.38), dice.uniform(0, 6.3)
            c, s, r, h = math.cos(a), math.sin(a), dice.uniform(0.12, 0.2), z + dice.uniform(0.12, 0.26)
            m.leaf("~leaf", [(x - c * r, y - s * r, h - 0.03), (x + s * r, y - c * r, h), (x + c * r, y + s * r, h + 0.03), (x - s * r, y + c * r, h)])


def tomatoes(m, long=2.4, seed=2):
    """Tomatoes on their stakes, 1.6 m high."""
    dice = random.Random(seed)
    for n in range(5):
        x = (n + 0.5) / 5 * long - long / 2
        m.box("~wood_pale", x - 0.015, -0.015, 0.0, x + 0.015, 0.015, 1.72, "b")
        for z, r, tall in ((0.5, 0.27, 1.5), (1.15, 0.25, 1.5)):
            centre = Vector((x + dice.uniform(-0.04, 0.04), dice.uniform(-0.05, 0.05), z))
            m.ball("~@village_Tree_Leaves/0.9", centre, r, 1, (1.0, 1.0, tall), 0.16, seed * 20 + n * 2 + int(z))
            for _ in range(3):
                a, h = dice.uniform(0, 2 * math.pi), dice.uniform(-0.7, 0.4)
                w = math.sqrt(1 - h * h) * r
                at = centre + Vector((math.cos(a) * w, math.sin(a) * w, h * r * tall))
                m.ball("~apple" if dice.random() < 0.75 else "~cone", at, 0.055, 1)


def corn(m, many=6, seed=1):
    """A row of corn taller than a man, 2.5 m long."""
    dice = random.Random(seed)
    for n in range(many):
        x, y, high = (n + 0.5) / many * 2.5 - 1.25 + dice.uniform(-0.06, 0.06), dice.uniform(-0.1, 0.1), dice.uniform(1.95, 2.3)
        lean = Vector((dice.uniform(-0.06, 0.06), dice.uniform(-0.06, 0.06), 0))
        m.tube("~leaf_dark", [(x, y, 0), tuple(Vector((x, y, high)) + lean)], [0.028, 0.012], 4)
        for k in range(9):
            at = 0.12 + k / 9 * 0.86
            a, long = dice.uniform(0, 2 * math.pi), dice.uniform(0.55, 0.8)
            r, s = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0)) * 0.065
            c = Vector((x, y, high * at)) + lean * at
            bend = c + r * long * 0.5 + UP * 0.2
            m.leaf("~leaf" if k % 3 else "~grass", [c, bend - s, c + r * long - UP * 0.06, bend + s])
        a = dice.uniform(0, 2 * math.pi)
        c = Vector((x + math.cos(a) * 0.05, y + math.sin(a) * 0.05, high * 0.55))
        m.cylinder("~sunflower", c, (math.cos(a) * 0.4, math.sin(a) * 0.4, 1), 0.035, 0.2, sides=5, top=0.015)
        m.cylinder("~leaf_dry", Vector((x, y, high)) + lean, (0, 0, 1), 0.05, 0.22, sides=4, top=0.0, caps=(False, False))


def outhouse(m):
    """A wooden outhouse, its door open; one can hide in it. Its front is y = 0."""
    planks, inside, t, h, deep = "@village_Wood_Planks/1.4", "wood", 0.05, 0.78, 1.55
    m.side("x", 0.0, -h, h, t, -0.05, 2.32, [(-0.52, 0.52, 0.1, 2.0)], planks, inside, "wood_dark")
    m.side("x", deep - t, -h, h, t, -0.05, 2.08, [], inside, planks, "wood_dark")
    for x, looks in ((-h, (planks, inside)), (h - t, (inside, planks))):
        m.side("y", x, t, deep - t, t, -0.05, 2.08, [], *looks, "wood_dark", (False, False))
        m.hull(planks, [(x, t, 2.08), (x + t, t, 2.08), (x, deep - t, 2.08), (x + t, deep - t, 2.08), (x, t, 2.3), (x + t, t, 2.3)])
    m.box("wood_grey", -h + t, t, 0.0, h - t, deep - t, 0.1, "b")
    m.box("wood_light", -h + t, deep - 0.48, 0.1, h - t, deep - t, 0.52)
    m.cylinder("black", (0, deep - 0.26, 0.5), (0, 0, 1), 0.13, 0.026, sides=10)
    m.slab("@industrial_Metal_Roof/1.8", (-h - 0.15, -0.3, 2.42), (h + 0.15, -0.3, 2.42), (h + 0.15, deep + 0.15, 2.1), (-h - 0.15, deep + 0.15, 2.1), 0.04, "wood_dark")
    with m.at(-0.52, -0.02, 0.1, yaw=-112):       # the door, with a heart cut in it
        m.box(planks, 0.0, -0.02, 0.0, 1.02, 0.02, 1.86)
        for z in (0.3, 1.4):
            m.box("wood_dark", 0.04, 0.02, z, 0.98, 0.045, z + 0.1)
        for y in (-0.024, 0.048):
            heart = [(0.51, y, 1.52), (0.6, y, 1.63), (0.59, y, 1.7), (0.54, y, 1.72), (0.51, y, 1.68), (0.48, y, 1.72), (0.43, y, 1.7), (0.42, y, 1.63)]
            m.add("black", heart, [tuple(range(8)) if y < 0 else tuple(reversed(range(8)))])


# ------------------------------------------------------------------------------------------------ the front garden

def gazebo(m, wide=3.6):
    """A summer house: a floor of boards, a rail with benches along it on three sides, open in front (-y)."""
    h = wide / 2
    m.box("@village_Wood_Planks/1.5", -h, -h, -0.1, h, h, 0.15)
    for x in (-h + 0.07, h - 0.07):
        for y in (-h + 0.07, 0.0, h - 0.07):
            m.box("trim", x - 0.06, y - 0.06, 0.15, x + 0.06, y + 0.06, 2.4)
    for x in (-0.75, 0.75):
        m.box("trim", x - 0.05, -h + 0.02, 0.15, x + 0.05, -h + 0.12, 2.4)
    for x0, y0, x1, y1 in ((-h, -h + 0.05, -h + 0.05, h), (h - 0.05, -h + 0.05, h, h), (-h, h - 0.05, h, h), (-h, -h, -0.75, -h + 0.05), (0.75, -h, h, -h + 0.05)):
        m.box("trim_green", x0, y0, 0.24, x1, y1, 0.82)
        m.box("trim", x0 - 0.02, y0 - 0.02, 0.9, x1 + 0.02, y1 + 0.02, 0.96)
    for x0, y0, x1, y1 in ((-h + 0.05, -h + 0.3, -h + 0.45, h - 0.05), (h - 0.45, -h + 0.3, h - 0.05, h - 0.05), (-h + 0.45, h - 0.45, h - 0.45, h - 0.05)):
        m.box("wood_light", x0, y0, 0.55, x1, y1, 0.6)
    for x, y in ((-h + 0.4, -h + 0.4), (-h + 0.4, h - 0.4), (h - 0.4, -h + 0.4), (h - 0.4, h - 0.4)):
        m.box("wood", x - 0.04, y - 0.04, 0.15, x + 0.04, y + 0.04, 0.55)
    m.box("trim", -h, -h, 2.3, h, -h + 0.1, 2.42)
    m.box("trim", -h, h - 0.1, 2.3, h, h, 2.42)
    for x in (-h, h - 0.1):
        m.box("trim", x, -h + 0.1, 2.3, x + 0.1, h - 0.1, 2.42)


def gazebo_roof(m, wide=3.6):
    r, low, high = wide / 2 + 0.4, 2.36, 3.5
    c = [(-r, -r, low), (r, -r, low), (r, r, low), (-r, r, low)]
    for a, b in zip(c, c[1:] + c[:1]):
        m.add("@village_Roof_Brown/1.8", [a, b, (0, 0, high)], [(0, 1, 2)])
        m.add("wood_light", [(a[0], a[1], low - 0.06), (b[0], b[1], low - 0.06), (0, 0, high - 0.08)], [(2, 1, 0)])
        m.add("trim", [(a[0], a[1], low - 0.06), (b[0], b[1], low - 0.06), b, a], [(0, 1, 2, 3)])
    m.lathe("trim_green", [(0.1, high - 0.1), (0.05, high + 0.1), (0.1, high + 0.22), (0.0, high + 0.4)], 8)


def grill(m):
    """A grill (a mangal) with skewers on it."""
    for x in (-0.36, 0.36):
        for y in (-0.13, 0.13):
            m.box("dark", x - 0.015, y - 0.015, 0.0, x + 0.015, y + 0.015, 0.75)
    m.box("dark", -0.42, -0.17, 0.62, 0.42, 0.17, 0.66)
    for s in (-1, 1):
        m.box("dark", -0.42, s * 0.17, 0.66, 0.42, s * 0.155, 0.82)
        m.box("dark", s * 0.42, -0.155, 0.66, s * 0.405, 0.155, 0.82)
    m.box("burnt", -0.4, -0.15, 0.66, 0.4, 0.15, 0.72, "b")
    for n in range(5):
        x = -0.3 + n * 0.15
        m.box("silver", x - 0.004, -0.36, 0.825, x + 0.004, 0.24, 0.833)
        for k in range(4):
            m.block("wood_red" if k % 2 else "tape_red", x, -0.11 + k * 0.07, 0.8, 0.05, 0.055, 0.05, yaw=k * 17)


def hedge(m, long=2.0, high=1.3, wide=0.75, seed=1):
    """A clipped hedge; whoever crouches behind it is not seen."""
    dice = random.Random(seed)
    h, w = long / 2, wide / 2
    points = [(x * h, y * w, 0.0) for x in (-1, 1) for y in (-1, 1)]
    for x in (-1, -0.4, 0.3, 1):
        for y, z in ((-w, high - 0.12), (w, high - 0.12), (-w + 0.12, high), (w - 0.12, high)):
            points.append((x * h, y + dice.uniform(-0.03, 0.03), z + dice.uniform(-0.03, 0.03)))
    m.hull("~@village_Tree_Leaves/1.5", points)


def flower_bed(m, r=1.05):
    """A round bed in a ring of whitewashed bricks."""
    m.lathe("soil", [(r - 0.08, -0.02), (r - 0.12, 0.1), (r * 0.5, 0.19), (0.0, 0.22)], 12)
    for k in range(16):
        a = 2 * math.pi * k / 16
        m.block("whitewash", math.cos(a) * r, math.sin(a) * r, -0.06, 0.1, 0.24, 0.24, math.degrees(a), pitch=-24)


def birch(m, high=8.4, seed=3):
    dice = random.Random(seed)
    top = Vector((0.18, 0.1, high * 0.8))
    m.tube("whitewash", [(0, 0, -0.1), (0.03, 0.02, high * 0.3), (0.1, 0.05, high * 0.55), tuple(top)], [0.15, 0.115, 0.08, 0.035], 7)
    for n in range(13):
        z, a = dice.uniform(0.15, high * 0.5), dice.uniform(0, 2 * math.pi)
        r = 0.15 - 0.05 * z / (high * 0.4)
        m.block("black", 0.1 * z / (high * 0.55) + math.cos(a) * r, 0.05 * z / (high * 0.55) + math.sin(a) * r, z, 0.02, 0.1, 0.035, math.degrees(a))
    m.lathe("burnt", [(0.19, -0.05), (0.17, 0.12), (0.15, 0.16)], 7)
    crown = [(Vector((0.1, 0.05, high * 0.86)), 0.95)]
    for k in range(5):
        a = 2 * math.pi * k / 5 + 0.4
        crown.append((Vector((math.cos(a) * 0.95, math.sin(a) * 0.95, high * dice.uniform(0.54, 0.68))), dice.uniform(0.85, 1.0)))
        m.tube("whitewash", [(0.08, 0.05, high * 0.42 + k * 0.12), tuple(crown[-1][0] + UP * 0.2)], [0.035, 0.015], 4)
    for n, (spot, r) in enumerate(crown):
        m.ball("~@village_Tree_Leaves/1.3", spot, r, 2, (1.0, 1.0, 1.5), 0.1, seed * 40 + n, _within(crown[:n] + crown[n + 1:], 1.5))


def stump(m):
    """A chopping block with an axe in it and split wood round it."""
    m.cylinder("bark", (0, 0, -0.05), (0, 0, 1), 0.34, 0.55, sides=10, top=0.3, caps=(False, False))
    m.disc("wood_pale", (0, 0, 0.5), (0, 0, 1), 0.3, 10)
    m.beam("wood_light", (0.06, 0, 0.56), (0.55, 0.06, 0.86), 0.035, 0.045)
    m.hull("steel", [(0.0, -0.015, 0.47), (0.0, 0.015, 0.47), (0.12, -0.02, 0.63), (0.12, 0.02, 0.63), (0.0, -0.012, 0.64), (0.0, 0.012, 0.64)])
    dice = random.Random(3)
    for n in range(7):
        a, r = n * 0.9, dice.uniform(0.6, 0.95)
        m.block("wood_pale" if n % 2 else "bark", math.cos(a) * r, math.sin(a) * r, 0.0, 0.34, 0.11, 0.1, dice.uniform(0, 180), roll=dice.uniform(-15, 15))


def hen(m, colour="wood_red"):
    """A hen; one walks through it."""
    look = "~" + colour
    m.ball(look, (0, 0, 0.24), 0.13, 1, (1.35, 0.85, 0.95))
    m.hull(look, [(-0.1, -0.05, 0.27), (-0.1, 0.05, 0.27), (-0.27, -0.03, 0.42), (-0.27, 0.03, 0.42), (-0.2, 0.0, 0.24)])
    m.tube(look, [(0.12, 0, 0.28), (0.18, 0, 0.42)], [0.07, 0.045], 5)
    m.cylinder("~flower_yellow", (0.21, 0, 0.41), (1, 0, -0.2), 0.018, 0.05, sides=4, top=0.0)
    m.box("~tape_red", 0.15, -0.008, 0.44, 0.2, 0.008, 0.475)
    for s in (-1, 1):
        m.tube("~flower_yellow", [(0.0, s * 0.05, 0.14), (0.01, s * 0.05, 0.0)], 0.01, 3)


CARS = [
    # name, kind, paint, what happened to it, number plate, seed
    ("Car_Sedan_Green", "sedan", "car_green", ("rear", "sides"), "plate_4", 41),
    ("Car_Sedan_Beige", "sedan", "car_beige", (), "plate_1", 42),
    ("Car_Hatch_Yellow", "hatch", "car_yellow", ("front", "screen"), "plate_2", 43),
    ("Car_Hatch_Blue", "hatch", "car_blue", (), "plate_3", 44),
    ("Car_Old_White", "old", "car_white", (), "plate_4", 45),
    ("Car_Old_Green", "old", "car_green", ("front", "hood"), "plate_1", 46),
    ("Car_Suv_Red", "suv", "car_red", ("front", "sides"), "plate_3", 47),
    ("Car_Suv_White", "suv", "car_white", ("rear",), "plate_2", 48),
]


def register():
    recipe("Barn_Walls", barn_walls)
    recipe("Barn_Roof_Ceiling", barn_roof)
    recipe("Barn_Floor", barn_floor)
    recipe("Barn_Loft_Ceiling", barn_loft)
    recipe("Barn_Hay_Steps", barn_steps)
    recipe("Hay_Bale", hay_stack, along=1, across=1, layers=1)
    recipe("Hay_Stack_Low", hay_stack, seed=2)
    recipe("Hay_Stack_High", hay_stack, layers=4, seed=3)
    recipe("Hay_Stack_Long", hay_stack, along=3, layers=3, seed=4)
    recipe("Hay_Round", hay_round)
    recipe("Haystack", haystack)
    recipe("Tractor", tractor)
    recipe("Tractor_Red", tractor, paint="car_red")
    recipe("Cart_Hay", cart_hay)
    recipe("Greenhouse_Ceiling", greenhouse)
    recipe("Bed_Cabbage", bed, crop="cabbage")
    recipe("Bed_Carrots", bed, crop="carrots", seed=2)
    recipe("Bed_Pumpkins", bed, crop="pumpkins", seed=3)
    recipe("Tomatoes_Leaves", tomatoes)
    recipe("Corn_Leaves_A", corn, seed=1)
    recipe("Corn_Leaves_B", corn, seed=2)
    recipe("Outhouse", outhouse)
    recipe("Gazebo", gazebo)
    recipe("Gazebo_Roof_Ceiling", gazebo_roof)
    recipe("Grill", grill)
    recipe("Hedge_Leaves", hedge)
    recipe("Hedge_Leaves_Short", hedge, long=1.2, seed=2)
    recipe("Flower_Bed", flower_bed)
    recipe("Tree_Birch", birch)
    recipe("Stump", stump)
    recipe("Hen_Leaves", hen)
    recipe("Hen_Leaves_White", hen, colour="white")
    for name, kind, paint, hurt, plate, seed in CARS:
        recipe(name, car, kind=kind, paint=paint, hurt=hurt, plate=plate, seed=seed)
    recipe("Van_Blue", van, paint="car_blue", hurt=("front", "screen"), seed=51, plate="plate_3")
    recipe("Van_Orange", van, paint="car_orange", seed=52, plate="plate_1", rack=True)
    recipe("Minibus_White", van, paint="car_white", windows=True, seed=53, plate="plate_4")
    recipe("Bus_Blue", bus, paint="car_sky")
    recipe("Truck_Red", box_truck, paint="car_red", box="car_beige")


__all__ = ["register", "BARN_LONG", "BARN_WIDE", "BARN_WINDOWS", "BARN_FLOOR", "LOFT", "LOFT_LONG", "STEPS_FROM", "GREEN_LONG", "GREEN_WIDE"]
