"""What the bigger Street (Tools/street_bigger.py, 1.22.18) has by the road: the shop one can walk through, the market's
stalls, tin garages that stand open, a shipping container, the road works at the eastern end, the playground and the
water tower. Fronts are -y at yaw 0, vehicles drive towards +x. A roof over a place one can go to is a model of its own
with "Ceiling" in its name: the game leaves those off the radar.
"""
import math
import random

from .kit import UP, Vector, recipe
from .signs import uv

# ------------------------------------------------------------------------------------------------ the shop

STORE_LONG, STORE_DEEP, STORE_HIGH, STORE_FLOOR = 12.0, 7.2, 3.3, 0.12
STORE_WALL, STORE_INNER = 0.28, 8.48        # how thick its outer walls are, where the storeroom begins
STORE_FRONT = (3.7, 5.5)                    # doorways: the front door, the back one, the storeroom's in the east wall
STORE_BACK = (1.1, 2.8)
STORE_SIDE = (1.4, 3.4)
STORE_WINDOWS = [(1.9, 0.85, 2.2, 1.55), (7.0, 0.85, 2.2, 1.55)]      # in the front: middle, low edge, width, height
GOODS = ("book_red", "toy_yellow", "book_green", "toy_blue", "book_ochre", "trim", "car_orange", "rubber_pink", "cloth_green", "enamel")


def store_walls(m):
    out, sales, stock, edge, t = "@village_House_Plaster/2.6", "cream", "plaster", "trim", STORE_WALL
    top = (STORE_FLOOR, 2.42)
    windows = [(x - w / 2, x + w / 2, z, z + h) for x, z, w, h in STORE_WINDOWS]
    m.side("x", 0.0, 0.0, STORE_INNER, t, -0.12, STORE_HIGH, [(*STORE_FRONT, *top)] + windows, out, sales, edge, (False, False))
    m.side("x", 0.0, STORE_INNER, STORE_LONG, t, -0.12, STORE_HIGH, [], out, stock, edge, (False, False))
    m.side("x", STORE_DEEP - t, 0.0, STORE_INNER, t, -0.12, STORE_HIGH, [(*STORE_BACK, *top)], sales, out, edge, (False, False))
    m.side("x", STORE_DEEP - t, STORE_INNER, STORE_LONG, t, -0.12, STORE_HIGH, [], stock, out, edge, (False, False))
    m.side("y", 0.0, 0.0, STORE_DEEP, t, -0.12, STORE_HIGH, [], out, sales, edge, (False, False))
    m.side("y", STORE_LONG - t, 0.0, STORE_DEEP, t, -0.12, STORE_HIGH, [(*STORE_SIDE, *top)], stock, out, edge, (False, False))
    m.side("y", STORE_INNER, t, STORE_DEEP - t, 0.16, STORE_FLOOR, STORE_HIGH, [(4.5, 6.3, *top)], sales, stock, edge)
    # a painted foot round it, broken at the doorways
    for x0, x1 in ((-0.03, STORE_FRONT[0]), (STORE_FRONT[1], STORE_LONG + 0.03)):
        m.box("trim_blue", x0, -0.03, -0.12, x1, 0.0, 0.62, "Y")
    for x0, x1 in ((-0.03, STORE_BACK[0]), (STORE_BACK[1], STORE_LONG + 0.03)):
        m.box("trim_blue", x0, STORE_DEEP, -0.12, x1, STORE_DEEP + 0.03, 0.62, "y")
    m.box("trim_blue", -0.03, 0.0, -0.12, 0.0, STORE_DEEP, 0.62, "X")
    for y0, y1 in ((0.0, STORE_SIDE[0]), (STORE_SIDE[1], STORE_DEEP)):
        m.box("trim_blue", STORE_LONG, y0, -0.12, STORE_LONG + 0.03, y1, 0.62, "x")


def store_floor(m):
    m.floor("@street_Tile_Kitchen/1.6", [(0.05, 0.05), (STORE_INNER + 0.08, 0.05), (STORE_INNER + 0.08, STORE_DEEP - 0.05), (0.05, STORE_DEEP - 0.05)], STORE_FLOOR, 0.3, "concrete")
    m.floor("@street_Old_Floor/3", [(STORE_INNER + 0.08, 0.05), (STORE_LONG - 0.05, 0.05), (STORE_LONG - 0.05, STORE_DEEP - 0.05), (STORE_INNER + 0.08, STORE_DEEP - 0.05)], STORE_FLOOR, 0.3, "concrete")
    # a step before the front door and a ramp for the deliveries
    m.box("concrete", STORE_FRONT[0] - 0.5, -1.1, -0.1, STORE_FRONT[1] + 0.5, 0.0, STORE_FLOOR - 0.01)
    m.box("concrete", STORE_BACK[0] - 0.2, STORE_DEEP, -0.1, STORE_BACK[1] + 0.2, STORE_DEEP + 0.8, STORE_FLOOR - 0.01)
    a, b = STORE_SIDE
    m.hull("concrete", [(x, y, z) for y in (a, b) for x, z in ((STORE_LONG, -0.1), (STORE_LONG, STORE_FLOOR - 0.005), (STORE_LONG + 1.1, -0.1), (STORE_LONG + 1.1, 0.0))])


