"""Makes the Street map twice as big in area (1.22.18) out of the owner's own three files:

    blender -b -Y --factory-startup --python Tools/street_bigger.py

reads   Art/Blender/street_small.blend, street_small_closedA.blend, street_small_closedB.blend   (the owner's, as they were)
writes  Art/Blender/street_map.blend, street_closedA.blend, street_closedB.blend                (what Tools/export_maps.ps1 takes)

The map grows by the square root of two each way, 90 x 65 m to 127 x 91 m, and keeps its layout: the road with its bend and
the heap of crashed cars, the house with bombsite A, the abandoned house, the lorry with bombsite B, the orchards, the two
teams' yards. Doors, cars and fences stay as big as they are, so nothing is stretched:

* the two houses with everything in them, the lorry with its load and all the things the owner put in go to their new
  places in one piece each, turned as they were;
* what lies between them (ground, road, fences, trees, cars ...) is laid out anew from the same models;
* the room that is won is filled with new places: a shop one can walk through, a market, a barn with a hay loft, garages,
  a vegetable garden with a greenhouse, a playground, road works (Tools/street/town.py and farm.py).

Everything is placed below by hand, region by region (metres, x east, y north; at yaw 0 a front looks south and a car
drives east). A change made to the three files in Blender is lost when this script runs again: from now on, change them.
"""
import math
import os
import random
import sys

import bpy
from mathutils import Matrix, Vector

TOOLS = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.dirname(TOOLS)
sys.path.append(TOOLS)
BLENDS = os.path.join(PROJECT, "Art", "Blender")

bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.open_mainfile(filepath=os.path.join(BLENDS, "street_small.blend"))
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(BLENDS, "street_map.blend"), compress=True)     # the owner's file stays as it is

from street import farm, furniture, houses, lorry, nature, signs, textures, things, town, vehicles  # noqa: E402
from street.kit import COUNTS, MESHES, collection, frame, group, place, recipe  # noqa: E402
from street.layout import PAVEMENT, ROAD, aside, at, block, corners, fence, inside, mark, one, panels, part, patch, patches, pavement, road_marks, slope_at, strip, tape, wires, yaw_of  # noqa: E402

# ------------------------------------------------------------------------------------------------ the new map's lines

NORTH = [(-66.7, 22.31), (-2.56, -8.26), (66.7, -12.04)]        # the road's northern edge, west to east
SOUTH = [(-66.7, 7.25), (-5.36, -24.71), (66.7, -28.19)]        # its southern edge
EAST, NORTH_END, SOUTH_END = 63.95, 46.5, -45.5                 # the walls round the map
CROSSING = -47.3

# Where the pieces moved whole stand now, and how far that is from where they stood.
HOUSE = (-51.78, 29.22, 0.0, -16.88)
RUIN = (1.6, 9.28, 0.0, 0.0)
LORRY = (28.3, -22.7, ROAD, -2.7)
CAR = (4.8, -18.06, ROAD, -76.4)            # the pickup across the road, the CAR of the first drawing
SHOP = (-15.92, 3.21, 0.0, -25.5)
BARN = (-16.5, 17.0, 0.0, 0.0)
MOVES = {
    "House A": (-10.69, 9.34), "House A furniture": (-10.69, 9.34), "House A yard": (-10.69, 9.34),
    "Abandoned house": (2.9, 6.38), "Abandoned house things": (2.9, 6.38),
    "Lorry B": (10.89, -5.45), "Lorry B things": (10.89, -5.45),
}
# The owner's own things: with the building they are in, or to the same spot of the bigger yard and road.
OWNERS = {
    "Blue Book": (-10.69, 9.34), "Newspaper Bundle": (-10.69, 9.34), "One Handed Axe": (-10.69, 9.34), "Wood Dome Lamp": (-10.69, 9.34), "Куб": (-10.69, 9.34),
    "Stacked Cardboard Boxes": (2.9, 6.38), "Electricity Box": (2.9, 6.38), "Large Cash Heap": (2.9, 6.38), "Military Barrel Bag": (2.9, 6.38),
    "Candle Lantern": (9.5, 7.9), "Hay Bale Quader": (9.5, 7.9), "Rusty Metal Trash Can ": (15.7, 7.2),
    "Rusted Drum": (8.64, -5.33), "Cardboard box": (13.13, -5.56), "Wooden Clipboard": (10.89, -5.45), "Potato Crisps Bag": (2.94, -5.03),
    "Decal_Skid_3": (6.94, -5.24),
}
# Laid out anew, from the same models.
ANEW = ("Street", "Crash", "Orchards", "Yards", "Plants", "Fences", "Walls round the map", "Lamps and poles", "Ground", "Markings", "Invisible walls", "Behind the walls")


# ------------------------------------------------------------------------------------------------ the owner's map, taken apart

def take_over():
    """Moves the buildings, clears the rest away and hands the kit the file's own meshes."""
    for home, (dx, dy) in MOVES.items():
        for thing in bpy.data.collections[home].objects:
            if thing.parent is None:
                thing.location.x += dx
                thing.location.y += dy
    for name, (dx, dy) in OWNERS.items():
        thing = bpy.data.objects[name]
        thing.location.x += dx
        thing.location.y += dy
    clock = {"Wall_Clock_01"}       # Tools/maps/street.json hangs it on the owner's pillar
    assert clock <= set(bpy.data.objects.keys())
    for home in ANEW:
        for thing in list(bpy.data.collections[home].objects):
            if thing.name not in OWNERS:
                bpy.data.objects.remove(thing)
    for mesh in list(bpy.data.meshes):
        if mesh.name in recipes_here():
            MESHES[mesh.name] = mesh
        elif mesh.users == 0:       # the ground, the road, the tapes: made for the small map only
            bpy.data.meshes.remove(mesh)
    for thing in bpy.data.objects:  # new things are counted on from the highest number there is
        name, _, number = thing.name.rpartition("_")
        if number.isdigit():
            COUNTS[name] = max(COUNTS.get(name, 0), int(number))


def recipes_here():
    from street.kit import RECIPES
    return RECIPES


# ------------------------------------------------------------------------------------------------ ground, road, pavements

GRASS, DIRT = "@village_Ground_Grass/4", "@village_Ground_Dirt/3.2"
GARDEN, PATHS, PAVED = 0.01, 0.02, 0.03     # heights of what lies on the grass, so that no two flicker in each other

