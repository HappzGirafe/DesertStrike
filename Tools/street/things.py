"""The Street map's small things out of doors: fences half as high as a person, the walls round the map, lamp posts and
poles, what the police put round the crash, the bus stop, and what stands about in the yards and the orchards.
"""
import math
import random

from .kit import UP, Vector, recipe
from .signs import uv

FENCE_HIGH = 0.9     # half a person (1.8 m): one can jump over it and shoot over it


# ------------------------------------------------------------------------------------------------ fences and walls

def _picket(m, paint, tips, x, wide, high, low=0.0):
    """One pointed board standing on z = low, its front at y = -0.024; its tip has its own colour. 18 triangles."""
    w, neck, y0, y1 = wide / 2, high - 0.13, -0.024, 0.0
    side = [(x - w, low), (x + w, low), (x + w, neck), (x, high), (x - w, neck)]
    p = [(a, y0, z) for a, z in side] + [(a, y1, z) for a, z in side]
    m.add(paint, p, [(0, 1, 2, 4), (6, 5, 9, 7), (1, 6, 7, 2), (5, 0, 4, 9)])
    m.add(tips or paint, p, [(4, 2, 3), (7, 9, 8), (2, 7, 8, 3), (9, 4, 3, 8)])


def picket(m, paint="pick_green", tips=None, post="wood_dark", missing=(), crooked=0.0, seed=1):
    """Two metres of picket fence from x = 0 to 2, its pickets on the street's side (-y)."""
    dice = random.Random(seed)
    m.box(post, -0.045, 0.0, -0.1, 0.045, 0.09, FENCE_HIGH + 0.02, "b")
    for z in (0.24, 0.64):
        m.box(post, 0.0, 0.0, z, 2.0, 0.04, z + 0.07, "xX")
    for n in range(11):
        if n in missing:
            continue
        with m.at(0.091 + n * 0.1818, 0, 0.04, pitch=dice.uniform(-crooked, crooked)):
            _picket(m, paint, tips, 0.0, 0.148, FENCE_HIGH - 0.04 - dice.uniform(0, 0.02))


def fence_post(m, paint="wood_dark"):
    m.box(paint, -0.06, -0.03, -0.1, 0.06, 0.09, FENCE_HIGH + 0.1)
    m.hull(paint, [(x, y, FENCE_HIGH + 0.1) for x in (-0.075, 0.075) for y in (-0.045, 0.105)] + [(0, 0.03, FENCE_HIGH + 0.2)])


def gate(m, paint="pick_green", tips="trim"):
    """An open wicket: its leaf hangs on a post at x = 0 and stands wide open along +x."""
    for z in (0.2, 0.62):
        m.box("wood_dark", 0.02, 0.0, z, 1.0, 0.035, z + 0.07)
    m.beam("wood_dark", (0.06, 0.017, 0.27), (0.96, 0.017, 0.62), 0.035, 0.06)
    for n in range(6):
        _picket(m, paint, tips, 0.09 + n * 0.165, 0.138, 0.86, 0.06)
    m.box("black", 0.86, -0.05, 0.6, 0.98, -0.02, 0.63)


def concrete_panel(m, wide=3.0, high=2.8):
    """The concrete fence that stands round everything: diamonds on its face (-y)."""
    m.box("@industrial_Wall_Concrete/3", 0, 0.0, -0.1, wide, 0.14, high, "bxX")
    m.box("concrete_dark", 0, -0.03, 0.0, wide, 0.0, 0.16, "bYxX")
    m.box("concrete_dark", 0, -0.03, high - 0.12, wide, 0.0, high, "YxX")
    m.box("concrete_dark", 0, -0.03, 0.16, 0.1, 0.0, high - 0.12, "btYx")
    m.box("concrete_dark", wide - 0.1, -0.03, 0.16, wide, 0.0, high - 0.12, "btYX")
    across, up = 4, 3
    sx, sz = (wide - 0.2) / across, (high - 0.28) / up
    for i in range(across):
        for k in range(up):
            x, z = 0.1 + (i + 0.5) * sx, 0.16 + (k + 0.5) * sz
            p = [(x - sx / 2, 0.0, z), (x, 0.0, z - sz / 2), (x + sx / 2, 0.0, z), (x, 0.0, z + sz / 2), (x, -0.05, z)]
            m.add("concrete", p, [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)])


def metal_panel(m, wide=3.0, high=2.4):
    """Green profiled sheet between brick pillars (the pillar at x = 0)."""
    m.box("@industrial_Building_Brick/2", -0.2, -0.1, -0.1, 0.2, 0.3, high + 0.12)
    m.box("concrete", -0.25, -0.15, high + 0.12, 0.25, 0.35, high + 0.2)
    m.box("@industrial_Container_Green/1.6", 0.2, 0.08, 0.12, wide - 0.2, 0.12, high)
    m.box("concrete_dark", 0.2, 0.02, -0.1, wide - 0.2, 0.18, 0.14)
    for z in (0.5, high - 0.4):
        m.box("dark", 0.2, 0.12, z, wide - 0.2, 0.17, z + 0.06)