def store_roof(m):
    """Flat, with an edge of tin all round, a canopy over the door and the shop's name on the front."""
    x0, y0, x1, y1, z = -0.2, -0.2, STORE_LONG + 0.2, STORE_DEEP + 0.2, STORE_HIGH
    m.box("white", 0.1, 0.1, z - 0.02, STORE_LONG - 0.1, STORE_DEEP - 0.1, z + 0.02)
    m.box("concrete_dark", x0, y0, z + 0.02, x1, y1, z + 0.2)
    for a in ((x0, y0, x1, y0 + 0.14), (x0, y1 - 0.14, x1, y1), (x0, y0 + 0.14, x0 + 0.14, y1 - 0.14), (x1 - 0.14, y0 + 0.14, x1, y1 - 0.14)):
        m.box("trim_blue", a[0], a[1], z + 0.2, a[2], a[3], z + 0.42, "b")
    a, b = STORE_FRONT[0] - 0.7, STORE_FRONT[1] + 0.7
    m.slab("trim_blue", (a, -1.35, 2.66), (b, -1.35, 2.66), (b, 0.0, 2.86), (a, 0.0, 2.86), 0.07, "white")
    for x in (a + 0.1, b - 0.1):
        m.beam("steel", (x, -1.2, 2.66), (x, -0.02, 3.3), 0.04, 0.04)
    m.box("trim_blue", 1.4, -0.32, 3.12, 7.8, -0.2, 4.16)
    m.card("@street_Signs/fit", (4.6, -0.33, 3.64), (1, 0, 0), UP, 6.2, 0.98, uv("shop"))
    m.box("silver", 9.6, 4.2, z + 0.2, 10.9, 5.2, z + 0.95)     # the cooling
    m.box("dark", 9.7, 4.18, z + 0.32, 10.8, 4.2, z + 0.85)


def _goods(m, dice, x0, x1, y0, y1, z, high, size=(0.1, 0.22)):
    """Packets and tins side by side on a shelf."""
    x = x0
    while x < x1 - size[0]:
        w = min(dice.uniform(*size), x1 - x)
        if dice.random() < 0.86:
            h = high * dice.uniform(0.5, 0.95)
            m.box(GOODS[dice.randrange(len(GOODS))], x + 0.006, y0, z, x + w - 0.006, y1, z + h, "b")
        x += w


def store_shelf(m, long=2.4, seed=2):
    """A shelf standing free, goods on both sides: 1.55 m high."""
    dice = random.Random(seed)
    h = long / 2
    m.box("light", -h, -0.38, 0.0, h, 0.38, 0.12)
    m.box("light", -h, -0.02, 0.12, h, 0.02, 1.55)
    for x in (-h, h - 0.04):
        m.box("steel", x, -0.38, 0.12, x + 0.04, 0.38, 1.5)
    for z in (0.12, 0.56, 1.0):
        if z > 0.12:
            m.box("light", -h + 0.04, -0.36, z - 0.03, h - 0.04, -0.02, z)
            m.box("light", -h + 0.04, 0.02, z - 0.03, h - 0.04, 0.36, z)
        for y0, y1 in ((-0.33, -0.1), (0.1, 0.33)):
            _goods(m, dice, -h + 0.06, h - 0.06, y0, y1, z, 0.36)
    m.box("trim_blue", -h, -0.06, 1.5, h, 0.06, 1.62)


def store_wall_shelf(m, long=3.0, seed=5):
    """Shelves along a wall, 2 m high."""
    dice = random.Random(seed)
    h = long / 2
    m.box("light", -h, -0.03, 0.0, h, 0.0, 2.0)
    for x in (-h, -0.02, h - 0.04):
        m.box("steel", x, -0.36, 0.0, x + 0.04, -0.03, 2.0)
    for z in (0.12, 0.56, 1.0, 1.44):
        m.box("light", -h + 0.04, -0.35, z - 0.03, h - 0.04, -0.03, z)
        _goods(m, dice, -h + 0.06, h - 0.06, -0.31, -0.08, z, 0.36)


def store_counter(m, long=3.0):
    """The counter with its till and scales; the customers stand before it (-y)."""
    h = long / 2
    m.box("trim_blue", -h, -0.3, 0.0, h, 0.3, 0.92)
    m.box("wood_pale", -h - 0.04, -0.36, 0.92, h + 0.04, 0.34, 0.97)
    m.box("dark", -h + 0.05, -0.31, 0.0, h - 0.05, -0.3, 0.1)
    for n in range(4):
        x = -h + 0.1 + n * (long - 0.2) / 4
        m.box("trim", x + 0.04, -0.312, 0.18, x + (long - 0.2) / 4 - 0.04, -0.3, 0.84)
    # the till, the scales, jars of sweets
    m.box("slate", -0.95, -0.15, 0.97, -0.55, 0.25, 1.09)
    m.block("slate", -0.75, 0.0, 1.09, 0.36, 0.1, 0.22, roll=-18)
    m.block("*screen_blue", -0.75, -0.055, 1.12, 0.28, 0.01, 0.14, roll=-18)
    m.box("silver", 0.1, -0.2, 0.97, 0.5, 0.18, 1.05)
    m.cylinder("*chrome", (0.3, -0.01, 1.05), (0, 0, 1), 0.17, 0.02, sides=11)
    m.box("silver", 0.24, 0.16, 1.05, 0.36, 0.2, 1.42)
    m.box("white", 0.14, 0.13, 1.32, 0.46, 0.17, 1.52)
    for x, c in ((0.85, "toy_red"), (1.07, "toy_yellow"), (1.29, "toy_green")):
        m.cylinder("*" + c, (x, 0.0, 0.97), (0, 0, 1), 0.085, 0.2, sides=8)
        m.cylinder("silver", (x, 0.0, 1.17), (0, 0, 1), 0.075, 0.04, sides=8)


def store_fridge(m, seed=3):
    """A fridge for drinks with a glass door, 0.9 m wide, 2 m high."""
    dice = random.Random(seed)
    m.box("*enamel", -0.45, -0.68, 0.0, 0.45, 0.0, 0.2)
    m.box("*enamel", -0.45, -0.68, 1.75, 0.45, 0.0, 2.0)
    m.box("*enamel", -0.45, -0.06, 0.2, 0.45, 0.0, 1.75)
    for s in (-1, 1):
        m.box("*enamel", s * 0.45, -0.68, 0.2, s * 0.4, -0.06, 1.75)
    m.box("*toy_blue", -0.42, -0.69, 1.79, 0.42, -0.68, 1.96)
    colours = ("toy_red", "toy_green", "car_orange", "toy_blue", "water", "toy_yellow")
    for z in (0.2, 0.6, 1.0, 1.4):
        if z > 0.2:
            m.box("silver", -0.4, -0.6, z - 0.02, 0.4, -0.06, z)
        c = colours[dice.randrange(6)]
        for n in range(6):
            m.box("*" + (c if n % 3 else colours[(n + int(z * 10)) % 6]), -0.37 + n * 0.125, -0.56, z, -0.28 + n * 0.125, -0.46, z + 0.27, "b")
    m.box("#pane", -0.4, -0.66, 0.2, 0.4, -0.645, 1.75)
    m.box("*chrome", 0.33, -0.7, 0.8, 0.36, -0.67, 1.2)