TRAILS = [      # trodden paths: points, width
    ([(-46.1, 13.8), (-44.8, 18.6), (-42.7, 24.4)], 2.0),                                                          # the garden's gate to the porch
    ([(-25.3, 4.6), (-23.8, 9.6), (-21.6, 16.0), (-21.9, 22.4), (-23.0, 26.2)], 2.2),                               # the corner gate to the house's side door
    ([(-21.7, 21.0), (-15.0, 21.0)], 2.4), ([(-5.8, 21.0), (1.8, 20.9)], 2.4),                                      # through the barn to the abandoned house
    ([(-21.9, 22.4), (-18.9, 30.0), (-18.6, 37.6), (-23.6, 41.4), (-36.8, 42.2), (-38.4, 37.6)], 1.8),              # round the house's corner to its back door
    ([(-11.0, 9.2), (-9.4, 13.0), (-8.6, 17.1)], 1.6), ([(-10.2, 11.0), (-17.0, 13.4), (-22.0, 15.0)], 1.6),        # the shop's back door
    ([(-3.2, 21.0), (-2.4, 28.0), (-1.4, 35.6), (4.0, 38.0), (22.0, 38.0), (27.2, 35.6), (33.0, 33.4)], 2.8),       # behind the abandoned house, past the garages
    ([(23.4, -5.6), (22.9, 5.0), (22.7, 16.0), (22.6, 28.0), (24.4, 36.0)], 2.4), ([(17.8, 27.5), (22.8, 27.4)], 1.8), ([(17.8, 15.8), (22.8, 15.4)], 1.8),
    ([(9.4, 9.4), (9.4, 3.0)], 2.2),                                                                                # the abandoned house's front door to the market
    ([(45.6, 24.4), (48.9, 14.6), (51.6, 3.0), (53.1, -8.4)], 2.4),                                                 # through the orchard to the road
    ([(-22.36, -18.33), (-23.7, -20.9), (-24.6, -24.6)], 2.4), ([(-28.0, -27.0), (-18.0, -28.4), (-8.6, -28.6), (0.4, -31.0), (15.0, -36.2), (27.4, -36.6), (45.4, -37.0), (57.6, -32.6)], 2.0),
    ([(27.4, -30.4), (27.6, -36.0)], 2.0), ([(57.6, -32.0), (57.8, -29.8)], 2.4), ([(-58.4, -20.4), (-54.6, -10.0), (-49.6, -4.6)], 2.6),
]
YARD_T = [(30.4, 25.4), (33.6, 22.6), (46.8, 22.2), (56.0, 22.8), (62.2, 27.6), (63.4, 35.0), (61.0, 42.4), (51.6, 45.4), (34.6, 45.2), (30.4, 42.2)]
YARD_SWAT = [(-61.8, -26.0), (-56.8, -18.4), (-52.6, -9.0), (-49.2, -5.0), (-44.0, -7.8), (-41.6, -14.4), (-31.2, -16.8), (-24.8, -20.8), (-24.6, -30.0), (-28.2, -42.6), (-57.4, -42.4)]
SAND = [(-26.2, -31.6), (-19.0, -30.4), (-11.8, -31.4), (-11.4, -38.0), (-12.4, -44.6), (-20.0, -45.2), (-26.4, -44.4), (-27.0, -38.0)]
BEHIND_PAVEMENT = aside(NORTH, PAVEMENT)    # paving goes right up to this line
MARKET = [at(BEHIND_PAVEMENT, 0.4), at(BEHIND_PAVEMENT, 19.2), (19.2, 3.1), (0.4, 3.1)]
FORECOURT = [at(BEHIND_PAVEMENT, -17.9), at(BEHIND_PAVEMENT, -3.3), (-3.4, -2.7), (-5.09, -1.96), (-15.92, 3.21), (-17.4, 3.9)]
KITCHEN_GARDEN = [(-63.4, 23.6), (-54.6, 22.4), (-52.9, 30.6), (-51.2, 36.6), (-52.4, 46.0), (-63.4, 46.0)]
ORCHARD_EAST = [(27.4, 21.0), (63.4, 20.6), (63.4, -7.6), (41.4, -6.6), (41.2, -4.6), (27.0, -4.2)]
ORCHARD_SOUTH = [(-5.8, -30.0), (15.8, -30.4), (44.0, -31.6), (60.6, -32.4), (60.6, -45.4), (-5.8, -45.4)]


def lay_ground():
    west, east = NORTH[0][0], NORTH[-1][0]
    with group("Ground"):
        def ground(m):
            m.floor(GRASS, NORTH + [(east, 49.1), (west, 49.1)], 0.0)
            m.floor(GRASS, SOUTH + [(east, -48.2), (west, -48.2)], 0.0)
        one("Ground", ground)
        one("Street_Asphalt", patch("@industrial_Road_Asphalt/5", NORTH + SOUTH[::-1], ROAD))
        one("Pavement_North", pavement(NORTH, 1))
        one("Pavement_South", pavement(SOUTH, -1))
        one("Decal_Road_Marks", road_marks(NORTH, SOUTH, [CROSSING]))
        one("Orchard_Ground_East", patch("@street_Orchard_Ground/6", ORCHARD_EAST, GARDEN))
        one("Orchard_Ground_South", patch("@street_Orchard_Ground/6", ORCHARD_SOUTH, GARDEN))
        one("Orchard_Ground_Garden", patch("@street_Orchard_Ground/6", KITCHEN_GARDEN, GARDEN))
        one("Playground_Sand", patch("@industrial_Ground_Sand/3", SAND, GARDEN))
        one("Yard_Terrorists", patch(DIRT, YARD_T, PATHS))
        one("Yard_SWAT", patch(DIRT, YARD_SWAT, PATHS))
        one("Paths", patches(DIRT, [strip(points, wide) for points, wide in TRAILS], PATHS))
        one("Market_Paving", patches("@street_Paving/2.4", [MARKET, FORECOURT], PAVED))


# ------------------------------------------------------------------------------------------------ fences, walls, invisible walls

def fences():
    north, south = aside(NORTH, PAVEMENT + 0.12), aside(SOUTH, -PAVEMENT - 0.12)
    green, blue, wood, old = "Fence_Green", "Fence_Blue", "Fence_Wood", "Fence_Old"
    end = EAST - 0.2
    with group("Fences"):
        for x0, x1, kind in ((-end, -47.8, green), (-44.4, -26.6, green), (-23.8, -18.4, old), (-0.4, 2.2, old), (15.6, 20.2, wood), (41.4, 51.8, wood), (54.4, end, wood)):
            fence(part(north, x0, x1), kind)
        for x0, x1, kind in ((-end, -53.9, blue), (-43.6, -30.0, blue), (-30.0, -24.2, wood), (-21.0, 2.2, old), (15.6, 26.0, wood), (29.2, 43.6, wood), (47.0, 56.0, wood), (59.4, end, wood)):
            fence(part(south, x0, x1), kind, True)
        for x, turn in ((-47.8, 100), (-26.6, 96)):       # wickets that stand open
            place("Fence_Gate", *at(north, x), 0.0, yaw_of(*NORTH[:2]) + turn)
    with group("Walls round the map"):
        west_n, west_s = at(north, -EAST)[1], at(south, -EAST)[1]
        east_n, east_s = at(north, EAST)[1], at(south, EAST)[1]
        panels("Wall_Panel_Concrete", (-EAST, NORTH_END), (EAST, NORTH_END))
        panels("Wall_Panel_Concrete", (-EAST, west_n), (-EAST, NORTH_END))
        panels("Wall_Panel_Metal", (EAST, NORTH_END), (EAST, east_n))
        panels("Wall_Panel_Metal", (-EAST, SOUTH_END), (-EAST, west_s))
        panels("Wall_Panel_Metal", (-8.5, SOUTH_END), (-EAST, SOUTH_END))
        panels("Wall_Panel_Concrete", (EAST, SOUTH_END), (-8.5, SOUTH_END))
        panels("Wall_Panel_Concrete", (EAST, east_s), (EAST, SOUTH_END))
        panels("Road_Hoarding", (-EAST, west_s), (-EAST, west_n), 2.5)
        panels("Road_Hoarding", (EAST, east_n), (EAST, east_s), 2.5)


def invisible_walls():
    # as far from the walls round the map as the owner set them by hand
    west, east, north, south, t = -EAST + 0.465, EAST - 0.562, NORTH_END - 0.757, SOUTH_END - 0.089, 0.6
    block("Block_North", [(west - t, north), (east + t, north), (east + t, north + t), (west - t, north + t)])
    block("Block_South", [(west - t, south - t), (east + t, south - t), (east + t, south), (west - t, south)])
    block("Block_West", [(west - t, south), (west, south), (west, north), (west - t, north)])
    block("Block_East", [(east, south), (east + t, south), (east + t, north), (east, north)])
    # inside the two heaps of cars: one can climb on their edges, but nobody gets over them
    n, s, edge = aside(NORTH, -1.15), aside(SOUTH, 1.15), -EAST - 0.05
    block("Block_Crash_West", [at(n, edge), at(n, -53.6), at(s, -57.0), at(s, edge)])
    block("Block_Crash", [at(n, -39.9), n[1], at(s, -6.76), at(s, -40.1)])


# ------------------------------------------------------------------------------------------------ the crash