def hoarding(m, wide=2.5, high=2.6):
    """The road is closed: corrugated iron on concrete feet, painted red and white along its top."""
    m.box("@industrial_Metal_Light/1.8", 0, 0.0, 0.1, wide, 0.04, high)
    for n in range(10):
        m.box("tape_red" if n % 2 else "white", n * wide / 10, -0.015, high - 0.42, (n + 1) * wide / 10, 0.0, high - 0.12, "YxX")
    for x in (0.25, wide - 0.25):
        m.box("steel", x - 0.04, 0.04, 0, x + 0.04, 0.12, high - 0.1)
        m.beam("steel", (x, 0.1, high * 0.7), (x, 0.95, 0.12), 0.05, 0.05)
        m.box("concrete", x - 0.25, 0.65, 0, x + 0.25, 1.15, 0.26)
    m.box("concrete", 0.05, -0.25, 0, 0.45, 0.35, 0.18)


# ------------------------------------------------------------------------------------------------ along the street

def lamp_post(m, high=6.6):
    m.cylinder("concrete", (0, 0, -0.1), (0, 0, 1), 0.14, high, sides=8, top=0.08)
    m.cylinder("concrete_dark", (0, 0, 0), (0, 0, 1), 0.2, 0.35, sides=8, top=0.17)
    m.tube("steel", [(0, 0, high - 0.35), (0, -0.25, high + 0.15), (0, -0.9, high + 0.42), (0, -1.45, high + 0.45)], 0.035, 5)
    m.hull("steel", [(x, y, z) for x in (-0.13, 0.13) for y, z in ((-1.35, high + 0.5), (-2.0, high + 0.46), (-1.35, high + 0.4), (-2.0, high + 0.4))])
    m.box("headlight", -0.1, -1.95, high + 0.37, 0.1, -1.42, high + 0.4)


def pole(m, high=7.4):
    """A wooden pole for the wires."""
    m.cylinder("bark", (0, 0, -0.2), (0, 0, 1), 0.13, high + 0.2, sides=7, top=0.09)
    m.box("concrete_dark", -0.12, -0.24, 0, 0.12, -0.1, 1.5)
    m.box("bark", -0.8, -0.05, high - 0.55, 0.8, 0.05, high - 0.44)
    for x in (-0.7, -0.25, 0.25, 0.7):
        m.cylinder("white", (x, 0, high - 0.44), (0, 0, 1), 0.035, 0.13, sides=6)


def cone(m):
    m.box("cone", -0.19, -0.19, 0, 0.19, 0.19, 0.035)
    m.cylinder("cone", (0, 0, 0.035), (0, 0, 1), 0.13, 0.2, sides=9, top=0.095)
    m.cylinder("white", (0, 0, 0.235), (0, 0, 1), 0.097, 0.1, sides=9, top=0.076)
    m.cylinder("cone", (0, 0, 0.335), (0, 0, 1), 0.075, 0.2, sides=9, top=0.032)


def barrier(m):
    """A striped road barrier on two feet."""
    for x in (-0.75, 0.75):
        m.beam("steel", (x, -0.28, 0.02), (x, 0, 0.98), 0.05, 0.04)
        m.beam("steel", (x, 0.28, 0.02), (x, 0, 0.98), 0.05, 0.04)
    for z in (0.5, 0.82):
        for n in range(8):
            m.box("tape_red" if n % 2 else "white", -1.0 + n * 0.25, -0.05, z, -0.75 + n * 0.25, -0.02, z + 0.17)
    for x in (-0.9, 0.9):
        m.cylinder("*blinker", (x, -0.03, 1.0), (0, 0, 1), 0.07, 0.13, sides=8)


def concrete_block(m):
    """A concrete road block (a Jersey barrier), 2 m long, 0.85 m high."""
    m.prism("@industrial_Wall_Concrete/2", [(-0.3, 0), (0.3, 0), (0.3, 0.18), (0.13, 0.42), (0.1, 0.85), (-0.1, 0.85), (-0.13, 0.42), (-0.3, 0.18)], -1.0, 1.0)
    for s in (-1, 1):
        for n in range(4):
            y = -0.88 + n * 0.5
            m.add("tape_red", [(s * 0.105, y, 0.75), (s * 0.105, y + 0.25, 0.75), (s * 0.123, y + 0.25, 0.5), (s * 0.123, y, 0.5)],
                  [(0, 1, 2, 3) if s < 0 else (3, 2, 1, 0)])


def triangle(m):
    """A warning triangle."""
    with m.at(0, 0, 0.03, roll=-10):
        a, b = 0.27, 0.19
        c = [(math.cos(math.radians(w)), math.sin(math.radians(w)) + 0.5) for w in (90, 210, 330)]
        for k in range(3):
            (x0, z0), (x1, z1) = c[k], c[(k + 1) % 3]
            m.beam("*red_lamp", (x0 * a, 0, z0 * a), (x1 * a, 0, z1 * a), 0.012, 0.05, up=(0, 1, 0))
        del b
    m.box("dark", -0.16, -0.12, 0, 0.16, 0.12, 0.02)


