"""The Street map's vehicles, each a model of its own: cars (whole and wrecked) of a few made-up kinds, a pickup and its
trailer, vans, a minibus, a bus, a small lorry. They drive towards +x and stand on z = 0. The big lorry with bombsite
B is in lorry.py.
"""
import random

from .kit import UP, Vector, recipe
from .signs import uv

# Side views, metres. L, W, low: length, width, ground clearance; belt: the lower edge of the windows; r, axles: the
# wheels; nose, hood: (x, z) of the bonnet's front edge; cowl, screen: foot and top of the windscreen; roof, back: the
# roof's height and rear end; rear: foot of the rear window; tail: (x, z) of the boot's edge; post: the middle pillar.
KINDS = {
    "sedan": dict(L=4.5, W=1.78, low=0.2, belt=0.93, r=0.32, axles=(1.38, -1.3), nose=0.62, hood=(2.0, 0.73), cowl=(0.98, 0.92),
                  screen=0.3, roof=1.43, back=-0.95, rear=(-1.66, 0.95), tail=(-2.16, 0.92), post=-0.3),
    "old": dict(L=4.2, W=1.62, low=0.19, belt=0.9, r=0.3, axles=(1.3, -1.12), nose=0.72, hood=(2.0, 0.8), cowl=(0.86, 0.88),
                screen=0.42, roof=1.42, back=-0.92, rear=(-1.28, 0.9), tail=(-2.02, 0.86), post=-0.24),
    "hatch": dict(L=3.85, W=1.7, low=0.2, belt=0.94, r=0.3, axles=(1.2, -1.2), nose=0.62, hood=(1.7, 0.74), cowl=(0.86, 0.93),
                  screen=0.24, roof=1.48, back=-1.35, rear=(-1.76, 0.98), tail=(-1.86, 0.92), post=-0.36),
    "suv": dict(L=4.6, W=1.9, low=0.27, belt=1.12, r=0.37, axles=(1.42, -1.38), nose=0.8, hood=(2.05, 1.0), cowl=(1.0, 1.1),
                screen=0.4, roof=1.8, back=-1.95, rear=(-2.14, 1.14), tail=(-2.22, 1.06), post=-0.4),
}


def _wheel(m, x, y, r, side, width=0.2, rim="rim", turn=0.0):
    """A wheel whose outer side is at y, on the side (-1 or 1) of the car."""
    with m.at(x, y, r, yaw=turn):
        m.cylinder("tyre", (0, -side * width, 0), (0, side, 0), r, width, sides=12)
        m.cylinder(rim, (0, -0.02 * side, 0), (0, side, 0), r * 0.62, 0.035, sides=9, top=r * 0.52, caps=(False, True))
        m.disc("rim_dark", (0, 0.02 * side, 0), (0, side, 0), r * 0.2, 6)


def _pane(m, look, corners, outwards, thick=0.016):
    """A window pane between four corners, given round its edge."""
    a, b, c, d = (Vector(p) for p in corners)
    if (b - a).cross(d - a).dot(Vector(outwards)) < 0:
        a, b, c, d = d, c, b, a
    m.slab(look, a, b, c, d, thick)


def _section(x, half, low, top, over=0.06):
    """The car's cut across at x: narrower under and over the doors."""
    return [(x, s * w, z) for s in (-1, 1) for w, z in ((half - 0.07, low), (half, low + 0.17), (half, top - 0.16), (half - over, top))]


