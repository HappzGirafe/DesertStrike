"""The Street map's big lorry with bombsite B in its cargo body: a way out at the back and one in at its side, by the cab,
as the drawing has it. Its models are measured from the middle of the trailer's back end: x forwards to the cab, y to
the driver's left; the floor of the body is FLOOR above the road. It is wider than a real one (3.9 m), so that there is room to
plant, defuse and fight in it.
"""
from .kit import UP, recipe
from .signs import uv
from .vehicles import _wheel

LONG, HALF, FLOOR, HIGH = 15.0, 1.95, 0.95, 3.68    # the body: length, half its width outside, its floor and its roof's underside
THIN = 0.08                                          # its walls: bullets go through
SIDE = (11.5, 13.8)                                  # the entrance in its left side: from, to
RAMP = 2.5                                           # how long the ramps are


def chassis(m):
    """Frame, wheels, legs, bumper: what is under the floor (nobody fits under it)."""
    m.box("dark", 0.1, -0.55, 0.55, LONG - 0.2, 0.55, 0.8)
    m.box("@industrial_Metal_Light/1.6", 0.0, -HALF, 0.78, LONG, HALF, 0.86)
    for s in (-1, 1):
        m.box("dark", 0.0, s * HALF, 0.42, 0.2, s * 0.2, 0.62)
        m.box("*taillight", -0.02, s * (HALF - 0.1), 0.64, 0.06, s * (HALF - 0.6), 0.77)
        m.box("*blinker", -0.02, s * (HALF - 0.62), 0.64, 0.06, s * (HALF - 0.8), 0.77)
        for x in (1.5, 2.7, 3.9):
            _wheel(m, x, s * (HALF - 0.03), 0.45, s, width=0.42)
            m.box("dark", x - 0.5, s * (HALF - 0.45), 0.6, x + 0.5, s * (HALF - 0.7), 0.78)
        # the guard rail along the side, so that nobody is run over
        for z in (0.36, 0.58):
            m.box("*silver", 4.9, s * (HALF - 0.02), z, 11.3, s * (HALF - 0.06), z + 0.09)
        for x in (5.2, 7.2, 9.2, 11.1):
            m.box("dark", x - 0.04, s * (HALF - 0.06), 0.36, x + 0.04, s * (HALF - 0.12), 0.8)
        m.box("dark", 11.9, s * 0.9, 0.05, 12.05, s * 1.05, 0.8)
        m.box("dark", 11.75, s * 0.8, 0.0, 12.2, s * 1.15, 0.05)
    m.box("dark", 5.5, -HALF + 0.12, 0.2, 7.4, -HALF + 0.75, 0.78)
    m.card("@street_Signs/fit", (-0.011, 0.0, 0.52), (0, -1, 0), UP, 0.52, 0.115, uv("plate_3"))


def floor(m):
    m.box("steel", 0.0, -HALF, 0.86, LONG, HALF, FLOOR - 0.03, "t")
    m.box("@street_Lorry_Floor/2.0", 0.0, -HALF + 0.02, FLOOR - 0.03, LONG, HALF - 0.02, FLOOR, "b")


def walls(m):
    """Both sides and the front end: a thin white skin outside, plywood and ribs inside; the apple firm's name on it."""
    out, inside, edge = "*car_white", "@street_Lorry_Floor/2.4", "*silver"
    a, b = SIDE
    m.side("y", LONG - THIN, -HALF, HALF, THIN, FLOOR - 0.12, HIGH, [], inside, out, edge)
    m.side("x", -HALF, 0.0, LONG - THIN, THIN, FLOOR - 0.12, HIGH, [], out, inside, edge)
    m.side("x", HALF - THIN, 0.0, LONG - THIN, THIN, FLOOR - 0.12, HIGH, [(a, b, FLOOR, 3.25)], inside, out, edge)
    for s in (-1, 1):
        y = s * HALF
        m.box("*car_red", 0.0, y, FLOOR - 0.12, LONG, y + s * 0.015, FLOOR + 0.1)
        m.box("*silver", 0.0, y, HIGH - 0.1, LONG, y + s * 0.02, HIGH + 0.02)
        for x in (0.0, LONG - 0.12):
            m.box("*silver", x, y, FLOOR + 0.1, x + 0.12, y + s * 0.02, HIGH - 0.1)
        m.card("@street_Signs/fit", (5.75 if s > 0 else 7.5, y + s * 0.012, 2.42), (-s, 0, 0), UP, 10.6, 1.99, uv("lorry"))
        # ribs inside, a rail to tie the load to
        n = 0
        while 1.2 + n * 1.5 < LONG - 0.5:
            x = 1.2 + n * 1.5
            n += 1
            if s > 0 and a - 0.1 < x < b + 0.1:
                continue
            m.box("*silver", x - 0.04, s * (HALF - THIN), FLOOR, x + 0.04, s * (HALF - THIN - 0.03), HIGH)
        for x0, x1 in (((0.05, a), (b, LONG - 0.1)) if s > 0 else ((0.05, LONG - 0.1),)):
            m.box("wood_dark", x0, s * (HALF - THIN), 1.72, x1, s * (HALF - THIN - 0.035), 1.86)
    for x in (a - 0.07, b):     # the side entrance's frame
        m.box("*silver", x, HALF - THIN - 0.02, FLOOR, x + 0.07, HALF + 0.03, 3.32)
    m.box("*silver", a - 0.07, HALF - THIN - 0.02, 3.25, b + 0.07, HALF + 0.03, 3.32)
    m.box("*silver", 0.0, -HALF, HIGH - 0.22, 0.1, HALF, HIGH)
    for s in (-1, 1):
        m.box("*silver", 0.0, s * HALF, FLOOR, 0.1, s * (HALF - 0.09), HIGH - 0.22)
        m.box("*red_lamp", -0.02, s * (HALF - 0.15), HIGH - 0.16, 0.0, s * (HALF - 0.45), HIGH - 0.08)


