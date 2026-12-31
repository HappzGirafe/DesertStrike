"""What stands in the two houses of the Street map: the furniture of the lived-in house (bombsite A is in its living
room), windows, doors, and what was left behind in the abandoned one. Every thing's front is -y, its back at y = 0 when
it belongs against a wall.
"""
import random

from .kit import UP, recipe
from .signs import uv


# ------------------------------------------------------------------------------------------------ windows and doors

def window(m, wide=1.6, high=1.3, thick=0.3, broken=False, bars=2, sill=True, paint="trim"):
    """Fills a hole in a wall: its lower left corner outside is (-wide / 2, 0, 0), the wall goes back to y = thick."""
    f = 0.07
    y0, y1 = thick * 0.35, thick * 0.35 + 0.07
    for a, b in ((-wide / 2, -wide / 2 + f), (wide / 2 - f, wide / 2)):
        m.box(paint, a, y0, 0, b, y1, high)
    m.box(paint, -wide / 2, y0, 0, wide / 2, y1, f)
    m.box(paint, -wide / 2, y0, high - f, wide / 2, y1, high)
    for n in range(1, bars):
        x = -wide / 2 + wide * n / bars
        m.box(paint, x - 0.035, y0, f, x + 0.035, y1, high - f)
    m.box(paint, -wide / 2, y0 + 0.01, high * 0.68, wide / 2, y1 - 0.01, high * 0.68 + 0.05)
    if not broken:
        m.box("#pane", -wide / 2 + f, y0 + 0.025, f, wide / 2 - f, y0 + 0.04, high - f)
    else:   # splinters are left in the frame
        dice = random.Random(int(wide * 100))
        for n in range(bars * 2):
            x = -wide / 2 + f + (wide - 2 * f) * n / (bars * 2)
            w = (wide - 2 * f) / (bars * 2)
            up = 0.12 + 0.3 * dice.random()
            m.prism("#pane", [(x, f), (x + w, f), (x + w * dice.uniform(0.2, 0.8), f + up)], y0 + 0.025, y0 + 0.04)
    # boards round it outside, a sill in and out
    for s in (-1, 1):
        m.box(paint, s * wide / 2, -0.03, -0.09, s * (wide / 2 + 0.12), 0.0, high + 0.12)
    m.box(paint, -wide / 2 - 0.12, -0.03, high, wide / 2 + 0.12, 0.0, high + 0.12)
    m.hull(paint, [(x, y, z) for x in (-wide / 2 - 0.16, wide / 2 + 0.16) for y, z in ((-0.05, high + 0.12), (0, high + 0.12), (-0.07, high + 0.17), (0, high + 0.19))])
    m.box(paint, -wide / 2 - 0.12, -0.09, -0.1, wide / 2 + 0.12, 0.0, -0.05)
    if sill:
        m.box("white", -wide / 2 - 0.06, y1, -0.02, wide / 2 + 0.06, thick + 0.12, 0.02)


def window_open(m, wide=2.0, high=1.65, thick=0.3, paint="trim"):
    """A window whose two casements stand open: one can climb through."""
    f = 0.06
    y0, y1 = thick * 0.35, thick * 0.35 + 0.07
    for s in (-1, 1):
        m.box(paint, s * wide / 2, y0, 0, s * (wide / 2 - f), y1, high)
        m.box(paint, s * wide / 2, -0.03, -0.09, s * (wide / 2 + 0.12), 0.0, high + 0.12)
        with m.at(s * (wide / 2 - 0.02), -0.03, 0.05, yaw=s * 14):   # a casement, against the wall outside
            w, h = wide / 2 - 0.08, high - 0.1
            a, b = (0.0, w) if s > 0 else (-w, 0.0)
            for x0, x1 in ((a, a + f), (b - f, b)):
                m.box(paint, x0, -0.04, 0, x1, 0, h)
            for z in (0, h * 0.68, h - f):
                m.box(paint, a + f, -0.04, z, b - f, 0, z + f)
            m.box("#pane", a + f, -0.026, f, b - f, -0.014, h - f)
    m.box(paint, -wide / 2, y0, high - f, wide / 2, y1, high)
    m.box(paint, -wide / 2 - 0.12, -0.03, high, wide / 2 + 0.12, 0.0, high + 0.12)
    m.box(paint, -wide / 2 - 0.12, -0.09, -0.07, wide / 2 + 0.12, thick + 0.1, 0.0)


def shutters(m, wide=1.6, high=1.3, paint="trim_green"):
    """Open shutters on both sides of a window (named Shutter: nobody bumps into them)."""
    w = min(wide / 2, 0.62)
    for s in (-1, 1):
        a, b = s * (wide / 2 + 0.14), s * (wide / 2 + 0.14 + w)
        m.box(paint, a, -0.045, 0, b, -0.005, high)
        for z0, z1 in ((0.1, high * 0.46), (high * 0.54, high - 0.1)):
            m.box("trim", a + s * 0.08, -0.055, z0, b - s * 0.08, -0.045, z1)
            m.box(paint, a + s * 0.12, -0.062, z0 + 0.05, b - s * 0.12, -0.055, z1 - 0.05)


def curtains(m, wide=1.6, high=1.5, paint="curtain"):
    """Curtains drawn aside, hanging from a rail; their front is the room's side."""
    m.cylinder("wood_dark", (-wide / 2 - 0.3, 0, high), (1, 0, 0), 0.018, wide + 0.6, sides=6)
    for s in (-1, 1):
        n = 5
        for k in range(n):
            x0, x1 = s * (wide / 2 + 0.24 - 0.46 * k / n), s * (wide / 2 + 0.24 - 0.46 * (k + 1) / n)
            y0, y1 = (-0.03, 0.03) if k % 2 else (0.03, -0.03)
            m.leaf("~" + paint, [(x0, y0, -0.35), (x1, y1, -0.35), (x1, y1, high), (x0, y0, high)] if s < 0 else [(x1, y1, -0.35), (x0, y0, -0.35), (x0, y0, high), (x1, y1, high)])
    m.leaf("~trim", [(-wide / 2, 0.04, high * 0.62), (wide / 2, 0.04, high * 0.62), (wide / 2, 0.04, high), (-wide / 2, 0.04, high)])


