"""The two houses of the Street map, each cut into models of its own (walls, floors, ceiling, roof, chimney, porch,
stairs). They are measured from the south-west corner of the house: x along its front (the street's side), y to the back.

The lived-in house (27.7 x 11.2 m with a wing of 11 x 4.6 m behind) has bombsite A in its living room:

        +---------------+      children's room | bathroom
    +---+---+-----+-----+---+
    | bedroom |hall| living |  dining room
    | kitchen |    |  A     |
    +---------+-DD-+--------+  D: the front door; the back door is opposite, a third one in the dining room's east wall

The abandoned one (16.6 x 25 m) has lost its roof: two rooms with a broken floor over them at the street, an open hall
with the stairs in the middle, two more rooms behind.
"""
import math
import random

from .kit import UP, recipe
from .signs import uv

# ------------------------------------------------------------------------------------------------ the house with bombsite A

FLOOR, CEILING = 0.15, 3.25     # above the yard
OUTER, INNER = 0.3, 0.16        # how thick the walls are
LONG, DEEP = 27.7, 11.2         # the house without its wing
WING, WING_BACK = 16.7, 15.8    # the wing: from x = 16.7 to the end, its back wall at y = 15.8
DOOR = FLOOR + 2.25
PLASTER = "@village_House_Plaster_Ochre/2.6"
KITCHEN, HALL, BED, LIVING, DINING, CHILD, BATH = ("cream", "plaster", "@street_Wallpaper_Green/1.6", "@street_Wallpaper_Rose/1.6",
                                                   "@street_Wallpaper_Green/1.6", "@street_Wallpaper_Blue/1.8", "@street_Tile_Bath/1.2")
EDGE = "trim"

# Windows: (axis, where the middle is, low edge, width, height), read by street_map.py too, which puts the window
# frames, curtains and shutters there. Axis "S", "N", "W", "E": the side of the house.
WINDOWS = [
    ("S", 3.7, 1.05, 2.4, 1.3), ("W", 2.9, 1.05, 1.6, 1.3), ("W", 8.2, 1.05, 1.6, 1.3), ("N", 3.8, 1.05, 2.4, 1.3),
    ("S", 15.5, 1.05, 2.4, 1.3), ("S", 20.0, 1.05, 2.4, 1.3), ("N", 15.0, 1.05, 1.6, 1.3), ("S", 25.0, 1.05, 2.4, 1.3),
    ("E", 10.6, 1.75, 1.0, 0.7), ("B", 19.7, 0.85, 2.0, 1.65),
]
# Doorways: (axis of the wall, where the wall is, from, to)
DOORS_OUT = {"front": (9.3, 11.3), "back": (9.4, 11.2), "side": (4.8, 6.6)}


def _holes(side):
    return [(at - wide / 2, at + wide / 2, z, z + high) for s, at, z, wide, high in WINDOWS if s == side]


def _run(m, axis, at, ends, thick, holes, out, rooms, low_is_out, caps=(True, True), z0=-0.12, z1=CEILING):
    """An outer wall whose room side changes with the rooms along it: rooms are (to, look), from ends[0] on."""
    a = ends[0]
    for n, (to, look) in enumerate(rooms):
        low, high = (out, look) if low_is_out else (look, out)
        inside = [(max(h[0], a), min(h[1], to), h[2], h[3]) for h in holes if h[1] > a and h[0] < to]
        m.side(axis, at, a, to, thick, z0, z1, inside, low, high, EDGE, (caps[0] and n == 0, caps[1] and n == len(rooms) - 1))
        a = to