def car(m, kind="sedan", paint="car_red", hurt=(), seed=1, stripe=None, bed=False, plate="plate_1", burnt=False):
    """A car. hurt: what the crash did to it, any of "front", "rear", "hood" (torn open), "screen" and "sides" (glass
    gone), "wheel" (front left lies flat), "bumper" (hangs down). bed: an open bed instead of the back seat (a pickup).
    stripe: "police" or "taxi"."""
    k = KINDS[kind]
    dice = random.Random(seed)
    half, low, belt, r = k["W"] / 2, k["low"], k["belt"], k["r"]
    front, back = k["L"] / 2, -k["L"] / 2
    body = "burnt" if burnt else "*" + paint
    trim = "soot" if burnt else "dark"
    crushed = 0.42 if "front" in hurt else 0.0
    pushed = 0.38 if "rear" in hurt else 0.0

    def bent(points, much):
        return [(x + dice.uniform(-much, much), y + dice.uniform(-much, much) * 0.7, max(z + dice.uniform(-much, much) * 0.8, 0.1)) for x, y, z in points]

    # the body: the bonnet, the doors, the boot
    cx, cz = k["cowl"]
    hx, hz = k["hood"]
    nose = [(front - crushed, s * (half - i), z) for s in (-1, 1) for i, z in ((0.22, low + 0.05), (0.13, low + 0.22), (0.15, k["nose"]))]
    middle = _section(hx - crushed, half - 0.03, low + 0.02, hz)
    if crushed:
        nose, middle = bent(nose, 0.11), bent(middle, 0.08)
        ridge = cx - 0.42 - 0.1 * dice.random()   # the bonnet folded up in the middle
        m.hull(body, [(cx - 0.02, s * (half - 0.12), cz - 0.02) for s in (-1, 1)] + [(hx - crushed - 0.05, s * (half - 0.2), hz - 0.04) for s in (-1, 1)]
               + [((cx + hx - crushed) / 2 + 0.05, s * (half - 0.26), cz + 0.2 + 0.05 * s) for s in (-1, 1)])
        del ridge
    m.hull(body, _section(cx, half, low, cz) + middle + nose)
    rx, rz = k["rear"]
    m.hull(body, _section(cx, half, low, cz) + _section(rx, half, low, rz if not bed else belt))
    tx, tz = k["tail"]
    end = _section(tx + pushed, half - 0.04, low + 0.03, tz) + [(back + pushed, s * (half - i), z) for s in (-1, 1) for i, z in ((0.17, low + 0.1), (0.12, 0.48), (0.13, tz - 0.14))]
    if pushed:
        end = bent(end, 0.1)
    if not bed:
        m.hull(body, _section(rx, half, low, rz) + end)

    # the cabin: pillars, roof, glass, seats
    base, top, roof = half - 0.09, half - 0.27, k["roof"]
    sx, bx, px = k["screen"], k["back"], k["post"]
    if bed:
        bx, rx = px - 0.25, px - 0.42
    m.hull(body, [(x, s * w, z) for s in (-1, 1) for x, w, z in ((sx + 0.05, top + 0.02, roof - 0.07), (bx - 0.04, top + 0.02, roof - 0.07), (sx - 0.16, top - 0.08, roof), (bx + 0.16, top - 0.08, roof))])
    for s in (-1, 1):
        for foot, head, wide in ((cx - 0.03, sx + 0.02, 0.07), (px, px - 0.02, 0.09), (rx + 0.05, bx, 0.12)):
            m.beam(body, (foot, s * base, belt - 0.03), (head, s * top, roof - 0.08), 0.055, wide, up=(1, 0, 0))
    if "screen" not in hurt and not burnt:
        _pane(m, "#glass", [(cx - 0.05, -base + 0.03, belt), (cx - 0.05, base - 0.03, belt), (sx + 0.03, top - 0.02, roof - 0.06), (sx + 0.03, -top + 0.02, roof - 0.06)], (1, 0, 1))
        _pane(m, "#glass", [(rx + 0.05, -base + 0.05, rz if not bed else belt), (rx + 0.05, base - 0.05, rz if not bed else belt), (bx, top - 0.03, roof - 0.06), (bx, -top + 0.03, roof - 0.06)], (-1, 0, 0.6))
    if "sides" not in hurt and not burnt:
        for s in (-1, 1):
            _pane(m, "#glass", [(cx - 0.1, s * base, belt), (px + 0.04, s * base, belt), (px + 0.02, s * top, roof - 0.07), (sx, s * top, roof - 0.07)], (0, s, 0.2))
            if not bed:
                _pane(m, "#glass", [(px - 0.04, s * base, belt), (rx + 0.1, s * base, belt), (bx + 0.05, s * top, roof - 0.07), (px - 0.06, s * top, roof - 0.07)], (0, s, 0.2))
    seat = "ash" if burnt else "seat"
    m.box(seat if burnt else "inside", cx - 0.42, -base + 0.08, belt - 0.06, cx - 0.06, base - 0.08, belt + 0.09, "b")
    for s in (-1, 1):
        m.block(seat, px - 0.12, s * 0.38, belt - 0.2, 0.13, 0.44, 0.44, pitch=-12)
        m.block(seat, px - 0.21, s * 0.38, belt + 0.24, 0.09, 0.22, 0.16, pitch=-12)
    if not bed:
        m.block(seat, rx + 0.42, 0, belt - 0.2, 0.14, 2 * base - 0.2, 0.42, pitch=-14)
    with m.at(cx - 0.52, 0.38, belt + 0.1, pitch=-62):
        m.cylinder("soot" if burnt else "black", (0, 0, 0), (0, 0, 1), 0.17, 0.03, sides=9)

    if bed:   # the pickup's bed
        m.box(body, rx - 0.02, -half + 0.02, low + 0.12, back + 0.03, half - 0.02, 0.62)
        for s in (-1, 1):
            m.box(body, rx - 0.02, s * half, 0.5, back + 0.02, s * (half - 0.09), belt)
        m.box(body, back, -half + 0.02, 0.5, back + 0.07, half - 0.02, belt - 0.02)
        m.box(body, rx - 0.1, -half + 0.05, 0.5, rx, half - 0.05, belt)
        m.box("dark", rx - 0.1, -half + 0.09, 0.62, back + 0.07, half - 0.09, 0.635)

    # bumpers, lamps, plates
    nx, bend = front - crushed, dice.uniform(-6, 6)
    with m.at(nx, 0, low + 0.2, roll=bend if "bumper" in hurt or crushed else 0.0):
        m.box(trim, -0.05, -half + 0.13, -0.08, 0.05, half - 0.13, 0.1)
    if not burnt:
        for s in (-1, 1):
            if not (crushed and s > 0):
                m.box("*headlight", nx - 0.06, s * (half - 0.17), k["nose"] - 0.13, nx + 0.015, s * (half - 0.48), k["nose"] - 0.01)
                m.box("*blinker", nx - 0.08, s * (half - 0.11), k["nose"] - 0.13, nx - 0.01, s * (half - 0.17), k["nose"] - 0.02)
    m.box("soot" if burnt else "black", nx - 0.04, -half + 0.52, k["nose"] - 0.14, nx + 0.01, half - 0.52, k["nose"] - 0.02)
    ex = back + pushed
    rear_low = tz - 0.34 if not bed else belt - 0.3
    m.box(trim, ex - 0.05, -half + 0.12, low + 0.12, ex + 0.05, half - 0.12, low + 0.3)
    if not burnt:
        for s in (-1, 1):
            if not (pushed and s < 0):
                m.box("*taillight", ex - 0.012, s * (half - 0.15), rear_low, ex + 0.05, s * (half - 0.42), rear_low + 0.15)
                m.box("*blinker", ex - 0.01, s * (half - 0.42), rear_low, ex + 0.05, s * (half - 0.5), rear_low + 0.15)
        m.card("@street_Signs/fit", (nx + 0.056, 0, low + 0.21), (0, 1, 0), UP, 0.52, 0.115, uv(plate))
        m.card("@street_Signs/fit", (ex - (0.013 if not bed else 0.056), 0, rear_low + 0.06 if not bed else low + 0.21), (0, -1, 0), UP, 0.52, 0.115, uv(plate))
        m.cylinder("steel", (ex - 0.05, half - 0.4, low + 0.04), (1, 0, 0), 0.03, 0.25, sides=6)

    # the sides: door lines, handles, mirrors, a rubbing strip
    for s in (-1, 1):
        y = s * half
        for x in (px, cx - 0.12) + (() if bed else (rx + 0.32,)):
            m.box(trim, x - 0.008, y - s * 0.02, low + 0.2, x + 0.008, y + s * 0.004, belt - 0.12)
        m.box(trim, cx + 0.05, y - s * 0.02, low + 0.2, tx + 0.35, y + s * 0.012, low + 0.27)
        if not burnt:
            for x in (px + 0.16,) + (() if bed else (px - 0.72,)):
                m.box("*chrome", x - 0.08, y - s * 0.02, belt - 0.22, x + 0.08, y + s * 0.022, belt - 0.19)
            if not (s > 0 and hurt):
                m.block(body, cx - 0.22, y + s * 0.07, belt - 0.02, 0.1, 0.2, 0.13)

    # wheels in their arches
    for n, x in enumerate(k["axles"]):
        for s in (-1, 1):
            m.cylinder("soot" if burnt else "black", (x, s * (half - 0.3), r), (0, s, 0), r + 0.065, 0.306, sides=12, caps=(False, True))
            if burnt:
                m.cylinder("rust", (x, s * (half - 0.16), r * 0.72), (0, s, 0), r * 0.66, 0.17, sides=9)
            elif "wheel" in hurt and n == 0 and s > 0:
                _wheel(m, x + 0.05, y=s * (half + 0.02), r=r * 0.92, side=s, turn=26)
            else:
                _wheel(m, x, s * (half + 0.02), r, s, rim="rim" if seed % 2 else "silver")

    if "hood" in hurt:   # the bonnet stands open, an engine under it
        with m.at(cx - 0.04, 0, cz + 0.02, pitch=-52):
            m.box(body, 0, -half + 0.17, 0, hx - cx - crushed * 0.4, half - 0.17, 0.035)
        m.block("slate", (cx + hx) / 2 - 0.05, 0, cz - 0.08, 0.6, 0.7, 0.16)
        m.block("steel", (cx + hx) / 2, 0.12, cz + 0.04, 0.3, 0.32, 0.1, yaw=12)
        m.cylinder("black", ((cx + hx) / 2 - 0.05, -0.3, cz + 0.06), (0, 1, 0), 0.05, 0.6, sides=6)
    if stripe == "police":
        for s in (-1, 1):
            m.box("*police", hx - 0.25, s * (half - 0.02), low + 0.3, tx + 0.2, s * (half + 0.006), low + 0.4)
            m.card("@street_Signs/fit", ((cx + px) / 2 - 0.3, s * (half + 0.009), belt - 0.34), (-s, 0, 0), UP, 1.0, 0.25, uv("police"))
        m.box("dark", sx - 0.5, -0.55, roof, sx - 0.3, 0.55, roof + 0.04)
        m.box("*blue_lamp", sx - 0.52, 0.06, roof + 0.04, sx - 0.28, 0.55, roof + 0.15)
        m.box("*red_lamp", sx - 0.52, -0.55, roof + 0.04, sx - 0.28, -0.06, roof + 0.15)
    if stripe == "taxi":
        m.block("*headlight", sx - 0.45, 0, roof, 0.16, 0.42, 0.13)
        for s in (-1, 1):
            for n in range(12):
                m.box("black" if n % 2 else "white", cx - 0.1 - 0.16 * n, s * (half - 0.02), belt - 0.2, cx - 0.26 - 0.16 * n, s * (half + 0.007), belt - 0.12)