# ------------------------------------------------------------------------------------------------ the market

def stall(m, cloth="tape_red", goods=("apple", "apple_green", "cone", "toy_yellow"), seed=1):
    """A market stall, 2.6 m wide: boards in front to crouch behind, fruit in trays, a striped roof of cloth."""
    dice = random.Random(seed)
    for x in (-1.24, 1.24):
        m.box("wood_dark", x - 0.04, -0.62, -0.05, x + 0.04, -0.54, 2.12)
        m.box("wood_dark", x - 0.04, 0.62, -0.05, x + 0.04, 0.7, 2.56)
        m.box("@village_Wood_Planks/1.2", x - 0.02, -0.54, 0.1, x + 0.02, 0.3, 0.86)
    m.box("@village_Wood_Planks/1.2", -1.24, -0.6, 0.08, 1.24, -0.56, 0.86)
    m.box("wood_light", -1.32, -0.68, 0.86, 1.32, 0.32, 0.91)
    for n, fruit in enumerate(goods):
        with m.at(-0.96 + n * 0.64, -0.18, 0.93, roll=9):
            m.box("wood_pale", -0.29, -0.36, 0.0, 0.29, 0.36, 0.05)
            for s in (-1, 1):
                m.box("wood_pale", -0.3, s * 0.36, 0.0, 0.3, s * 0.38, 0.13)
                m.box("wood_pale", s * 0.29, -0.36, 0.0, s * 0.31, 0.36, 0.13)
            big = fruit in ("leaf", "cone")
            along, across, r = (2, 3, 0.115) if big else (3, 4, 0.085)
            for i in range(along):
                for k in range(across):
                    m.ball(fruit, ((i + 0.5) / along * 0.54 - 0.27, (k + 0.5) / across * 0.66 - 0.33, 0.12 + dice.uniform(0, 0.03)), r, 1, (1, 1, 0.8 if big else 1.0), hide=lambda p: p.z < 0.1)
    for n in range(8):
        x0, x1 = -1.4 + n * 0.35, -1.05 + n * 0.35
        look = cloth if n % 2 else "white"
        m.slab(look, (x0, -1.0, 2.08), (x1, -1.0, 2.08), (x1, 0.86, 2.62), (x0, 0.86, 2.62), 0.03)
        m.add(look, [(x0, -1.0, 1.9), (x1, -1.0, 1.9), (x1, -1.0, 2.08), (x0, -1.0, 2.08)], [(0, 1, 2, 3), (3, 2, 1, 0)])
    m.box("dark", 0.95, 0.05, 0.91, 1.2, 0.25, 0.98)


def notice_board(m):
    for x in (-0.95, 0.95):
        m.box("wood_dark", x - 0.05, -0.05, -0.1, x + 0.05, 0.05, 2.2)
    m.box("wood_light", -0.9, -0.03, 0.85, 0.9, 0.03, 2.05)
    m.slab("trim_green", (-1.15, -0.3, 2.16), (1.15, -0.3, 2.16), (1.15, 0.3, 2.34), (-1.15, 0.3, 2.34), 0.04)
    for x, name in ((-0.42, "poster_1"), (0.42, "poster_2")):
        m.card("@street_Signs/fit", (x, -0.034, 1.45), (1, 0, 0), UP, 0.76, 1.06, uv(name))
        m.card("@street_Signs/fit", (x, 0.034, 1.45), (-1, 0, 0), UP, 0.76, 1.06, uv(name))


# ------------------------------------------------------------------------------------------------ garages and a container

def garage_open(m, paint="@industrial_Container_Green/1.8", hole=None):
    """A tin garage whose doors stand open. hole: "x" or "X": somebody has cut a way to the neighbour through that wall."""
    t, inner = 0.05, "rust_light"
    cut = [(2.5, 3.8, -0.05, 2.0)]
    m.side("y", -1.6, 0.0, 5.4, t, -0.05, 2.4, cut if hole == "x" else [], paint, inner, "rust")
    m.side("y", 1.6 - t, 0.0, 5.4, t, -0.05, 2.4, cut if hole == "X" else [], inner, paint, "rust")
    m.side("x", 5.4 - t, -1.6, 1.6, t, -0.05, 2.4, [], inner, paint, "rust", (False, False))
    m.box("dark", -1.6, 0.0, -0.05, -1.36, 0.06, 2.4)
    m.box("dark", 1.36, 0.0, -0.05, 1.6, 0.06, 2.4)
    m.box("dark", -1.36, 0.0, 2.16, 1.36, 0.06, 2.4)
    m.floor("@street_Old_Floor/3", [(-1.6, 0.0), (1.6, 0.0), (1.6, 5.4), (-1.6, 5.4)], 0.03, 0.08, "concrete")
    for s in (-1, 1):       # the doors, against the front; the one before a neighbour's way in has been taken off
        if hole == ("X" if s > 0 else "x"):
            continue
        with m.at(s * 1.36, -0.03, 0.06, yaw=-s * 176):
            m.box("@industrial_Roller_Door/fit", min(0.0, -s * 1.33), -0.04, 0.0, max(0.0, -s * 1.33), 0.0, 2.06)