def walls_out(m):
    front, back, side = DOORS_OUT["front"], DOORS_OUT["back"], DOORS_OUT["side"]
    _run(m, "x", 0.0, (0.0, LONG), OUTER, _holes("S") + [(*front, FLOOR, DOOR)], PLASTER,
         [(7.68, KITCHEN), (12.98, HALL), (22.48, LIVING), (LONG, DINING)], True, (False, False))
    _run(m, "y", 0.0, (0.0, DEEP), OUTER, _holes("W"), PLASTER, [(5.48, KITCHEN), (DEEP, BED)], True, (False, False))
    _run(m, "x", DEEP - OUTER, (0.0, WING + OUTER), OUTER, _holes("N") + [(*back, FLOOR, DOOR)], PLASTER,
         [(7.68, BED), (12.98, HALL), (WING + OUTER, LIVING)], False, (False, False))
    _run(m, "y", LONG - OUTER, (0.0, WING_BACK), OUTER, _holes("E") + [(*side, FLOOR, DOOR)], PLASTER, [(8.08, DINING), (WING_BACK, BATH)], False, (False, False))
    _run(m, "x", WING_BACK - OUTER, (WING, LONG), OUTER, _holes("B"), PLASTER, [(22.48, CHILD), (LONG, BATH)], False, (False, False))
    _run(m, "y", WING, (DEEP, WING_BACK), OUTER, [], PLASTER, [(WING_BACK, CHILD)], True, (False, False))
    # the stone foot of the house
    for x0, y0, x1, y1 in ((-0.05, -0.05, 9.3, 0.0), (11.3, -0.05, LONG + 0.05, 0.0), (-0.05, 0.0, 0.0, DEEP + 0.05), (0.0, DEEP, 9.4, DEEP + 0.05), (11.2, DEEP, WING, DEEP + 0.05),
                           (WING - 0.05, DEEP + 0.05, WING, WING_BACK + 0.05), (WING, WING_BACK, LONG + 0.05, WING_BACK + 0.05), (LONG, 0.0, LONG + 0.05, 4.8), (LONG, 6.6, LONG + 0.05, WING_BACK)):
        m.box("@village_Wall_Stone/1.4", x0, y0, -0.12, x1, y1, 0.42)


def walls_in(m):
    top = (FLOOR, DOOR)
    m.side("x", 5.4, 0.3, 7.6, INNER, FLOOR, CEILING, [], KITCHEN, BED, EDGE)
    # kitchen and bedroom | hall
    m.side("y", 7.6, 0.3, 5.48, INNER, FLOOR, CEILING, [(2.0, 3.7, *top)], KITCHEN, HALL, EDGE, (True, False))
    m.side("y", 7.6, 5.48, 10.9, INNER, FLOOR, CEILING, [(7.4, 9.1, *top)], BED, HALL, EDGE, (False, True))
    # hall | living room
    m.side("y", 12.9, 0.3, 10.9, INNER, FLOOR, CEILING, [(3.6, 5.8, *top), (8.6, 10.3, *top)], HALL, LIVING, EDGE)
    # living room and children's room | dining room and bathroom
    m.side("y", 22.4, 0.3, 8.08, INNER, FLOOR, CEILING, [(0.9, 3.1, *top)], LIVING, DINING, EDGE, (True, False))
    m.side("y", 22.4, 8.08, 10.98, INNER, FLOOR, CEILING, [], LIVING, BATH, EDGE, (False, False))
    m.side("y", 22.4, 10.98, 15.5, INNER, FLOOR, CEILING, [(12.4, 14.1, *top)], CHILD, BATH, EDGE, (False, True))
    m.side("x", 8.0, 22.56, 27.4, INNER, FLOOR, CEILING, [(24.2, 25.9, *top)], DINING, BATH, EDGE)
    m.side("x", 10.9, 17.0, 22.4, INNER, FLOOR, CEILING, [(18.6, 20.3, *top)], LIVING, CHILD, EDGE)
    # skirting boards
    for x0, y0, x1, y1 in ((0.3, 0.3, 7.6, 5.4), (0.3, 5.56, 7.6, 10.9), (7.76, 0.3, 12.9, 10.9), (13.06, 0.3, 22.4, 10.9), (22.56, 0.3, 27.4, 8.0), (17.0, 11.06, 22.4, 15.5)):
        t, z = 0.025, FLOOR + 0.12
        for a, b, axis, at in ((x0, x1, "x", y0), (x0, x1, "x", y1 - t), (y0, y1, "y", x0), (y0, y1, "y", x1 - t)):
            for c, d in _between_doors(axis, at, a, b):
                m.box("~trim_brown", *((c, at, FLOOR, d, at + t, z) if axis == "x" else (at, c, FLOOR, at + t, d, z)), "b")