def tape_post(m):
    m.cylinder("steel", (0, 0, 0), (0, 0, 1), 0.025, 1.05, sides=6)
    m.cylinder("dark", (0, 0, 0), (0, 0, 1), 0.17, 0.05, sides=8)


def road_sign(m, sign="no_entry", high=2.5):
    m.cylinder("steel", (0, 0, -0.1), (0, 0, 1), 0.035, high + 0.1, sides=6)
    m.cylinder("dark", (0, -0.04, high - 0.32), (0, -1, 0), 0.36 if sign != "road_works" else 0.1, 0.012, sides=20)
    m.card("@street_Signs/fit", (0, -0.056, high - 0.32), (1, 0, 0), UP, 0.7, 0.7, uv(sign))


def bus_stop(m):
    """A shelter 4 m long, open towards -y, with a bench."""
    for x in (-1.95, 0.0, 1.95):
        m.box("dark", x - 0.04, 0.62, 0, x + 0.04, 0.7, 2.3)
    for x in (-1.95, 1.95):
        m.box("dark", x - 0.04, -0.72, 0, x + 0.04, -0.64, 2.36)
    m.slab("trim_blue", (-2.15, -0.95, 2.5), (2.15, -0.95, 2.5), (2.15, 0.85, 2.34), (-2.15, 0.85, 2.34), 0.08, under="white")
    for x in (-1.93, 0.05):
        m.box("#glass", x, 0.65, 0.35, x + 1.88, 0.67, 2.1)
    m.box("#glass", -1.96, -0.6, 0.35, -1.94, 0.6, 2.1)
    m.box("dark", 1.94, -0.6, 0.35, 1.97, 0.6, 2.1)
    m.card("@street_Signs/fit", (1.93, 0.0, 1.35), (0, -1, 0), UP, 0.85, 1.19, uv("poster_1"))
    m.card("@street_Signs/fit", (1.98, 0.0, 1.35), (0, 1, 0), UP, 0.85, 1.19, uv("poster_2"))
    for y in (0.2, 0.36, 0.52):
        m.box("wood_light", -1.6, y - 0.06, 0.45, 1.2, y + 0.06, 0.5)
    for x in (-1.4, 1.0):
        m.box("dark", x - 0.03, 0.16, 0, x + 0.03, 0.56, 0.45)


def stop_sign(m):
    m.cylinder("steel", (0, 0, -0.1), (0, 0, 1), 0.035, 2.9, sides=6)
    m.box("dark", -0.29, -0.05, 2.2, 0.29, -0.035, 2.78)
    m.card("@street_Signs/fit", (0, -0.055, 2.49), (1, 0, 0), UP, 0.56, 0.56, uv("stop"))
    m.card("@street_Signs/fit", (0, -0.03, 2.49), (-1, 0, 0), UP, 0.56, 0.56, uv("stop"))
    m.box("dark", -0.2, -0.05, 1.3, 0.2, -0.035, 1.86)
    m.card("@street_Signs/fit", (0, -0.055, 1.58), (1, 0, 0), UP, 0.39, 0.54, uv("timetable"))


def bench(m):
    for y in (-0.16, 0.0, 0.16):
        m.box("wood_light", -0.9, y - 0.065, 0.43, 0.9, y + 0.065, 0.47)
    for z in (0.62, 0.8):
        m.box("wood_light", -0.9, 0.25, z, 0.9, 0.29, z + 0.13)
    for x in (-0.7, 0.7):
        m.box("dark", x - 0.03, -0.2, 0, x + 0.03, -0.14, 0.43)
        m.box("dark", x - 0.03, 0.22, 0, x + 0.03, 0.28, 0.95)
        m.box("dark", x - 0.03, -0.2, 0.38, x + 0.03, 0.25, 0.43)


def bin_(m):
    m.lathe("bin", [(0.19, 0.08), (0.25, 0.75), (0.23, 0.75), (0.17, 0.2)], 9)
    m.cylinder("dark", (0, 0, 0), (0, 0, 1), 0.05, 0.1, sides=6)
    m.ball("white", (0.05, 0.03, 0.62), 0.14, 1, (1, 1, 0.7), 0.2, 3)


def dumpster(m, paint="bin"):
    m.hull(paint, [(x * 0.68, y * 0.5, 0.25) for x in (-1, 1) for y in (-1, 1)] + [(x * 0.78, y * 0.62, 1.2) for x in (-1, 1) for y in (-1, 1)])
    m.slab("dark", (-0.82, -0.66, 1.24), (0.82, -0.66, 1.24), (0.82, 0.66, 1.34), (-0.82, 0.66, 1.34), 0.06)
    for x in (-0.55, 0.55):
        for y in (-0.38, 0.38):
            m.cylinder("tyre", (x - 0.03, y, 0.11), (1, 0, 0), 0.11, 0.06, sides=8)
    for x in (-0.8, 0.8):
        m.box("dark", x - 0.03, -0.4, 0.95, x + 0.03, 0.4, 1.0)