def car_trailer(m):
    """The pickup's trailer, loaded with crates of apples (they stand on it as models of their own); its hitch at x = 0."""
    m.beam("steel", (0.0, 0, 0.42), (-0.95, 0.42, 0.42), 0.07, 0.07)
    m.beam("steel", (0.0, 0, 0.42), (-0.95, -0.42, 0.42), 0.07, 0.07)
    m.cylinder("black", (-0.02, 0, 0.36), (0, 0, 1), 0.07, 0.13, sides=8)
    m.cylinder("steel", (-0.35, 0, 0.0), (0, 0, 1), 0.035, 0.5, sides=6)
    m.box("@village_Wood_Planks/1.2", -0.9, -0.88, 0.5, -3.7, 0.88, 0.58)
    for s in (-1, 1):
        m.box("*car_sky", -0.9, s * 0.88, 0.5, -3.7, s * 0.93, 0.98)
        for x in (-0.95, -2.3, -3.62):
            m.box("steel", x - 0.03, s * 0.93, 0.46, x + 0.03, s * 0.955, 1.0)
        m.cylinder("black", (-2.3, s * 0.72, 0.31), (0, s, 0), 0.36, 0.22, sides=12, caps=(True, True))
        _wheel(m, -2.3, s * 1.0, 0.31, s)
        m.box("*car_sky", -1.86, s * 0.76, 0.68, -2.74, s * 1.02, 0.71)
        m.box("*taillight", -3.76, s * 0.86, 0.6, -3.72, s * 0.62, 0.7)
    m.box("*car_sky", -0.86, -0.93, 0.5, -0.92, 0.93, 0.98)
    m.box("*car_sky", -3.68, -0.93, 0.5, -3.74, 0.93, 0.98)
    m.card("@street_Signs/fit", (-3.745, 0.0, 0.66), (0, -1, 0), UP, 0.52, 0.115, uv("plate_3"))