def _between_doors(axis, at, a, b):
    """What is left of a room's edge between a and b without the doorways in it."""
    openings = {"x": [(0.0, 9.3, 11.3), (11.05, 9.4, 11.2), (8.08, 24.2, 25.9), (10.98, 18.6, 20.3)],
                "y": [(7.68, 2.0, 3.7), (7.68, 7.4, 9.1), (12.98, 3.6, 5.8), (12.98, 8.6, 10.3), (22.48, 0.9, 3.1), (22.48, 12.4, 14.1), (27.55, 4.8, 6.6)]}[axis]
    cuts = sorted((c, d) for w, c, d in openings if abs(w - at) < 0.32 and d > a and c < b)
    spans = []
    for c, d in cuts:
        spans.append((a, c))
        a = d
    spans.append((a, b))
    return [(c, d) for c, d in spans if d - c > 0.05]


def floors(m):
    outline = [(0.05, 0.05), (LONG - 0.05, 0.05), (LONG - 0.05, WING_BACK - 0.05), (WING + 0.05, WING_BACK - 0.05), (WING + 0.05, DEEP - 0.05), (0.05, DEEP - 0.05)]
    m.floor("@street_Parquet/2.4", outline, FLOOR, 0.3)
    for look, x0, y0, x1, y1 in (("@street_Tile_Kitchen/1.6", 0.3, 0.3, 7.68, 5.4), ("@street_Tile_Bath/1.1", 22.48, 8.08, 27.4, 15.5)):
        m.floor(look, [(x0, y0), (x1, y0), (x1, y1), (x0, y1)], FLOOR + 0.007)


def ceiling(m):
    m.box("white", 0.1, 0.1, CEILING, LONG - 0.1, DEEP - 0.1, CEILING + 0.1)
    m.box("white", WING + 0.1, DEEP - 0.1, CEILING, LONG - 0.1, WING_BACK - 0.1, CEILING + 0.1)


SLOPE = 3.4 / 5.6
EAVES = 3.33
OVER = 0.55       # how far the roof reaches over the walls


def roof(m):
    tiles, under = "@village_Roof_Red/2.2", "wood_light"
    low, ridge, wing_ridge = EAVES - OVER * SLOPE, EAVES + 5.6 * SLOPE, EAVES + 5.5 * SLOPE
    x0, x1, t = -OVER, LONG + OVER, 0.12
    m.slab(tiles, (x0, -OVER, low), (x1, -OVER, low), (x1, 5.6, ridge), (x0, 5.6, ridge), t, under)
    m.slab(tiles, (x1, DEEP + OVER, low), (x0, DEEP + OVER, low), (x0, 5.6, ridge), (x1, 5.6, ridge), t, under)
    middle, back = (WING + LONG) / 2, WING_BACK + OVER
    meet = 5.6 + (ridge - wing_ridge) / SLOPE
    m.slab(tiles, (WING - OVER, back, low), (WING - OVER, DEEP + OVER, low), (middle, meet, wing_ridge), (middle, back, wing_ridge), t, under)
    m.slab(tiles, (LONG + OVER, DEEP + OVER, low), (LONG + OVER, back, low), (middle, back, wing_ridge), (middle, meet, wing_ridge), t, under)
    # ridge tiles, the boards along the gables, gutters
    m.cylinder("brick", (x0, 5.6, ridge - 0.02), (1, 0, 0), 0.13, x1 - x0, sides=6)
    m.cylinder("brick", (middle, meet - 0.4, wing_ridge - 0.02), (0, 1, 0), 0.13, back - meet + 0.4, sides=6)
    for x in (x0, x1):
        for y in (-OVER, DEEP + OVER):
            m.beam("trim", (x, y, low - 0.1), (x, 5.6, ridge - 0.1), 0.05, 0.24)
    for x in (WING - OVER, LONG + OVER):
        m.beam("trim", (x, back, low - 0.1), (middle, back, wing_ridge - 0.1), 0.05, 0.24)
    for start, end in (((x0, -OVER - 0.05), (x1, -OVER - 0.05)), ((x0, DEEP + OVER + 0.05), (WING - OVER, DEEP + OVER + 0.05)),
                       ((WING - OVER - 0.05, DEEP + OVER), (WING - OVER - 0.05, back)), ((LONG + OVER + 0.05, DEEP + OVER), (LONG + OVER + 0.05, back))):
        m.tube("silver", [(*start, low - 0.09), (*end, low - 0.09)], 0.06, 6)


