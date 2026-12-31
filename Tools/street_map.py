"""Builds the Street map (Art/Blender/street_built.blend) from the owner's drawing, Tools/street/drawing.jpg:

    blender -b --factory-startup --python Tools/street_map.py

This is how Street began (1.22.11 to 1.22.14). The game's Street is the owner's own file since 1.22.15,
Art/Blender/street_map.blend: this map with things added and moved by hand. This script does not touch that file.

A street with a bend, a heap of crashed cars on it that nobody gets through (but one can just make out who runs behind
it), a house with bombsite A in its living room, a lorry with bombsite B in its cargo body, an abandoned house, two
orchards, and fences half as high as a person. Every thing is a model of its own (Tools/street/), made once and placed
as often as needed; Tools/street_models.py saves each of them as a .blend of its own.

The drawing is 1280 x 912 pixels, one of them 7 cm here: spot() turns a place on it into metres (x east, y north).
Everything is placed below by hand, region by region. A change made in Blender is lost when this script runs again.
"""
import math
import os
import random
import sys

import bpy

TOOLS = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.dirname(TOOLS)
sys.path.append(TOOLS)
BLEND = os.path.join(PROJECT, "Art", "Blender", "street_built.blend")

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=BLEND)     # the pictures are found next to it

from street import furniture, houses, lorry, nature, signs, textures, things, vehicles  # noqa: E402
from street.kit import COUNTS, MESHES, Model, collection, frame, group, place, recipe  # noqa: E402

SCALE = 0.07
ROAD = -0.12                    # the street lies a kerb's height under the yards


def spot(px, py):
    return (px - 640) * SCALE, (456 - py) * SCALE


# ------------------------------------------------------------------------------------------------ the street's lines

NORTH = [(-48.0, 18.37), (-1.4, -3.43), (48.0, -6.19)]      # its northern edge, west to east
SOUTH = [(-48.0, 3.37), (-4.2, -19.88), (48.0, -22.34)]     # its southern edge
PAVEMENT = 2.2
EAST, NORTH_END, SOUTH_END = 45.3, 33.0, -32.3              # the walls round the map


def aside(line, by):
    """The line moved to its left by this much (metres)."""
    moved = []
    for i, p in enumerate(line):
        a, b = line[max(i - 1, 0)], line[min(i + 1, len(line) - 1)]
        if 0 < i < len(line) - 1:
            d0, d1 = _way(a, p), _way(p, b)
            n = (-(d0[1] + d1[1]), d0[0] + d1[0])
            size = math.hypot(*n)
            n = (n[0] / size, n[1] / size)
            much = by / (n[0] * -d0[1] + n[1] * d0[0])
        else:
            d = _way(a, b) if i == 0 else _way(a, p)
            n, much = (-d[1], d[0]), by
        moved.append((p[0] + n[0] * much, p[1] + n[1] * much))
    return moved


def _way(a, b):
    size = math.hypot(b[0] - a[0], b[1] - a[1])
    return (b[0] - a[0]) / size, (b[1] - a[1]) / size


def at(line, x):
    """The point of a west-to-east line at this x."""
    for a, b in zip(line, line[1:]):
        if x <= b[0] or b is line[-1]:
            return x, a[1] + (b[1] - a[1]) * (x - a[0]) / (b[0] - a[0])


def part(line, x0, x1):
    """The line's stretch between two x."""
    return [at(line, x0)] + [p for p in line if x0 < p[0] < x1] + [at(line, x1)]


def yaw_of(a, b):
    return math.degrees(math.atan2(b[1] - a[1], b[0] - a[0]))


def one(name, build, z=0.0, **more):
    """A model that stands on the map once, in the map's own coordinates."""
    recipe(name, build)
    return place(name, z=z, alone=True, **more)


# ------------------------------------------------------------------------------------------------ ground, road, pavements

GRASS, DIRT = "@village_Ground_Grass/4", "@village_Ground_Dirt/3.2"


def ground(m):
    m.floor(GRASS, NORTH + [(48.0, 35.6), (-48.0, 35.6)], 0.0)
    m.floor(GRASS, SOUTH + [(48.0, -35.0), (-48.0, -35.0)], 0.0)


def road(m):
    m.floor("@industrial_Road_Asphalt/5", NORTH + SOUTH[::-1], ROAD)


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


def road_marks(m):
    """The line in the middle, broken where the wrecks lie, and the crossing before the house."""
    middle = [((a[0] + b[0]) / 2, (a[1] + b[1]) / 2) for a, b in zip(NORTH, SOUTH)]
    z = ROAD + 0.012
    for a, b in zip(middle, middle[1:]):
        long = math.hypot(b[0] - a[0], b[1] - a[1])
        with m.at(*a, 0.0, yaw=yaw_of(a, b)):
            for n in range(int(long / 5.0)):
                x = 1.0 + n * 5.0
                m.floor("road_white", [(x, -0.07), (x + 2.6, -0.07), (x + 2.6, 0.07), (x, 0.07)], z)
    with m.at(*at(middle, -33.6), 0.0, yaw=yaw_of(*middle[:2])):
        for n in range(13):
            y = -6.6 + n * 1.1
            m.floor("road_white", [(-1.6, y - 0.28), (1.6, y - 0.28), (1.6, y + 0.28), (-1.6, y + 0.28)], z + 0.002)


def patch(look, points, z=0.012):
    def build(m):
        m.floor(look, points, z)
    return build


def lay_ground():
    with group("Ground"):
        one("Ground", ground)
        one("Street_Asphalt", road)
        one("Pavement_North", pavement(NORTH, 1))
        one("Pavement_South", pavement(SOUTH, -1))
        one("Decal_Road_Marks", road_marks)
        one("Orchard_Ground_East", patch("@street_Orchard_Ground/6", [spot(935, 243), (44.9, spot(0, 248)[1]), (44.9, -3.2), spot(912, 497)]))
        one("Orchard_Ground_South", patch("@street_Orchard_Ground/6", [spot(535, 794), spot(800, 783), spot(1090, 791), spot(1240, 806), spot(1236, 916), spot(527, 916)]))
        one("Path_House_East", patch(DIRT, [(-13.4, 12.2), (-12.2, 10.6), (-8.2, 8.2), (-4.4, 7.7), (-1.3, 14.2), (-1.3, 15.9), (-4.6, 10.4), (-8.0, 10.6), (-10.8, 13.4), (-12.1, 18.2), (-13.0, 17.4)]))
        one("Path_Ruin_South", patch(DIRT, [(-3.4, -1.1), (-1.0, 0.0), (4.6, 0.7), (5.4, 2.9), (7.6, 2.9), (8.6, 0.6), (16.0, 0.4), (17.2, -2.2), (28.4, -2.8), (26.0, -0.4), (19.0, 2.6), (18.6, 14.0), (22.0, 17.2), (16.2, 23.4),
                                                (15.3, 22.1), (15.3, 20.1), (16.2, 18.4), (16.2, 3.4), (12.0, 1.8), (4.4, 2.1), (-2.4, 0.4)]))
        one("Yard_Terrorists", patch(DIRT, [(21.6, 17.6), (24.0, 16.0), (33.0, 15.7), (39.4, 16.0), (43.6, 19.8), (44.6, 24.4), (42.6, 29.8), (36.0, 31.8), (24.6, 31.8), (21.7, 29.6), (15.4, 30.9), (-3.0, 31.1),
                                               (-3.2, 29.2), (15.4, 29.0), (20.6, 27.0)]))
        one("Yard_SWAT", patch(DIRT, [(-43.6, -18.4), (-39.8, -12.8), (-39.2, -5.0), (-31.2, -8.6), (-22.0, -12.4), (-17.6, -15.0), (-16.2, -20.8), (-8.0, -23.8), (-6.8, -26.6), (-17.6, -25.4), (-20.6, -30.6), (-40.8, -29.6)]))