def garage_roof(m, paint="@industrial_Container_Green/1.8"):
    roof = "@industrial_Metal_Roof/1.8"
    m.slab(roof, (-1.72, -0.15, 2.4), (0.0, -0.15, 2.75), (0.0, 5.5, 2.75), (-1.72, 5.5, 2.4), 0.05, "rust_light")
    m.slab(roof, (0.0, -0.15, 2.75), (1.72, -0.15, 2.4), (1.72, 5.5, 2.4), (0.0, 5.5, 2.75), 0.05, "rust_light")
    m.prism(paint, [(-1.6, 2.38), (1.6, 2.38), (0.0, 2.7)], 0.0, 0.05)
    m.prism(paint, [(-1.6, 2.38), (1.6, 2.38), (0.0, 2.7)], 5.35, 5.4)


def garage_shut(m, paint="@industrial_Container_Orange/1.8"):
    m.box(paint, -1.6, 0.0, -0.05, 1.6, 5.4, 2.4, "b")
    m.box("@industrial_Roller_Door/fit", -1.35, -0.04, 0.0, 1.35, 0.0, 2.15)
    garage_roof(m, paint)


def workbench(m):
    """A garage's bench with a vice, tins of paint and tools on the wall behind it."""
    m.box("wood_dark", -0.9, -0.6, 0.78, 0.9, 0.0, 0.86)
    for x in (-0.82, 0.74):
        m.box("wood", x, -0.56, 0.0, x + 0.08, -0.04, 0.78)
    m.box("wood", -0.85, -0.5, 0.25, 0.85, -0.05, 0.29)
    m.box("steel", 0.45, -0.58, 0.86, 0.65, -0.3, 1.04)
    m.box("wood_light", -0.9, -0.03, 1.1, 0.9, 0.0, 1.75)
    for n, (long, c) in enumerate(((0.4, "steel"), (0.3, "tape_red"), (0.46, "steel"), (0.25, "toy_blue"), (0.36, "steel"))):
        m.box(c, -0.75 + n * 0.33, -0.05, 1.68 - long, -0.69 + n * 0.33, -0.03, 1.68)
    for x, c in ((-0.7, "toy_blue"), (-0.45, "tape_red"), (-0.2, "white"), (-0.6, "trim_green")):
        m.cylinder(c, (x, -0.25 if c != "trim_green" else -0.42, 0.86), (0, 0, 1), 0.09, 0.17, sides=9)
    m.box("dark", -0.7, -0.45, 0.29, -0.1, -0.1, 0.62)


def container(m, paint="@industrial_Container_Orange/1.8", long=6.06):
    """A shipping container one can walk into from its -x end; its doors stand open."""
    t, half, low, high = 0.05, 1.22, 0.14, 2.55
    m.side("x", -half, 0.0, long, t, low, high, [], paint, "rust_light", "dark")
    m.side("x", half - t, 0.0, long, t, low, high, [], "rust_light", paint, "dark")
    m.side("y", long - t, -half, half, t, low, high, [], "rust_light", paint, "dark", (False, False))
    m.box("@street_Old_Planks/2.2", 0.0, -half + 0.01, 0.08, long, half - 0.01, low + 0.02)
    for x in (0.0, long - 0.14):
        for s in (-1, 1):
            m.box("dark", x, s * (half + 0.01), 0.0, x + 0.14, s * (half - 0.12), high)
    for s in (-1, 1):
        m.box("dark", 0.14, s * (half + 0.01), 0.0, long - 0.14, s * (half - 0.08), low)
        with m.at(0.02, s * (half - 0.02), low, yaw=s * -8):
            m.box(paint, -1.16, -0.03, 0.0, 0.0, 0.03, high - low - 0.05)
            for x in (-0.9, -0.35):
                m.box("steel", x, -0.05, 0.05, x + 0.04, 0.05, high - low - 0.1)
    m.hull("steel", [(x, y, z) for y in (-half + 0.15, half - 0.15) for x, z in ((0.0, low + 0.01), (0.0, 0.0), (-0.7, 0.0), (-0.7, 0.01))])


def container_roof(m, paint="@industrial_Container_Orange/1.8", long=6.06):
    m.box(paint, 0.0, -1.22, 2.55, long, 1.22, 2.62)
    m.box("dark", 0.0, -1.22, 2.42, 0.1, 1.22, 2.55)


def container_shut(m, paint="@industrial_Container_Metal/1.8", long=6.06):
    m.box(paint, 0.0, -1.22, 0.1, long, 1.22, 2.62)
    for x in (0.0, long - 0.14):
        for s in (-1, 1):
            m.box("dark", x - 0.01, s * 1.235, 0.0, x + 0.15, s * 1.1, 2.63)
    for y in (-0.8, -0.3, 0.3, 0.8):
        m.box("steel", -0.05, y - 0.02, 0.2, 0.0, y + 0.02, 2.5)


# ------------------------------------------------------------------------------------------------ the road works

def pipe(m, look, base, axis, outer, inner, long, sides=12):
    """A hollow pipe."""
    base, axis = Vector(base), Vector(axis).normalized()
    a = (UP if abs(axis.dot(UP)) < 0.9 else Vector((1, 0, 0))).cross(axis).normalized()
    b = axis.cross(a)
    ring = [a * math.cos(2 * math.pi * k / sides) + b * math.sin(2 * math.pi * k / sides) for k in range(sides)]
    points = [base + axis * along + d * r for along in (0.0, long) for r in (outer, inner) for d in ring]
    faces = []
    n = sides
    for k in range(n):
        q = (k + 1) % n
        faces.append((k, q, 2 * n + q, 2 * n + k))                      # outside
        faces.append((n + q, n + k, 3 * n + k, 3 * n + q))              # inside
        faces.append((q, k, n + k, n + q))                              # the end at base
        faces.append((2 * n + k, 2 * n + q, 3 * n + q, 3 * n + k))      # the other end
    m.add(look, points, faces)


def pipe_big(m, long=2.4):
    """A concrete pipe lying along x that one can crouch through."""
    pipe(m, "@industrial_Wall_Concrete/2", (-long / 2, 0, 0.8), (1, 0, 0), 0.84, 0.7, long, 12)
    for x in (-long / 2 + 0.3, long / 2 - 0.3):
        for s in (-1, 1):
            m.hull("wood", [(x + a, s * y, z) for a in (-0.06, 0.06) for y, z in ((0.45, 0.0), (0.85, 0.0), (0.85, 0.22), (0.62, 0.22))])