def gables(m):
    look = "@village_Wood_Planks/1.8"
    rise = EAVES + 5.6 * SLOPE - 0.13
    end = [(0.0, CEILING), (DEEP, CEILING), (DEEP, EAVES - 0.1), (DEEP / 2, rise), (0.0, EAVES - 0.1)]
    with m.at(0, 0, 0, yaw=90):     # along y, seen from the west and the east
        m.prism(look, end, -OUTER, 0.0)
        m.prism(look, end, -LONG, -LONG + OUTER)
    middle = (WING + LONG) / 2
    m.prism(look, [(WING, CEILING), (LONG, CEILING), (LONG, EAVES - 0.1), (middle, EAVES + 5.5 * SLOPE - 0.13), (WING, EAVES - 0.1)], WING_BACK - OUTER, WING_BACK)
    # an attic window in each
    for x, y, yaw in ((0.0, DEEP / 2, -90), (LONG, DEEP / 2, 90), (middle, WING_BACK, 180)):
        with m.at(x, y, 4.35, yaw=yaw):
            m.box("trim", -0.5, -0.04, -0.06, 0.5, 0.0, 0.96)
            m.box("*screen", -0.42, -0.05, 0.02, 0.42, -0.04, 0.88)
            m.box("trim", -0.03, -0.06, 0.02, 0.03, -0.05, 0.88)
            m.box("trim", -0.42, -0.06, 0.42, 0.42, -0.05, 0.48)


def chimney(m):
    m.box("@industrial_Building_Brick/1.6", -0.36, -0.36, 0, 0.36, 0.36, 2.0)
    m.box("concrete", -0.44, -0.44, 2.0, 0.44, 0.44, 2.12)
    m.cylinder("pot", (0, 0, 2.12), (0, 0, 1), 0.17, 0.35, sides=8, top=0.14)


def porch(m, wide=4.4, deep=2.1):
    """Before the front door: a wooden floor and a little roof on two carved posts; its back edge at y = 0."""
    m.box("@village_Wood_Planks/1.5", -wide / 2, -deep, -0.1, wide / 2, 0.0, FLOOR)
    for x in (-wide / 2 + 0.12, wide / 2 - 0.12):
        m.box("trim", x - 0.07, -deep + 0.08, FLOOR, x + 0.07, -deep + 0.22, 2.62)
        m.box("trim", x - 0.1, -deep + 0.05, FLOOR, x + 0.1, -deep + 0.25, FLOOR + 0.3)
        m.beam("trim", (x, -deep + 0.15, 2.2), (x, -deep + 0.75, 2.62), 0.06, 0.08)
        m.box("trim", x - 0.05, -deep + 0.2, 2.62, x + 0.05, 0.0, 2.72)
    m.box("trim", -wide / 2, -deep + 0.08, 2.6, wide / 2, -deep + 0.22, 2.74)
    m.slab("@village_Roof_Red/2.2", (-wide / 2 - 0.25, -deep - 0.25, 2.72), (wide / 2 + 0.25, -deep - 0.25, 2.72), (wide / 2 + 0.25, 0.0, 3.12), (-wide / 2 - 0.25, 0.0, 3.12), 0.09, "wood_light")


def step(m, wide=2.4, deep=1.1):
    """A stone step before a door, with a small tin roof over it."""
    m.box("@village_Wall_Stone/1.4", -wide / 2, -deep, -0.1, wide / 2, 0.0, FLOOR)
    m.slab("trim_green", (-wide / 2 + 0.1, -0.95, 2.62), (wide / 2 - 0.1, -0.95, 2.62), (wide / 2 - 0.1, 0.0, 2.92), (-wide / 2 + 0.1, 0.0, 2.92), 0.05, "wood_light")
    for x in (-wide / 2 + 0.25, wide / 2 - 0.25):
        m.beam("wood_dark", (x, -0.02, 2.2), (x, -0.8, 2.6), 0.06, 0.06)


def number(m, name="number_7"):
    m.box("dark", -0.16, -0.03, -0.16, 0.16, 0.0, 0.16)
    m.card("@street_Signs/fit", (0, -0.032, 0), (1, 0, 0), UP, 0.31, 0.31, uv(name))


def street_name(m):
    m.box("dark", -0.52, -0.03, -0.14, 0.52, 0.0, 0.14)
    m.card("@street_Signs/fit", (0, -0.032, 0), (1, 0, 0), UP, 1.02, 0.255, uv("street"))