# ------------------------------------------------------------------------------------------------ fences and the walls round the map

def fence(line, kinds, back=False):
    """Fence pieces along a line from west to east, pickets to its right (the street, seen from the north); back: to
    its left. kinds: (up to this x, model)."""
    points = line[::-1] if back else line
    for a, b in zip(points, points[1:]):
        long = math.hypot(b[0] - a[0], b[1] - a[1])
        if long < 0.3:
            continue
        n = math.ceil(long / 2.0 - 0.02)
        way = _way(a, b)
        for k in range(n):
            x, y = a[0] + way[0] * long * k / n, a[1] + way[1] * long * k / n
            kind = next(model for to, model in kinds if x <= to)
            place(kind, x, y, 0.0, yaw_of(a, b))
    place("Fence_Post", *points[-1], 0.0, yaw_of(points[-2], points[-1]))


def panels(model, start, end, long=3.0):
    """Wall panels from start to end, their faces to the right of that way."""
    size = math.hypot(end[0] - start[0], end[1] - start[1])
    n = math.ceil(size / long - 0.01)
    way = _way(start, end)
    for k in range(n):
        place(model, start[0] + way[0] * size * k / n, start[1] + way[1] * size * k / n, 0.0, yaw_of(start, end))


def fences():
    north, south = aside(NORTH, PAVEMENT + 0.12), aside(SOUTH, -PAVEMENT - 0.12)
    x = lambda px: (px - 640) * SCALE  # noqa: E731
    green, blue, wood, old = "Fence_Green", "Fence_Blue", "Fence_Wood", "Fence_Old"
    with group("Fences"):
        fence(part(north, -EAST + 0.2, x(158)), [(99, green)])
        fence(part(north, x(206), x(415)), [(99, green)])
        fence(part(north, x(450), x(618)), [(x(500), green), (99, old)])
        fence(part(north, x(652), x(840)), [(x(700), old), (x(760), wood), (99, old)])
        fence(part(north, x(1050), EAST - 0.2), [(99, wood)])
        fence(part(south, -EAST + 0.2, x(95)), [(99, blue)], True)
        fence(part(south, x(200), x(662)), [(x(400), blue), (x(530), wood), (99, old)], True)
        fence(part(south, x(797), x(1080)), [(99, wood)], True)
        fence(part(south, x(1240), EAST - 0.2), [(99, wood)], True)
        # wickets that stand open: before the house's door, at its corner
        for px, turn in ((158, 100), (415, 96)):
            place("Fence_Gate", *at(north, x(px)), 0.0, yaw_of(*NORTH[:2]) + turn)
    with group("Walls round the map"):
        west_n, west_s = at(north, -EAST)[1], at(south, -EAST)[1]
        east_n, east_s = at(north, EAST)[1], at(south, EAST)[1]
        panels("Wall_Panel_Concrete", (-EAST, NORTH_END), (EAST, NORTH_END))
        panels("Wall_Panel_Concrete", (-EAST, west_n), (-EAST, NORTH_END))
        panels("Wall_Panel_Metal", (EAST, NORTH_END), (EAST, east_n))
        panels("Wall_Panel_Metal", (-EAST, SOUTH_END), (-EAST, west_s))
        panels("Wall_Panel_Metal", (-6.0, SOUTH_END), (-EAST, SOUTH_END))
        panels("Wall_Panel_Concrete", (EAST, SOUTH_END), (-6.0, SOUTH_END))
        panels("Wall_Panel_Concrete", (EAST, east_s), (EAST, SOUTH_END))
        panels("Road_Hoarding", (-EAST, west_s), (-EAST, west_n), 2.5)
        panels("Road_Hoarding", (EAST, east_n), (EAST, east_s), 2.5)


def block(name, outline, low=-1.0, high=14.0):
    """An invisible wall, for people only (ModelMap.cs): upright walls along this outline (anticlockwise), without a
    top the bots could take for a floor."""
    def build(m):
        for (x0, y0), (x1, y1) in zip(outline, outline[1:] + outline[:1]):
            m.add("tape_red", [(x0, y0, low), (x1, y1, low), (x1, y1, high), (x0, y0, high)], [(0, 1, 2, 3)])
    if sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(outline, outline[1:] + outline[:1])) < 0:
        outline = outline[::-1]
    with group("Invisible walls"):
        one(name, build)


def invisible_walls():
    e, n, s, t = EAST + 0.05, NORTH_END + 0.05, SOUTH_END - 0.05, 0.6
    block("Block_North", [(-e - t, n), (e + t, n), (e + t, n + t), (-e - t, n + t)])
    block("Block_South", [(-e - t, s - t), (e + t, s - t), (e + t, s), (-e - t, s)])
    block("Block_West", [(-e - t, s), (-e, s), (-e, n), (-e - t, n)])
    block("Block_East", [(e, s), (e + t, s), (e + t, n), (e, n)])
    # inside the two heaps of cars: one can climb on their edges, but nobody gets over them
    inside = 1.15
    n0, s0 = aside(NORTH, -inside), aside(SOUTH, inside)
    block("Block_Crash_West", [(-e, at(n0, -e)[1]), at(n0, -38.3), at(s0, -41.2), (-e, at(s0, -e)[1])])
    block("Block_Crash", [at(n0, -28.2), n0[1], at(s0, -5.6), at(s0, -28.4)])


# ------------------------------------------------------------------------------------------------ the crash

# The big heap's own corner of the world: from the middle of its western end, x along the street to the bend, y across.
# It was tuned with rays from one pavement to the other: somebody running behind it can be made out, at least a bit of
# him, from about one place in twenty.
CRASH = (-29.54, 1.0, ROAD, -25.35)