def door_frame(m, wide=1.6, high=2.2, thick=0.16, paint="trim_brown"):
    """The boards round a doorway, both sides; the wall is from y = 0 to thick."""
    for y0, y1 in ((-0.025, 0.0), (thick, thick + 0.025)):
        for s in (-1, 1):
            m.box(paint, s * wide / 2, y0, 0, s * (wide / 2 + 0.1), y1, high + 0.1)
        m.box(paint, -wide / 2, y0, high, wide / 2, y1, high + 0.1)
    for s in (-1, 1):
        m.box(paint, s * (wide / 2 - 0.015), 0.0, 0, s * wide / 2, thick, high)
    m.box(paint, -wide / 2, 0.0, high - 0.015, wide / 2, thick, high)


def door(m, wide=0.82, high=2.12, look="varnish", glass=False, thin=0.045):
    """A door leaf, its hinge at x = 0, shut along +x."""
    if glass:
        m.box(look, 0.0, 0, 0.01, 0.1, thin, high)
        m.box(look, wide - 0.1, 0, 0.01, wide, thin, high)
        for z0, z1 in ((0.01, 0.75), (1.35, 1.42), (high - 0.12, high)):
            m.box(look, 0.1, 0, z0, wide - 0.1, thin, z1)
        m.box("#pane", 0.1, thin * 0.35, 0.75, wide - 0.1, thin * 0.65, high - 0.12)
    else:
        m.box(look, 0, 0, 0.01, wide, thin, high)
        for y0, y1 in ((-0.012, 0.0), (thin, thin + 0.012)):
            for z0, z1 in ((0.15, 0.95), (1.12, high - 0.16)):
                m.box("wood_dark" if look != "white" else "light", 0.12, y0, z0, wide - 0.12, y1, z1)
    for y in (-0.055, thin + 0.02):
        m.box("*gold", wide - 0.15, y, 1.0, wide - 0.04, y + 0.035, 1.03)


# ------------------------------------------------------------------------------------------------ the living room (bombsite A)

def sofa(m, wide=2.3, paint="sofa", dark="sofa_dark"):
    m.box(dark, -wide / 2, -0.88, 0.06, wide / 2, -0.02, 0.3)
    m.hull(paint, [(x, y, z) for x in (-wide / 2 + 0.2, wide / 2 - 0.2) for y, z in ((-0.9, 0.3), (-0.2, 0.3), (-0.92, 0.44), (-0.88, 0.48), (-0.2, 0.46))])
    m.hull(paint, [(x, y, z) for x in (-wide / 2 + 0.1, wide / 2 - 0.1) for y, z in ((-0.26, 0.3), (0.0, 0.3), (-0.16, 0.86), (0.0, 0.88))])
    for s in (-1, 1):
        m.hull(dark, [(s * x, y, z) for x in (wide / 2 - 0.22, wide / 2 + 0.02) for y, z in ((-0.9, 0.08), (0.0, 0.08), (-0.9, 0.6), (0.0, 0.64))])
        if wide > 1.5:
            m.block("pillow", s * (wide / 2 - 0.43), -0.4, 0.47, 0.44, 0.13, 0.4, yaw=s * -12, roll=-22)
    if wide > 1.5:
        m.box(dark, -0.01, -0.925, 0.3, 0.01, -0.86, 0.47)
    else:
        m.block("pillow", 0, -0.4, 0.47, 0.42, 0.13, 0.38, roll=-22)
    for x in (-wide / 2 + 0.1, wide / 2 - 0.1):
        for y in (-0.8, -0.1):
            m.box("wood_dark", x - 0.03, y - 0.03, 0, x + 0.03, y + 0.03, 0.08)


def armchair(m):
    sofa(m, 1.0)


def coffee_table(m):
    m.box("varnish", -0.55, -0.3, 0.4, 0.55, 0.3, 0.44)
    m.box("varnish", -0.48, -0.24, 0.14, 0.48, 0.24, 0.17)
    for x in (-0.5, 0.5):
        for y in (-0.25, 0.25):
            m.box("wood_dark", x - 0.025, y - 0.025, 0, x + 0.025, y + 0.025, 0.4)
    m.lathe("*toy_blue", [(0.05, 0.0), (0.11, 0.06), (0.1, 0.06), (0.05, 0.02)], 9, (-0.2, 0.02, 0.44))
    for x, y in ((-0.23, 0.03), (-0.16, 0.0)):
        m.ball("apple", (x, y, 0.5), 0.038, 1)
    m.box("book_ochre", 0.12, -0.16, 0.44, 0.34, 0.0, 0.465)


def television(m):
    """An old television on its stand."""
    m.box("varnish", -0.6, -0.45, 0.06, 0.6, 0.0, 0.5)
    m.box("wood_dark", -0.56, -0.46, 0.1, -0.02, -0.45, 0.46)
    m.box("wood_dark", 0.02, -0.46, 0.1, 0.56, -0.45, 0.46)
    m.box("dark", -0.48, -0.42, 0.5, 0.48, -0.06, 0.55)
    m.hull("dark", [(x, -0.4, z) for x in (-0.45, 0.45) for z in (0.55, 1.12)] + [(x, -0.02, z) for x in (-0.26, 0.26) for z in (0.62, 1.0)])
    m.box("black", -0.41, -0.412, 0.59, 0.41, -0.4, 1.08)
    m.card("@street_Signs/fit", (0, -0.4135, 0.835), (1, 0, 0), UP, 0.78, 0.46, uv("tv"))
    m.tube("steel", [(-0.02, -0.15, 1.05), (-0.3, -0.15, 1.5)], 0.008, 4)
    m.tube("steel", [(0.02, -0.15, 1.05), (0.26, -0.15, 1.52)], 0.008, 4)