# ------------------------------------------------------------------------------------------------ the abandoned house

RUIN_WIDE, RUIN_DEEP, BRICKS = 16.6, 25.0, 0.35
UPSTAIRS = 3.45                       # the floor over the two front rooms
RUIN_FLOOR = 0.1
OLD = "@street_Old_Wall/4.5"
FRONT, BACK = 8.2, 16.6               # the inner walls across the house
RUIN_BOARDED = [("S", 2.9, 1.0), ("S", 13.0, 1.0), ("W", 3.2, 1.0), ("W", 21.0, 1.0)]   # windows with boards over them, 1.8 x 1.4


def bites(start, end, low, top, seed, whole=None, step=(0.5, 1.1), hard=0.55):
    """Pieces that have come off the top of a wall: holes from a wandering height (low..top) up to the wall's own top
    (whole; as high as `top` when not given)."""
    dice = random.Random(seed)
    found, a = [], start
    high = dice.uniform(low, top)
    whole = whole or top
    while a < end - 1e-6:
        b = min(end, a + dice.uniform(*step))
        if end - b < 0.3:
            b = end
        high = min(top, max(low, high + dice.uniform(-hard, hard)))
        if whole - high > 0.08:
            found.append((a, b, round(high / 0.15) * 0.15, whole))
        a = b
    return found


def _windows(side, wide=1.8, high=1.4):
    return [(at - wide / 2, at + wide / 2, z, z + high) for s, at, z in RUIN_BOARDED if s == side]


def ruin_walls(m):
    z0, brick = -0.12, "@industrial_Building_Brick/2.2"
    top = 3.2
    door = (RUIN_FLOOR, 2.45)
    m.side("x", 0.0, 0.0, RUIN_WIDE, BRICKS, z0, top, _windows("S") + [(6.8, 8.8, *door)], OLD, OLD, brick, (False, False))
    # the long sides: whole under the upper floor, broken behind it
    west = _windows("W") + [(10.4, 12.8, RUIN_FLOOR, 2.7), (14.3, 15.7, 1.0, 2.3)]
    east = [(5.4, 7.6, RUIN_FLOOR, 2.6), (13.3, 15.1, 1.0, 2.4), (17.2, 19.2, *door), (21.6, 23.4, 1.0, 2.4)]
    m.side("y", 0.0, 0.0, 8.45, BRICKS, z0, top, west, OLD, OLD, brick, (False, False))
    m.side("y", RUIN_WIDE - BRICKS, 0.0, 8.45, BRICKS, z0, top, east, OLD, OLD, brick, (False, False))
    m.side("y", 0.0, 8.45, RUIN_DEEP, BRICKS, z0, 4.0, west + bites(8.45, RUIN_DEEP, 2.95, 4.0, 4), OLD, OLD, brick, (True, False))
    m.side("y", RUIN_WIDE - BRICKS, 8.45, RUIN_DEEP, BRICKS, z0, 4.0, east + bites(12.9, RUIN_DEEP, 2.75, 4.0, 9), OLD, OLD, brick, (True, False))
    m.side("x", RUIN_DEEP - BRICKS, 0.0, RUIN_WIDE, BRICKS, z0, 4.0, [(3.0, 5.4, RUIN_FLOOR, 2.7), (11.0, 12.8, 1.0, 2.4)] + bites(0.0, RUIN_WIDE, 2.95, 4.0, 12), OLD, OLD, brick, (False, False))
    # concrete beams over the openings
    t = 0.02
    for a, b, z in ((6.8, 8.8, 2.45), (2.0, 3.8, 2.4), (12.1, 13.9, 2.4)):
        m.box("concrete_dark", a - 0.2, -t, z, b + 0.2, BRICKS + t, z + 0.18)
    for a, b, z in ((3.0, 5.4, 2.7), (11.0, 12.8, 2.4)):
        m.box("concrete_dark", a - 0.2, RUIN_DEEP - BRICKS - t, z, b + 0.2, RUIN_DEEP + t, z + 0.18)
    for x, spans in ((0.0, ((2.3, 4.1, 2.4), (20.1, 21.9, 2.4), (10.4, 12.8, 2.7), (14.3, 15.7, 2.3))),
                     (RUIN_WIDE - BRICKS, ((5.4, 7.6, 2.6), (13.3, 15.1, 2.4), (17.2, 19.2, 2.45), (21.6, 23.4, 2.4)))):
        for a, b, z in spans:
            m.box("concrete_dark", x - t, a - 0.2, z, x + BRICKS + t, b + 0.2, z + 0.18)