HEAP = [    # model, x, y, z, yaw, pitch, roll
    # what is tall stands in the middle: a bus across the street, a lorry on its side, vans
    ("Bus", 7.03, 1.77, 0, -1, 0, 0), ("Truck_Box", 17.21, 0.47, 1.12, 16, 0, 90), ("Van_White", 21.53, -0.6, 0, 57, 0, 0),
    ("Minibus_Yellow", 27.75, -1.09, 0, -42, 0, 0), ("Van_Grey", 12.83, 3.74, 0, -40, 0, 0), ("Van_Brown", -0.6, -1.12, 0, 63, 0, 0),
    # towards the northern pavement
    ("Car_Sedan_Red", -1.61, 4.93, 0, -23, 0, 0), ("Car_Suv_Black", 4.66, 5.39, 0, 41, 0, 0), ("Car_Taxi", 8.78, 5.89, 0, -152, 0, 0),
    ("Car_Hatch_Green", 16, 5.36, 0, 18, 0, 0), ("Car_Old_Beige", 20.45, 3.78, 0, -3, 0, 0), ("Car_Sedan_Blue", 23.36, 5.39, 0, 157, 0, 0),
    ("Car_Suv_Green", 26.53, 4.23, 0, 60, 0, 0),
    # towards the southern one
    ("Car_Burnt", 4.87, -4.3, 0, 141, 0, 0), ("Car_Hatch_Orange", 8, -2.66, 0, 191, 0, 0), ("Van_Brown", 15.17, -4.58, 0, 176, 0, 0),
    ("Car_Old_Sky", 20.44, -4.98, 0, 143, 0, 0), ("Car_Sedan_White", 24.7, -4.61, 0, 179, 0, 0), ("Car_Old_Cherry", 28.12, -6.29, 0, 192, 0, 0),
    # thrown on top of the others
    ("Car_Sedan_Grey", 4.8, 3.8, 1.42, 92, -9, 6), ("Car_Old_Cherry", 8.52, -2.25, 1.32, 80, 7, -5), ("Car_Hatch_Green", 21.01, -4.37, 1.2, 65, -6, 8),
    ("Car_Sedan_Red", 18.8, 4.75, 1.38, -97, 8, 4), ("Car_Old_Beige", 26.4, 3.88, 2.86, -42, 0, 174),
]
WEST_HEAP = [   # in the map's own coordinates
    ("Bus", -42.1, 7.4, ROAD, 75, 0, 0), ("Car_Sedan_White", -39.3, 11.6, ROAD, 58, 0, 0), ("Car_Hatch_Orange", -40.2, 7.0, ROAD, 118, 0, 0), ("Car_Old_Sky", -41.6, 2.9, ROAD, 40, 0, 0),
    ("Van_White", -44.1, 13.6, ROAD, 100, 0, 0), ("Car_Suv_Black", -39.9, 9.4, 1.36, -24, 8, 5),
]


def crash():
    with group("Crash"):
        with frame(*CRASH):
            for name, x, y, z, yaw, pitch, roll in HEAP:
                place(name, x, y, z, yaw, pitch, roll)
            for x, y, z, yaw, roll in ((3.4, 7.0, 0, 20, 0), (12.6, -6.9, 0, 70, 0), (17.6, 7.2, 0, 0, 0), (22.4, -7.0, 0, 40, 0)):
                place("Tyre", x, y, z, yaw, 0, roll)
        for name, x, y, z, yaw, pitch, roll in WEST_HEAP:
            place(name, x, y, z, yaw, pitch, roll)
        # the police have closed off both ends: tape, cones, barriers, a warning triangle
        for name, a, b in (("Tape_1", (-36.3, 13.0), (-39.6, 0.4)), ("Tape_2", (-29.7, 9.0), (-29.9, -6.7)), ("Tape_3", (-0.5, -4.2), (-3.2, -19.3))):
            posts = [(a[0] + (b[0] - a[0]) * k / 4, a[1] + (b[1] - a[1]) * k / 4) for k in range(5)]
            for x, y in posts:
                place("Tape_Post", x, y, ROAD)
            one(f"Police_{name}", tape(posts))
        for x, y in ((-35.6, 9.8), (-37.3, 4.2), (-28.9, 6.2), (-29.1, -3.4), (0.6, -7.6), (-1.0, -12.4), (-1.9, -17.0)):
            place("Cone", x, y, ROAD, x * 40)
        place("Road_Barrier", -30.6, 3.4, ROAD, 88)
        place("Road_Barrier", 0.7, -10.2, ROAD, 82)
        place("Warning_Triangle", 9.4, -11.2, ROAD, -90)
        place("Car_Police", -34.9, 5.4, ROAD, 66)
        place("Van_Ambulance", 2.6, -6.2, ROAD, 172)
        for name, kind, x, y, yaw, size in (("Decal_Skid_1", "Skid", -33.0, 3.5, 158, 6.5), ("Decal_Skid_2", "Skid", 7.6, -10.4, 14, 7.5), ("Decal_Skid_3", "Skid", 12.5, -8.6, -8, 7.0), ("Decal_Skid_4", "Skid", 30.5, -10.6, 4, 7.0),
                                            ("Decal_Oil_1", "Oil", -31.2, -1.6, 20, 2.6), ("Decal_Oil_2", "Oil", 0.9, -14.6, 60, 3.0), ("Decal_Oil_3", "Oil", 14.6, -16.6, 0, 2.2), ("Decal_Oil_4", "Oil", 38.0, -17.2, 30, 2.4),
                                            ("Decal_Glass_1", "Glass", -30.6, 5.6, 0, 3.0), ("Decal_Glass_2", "Glass", -0.1, -8.8, 40, 3.2), ("Decal_Glass_3", "Glass", 5.6, -12.0, 70, 2.6), ("Decal_Glass_4", "Glass", -36.6, 9.2, 10, 2.6)):
            one(name, mark(f"@street_Decal_{kind}/fit", size), x=x, y=y, z=ROAD + 0.022, yaw=yaw)


def mark(look, long, wide=None):
    def build(m):
        a, b = long / 2, (wide or long) / 2
        m.add(look, [(-a, -b, 0), (a, -b, 0), (a, b, 0), (-a, b, 0)], [(0, 1, 2, 3)], [[(0, 0), (1, 0), (1, 1), (0, 1)]])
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


# ------------------------------------------------------------------------------------------------ the house with bombsite A

HOUSE = (-41.09, 19.88, 0.0, -16.88)
RUIN = (-1.3, 2.9, 0.0, 0.0)
SIDES = {"S": lambda t: (t, 0.0, 0), "N": lambda t: (t, houses.DEEP, 180), "B": lambda t: (t, houses.WING_BACK, 180), "W": lambda t: (0.0, t, -90), "E": lambda t: (houses.LONG, t, 90)}
FLOOR = houses.FLOOR