def wall_unit(m, seed=1):
    """The long cupboard with glass doors and good plates that stood in every living room: 3 m wide, 2.1 m high."""
    dice = random.Random(seed)
    m.box("varnish", -1.5, -0.42, 0.0, 1.5, 0.0, 0.75)
    m.box("varnish", -1.5, -0.3, 0.75, -1.46, 0.0, 2.1)
    m.box("varnish", 1.46, -0.3, 0.75, 1.5, 0.0, 2.1)
    m.box("varnish", -1.5, -0.34, 2.06, 1.5, 0.0, 2.12)
    m.box("wood_dark", -1.46, -0.03, 0.75, 1.46, 0.0, 2.06)
    for x in (-0.5, 0.5):
        m.box("varnish", x - 0.02, -0.3, 0.75, x + 0.02, -0.03, 2.06)
    for z in (1.18, 1.6):
        m.box("varnish", -1.46, -0.29, z, 1.46, -0.03, z + 0.03)
    for n in range(6):
        x = -1.5 + n * 0.5
        m.box("wood_dark", x + 0.03, -0.432, 0.08, x + 0.47, -0.42, 0.7)
        m.box("*gold", x + (0.4 if n % 2 == 0 else 0.07), -0.45, 0.38, x + (0.43 if n % 2 == 0 else 0.1), -0.432, 0.48)
    # books on the left, plates and glasses in the middle, a vase and a clock on the right
    colours = ("book_red", "book_blue", "book_green", "book_ochre", "sand", "slate")
    for z in (0.75, 1.21, 1.63):
        x = -1.44
        while x < -0.62:
            w = dice.uniform(0.035, 0.07)
            m.box(colours[dice.randrange(6)], x, -0.24, z, x + w - 0.004, -0.06, z + dice.uniform(0.22, 0.33))
            x += w
    for z in (1.21, 1.63):
        for x in (-0.3, 0.0, 0.3):
            m.cylinder("*enamel", (x, -0.08, z + 0.16), (0, -1, 0.15), 0.13, 0.015, sides=11)
        for x in (-0.38, -0.15, 0.15, 0.38):
            m.cylinder("*chrome", (x, -0.2, z), (0, 0, 1), 0.03, 0.1, sides=7, top=0.04)
    m.lathe("*toy_blue", [(0.06, 0), (0.11, 0.14), (0.05, 0.28), (0.07, 0.32)], 9, (0.98, -0.17, 0.75))
    m.card("@street_Signs/fit", (1.0, -0.1, 1.38), (1, 0, 0), UP, 0.3, 0.3, uv("clock"))
    m.box("sand", 0.6, -0.26, 1.63, 0.95, -0.06, 1.85)
    for s in (-1, 1):
        m.box("#pane", min(0, s * 0.47), -0.3, 0.78, max(0, s * 0.47), -0.292, 2.03)


def bookcase(m, seed=4, fallen=False):
    """1.2 m wide, 2 m high; fallen: its books are out."""
    dice = random.Random(seed)
    for x in (-0.6, 0.57):
        m.box("wood", x, -0.32, 0, x + 0.03, 0.0, 2.0)
    m.box("wood_dark", -0.57, -0.02, 0, 0.57, 0.0, 2.0)
    for n in range(6):
        z = 0.05 + n * 0.385
        m.box("wood", -0.57, -0.32, z, 0.57, -0.02, z + 0.03)
        if n == 5 or (fallen and n % 2):
            continue
        x = -0.55
        while x < (0.5 if not fallen else -0.1):
            w = dice.uniform(0.03, 0.075)
            m.box(("book_red", "book_blue", "book_green", "book_ochre", "bone", "car_cherry")[dice.randrange(6)], x, -0.27, z + 0.03, x + w - 0.004, -0.05, z + dice.uniform(0.24, 0.35))
            x += w


def rug_on_floor(m, long=2.4, wide=1.6):
    m.box("cloth_red", -long / 2, -wide / 2, 0.0, long / 2, wide / 2, 0.008, "t")
    m.add("@street_Rug/fit", [(-long / 2, -wide / 2, 0.008), (long / 2, -wide / 2, 0.008), (long / 2, wide / 2, 0.008), (-long / 2, wide / 2, 0.008)], [(0, 1, 2, 3)], [[(0, 0), (1, 0), (1, 1), (0, 1)]])


def rug_on_wall(m, long=2.2, high=1.4):
    """A rug hung on the wall over the bed."""
    m.box("cloth_red", -long / 2, -0.015, 0, long / 2, 0.0, high)
    m.card("@street_Rug/fit", (0, -0.017, high / 2), (1, 0, 0), UP, long, high)


def floor_lamp(m):
    m.cylinder("wood_dark", (0, 0, 0), (0, 0, 1), 0.16, 0.03, sides=10)
    m.cylinder("*gold", (0, 0, 0.03), (0, 0, 1), 0.015, 1.45, sides=6)
    m.cylinder("curtain", (0, 0, 1.38), (0, 0, 1), 0.24, 0.3, sides=11, top=0.15)


def ceiling_lamp(m):
    """Hangs from z = 0 downwards."""
    m.cylinder("*gold", (0, 0, -0.42), (0, 0, 1), 0.012, 0.42, sides=5)
    m.lathe("*headlight", [(0.23, -0.6), (0.2, -0.46), (0.05, -0.4)], 11)


def plant(m, seed=3):
    dice = random.Random(seed)
    m.lathe("pot", [(0.12, 0), (0.18, 0.3), (0.2, 0.3), (0.2, 0.34), (0.16, 0.34)], 10)
    m.cylinder("soil", (0, 0, 0.3), (0, 0, 1), 0.165, 0.02, sides=10)
    import math
    for n in range(11):
        a = n * 2.4
        far, up = dice.uniform(0.2, 0.42), dice.uniform(0.45, 1.0)
        c, s = math.cos(a), math.sin(a)
        w = 0.07
        m.leaf("~leaf" if n % 2 else "~leaf_dark", [(0, 0, 0.32), (c * far * 0.5 - s * w, s * far * 0.5 + c * w, 0.32 + up * 0.75), (c * far, s * far, 0.32 + up * 0.8), (c * far * 0.5 + s * w, s * far * 0.5 - c * w, 0.32 + up * 0.7)])