# The big heap's own corner of the world: x along the street to the bend, y across. HEAP is the small map's heap, only its
# two western cars have moved; HEAP_WEST makes it as much longer as the road is. All were pushed about as they were then,
# with rays from one pavement to the other, until somebody running behind the heap can be made out, at least a bit of them,
# from about one place in twenty.
CRASH = (-30.70, -3.83, ROAD, -25.35)
HEAP = [    # model, x, y, z, yaw, pitch, roll
    ("Bus", 7.03, 1.77, 0, -1, 0, 0), ("Truck_Box", 17.21, 0.47, 1.12, 16, 0, 90), ("Van_White", 21.53, -0.6, 0, 57, 0, 0),
    ("Minibus_Yellow", 27.75, -1.09, 0, -42, 0, 0), ("Van_Grey", 12.83, 3.74, 0, -40, 0, 0), ("Van_Brown", 1.01, -1.87, 0, 63, 0, 0),
    ("Car_Sedan_Red", -0.35, 6.12, 0, -18, 0, 0), ("Car_Suv_Black", 4.66, 5.39, 0, 41, 0, 0), ("Car_Taxi", 8.78, 5.89, 0, -152, 0, 0),
    ("Car_Hatch_Green", 16, 5.36, 0, 18, 0, 0), ("Car_Old_Beige", 20.45, 3.78, 0, -3, 0, 0), ("Car_Sedan_Blue", 23.36, 5.39, 0, 157, 0, 0),
    ("Car_Suv_Green", 26.53, 4.23, 0, 60, 0, 0),
    ("Car_Burnt", 4.87, -4.3, 0, 141, 0, 0), ("Car_Hatch_Orange", 8, -2.66, 0, 191, 0, 0), ("Van_Brown", 15.17, -4.58, 0, 176, 0, 0),
    ("Car_Old_Sky", 20.44, -4.98, 0, 143, 0, 0), ("Car_Sedan_White", 24.7, -4.61, 0, 179, 0, 0), ("Car_Old_Cherry", 28.12, -6.29, 0, 192, 0, 0),
    # thrown on top of the others
    ("Car_Sedan_Grey", 4.8, 3.8, 1.42, 92, -9, 6), ("Car_Old_Cherry", 8.52, -2.25, 1.32, 80, 7, -5), ("Car_Hatch_Green", 21.01, -4.37, 1.2, 65, -6, 8),
    ("Car_Sedan_Red", 18.8, 4.75, 1.38, -97, 8, 4), ("Car_Old_Beige", 26.4, 3.88, 2.86, -42, 0, 174),
]
HEAP_WEST = [   # its new western part
    ("Bus_Blue", -9.5, 0.51, 0, 12, 0, 0), ("Van_Blue", -3.2, -4.5, 0, -17, 0, 0), ("Minibus_White", -10.73, 2.9, 0, 7, 0, 0),
    ("Car_Suv_Red", -3.4, 4.22, 0, -70, 0, 0), ("Car_Hatch_Blue", -6.72, 6.94, 0, 4, 0, 0), ("Car_Old_White", -12.39, 5.81, 0, 54, 0, 0),
    ("Car_Sedan_Green", -8.98, -2.31, 0, 30, 0, 0), ("Car_Hatch_Yellow", -13.48, -3.96, 0, 119, 0, 0), ("Car_Old_Green", -8.65, -4.53, 0, 21, 0, 0),
    ("Car_Sedan_Beige", -10.48, -2.6, 1.36, 112, 6, -7),
]
WEST_HEAP = [   # the one at the western end, in the map's own coordinates
    ("Bus", -60.75, 11.26, ROAD, 75, 0, 0), ("Car_Sedan_White", -57.95, 15.46, ROAD, 58, 0, 0), ("Car_Hatch_Orange", -58.85, 10.86, ROAD, 118, 0, 0), ("Car_Old_Sky", -60.25, 6.76, ROAD, 40, 0, 0),
    ("Van_White", -62.75, 17.46, ROAD, 100, 0, 0), ("Car_Suv_Black", -58.55, 13.26, 1.36, -24, 8, 5),
    ("Car_Suv_White", -55.2, 13.4, ROAD, 108, 0, 0), ("Truck_Red", -56.6, 7.4, ROAD, 52, 0, 0), ("Car_Old_Green", -59.4, 3.7, ROAD, -20, 0, 0),
]


def crash():
    with group("Crash"):
        with frame(*CRASH):
            for name, x, y, z, yaw, pitch, roll in HEAP + HEAP_WEST:
                place(name, x, y, z, yaw, pitch, roll)
            for x, y, yaw in ((3.4, 7.0, 20), (12.6, -6.9, 70), (17.6, 7.2, 0), (22.4, -7.0, 40), (-3.0, 7.4, 50), (-11.6, -5.4, 10)):
                place("Tyre", x, y, 0, yaw)
        for name, x, y, z, yaw, pitch, roll in WEST_HEAP:
            place(name, x, y, z, yaw, pitch, roll)
        # the police have closed off both ends: tape, cones, barriers, a warning triangle
        for name, a, b in (("Tape_1", (-51.6, 14.9), (-55.0, 2.6)), ("Tape_2", (-41.4, 9.6), (-41.6, -5.2)), ("Tape_3", (-1.66, -9.03), (-4.36, -24.13))):
            posts = [(a[0] + (b[0] - a[0]) * k / 4, a[1] + (b[1] - a[1]) * k / 4) for k in range(5)]
            for x, y in posts:
                place("Tape_Post", x, y, ROAD)
            one(f"Police_{name}", tape(posts))
        for x, y in ((-50.8, 12.2), (-53.0, 5.4), (-40.6, 6.8), (-40.8, -2.6), (-0.6, -12.4), (-2.2, -17.2), (-3.1, -21.8)):
            place("Cone", x, y, ROAD, x * 40)
        place("Road_Barrier", -42.5, 3.0, ROAD, 88)
        place("Road_Barrier", -52.6, 9.6, ROAD, 78)
        place("Road_Barrier", -0.5, -15.0, ROAD, 82)
        place("Warning_Triangle", 13.3, -16.3, ROAD, -90)
        place("Car_Police", -50.2, 7.4, ROAD, 66)
        place("Van_Ambulance", 1.44, -11.03, ROAD, 172)
        for name, kind, x, y, yaw, size in (("Decal_Skid_1", "Skid", -45.2, 4.8, 158, 6.5), ("Decal_Skid_2", "Skid", 10.75, -15.45, 14, 7.5), ("Decal_Skid_4", "Skid", 43.1, -16.1, 4, 7.0),
                                            ("Decal_Oil_1", "Oil", -43.4, -1.4, 20, 2.6), ("Decal_Oil_2", "Oil", -0.3, -19.4, 60, 3.0), ("Decal_Oil_3", "Oil", 20.6, -21.8, 0, 2.2), ("Decal_Oil_4", "Oil", 47.6, -21.2, 30, 2.4),
                                            ("Decal_Glass_1", "Glass", -42.4, 6.2, 0, 3.0), ("Decal_Glass_2", "Glass", -1.3, -13.6, 40, 3.2), ("Decal_Glass_3", "Glass", 7.0, -17.0, 70, 2.6), ("Decal_Glass_4", "Glass", -51.6, 10.4, 10, 2.6)):
            one(name, mark(f"@street_Decal_{kind}/fit", size), x=x, y=y, z=ROAD + 0.022, yaw=yaw)


# ------------------------------------------------------------------------------------------------ bombsites and spawns

TILES_T = [(32.4, 26.9), (32.5, 40.0), (35.4, 41.4), (48.4, 41.4), (50.4, 39.2), (57.6, 38.8), (61.0, 34.2), (59.3, 28.8), (53.5, 24.7), (45.5, 24.9)]
TILES_SWAT = [(-59.7, -26.3), (-55.2, -19.9), (-43.7, -17.0), (-32.0, -18.9), (-26.9, -22.3), (-28.3, -31.8), (-30.7, -41.0), (-56.3, -39.9)]