def roof(m):
    m.box("*light", -0.02, -HALF - 0.02, HIGH, LONG + 0.02, HALF + 0.02, HIGH + 0.08)
    for n in range(10):
        m.box("*silver", 0.7 + n * 1.5, -HALF, HIGH + 0.08, 0.78 + n * 1.5, HALF, HIGH + 0.1)
    for x in (3.2, 7.5, 12.0):  # lamps in the ceiling, lit while it was being unloaded
        m.box("*headlight", x - 0.45, -0.09, HIGH - 0.05, x + 0.45, 0.09, HIGH)


def back_door(m):
    """One half of the back door: its hinge at x = 0, y = 0, it reaches along +y."""
    w = HALF - 0.05
    m.box("*car_white", -0.05, 0.0, 0.0, 0.0, w, HIGH - FLOOR - 0.1)
    for y in (w * 0.3, w * 0.72):
        m.cylinder("*silver", (-0.09, y, 0.05), (0, 0, 1), 0.022, HIGH - FLOOR - 0.2, sides=6)
        m.box("*silver", -0.13, y - 0.02, 0.75, -0.07, y + 0.28, 0.8)
    for z in (0.3, 1.2, 2.2):
        m.box("*silver", -0.07, 0.0, z, 0.02, 0.22, z + 0.07)
    for k in range(4):
        m.box("tape_red" if k % 2 == 0 else "white", -0.056, w * k / 4, 0.12, -0.05, w * (k + 1) / 4, 0.24)


def side_door(m):
    """The side entrance's sliding door, pushed back along the body (it hangs outside of it)."""
    w, h = SIDE[1] - SIDE[0] + 0.1, 3.3 - FLOOR
    m.box("*car_white", 0.0, 0.03, 0.0, w, 0.08, h)
    for x in (0.0, w - 0.08):
        m.box("*silver", x, 0.08, 0.0, x + 0.08, 0.095, h)
    for z in (0.0, h - 0.08):
        m.box("*silver", 0.08, 0.08, z, w - 0.08, 0.095, z + 0.08)
    m.box("dark", 0.2, 0.08, 1.0, 0.3, 0.13, 1.3)
    m.box("*silver", -0.1, 0.0, h, 2 * w + 0.1, 0.1, h + 0.07)


def ramp(m, wide=2.3, long=RAMP, high=FLOOR + 0.12):
    """A loading ramp from the body's floor (its upper edge at x = 0, z = 0) down along -x."""
    thick = 0.06
    m.slab("@industrial_Metal_Light/1.2", (-long, wide / 2, -high), (-long, -wide / 2, -high), (0.0, -wide / 2, 0.0), (0.0, wide / 2, 0.0), thick, "steel")
    for s in (-1, 1):
        m.beam("tape_red", (-long, s * (wide / 2 - 0.03), -high + 0.035), (0.0, s * (wide / 2 - 0.03), 0.035), 0.06, 0.07)
    for k in range(1, 9):
        x = -long * k / 9
        m.beam("steel", (x, -wide / 2 + 0.08, -high * k / 9 + 0.008), (x, wide / 2 - 0.08, -high * k / 9 + 0.008), 0.04, 0.02)