def picture(m, name="picture_1", wide=0.9):
    m.box("wood_dark", -wide / 2, -0.03, -wide * 0.3, wide / 2, 0.0, wide * 0.3)
    m.card("@street_Signs/fit", (0, -0.032, 0), (1, 0, 0), UP, wide * 0.97, wide * 0.57, uv(name))


def wall_clock(m, name="clock", size=0.4, high=0.4):
    m.box("wood_dark", -size / 2, -0.03, -high / 2, size / 2, 0.0, high / 2)
    m.card("@street_Signs/fit", (0, -0.032, 0), (1, 0, 0), UP, size * 0.97, high * 0.97, uv(name))


# ------------------------------------------------------------------------------------------------ the kitchen and the dining room

def table(m, long=1.8, wide=0.9, cloth=None, legs="varnish"):
    m.box(legs, -long / 2, -wide / 2, 0.71, long / 2, wide / 2, 0.75)
    m.box(legs, -long / 2 + 0.08, -wide / 2 + 0.06, 0.62, long / 2 - 0.08, wide / 2 - 0.06, 0.71)
    for x in (-long / 2 + 0.1, long / 2 - 0.1):
        for y in (-wide / 2 + 0.09, wide / 2 - 0.09):
            m.box(legs, x - 0.035, y - 0.035, 0, x + 0.035, y + 0.035, 0.7)
    if cloth:
        m.box(cloth, -long / 2 - 0.02, -wide / 2 - 0.02, 0.56, long / 2 + 0.02, wide / 2 + 0.02, 0.757, "b")
        m.box("cloth_red", -long / 2 - 0.024, -wide / 2 - 0.024, 0.6, long / 2 + 0.024, wide / 2 + 0.024, 0.64, "bt")


def dining_table(m):
    """Laid for a feast: a bowl of apples, plates, a jug."""
    table(m, 2.4, 1.0, "sheet")
    for x in (-0.8, 0.0, 0.8):
        for s in (-1, 1):
            m.cylinder("*enamel", (x, s * 0.33, 0.757), (0, 0, 1), 0.13, 0.015, sides=11, top=0.12)
    m.lathe("wood", [(0.08, 0), (0.19, 0.1), (0.17, 0.1), (0.08, 0.03)], 10, (0.35, 0, 0.757))
    for x, y, z in ((0.3, 0.04, 0.85), (0.4, 0.05, 0.85), (0.36, -0.06, 0.85), (0.35, 0.01, 0.92)):
        m.ball("apple" if x != 0.4 else "apple_green", (x, y, z), 0.05, 1)
    m.lathe("*pot", [(0.06, 0), (0.1, 0.1), (0.05, 0.22), (0.07, 0.26)], 9, (-0.35, 0.02, 0.757))
    m.lathe("wood_pale", [(0.0, 0.0), (0.13, 0.02), (0.13, 0.08), (0.0, 0.13)], 9, (-0.02, 0.0, 0.757))


def chair(m, paint="varnish", seat="seat_brown"):
    """Its back is at +y, so it faces -y."""
    m.box(seat, -0.22, -0.22, 0.43, 0.22, 0.22, 0.49)
    for x in (-0.19, 0.19):
        m.box(paint, x - 0.02, -0.21, 0, x + 0.02, -0.17, 0.43)
        m.beam(paint, (x, 0.19, 0), (x, 0.25, 0.98), 0.04, 0.04, up=(0, 1, 0))
    for z in (0.66, 0.86):
        m.box(paint, -0.18, 0.205 + (z - 0.4) * 0.05, z, 0.18, 0.235 + (z - 0.4) * 0.05, z + 0.09)


def stool(m):
    m.box("white", -0.17, -0.17, 0.43, 0.17, 0.17, 0.46)
    for x in (-0.14, 0.14):
        for y in (-0.14, 0.14):
            m.box("wood_pale", x - 0.02, y - 0.02, 0, x + 0.02, y + 0.02, 0.43)


def kitchen_row(m, wide=2.4, sink=True):
    """Kitchen cupboards with a worktop and a sink, and the cupboards over them."""
    m.box("dark", -wide / 2 + 0.02, -0.54, 0, wide / 2 - 0.02, 0.0, 0.1)
    m.box("trim_green", -wide / 2, -0.58, 0.1, wide / 2, 0.0, 0.86)
    m.box("wood_pale", -wide / 2 - 0.01, -0.62, 0.86, wide / 2 + 0.01, 0.0, 0.9)
    n = int(wide / 0.6)
    for k in range(n):
        x = -wide / 2 + k * wide / n
        m.box("trim", x + 0.025, -0.592, 0.13, x + wide / n - 0.025, -0.58, 0.83)
        m.box("*chrome", x + 0.06 if k % 2 else x + wide / n - 0.1, -0.612, 0.66, x + 0.1 if k % 2 else x + wide / n - 0.06, -0.592, 0.76)
    m.box("@street_Tile_Bath/0.8", -wide / 2, -0.012, 0.9, wide / 2, 0.0, 1.45)
    m.box("trim_green", -wide / 2, -0.34, 1.45, wide / 2, 0.0, 2.1)
    for k in range(n):
        x = -wide / 2 + k * wide / n
        m.box("trim", x + 0.025, -0.352, 1.48, x + wide / n - 0.025, -0.34, 2.07)
        m.box("*chrome", x + 0.06 if k % 2 else x + wide / n - 0.1, -0.372, 1.53, x + 0.1 if k % 2 else x + wide / n - 0.06, -0.352, 1.63)
    if sink:
        m.box("*silver", 0.15, -0.5, 0.9, 0.75, -0.1, 0.915)
        m.box("dark", 0.2, -0.45, 0.912, 0.7, -0.16, 0.918)
        m.tube("*chrome", [(0.45, -0.07, 0.9), (0.45, -0.07, 1.16), (0.45, -0.2, 1.2), (0.45, -0.24, 1.12)], 0.014, 6)
    m.cylinder("copper", (-0.6, -0.3, 0.9), (0, 0, 1), 0.12, 0.16, sides=10)
    m.box("wood_light", -1.05, -0.45, 0.9, -0.8, -0.12, 0.92)