def markings():
    def sites(m):
        """Both bombsites' floors in one object, as the game wants it: each tile belongs to the nearer letter."""
        look = "@industrial_Site_Tiles/2"
        with m.at(*HOUSE[:3], yaw=HOUSE[3]):
            m.floor(look, [(14.6, 3.7), (20.8, 3.7), (20.8, 8.3), (14.6, 8.3)], houses.FLOOR + 0.015)
        with m.at(*LORRY[:3], yaw=LORRY[3]):
            m.floor(look, [(3.0, -1.0), (11.0, -1.0), (11.0, 1.0), (3.0, 1.0)], lorry.FLOOR + 0.015)

    letter = lambda name, size: mark(f"@industrial_{name}/fit", size)  # noqa: E731
    with group("Markings"):
        one("Site_Tiles", sites)
        with frame(*HOUSE):
            one("Decal_A", letter("Decal_A", 3.4), x=17.7, y=6.0, z=houses.FLOOR + 0.025)
        with frame(*LORRY):
            one("Decal_B", letter("Decal_B", 1.9), x=7.0, y=0.0, z=lorry.FLOOR + 0.025)
        one("TSpawn_Tiles", patch("@industrial_TSpawn_Tiles/2", TILES_T, 0.035))
        one("CTSpawn_Tiles", patch("@industrial_CTSpawn_Tiles/2", TILES_SWAT, 0.035))
        one("Decal_T", letter("Decal_T", 5.5), x=46.4, y=31.4, z=0.045)
        one("Decal_SWAT", letter("Decal_SWAT", 7.5), x=-43.0, y=-28.4, z=0.045)


# ------------------------------------------------------------------------------------------------ the open road

def street():
    with group("Street"):
        with frame(*CAR):       # a pickup and its trailer full of apples, stopped across the road
            place("Car_Pickup", 1.95, 0.0)
            place("Car_Trailer", -0.42, 0.0)
            for i, k, layer in ((0, 0, 0), (0, 1, 0), (0, 2, 0), (1, 0, 0), (1, 1, 0), (1, 2, 0), (2, 0, 0), (2, 1, 0), (0, 0, 1), (0, 1, 1), (1, 0, 1)):
                place("Apple_Box", -1.75 - i * 0.66, -0.52 + k * 0.52, 0.58 + layer * 0.3, 1 + k * 2 - i)
            place("Apple_Box", 0.35, 0.1, 0.64, 88)
            place("Apple_Box_Empty", -4.9, 1.0, 0.0, 30, 0, 0)
            place("Apple_Box_Empty", -4.4, -1.6, 0.2, -20, 90, 0)
            for x, y, turn in ((-4.9, 0.0, 0), (-4.2, 1.6, 90), (-5.6, -1.2, 200), (-2.6, -1.9, 50)):
                place("Apples_Leaves", x, y, 0.0, turn)
        # cover from the CAR to the lorry, and round it
        place("Concrete_Block", 14.4, -13.6, ROAD, 78)
        place("Concrete_Block", 12.6, -21.0, ROAD, 96)
        place("Van_Orange", 20.6, -12.4, ROAD, 176)
        place("Car_Suv_White", 15.6, -25.0, ROAD, 3)
        place("Concrete_Block", 23.1, -23.45, ROAD, 8)
        place("Concrete_Block", 23.3, -21.35, ROAD, -6)
        place("Pallet_Apples", 25.1, -18.65, ROAD, 12)
        place("Pallet", 24.3, -17.25, ROAD, 40)
        place("Pallet_Apples", 33.5, -18.65, ROAD, -84)
        place("Car_Hatch_Green", 35.4, -13.0, ROAD, 175)
        place("Crate_Big", 41.6, -14.9, ROAD, 14)
        place("Crate_Small", 42.95, -14.6, ROAD, -20)
        place("Car_Old_Cherry", 47.4, -13.6, ROAD, -2)
        place("Concrete_Block", 47.6, -18.4, ROAD, 80)
        place("Concrete_Block", 49.4, -25.2, ROAD, 4)
        for x, y in ((22.3, -16.6), (14.7, -19.3), (26.6, -20.0)):
            place("Cone", x, y, ROAD, x * 31)
        # the bus stop and the kiosk, just off the pavement
        place("Bus_Stop", 36.0, -7.0, 0.0, -3.1)
        place("Bus_Stop_Sign", 32.0, -7.9, 0.0, -60)
        place("Kiosk", 24.5, -6.4, 0.0, -2)
        place("Bin", 30.6, -6.7)
        place("Bench", 28.2, -6.8, 0.0, -3)
    with group("Road works"):       # the eastern end is dug up and shut
        for x, y, turn in ((52.4, -13.4, 88), (52.8, -17.0, 96), (52.2, -25.4, 84)):
            place("Road_Barrier", x, y, ROAD, turn)
        place("Sign_No_Entry", 51.2, -10.95, 0.0, -90)
        place("Sign_Road_Works", 51.0, -19.4, ROAD, -90)
        place("Excavator", 58.4, -17.4, ROAD, 200)
        place("Heap_Earth", 54.9, -20.6, ROAD, 30)
        place("Heap_Gravel", 60.9, -13.9, ROAD, 10)
        place("Pipe_Big", 56.6, -25.4, ROAD, 8)
        place("Pipe_Big", 59.4, -25.0, ROAD, 8)
        place("Pipe_Stack", 62.0, -21.2, ROAD, 86)
        place("Rubble_C", 58.6, -21.4, ROAD)
        place("Bricks", 62.4, -25.6, ROAD, 80)
        for x, y in ((53.0, -15.2), (53.4, -23.2), (55.4, -13.0), (56.4, -23.4)):
            place("Cone", x, y, ROAD, x * 31)
    with group("Lamps and poles"):
        north, south = aside(NORTH, PAVEMENT + 0.52), aside(SOUTH, -PAVEMENT - 0.52)
        for x in (-57.4, -42.0, -29.6, -19.2, -1.2, 21.6, 42.4, 57.6):
            place("Lamp_Post", *at(north, x), 0.0, slope_at(NORTH, x))
        for x in (-58.6, -41.6, -26.6, -13.4, 1.0, 17.0, 31.4, 45.4, 60.8):
            place("Lamp_Post", *at(south, x), 0.0, slope_at(SOUTH, x) + 180)
        beyond = aside(NORTH, PAVEMENT + 1.0)
        posts = [at(beyond, x) for x in (-62.6, -33.4, -2.2, 21.0, 43.2, 63.0)]
        for k, (x, y) in enumerate(posts):
            place("Pole", x, y, 0.0, yaw_of(posts[max(k - 1, 0)], posts[min(k + 1, len(posts) - 1)]) + 90)
        one("Pole_Wires", wires(posts))


# ------------------------------------------------------------------------------------------------ round the house

def garden():
    with group("Garden"):
        # in front of it: a path to the porch, flower beds, a summer house, hedges along the fence
        place("Gazebo", -35.4, 16.2, 0.0, -110)
        place("Gazebo_Roof_Ceiling", -35.4, 16.2, 0.0, -110)
        place("Grill", -31.6, 14.6, 0.0, 30)
        for n, (x, y) in enumerate(((-48.7, 18.0), (-41.0, 18.2))):
            place("Flower_Bed", x, y, 0.0, n * 40)
            for k, (dx, dy) in enumerate(((0.0, 0.1), (0.5, -0.3), (-0.5, -0.2), (0.1, -0.6))):
                place("Flowers_Leaves_" + "AB"[(n + k) % 2], x + dx, y + dy, 0.14, k * 80)
        line = aside(NORTH, PAVEMENT + 1.05)
        for x in (-42.9, -41.0, -39.1, -33.0, -31.1, -29.2):
            place("Hedge_Leaves", *at(line, x), 0.0, slope_at(NORTH, x))
        place("Bench", -45.2, 22.6, 0.0, 74)
        place("Car_Hatch_Blue", -28.4, 14.6, 0.0, 68)
        place("Tree_Apple_B", -50.6, 22.6, 0.0, 30)
        place("Tree_Apple_A", -31.2, 19.2, 0.0, 200)
        place("Tree_Birch", -39.6, 13.8, 0.0, 70)
        # the kitchen garden west of it: a greenhouse, beds, corn one can hide in
        place("Greenhouse_Ceiling", -59.7, 31.7, 0.0, 90)
        for x, turn in ((-60.95, 0), (-58.45, 180)):
            for y in (33.3, 35.7, 38.1):
                place("Tomatoes_Leaves", x, y, 0.0, 90 + turn)
        for x, y, crop in ((-60.8, 25.0, "Cabbage"), (-56.6, 24.6, "Carrots"), (-60.8, 27.2, "Pumpkins"), (-56.6, 26.8, "Cabbage"), (-60.8, 29.4, "Carrots"), (-56.6, 29.0, "Pumpkins")):
            place("Bed_" + crop, x, y, 0.0, x * 3 % 4 - 2)
        for n, y in enumerate((41.6, 42.7, 43.8, 44.9)):
            for k, x in enumerate((-61.8, -59.2, -56.6)):
                place("Corn_Leaves_" + "AB"[(n + k) % 2], x + n % 2 * 0.5, y, 0.0, (n * 2 + k) % 3 * 180)
        place("Scarecrow", -58.7, 30.9, 0.0, 170)
        place("Wheelbarrow", -55.2, 33.0, 0.0, 100)
        place("Barrel_Blue", -57.0, 40.3)
        place("Tree_Apple_C", -53.0, 38.2, 0.0, 10)
        # behind it, along the northern wall
        place("Shed", -41.0, 46.1, 0.0, 0)
        place("Outhouse", -47.6, 44.4, 0.0, 0)
        place("Haystack", -32.4, 44.7, 0.0, 40)
        place("Hay_Round", -34.9, 45.3, 0.0, 70)
        place("Wood_Pile", -37.4, 45.9, 0.0, 0)
        place("Stump", -44.4, 41.4, 0.0, 60)
        place("Clothes_Line", -27.0, 44.0, 0.0, 6)
        place("Tree_Lime", -21.8, 44.0, 0.0, 130)
        place("Tree_Apple_A", -51.0, 42.6, 0.0, 80)
        for x, y, colour in ((-45.4, 43.2, ""), (-43.2, 42.4, "_White"), (-34.0, 41.2, ""), (-55.0, 30.6, "_White")):
            place("Hen_Leaves" + colour, x, y, 0.0, x * 57)