def cab(m, paint="car_red"):
    """The tractor unit: its back wall at x = 0, 5.2 m long with its chassis under the trailer's front."""
    half, front = 1.5, 2.65
    body = "*" + paint
    m.hull(body, [(x, s * (half - i), z) for s in (-1, 1) for x, i, z in (
        (0.0, 0.05, 0.75), (0.0, 0.05, 3.1), (0.12, 0.2, 3.45), (front - 0.02, 0.02, 0.75), (front, 0.1, 1.75), (front - 0.28, 0.16, 3.0), (front - 0.75, 0.24, 3.45))])
    m.hull("*screen", [(front + x, s * (half - i), z) for s in (-1, 1) for x, i, z in ((-0.03, 0.22, 1.9), (-0.25, 0.26, 2.88), (0.012, 0.22, 1.9), (-0.22, 0.26, 2.88))])
    m.box("*screen", front - 0.05, -0.9, 0.95, front + 0.03, 0.9, 1.55)
    for k in range(4):
        m.box("*chrome", front + 0.03, -0.86, 1.0 + k * 0.14, front + 0.045, 0.86, 1.05 + k * 0.14)
    m.box(body, front - 0.15, -half + 0.02, 0.32, front + 0.18, half - 0.02, 0.82)
    m.card("@street_Signs/fit", (front + 0.185, 0, 0.5), (0, 1, 0), UP, 0.62, 0.137, uv("plate_3"))
    m.box("dark", front - 0.75, -half + 0.3, 3.44, front - 0.45, half - 0.3, 3.5)
    for y in (-0.8, -0.3, 0.3, 0.8):
        m.box("*blinker", front - 0.72, y - 0.12, 3.5, front - 0.5, y + 0.12, 3.58)
    for s in (-1, 1):
        m.box("*headlight", front + 0.1, s * (half - 0.12), 0.5, front + 0.195, s * (half - 0.6), 0.74)
        m.box("*screen", front - 0.4, s * (half - 0.08), 1.9, front - 1.35, s * (half - 0.012), 2.8)
        m.box("dark", front - 0.38, s * (half - 0.03), 0.95, front - 0.4, s * (half + 0.004), 2.9)
        m.box("dark", front - 1.38, s * (half - 0.03), 0.95, front - 1.4, s * (half + 0.004), 2.9)
        m.box("*chrome", front - 1.3, s * half, 1.6, front - 1.12, s * (half + 0.03), 1.65)
        m.box("dark", front - 0.1, s * (half + 0.04), 1.95, front + 0.02, s * (half + 0.3), 2.75)
        m.box("dark", front - 0.12, s * (half - 0.1), 2.68, front - 0.06, s * (half + 0.1), 2.73)
        m.box("dark", front - 1.35, s * (half - 0.3), 0.3, front - 0.45, s * (half + 0.02), 0.42)
        m.cylinder("black", (front - 0.72, s * (half - 0.45), 0.6), (0, s, 0), 0.6, 0.457, sides=12, caps=(False, True))
        _wheel(m, front - 0.72, s * (half + 0.02), 0.5, s, width=0.36)
        m.cylinder("*chrome", (-0.14, s * (half - 0.25), 0.8), (0, 0, 1), 0.08, 2.9, sides=8)
        m.cylinder("*chrome", (-0.9, s * 0.95, 0.52), (1, 0, 0), 0.3, 0.75, sides=10)
        _wheel(m, -1.75, s * (half - 0.05), 0.5, s, width=0.5)
    m.box("dark", -2.4, -0.45, 0.45, 0.1, 0.45, 0.72)


def apple_crates(m, across=2, high=2, seed=1):
    """A stack of closed wooden crates of the apple firm."""
    for i in range(across):
        for k in range(high):
            x, z = (i - (across - 1) / 2) * 1.02, k * 0.82
            m.box("@industrial_Crate_Wood/fit", x - 0.5, -0.5, z, x + 0.5, 0.5, z + 0.8)
            m.card("@street_Signs/fit", (x, -0.505, z + 0.4), (1, 0, 0), UP, 0.6, 0.4, uv("crate"))
            m.card("@street_Signs/fit", (x, 0.505, z + 0.4), (-1, 0, 0), UP, 0.6, 0.4, uv("crate"))
    del seed


def register():
    recipe("Lorry_Chassis", chassis)
    recipe("Lorry_Floor", floor)
    recipe("Lorry_Walls", walls)
    recipe("Lorry_Roof_Ceiling", roof)
    recipe("Lorry_Back_Door", back_door)
    recipe("Lorry_Side_Door", side_door)
    recipe("Lorry_Ramp_Back", ramp, wide=3.0)
    recipe("Lorry_Ramp_Side", ramp)
    recipe("Lorry_Cab", cab)
    recipe("Crates_Apples", apple_crates)
    recipe("Crates_Apples_Tall", apple_crates, across=1, high=3)
    recipe("Crate_Apples", apple_crates, across=1, high=1)


__all__ = ["register", "LONG", "HALF", "FLOOR", "HIGH", "THIN", "SIDE", "RAMP"]