def stove(m):
    m.box("*enamel", -0.3, -0.6, 0.04, 0.3, 0.0, 0.88)
    m.box("dark", -0.3, -0.6, 0.88, 0.3, 0.0, 0.9)
    m.box("*screen", -0.24, -0.612, 0.24, 0.24, -0.6, 0.62)
    m.box("*chrome", -0.24, -0.65, 0.66, 0.24, -0.63, 0.68)
    for n in range(5):
        m.cylinder("black", (-0.22 + n * 0.11, -0.6, 0.79), (0, -1, 0), 0.025, 0.03, sides=7)
    for x in (-0.15, 0.15):
        for y in (-0.45, -0.17):
            m.cylinder("slate", (x, y, 0.9), (0, 0, 1), 0.09, 0.02, sides=9)
    m.lathe("*tape_red", [(0.12, 0), (0.13, 0.02), (0.13, 0.16), (0.14, 0.17), (0.02, 0.2)], 10, (0.15, -0.17, 0.92))
    m.box("*enamel", -0.3, -0.03, 0.9, 0.3, 0.0, 1.12)


def fridge(m):
    m.hull("*enamel", [(x, y, z) for x in (-0.3, 0.3) for y in (-0.62, 0.0) for z in (0.05, 1.7)] + [(x, y, 1.74) for x in (-0.26, 0.26) for y in (-0.58, -0.02)])
    m.box("steel", -0.305, -0.624, 1.2, 0.305, -0.6, 1.215)
    m.box("*chrome", 0.2, -0.66, 0.85, 0.23, -0.62, 1.12)
    m.box("*chrome", 0.2, -0.66, 1.3, 0.23, -0.62, 1.5)
    for x, z, c in ((-0.12, 1.45, "toy_red"), (-0.02, 1.36, "toy_yellow"), (-0.18, 1.02, "toy_blue")):
        m.box(c, x, -0.632, z, x + 0.05, -0.62, z + 0.05)


def sideboard(m):
    m.box("varnish", -0.8, -0.45, 0.08, 0.8, 0.0, 0.92)
    m.box("wood_dark", -0.82, -0.47, 0.92, 0.82, 0.0, 0.95)
    for n in range(3):
        x = -0.77 + n * 0.52
        m.box("wood_dark", x, -0.462, 0.13, x + 0.5, -0.45, 0.62)
        m.box("wood_dark", x, -0.462, 0.66, x + 0.5, -0.45, 0.88)
        m.box("*gold", x + 0.21, -0.48, 0.75, x + 0.29, -0.462, 0.78)
    m.lathe("*toy_blue", [(0.06, 0), (0.12, 0.15), (0.05, 0.3), (0.07, 0.34)], 9, (-0.5, -0.22, 0.95))
    m.cylinder("*copper", (0.35, -0.22, 0.95), (0, 0, 1), 0.13, 0.05, sides=10)
    m.lathe("*copper", [(0.1, 0.05), (0.16, 0.2), (0.12, 0.36), (0.03, 0.4), (0.04, 0.46)], 10, (0.35, -0.22, 0.95))


# ------------------------------------------------------------------------------------------------ hall, bedrooms, bathroom

def wardrobe(m, wide=1.6, high=2.15, paint="varnish", open_door=False):
    m.box(paint, -wide / 2, -0.58, 0.0, wide / 2, 0.0, 0.1)
    if open_door:   # hollow: one can stand in it
        m.box(paint, -wide / 2, -0.58, 0.1, -wide / 2 + 0.03, 0.0, high)
        m.box(paint, wide / 2 - 0.03, -0.58, 0.1, wide / 2, 0.0, high)
        m.box("wood_dark", -wide / 2 + 0.03, -0.03, 0.1, wide / 2 - 0.03, 0.0, high)
        m.box(paint, -wide / 2, -0.6, high - 0.05, wide / 2, 0.0, high)
        m.cylinder("steel", (-wide / 2 + 0.03, -0.3, high - 0.2), (1, 0, 0), 0.015, wide - 0.06, sides=6)
        for n, c in enumerate(("slate", "cloth_red", "blanket_blue")):
            m.block("~" + c, -wide / 2 + 0.16 + n * 0.12, -0.3, high - 1.2, 0.07, 0.42, 0.95)
        for s in (-1, 1):
            with m.at(s * (wide / 2 - 0.01), -0.58, 0.1, yaw=s * -78):
                m.box(paint, min(0, -s * wide / 2), -0.03, 0, max(0, -s * wide / 2), 0.0, high - 0.15)
    else:
        m.box(paint, -wide / 2, -0.56, 0.1, wide / 2, 0.0, high)
        n = round(wide / 0.55)
        for k in range(n):
            x = -wide / 2 + k * wide / n
            m.box("wood_dark", x + 0.02, -0.575, 0.14, x + wide / n - 0.02, -0.56, high - 0.05)
            m.box("*gold", x + (wide / n - 0.07 if k % 2 == 0 else 0.04), -0.6, 1.0, x + (wide / n - 0.04 if k % 2 == 0 else 0.07), -0.575, 1.14)
        m.box(paint, -wide / 2 - 0.03, -0.6, high, wide / 2 + 0.03, 0.0, high + 0.05)