def pipe_stack(m, long=3.0):
    r = 0.33
    for y, z in ((-r * 1.02, r), (r * 1.02, r), (0.0, r * 2.75)):
        pipe(m, "concrete", (-long / 2, y, z), (1, 0, 0), r, r * 0.78, long, 9)
    for s in (-1, 1):
        for x in (-1.0, 1.0):
            m.box("wood", x - 0.05, s * (r * 2.05), 0.0, x + 0.05, s * (r * 2.05 + 0.1), 0.16)


def heap(m, look="gravel", stones="concrete_dark", wide=2.3, high=1.25, seed=5):
    """A heap of gravel or earth; one can run up it."""
    dice = random.Random(seed)
    rings = []
    for r, z in ((1.0, -0.02), (0.72, 0.42), (0.42, 0.78), (0.16, 1.0)):
        rings.append([(math.cos(2 * math.pi * k / 10) * wide * r * dice.uniform(0.9, 1.08), math.sin(2 * math.pi * k / 10) * wide * 0.8 * r * dice.uniform(0.9, 1.08), high * z) for k in range(10)])
    for low, up in zip(rings, rings[1:]):
        for k in range(10):
            n = (k + 1) % 10
            m.add(look, [low[k], low[n], up[n], up[k]], [(0, 1, 2), (0, 2, 3)])
    m.add(look, rings[-1], [tuple(range(10))])
    for n in range(12):
        a, r = dice.uniform(0, 2 * math.pi), wide * dice.uniform(0.85, 1.15)
        m.block(stones, math.cos(a) * r, math.sin(a) * r * 0.8, -0.03, 0.2, 0.16, 0.13, dice.uniform(0, 180), dice.uniform(-20, 20), dice.uniform(-20, 20))


def excavator(m):
    """A yellow digger on its tracks, its bucket on the ground in front (+x)."""
    paint = "*blinker"
    for s in (-1, 1):
        m.hull("tyre", [(x, s * y, z) for y in (0.78, 1.28) for x, z in ((-1.7, 0.3), (-1.45, 0.02), (1.45, 0.02), (1.7, 0.3), (1.5, 0.68), (-1.5, 0.68))])
        for x in (-1.2, -0.4, 0.4, 1.2):
            m.disc("steel", (x, s * 1.285, 0.33), (0, s, 0), 0.2, 9)
    m.box("dark", -0.9, -0.8, 0.35, 0.9, 0.8, 0.8)
    m.box(paint, -1.75, -1.2, 0.82, 0.75, 1.2, 1.35)
    m.hull(paint, [(x, y, z) for y in (-1.2, 1.2) for x, z in ((-1.8, 1.35), (-0.5, 1.35), (-1.7, 1.95), (-0.55, 1.95))])
    m.box("dark", -1.83, -0.9, 1.0, -1.75, 0.9, 1.75)
    # the cab, on the left
    for x, y in ((-0.45, 1.16), (0.72, 1.16), (-0.45, 0.22), (0.72, 0.22)):
        m.box(paint, x - 0.04, y - 0.04, 1.35, x + 0.04, y + 0.04, 2.7)
    m.box(paint, -0.52, 0.14, 2.7, 0.8, 1.24, 2.8)
    m.box("#glass", -0.45, 1.17, 1.5, 0.72, 1.19, 2.7)
    m.box("#glass", 0.73, 0.22, 1.5, 0.75, 1.16, 2.7)
    m.box("#glass", -0.45, 0.19, 1.5, 0.72, 0.21, 2.7)
    m.block("seat", -0.1, 0.7, 1.35, 0.5, 0.5, 0.45)
    m.block("seat", -0.3, 0.7, 1.75, 0.12, 0.5, 0.6, pitch=-8)
    # the arm
    m.beam(paint, (0.6, -0.3, 1.25), (2.2, -0.3, 3.1), 0.32, 0.4)
    m.beam(paint, (2.1, -0.3, 3.12), (3.7, -0.3, 2.75), 0.3, 0.34)
    m.beam(paint, (3.6, -0.3, 2.9), (4.0, -0.3, 1.0), 0.26, 0.28, up=(1, 0, 0))
    m.beam("*chrome", (0.95, -0.3, 1.9), (2.0, -0.3, 3.3), 0.1, 0.1)
    m.beam("*chrome", (2.5, -0.3, 3.35), (3.65, -0.3, 3.05), 0.09, 0.09)
    m.hull("steel", [(x, -0.3 + s * 0.5, z) for s in (-1, 1) for x, z in ((3.7, 1.05), (4.3, 1.0), (4.45, 0.25), (3.75, 0.05), (3.45, 0.4))])
    for n in range(4):
        m.block("silver", 3.5, -0.68 + n * 0.25, 0.1, 0.22, 0.08, 0.06, pitch=25)


# ------------------------------------------------------------------------------------------------ the playground

def swings(m):
    """Two swings on a frame of painted pipes, 3.4 m wide."""
    for x in (-1.7, 1.7):
        for s in (-1, 1):
            m.tube("toy_blue", [(x, s * 0.95, -0.05), (x, 0.0, 2.25)], 0.045, 6)
        m.tube("toy_blue", [(x, -0.52, 1.0), (x, 0.52, 1.0)], 0.03, 5)
    m.tube("toy_yellow", [(-1.75, 0.0, 2.25), (1.75, 0.0, 2.25)], 0.05, 6)
    for x, swing in ((-0.8, 0.0), (0.8, 0.35)):
        for s in (-1, 1):
            m.tube("~steel", [(x + s * 0.24, 0.0, 2.22), (x + s * 0.24, swing, 0.55 + swing * 0.12)], 0.012, 4)
        m.block("toy_red", x, swing, 0.52 + swing * 0.12, 0.56, 0.22, 0.04, roll=swing * 30)