def house():
    with frame(*HOUSE):
        with group("House A"):
            for name in ("House_A_Walls", "House_A_Walls_Inside", "House_A_Floor", "House_A_Ceiling", "House_A_Roof_Ceiling", "House_A_Gables_Ceiling"):
                place(name, alone=True)
            place("House_A_Chimney_Ceiling", 6.0, 4.4, 5.5, alone=True)
            place("House_A_Porch", 10.3, 0.0, alone=True)
            place("House_A_Step", 10.3, houses.DEEP, 0.0, 180)
            place("House_A_Step", houses.LONG, 5.7, 0.0, 90)
            place("House_Number_7", 12.0, 0.0, 2.1)
            place("Street_Name", 1.3, 0.0, 2.75)
            for side, t, z, wide, _high in houses.WINDOWS:
                x, y, yaw = SIDES[side](t)
                name = {2.4: "Window_Wide", 1.6: "Window", 1.0: "Window_Small", 2.0: "Window_Open"}[wide]
                place(name, x, y, z, yaw)
                if wide in (2.4, 1.6):
                    place("Shutters_Wide" if wide == 2.4 else "Shutters", x, y, z, yaw)
                    inwards = {"S": (0, 1), "N": (0, -1), "W": (1, 0), "E": (-1, 0)}[side]
                    place("Curtains_Wide" if wide == 2.4 else "Curtains", x + inwards[0] * 0.42, y + inwards[1] * 0.42, z, yaw + 180)
            # doorways and doors: they stand open, against the walls
            for x, y, yaw, wide in ((10.3, 0.0, 0, 2.0), (10.3, houses.DEEP, 180, 1.8), (houses.LONG, 5.7, 90, 1.8)):
                recipe(f"Door_Frame_{int(wide * 10)}", furniture.door_frame, wide=wide, thick=houses.OUTER, paint="trim")
                place(f"Door_Frame_{int(wide * 10)}", x, y, FLOOR, yaw)
            for x, y, yaw, wide in ((7.6, 2.85, 90, 1.7), (7.6, 8.25, 90, 1.7), (12.9, 4.7, 90, 2.2), (12.9, 9.45, 90, 1.7), (22.4, 2.0, 90, 2.2), (22.4, 13.25, 90, 1.7), (25.05, 8.0, 0, 1.7), (19.45, 10.9, 0, 1.7)):
                recipe(f"Door_Frame_{int(wide * 10)}_Inside", furniture.door_frame, wide=wide, thick=houses.INNER)
                place(f"Door_Frame_{int(wide * 10)}_Inside", x - (0.0 if yaw == 0 else -houses.INNER), y, FLOOR, yaw)
            place("Door_Front", 9.31, 0.3, FLOOR, 104)
            place("Door_Front", 11.34, 0.35, FLOOR, 76)
            place("Door_Glass", 9.4, 10.88, FLOOR, -103)
            place("Door_Front", 27.36, 6.62, FLOOR, 170)
            place("Door_Wood", 7.56, 3.72, FLOOR, 171)        # kitchen
            place("Door_Wood", 7.56, 7.36, FLOOR, 188)        # bedroom
            place("Door_White", 25.92, 8.2, FLOOR, 12)        # bathroom
            place("Door_Wood", 18.58, 11.1, FLOOR, 172)       # the children's room
        with group("House A furniture"):
            f = FLOOR
            # the living room, bombsite A: a television, a sofa with its back to the street, the cupboard with the good plates
            place("Television", 17.0, 10.86, f)
            place("Sofa", 17.3, 2.55, f, 180)
            place("Armchair", 14.0, 7.0, f, 78)
            place("Armchair", 20.9, 9.3, f, -52)
            place("Coffee_Table", 17.3, 9.0, f)
            place("Wall_Unit", 22.38, 5.3, f, -90)
            place("Bookcase", 13.08, 1.6, f, 90)
            place("Floor_Lamp", 21.9, 0.75, f)
            place("Plant", 13.55, 6.35, f)
            place("Plant", 21.9, 10.4, f, 60)
            place("Picture_1", 17.75, 0.31, 1.95, 180)
            place("Picture_2", 13.08, 7.25, 1.95, 90)
            place("Wall_Clock", 17.0, 10.88, 2.35)
            place("Lamp_Hanging", 17.7, 5.8, houses.CEILING)
            place("Radiator", 15.5, 0.3, f, 180)
            place("Radiator", 20.0, 0.3, f, 180)
            place("Cardboard_Boxes", 20.4, 1.3, f, 24)
            # the kitchen
            place("Kitchen_Row", 3.9, 5.38, f)
            place("Stove", 5.42, 5.38, f)
            place("Fridge", 6.1, 5.38, f)
            place("Table_Kitchen", 2.5, 2.2, f, 8)
            for x, y in ((1.5, 2.3), (3.55, 2.15), (2.5, 1.5)):
                place("Stool", x, y, f, x * 30)
            place("Apple_Box", 0.75, 4.95, f, 90)
            place("Apple_Box", 0.75, 4.95, f + 0.3, 84)
            place("Calendar", 7.59, 4.6, 1.8, -90)
            place("Wall_Clock", 1.2, 5.39, 2.1)
            place("Lamp_Hanging", 3.4, 2.7, houses.CEILING)
            # the bedroom
            place("Bed_Double", 2.9, 5.58, f, 180)
            place("Nightstand", 1.55, 5.58, f, 180)
            place("Nightstand", 4.25, 5.58, f, 180)
            place("Rug_Wall", 2.9, 5.57, 1.4, 180)
            place("Wardrobe_Open", 5.9, 10.86, f)
            place("Dresser", 0.32, 10.1, f, 90)
            place("Rug_Floor", 5.0, 8.3, f + 0.004, 4)
            place("Picture_1", 5.9, 5.57, 1.9, 180)
            place("Lamp_Hanging", 3.9, 8.3, houses.CEILING)
            # the hall
            place("Coat_Rack", 7.78, 5.6, f, 90)
            place("Shoe_Shelf", 7.78, 5.6, f, 90)
            place("Mirror", 12.88, 7.2, 0.75, -90)
            place("Rug_Long", 10.3, 2.9, f + 0.004, 90)
            place("Rug_Long", 10.3, 7.7, f + 0.004, 90)
            place("Wardrobe_Old", 12.9, 1.5, f, -90)
            place("Plant", 8.15, 10.45, f, 20)
            place("Lamp_Hanging", 10.3, 5.3, houses.CEILING)
            # the dining room
            place("Table_Dining", 25.3, 1.75, f)
            for x, y, yaw in ((24.6, 0.95, 176), (25.6, 0.95, 184), (24.5, 2.6, 6), (25.6, 2.65, -12), (26.75, 1.75, -86)):
                place("Chair", x, y, f, yaw)
            place("Sideboard", 22.58, 5.0, f, 90)
            place("Picture_2", 22.58, 5.0, 1.95, 90)
            place("Rug_Floor", 25.0, 5.0, f + 0.004, 90)
            place("Plant", 26.95, 7.5, f, 100)
            place("Lamp_Hanging", 25.3, 1.9, houses.CEILING)
            # the bathroom
            place("Bath", 25.6, 15.48, f)
            place("Toilet", 27.38, 12.7, f, -90)
            place("Basin", 27.38, 9.1, f, -90)
            place("Washing_Machine", 22.58, 9.3, f, 90)
            place("Lamp_Hanging", 25.0, 11.8, houses.CEILING)
            # the children's room; its window stands open
            place("Bunk_Bed", 17.6, 15.45, f)
            place("Desk", 17.02, 12.3, f, 90)
            place("Stool", 18.0, 12.4, f, 15)
            place("Toy_Chest", 21.85, 15.46, f)
            place("Ball", 20.9, 12.1, f)
            place("Picture_3", 22.38, 11.7, 1.8, -90)
            place("Rug_Floor", 19.9, 13.2, f + 0.004, -6)
            place("Lamp_Hanging", 19.7, 13.0, houses.CEILING)
        with group("House A yard"):
            for x, y, name in ((1.4, -0.55, "A"), (3.0, -0.6, "B"), (5.2, -0.55, "A"), (15.2, -0.6, "B"), (17.4, -0.55, "A"), (20.4, -0.6, "B"), (23.0, -0.6, "A"), (26.4, -0.6, "B")):
                place(f"Flowers_Leaves_{name}", x, y, 0.0, x * 50)
            for x, y in ((0.2, -1.0), (7.0, -0.8), (13.6, -0.9), (28.6, -0.6), (28.4, 9.6), (15.6, 13.5), (28.7, 14.6)):
                place("Bush_Leaves_Rose", x, y, 0.0, x * 33)
            place("Bench", 14.9, -1.0)
            place("Wood_Pile", 13.4, 11.6, 0.0, 180)
            place("Barrel_Blue", 11.95, 11.7)
            place("Barrel_Blue", -0.5, 10.9)
            place("Ladder", 24.6, 16.25, 0.0, 180, 0, 13)
            place("Crate_Big", 7.4, 12.2, 0.0, 6)
            place("Crate_Small", 6.3, 12.0, 0.0, -14)
            place("Bin", 12.75, -0.5)