def coat_rack(m):
    m.box("varnish", -0.7, -0.03, 1.5, 0.7, 0.0, 1.8)
    m.box("varnish", -0.72, -0.26, 1.8, 0.72, 0.0, 1.83)
    for n in range(5):
        x = -0.56 + n * 0.28
        m.box("*gold", x - 0.01, -0.09, 1.6, x + 0.01, -0.03, 1.63)
    for x, c, low in ((-0.56, "slate", 0.55), (-0.28, "cloth_green", 0.8), (0.28, "trim_brown", 0.6)):
        m.hull("~" + c, [(x + s * 0.2, y, low) for s in (-1, 1) for y in (-0.2, -0.05)] + [(x + s * 0.1, y, 1.6) for s in (-1, 1) for y in (-0.12, -0.05)])
    m.cylinder("trim_brown", (0.5, -0.14, 1.83), (0, 0, 1), 0.15, 0.015, sides=10)
    m.cylinder("trim_brown", (0.5, -0.14, 1.845), (0, 0, 1), 0.09, 0.1, sides=9, top=0.07)


def shoe_shelf(m):
    for z in (0.12, 0.38, 0.5):
        m.box("wood_light", -0.45, -0.3, z, 0.45, 0.0, z + 0.025)
    for x in (-0.45, 0.425):
        m.box("wood_light", x, -0.3, 0, x + 0.025, 0.0, 0.5)
    for x, z, c in ((-0.28, 0.145, "black"), (-0.02, 0.145, "trim_brown"), (0.25, 0.145, "tape_red"), (-0.15, 0.405, "slate")):
        for s in (-1, 1):
            m.hull(c, [(x + s * 0.055 + a, y, z + h) for a in (-0.04, 0.04) for y, h in ((-0.29, 0), (-0.05, 0), (-0.28, 0.04), (-0.12, 0.09), (-0.05, 0.09))])


def mirror(m):
    m.box("wood_dark", -0.3, -0.03, 0, 0.3, 0.0, 1.3)
    m.box("*light", -0.25, -0.036, 0.05, 0.25, -0.03, 1.25)


def bed(m, wide=1.7, paint="blanket", frame="varnish"):
    """Its head at y = 0."""
    m.box(frame, -wide / 2 - 0.05, -0.06, 0, wide / 2 + 0.05, 0.0, 1.05)
    m.box(frame, -wide / 2 - 0.05, -2.1, 0, wide / 2 + 0.05, -2.04, 0.62)
    m.box(frame, -wide / 2 - 0.03, -2.04, 0.18, wide / 2 + 0.03, -0.06, 0.34)
    m.box("sheet", -wide / 2, -2.04, 0.34, wide / 2, -0.06, 0.52)
    m.box(paint, -wide / 2 - 0.045, -2.05, 0.26, wide / 2 + 0.045, -0.72, 0.56, "b")
    m.box("pillow", -wide / 2 - 0.05, -0.86, 0.5, wide / 2 + 0.05, -0.7, 0.572)
    for x in ((-wide / 4, wide / 4) if wide > 1.2 else (0,)):
        m.hull("pillow", [(x + s * 0.32, y, z) for s in (-1, 1) for y, z in ((-0.6, 0.53), (-0.14, 0.53), (-0.56, 0.62), (-0.2, 0.7), (-0.14, 0.68))])


def bunk(m):
    """A bunk bed for two children, with its ladder."""
    for x in (-0.48, 0.48):
        for y in (-1.95, -0.03):
            m.box("wood_pale", x - 0.04, y - 0.04, 0, x + 0.04, y + 0.04, 1.75)
    for z, c in ((0.3, "blanket_blue"), (1.25, "toy_yellow")):
        m.box("wood_pale", -0.48, -1.95, z, 0.48, -0.03, z + 0.08)
        m.box("sheet", -0.45, -1.92, z + 0.08, 0.45, -0.06, z + 0.2)
        m.box(c, -0.465, -1.93, z + 0.06, 0.465, -0.6, z + 0.225, "b")
        m.hull("pillow", [(s * 0.28, y, z + h) for s in (-1, 1) for y, h in ((-0.45, 0.2), (-0.1, 0.2), (-0.42, 0.27), (-0.12, 0.32))])
    for x in (-0.48, 0.48):
        m.box("wood_pale", x - 0.02, -1.95 if x < 0 else -1.4, 1.58, x + 0.02, -0.03, 1.64)
    for y in (-1.85, -1.5):
        m.beam("wood_pale", (0.78, y, 0), (0.52, y, 1.45), 0.04, 0.05, up=(1, 0, 0))
    for n in range(4):
        m.box("wood_pale", 0.7 - n * 0.055, -1.85, 0.3 + n * 0.3, 0.75 - n * 0.055, -1.5, 0.34 + n * 0.3)


def nightstand(m):
    m.box("varnish", -0.22, -0.38, 0.05, 0.22, 0.0, 0.52)
    for z in (0.1, 0.31):
        m.box("wood_dark", -0.19, -0.392, z, 0.19, -0.38, z + 0.18)
        m.box("*gold", -0.04, -0.41, z + 0.08, 0.04, -0.392, z + 0.1)
    m.cylinder("*gold", (0, -0.2, 0.52), (0, 0, 1), 0.06, 0.16, sides=8, top=0.015)
    m.cylinder("curtain", (0, -0.2, 0.66), (0, 0, 1), 0.13, 0.16, sides=9, top=0.07)


def dresser(m):
    m.box("varnish", -0.55, -0.45, 0.06, 0.55, 0.0, 0.8)
    for k in range(3):
        m.box("wood_dark", -0.51, -0.462, 0.1 + k * 0.23, 0.51, -0.45, 0.3 + k * 0.23)
        for x in (-0.28, 0.28):
            m.box("*gold", x - 0.04, -0.48, 0.19 + k * 0.23, x + 0.04, -0.462, 0.21 + k * 0.23)
    m.box("wood_dark", -0.4, -0.05, 0.8, 0.4, -0.02, 1.7)
    m.box("*light", -0.36, -0.056, 0.85, 0.36, -0.05, 1.66)