def slide(m):
    """A slide 1.5 m high, down towards +x."""
    for x in (-0.95, -0.15):
        for y in (-0.34, 0.34):
            m.tube("toy_red", [(x, y, -0.05), (x, y, 2.25 if x < -0.5 else 2.25)], 0.035, 5)
    m.box("wood_light", -0.95, -0.34, 1.46, -0.15, 0.34, 1.52)
    for s in (-1, 1):
        m.tube("toy_red", [(-0.95, s * 0.34, 2.25), (-0.15, s * 0.34, 2.25)], 0.03, 5)
        m.tube("toy_yellow", [(-0.95, s * 0.34, 1.9), (-0.15, s * 0.34, 1.9)], 0.02, 5)
    for n in range(5):
        x, z = -1.75 + n * 0.16, 0.26 + n * 0.27
        m.box("wood_light", x - 0.09, -0.3, z - 0.02, x + 0.09, 0.3, z + 0.02)
    for s in (-1, 1):
        m.beam("toy_red", (-1.86, s * 0.32, 0.05), (-0.98, s * 0.32, 1.5), 0.04, 0.09)
    line = [(-0.15, 1.5), (0.55, 1.08), (1.35, 0.55), (1.95, 0.3), (2.4, 0.26)]
    for (x0, z0), (x1, z1) in zip(line, line[1:]):
        m.slab("*silver", (x0, -0.28, z0), (x1, -0.28, z1), (x1, 0.28, z1), (x0, 0.28, z0), 0.03)
        for s in (-1, 1):
            m.beam("toy_yellow", (x0, s * 0.3, z0 + 0.06), (x1, s * 0.3, z1 + 0.06), 0.04, 0.16)
    m.tube("toy_red", [(1.6, -0.25, -0.05), (1.6, -0.25, 0.42)], 0.03, 5)
    m.tube("toy_red", [(1.6, 0.25, -0.05), (1.6, 0.25, 0.42)], 0.03, 5)


def sandbox(m):
    """A sandbox under a painted mushroom."""
    for a in ((-1.3, -1.3, 1.3, -1.12), (-1.3, 1.12, 1.3, 1.3), (-1.3, -1.12, -1.12, 1.12), (1.12, -1.12, 1.3, 1.12)):
        m.box("toy_blue" if a[3] - a[1] < 0.3 else "toy_yellow", a[0], a[1], -0.05, a[2], a[3], 0.26)
    m.floor("@industrial_Ground_Sand/2", [(-1.12, -1.12), (1.12, -1.12), (1.12, 1.12), (-1.12, 1.12)], 0.14)
    m.cylinder("white", (0, 0, 0.1), (0, 0, 1), 0.09, 2.05, sides=8, top=0.07)
    m.lathe("toy_red", [(1.45, 2.08), (1.2, 2.34), (0.7, 2.6), (0.0, 2.72)], 12)
    for k in range(6):
        a = k * math.pi / 3 + 0.3
        m.ball("white", (math.cos(a) * 0.95, math.sin(a) * 0.95, 2.47), 0.13, 1, (1, 1, 0.5))
    m.cylinder("toy_green", (0.6, -0.6, 0.14), (0, 0, 1), 0.1, 0.17, sides=8, top=0.13)
    m.hull("toy_red", [(-0.7 + x, 0.5 + y, 0.14 + z) for x, y, z in ((0, 0, 0), (0.22, 0, 0), (0, 0.14, 0), (0.22, 0.14, 0), (0.03, 0.03, 0.12), (0.19, 0.03, 0.12), (0.03, 0.11, 0.12), (0.19, 0.11, 0.12))])


def roundabout(m):
    m.cylinder("steel", (0, 0, -0.05), (0, 0, 1), 0.12, 0.95, sides=8)
    m.cylinder("toy_green", (0, 0, 0.26), (0, 0, 1), 1.05, 0.06, sides=14)
    for k in range(4):
        a = k * math.pi / 2
        c, s = math.cos(a), math.sin(a)
        m.tube("toy_yellow", [(c * 0.95, s * 0.95, 0.3), (c * 0.95, s * 0.95, 0.92), (0, 0, 0.92)], 0.026, 5)
        m.block("toy_red", c * 0.62, s * 0.62, 0.52, 0.28, 0.62, 0.04, yaw=math.degrees(a))


def play_house(m, wide=2.2):
    """A small painted house; one can go in."""
    h, t, high = wide / 2, 0.06, 2.1
    m.side("x", -h, -h, h, t, 0.0, high, [(-0.55, 0.55, 0.0, 2.0)], "toy_yellow", "wood_pale", "toy_red")
    m.side("x", h - t, -h, h, t, 0.0, high, [(-0.4, 0.4, 1.0, 1.6)], "wood_pale", "toy_yellow", "toy_red")
    for x in (-h, h - t):
        looks = ("toy_blue", "wood_pale") if x < 0 else ("wood_pale", "toy_blue")
        m.side("y", x, -h + t, h - t, t, 0.0, high, [(-0.4, 0.4, 1.0, 1.6)], *looks, "toy_red", (False, False))


def play_house_roof(m, wide=2.2):
    h, high = wide / 2, 2.1
    m.slab("toy_red", (-h - 0.2, -h - 0.2, high - 0.08), (h + 0.2, -h - 0.2, high - 0.08), (h + 0.2, 0.0, high + 0.75), (-h - 0.2, 0.0, high + 0.75), 0.05)
    m.slab("toy_red", (h + 0.2, h + 0.2, high - 0.08), (-h - 0.2, h + 0.2, high - 0.08), (-h - 0.2, 0.0, high + 0.75), (h + 0.2, 0.0, high + 0.75), 0.05)
    with m.at(0, 0, 0, yaw=90):
        for x in (-h, h - 0.05):
            m.prism("toy_yellow", [(-h, high), (h, high), (0.0, high + 0.7)], -x - 0.05, -x)