# ------------------------------------------------------------------------------------------------ the abandoned house

def ruin():
    f = houses.RUIN_FLOOR
    up = houses.UPSTAIRS
    with frame(*RUIN):
        with group("Abandoned house"):
            for name in ("Ruin_Walls", "Ruin_Walls_Inside", "Ruin_Floor", "Ruin_Upstairs_Ceiling", "Ruin_Parapet_Ceiling"):
                place(name, alone=True)
            place("Ruin_Stairs", 14.4, 8.45, f, alone=True)
            place("House_Number_9", 9.4, 0.0, 2.1, 0, 14)
            for n, (side, t, z) in enumerate(houses.RUIN_BOARDED):
                recipe(f"Window_Boards_{n % 2 + 1}", furniture.boards_window, seed=n % 2 + 1)
                place(f"Window_Boards_{n % 2 + 1}", *((t, 0.0, z, 0) if side == "S" else (0.0, t, z, -90)))
        with group("Abandoned house things"):
            # the room with the stove
            place("Stove_Old", 0.36, 6.4, f, 90)
            place("Mattress", 1.55, 1.4, f, 96)
            place("Table_Old", 7.3, 7.6, f, 3)
            place("Chair_Old", 5.9, 7.2, f, 130)
            place("Rubble_B", 5.4, 1.2, f, 20)
            place("Cardboard_Boxes", 8.6, 1.0, f, 70)
            # the room beside it
            place("Sofa_Old", 11.4, 0.4, f, 180)
            place("Bookcase_Empty", 9.88, 2.4, f, 90)
            place("Rubble_B", 15.1, 1.5, f, 200)
            place("Barrel_Rust", 15.7, 4.2, f)
            place("Planks", 14.6, 3.0, f, 82)
            # the hall under the open sky
            place("Rubble_C", 4.6, 13.6, f)
            place("Beam_Fallen", 6.6, 14.6, f + 0.3, 166)
            place("Rubble_A", 9.6, 10.4, f, 100)
            place("Crate_Big", 11.6, 15.2, f, 12)
            place("Tyres", 0.95, 9.2, f)
            place("Graffiti_1", 8.4, 8.47, 1.75, 180)
            # the two rooms behind it
            place("Wardrobe_Old", 0.37, 23.2, f, 90)
            place("Bookcase_Empty", 3.0, 16.86, f, 180)
            place("Planks", 1.8, 18.6, f, 74)
            place("Rubble_B", 5.4, 18.0, f, 300)
            place("Chair_Old", 5.6, 23.8, f, -30)
            place("Table_Old", 9.4, 23.9, f)
            place("Barrel_Rust", 11.6, 20.6, f)
            place("Tyre", 12.5, 21.1, f, 30)
            place("Mattress", 8.0, 18.4, f, 12)
            place("Rubble_A", 14.9, 23.4, f, 40)
            place("Beam_Fallen", 15.4, 22.6, f + 0.2, 196)
            # upstairs
            place("Crate_Big", 6.0, 1.05, up, -8)
            place("Crate_Small", 13.0, 1.0, up, 20)
            place("Mattress", 10.4, 6.9, up, 4)
            place("Barrel_Rust", 1.0, 2.4, up)
            place("Chair_Old", 10.6, 1.4, up, 200)
            place("Rubble_B", 14.9, 1.4, up, 80)
            # outside
            place("Graffiti_2", 16.62, 10.4, 1.7, 90)
            place("Graffiti_1", -0.02, 6.4, 1.75, -90)
            place("Rubble_B", 5.2, -0.7, 0.0)
            place("Bricks", 1.6, -1.5, 0.0, 12)
            place("Planks", 13.0, -0.9, 0.0, 4)
            place("Rubble_A", 1.2, 26.4, 0.0, 60)
            for x, y, n in ((-0.8, 1.6, "A"), (-0.9, 17.8, "B"), (17.4, 1.2, "B"), (17.3, 15.2, "A"), (9.0, 25.9, "B"), (15.8, 26.0, "A")):
                place(f"Bush_Leaves_{n}", x, y, 0.0, y * 41)


# ------------------------------------------------------------------------------------------------ the lorry with bombsite B

LORRY = (17.41, -17.25, ROAD, -2.7)