def kiosk(m):
    """A closed newspaper kiosk."""
    m.box("trim_blue", -1.3, -0.95, 0.0, 1.3, 0.95, 0.9)
    m.box("white", -1.25, -0.9, 0.9, 1.25, 0.9, 2.3)
    m.box("*screen", -1.1, -0.93, 1.05, 1.1, -0.9, 1.95)
    for n in range(5):
        m.box("steel", -1.12 + n * 0.56 - 0.02, -0.96, 1.0, -1.12 + n * 0.56 + 0.02, -0.92, 2.0)
    m.box("trim_blue", -1.45, -1.25, 2.3, 1.45, 1.05, 2.5)
    m.box("wood_light", -1.2, -1.2, 0.9, 1.2, -0.95, 0.94)
    m.card("@street_Signs/fit", (-0.7, -0.955, 0.47), (1, 0, 0), UP, 0.55, 0.77, uv("poster_2"))
    m.card("@street_Signs/fit", (0.75, -0.955, 0.47), (1, 0, 0), UP, 0.55, 0.77, uv("poster_1"))


# ------------------------------------------------------------------------------------------------ yards and orchards

def crate(m, size=1.0):
    h = size / 2
    m.box("@industrial_Crate_Wood/fit", -h, -h, 0, h, h, size)


def apple_box(m, full=True, seed=1, rows=(4, 3, 0.07)):
    """An open box of apples, 0.6 x 0.4 m; rows: how many along and across, and how big."""
    m.box("wood_pale", -0.3, -0.2, 0.0, 0.3, 0.2, 0.03, "t" if full else "")
    for z in (0.03, 0.17):
        for s in (-1, 1):
            inside = ("y" if s > 0 else "Y") if full and z < 0.1 else ""
            m.box("wood_pale", -0.3, s * 0.185, z, 0.3, s * 0.2, z + 0.12, inside)
            m.box("wood_pale", s * 0.285, -0.185, z, s * 0.3, 0.185, z + 0.12, "yY" + inside.replace("y", "x").replace("Y", "X"))
    if not full:
        for x in (-0.27, 0.27):
            for y in (-0.17, 0.17):
                m.box("wood_light", x - 0.015, y - 0.015, 0.03, x + 0.015, y + 0.015, 0.29, "b")
    if full:
        dice = random.Random(seed)
        along, across, size = rows
        for i in range(along):
            for k in range(across):
                x, y = (i + 0.5) / along * 0.56 - 0.28, (k + 0.5) / across * 0.36 - 0.18
                m.ball("apple" if dice.random() < 0.75 else "apple_green", (x, y, 0.2 + dice.uniform(0, 0.03)), size, 1, hide=lambda p: p.z < 0.2)
        m.box("apple", -0.285, -0.185, 0.12, 0.285, 0.185, 0.2, "bxXyY")


def fallen_apples(m, seed=1, many=10, wide=0.9):
    dice = random.Random(seed)
    for _ in range(many):
        a, r = dice.uniform(0, 2 * math.pi), wide * math.sqrt(dice.random())
        m.ball("~apple", (math.cos(a) * r, math.sin(a) * r, 0.05), 0.06, 1, hide=lambda p: p.z < 0.03)


def pallet(m, load=0):
    """A pallet; load: how many layers of apple boxes stand on it (4 to a layer)."""
    for y in (-0.36, 0.0, 0.36):
        m.box("wood", -0.6, y - 0.05, 0.0, 0.6, y + 0.05, 0.1)
    for n in range(5):
        x = -0.52 + n * 0.26
        m.box("wood_light", x - 0.08, -0.42, 0.1, x + 0.08, 0.42, 0.13)
    for layer in range(load):
        for x in (-0.31, 0.31):
            for y in (-0.205, 0.205):
                with m.at(x, y, 0.13 + layer * 0.29):
                    if layer == load - 1:
                        apple_box(m, seed=int(x > 0) * 2 + int(y > 0), rows=(4, 2, 0.085))
                    else:   # a box under others: its boards and the apples between them
                        m.box("apple", -0.285, -0.185, 0.0, 0.285, 0.185, 0.29, "bt")
                        for z in (0.0, 0.17):
                            m.box("wood_pale", -0.3, -0.2, z, 0.3, 0.2, z + 0.12, ("X" if x < 0 else "x") + ("Y" if y < 0 else "y"))


def barrel(m, paint="car_blue", water=False):
    m.lathe(paint, [(0.29, 0), (0.29, 0.28), (0.305, 0.3), (0.29, 0.32), (0.29, 0.56), (0.305, 0.58), (0.29, 0.6), (0.297, 0.88)], 11)
    m.disc("water" if water else "dark", (0, 0, 0.885), (0, 0, 1), 0.27, 11)