def barn():
    f = farm.BARN_FLOOR
    with frame(*BARN):
        with group("Barn"):
            for name in ("Barn_Walls", "Barn_Roof_Ceiling", "Barn_Floor", "Barn_Loft_Ceiling", "Barn_Hay_Steps"):
                place(name, alone=True)
            # under the loft: a niche behind the bales, a bench by the window
            place("Hay_Stack_High", 1.75, 6.2, f, 2)
            place("Hay_Stack_Low", 1.3, 7.2, f, 0)
            place("Hay_Bale", 3.6, 6.3, f, 24)
            place("Workbench", 4.1, farm.BARN_WALL, f, 180)
            place("Barrel_Blue", 0.6, 1.0, f)
            place("Crate_Small", 0.7, 1.75, f, 12)
            # the high part
            place("Hay_Round", 6.1, 0.98, f, 4)
            place("Hay_Stack_Low", 9.9, 0.78, f, 0)
            place("Hay_Bale", 9.5, 1.75, f, 160)
            place("Ladder", 10.72, 6.6, f, 90, 0, 9)
            # up on the loft
            up = farm.LOFT
            place("Hay_Stack_Low", 1.35, 1.4, up, 90)
            place("Hay_Stack_Low", 3.6, 1.25, up, 4)
            place("Hay_Bale", 2.4, 6.9, up, -12)
            place("Hay_Bale", 1.0, 6.7, up, 84)
    with group("Barn yard"):
        place("Well", -13.7, 13.4, 0.0, 24)
        place("Garden_Table", -18.4, 9.6, 0.0, -24)
        place("Tree_Lime", -4.3, 12.4, 0.0, 40)
        place("Tree_Lime", -8.2, 43.0, 0.0, 130)
        place("Tree_Birch", -16.9, 44.0, 0.0, 20)
        place("Tree_Birch", -12.9, 44.2, 0.0, 200)
        for y in (10.8, 12.8, 14.8):
            place("Sunflowers_Leaves", 0.3, y, 0.0, 90 + y * 3)
        place("Wood_Pile", -3.4, 8.3, 0.0, -25)
        place("Barrel_Rust", -1.0, 6.6)
        place("Bricks", -2.4, 25.6, 0.0, 84)
        place("Stump", -14.6, 27.4, 0.0, 10)
        place("Crate_Big", -4.5, 24.3, 0.0, 20)
        place("Clothes_Line", -17.6, 32.6, 0.0, 78)
        place("Dog_House", -17.9, 26.9, 0.0, 74)
        with frame(-9.9, 32.2, 0.0, 14):        # the tractor before its cart
            place("Tractor", 1.95, 0.0)
            place("Cart_Hay", 0.0, 0.0)
        place("Haystack", -14.4, 38.0, 0.0, 0)
        place("Haystack", -10.2, 38.8, 0.0, 130)
        place("Hay_Round", -6.4, 27.2, 0.0, 20)
        place("Hay_Round", -7.6, 28.7, 0.0, 95)
        place("Car_Old_Sky", -4.2, 38.8, 0.0, 97)
        for x, y, colour in ((-9.6, 26.4, ""), (-10.9, 27.2, "_White"), (-11.6, 14.9, ""), (-16.0, 15.2, "_White"), (-12.4, 34.6, "")):
            place("Hen_Leaves" + colour, x, y, 0.0, x * 57)


# ------------------------------------------------------------------------------------------------ the shop and the market

def shop():
    f = town.STORE_FLOOR
    recipe("Window_Store", furniture.window, wide=2.2, high=1.55, thick=town.STORE_WALL)
    recipe("Door_Frame_18", furniture.door_frame, wide=1.8, thick=houses.OUTER, paint="trim")
    with frame(*SHOP):
        with group("Shop"):
            for name in ("Store_Walls", "Store_Floor", "Store_Roof_Ceiling"):
                place(name, alone=True)
            for x, z, _wide, _high in town.STORE_WINDOWS:
                place("Window_Store", x, 0.0, z)
            place("Door_Frame_18", 4.6, 0.0, f)
            place("Door_Glass", 3.74, 0.3, f, 100)
            place("Door_Glass", 5.46, 0.34, f, 80)
            place("Door_Wood", 1.12, 6.9, f, -98)
            # the counter with its shelves, goods along the walls, fridges at the back
            place("Store_Counter", 6.3, 2.4, f, -90)
            place("Store_Wall_Shelf", town.STORE_INNER, 2.4, f, -90)
            place("Store_Shelf", 3.0, 3.5, f, 0)
            place("Store_Wall_Shelf", town.STORE_WALL, 3.4, f, 90)
            for x in (3.75, 4.67, 5.59):
                place("Store_Fridge", x, 6.92, f)
            place("Lamp_Hanging", 4.4, 2.0, 3.28)
            place("Calendar", town.STORE_WALL + 0.005, 5.5, 1.5, 90)
            # the storeroom
            place("Store_Wall_Shelf_Short", 10.2, 0.28, f, 180)
            place("Cardboard_Boxes", 11.35, 4.3, f, 84)
            place("Crate_Big", 11.0, 6.2, f, 4)
            place("Crate_Small", 9.85, 6.45, f, -8)
            place("Pallet_Apples", 9.2, 1.75, f, 86)
            place("Lamp_Hanging", 10.2, 3.6, 3.28)
            # round it
            place("Dumpster", 7.6, 7.95, 0.0, 180)
            place("Crate_Big", 5.8, 8.0, 0.0, 6)
            place("Bin", 6.3, -0.5)
            place("Bench", 10.3, -0.5)
            place("Notice_Board", 0.5, -0.9, 0.0, 0)


def market():
    with group("Market"):
        for name, x, y, yaw in (("Stall_Red", 3.4, -2.6, 2), ("Stall_Blue", 7.5, -2.9, -2), ("Stall_Green", 11.8, -2.7, 3), ("Stall_Red", 16.2, -3.2, -3), ("Stall_Green", 5.0, 1.7, 180), ("Stall_Blue", 14.0, 1.6, 176)):
            place(name, x, y, 0.0, yaw)
        place("Notice_Board", 1.1, 1.0, 0.0, 74)
        place("Bench", 18.4, 0.6, 0.0, -90)
        place("Bin", 18.5, -1.0)
        for x, y, yaw in ((5.4, -1.4, 10), (5.3, -1.4, 6), (9.7, -2.1, 40), (14.0, -2.2, 80), (7.0, 1.4, 20)):
            place("Apple_Box", x, y, 0.3 if x == 5.3 else 0.0, yaw)
        place("Pallet_Apples", 18.2, -5.2, 0.0, 84)
        place("Crate_Big", 11.7, 2.2, 0.0, 8)
        place("Crate_Small", 2.0, -4.6, 0.0, 30)
        place("Barrel_Rust", 2.3, 4.9)