def van(m, paint="car_white", windows=False, hurt=(), seed=3, ambulance=False, police=False, plate="plate_2", rack=False):
    """A delivery van; windows: a minibus; ambulance, police: with their signs and lamps."""
    long, half, low, high = (6.1 if windows else 5.4), 1.0, 0.24, (2.62 if windows else 2.36)
    dice = random.Random(seed)
    front, back, belt = long / 2, -long / 2, 1.22
    crushed = 0.4 if "front" in hurt else 0.0
    body = "*" + paint

    def bent(points, much):
        return [(x + dice.uniform(-much, much), y + dice.uniform(-much, much) * 0.6, z + dice.uniform(-much, much) * 0.7) for x, y, z in points]

    cab = front - 1.75      # behind the front seats
    snout = [(front - crushed, s * (half - i), z) for s in (-1, 1) for i, z in ((0.2, low + 0.05), (0.1, low + 0.3), (0.14, 0.92))]
    cowl = _section(front - 0.78, half, low, belt)
    if crushed:
        snout = bent(snout, 0.13)
    m.hull(body, cowl + snout)
    m.hull(body, _section(cab, half, low, belt) + cowl)
    m.hull(body, [(x, s * w, z) for x in (cab, back + 0.04) for s in (-1, 1)
                  for w, z in ((half - 0.07, low), (half, low + 0.2), (half - 0.02, high - 0.24), (half - 0.16, high))])
    m.box(body, back, -half + 0.14, low + 0.12, back + 0.06, half - 0.14, high - 0.2)
    # the driver's cab: roof, pillars, glass, two seats
    sx = front - 1.4
    m.hull(body, [(x, s * w, z) for s in (-1, 1) for x, w, z in ((sx + 0.02, half - 0.2, high - 0.36), (cab, half - 0.04, high - 0.34), (sx - 0.18, half - 0.24, high - 0.14), (cab, half - 0.17, high - 0.02))])
    for s in (-1, 1):
        m.beam(body, (front - 0.82, s * (half - 0.08), belt - 0.03), (sx, s * (half - 0.2), high - 0.34), 0.06, 0.09, up=(1, 0, 0))
        if "sides" not in hurt:
            _pane(m, "#glass", [(front - 0.9, s * (half - 0.07), belt), (cab, s * (half - 0.05), belt), (cab, s * (half - 0.08), high - 0.36), (sx - 0.02, s * (half - 0.18), high - 0.36)], (0, s, 0.1))
        m.block("seat", cab + 0.16, s * 0.45, belt - 0.25, 0.14, 0.5, 0.68, pitch=-8)
        m.box("dark", front - 0.98, s * (half + 0.02), belt + 0.02, front - 0.88, s * (half + 0.2), belt + 0.3)
    if "screen" not in hurt:
        _pane(m, "#glass", [(front - 0.83, -half + 0.12, belt), (front - 0.83, half - 0.12, belt), (sx + 0.02, half - 0.24, high - 0.35), (sx + 0.02, -half + 0.24, high - 0.35)], (1, 0, 0.8))
    m.box("inside", front - 1.15, -half + 0.14, belt - 0.05, front - 0.84, half - 0.14, belt + 0.07, "b")
    if windows:
        width = (cab - back - 0.5) / 4
        for s in (-1, 1):
            for n in range(4):
                x0 = back + 0.28 + n * width
                m.box("*screen", x0, s * (half - 0.04), belt + 0.06, x0 + width - 0.1, s * (half + 0.004), high - 0.42)
        m.box("*screen", back - 0.004, -half + 0.3, belt + 0.06, back + 0.05, half - 0.3, high - 0.42)
        m.box("dark", cab - 0.02, half, low + 0.16, cab - 0.05, half + 0.006, high - 0.36)
        m.box("dark", cab - width, half, low + 0.16, cab - width - 0.03, half + 0.006, high - 0.36)
    else:
        for x in (cab - 0.02, cab - 1.15):
            for s in (-1, 1):
                m.box("dark", x, s * (half - 0.02), low + 0.2, x - 0.018, s * (half + 0.005), high - 0.42)
        m.box("dark", back - 0.004, -0.012, low + 0.2, back + 0.03, 0.012, high - 0.26)
        for s in (-1, 1):
            m.box("*screen", back - 0.004, s * 0.12, belt + 0.12, back + 0.04, s * 0.74, high - 0.5)
    # lamps, bumpers, plates, wheels
    nx = front - crushed
    m.box("dark", nx - 0.07, -half + 0.12, low + 0.08, nx + 0.05, half - 0.12, low + 0.3)
    m.box("black", nx - 0.06, -0.42, 0.62, nx + 0.012, 0.42, 0.84)
    for s in (-1, 1):
        if not (crushed and s < 0):
            m.box("*headlight", nx - 0.08, s * (half - 0.16), 0.62, nx + 0.015, s * (half - 0.46), 0.86)
        m.box("*taillight", back - 0.012, s * (half - 0.15), 0.86, back + 0.05, s * (half - 0.28), 1.22)
        m.box("dark", front - 0.75, s * (half - 0.02), low + 0.24, back + 0.1, s * (half + 0.012), low + 0.34)
    m.box("dark", back - 0.06, -half + 0.1, low + 0.06, back + 0.05, half - 0.1, low + 0.26)
    m.card("@street_Signs/fit", (nx + 0.056, 0, low + 0.19), (0, 1, 0), UP, 0.52, 0.115, uv(plate))
    m.card("@street_Signs/fit", (back - 0.064, 0, low + 0.16), (0, -1, 0), UP, 0.52, 0.115, uv(plate))
    for x in (front - 0.95, back + 1.05):
        for s in (-1, 1):
            m.cylinder("black", (x, s * (half - 0.3), 0.36), (0, s, 0), 0.43, 0.306, sides=12, caps=(False, True))
            _wheel(m, x, s * (half + 0.02), 0.36, s, width=0.23)
    if ambulance:
        for s in (-1, 1):
            m.box("*car_red", front - 0.9, s * (half - 0.02), 0.84, back + 0.06, s * (half + 0.005), 0.96)
            m.card("@street_Signs/fit", ((cab + back) / 2, s * (half + 0.012), 1.5), (-s, 0, 0), UP, 2.1, 0.8, uv("ambulance"))
        m.box("*blue_lamp", sx - 0.55, -0.62, high - 0.03, sx - 0.3, 0.62, high + 0.13)
    if police:
        for s in (-1, 1):
            m.box("*car_white", front - 0.9, s * (half - 0.02), 0.66, back + 0.06, s * (half + 0.005), 0.76)
            m.card("@street_Signs/fit", ((cab + back) / 2 + 0.2, s * (half + 0.012), 0.98), (-s, 0, 0), UP, 1.6, 0.4, uv("police"))
        m.box("*blue_lamp", sx - 0.55, 0.06, high - 0.03, sx - 0.3, 0.62, high + 0.13)
        m.box("*red_lamp", sx - 0.55, -0.62, high - 0.03, sx - 0.3, -0.06, high + 0.13)
    if rack:   # a roof rack with a ladder
        for x in (cab - 0.4, back + 0.6):
            m.box("steel", x - 0.03, -half + 0.2, high, x + 0.03, half - 0.2, high + 0.1)
        for y in (-0.2, 0.16):
            m.box("wood_light", back + 0.2, y - 0.03, high + 0.1, cab + 0.3, y + 0.03, high + 0.17)
        for n in range(7):
            m.box("wood_light", back + 0.45 + n * 0.45, -0.2, high + 0.115, back + 0.5 + n * 0.45, 0.16, high + 0.15)