def desk(m):
    m.box("wood_pale", -0.65, -0.6, 0.71, 0.65, 0.0, 0.75)
    m.box("wood_pale", 0.2, -0.56, 0.05, 0.62, -0.02, 0.71)
    for k in range(3):
        m.box("toy_blue", 0.23, -0.572, 0.08 + k * 0.21, 0.59, -0.56, 0.27 + k * 0.21)
    m.box("wood_pale", -0.65, -0.56, 0, -0.61, -0.02, 0.71)
    m.box("sheet", -0.3, -0.45, 0.75, -0.08, -0.15, 0.757)
    for n, c in enumerate(("book_red", "book_blue", "toy_yellow", "book_green")):
        m.box(c, -0.55 + n * 0.05, -0.2, 0.75, -0.505 + n * 0.05, -0.03, 1.0)
    m.tube("toy_red", [(0.45, -0.12, 0.75), (0.45, -0.12, 1.0), (0.35, -0.24, 1.16)], 0.014, 5)
    m.cylinder("toy_red", (0.38, -0.21, 1.17), (-0.5, -0.6, -0.8), 0.04, 0.13, sides=8, top=0.09)


def toy_chest(m):
    m.box("toy_yellow", -0.45, -0.45, 0, 0.45, 0.0, 0.45)
    m.box("toy_red", -0.47, -0.47, 0.4, 0.47, 0.0, 0.46)
    m.ball("toy_blue", (0.15, -0.26, 0.56), 0.13, 2)
    m.block("toy_green", -0.22, -0.22, 0.46, 0.13, 0.13, 0.13, 20)
    m.block("toy_red", -0.05, -0.3, 0.46, 0.11, 0.11, 0.11, -15)


def ball(m):
    m.ball("toy_red", (0, 0, 0.14), 0.14, 2)


def bath(m):
    m.hull("*enamel", [(x, y, 0.1) for x in (-0.7, 0.7) for y in (-0.62, -0.08)] + [(x, y, 0.52) for x in (-0.8, 0.8) for y in (-0.72, 0.0)] + [(x, y, 0.56) for x in (-0.8, 0.8) for y in (-0.72, 0.0)])
    m.box("water", -0.7, -0.63, 0.555, 0.7, -0.09, 0.565)
    m.tube("*chrome", [(0.72, -0.05, 0.56), (0.72, -0.05, 0.78), (0.6, -0.2, 0.76)], 0.02, 6)
    for x in (-0.6, 0.6):
        for y in (-0.55, -0.15):
            m.box("steel", x - 0.04, y - 0.04, 0, x + 0.04, y + 0.04, 0.12)


def toilet(m):
    m.box("*enamel", -0.2, -0.2, 0.42, 0.2, 0.0, 0.82)
    m.hull("*enamel", [(x, y, 0.0) for x in (-0.11, 0.11) for y in (-0.5, -0.12)] + [(x, y, 0.4) for x, y in ((-0.18, -0.2), (0.18, -0.2), (-0.17, -0.55), (0.17, -0.55), (0, -0.66))])
    m.hull("*white", [(x, y, z) for z in (0.4, 0.43) for x, y in ((-0.19, -0.2), (0.19, -0.2), (-0.18, -0.56), (0.18, -0.56), (0, -0.67))])
    m.box("*chrome", -0.03, -0.12, 0.82, 0.03, -0.08, 0.84)


def basin(m):
    m.box("*enamel", -0.08, -0.24, 0, 0.08, -0.1, 0.72)
    m.hull("*enamel", [(x, y, 0.72) for x in (-0.18, 0.18) for y in (-0.36, 0.0)] + [(x, y, z) for z in (0.84, 0.88) for x in (-0.3, 0.3) for y in (-0.48, 0.0)])
    m.box("steel", -0.2, -0.4, 0.877, 0.2, -0.12, 0.884)
    m.tube("*chrome", [(0, -0.05, 0.88), (0, -0.05, 1.0), (0, -0.18, 1.0)], 0.014, 6)
    m.box("*light", -0.28, -0.015, 1.2, 0.28, 0.0, 1.9)
    m.box("white", -0.32, -0.12, 1.12, 0.32, 0.0, 1.14)


def washer(m):
    m.box("*enamel", -0.3, -0.55, 0.0, 0.3, 0.0, 0.86)
    m.cylinder("steel", (0, -0.55, 0.42), (0, -1, 0), 0.2, 0.02, sides=14)
    m.cylinder("*screen", (0, -0.57, 0.42), (0, -1, 0), 0.15, 0.012, sides=14)
    m.box("light", -0.28, -0.556, 0.72, 0.28, -0.55, 0.83)
    m.cylinder("slate", (0.17, -0.556, 0.775), (0, -1, 0), 0.035, 0.03, sides=8)


def radiator(m):
    for n in range(8):
        x = -0.42 + n * 0.12
        m.box("white", x - 0.045, -0.13, 0.12, x + 0.045, -0.04, 0.7)
    for z in (0.2, 0.6):
        m.box("white", -0.5, -0.105, z, 0.5, -0.065, z + 0.05)


def boxes(m, seed=1):
    """Cardboard boxes somebody never unpacked."""
    m.block("wood_light", 0, 0, 0, 0.6, 0.45, 0.42, 4)
    m.block("sand", 0.02, 0.0, 0.42, 0.45, 0.4, 0.35, -9)
    m.block("wood_light", 0.62, -0.05, 0, 0.45, 0.45, 0.36, 14)
    for x, z, w in ((0, 0.42, 0.6), (0.02, 0.77, 0.45)):
        m.block("bone", x, 0, z, w * 0.98, 0.06, 0.003, 4 if z < 0.5 else -9)


# ------------------------------------------------------------------------------------------------ what the abandoned house still has