# ------------------------------------------------------------------------------------------------ behind the abandoned house

def garages():
    with group("Garages"):
        y = 40.95
        for x, name, roof in ((2.1, "Garage_Green", None), (5.7, "Garage_Open_Orange_Left", "Orange"), (8.9, "Garage_Open_Red_Right", "Red"), (12.5, "Garage_Grey", None), (16.1, "Garage_Open_Green", "Green"), (19.7, "Garage_Orange", None)):
            place(name, x, y)
            if roof:
                place(f"Garage_Roof_{roof}_Ceiling", x, y)
        place("Workbench", 5.4, y + 5.33, 0.03)
        place("Tyres", 4.6, y + 3.0, 0.03)
        place("Barrel_Rust", 10.0, y + 4.8, 0.03)
        place("Crate_Big", 8.3, y + 4.6, 0.03, 9)
        place("Tyre", 9.9, y + 3.9, 0.03, 30)
        place("Car_Old_White", 16.1, y + 3.05, 0.03, 90)
        # along the abandoned house's back wall
        place("Dumpster", 6.8, 35.4, 0.0, 182)
        place("Dumpster", 12.8, 35.3, 0.0, 178)
        place("Pallet", 14.8, 35.2, 0.0, 10)
        place("Crate_Big", 16.6, 35.5, 0.0, -6)
        place("Tyres", 1.2, 38.8)
        place("Van_Grey", 25.7, 41.8, 0.0, 96)
        place("Pallet", 23.0, 45.4, 0.0, 10)
        place("Tyres", 22.4, 44.0)
    with group("Yards"):
        # between the abandoned house and the orchard
        place("Concrete_Block", 21.0, 14.4, 0.0, 88)
        place("Wood_Pile", 20.4, 21.6, 0.0, 88)
        place("Crate_Big", 20.2, 10.6, 0.0, 14)
        place("Crate_Big", 25.2, 5.0, 0.0, 10)
        place("Barrel_Rust", 20.0, 30.2)
        place("Concrete_Block", 24.6, 22.2, 0.0, 86)
        place("Crate_Small", 24.7, 24.3, 0.0, 30)


# ------------------------------------------------------------------------------------------------ the two teams' yards

def yards():
    with group("Yards"):
        # the Terrorists': garages and sheds along the wall, a camp fire in the middle
        place("Barrel_Rust", 30.0, 45.0)
        place("Barrel_Rust", 30.7, 45.5)
        place("Shed", 34.6, 46.1, 0.0, 0)
        place("Tyres", 37.4, 45.7)
        place("Crate_Big", 38.8, 45.4, 0.0, 8)
        place("Crate_Small", 39.95, 45.6, 0.0, -12)
        place("Container_Open", 42.6, 44.9, 0.0, 0)
        place("Container_Roof_Ceiling", 42.6, 44.9, 0.0, 0)
        place("Crate_Small", 47.6, 45.5, 0.06, 5)
        place("Garage", 52.4, 40.85, 0.0, 0)
        place("Van_Brown", 57.6, 43.7, 0.0, 184)
        place("Water_Tower", 61.8, 40.0, 0.0, 0)
        place("Car_Suv_Black", 61.8, 22.6, 0.0, 92)
        place("Sandbags", 37.0, 23.4, 0.0, 6)
        place("Sandbags", 55.0, 23.2, 0.0, -10)
        place("Barrel_Rust", 62.6, 31.6)
        place("Barrel_Blue", 62.7, 32.4)
        place("Campfire", 40.6, 34.4, 0.0, 20)
        for x, y, yaw in ((39.0, 33.0, 40), (42.3, 33.4, -50), (40.6, 36.4, 4)):
            place("Log_Seat", x, y, 0.0, yaw)
        # the SWAT's: tents, floodlights, their cars
        place("Minibus_Police", -61.0, -34.8, 0.0, 86)
        place("Car_Police", -38.2, -43.6, 0.0, 178)
        place("Tent_Police", -48.4, -43.2, 0.0, 180)
        place("Camp_Table", -48.4, -43.8, 0.0, 178)
        place("Gear_Box", -45.2, -44.4, 0.0, 8)
        place("Gear_Box", -51.3, -44.0, 0.0, -80)
        place("Gear_Box", -51.2, -44.0, 0.42, -76)
        place("Flood_Light", -57.8, -43.2, 0.0, 150)
        place("Flood_Light", -29.4, -43.4, 0.0, 200)
        place("Tent_Big", -56.6, -13.4, 0.0, 100)
        place("Tent_Big_Ceiling", -56.6, -13.4, 0.0, 100)
        with frame(-56.6, -13.4, 0.0, 100):
            for x, y, yaw in ((-1.9, 2.9, 0), (1.9, 2.9, 0), (0.4, 3.55, 90)):
                place("Camp_Bed", x, y, 0.03, yaw)
            place("Gear_Box", -1.8, 1.2, 0.03, 4)
        place("Sandbags", -50.4, -12.8, 0.0, 172)
        place("Sandbags", -37.4, -15.4, 0.0, 160)
        place("Sandbags", -23.4, -26.6, 0.0, 96)
        place("Crate_Big", -62.2, -19.4, 0.0, 6)
        place("Crate_Small", -62.4, -18.1, 0.0, 20)
        place("Tree_Lime", -60.8, -5.6, 0.0, 10)
        place("Tree_Birch", -38.6, -12.4, 0.0, 40)
        place("Concrete_Block", -31.6, -14.8, 0.0, 70)
        place("Van_Grey", -61.6, -26.2, 0.0, 92)


def playground():
    with group("Playground"):
        place("Swings", -23.0, -34.6, 0.0, 84)
        place("Slide", -17.0, -34.0, 0.0, 190)
        place("Sandbox", -18.4, -38.6)
        place("Roundabout", -23.0, -39.4)
        place("Play_House", -13.8, -38.8, 0.0, -90)
        place("Play_House_Ceiling", -13.8, -38.8, 0.0, -90)
        place("Tyre_Fence", -21.6, -31.0, 0.0, 4)
        place("Tyre_Fence", -14.0, -31.2, 0.0, -5)
        place("Tyre_Swan", -12.6, -34.2, 0.0, 160)
        place("Tree_Lime", -22.8, -43.3, 0.0, 80)
        place("Bench_Round", -22.8, -43.3)
        place("Bench", -17.8, -44.4, 0.0, 180)
        place("Bin", -16.2, -44.5)
        place("Concrete_Block", -16.4, -26.4, 0.0, 62)
        place("Crate_Big", -12.2, -43.6, 0.0, 12)


# ------------------------------------------------------------------------------------------------ the orchards

TREES_EAST = [(30.4, 17.4), (36.8, 16.4), (43.0, 17.8), (56.2, 17.0), (61.4, 17.6), (29.8, 11.0), (35.8, 10.6), (42.2, 11.6), (56.0, 11.2), (61.2, 12.0), (30.4, 3.8),
              (36.8, 3.2), (43.4, 2.6), (56.6, 5.2), (61.4, 5.8), (30.2, -1.8), (36.8, -2.6), (46.6, -3.2), (57.4, -1.0), (61.6, -4.4)]
TREES_SOUTH = [(-2.4, -34.2), (5.6, -30.0), (12.2, -32.4), (22.4, -33.2), (33.0, -33.4), (40.0, -33.8), (50.8, -32.4), (0.8, -38.6), (8.4, -38.6), (21.0, -39.6), (28.2, -39.8), (35.6, -40.2),
               (43.4, -40.4), (50.6, -39.6), (56.6, -38.0), (-3.0, -42.8), (4.8, -42.9), (12.6, -42.8), (24.6, -43.0), (32.0, -43.1), (39.6, -43.0), (47.2, -43.1)]