def big_lorry():
    a, b = lorry.SIDE
    floor = lorry.FLOOR
    with frame(*LORRY):
        with group("Lorry B"):
            for name in ("Lorry_Chassis", "Lorry_Floor", "Lorry_Walls", "Lorry_Roof_Ceiling"):
                place(name, alone=True)
            place("Lorry_Cab", lorry.LONG + 0.95, 0.0, 0.0, 3, alone=True)
            place("Lorry_Back_Door", 0.0, -lorry.HALF + 0.03, floor, 200)
            place("Lorry_Back_Door", 0.0, lorry.HALF - 0.03, floor, -32)
            place("Lorry_Side_Door", a - (b - a) - 0.12, lorry.HALF, floor)
            place("Lorry_Ramp_Back", 0.0, 0.0, floor)
            place("Lorry_Ramp_Side", (a + b) / 2, lorry.HALF, floor, -90)
        with group("Lorry B things"):
            # some of the load is still there: cover, with room to walk between
            place("Crates_Apples", 13.75, -0.8, floor, 90)
            place("Crates_Apples_Tall", 14.32, 1.25, floor, 2)
            place("Crate_Apples", 9.6, -1.25, floor, 3)
            place("Crate_Apples", 5.3, 1.25, floor, -4)
            place("Crates_Apples_Tall", 1.5, -1.25, floor, 2)
            place("Apple_Box", 7.4, 1.5, floor, 0)
            place("Apple_Box", 7.4, 1.5, floor + 0.3, 6)
            place("Apple_Box", 11.4, -1.5, floor, 2)
            place("Apples_Leaves", 3.4, -0.4, floor)


def sites(m):
    """Both bombsites' floors in one object, as the game wants it: each tile belongs to the nearer letter."""
    look = "@industrial_Site_Tiles/2"
    with m.at(*HOUSE[:3], yaw=HOUSE[3]):
        m.floor(look, [(14.6, 3.7), (20.8, 3.7), (20.8, 8.3), (14.6, 8.3)], FLOOR + 0.015)
    with m.at(*LORRY[:3], yaw=LORRY[3]):
        m.floor(look, [(3.0, -1.0), (11.0, -1.0), (11.0, 1.0), (3.0, 1.0)], lorry.FLOOR + 0.015)


def letter(name, size):
    return mark(f"@industrial_{name}/fit", size)


def markings():
    with group("Markings"):
        one("Site_Tiles", sites)
        with frame(*HOUSE):
            one("Decal_A", letter("Decal_A", 3.4), x=17.7, y=6.0, z=FLOOR + 0.025)
        with frame(*LORRY):
            one("Decal_B", letter("Decal_B", 1.9), x=7.0, y=0.0, z=lorry.FLOOR + 0.025)
        t = [(22.9, 19.0), (23.0, 29.0), (25.2, 30.3), (35.7, 30.4), (41.2, 28.3), (43.1, 24.2), (41.9, 20.4), (37.8, 17.5), (32.2, 17.6)]
        s = [(-42.2, -18.6), (-39.0, -14.1), (-30.9, -12.0), (-22.6, -13.4), (-19.0, -15.8), (-20.0, -22.5), (-21.7, -29.0), (-39.8, -28.2)]
        one("TSpawn_Tiles", patch("@industrial_TSpawn_Tiles/2", t, 0.03))
        one("CTSpawn_Tiles", patch("@industrial_CTSpawn_Tiles/2", s, 0.03))
        one("Decal_T", letter("Decal_T", 4.5), x=32.6, y=24.2, z=0.04)
        one("Decal_SWAT", letter("Decal_SWAT", 6.0), x=-30.4, y=-20.4, z=0.04)


# ------------------------------------------------------------------------------------------------ the open street with the CAR

def street():
    with group("Street"):
        # the CAR of the drawing: a pickup and its trailer full of apples, stopped across the road
        x, y, yaw = 3.4, -13.1, -76.4
        with frame(x, y, ROAD, yaw):
            place("Car_Pickup", 1.95, 0.0)
            place("Car_Trailer", -0.42, 0.0)
            for i, k, layer in ((0, 0, 0), (0, 1, 0), (0, 2, 0), (1, 0, 0), (1, 1, 0), (1, 2, 0), (2, 0, 0), (2, 1, 0), (0, 0, 1), (0, 1, 1), (1, 0, 1)):
                place("Apple_Box", -1.75 - i * 0.66, -0.52 + k * 0.52, 0.58 + layer * 0.3, 1 + k * 2 - i)
            place("Apple_Box", 0.35, 0.1, 0.64, 88)
            place("Apple_Box_Empty", -4.9, 1.0, 0.0, 30, 0, 0)
            place("Apple_Box_Empty", -4.4, -1.6, 0.2, -20, 90, 0)
            for ax, ay, turn in ((-4.9, 0.0, 0), (-4.2, 1.6, 90), (-5.6, -1.2, 200), (-2.6, -1.9, 50)):
                place("Apples_Leaves", ax, ay, 0.0, turn)
        # cover on the way to the lorry
        place("Concrete_Block", 11.0, -9.4, ROAD, 78)
        place("Concrete_Block", 12.2, -18.0, ROAD, 8)
        place("Concrete_Block", 12.4, -15.9, ROAD, -6)
        place("Pallet_Apples", 14.2, -13.2, ROAD, 12)
        place("Pallet", 13.4, -11.8, ROAD, 40)
        place("Pallet_Apples", 22.6, -13.2, ROAD, -84)
        place("Car_Hatch_Green", 25.0, -7.6, ROAD, 175)
        place("Car_Old_Cherry", 36.6, -8.3, ROAD, -2)
        place("Concrete_Block", 33.4, -12.4, ROAD, 80)
        place("Concrete_Block", 41.2, -17.6, ROAD, 4)
        place("Crate_Big", 30.2, -9.2, ROAD, 14)
        place("Crate_Small", 31.55, -8.9, ROAD, -20)
        # the road's eastern end is dug up and shut
        for bx, by, turn in ((42.6, -8.4, 88), (42.9, -12.2, 96), (42.4, -21.0, 84)):
            place("Road_Barrier", bx, by, ROAD, turn)
        place("Sign_No_Entry", 41.8, -6.6, 0.0, -90)
        place("Sign_Road_Works", 40.6, -12.6, ROAD, -90)
        place("Rubble_C", 42.9, -14.8, ROAD)
        place("Bricks", 44.0, -18.4, ROAD, 80)
        for cx, cy in ((41.8, -10.4), (41.4, -14.0), (41.9, -19.4), (15.8, -11.4), (10.4, -14.2)):
            place("Cone", cx, cy, ROAD, cx * 31)
        # the bus stop and the kiosk, just off the pavement
        place("Bus_Stop", 25.4, -1.55, 0.0, -3.2)
        place("Bus_Stop_Sign", 22.6, -2.35, 0.0, -60)
        place("Kiosk", 16.4, -1.2, 0.0, -2)
        place("Bin", 22.9, -1.2)
        place("Bench", 19.2, -1.6, 0.0, -3)
    with group("Lamps and poles"):
        north, south = aside(NORTH, PAVEMENT + 0.52), aside(SOUTH, -PAVEMENT - 0.52)
        for lx in (-40.0, -26.6, -10.6, 1.4, 12.4, 29.6, 42.0):
            lx, ly = at(north, lx)
            place("Lamp_Post", lx, ly, 0.0, yaw_of(*(NORTH[:2] if lx < -1.4 else NORTH[1:])))
        for lx in (-27.2, -12.0, -1.6, 13.4, 27.0, 40.6):
            lx, ly = at(south, lx)
            place("Lamp_Post", lx, ly, 0.0, yaw_of(*(SOUTH[:2] if lx < -4.2 else SOUTH[1:])) + 180)
        posts = [(-44.2, 20.0), (-17.3, 7.4), (14.0, 0.2), (44.4, -2.0)]
        for k, (px, py) in enumerate(posts):
            place("Pole", px, py, 0.0, yaw_of(posts[max(k - 1, 0)], posts[min(k + 1, 3)]) + 90)
        one("Pole_Wires", wires(posts))