def _arch(m, look, x, y, r=0.32, thick=0.1, sides=6, yaw=0.0):
    c, s = math.cos(math.radians(yaw)), math.sin(math.radians(yaw))
    m.tube(look, [(x + math.cos(a) * r * c, y + math.cos(a) * r * s, max(math.sin(a), -0.25) * r) for a in (math.pi * (k - 0.6) / 6.8 for k in range(9))], thick, sides)


def tyre_fence(m, colours=("toy_red", "toy_yellow", "toy_blue", "toy_green", "white")):
    """Painted tyres, half dug in side by side."""
    for n, colour in enumerate(colours):
        _arch(m, colour, (n - (len(colours) - 1) / 2) * 0.72, 0.0)


def swan(m):
    """A swan cut out of an old tyre, the pride of the yard."""
    m.tube("white", [(math.cos(a) * 0.4, 0.0, 0.42 + math.sin(a) * 0.36) for a in (math.pi * (1.02 + k / 8 * 0.96) for k in range(9))], [0.06, 0.1, 0.13, 0.14, 0.14, 0.14, 0.13, 0.11, 0.08], 7)
    m.tube("white", [(0.38, 0, 0.42), (0.5, 0, 0.62), (0.42, 0, 0.85), (0.3, 0, 1.02), (0.36, 0, 1.18), (0.5, 0, 1.2)], [0.08, 0.06, 0.05, 0.045, 0.055, 0.045], 6)
    m.cylinder("tape_red", (0.53, 0, 1.19), (1, 0, -0.25), 0.035, 0.14, sides=6, top=0.01)
    for s in (-1, 1):
        m.hull("white", [(-0.45, s * 0.12, 0.75), (0.28, s * 0.13, 0.4), (-0.2, s * 0.16, 0.36), (-0.45, s * 0.2, 0.72), (0.25, s * 0.2, 0.5), (-0.1, s * 0.22, 0.6)])
        m.box("black", 0.42, s * 0.045, 1.19, 0.45, s * 0.055, 1.22)
    m.ball("~flower_red", (-0.02, 0, 0.5), 0.12, 1, (1.6, 1, 0.8), 0.2, 3)


def picnic_shelter(m):
    """A round seat about a tree or a pole: a bench of boards on posts, 2.4 m across."""
    for k in range(6):
        a, b = k * math.pi / 3, (k + 1) * math.pi / 3
        r0, r1 = 0.75, 1.2
        m.slab("wood_light", (math.cos(a) * r0, math.sin(a) * r0, 0.46), (math.cos(a) * r1, math.sin(a) * r1, 0.46), (math.cos(b) * r1, math.sin(b) * r1, 0.46), (math.cos(b) * r0, math.sin(b) * r0, 0.46), 0.05)
        m.box("dark", math.cos(a) * 0.98 - 0.04, math.sin(a) * 0.98 - 0.04, 0, math.cos(a) * 0.98 + 0.04, math.sin(a) * 0.98 + 0.04, 0.42)


# ------------------------------------------------------------------------------------------------ the water tower, the camp

def water_tower(m):
    """The village's water tower: a steel drum on a thick pipe, 13 m high."""
    m.cylinder("concrete", (0, 0, -0.1), (0, 0, 1), 1.5, 0.45, sides=10, top=1.35)
    look = "@industrial_Metal_Light/2.2"
    m.cylinder(look, (0, 0, 0.3), (0, 0, 1), 0.72, 7.4, sides=12, caps=(False, False))
    m.cylinder(look, (0, 0, 7.7), (0, 0, 1), 0.72, 0.9, sides=12, top=1.55, caps=(False, False))
    m.cylinder(look, (0, 0, 8.6), (0, 0, 1), 1.55, 3.2, sides=12, caps=(False, False))
    m.cylinder("steel", (0, 0, 11.8), (0, 0, 1), 1.6, 0.75, sides=12, top=0.1, caps=(True, True))
    for z in (2.4, 5.0, 8.6, 10.2, 11.8):
        r = 0.74 if z < 7 else 1.57
        m.cylinder("rust", (0, 0, z), (0, 0, 1), r, 0.08, sides=12)
    for s in (-1, 1):
        m.tube("steel", [(s * 0.2, -0.95, 0.4), (s * 0.2, -0.95, 7.6), (s * 0.2, -1.78, 8.6), (s * 0.2, -1.78, 11.9)], 0.02, 4)
    for n in range(20):
        z = 0.7 + n * 0.36
        m.box("steel", -0.2, -0.97, z, 0.2, -0.93, z + 0.03)
    m.box("dark", 0.5, -1.0, 0.35, 1.2, -0.55, 1.35)


def tent_big(m, wide=5.0, deep=4.2, low=1.75, high=2.75):
    """An army tent open in front (-y): its sides and back; the roof is a model of its own."""
    t, h = 0.03, wide / 2
    look = "tarp_dark"
    for x in (-h, h - t):
        m.box(look, x, 0.0, 0.0, x + t, deep, low)
    m.box(look, -h, deep - t, 0.0, h, deep, low)
    m.prism(look, [(-h, low), (h, low), (0.0, high)], deep - t, deep)
    # the front's two wings, tied back
    for s in (-1, 1):
        m.hull(look, [(s * h, 0.0, 0.0), (s * h, 0.0, low), (s * (h - 0.75), 0.0, low + 0.3), (s * (h - 0.35), 0.0, 0.0), (s * h, 0.03, 0.0), (s * h, 0.03, low), (s * (h - 0.75), 0.03, low + 0.3), (s * (h - 0.35), 0.03, 0.0)])
    for x, y in ((0.0, 0.08), (0.0, deep - 0.1)):
        m.cylinder("wood_light", (x, y, 0.0), (0, 0, 1), 0.035, high - 0.04, sides=6)
    m.floor("tarp", [(-h, 0.0), (h, 0.0), (h, deep), (-h, deep)], 0.03)