def ruin_walls_in(m):
    z0, brick = RUIN_FLOOR, "@industrial_Building_Brick/2.2"
    a, b = BRICKS, RUIN_WIDE - BRICKS
    m.side("x", FRONT, a, b, 0.25, z0, 3.2, [(3.2, 5.2, z0, 2.5), (11.6, 13.6, z0, 2.5)], OLD, OLD, brick)
    m.side("y", 9.6, a, FRONT, 0.25, z0, 3.2, [(4.6, 6.4, z0, 2.5)], OLD, OLD, brick)
    m.side("x", BACK, a, b, 0.25, z0, 3.3, [(7.4, 9.6, z0, 2.5), (13.6, 15.2, z0, 2.5)] + bites(a, 7.0, 1.4, 3.3, 21) + bites(7.0, 10.0, 2.75, 3.3, 22) + bites(10.0, 13.2, 1.2, 2.9, 25, 3.3) + bites(13.2, b, 2.75, 3.3, 26), OLD, OLD, brick)
    for c, d in ((7.4, 9.6), (13.6, 15.2)):
        m.box("concrete_dark", c - 0.2, BACK - 0.02, 2.5, d + 0.2, BACK + 0.27, 2.68)
    m.side("y", 6.6, BACK + 0.25, RUIN_DEEP - BRICKS, 0.25, z0, 3.0, [(20.6, 22.6, z0, 3.0)] + bites(BACK + 0.25, 20.6, 2.2, 3.0, 23) + bites(22.6, RUIN_DEEP - BRICKS, 1.2, 2.6, 24, 3.0), OLD, OLD, brick)


def ruin_floor(m):
    m.floor("@street_Old_Floor/3.5", [(0.05, 0.05), (RUIN_WIDE - 0.05, 0.05), (RUIN_WIDE - 0.05, RUIN_DEEP - 0.05), (0.05, RUIN_DEEP - 0.05)], RUIN_FLOOR, 0.25)
    # what is left of the wooden floor in the two front rooms
    for x0, y0, x1, y1 in ((0.35, 0.35, 5.6, 5.0), (9.85, 0.35, 16.25, 4.4)):
        m.floor("@street_Old_Planks/2.2", [(x0, y0), (x1, y0), (x1, y1 - 0.7), (x1 - 1.1, y1), (x0 + 1.4, y1 - 0.3), (x0, y1)], RUIN_FLOOR + 0.02, 0.02)


def ruin_upstairs(m):
    """The floor over the front rooms; its north-west corner has fallen in."""
    top, low = UPSTAIRS, 3.2
    outline = [(0.0, 0.0), (RUIN_WIDE, 0.0), (RUIN_WIDE, 8.45), (4.7, 8.45), (4.1, 7.3), (3.0, 6.9), (2.6, 5.7), (1.1, 5.2), (0.0, 5.3)]
    m.floor("@street_Old_Planks/2.4", outline, top, top - low, "concrete_dark")
    n = len(outline)
    m.add("plaster", [(x, y, low) for x, y in outline], [tuple(reversed(range(n)))])
    dice = random.Random(3)
    for x, y in ((4.4, 7.8), (3.5, 7.0), (2.8, 6.3), (1.8, 5.4), (0.6, 5.25)):      # bent iron rods stick out where it broke
        m.tube("rust", [(x + 0.2, y - 0.2, 3.3), (x - 0.25, y + 0.3, 3.32), (x - 0.5 + dice.uniform(-0.1, 0.1), y + 0.6, 3.1)], 0.015, 4)