def orchards():
    dice = random.Random(12)
    with group("Orchards"):
        for x, y in TREES_EAST + TREES_SOUTH:
            place("Tree_Apple_" + "ABC"[dice.randrange(3)], x, y, 0.0, dice.uniform(0, 360))
        for n, (x, y) in enumerate(TREES_EAST[::2] + TREES_SOUTH[1::2]):
            place("Apples_Leaves", x + dice.uniform(-0.8, 0.8), y + dice.uniform(-0.8, 0.8), 0.01, n * 70)
        # the eastern one: beehives, a ladder in a tree, boxes to pick the apples into, a tractor with its cart
        for n, (x, y) in enumerate(((31.0, 7.3), (32.3, 7.4), (33.6, 7.3), (58.4, 8.4), (59.6, 8.2))):
            place("Beehive_Yellow" if n % 2 else "Beehive_Blue", x, y, 0.0, -4 + n * 3)
        x, y = TREES_EAST[7]
        place("Ladder", x - 1.25, y - 0.2, 0.0, 90, 0, 17)
        place("Apple_Box", x - 1.9, y + 0.9, 0.0, 30)
        place("Apple_Box", x - 2.6, y + 0.7, 0.0, 60)
        place("Pallet_Apples", 39.4, 13.9, 0.0, 14)
        place("Wheelbarrow", 32.8, 13.8, 0.0, 200)
        with frame(41.8, 7.0, 0.0, 5):
            place("Tractor_Red", 1.95, 0.0)
            place("Cart_Hay", 0.0, 0.0)
        place("Haystack", 53.6, 14.4, 0.0, 70)
        place("Haystack", 40.6, -1.4, 0.0, 10)
        place("Hay_Round", 47.8, 11.0, 0.0, 30)
        place("Crate_Big", 59.6, 1.6, 0.0, -8)
        place("Crate_Small", 58.4, 1.3, 0.0, 24)
        place("Garden_Table", 58.8, 14.4, 0.0, 82)
        place("Wood_Pile", 33.6, 0.4, 0.0, 86)
        place("Barrel_Blue", 47.0, 16.2)
        # the southern one: a scarecrow that looks like somebody, beehives, a shed
        place("Scarecrow", 16.6, -38.4, 0.0, 200)
        for n, (x, y) in enumerate(((4.6, -36.0), (5.9, -35.8), (31.4, -37.2), (32.7, -37.3), (34.0, -37.1))):
            place("Beehive_Blue" if n % 2 else "Beehive_Yellow", x, y, 0.0, 176 + n * 3)
        place("Pallet_Apples", 9.2, -35.6, 0.0, 20)
        place("Wheelbarrow", 18.0, -34.0, 0.0, 40)
        place("Crate_Big", 25.0, -34.8, 0.0, -10)
        place("Apple_Box", 23.8, -35.2, 0.0, 14)
        place("Crate_Big", -0.4, -31.0, 0.0, 16)
        place("Crate_Small", -1.6, -30.8, 0.0, -8)
        place("Wood_Pile", 39.0, -38.8, 0.0, 4)
        place("Shed", 60.4, -41.6, 0.0, 178)
        place("Barrel_Blue", 57.6, -44.4)
        place("Ladder", TREES_SOUTH[3][0] + 1.3, TREES_SOUTH[3][1] - 0.2, 0.0, -90, 0, 17)
        place("Tyres", 48.2, -34.6)
        place("Haystack", 16.4, -43.2, 0.0, 30)
        place("Haystack", 45.2, -33.8, 0.0, 200)
        place("Hay_Round", 53.4, -43.4, 0.0, 12)
        place("Hay_Round", 54.2, -41.9, 0.0, 100)
        place("Outhouse", 62.1, -36.4, 0.0, -90)


# ------------------------------------------------------------------------------------------------ grass and bushes

def built():
    """Where no grass may grow: floors, pavings, paths, big things."""
    return [corners(HOUSE[0], HOUSE[1], HOUSE[3], -0.4, -0.4, 28.1, 11.6), corners(HOUSE[0], HOUSE[1], HOUSE[3], 16.3, 11.0, 28.1, 16.2), corners(HOUSE[0], HOUSE[1], HOUSE[3], 8.6, -2.6, 12.0, 0.0),
            corners(*RUIN[:2], 0, -0.4, -0.4, 17.0, 25.4), corners(SHOP[0], SHOP[1], SHOP[3], -0.4, -1.6, 13.4, 8.9), corners(*BARN[:2], 0, -1.2, -0.4, 11.4, 8.4),
            [(-0.4, 40.6), (22.0, 40.6), (22.0, 46.5), (-0.4, 46.5)], [(-62.0, 31.3), (-57.4, 31.3), (-57.4, 40.0), (-62.0, 40.0)], [(-63.2, 40.8), (-54.4, 40.8), (-54.4, 45.7), (-63.2, 45.7)],
            corners(-35.4, 16.2, -110, -2.0, -2.0, 2.0, 2.0), corners(-56.6, -13.4, 100, -2.8, -0.4, 2.8, 4.4), corners(41.8, 7.0, 5, -5.2, -1.4, 4.2, 1.4), corners(-9.9, 32.2, 14, -5.2, -1.4, 4.2, 1.4),
            [(42.4, 43.4), (48.8, 43.4), (48.8, 46.4), (42.4, 46.4)], MARKET, FORECOURT, SAND, YARD_T, YARD_SWAT] + [strip(points, wide + 0.4) for points, wide in TRAILS]


def grow():
    """Grass, flowers and bushes along the fences and walls, and thinly everywhere else; never where people walk most."""
    dice = random.Random(77)
    taken = built()
    kinds = ["Grass_Leaves_A", "Grass_Leaves_B", "Grass_Leaves_Dry"]

    def grass(x, y, flowers=0.0, bushes=0.0):
        chance, kind, turn = dice.random(), kinds[dice.randrange(3)], dice.uniform(0, 360)
        if any(inside(outline, x, y) for outline in taken):
            return
        if chance < flowers:
            kind = "Flowers_Leaves_" + "AB"[dice.randrange(2)]
        elif chance > 1.0 - bushes:
            kind = "Bush_Leaves_" + "AB"[dice.randrange(2)]
        place(kind, x, y, 0.0, turn)

    north, south = aside(NORTH, PAVEMENT + 0.75), aside(SOUTH, -PAVEMENT - 0.75)
    for line, gaps in ((north, ((-47.8, -44.4), (-26.6, -23.8), (-18.4, 0.0), (2.2, 15.6), (20.2, 41.4), (51.8, 54.4))), (south, ((-53.9, -43.6), (-24.2, -21.0), (-10.4, -6.8), (2.2, 15.6), (26.0, 29.2), (43.6, 47.0), (56.0, 59.4)))):
        x = -63.2
        while x < 63.4:
            if not any(a < x < b for a, b in gaps):
                px, py = at(line, x)
                grass(px, py + dice.uniform(-0.3, 0.3), 0.2)
            x += dice.uniform(1.5, 3.1)
    edge = [(x, NORTH_END - 1.0) for x in range(-62, 63, 3)] + [(x, SOUTH_END + 0.6) for x in range(-62, 63, 3)] + [(-EAST + 0.9, y) for y in range(-43, 1, 3)] + [(EAST - 0.9, y) for y in range(-7, 45, 3)]
    for x, y in edge:
        grass(x + dice.uniform(-1, 1), y, 0.0, 0.16)
    for x0, y0, x1, y1, many in ((-50.0, 12.0, -27.0, 26.0, 16), (-54.0, 36.0, -20.0, 45.6, 16), (-22.0, 8.0, 1.0, 45.0, 30), (18.8, 0.0, 28.0, 44.0, 18), (27.4, -4.0, 63.0, 20.4, 48), (-6.0, -45.0, 60.6, -30.4, 56),
                                 (-63.0, -44.0, -56.0, 2.0, 12), (-54.0, -16.0, -26.0, -4.0, 12), (-26.0, -31.0, -11.0, -22.0, 8), (-63.2, 22.0, -53.0, 41.0, 12), (20.0, -31.0, 63.0, -28.6, 8)):
        for _ in range(many):
            grass(dice.uniform(x0, x1), dice.uniform(y0, y1), 0.05)
    # bushes one can hide behind, where the ways are long
    for x, y in ((-55.8, 21.0), (-37.6, 12.2), (-24.2, 13.0), (-20.6, 33.6), (-12.2, 24.9 + 1.2), (-2.6, 15.8), (19.6, 5.6), (27.0, 18.2), (27.2, 9.0), (27.4, 28.6), (44.6, 20.6), (52.0, 20.8), (63.0, 25.8), (-35.0, -12.6), (-46.8, -9.6), (-19.4, -27.2),
                 (-12.8, -27.2), (0.6, -33.6), (19.6, -30.8), (42.2, -31.4), (15.0, -40.4), (37.2, -42.2), (60.2, -34.0)):
        place("Bush_Leaves_" + "AB"[dice.randrange(2)], x, y, 0.0, dice.uniform(0, 360))