def wires(posts, high=7.03):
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


# ------------------------------------------------------------------------------------------------ yards and orchards

TREES_EAST = [(958, 273), (1045, 276), (1116, 309), (1210, 296), (968, 350), (1046, 351), (1141, 384), (1230, 400), (950, 443), (1012, 445), (1132, 443)]
TREES_SOUTH = [(663, 811), (792, 811), (929, 825), (1188, 849), (567, 880), (749, 889), (815, 884), (896, 878), (975, 886), (1022, 886), (1093, 886)]


def orchards():
    dice = random.Random(12)
    with group("Orchards"):
        for px, py in TREES_EAST + TREES_SOUTH:
            x, y = spot(px, py)
            place("Tree_Apple_" + "ABC"[dice.randrange(3)], x, max(y, SOUTH_END + 2.0), 0.0, dice.uniform(0, 360))
        for n, (px, py) in enumerate(TREES_EAST[::2] + TREES_SOUTH[1::2]):
            x, y = spot(px, py)
            place("Apples_Leaves", x + dice.uniform(-0.8, 0.8), max(y, SOUTH_END + 2.0) + dice.uniform(-0.8, 0.8), 0.01, n * 70)
        # the eastern one: beehives, a ladder in a tree, boxes to pick the apples into
        for n, (x, y) in enumerate(((25.3, 4.4), (26.6, 4.5), (27.9, 4.4), (36.6, 8.6), (37.8, 8.4))):
            place("Beehive_Yellow" if n % 2 else "Beehive_Blue", x, y, 0.0, -4 + n * 3)
        x, y = spot(1141, 384)
        place("Ladder", x - 1.25, y - 0.2, 0.0, 90, 0, 17)
        place("Apple_Box", x - 1.9, y + 0.9, 0.0, 30)
        place("Apple_Box", x - 2.6, y + 0.7, 0.0, 60)
        place("Pallet_Apples", 31.2, 10.6, 0.0, 14)
        place("Wheelbarrow", 23.6, 10.4, 0.0, 200)
        place("Crate_Big", 19.6, 3.6, 0.0, 10)
        place("Crate_Big", 41.8, 0.6, 0.0, -8)
        place("Crate_Small", 40.6, 0.3, 0.0, 24)
        place("Garden_Table", 41.3, 9.6, 0.0, 82)
        place("Wood_Pile", 30.0, 1.0, 0.0, 86)
        place("Barrel_Blue", 34.6, 12.4)
        # the southern one: a scarecrow that looks like somebody, beehives, a shed
        place("Scarecrow", 14.6, -28.4, 0.0, 200)
        for n, (x, y) in enumerate(((3.2, -26.3), (4.5, -26.1), (22.4, -27.6), (23.7, -27.7), (24.9, -27.5))):
            place("Beehive_Blue" if n % 2 else "Beehive_Yellow", x, y, 0.0, 176 + n * 3)
        place("Pallet_Apples", 9.0, -27.4, 0.0, 20)
        place("Wheelbarrow", 12.6, -25.6, 0.0, 40)
        place("Crate_Big", 18.6, -25.4, 0.0, -10)
        place("Apple_Box", 17.4, -25.2, 0.0, 14)
        place("Crate_Big", -1.4, -25.4, 0.0, 16)
        place("Crate_Small", -0.2, -25.0, 0.0, -8)
        place("Wood_Pile", 29.4, -25.6, 0.0, 92)
        place("Shed", 43.1, -29.8, 0.0, 178)
        place("Barrel_Blue", 40.6, -31.0)
        place("Ladder", spot(929, 0)[0] + 1.3, spot(0, 825)[1], 0.0, -90, 0, 17)
        place("Tyres", 34.8, -25.4)


def yards():
    with group("Yards"):
        # between the house and the abandoned one: a garden
        place("Well", -8.6, 13.6, 0.0, 24)
        place("Clothes_Line", -6.6, 21.4, 0.0, 78)
        place("Garden_Table", -10.0, 6.0, 0.0, -24)
        place("Tree_Lime", -5.2, 5.0, 0.0, 40)
        place("Tree_Lime", -4.6, 26.6, 0.0, 130)
        place("Dog_House", -10.3, 21.4, 0.0, 74)
        place("Car_Old_Sky", -4.3, 22.6, 0.0, 97)
        place("Bricks", -4.0, 17.4, 0.0, 84)
        place("Crate_Big", -8.2, 25.6, 0.0, 20)
        for x, y in ((-2.0, 3.4), (-2.1, 5.2), (-2.0, 7.0)):
            place("Sunflowers_Leaves", x, y, 0.0, y * 60)
        place("Barrel_Rust", -3.0, 0.9)
        place("Wood_Pile", -5.9, 2.7, 0.0, -25)
        # behind the abandoned house, on the Terrorists' way to the house
        place("Dumpster", 1.4, 32.1, 0.0, 2)
        place("Dumpster", 9.8, 29.0, 0.0, 182)
        place("Pallet", 12.2, 32.2, 0.0, 10)
        place("Crate_Big", 16.0, 31.8, 0.0, -6)
        place("Tyres", 17.4, 32.2)
        # between it and the orchard
        place("Concrete_Block", 17.6, 9.0, 0.0, 88)
        place("Wood_Pile", 18.4, 15.4, 0.0, 88)
        place("Crate_Big", 16.4, 5.0, 0.0, 14)
        place("Barrel_Rust", 17.4, 21.0)
        # the Terrorists' yard
        place("Garage", 37.6, 32.4, 0.0, 0)
        place("Shed", 26.4, 32.8, 0.0, 0)
        place("Van_Brown", 41.6, 30.6, 0.0, 184)
        place("Car_Suv_Black", 43.1, 15.6, 0.0, 92)
        place("Barrel_Rust", 22.0, 31.4)
        place("Barrel_Rust", 21.3, 31.9)
        place("Tyres", 30.0, 32.2)
        place("Crate_Big", 31.8, 32.0, 0.0, 8)
        place("Crate_Small", 32.9, 32.2, 0.0, -12)
        place("Sandbags", 26.6, 16.6, 0.0, 6)
        place("Sandbags", 38.6, 16.4, 0.0, -10)
        place("Barrel_Rust", 44.3, 22.4)
        place("Barrel_Blue", 44.4, 23.2)
        # the SWAT's camp
        place("Minibus_Police", -42.6, -25.0, 0.0, 86)
        place("Car_Police", -27.2, -30.6, 0.0, 178)
        place("Tent_Police", -34.4, -30.0, 0.0, 180)
        place("Camp_Table", -34.4, -30.6, 0.0, 178)
        place("Gear_Box", -31.6, -31.2, 0.0, 8)
        place("Gear_Box", -36.7, -30.9, 0.0, -80)
        place("Gear_Box", -36.6, -30.9, 0.42, -76)
        place("Flood_Light", -40.4, -30.4, 0.0, 150)
        place("Flood_Light", -19.0, -30.6, 0.0, 200)
        place("Sandbags", -35.4, -9.8, 0.0, 172)
        place("Sandbags", -26.2, -12.6, 0.0, 154)
        place("Sandbags", -16.6, -18.4, 0.0, 96)
        place("Crate_Big", -43.6, -13.6, 0.0, 6)
        place("Crate_Small", -43.8, -12.3, 0.0, 20)
        place("Tree_Lime", -42.4, -7.4, 0.0, 10)
        place("Tree_Lime", -15.8, -29.6, 0.0, 80)
        place("Concrete_Block", -11.4, -24.6, 0.0, 84)
        place("Crate_Big", -9.4, -29.8, 0.0, 12)
        place("Pallet", -12.6, -30.8, 0.0, 4)
    with group("Plants"):
        grow()