def tyres(m, many=4, seed=1):
    dice = random.Random(seed)
    for n in range(many):
        x, y = dice.uniform(-0.05, 0.05), dice.uniform(-0.05, 0.05)
        m.lathe("tyre", [(0.2, 0.02), (0.31, 0.0), (0.33, 0.06), (0.33, 0.15), (0.31, 0.2), (0.2, 0.18)], 11, (x, y, n * 0.2))


def beehive(m, paint="pick_blue"):
    """A beehive: orchards keep them, and they are good cover."""
    for x in (-0.22, 0.22):
        for y in (-0.22, 0.22):
            m.box("wood_dark", x - 0.03, y - 0.03, 0, x + 0.03, y + 0.03, 0.25)
    m.box(paint, -0.3, -0.3, 0.22, 0.3, 0.3, 0.72)
    m.box("trim", -0.32, -0.32, 0.7, 0.32, 0.32, 0.75)
    m.box(paint, -0.29, -0.29, 0.75, 0.29, 0.29, 1.05)
    m.slab("steel", (-0.38, -0.38, 1.1), (0.38, -0.38, 1.1), (0.38, 0.38, 1.18), (-0.38, 0.38, 1.18), 0.07)
    m.box("black", -0.13, -0.312, 0.3, 0.13, -0.3, 0.34)
    m.box("wood_light", -0.18, -0.42, 0.26, 0.18, -0.3, 0.29)


def scarecrow(m):
    """An old coat and a pot on a cross: from afar just like somebody standing there."""
    m.box("wood_dark", -0.035, -0.035, -0.1, 0.035, 0.035, 1.6)
    m.beam("wood_dark", (-0.75, 0, 1.32), (0.75, 0, 1.36), 0.05, 0.05)
    m.hull("trim_brown", [(-0.28, -0.13, 0.7), (0.28, -0.13, 0.7), (-0.28, 0.13, 0.7), (0.28, 0.13, 0.7), (-0.24, -0.1, 1.42), (0.24, -0.1, 1.42), (-0.24, 0.1, 1.42), (0.24, 0.1, 1.42)])
    for s in (-1, 1):
        m.beam("trim_brown", (s * 0.2, 0, 1.34), (s * 0.66, 0, 1.32), 0.16, 0.17)
        for k in range(3):
            m.beam("sand", (s * 0.64, 0.03 * (k - 1), 1.33), (s * 0.82, 0.07 * (k - 1), 1.29 + 0.03 * k), 0.015, 0.015)
    m.hull("slate", [(x, y, z) for x in (-0.2, 0.2) for y in (-0.1, 0.1) for z in (0.3, 0.72)])
    m.ball("sand", (0, 0, 1.6), 0.15, 2, (1, 1, 1.15), 0.05, 2)
    m.cylinder("trim_brown", (0, 0, 1.68), (0.05, 0, 1), 0.27, 0.025, sides=11)
    m.cylinder("trim_brown", (0, 0, 1.7), (0.05, 0, 1), 0.16, 0.16, sides=9, top=0.12)
    m.box("tape_red", -0.09, -0.16, 1.36, 0.09, -0.1, 1.46)
    for x in (-0.05, 0.05):
        m.box("black", x - 0.02, -0.16, 1.6, x + 0.02, -0.14, 1.64)


def ladder(m, long=3.4):
    """A wooden ladder standing up along +z (lean it with roll)."""
    for x in (-0.2, 0.2):
        m.box("wood_light", x - 0.025, -0.03, 0, x + 0.025, 0.03, long)
    for n in range(int(long / 0.3)):
        m.box("wood_light", -0.2, -0.02, 0.25 + n * 0.3, 0.2, 0.02, 0.29 + n * 0.3)


def wheelbarrow(m):
    m.hull("steel", [(-0.35, -0.22, 0.35), (-0.35, 0.22, 0.35), (0.25, -0.18, 0.3), (0.25, 0.18, 0.3), (-0.45, -0.34, 0.62), (-0.45, 0.34, 0.62), (0.5, -0.3, 0.62), (0.5, 0.3, 0.62)])
    m.box("apple", -0.38, -0.27, 0.6, 0.4, 0.24, 0.66)
    m.cylinder("tyre", (0.62, -0.04, 0.18), (0, 1, 0), 0.18, 0.08, sides=11)
    for s in (-1, 1):
        m.beam("wood", (0.66, s * 0.08, 0.2), (-1.05, s * 0.28, 0.6), 0.04, 0.04)
        m.box("dark", -0.42, s * 0.22 - 0.02, 0, -0.38, s * 0.22 + 0.02, 0.42)