def tent_big_roof(m, wide=5.0, deep=4.2, low=1.75, high=2.75):
    h = wide / 2
    drop = (high - low) / h * 0.25
    for s in (-1, 1):
        a, b, c, d = (s * (h + 0.25), -0.3, low - drop), (0.0, -0.3, high), (0.0, deep + 0.2, high), (s * (h + 0.25), deep + 0.2, low - drop)
        m.slab("police", *((a, b, c, d) if s < 0 else (b, a, d, c)), 0.03, "tarp_dark")
        for y in (-0.2, deep + 0.1):
            m.tube("~sand", [(s * (h + 0.25), y, low - drop), (s * (h + 1.25), y, 0.0)], 0.01, 3)
            m.box("steel", s * (h + 1.25) - 0.02, y - 0.02, 0.0, s * (h + 1.25) + 0.02, y + 0.02, 0.14)


def camp_bed(m):
    m.box("cloth_green", -0.35, -0.95, 0.4, 0.35, 0.95, 0.43)
    for y in (-0.7, 0.7):
        m.beam("steel", (-0.33, y, 0), (0.33, y, 0.4), 0.03, 0.03)
        m.beam("steel", (0.33, y, 0), (-0.33, y, 0.4), 0.03, 0.03)
    m.hull("slate", [(x, y, z) for x in (-0.33, 0.33) for y in (-0.92, 0.45) for z in (0.43, 0.48)])
    m.hull("pillow", [(x, y, z) for x in (-0.24, 0.24) for y, z in ((0.55, 0.43), (0.88, 0.43), (0.6, 0.52), (0.85, 0.55))])


def campfire(m):
    """Stones round black logs, a pot over them."""
    for k in range(9):
        a = 2 * math.pi * k / 9
        m.ball("concrete_dark", (math.cos(a) * 0.62, math.sin(a) * 0.62, 0.06), 0.15, 1, (1, 1, 0.8), 0.15, k)
    m.cylinder("soot", (0, 0, 0.0), (0, 0, 1), 0.55, 0.02, sides=10)
    for k in range(4):
        a = math.pi * k / 4 + 0.3
        m.beam("burnt", (math.cos(a) * 0.42, math.sin(a) * 0.42, 0.06 + k * 0.03), (-math.cos(a) * 0.42, -math.sin(a) * 0.42, 0.1 + k * 0.03), 0.1, 0.1)
    for s in (-1, 1):
        m.tube("steel", [(s * 0.85, 0, 0), (s * 0.85, 0, 1.05)], 0.02, 5)
    m.tube("steel", [(-0.9, 0, 1.05), (0.9, 0, 1.05)], 0.02, 5)
    m.lathe("soot", [(0.0, 0.42), (0.17, 0.46), (0.22, 0.6), (0.21, 0.74)], 9)
    m.tube("steel", [(0, 0, 0.74), (0, 0, 1.05)], 0.01, 4)


def log_seat(m, long=1.8):
    m.cylinder("bark", (-long / 2, 0, 0.21), (1, 0, 0), 0.22, long, sides=8, caps=(False, False))
    for x, way in ((-long / 2, -1), (long / 2, 1)):
        m.disc("wood_pale", (x, 0, 0.21), (way, 0, 0), 0.22, 8)


def register():
    recipe("Store_Walls", store_walls)
    recipe("Store_Floor", store_floor)
    recipe("Store_Roof_Ceiling", store_roof)
    recipe("Store_Shelf", store_shelf)
    recipe("Store_Wall_Shelf", store_wall_shelf)
    recipe("Store_Wall_Shelf_Short", store_wall_shelf, long=2.2, seed=9)
    recipe("Store_Counter", store_counter)
    recipe("Store_Fridge", store_fridge)
    recipe("Stall_Red", stall, seed=1)
    recipe("Stall_Blue", stall, cloth="trim_blue", goods=("leaf", "tape_red", "cone", "leaf"), seed=2)
    recipe("Stall_Green", stall, cloth="trim_green", goods=("toy_yellow", "apple", "apple_green", "car_cherry"), seed=3)
    recipe("Notice_Board", notice_board)
    for name, paint in (("Green", "@industrial_Container_Green/1.8"), ("Orange", "@industrial_Container_Orange/1.8"), ("Red", "@industrial_Container_Red/1.8"), ("Grey", "@industrial_Container_Metal/1.8")):
        recipe(f"Garage_{name}", garage_shut, paint=paint)
        recipe(f"Garage_Open_{name}", garage_open, paint=paint)
        recipe(f"Garage_Open_{name}_Left", garage_open, paint=paint, hole="X")      # a hole in its right wall, to the neighbour there
        recipe(f"Garage_Open_{name}_Right", garage_open, paint=paint, hole="x")
        recipe(f"Garage_Roof_{name}_Ceiling", garage_roof, paint=paint)
    recipe("Workbench", workbench)
    recipe("Container_Open", container)
    recipe("Container_Roof_Ceiling", container_roof)
    recipe("Container_Shut", container_shut)
    recipe("Pipe_Big", pipe_big)
    recipe("Pipe_Stack", pipe_stack)
    recipe("Heap_Gravel", heap)
    recipe("Heap_Earth", heap, look="soil", stones="brick_dark", seed=8, wide=2.0, high=1.1)
    recipe("Excavator", excavator)
    recipe("Swings", swings)
    recipe("Slide", slide)
    recipe("Sandbox", sandbox)
    recipe("Roundabout", roundabout)
    recipe("Play_House", play_house)
    recipe("Play_House_Ceiling", play_house_roof)
    recipe("Tyre_Fence", tyre_fence)
    recipe("Tyre_Swan", swan)
    recipe("Bench_Round", picnic_shelter)
    recipe("Water_Tower", water_tower)
    recipe("Tent_Big", tent_big)
    recipe("Tent_Big_Ceiling", tent_big_roof)
    recipe("Camp_Bed", camp_bed)
    recipe("Campfire", campfire)
    recipe("Log_Seat", log_seat)


__all__ = ["register", "STORE_WINDOWS", "STORE_LONG", "STORE_DEEP", "STORE_FLOOR", "STORE_HIGH", "STORE_FRONT", "STORE_BACK", "STORE_SIDE", "STORE_INNER", "STORE_WALL"]