def grow():
    """Grass, flowers and bushes along the fences and walls, and thinly everywhere else; never where people walk most."""
    dice = random.Random(77)
    north, south = aside(NORTH, PAVEMENT + 0.75), aside(SOUTH, -PAVEMENT - 0.75)
    kinds = ["Grass_Leaves_A", "Grass_Leaves_B", "Grass_Leaves_Dry"]
    for line, gaps in ((north, ((-34.0, -30.0), (-16.2, -12.8), (-1.8, 1.2), (13.8, 29.0))), (south, ((-38.6, -30.4), (1.2, 11.4), (30.4, 42.4)))):
        x = -44.6
        while x < 44.8:
            if not any(a < x < b for a, b in gaps):
                px, py = at(line, x)
                place(kinds[dice.randrange(3)] if dice.random() < 0.8 else "Flowers_Leaves_" + "AB"[dice.randrange(2)], px, py + dice.uniform(-0.3, 0.3), 0.0, dice.uniform(0, 360))
            x += dice.uniform(1.3, 2.7)
    edge = [(x, NORTH_END - 0.55) for x in range(-43, 45, 3)] + [(x, SOUTH_END + 0.6) for x in range(-43, 45, 3)] + [(-EAST + 0.6, y) for y in range(-30, -4, 3)] + [(EAST - 0.6, y) for y in range(0, 32, 3)]
    for x, y in edge:
        kind = "Bush_Leaves_A" if dice.random() < 0.16 else kinds[dice.randrange(3)]
        place(kind, x + dice.uniform(-1, 1), y, 0.0, dice.uniform(0, 360))
    for x0, y0, x1, y1, many in ((-12.0, 1.0, -2.4, 31.5, 13), (15.6, -0.6, 19.6, 27.0, 7), (20.4, -1.6, 44.2, 14.6, 24), (-15.0, -31.4, 42.6, -24.2, 30), (-44.0, -11.0, -34.0, -6.5, 5), (-44.4, 19.0, -41.6, 32.0, 5), (-36.0, 30.6, -22.0, 32.4, 6)):
        for _ in range(many):
            place(kinds[dice.randrange(3)], dice.uniform(x0, x1), dice.uniform(y0, y1), 0.0, dice.uniform(0, 360))


# ------------------------------------------------------------------------------------------------ what is seen over the walls

def surroundings():
    with group("Behind the walls"):
        place("Back_House_White", -31.0, 34.6)
        place("Back_House_Tall", 5.0, 34.8, 0.0, 2)
        place("Back_House_Brick", 29.2, 34.8, 0.0, -2)
        place("Shop", 47.2, -13.6, 0.0, -90)
        place("Back_House_White", 47.2, 12.0, 0.0, -90)
        place("Back_House_Brick", -47.4, -21.0, 0.0, 90)
        place("Back_House_Tall", -47.6, 27.0, 0.0, 90)
        place("Back_House_White", -24.0, -34.0, 0.0, 180)
        place("Back_House_Brick", 16.0, -34.2, 0.0, 180)
        for x, y in ((-20.0, 35.4), (-16.6, 35.8), (-13.0, 35.4), (16.6, 35.6), (20.2, 35.4), (42.0, 35.2), (47.0, 24.0), (47.2, 27.6), (47.0, 0.0), (47.2, 3.4), (47.0, -26.6), (47.0, -30.4), (-47.2, 8.0), (-47.0, 12.0),
                     (-47.2, -6.0), (-47.0, -10.0), (-10.0, -34.6), (-6.2, -34.8), (0.6, -34.6), (30.0, -34.6), (34.0, -34.8), (38.0, -34.6)):
            place("Tree_Poplar", x, y, 0.0, x * 17 + y * 5)
    # "Behind_...": the game leaves these off the radar and gives them no collider (ModelMap.cs)
    for thing in list(collection("Behind the walls").objects):
        thing.name = "Behind_" + thing.name


# ------------------------------------------------------------------------------------------------ all of it

textures.make_all()
signs.draw()
for module in (vehicles, nature, things, furniture, houses, lorry):
    module.register()
lay_ground()
fences()
crash()
house()
ruin()
big_lorry()
markings()
street()
orchards()
yards()
surroundings()
invisible_walls()
# In Blender the invisible walls show as wires, so that they do not hide the map.
for thing in collection("Invisible walls").objects:
    thing.display_type = "WIRE"
scene = bpy.context.scene
scene["models"] = True      # Tools/export_map_fbx.py: made of models that share their meshes, faces the right way out

bpy.ops.file.make_paths_relative()      # the pictures are found on another computer too
bpy.ops.wm.save_as_mainfile(filepath=BLEND, compress=True)
things_here = [o for o in bpy.data.objects if o.type == "MESH"]
triangles = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in things_here)
print(f"STREET {len(things_here)} things of {len(MESHES)} models, {triangles} triangles")
heavy = sorted(((sum(len(p.vertices) - 2 for p in MESHES[n].polygons) * COUNTS[n], COUNTS[n], n) for n in COUNTS), reverse=True)[:24]
print("STREET most triangles:", ", ".join(f"{n} x{c} {t}" for t, c, n in heavy))