def mattress(m):
    m.hull("ash", [(x, y, z) for x in (-0.95, 0.95) for y in (-0.42, 0.42) for z in (0.02, 0.16)] + [(x, y, z) for x in (-1.0, 1.0) for y in (-0.46, 0.46) for z in (0.06, 0.12)])
    m.box("rust", -0.3, -0.2, 0.158, 0.25, 0.22, 0.164)
    m.box("ash", 0.4, 0.1, 0.158, 0.75, 0.3, 0.163)


def sofa_old(m):
    sofa(m, 2.1, "wood_grey", "ash")


def stove_old(m):
    """A Russian stove of whitewashed bricks, half fallen down."""
    m.box("@street_Old_Wall/2.4", -0.9, -1.3, 0, 0.9, 0.0, 1.35)
    m.box("@street_Old_Wall/2.4", -0.5, -0.85, 1.35, 0.55, 0.0, 2.35)
    m.box("black", -0.32, -1.31, 0.62, 0.32, -1.3, 1.05)
    m.box("soot", -0.42, -1.318, 1.05, 0.42, -1.3, 1.16)
    m.box("brick_dark", -0.95, -1.36, 0.52, 0.95, 0.0, 0.6)
    for n in range(7):
        m.block("brick", -0.7 + n * 0.22, -1.6 - 0.15 * (n % 3), 0, 0.24, 0.12, 0.07, n * 37)


def boards_window(m, wide=1.8, high=1.4, seed=1):
    """Boards nailed crosswise over a window hole (its lower left corner is (-wide / 2, 0, 0)); one can peep between them."""
    dice = random.Random(seed)
    n = int(high / 0.34)
    for k in range(n):
        z = 0.12 + k * high / n
        m.block("wood_grey" if k % 2 else "wood_dark", 0, -0.02, z, wide + 0.34, 0.035, 0.2, roll=0, pitch=dice.uniform(-6, 6))
    m.beam("wood", (-wide / 2 - 0.1, -0.055, 0.05), (wide / 2 + 0.1, -0.055, high - 0.05), 0.03, 0.17)


def beam_fallen(m, long=4.6):
    m.beam("@village_Wood_Planks/1", (0, 0, 0.1), (long * 0.86, 0, long * 0.5), 0.2, 0.2)


def register():
    for name, wide, high, extra in (("Window_Wide", 2.4, 1.3, {"bars": 3}), ("Window", 1.6, 1.3, {}), ("Window_Small", 1.0, 0.7, {"bars": 1}), ("Window_Broken", 2.0, 1.45, {"broken": True})):
        recipe(name, window, wide=wide, high=high, **extra)
    recipe("Window_Open", window_open)
    recipe("Shutters_Wide", shutters, wide=2.4)
    recipe("Shutters", shutters, wide=1.6)
    recipe("Curtains_Wide", curtains, wide=2.4)
    recipe("Curtains", curtains, wide=1.6)
    recipe("Curtains_Blue", curtains, wide=1.6, paint="blanket_blue")
    recipe("Door_Frame", door_frame, wide=1.7)
    recipe("Door_Frame_Wide", door_frame, wide=2.4)
    recipe("Door_Frame_Out", door_frame, wide=2.0, thick=0.3, paint="trim")
    recipe("Door_Wood", door)
    recipe("Door_White", door, look="white")
    recipe("Door_Front", door, wide=0.98, look="trim_green")
    recipe("Door_Glass", door, wide=0.98, look="trim", glass=True)
    recipe("Sofa", sofa)
    recipe("Armchair", armchair)
    recipe("Coffee_Table", coffee_table)
    recipe("Television", television)
    recipe("Wall_Unit", wall_unit)
    recipe("Bookcase", bookcase)
    recipe("Bookcase_Empty", bookcase, seed=6, fallen=True)
    recipe("Rug_Floor", rug_on_floor)
    recipe("Rug_Long", rug_on_floor, long=4.2, wide=1.1)
    recipe("Rug_Wall", rug_on_wall)
    recipe("Floor_Lamp", floor_lamp)
    recipe("Lamp_Hanging", ceiling_lamp)
    recipe("Plant", plant)
    for n in (1, 2, 3):
        recipe(f"Picture_{n}", picture, name=f"picture_{n}")
    recipe("Wall_Clock", wall_clock)
    recipe("Calendar", wall_clock, name="calendar", size=0.36, high=0.36)
    recipe("Table_Dining", dining_table)
    recipe("Table_Kitchen", table, long=1.3, wide=0.8, cloth="flower_yellow", legs="white")
    recipe("Table_Old", table, long=1.5, wide=0.8, legs="wood_grey")
    recipe("Chair", chair)
    recipe("Chair_Old", chair, paint="wood_grey", seat="ash")
    recipe("Stool", stool)
    recipe("Kitchen_Row", kitchen_row)
    recipe("Stove", stove)
    recipe("Fridge", fridge)
    recipe("Sideboard", sideboard)
    recipe("Wardrobe", wardrobe)
    recipe("Wardrobe_Open", wardrobe, open_door=True)
    recipe("Wardrobe_Old", wardrobe, wide=1.2, high=1.95, paint="wood_grey")
    recipe("Coat_Rack", coat_rack)
    recipe("Shoe_Shelf", shoe_shelf)
    recipe("Mirror", mirror)
    recipe("Bed_Double", bed)
    recipe("Bunk_Bed", bunk)
    recipe("Nightstand", nightstand)
    recipe("Dresser", dresser)
    recipe("Desk", desk)
    recipe("Toy_Chest", toy_chest)
    recipe("Ball", ball)
    recipe("Bath", bath)
    recipe("Toilet", toilet)
    recipe("Basin", basin)
    recipe("Washing_Machine", washer)
    recipe("Radiator", radiator)
    recipe("Cardboard_Boxes", boxes)
    recipe("Mattress", mattress)
    recipe("Sofa_Old", sofa_old)
    recipe("Stove_Old", stove_old)
    recipe("Window_Boards", boards_window)
    recipe("Beam_Fallen", beam_fallen)