def bus(m, paint="car_yellow"):
    """A city bus, 10.6 m long."""
    front, back, half, low, high = 5.3, -5.3, 1.25, 0.3, 2.95
    m.hull("*" + paint, [(x, s * w, z) for x in (front - 0.12, back + 0.05) for s in (-1, 1) for w, z in ((half - 0.05, low), (half, low + 0.25), (half, high - 0.28), (half - 0.22, high))]
           + [(x, s * (half - 0.16), z) for x in (front, back) for s in (-1, 1) for z in (low + 0.1, high - 0.4)])
    m.box("*car_white", front - 0.4, -half + 0.3, high, back + 0.8, half - 0.3, high + 0.12)
    for s in (-1, 1):
        for n in range(7):
            x = front - 1.75 - n * 1.22
            m.box("*screen", x, s * (half - 0.03), 1.3, x - 1.1, s * (half + 0.006), 2.35)
        m.box("*car_cherry", front - 0.2, s * (half - 0.03), 0.86, back + 0.1, s * (half + 0.007), 1.0)
        m.box("dark", front + 0.02, s * (half + 0.05), 1.55, front + 0.12, s * (half + 0.24), 2.1)
        m.box("*headlight", front - 0.1, s * (half - 0.22), 0.62, front + 0.02, s * (half - 0.6), 0.84)
        m.box("*taillight", back - 0.015, s * (half - 0.2), 0.8, back + 0.05, s * (half - 0.36), 1.25)
        for x in (3.0, -2.7):
            m.cylinder("black", (x, s * (half - 0.4), 0.48), (0, s, 0), 0.57, 0.407, sides=12, caps=(False, True))
            _wheel(m, x, s * (half + 0.02), 0.48, s, width=0.3)
    for x in (front - 0.55, -0.6):     # its doors
        m.box("dark", x + 0.55, -half + 0.03, 0.42, x - 0.55, -half - 0.012, 2.42)
        for a in (-0.5, 0.04):
            m.box("*screen", x + a, -half + 0.03, 0.62, x + a + 0.46, -half - 0.02, 2.32)
    m.box("*screen", front - 0.05, -half + 0.24, 1.18, front + 0.012, half - 0.24, 2.32)
    m.box("*screen", back - 0.012, -half + 0.3, 1.4, back + 0.05, half - 0.3, 2.3)
    m.box("black", front - 0.05, -0.62, 2.4, front + 0.02, 0.62, 2.66)
    m.box("blinker", front - 0.05, -0.5, 2.48, front + 0.026, 0.5, 2.58)
    m.box("dark", front - 0.1, -half + 0.18, low + 0.02, front + 0.07, half - 0.18, low + 0.26)
    m.box("dark", back - 0.07, -half + 0.18, low + 0.02, back + 0.1, half - 0.18, low + 0.26)