def well(m):
    """A village well with a little roof, a windlass and a bucket."""
    m.lathe("@village_Wall_Stone/1.5", [(0.78, 0), (0.78, 0.85), (0.6, 0.85), (0.6, 0.5)], 10)
    m.cylinder("black", (0, 0, 0.45), (0, 0, 1), 0.6, 0.02, sides=10)
    for s in (-1, 1):
        m.box("wood_dark", s * 0.72 - 0.06, -0.06, 0.8, s * 0.72 + 0.06, 0.06, 2.0)
        m.slab("@village_Wood_Planks/1.4", (-1.05, s * 0.95 if s < 0 else 0.0, 1.85 if s < 0 else 2.42), (1.05, s * 0.95 if s < 0 else 0.0, 1.85 if s < 0 else 2.42),
               (1.05, 0.0 if s < 0 else 0.95, 2.42 if s < 0 else 1.85), (-1.05, 0.0 if s < 0 else 0.95, 2.42 if s < 0 else 1.85), 0.05)
        m.prism("wood", [(-0.72, 1.95), (0.72, 1.95), (0.72, 2.0), (-0.72, 2.0)], -0.04, 0.04)
    m.cylinder("wood", (-0.8, 0, 1.5), (1, 0, 0), 0.09, 1.6, sides=8)
    m.tube("steel", [(0.8, 0, 1.5), (0.95, 0, 1.5), (0.95, 0.0, 1.75), (1.12, 0.0, 1.75)], 0.018, 5)
    m.cylinder("sand", (0.1, 0.08, 1.02), (0, 0, 1), 0.012, 0.5, sides=4)
    m.lathe("steel", [(0.1, 0.0), (0.14, 0.24), (0.12, 0.24), (0.08, 0.05)], 9, (0.1, 0.08, 0.86))


def dog_house(m):
    m.box("@village_Wood_Planks/1", -0.45, -0.55, 0.05, 0.45, 0.55, 0.7)
    m.prism("@village_Wood_Planks/1", [(-0.45, 0.7), (0.45, 0.7), (0.0, 1.05)], -0.55, 0.55)
    m.slab("tape_red", (-0.58, 0.65, 0.68), (-0.58, -0.65, 0.68), (0.0, -0.65, 1.13), (0.0, 0.65, 1.13), 0.05)
    m.slab("tape_red", (0.0, 0.65, 1.13), (0.0, -0.65, 1.13), (0.58, -0.65, 0.68), (0.58, 0.65, 0.68), 0.05)
    m.box("black", -0.2, -0.557, 0.1, 0.2, -0.55, 0.5)
    m.lathe("car_red", [(0.12, 0), (0.15, 0.09), (0.12, 0.09), (0.1, 0.04)], 9, (0.7, -0.6, 0))


def clothes_line(m):
    """Washing on a line, 5 m long (one walks through the washing)."""
    for x in (-2.5, 2.5):
        m.cylinder("steel", (x, 0, -0.1), (0, 0, 1), 0.035, 2.1, sides=6)
        m.box("steel", x - 0.03, -0.3, 1.9, x + 0.03, 0.3, 1.95)
    for y in (-0.22, 0.22):
        m.tube("~white", [(-2.5, y, 1.94), (0, y, 1.84), (2.5, y, 1.94)], 0.006, 3)
    for x, y, w, h, colour in ((-1.9, -0.22, 0.8, 1.15, "sheet"), (-0.95, -0.22, 0.75, 1.15, "sheet"), (0.1, -0.22, 0.55, 0.7, "toy_blue"), (0.85, -0.22, 0.5, 0.65, "cloth_red"),
                              (1.7, -0.22, 0.7, 1.0, "blanket_blue"), (-1.4, 0.22, 0.6, 0.7, "flower_yellow"), (0.5, 0.22, 0.9, 1.2, "sheet"), (1.75, 0.22, 0.4, 0.85, "slate")):
        m.leaf("~" + colour, [(x - w / 2, y, 1.86 - h), (x + w / 2, y + 0.03, 1.86 - h), (x + w / 2, y, 1.87), (x - w / 2, y, 1.87)])


def wood_pile(m, seed=1):
    dice = random.Random(seed)
    for row in range(4):
        for n in range(7):
            r = 0.15 + dice.uniform(-0.014, 0.014)
            x, y, z = -0.98 + n * 0.31 + (0.15 if row % 2 else 0.0), -0.3 + dice.uniform(-0.03, 0.03), 0.15 + row * 0.265
            turn = dice.uniform(0, 60)
            m.cylinder("bark", (x, y, z), (0, 1, 0), r, 0.6, sides=6, caps=(False, False), turn=turn)
            for end, way in ((y, -1), (y + 0.6, 1)):
                m.disc("wood_pale", (x, end, z), (0, way, 0), r, 6, turn if way > 0 else -turn)
    for x in (-1.16, 1.18):
        m.box("wood_dark", x - 0.04, -0.08, 0, x + 0.04, 0.02, 1.3)