def ruin_parapet(m):
    """What still stands of the upper storey's walls: cover up there, with gaps to look through."""
    z, top, brick = UPSTAIRS, 5.4, "@industrial_Building_Brick/2.2"
    low = z + 0.45
    m.side("x", 0.0, 0.0, RUIN_WIDE, BRICKS, z, top, bites(0.0, 2.6, z + 0.9, top, 31) + [(2.6, 4.4, z + 0.6, top)] + bites(4.4, 7.0, z + 1.0, z + 1.9, 32, top) + [(7.0, 8.8, z + 0.3, top)]
           + bites(8.8, 12.0, low, z + 1.2, 33, top) + [(12.0, 13.8, z + 0.6, top)] + bites(13.8, RUIN_WIDE, z + 1.0, top, 34), OLD, OLD, brick, (False, False))
    m.side("y", 0.0, 0.0, 5.2, BRICKS, z, top, bites(0.9, 5.2, z + 0.3, z + 1.3, 35, top), OLD, OLD, brick, (False, True))
    m.side("y", RUIN_WIDE - BRICKS, 0.0, 8.45, BRICKS, z, top, bites(1.2, 8.45, z + 0.6, z + 1.6, 36, top), OLD, OLD, brick, (False, True))


def ruin_stairs(m, wide=1.85, long=4.4):
    """Concrete stairs up to the upper floor; they rise towards -y and end there at y = 0."""
    n = 12
    rise, go = (UPSTAIRS - RUIN_FLOOR) / n, long / n
    for k in range(n):
        m.box("concrete" if k % 2 else "concrete_dark", 0.0, k * go, 0.0, wide, (k + 1) * go, UPSTAIRS - RUIN_FLOOR - k * rise, "b" + ("y" if k else ""))


def graffiti(m, name="graffiti_1", wide=3.2):
    m.card("~@street_Decal_Graffiti/fit", (0, 0, 0), (1, 0, 0), UP, wide, wide * 192 / 512, uv(name))


# ------------------------------------------------------------------------------------------------ behind the walls round the map

def back_house(m, long=9.0, deep=7.0, storeys=1, paint="@village_House_Plaster/2.6", tiles="@village_Roof_Slate/2.2", seed=1):
    """A house nobody can go to, seen over the walls: a plain box with windows and a roof."""
    high = 0.5 + 2.8 * storeys
    m.box(paint, -long / 2, 0.0, -0.1, long / 2, deep, high, "b")
    rise, over = deep / 2 * 0.75, 0.45
    low = high - over * 0.75
    m.slab(tiles, (-long / 2 - over, -over, low), (long / 2 + over, -over, low), (long / 2 + over, deep / 2, high + rise), (-long / 2 - over, deep / 2, high + rise), 0.1, "wood_dark")
    m.slab(tiles, (long / 2 + over, deep + over, low), (-long / 2 - over, deep + over, low), (-long / 2 - over, deep / 2, high + rise), (long / 2 + over, deep / 2, high + rise), 0.1, "wood_dark")
    with m.at(0, 0, 0, yaw=90):
        for x in (-long / 2, long / 2):
            m.prism(paint, [(0.0, high), (deep, high), (deep / 2, high + rise - 0.06)], -x - 0.02, -x + 0.02)
    dice = random.Random(seed)
    n = max(2, int(long / 2.6))
    for storey in range(storeys):
        z = 1.35 + storey * 2.8
        for k in range(n):
            x = -long / 2 + long * (k + 0.5) / n
            m.box("trim", x - 0.56, -0.05, z - 0.08, x + 0.56, 0.0, z + 1.28)
            m.box("*screen" if dice.random() < 0.7 else "curtain", x - 0.46, -0.065, z + 0.02, x + 0.46, -0.05, z + 1.18)
            m.box("trim", x - 0.03, -0.08, z + 0.02, x + 0.03, -0.065, z + 1.18)
            m.box("trim", x - 0.46, -0.08, z + 0.74, x + 0.46, -0.065, z + 0.79)
    m.box("@industrial_Building_Brick/1.6", long * 0.22, deep * 0.3, high, long * 0.22 + 0.6, deep * 0.3 + 0.6, high + rise + 0.9)


def shop(m):
    """The village shop, shut because of the accident."""
    back_house(m, 10.0, 6.0, 1, "@village_House_Plaster_Ochre/2.6", "@village_Roof_Brown/2.2", 6)
    m.box("trim_blue", -3.2, -0.12, 3.35, 3.2, -0.02, 4.4)
    m.card("@street_Signs/fit", (0, -0.13, 3.87), (1, 0, 0), UP, 6.2, 0.98, uv("shop"))