def box_truck(m, paint="car_green", box="car_white"):
    """A small lorry with a closed box, 6.9 m long."""
    front, half = 3.45, 1.1
    m.hull("*" + paint, [(x, s * (half - i), z) for s in (-1, 1) for x, i, z in (
        (front, 0.1, 0.5), (front, 0.06, 1.35), (front - 0.32, 0.12, 2.2), (front - 0.5, 0.16, 2.34), (front - 1.7, 0.04, 0.5), (front - 1.7, 0.04, 2.2), (front - 1.6, 0.16, 2.34))])
    m.hull("*screen", [(front + x, s * (half - i), z) for s in (-1, 1) for x, i, z in ((-0.045, 0.2, 1.42), (-0.30, 0.24, 2.1), (-0.01, 0.2, 1.42), (-0.27, 0.24, 2.1))])
    for s in (-1, 1):
        m.box("*screen", front - 0.55, s * (half - 0.1), 1.42, front - 1.4, s * (half - 0.025), 2.05)
        m.box("dark", front - 0.45, s * (half - 0.05), 0.62, front - 0.47, s * (half - 0.028), 1.4)
        m.box("dark", front - 0.2, s * half, 1.35, front - 0.1, s * (half + 0.16), 1.85)
        m.box("*headlight", front - 0.05, s * (half - 0.14), 0.72, front + 0.02, s * (half - 0.44), 0.94)
        for x, w in ((front - 0.95, 0.24), (-1.9, 0.42)):
            _wheel(m, x, s * (half - 0.02), 0.42, s, width=w)
        m.box("dark", 1.3, s * (half - 0.3), 0.55, -3.3, s * (half - 0.5), 0.72)
        m.box("dark", -0.3, s * (half - 0.05), 0.4, -1.3, s * (half - 0.02), 0.72)
    m.box("dark", front - 0.02, -half + 0.12, 0.34, front + 0.09, half - 0.12, 0.6)
    m.box("*" + box, 1.55, -half - 0.03, 0.74, -3.45, half + 0.03, 2.95)
    for x in (1.55, -3.45):
        for s in (-1, 1):
            m.box("steel", x - 0.03, s * (half - 0.03), 0.72, x + 0.03, s * (half + 0.05), 2.97)
    m.box("steel", 1.58, -half - 0.05, 2.93, -3.48, half + 0.05, 2.99)
    m.box("dark", -3.475, -0.015, 0.8, -3.45, 0.015, 2.9)
    for s in (-1, 1):
        m.box("steel", -3.49, s * 0.12, 0.9, -3.45, s * 0.15, 2.8)
        m.box("*taillight", -3.5, s * (half - 0.05), 0.52, -3.44, s * (half - 0.35), 0.66)
        m.card("@street_Signs/fit", (-0.95, s * (half + 0.036), 1.95), (-s, 0, 0), UP, 4.2, 0.79, uv("lorry"))