def rubble(m, seed=1, wide=1.6, high=0.7, brick="brick"):
    """A heap of broken bricks, concrete and dust."""
    dice = random.Random(seed)
    ring = [(math.cos(2 * math.pi * k / 9) * wide * dice.uniform(0.75, 1.05), math.sin(2 * math.pi * k / 9) * wide * dice.uniform(0.7, 1.0), -0.02) for k in range(9)]
    middle = [(x * 0.5 + dice.uniform(-0.15, 0.15), y * 0.5 + dice.uniform(-0.15, 0.15), high * dice.uniform(0.6, 0.95)) for x, y, _ in ring]
    m.hull("@street_Old_Floor/1.7", ring + middle)
    for n in range(26):
        a, r = dice.uniform(0, 2 * math.pi), math.sqrt(dice.random()) * wide * 1.05
        z = max(high * 0.85 * (1.0 - r / wide), 0.0)
        look = (brick, "brick_dark", "concrete", "concrete_dark")[n % 4]
        s = dice.uniform(0.6, 1.0) * (1.0 if look.startswith("brick") else 1.7)
        m.block(look, math.cos(a) * r, math.sin(a) * r, z, 0.25 * s, 0.13 * s, 0.09 * s, dice.uniform(0, 180), dice.uniform(-28, 28), dice.uniform(-28, 28))


def bricks(m):
    """A neat stack of bricks on a pallet."""
    pallet(m)
    for layer in range(6):
        for i in range(4 if layer < 5 else 2):
            m.box("brick" if (layer + i) % 2 else "brick_dark", -0.54 + i * 0.27, -0.38, 0.13 + layer * 0.1, -0.29 + i * 0.27, 0.38, 0.225 + layer * 0.1)


def planks(m, seed=2):
    dice = random.Random(seed)
    for n in range(8):
        m.block("wood_grey" if n % 3 else "wood", dice.uniform(-0.15, 0.15), dice.uniform(-0.35, 0.35), 0.05 * n, 2.6 * dice.uniform(0.75, 1.0), 0.2, 0.045, dice.uniform(-9, 9))


# ------------------------------------------------------------------------------------------------ the two sides' camps

def tent(m):
    """The police's open tent, 4 x 3 m."""
    for x in (-1.95, 1.95):
        for y in (-1.45, 1.45):
            m.box("silver", x - 0.03, y - 0.03, 0, x + 0.03, y + 0.03, 2.2)
    c = (0, 0, 3.0)
    r = [(-2.05, -1.55, 2.15), (2.05, -1.55, 2.15), (2.05, 1.55, 2.15), (-2.05, 1.55, 2.15)]
    m.add("police", r + [c] + [(x, y, z - 0.03) for x, y, z in r] + [(0, 0, 2.97)],
          [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4), (6, 5, 9), (7, 6, 9), (8, 7, 9), (5, 8, 9)])
    for (x0, y0, z0), (x1, y1, z1) in zip(r, r[1:] + r[:1]):
        m.add("police", [(x0, y0, z0 - 0.3), (x1, y1, z1 - 0.3), (x1, y1, z1), (x0, y0, z0)], [(0, 1, 2, 3)])
        m.add("tarp_dark", [(x0, y0, z0 - 0.3), (x1, y1, z1 - 0.3), (x1, y1, z1), (x0, y0, z0)], [(3, 2, 1, 0)])
    m.card("@street_Signs/fit", (0, -1.562, 2.0), (1, 0, 0), UP, 1.12, 0.28, uv("police"))


def camp_table(m):
    m.box("silver", -0.9, -0.38, 0.7, 0.9, 0.38, 0.74)
    for s in (-1, 1):
        m.beam("steel", (s * 0.7, -0.34, 0), (s * 0.7, 0.34, 0.7), 0.035, 0.035)
        m.beam("steel", (s * 0.7, 0.34, 0), (s * 0.7, -0.34, 0.7), 0.035, 0.035)
    m.box("sheet", -0.55, -0.25, 0.74, 0.1, 0.2, 0.747)
    m.box("dark", 0.3, -0.12, 0.74, 0.68, 0.16, 0.76)
    with m.at(0.49, 0.16, 0.76, roll=-14):
        m.box("dark", -0.19, 0.0, 0, 0.19, 0.015, 0.26)
        m.box("screen_blue", -0.17, -0.004, 0.02, 0.17, 0.0, 0.24)
    m.cylinder("white", (-0.72, 0.15, 0.74), (0, 0, 1), 0.04, 0.1, sides=8)


def flood_light(m):
    for k in range(3):
        a = 2 * math.pi * k / 3
        m.beam("cone", (math.cos(a) * 0.55, math.sin(a) * 0.55, 0), (0, 0, 0.95), 0.035, 0.035)
    m.cylinder("steel", (0, 0, 0.8), (0, 0, 1), 0.03, 1.3, sides=6)
    m.box("dark", -0.5, -0.03, 2.05, 0.5, 0.03, 2.11)
    for x in (-0.33, 0.33):
        m.block("dark", x, -0.03, 2.1, 0.42, 0.12, 0.3, roll=12)
        m.block("*headlight", x, -0.095, 2.13, 0.36, 0.01, 0.23, roll=12)