def shed(m, long=3.4, deep=2.6, paint="@village_Wood_Planks/1.6", roof="@industrial_Metal_Roof/1.8"):
    """A garden shed with a sloping tin roof; its door is shut."""
    m.box(paint, -long / 2, -deep, -0.1, long / 2, 0.0, 2.15, "bt")
    with m.at(0, 0, 0, yaw=90):
        for x in (-long / 2, long / 2):
            m.prism(paint, [(-deep, 2.15), (0.0, 2.15), (0.0, 2.75)], -x - (0.06 if x > 0 else 0.0), -x + (0.0 if x > 0 else 0.06))
    m.box(paint, -long / 2, -0.06, 2.15, long / 2, 0.0, 2.75)
    m.slab(roof, (-long / 2 - 0.2, -deep - 0.3, 2.11), (long / 2 + 0.2, -deep - 0.3, 2.11), (long / 2 + 0.2, 0.2, 2.84), (-long / 2 - 0.2, 0.2, 2.84), 0.06, "wood_dark")
    m.box("wood_dark", -0.55, -deep - 0.04, 0.0, 0.45, -deep, 1.95)
    m.box("steel", 0.25, -deep - 0.07, 0.95, 0.36, -deep - 0.04, 1.1)
    m.box("*screen", 0.8, -deep - 0.03, 1.1, 1.4, -deep, 1.6)


def garage(m):
    """A tin garage, its roller door shut."""
    m.box("@industrial_Container_Green/1.8", -1.6, 0.0, -0.05, 1.6, 5.4, 2.4, "b")
    m.box("@industrial_Roller_Door/fit", -1.35, -0.04, 0.0, 1.35, 0.0, 2.15)
    m.slab("@industrial_Metal_Roof/1.8", (-1.75, -0.15, 2.4), (0.0, -0.15, 2.75), (0.0, 5.55, 2.75), (-1.75, 5.55, 2.4), 0.05)
    m.slab("@industrial_Metal_Roof/1.8", (0.0, -0.15, 2.75), (1.75, -0.15, 2.4), (1.75, 5.55, 2.4), (0.0, 5.55, 2.75), 0.05)
    m.prism("@industrial_Container_Green/1.8", [(-1.6, 2.38), (1.6, 2.38), (0.0, 2.7)], 0.0, 0.05)
    m.prism("@industrial_Container_Green/1.8", [(-1.6, 2.38), (1.6, 2.38), (0.0, 2.7)], 5.35, 5.4)


def register():
    recipe("House_A_Walls", walls_out)
    recipe("House_A_Walls_Inside", walls_in)
    recipe("House_A_Floor", floors)
    recipe("House_A_Ceiling", ceiling)
    recipe("House_A_Roof_Ceiling", roof)
    recipe("House_A_Gables_Ceiling", gables)
    recipe("House_A_Chimney_Ceiling", chimney)
    recipe("House_A_Porch", porch)
    recipe("House_A_Step", step)
    recipe("House_Number_7", number)
    recipe("House_Number_9", number, name="number_9")
    recipe("Street_Name", street_name)
    recipe("Ruin_Walls", ruin_walls)
    recipe("Ruin_Walls_Inside", ruin_walls_in)
    recipe("Ruin_Floor", ruin_floor)
    recipe("Ruin_Upstairs_Ceiling", ruin_upstairs)
    recipe("Ruin_Parapet_Ceiling", ruin_parapet)
    recipe("Ruin_Stairs", ruin_stairs)
    recipe("Graffiti_1", graffiti)
    recipe("Graffiti_2", graffiti, name="graffiti_2")
    recipe("Back_House_White", back_house, seed=1)
    recipe("Back_House_Brick", back_house, long=11.0, deep=7.5, paint="@industrial_Building_Brick/2.4", tiles="@village_Roof_Brown/2.2", seed=2)
    recipe("Back_House_Tall", back_house, long=12.0, deep=8.0, storeys=2, paint="@village_House_Plaster_Ochre/2.6", tiles="@village_Roof_Red/2.2", seed=3)
    recipe("Shop", shop)
    recipe("Shed", shed)
    recipe("Garage", garage)


__all__ = ["register", "WINDOWS", "FLOOR", "CEILING", "UPSTAIRS", "RUIN_FLOOR", "RUIN_BOARDED", "math"]