# ------------------------------------------------------------------------------------------------ which there are

CARS = [
    # name, kind, paint, what happened to it, number plate, seed
    ("Car_Sedan_Red", "sedan", "car_red", ("front", "screen"), "plate_1", 11),
    ("Car_Sedan_Blue", "sedan", "car_blue", ("rear", "sides"), "plate_2", 12),
    ("Car_Sedan_White", "sedan", "car_white", ("front", "hood", "sides"), "plate_3", 13),
    ("Car_Sedan_Grey", "sedan", "car_grey", (), "plate_4", 14),
    ("Car_Old_Beige", "old", "car_beige", ("front",), "plate_2", 15),
    ("Car_Old_Cherry", "old", "car_cherry", ("rear", "screen"), "plate_1", 16),
    ("Car_Old_Sky", "old", "car_sky", ("wheel",), "plate_3", 17),
    ("Car_Hatch_Green", "hatch", "car_mint", ("front", "sides"), "plate_4", 18),
    ("Car_Hatch_Orange", "hatch", "car_orange", ("rear",), "plate_1", 19),
    ("Car_Suv_Black", "suv", "car_black", ("front", "screen"), "plate_2", 20),
    ("Car_Suv_Green", "suv", "car_green", ("hood", "wheel"), "plate_4", 21),
]