def gear_box(m, paint="slate"):
    """A case of equipment."""
    m.box(paint, -0.45, -0.28, 0, 0.45, 0.28, 0.42)
    m.box("dark", -0.47, -0.3, 0.26, 0.47, 0.3, 0.3)
    for x in (-0.25, 0.25):
        m.box("silver", x - 0.04, -0.31, 0.22, x + 0.04, -0.28, 0.34)
    m.box("dark", -0.12, -0.31, 0.12, 0.12, -0.28, 0.16)


def sandbags(m, seed=1, rows=4):
    """A wall of sandbags, 2.4 m long, 0.9 m high."""
    dice = random.Random(seed)
    for row in range(rows):
        many = 5 if row % 2 == 0 else 4
        for n in range(many):
            x = (n - (many - 1) / 2) * 0.49 + dice.uniform(-0.02, 0.02)
            y, z = dice.uniform(-0.02, 0.02), row * 0.215
            m.hull("sand" if (n + row) % 3 else "bone", [(x + a * 0.25, y + b * 0.12, z + 0.02) for a in (-1, 1) for b in (-1, 1)] + [(x + a * 0.23, y + b * 0.18, z + 0.11) for a in (-1, 1) for b in (-1, 1)]
                   + [(x + a * 0.19, y + b * 0.11, z + 0.225) for a in (-1, 1) for b in (-1, 1)])


def table_garden(m):
    m.box("@village_Wood_Planks/1", -0.9, -0.4, 0.72, 0.9, 0.4, 0.77)
    for x in (-0.7, 0.7):
        m.beam("wood_dark", (x, -0.36, 0), (x, 0.12, 0.72), 0.07, 0.07)
        m.beam("wood_dark", (x, 0.36, 0), (x, -0.12, 0.72), 0.07, 0.07)
    for s in (-1, 1):
        m.box("@village_Wood_Planks/1", -0.9, s * 0.62, 0.42, 0.9, s * 0.88, 0.46)
        for x in (-0.7, 0.7):
            m.box("wood_dark", x - 0.035, s * 0.7, 0, x + 0.035, s * 0.8, 0.42)


def register():
    recipe("Fence_Green", picket, paint="pick_green", tips="trim")
    recipe("Fence_Blue", picket, paint="pick_blue", tips="trim")
    recipe("Fence_Wood", picket, paint="wood_light", post="wood")
    recipe("Fence_Old", picket, paint="wood_grey", post="wood_dark", missing=(4, 8), crooked=5.0, seed=5)
    recipe("Fence_Post", fence_post)
    recipe("Fence_Gate", gate)
    recipe("Wall_Panel_Concrete", concrete_panel)
    recipe("Wall_Panel_Metal", metal_panel)
    recipe("Road_Hoarding", hoarding)
    recipe("Lamp_Post", lamp_post)
    recipe("Pole", pole)
    recipe("Cone", cone)
    recipe("Road_Barrier", barrier)
    recipe("Concrete_Block", concrete_block)
    recipe("Warning_Triangle", triangle)
    recipe("Tape_Post", tape_post)
    recipe("Sign_No_Entry", road_sign, sign="no_entry")
    recipe("Sign_Road_Works", road_sign, sign="road_works")
    recipe("Bus_Stop", bus_stop)
    recipe("Bus_Stop_Sign", stop_sign)
    recipe("Bench", bench)
    recipe("Bin", bin_)
    recipe("Dumpster", dumpster)
    recipe("Kiosk", kiosk)
    recipe("Crate_Big", crate, size=1.2)
    recipe("Crate_Small", crate, size=0.8)
    recipe("Apple_Box", apple_box)
    recipe("Apple_Box_Empty", apple_box, full=False)
    recipe("Apples_Leaves", fallen_apples)
    recipe("Pallet", pallet)
    recipe("Pallet_Apples", pallet, load=3)
    recipe("Barrel_Blue", barrel, paint="car_blue", water=True)
    recipe("Barrel_Rust", barrel, paint="rust")
    recipe("Tyres", tyres)
    recipe("Tyre", tyres, many=1)
    recipe("Beehive_Blue", beehive, paint="pick_blue")
    recipe("Beehive_Yellow", beehive, paint="flower_yellow")
    recipe("Scarecrow", scarecrow)
    recipe("Ladder", ladder)
    recipe("Wheelbarrow", wheelbarrow)
    recipe("Well", well)
    recipe("Dog_House", dog_house)
    recipe("Clothes_Line", clothes_line)
    recipe("Wood_Pile", wood_pile)
    recipe("Rubble_A", rubble, seed=1)
    recipe("Rubble_B", rubble, seed=4, wide=1.1, high=0.5)
    recipe("Rubble_C", rubble, seed=9, wide=2.2, high=1.0)
    recipe("Bricks", bricks)
    recipe("Planks", planks)
    recipe("Tent_Police", tent)
    recipe("Camp_Table", camp_table)
    recipe("Flood_Light", flood_light)
    recipe("Gear_Box", gear_box)
    recipe("Sandbags", sandbags)
    recipe("Garden_Table", table_garden)


__all__ = ["register", "FENCE_HIGH", "Vector"]