# ------------------------------------------------------------------------------------------------ what is seen over the walls

def surroundings():
    with group("Behind the walls"):
        for name, x, y, yaw in (("White", -53.0, 48.1, 0), ("Brick", -29.6, 48.3, 1), ("Tall", -8.6, 48.3, -1), ("White", 12.6, 48.1, 0), ("Brick", 34.8, 48.3, -2), ("Tall", 56.0, 48.4, 2),
                                ("White", 65.8, 15.0, -90), ("Brick", 65.8, 34.0, -90), ("Tall", 66.0, -38.0, -90), ("Brick", -66.0, -16.0, 90), ("Tall", -66.2, 37.0, 90), ("White", -65.8, -35.0, 90),
                                ("White", -45.0, -47.2, 180), ("Brick", -17.0, -47.4, 180), ("Tall", 9.6, -47.4, 180), ("Brick", 38.4, -47.4, 180)):
            place("Back_House_" + name, x, y, 0.0, yaw)
        place("Shop", 65.8, -20.0, 0.0, -90)
        for x, y in ((-43.6, 48.8), (-40.2, 49.1), (-21.0, 48.8), (-17.8, 49.0), (0.6, 48.7), (3.8, 49.0), (22.0, 48.9), (25.2, 48.7), (44.0, 48.8), (47.2, 49.1), (65.8, 25.0), (66.0, 5.6), (65.8, 2.2), (66.0, -30.0), (65.8, -46.6), (-65.8, 17.0), (-66.0, 26.0),
                     (-65.8, 28.6), (-66.0, -3.0), (-65.8, -6.6), (-66.0, -25.0), (-65.8, -44.6), (-57.0, -47.8), (-33.6, -47.9), (-30.4, -48.0), (-5.8, -47.8), (-2.6, -48.0), (20.8, -47.8), (24.6, -48.0), (28.0, -47.8), (49.4, -48.0), (53.2, -47.8), (57.0, -48.0)):
            place("Tree_Poplar", x, y, 0.0, x * 17 + y * 5)
    # "Behind_...": the game leaves these off the radar and gives them no collider (ModelMap.cs)
    for thing in list(collection("Behind the walls").objects):
        thing.name = "Behind_" + thing.name


# ------------------------------------------------------------------------------------------------ the owner's fences that close a site

# What the closed versions have besides: walls of concrete panels, stretched by hand. Which file, and for each of its
# panels from where to where it goes now.
CLOSED = {
    "closedA": {"3DModel_Custom.001": ((-2.76, -7.63), (22.2, -10.1)), "3DModel_Custom.002": ((29.3, 47.4), (21.16, -10.07)), "3DModel_Custom.003": ((-59.4, 4.9), (-37.5, -4.7))},
    "closedB": {"3DModel_Custom": ((20.5, -9.92), (67.0, -10.9)), "3DModel_Custom.001": ((-2.76, -7.63), (22.2, -10.1)), "3DModel_Custom.002": ((-9.86, -20.7), (-8.0, -46.7)), "3DModel_Custom.003": ((-22.8, 1.15), (-1.2, -8.4))},
}


def stretch(panel, start, end):
    """Lays the panel between two points: turned and stretched along its length, as high and thick as it was, its front
    to the right of the way from the first to the second."""
    box = [Vector(c) for c in panel.bound_box]
    lo, hi = Vector([min(c[k] for c in box) for k in range(3)]), Vector([max(c[k] for c in box) for k in range(3)])
    was = panel.matrix_world.copy()
    size = was.to_scale()
    start, end = Vector((*start, 0)), Vector((*end, 0))
    long = (end - start).length / (hi.x - lo.x)
    turn = Matrix.Rotation(math.atan2(end.y - start.y, end.x - start.x), 4, "Z")
    new = turn @ Matrix.Diagonal((long, size.y, size.z, 1.0))
    middle = Vector(((lo.x + hi.x) / 2, (lo.y + hi.y) / 2, 0.0))
    now = new @ middle
    spot = (start + end) / 2 - now
    new.translation = (spot.x, spot.y, was.translation.z)
    if panel.parent:        # whose own size would slant it
        panel.matrix_parent_inverse = panel.parent.matrix_world.inverted()
    panel.matrix_basis = new


def close(which):
    """Adds that file's own fences to the map and saves it under the closed version's name."""
    here = set(bpy.data.objects.keys())
    with bpy.data.libraries.load(os.path.join(BLENDS, f"street_small_{which}.blend"), link=False) as (theirs, ours):
        extra = [name for name in theirs.objects if name not in SMALL_NAMES]
        ours.objects = list(extra)
    added = [thing for thing in ours.objects if thing is not None]
    home = bpy.data.collections.new("Fences of the closed site")
    bpy.context.scene.collection.children.link(home)
    for thing in added:
        home.objects.link(thing)
    bpy.context.view_layer.update()
    done = set()
    for thing in added:
        print("CLOSED", which, thing.type, thing.name, "parent", thing.parent and thing.parent.name, [round(v, 2) for v in thing.matrix_world.translation], [round(v, 2) for v in thing.matrix_world.to_scale()])
    for name, (start, end) in CLOSED[which].items():
        stretch(next(t for t in added if t.type == "MESH" and t.name == name), start, end)
        done.add(name)
    assert done == {t.name for t in added if t.type == "MESH"}, (which, [t.name for t in added])
    assert not here & {t.name for t in added}
    save(f"street_{which}.blend")
    for thing in added:
        bpy.data.objects.remove(thing)
    bpy.data.collections.remove(home)
    bpy.data.orphans_purge(do_recursive=True)


def save(name):
    bpy.context.scene["models"] = True      # Tools/export_map_fbx.py: made of models that share their meshes, faces the right way out
    bpy.ops.file.make_paths_relative()      # the pictures are found on another computer too
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(BLENDS, name), compress=True)
    print("SAVED", name, len([o for o in bpy.data.objects if o.type == "MESH"]), "things")


# ------------------------------------------------------------------------------------------------ all of it

if not os.path.exists(os.path.join(PROJECT, "Art", "Textures", "street_Film.png")):
    textures.film()
for module in (vehicles, nature, things, furniture, houses, lorry, town, farm):
    module.register()
SMALL_NAMES = set(bpy.data.objects.keys())
take_over()
lay_ground()
fences()
crash()
markings()
street()
garden()
barn()
shop()
market()
garages()
yards()
playground()
orchards()
with group("Plants"):
    grow()
surroundings()
invisible_walls()
bpy.data.orphans_purge(do_recursive=True)
save("street_map.blend")
here = [o for o in bpy.data.objects if o.type == "MESH"]
print(f"STREET {len(here)} things, {len({o.data.name for o in here})} models, {sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in here)} triangles")
heavy = sorted(((sum(len(p.vertices) - 2 for p in MESHES[n].polygons) * COUNTS[n], COUNTS[n], n) for n in COUNTS if n in MESHES), reverse=True)[:24]
print("STREET most triangles:", ", ".join(f"{n} x{c} {t}" for t, c, n in heavy))
if "--open-only" not in sys.argv:
    for version in CLOSED:
        close(version)