def register():
    for name, kind, paint, hurt, plate, seed in CARS:
        recipe(name, car, kind=kind, paint=paint, hurt=hurt, plate=plate, seed=seed)
    recipe("Car_Taxi", car, kind="sedan", paint="car_yellow", hurt=("rear",), stripe="taxi", plate="plate_3", seed=22)
    recipe("Car_Burnt", car, kind="sedan", burnt=True, hurt=("front",), seed=23)
    recipe("Car_Police", car, kind="sedan", paint="car_white", stripe="police", plate="plate_2", seed=24)
    recipe("Car_Pickup", car, kind="suv", paint="car_sky", bed=True, hurt=("hood",), plate="plate_4", seed=25)
    recipe("Car_Trailer", car_trailer)
    recipe("Van_White", van, paint="car_white", hurt=("front",), seed=31, rack=True)
    recipe("Van_Grey", van, paint="car_grey", hurt=("screen", "sides"), seed=32, plate="plate_1")
    recipe("Van_Brown", van, paint="car_beige", seed=33, plate="plate_4")
    recipe("Van_Ambulance", van, ambulance=True, seed=34)
    recipe("Minibus_Yellow", van, paint="car_yellow", windows=True, hurt=("front",), seed=35, plate="plate_3")
    recipe("Minibus_Police", van, paint="police", windows=True, police=True, seed=36, plate="plate_2")
    recipe("Bus", bus)
    recipe("Truck_Box", box_truck)
