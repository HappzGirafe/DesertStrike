"""Makes the shop's 1.22.8 gun skins, painted on the weapons' own models. Each becomes a new .blend made from the
weapon's own (that file is never saved), which Tools/export_models.ps1 then exports like the Whiteout skins:

    blender -b Art/Blender/mp5.blend --factory-startup --python Tools/make_pattern_skins.py -- paisley Art/Blender/MP5_IndigoPaisley.blend
    blender -b Art/Blender/USP.blend --factory-startup --python Tools/make_pattern_skins.py -- inkriot Art/Blender/USP_InkRiot.blend
    blender -b Art/Blender/Glock18.blend --factory-startup --python Tools/make_pattern_skins.py -- contour Art/Blender/Glock18_DeepContour.blend
    blender -b Art/Blender/Glock18.blend --factory-startup --python Tools/make_pattern_skins.py -- synthwave Art/Blender/Glock18_Synthwave.blend
    (add --picture-copy <folder> to also write the pictures and the flat designs there, to look at)

The skins (the game's own designs):
  - Indigo Paisley (MP5, 350 Tokens): paisley teardrops, little flowers and dots in blues and white on deep indigo;
    a navy grip, a gunmetal barrel.
  - Ink Riot (USP, 400): a black-and-white street print. The slide is torn in two: the front white paper with
    "INK RIOT" in bold black ink, halftone dots and a barcode, the back black with "LOW STRIKE" in white. The frame
    and the grip are black with white print, and an "LS" stamp on the grip. Its muffler (1.22.10) says "SHHH".
  - Deep Contour (Glock-18, 300): a sea chart: the depths in bands of blue, contour lines in pale cyan (every fifth
    one bolder), a faint survey grid, little peak marks and a scale bar.
  - Synthwave (Glock-18, 450): a neon night: a striped sunset sun over dark mountains and a magenta grid on the
    slide, neon swirls and sparkles on the grip. The neon glows (a glow picture), and so do the sights.

How it paints: the painted parts' faces are laid flat on one picture, each face its own island at one size per
metre (make_whiteout_skins.py), and each pixel is turned back into its point on the gun, which takes its colour
from a flat design drawn with paint2d.py. A design is drawn as the side first person sees, the muzzle on the left:
the +X side of the MP5 and the USP, the -X side of the Glock (whose muzzle is at +Y). The top, bottom and end faces
carry it on as if folded round the edges from that side, and the far side shows it mirrored front to back, so its
text still reads the right way. The pictures are packed into the .blend (Art/Textures is left alone); exporting with
--copy-textures copies them next to the model and lists every part's look in parts.json.
"""
import math
import os
import sys

import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import make_usp_muffler as usp_muffler  # noqa: E402
import make_whiteout_skins as ws  # noqa: E402  (the islands: Island, pack, set_uvs, world_faces, packed_picture)
import paint2d as p2  # noqa: E402
import whiteout_marks as wm  # noqa: E402  (the skins' stroke font)

# The letters the Whiteout skins did not need, on the same 4 x 6 grid as whiteout_marks.FONT.
FONT = dict(wm.FONT)
FONT.update({
    "L": [[(0, 6), (0, 0), (4, 0)]],
    "S": [[(4, 5), (3, 6), (1, 6), (0, 5), (0, 4.1), (1, 3.1), (3, 2.9), (4, 1.9), (4, 1), (3, 0), (1, 0), (0, 1)]],
    "R": [[(0, 0), (0, 6), (3, 6), (4, 5), (4, 4), (3, 3), (0, 3)], [(2, 3), (4, 0)]],
    "K": [[(0, 0), (0, 6)], [(4, 6), (0, 2.2)], [(1.5, 3.6), (4, 0)]],
    "N": [[(0, 0), (0, 6), (4, 0), (4, 6)]],
})
WIDTH = dict(wm.WIDTH)


def rgb(colour):
    """'#RRGGBB' (or floats) -> floats 0..1: the values stored in the picture, which the game shows as they are."""
    return np.array(p2.hex_color(colour) if isinstance(colour, str) else colour, np.float32)


def ramp(stops, t):
    """Colours along t (an array, 0..1) through [(t, '#RRGGBB'), ...]."""
    at = np.array([s for s, _ in stops])
    colours = np.array([rgb(c) for _, c in stops])
    return np.stack([np.interp(t, at, colours[:, k]) for k in range(3)], axis=-1).astype(np.float32)


# ------------------------------------------------------------------------------------------------ the flat designs

class Design:
    """A flat design over a group of parts: a paint2d canvas (and, for a skin that glows, a second one for the glow)
    over the group's (u, v) range. u runs along the gun from the muzzle, v is up (world Z), both in the model's world
    units, and shapes are given in them. Every shape paints the glow canvas too: in its glow colour, else black (so a
    shape in front of a glowing one hides its glow)."""

    def __init__(self, u0, u1, v0, v1, mirror, ppu, base, glows):
        self.u0, self.u1, self.v0, self.v1, self.mirror, self.ppu = u0, u1, v0, v1, mirror, ppu
        width, height = int(math.ceil((u1 - u0) * ppu)) + 1, int(math.ceil((v1 - v0) * ppu)) + 1
        self.canvas = p2.Canvas(width, height, rgb(base))
        self.glow = p2.Canvas(width, height, (0.0, 0.0, 0.0)) if glows else None

    def px(self, points):
        P = np.asarray(points, np.float64).reshape(-1, 2)
        return np.stack([(P[:, 0] - self.u0) * self.ppu, (P[:, 1] - self.v0) * self.ppu], axis=1)

    def _both(self, draw, colour, glow):
        draw(self.canvas, rgb(colour))
        if self.glow is not None:
            draw(self.glow, rgb(glow) if glow is not None else np.zeros(3, np.float32))

    def fill(self, points, colour, alpha=1.0, glow=None):
        P = self.px(points)
        self._both(lambda c, col: c.fill(P, col, alpha), colour, glow)

    def stroke(self, points, width, colour, alpha=1.0, glow=None, closed=False):
        P = self.px(points)
        W = np.asarray(width, np.float64) * self.ppu
        self._both(lambda c, col: c.stroke(P, W, col, alpha, closed), colour, glow)

    def disc(self, u, v, radius, colour, alpha=1.0, glow=None):
        (x, y), = self.px([(u, v)])
        self._both(lambda c, col: c.disc((x, y), radius * self.ppu, col, alpha), colour, glow)

    def text(self, string, u, v, height, colour, stroke=1.0, alpha=1.0, glow=None):
        """Text centred on (u, v), `height` tall, in the skins' stroke font (round ends, like a marker)."""
        k = height / 6.0
        x = -(sum(WIDTH.get(c, 4.0) for c in string) + wm.GAP * (len(string) - 1)) / 2
        for char in string:
            for line in FONT[char]:
                self.stroke([(u + (x + px) * k, v + (py - 3) * k) for px, py in line], stroke * k, colour, alpha, glow)
            x += WIDTH.get(char, 4.0) + wm.GAP

    def window(self, u0, v0, u1, v1):
        (x0, y0), (x1, y1) = self.px([(u0, v0), (u1, v1)])
        return self.canvas.window(x0, y0, x1, y1)

    def grid(self, win=None):
        """The (u, v) of each pixel centre of the canvas, or of a window of it."""
        X, Y = p2.Canvas.grid(win or (0, 0, self.canvas.width, self.canvas.height))
        return self.u0 + X / self.ppu, self.v0 + Y / self.ppu

    def paint(self, coverage, colours, alpha=1.0, glow=None, win=None):
        """Per-pixel colours where `coverage` says, over a window (the whole canvas by default)."""
        win = win or (0, 0, self.canvas.width, self.canvas.height)
        self.canvas.blend_field(win, coverage, colours, alpha)
        if self.glow is not None:
            self.glow.blend_field(win, coverage, glow if glow is not None else np.zeros_like(colours), alpha)

    def sample(self, u, v, glow=False):
        """The design's colour at (u, v) arrays (bilinear between pixel centres)."""
        picture = (self.glow if glow else self.canvas).rgb
        h, w = picture.shape[:2]
        x = np.clip((u - self.u0) * self.ppu - 0.5, 0, w - 1.0001)
        y = np.clip((v - self.v0) * self.ppu - 0.5, 0, h - 1.0001)
        x0, y0 = np.floor(x).astype(np.int64), np.floor(y).astype(np.int64)
        fx, fy = (x - x0)[..., None], (y - y0)[..., None]
        low = picture[y0, x0] * (1 - fx) + picture[y0, x0 + 1] * fx
        high = picture[y0 + 1, x0] * (1 - fx) + picture[y0 + 1, x0 + 1] * fx
        return low * (1 - fy) + high * fy


class Fold:
    """Where a point of a part lands in its design (see the docstring at the top)."""

    def __init__(self, visible, along, objects):
        self.visible = visible   # +1: first person sees the +X side; -1: the -X side
        self.along = along       # +1: the muzzle is at -Y (u = y); -1: it is at +Y (u = -y)
        self.edge = {}           # each part's x on the seen side
        for obj in objects:
            xs = [(obj.matrix_world @ v.co).x for v in obj.data.vertices]
            self.edge[obj.name] = max(xs) if visible > 0 else min(xs)

    def uv(self, obj, normal, points, mirror):
        a = self.along * points[..., 1]
        z = points[..., 2]
        depth = self.visible * (self.edge[obj.name] - points[..., 0])   # how far in from the seen side
        k = int(np.argmax(np.abs(normal)))
        if k == 0:   # a side: the seen one as drawn, the far one mirrored front to back
            return (a, z) if normal[0] * self.visible > 0 else (mirror - a, z)
        if k == 2:   # the top or the bottom: folded over from the seen side
            return a, z + math.copysign(1.0, normal[2]) * depth
        return a + math.copysign(1.0, self.along * normal[1]) * depth, z   # an end, folded round from the side


def seen_outline(obj, fold, mirror):
    """The biggest face of the part on the seen side, as a (u, v) polygon."""
    best = None
    for _, normal, points in ws.world_faces(obj):
        if abs(normal[0]) >= max(abs(normal[1]), abs(normal[2])) and normal[0] * fold.visible > 0:
            P = np.array(points)
            u, v = fold.uv(obj, normal, P, mirror)
            poly = np.stack([u, v], axis=1)
            area = abs(0.5 * np.sum(poly[:, 0] * np.roll(poly[:, 1], -1) - np.roll(poly[:, 0], -1) * poly[:, 1]))
            if best is None or area > best[0]:
                best = (area, poly)
    return best[1]


# ------------------------------------------------------------------------------------------------ little shapes

def star(u, v, r, points=5, inner=0.45, turn=math.pi / 2):
    a = turn + np.arange(points * 2) * math.pi / points
    radius = np.where(np.arange(points * 2) % 2 == 0, r, r * inner)
    return np.stack([u + radius * np.cos(a), v + radius * np.sin(a)], axis=1)


def sparkle(u, v, r):
    """A four-pointed twinkle."""
    return star(u, v, r, 4, 0.2)


def inset(points, distance):
    """The polygon moved inwards by `distance`: each edge moved in, the corners where neighbouring edges meet."""
    P = np.asarray(points, float)
    area = 0.5 * np.sum(P[:, 0] * np.roll(P[:, 1], -1) - np.roll(P[:, 0], -1) * P[:, 1])
    sign = 1.0 if area > 0 else -1.0
    lines = []
    for k in range(len(P)):
        a, b = P[k], P[(k + 1) % len(P)]
        d = (b - a) / max(np.linalg.norm(b - a), 1e-12)
        lines.append((a + sign * np.array([-d[1], d[0]]) * distance, d))
    out = []
    for k in range(len(P)):
        (p, d1), (q, d2) = lines[k - 1], lines[k]
        cross = d1[0] * d2[1] - d1[1] * d2[0]
        if abs(cross) < 1e-9:
            out.append(q)
        else:
            out.append(p + d1 * (((q[0] - p[0]) * d2[1] - (q[1] - p[1]) * d2[0]) / cross))
    return np.array(out)


def splat(design, rng, u, v, r, colour):
    """An ink splat: a lumpy blob, drops round it and a few flicks."""
    design.disc(u, v, r, colour)
    for _ in range(4):
        a = rng.uniform(0, 2 * math.pi)
        design.disc(u + r * 0.55 * math.cos(a), v + r * 0.55 * math.sin(a), r * rng.uniform(0.5, 0.75), colour)
    for _ in range(int(rng.integers(6, 11))):
        a, far = rng.uniform(0, 2 * math.pi), r * rng.uniform(1.25, 2.4)
        design.disc(u + far * math.cos(a), v + far * math.sin(a), r * rng.uniform(0.07, 0.2), colour)
    for _ in range(int(rng.integers(2, 4))):
        a, length = rng.uniform(0, 2 * math.pi), r * rng.uniform(1.5, 2.3)
        design.stroke([(u, v), (u + 0.6 * length * math.cos(a), v + 0.6 * length * math.sin(a)),
                       (u + length * math.cos(a), v + length * math.sin(a))], [r * 0.7, r * 0.3, 0.0], colour)


# ------------------------------------------------------------------------------------------------ Indigo Paisley

CURL = 1.55   # how far a paisley's tail turns over (radians at its tip)


def curl(x, y):
    """Turns the upper part of a teardrop over to the right, the more the higher: a paisley's hooked tail."""
    phi = -CURL * np.clip(y, 0, None) ** 2.4
    return np.stack([x * np.cos(phi) - y * np.sin(phi), x * np.sin(phi) + y * np.cos(phi)], axis=1)


def drop(n=120):
    """A teardrop, its point up: half a unit wide at most, from y = -1 to 1 (before the curl)."""
    t = np.linspace(0, 2 * math.pi, n, endpoint=False)
    return 0.62 * np.sin(t) * np.sin(t / 2), np.cos(t)


PAISLEY_SCHEMES = [   # fill, outline, inner fill, inner detail, core, dots
    ("#2B4CC0", "#E9EFFF", "#7FA6FF", "#101849", "#3BC6C9", "#A8C4FF"),
    ("#4F86E8", "#F2F6FF", "#1B2C86", "#BCD3FF", "#FFFFFF", "#8DB6FF"),
    ("#36309A", "#D8E2FF", "#5E8CF0", "#E9EFFF", "#3BC6C9", "#7E9CF5"),
]


def paisley(design, u, v, size, angle, flip, scheme):
    fill, line, inner_fill, detail, core, dots = scheme
    c, s = math.cos(angle), math.sin(angle)

    def place(points):
        P = np.asarray(points, float) - (0.26, -0.17)   # about the middle of the curled drop
        x, y = P[:, 0] * flip * size, P[:, 1] * size
        return np.stack([u + x * c - y * s, v + x * s + y * c], axis=1)

    x, y = drop()
    outline = curl(x, y)
    # Dots round the outside of the round part and the start of the tail.
    ring = p2.offset_line(np.vstack([outline, outline[:1]]), 0.15)[:-1]   # outwards: the outline runs clockwise
    keep = y < 0.5
    for point in p2.resample(ring[keep], 0.17):
        design.disc(*place([point])[0], 0.042 * size, dots)
    design.fill(place(outline), fill)
    design.stroke(place(outline), 0.05 * size, line, closed=True)
    # The inner drop: the same curl, so its tail follows the outer one's.
    inner = curl(x * 0.6, -0.40 + (y + 0.40) * 0.66)
    design.fill(place(inner), inner_fill)
    design.stroke(place(inner), 0.03 * size, detail, closed=True)
    # Beads along the outer tail, and a little flower in the middle of the round part.
    for height, radius in ((0.64, 0.055), (0.77, 0.045), (0.88, 0.034)):
        design.disc(*place(curl(np.array([0.0]), np.array([height])))[0], radius * size, line)
    for k in range(6):
        design.fill(place(p2.petal((0.0, -0.42), k * math.pi / 3 + 0.3, 0.09, 0.23, 0.07)), detail)
    design.disc(*place([(0.0, -0.42)])[0], 0.085 * size, core)
    design.disc(*place([(0.0, -0.42)])[0], 0.035 * size, line)


def draw_paisley(designs, rng):
    body = designs["body"]
    U, V = body.grid()
    t = np.clip((V - 1.0) / 2.2, 0, 1)
    body.paint(np.ones(U.shape, np.float32), ramp([(0, "#141B50"), (1, "#22307E")], t))
    # Fine speckle, so the indigo is not flat.
    for _ in range(int((body.u1 - body.u0) * (body.v1 - body.v0) * 60)):
        body.disc(rng.uniform(body.u0, body.u1), rng.uniform(body.v0, body.v1), rng.uniform(0.004, 0.009), "#2E3E9C")
    su, sv = 0.6, 0.52
    cells = [(row, col) for row in range(int((body.v1 - body.v0) / sv) + 2) for col in range(int((body.u1 - body.u0) / su) + 2)]
    # Between the paisleys: tendrils and little five-petal flowers.
    for row, col in cells:
        u = body.u0 + (col + 0.5 * (row % 2) + 0.5) * su + rng.uniform(-0.05, 0.05)
        v = body.v0 + (row + 0.5) * sv + rng.uniform(-0.05, 0.05)
        a = rng.uniform(0, 2 * math.pi)
        body.stroke(p2.spiral((u + 0.05, v - 0.04), 0.012, 0.07, a, a + 3.4 * math.pi, 40), 0.008, "#4A68D6")
        flower = (u - 0.04, v + 0.05)
        for k in range(5):
            body.fill(p2.petal(flower, a + k * 2 * math.pi / 5, 0.012, 0.062, 0.022), "#93B4FF")
        body.disc(*flower, 0.014, "#FFFFFF")
        for k in range(3):
            body.disc(u + 0.09 + 0.03 * k, v - 0.08 + 0.02 * k, 0.009, "#7896F0")
    order = rng.permutation(len(cells))
    for index in order:
        row, col = cells[index]
        u = body.u0 + (col + 0.5 * (row % 2)) * su + rng.uniform(-0.06, 0.06)
        v = body.v0 + row * sv + rng.uniform(-0.05, 0.05)
        flip = 1.0 if row % 2 == 0 else -1.0
        paisley(body, u, v, rng.uniform(0.24, 0.29), rng.uniform(-0.45, 0.45), flip,
                PAISLEY_SCHEMES[int(rng.integers(len(PAISLEY_SCHEMES)))])


# ------------------------------------------------------------------------------------------------ Ink Riot

PAPER, INK = "#F1F0EA", "#121214"


def barcode(design, u0, u1, v0, v1, colour, rng):
    widths = []
    while sum(widths) < 60:
        widths += [int(rng.choice([1, 1, 2, 3])), int(rng.choice([1, 1, 2]))]
    widths[0] = 2
    unit = (u1 - u0) / sum(widths[:len(widths) - (len(widths) % 2 == 0)])
    x = 0
    for k, w in enumerate(widths):
        if k % 2 == 0 and (x + w) * unit <= (u1 - u0) + 1e-9:
            design.fill([(u0 + x * unit, v0), (u0 + (x + w) * unit, v0), (u0 + (x + w) * unit, v1), (u0 + x * unit, v1)], colour)
        x += w


def draw_ink_riot(designs, rng):
    # The slide: torn in two, white paper at the front, black at the back.
    slide = designs["slide"]

    def split(v):
        return 0.42 + 0.14 * (v - 3.26)

    jag = []
    v = slide.v0 - 0.1
    while v < slide.v1 + 0.1:
        jag.append((split(v) + rng.uniform(-0.04, 0.04), v))
        v += rng.uniform(0.025, 0.05)
    slide.fill([(slide.u0 - 0.1, slide.v0 - 0.1)] + jag + [(slide.u0 - 0.1, slide.v1 + 0.1)], PAPER)
    # Halftone dots along the slide's lower edge, growing towards it: black on the paper, white on the black.
    step = 0.05
    for row, v in enumerate(np.arange(slide.v0, 3.12, step * 0.87)):
        for u in np.arange(slide.u0 + (row % 2) * step / 2, slide.u1, step):
            r = 0.024 * min(1.0, max(0.0, (3.10 - v) / 0.22)) ** 0.8
            if r > 0.002 and u < split(v) - 0.05:
                slide.disc(u, v, r, INK)
            elif r > 0.002 and u > split(v) + 0.05:
                slide.disc(u, v, r * 0.8, PAPER)
    # The big print, a little out of register.
    slide.text("INK RIOT", -1.22, 3.265, 0.32, "#9C9C9C", stroke=1.35)
    slide.text("INK RIOT", -1.25, 3.285, 0.32, INK, stroke=1.35)
    slide.text("LS-45", -2.42, 3.565, 0.075, INK, stroke=1.1)
    barcode(slide, -0.62, -0.12, 3.52, 3.615, INK, np.random.default_rng(45))
    for u, v, r in ((-2.72, 3.0, 0.045), (-0.05, 3.2, 0.03), (-1.9, 3.62, 0.022)):
        splat(slide, rng, u, v, r, INK)
    # The black back: white print.
    slide.text("LOW STRIKE", 1.56, 3.42, 0.13, PAPER, stroke=1.15)
    slide.stroke([(0.98, 3.24), (1.3, 3.255), (1.75, 3.262), (2.14, 3.25)], [0.0, 0.05, 0.045, 0.0], PAPER)
    slide.fill(star(1.08, 3.07, 0.05), PAPER)
    slide.fill(star(2.0, 3.58, 0.035), PAPER)
    for u, v, r in ((0.85, 3.55, 0.028), (1.9, 2.98, 0.022)):
        splat(slide, rng, u, v, r, PAPER)
    for k in range(7):   # the rear serrations, picked out in white
        u = 2.3 + k * 0.055
        slide.stroke([(u - 0.05, 2.98), (u + 0.05, 3.54)], 0.022, PAPER)
    # The top: two grey stripes along it.
    for v in (3.9, 4.02):
        slide.stroke([(slide.u0, v), (slide.u1, v)], 0.035, "#8C8C8C")

    # The frame: black, a white pinstripe and small print.
    frame = designs["frame"]
    frame.stroke([(-2.8, 2.585), (2.75, 2.585)], 0.012, PAPER)
    frame.text("LOW STRIKE - INK RIOT - LS-45", -1.1, 2.715, 0.07, PAPER, stroke=1.0)

    # The grip: black, white halftone from the heel, an "LS" stamp, splats.
    grip = designs["grip"]
    step = 0.07
    for row, v in enumerate(np.arange(grip.v0, grip.v1, step * 0.87)):
        for u in np.arange(grip.u0 + (row % 2) * step / 2, grip.u1, step):
            r = 0.032 * max(0.0, 1.0 - math.hypot(u - 2.9, v - 0.1) / 1.7)
            if r > 0.003:
                grip.disc(u, v, r, PAPER)
    grip.stroke(p2.ellipse((1.78, 1.42), 0.36, 0.36, 0, 64), 0.04, PAPER, closed=True)
    grip.stroke(p2.ellipse((1.78, 1.42), 0.29, 0.29, 0, 64), 0.012, PAPER, closed=True)
    grip.text("LS", 1.78, 1.42, 0.28, PAPER, stroke=1.3)
    for u, v, r in ((1.2, 2.3, 0.04), (2.5, 2.2, 0.025), (1.25, 0.55, 0.03)):
        splat(grip, rng, u, v, r, PAPER)


def draw_ink_muffler(tube, rng):
    """One side of the muffler, unrolled (v = 0 is its middle): paper torn off black at both ends, "SHHH" in the middle."""
    step = 0.05
    for row, v in enumerate(np.arange(tube.v0, -0.12, step * 0.87)):   # halftone along the lower edge, as on the slide
        for u in np.arange(tube.u0 + (row % 2) * step / 2, tube.u1, step):
            r = 0.024 * min(1.0, max(0.0, (-0.14 - v) / 0.22)) ** 0.8
            if r > 0.002:
                tube.disc(u, v, r, INK)
    for end, inwards, width in ((tube.u0, 1, 0.42), (tube.u1, -1, 0.34)):
        jag, v = [], tube.v0 - 0.1
        while v < tube.v1 + 0.1:
            jag.append((end + inwards * (width + 0.16 * v + rng.uniform(-0.04, 0.04)), v))
            v += rng.uniform(0.025, 0.05)
        tube.fill([(end - inwards * 0.1, tube.v0 - 0.1)] + jag + [(end - inwards * 0.1, tube.v1 + 0.1)], INK)
    middle = (tube.u0 + tube.u1) / 2
    tube.text("SHHH", middle + 0.03, -0.02, 0.36, "#9C9C9C", stroke=1.35)
    tube.text("SHHH", middle, 0.0, 0.36, INK, stroke=1.35)
    tube.text("LS-45", tube.u0 + 1.02, 0.27, 0.075, INK, stroke=1.1)
    barcode(tube, tube.u1 - 0.95, tube.u1 - 0.55, 0.22, 0.315, INK, np.random.default_rng(46))
    for u, v, r in ((tube.u0 + 0.75, -0.02, 0.04), (tube.u1 - 0.7, -0.1, 0.03)):
        splat(tube, rng, u, v, r, INK)
    for u, v, r in ((tube.u0 + 0.16, 0.12, 0.028), (tube.u1 - 0.13, -0.05, 0.024)):
        splat(tube, rng, u, v, r, PAPER)
    for v in (tube.v0, tube.v1):                 # black along the top and the bottom, where the two sides meet
        tube.stroke([(tube.u0 - 0.1, v), (tube.u1 + 0.1, v)], 0.09, INK)


# ------------------------------------------------------------------------------------------------ Deep Contour

HILLS = [   # (u, v, height, spread): the sea floor's rises and hollows
    (-2.6, 4.6, 0.9, 0.5), (-0.6, 4.35, -0.75, 0.55), (1.3, 4.9, 0.65, 0.45), (3.0, 4.3, -0.55, 0.45),
    (1.6, 2.4, 0.9, 0.55), (2.8, 1.2, -0.7, 0.5), (0.5, 3.35, 0.45, 0.38), (-1.5, 5.85, 0.6, 0.5),
    (1.9, 5.95, -0.5, 0.5), (-3.9, 3.3, -0.5, 0.6), (0.2, 1.3, 0.5, 0.6),
]
DEPTHS = [(0.0, "#0A1838"), (0.18, "#0F2A5E"), (0.36, "#143D80"), (0.54, "#1B55A3"), (0.7, "#2470C2"),
          (0.84, "#318CD8"), (1.0, "#56B2EB")]


def sea_floor(U, V):
    f = 0.18 * np.sin(0.8 * U + 0.5 * V + 0.7) + 0.12 * np.sin(1.9 * V - 0.7 * U + 2.1) + 0.05 * np.sin(3.1 * U + 2.3 * V)
    for u, v, height, spread in HILLS:
        f = f + height * np.exp(-((U - u) ** 2 + (V - v) ** 2) / (2 * spread * spread))
    return f


def draw_contour(designs, rng):
    body = designs["body"]
    U, V = body.grid()
    F = sea_floor(U, V)
    dv, du = np.gradient(F, 1.0 / body.ppu)
    slope = np.hypot(du, dv)
    step = float(np.median(slope)) * 0.15      # contour lines about 0.15 apart where the floor is typical
    level = F / step
    lo, hi = np.percentile(level, 2), np.percentile(level, 98)
    band = np.clip((np.floor(level) - lo) / max(1.0, hi - lo), 0, 1)
    body.paint(np.ones(U.shape, np.float32), ramp(DEPTHS, band))
    # The survey grid, faint.
    for along in (U, V):
        d = np.abs(along / 0.5 - np.round(along / 0.5)) * 0.5 * body.ppu
        body.paint(np.clip(0.007 * body.ppu / 2 - d + 0.5, 0, 1), np.ones(U.shape + (3,), np.float32), alpha=0.08)
    # The contour lines: every fifth one bolder and brighter.
    nearest = np.round(level)
    far = np.abs(level - nearest) * step / np.maximum(slope, 1e-6) * body.ppu   # pixels to the line
    bold = (nearest.astype(np.int64) % 5) == 0
    width = np.where(bold, 0.032, 0.015) * body.ppu
    cover = np.clip(width / 2 - far + 0.5, 0, 1) * np.where(bold, 0.95, 0.6)
    colours = np.where(bold[..., None], rgb("#E6FAFF"), rgb("#9EDFFF"))
    body.paint(cover.astype(np.float32), colours)
    # Peak and hollow marks where the floor turns.
    for u, v, height, _ in HILLS:
        win = body.window(u - 0.3, v - 0.3, u + 0.3, v + 0.3)
        if win is None:
            continue
        Uw, Vw = body.grid(win)
        Fw = sea_floor(Uw, Vw)
        k = np.argmax(Fw) if height > 0 else np.argmin(Fw)
        pu, pv = float(Uw.flat[k]), float(Vw.flat[k])
        if height > 0:
            body.stroke([(pu - 0.045, pv - 0.03), (pu, pv + 0.05), (pu + 0.045, pv - 0.03)], 0.012, "#E6FAFF", closed=True)
        else:
            body.stroke(p2.ellipse((pu, pv), 0.035, 0.035, 0, 24), 0.012, "#E6FAFF", closed=True)
            body.disc(pu, pv, 0.01, "#E6FAFF")
    # A scale bar on the slide, at the back.
    for k in range(4):
        u = 2.05 + k * 0.18
        body.fill([(u, 4.02), (u + 0.18, 4.02), (u + 0.18, 4.06), (u, 4.06)], "#E6FAFF" if k % 2 == 0 else "#0A1838")
    body.stroke([(2.05, 4.02), (2.77, 4.02), (2.77, 4.06), (2.05, 4.06)], 0.006, "#E6FAFF", closed=True)
    for k in range(5):
        body.stroke([(2.05 + k * 0.18, 4.06), (2.05 + k * 0.18, 4.1)], 0.006, "#E6FAFF")


# ------------------------------------------------------------------------------------------------ Synthwave

PINK, VIOLET, CYAN, GOLD = "#FF3CC8", "#9B5CFF", "#2EE6FF", "#FFE45C"
HORIZON = 4.5


def glow_of(colour, strength=1.0):
    return rgb(colour) * strength


def draw_synthwave(designs, rng):
    slide, grip = designs["slide"], designs["grip"]
    # The sky and the ground.
    U, V = slide.grid()
    sky = ramp([(0, "#7A1F86"), (0.35, "#3B1470"), (1, "#1E0F4A")], np.clip((V - HORIZON) / 0.9, 0, 1))
    ground = ramp([(0, "#3A1166"), (1, "#22093F")], np.clip((HORIZON - V) / 0.6, 0, 1))
    slide.paint(np.ones(U.shape, np.float32), np.where((V >= HORIZON)[..., None], sky, ground))
    # The sun: a gold-to-pink half disc, cut by widening stripes towards the horizon.
    cu, radius = 0.9, 0.46
    win = slide.window(cu - radius - 0.02, HORIZON - 0.02, cu + radius + 0.02, HORIZON + radius + 0.02)
    Uw, Vw = slide.grid(win)
    px = slide.ppu
    cover = np.clip((radius - np.hypot(Uw - cu, Vw - HORIZON)) * px + 0.5, 0, 1) * np.clip((Vw - HORIZON) * px + 0.5, 0, 1)
    for centre, half in ((0.035, 0.018), (0.1, 0.014), (0.165, 0.011), (0.23, 0.008), (0.29, 0.005)):
        cover *= np.clip((np.abs(Vw - HORIZON - centre) - half) * px + 0.5, 0, 1)
    sun = ramp([(0, "#FF2F8E"), (0.45, "#FF8A3D"), (1, GOLD)], np.clip((Vw - HORIZON) / radius, 0, 1))
    slide.paint(cover.astype(np.float32), sun, glow=sun * 0.85, win=win)
    # Mountains in front of it, with neon ridges.
    for peaks, colour in (([(-1.3, 0), (-0.95, 0.2), (-0.7, 0.12), (-0.35, 0.32), (0.0, 0.16), (0.3, 0.24), (0.62, 0)], CYAN),
                          ([(1.45, 0), (1.75, 0.27), (2.0, 0.14), (2.35, 0.36), (2.7, 0.18), (3.0, 0.25), (3.35, 0)], VIOLET)):
        ridge = [(u, HORIZON + h) for u, h in peaks]
        slide.fill(ridge + [(peaks[-1][0], HORIZON - 0.01), (peaks[0][0], HORIZON - 0.01)], "#2B0D52")
        slide.stroke(ridge, 0.014, colour, glow=glow_of(colour))
    # The grid floor, fading out towards the muzzle.
    depth = [HORIZON - 0.6 * (k / 7) ** 1.8 for k in range(1, 9)]
    for v in depth:
        slide.stroke([(-1.6, v), (slide.u1, v)], 0.012, PINK, glow=glow_of(PINK))
    for k in range(-14, 15):
        top, bottom = (cu + k * 0.11, HORIZON), (cu + k * 0.9, HORIZON - 0.6)
        slide.stroke([top, bottom], 0.011, PINK, glow=glow_of(PINK))
    slide.stroke([(-1.6, HORIZON), (slide.u1, HORIZON)], 0.016, CYAN, glow=glow_of(CYAN))
    fade = np.clip((U + 1.6) / 0.7, 0, 1)
    under = (V < HORIZON - 0.005) & (U < -0.9)
    slide.paint(((1 - fade) * under).astype(np.float32), ground, glow=np.zeros(U.shape + (3,), np.float32))
    # Neon swirls along the front of the slide.
    for k, (colour, width) in enumerate(((PINK, 0.026), (VIOLET, 0.02), (CYAN, 0.022), (PINK, 0.014))):
        us = np.linspace(slide.u0 - 0.1, -1.15, 120)
        env = np.sin(np.clip((us - slide.u0) / (-1.15 - slide.u0), 0, 1) * math.pi)
        vs = 4.52 + 0.08 * (k - 1.5) + 0.3 * env * np.sin(2.7 * us + 1.1 * k)
        widths = width * (0.35 + 0.65 * env)
        slide.stroke(np.stack([us, vs], 1), widths, colour, glow=glow_of(colour))
    for _ in range(3):
        cx, cv = rng.uniform(-3.2, -1.5), rng.uniform(4.0, 5.0)
        a = rng.uniform(0, 2 * math.pi)
        slide.stroke(p2.spiral((cx, cv), 0.01, 0.12, a, a + 3.2 * math.pi, 48), 0.012, CYAN, glow=glow_of(CYAN))
    # Stars in the sky (and on the top of the slide).
    for _ in range(26):
        u, v = rng.uniform(slide.u0, slide.u1), rng.uniform(HORIZON + 0.25, slide.v1)
        if math.hypot(u - cu, v - HORIZON) > radius + 0.06:
            slide.fill(sparkle(u, v, rng.uniform(0.025, 0.05)), "#FFFFFF", glow=glow_of(CYAN, 0.9))
    for _ in range(40):
        u, v = rng.uniform(slide.u0, slide.u1), rng.uniform(HORIZON + 0.2, slide.v1)
        if math.hypot(u - cu, v - HORIZON) > radius + 0.04:
            slide.disc(u, v, rng.uniform(0.005, 0.01), "#FFFFFF", glow=glow_of("#FFFFFF", 0.7))

    # The grip: deep violet, a neon palm over a neon horizon, framed in cyan, with sparkles.
    U, V = grip.grid()
    grip.paint(np.ones(U.shape, np.float32), ramp([(0, "#1B0B3D"), (1, "#2E1260")], np.clip((V - 0.7) / 3.2, 0, 1)))
    outline = np.asarray(designs["grip outline"])
    centre = outline.mean(axis=0)
    axes = np.linalg.svd(outline - centre)[2]
    up = axes[0] if axes[0][1] > 0 else -axes[0]          # along the grip, upwards
    right = np.array([up[1], -up[0]])                     # across it, towards the back
    length = np.ptp((outline - centre) @ up)
    breadth = np.ptp((outline - centre) @ right)
    # The horizon near the foot of the panel, and its reflection in shorter and shorter lines.
    ground = centre - up * 0.3 * length
    base = ground + right * 0.08 * breadth
    for k, half in enumerate((0.3, 0.22, 0.15, 0.08)):   # level, whatever the grip's lean
        middle = base - np.array([0.0, 0.07 * k])
        colour = CYAN if k == 0 else PINK
        grip.stroke([middle - (half * breadth, 0.0), middle + (half * breadth, 0.0)], 0.016 if k == 0 else 0.012,
                    colour, glow=glow_of(colour))
    # The palm: an outlined trunk leaning back, and drooping fronds.
    crown = centre + up * 0.24 * length - right * 0.06 * breadth
    trunk = p2.quadratic(base, (base + crown) / 2 + right * 0.1 * breadth, crown, 28)
    grip.stroke(trunk, np.linspace(0.095, 0.06, len(trunk)), CYAN, glow=glow_of(CYAN))
    grip.stroke(trunk, np.linspace(0.06, 0.03, len(trunk)), "#1F0B40")
    for degrees, reach in ((-128, 0.5), (-88, 0.62), (-48, 0.55), (-12, 0.42), (26, 0.5), (66, 0.64), (106, 0.55), (140, 0.4)):
        a = math.radians(degrees)
        tip = crown + (up * math.cos(a) + right * math.sin(a)) * reach
        frond = p2.leaf(crown, tip, 0.075, 0.2 * math.copysign(1.0, degrees))
        grip.fill(frond, "#2A0F55")
        grip.stroke(frond, 0.014, PINK, glow=glow_of(PINK), closed=True)
    for corner, colour in ((centre + up * 0.4 * length + right * 0.28 * breadth, VIOLET),
                           (centre - up * 0.42 * length - right * 0.3 * breadth, CYAN)):
        a = rng.uniform(0, 2 * math.pi)
        grip.stroke(p2.spiral(corner, 0.01, 0.13, a, a + 3.0 * math.pi, 60), 0.014, colour, glow=glow_of(colour))
    for _ in range(18):
        u, v = rng.uniform(grip.u0, grip.u1), rng.uniform(grip.v0, grip.v1)
        grip.fill(sparkle(u, v, rng.uniform(0.03, 0.06)), "#FFFFFF", glow=glow_of(CYAN, 0.9))
    grip.stroke(inset(outline, 0.07), 0.022, CYAN, glow=glow_of(CYAN), closed=True)


# ------------------------------------------------------------------------------------------------ the skins

SPECS = {
    "paisley": {   # the MP5: the body, handguard, stock and magazine painted; navy grip, gunmetal barrel
        "weapon": "mp5", "picture": "MP5_IndigoPaisley", "out": "MP5_IndigoPaisley.blend",
        "visible": 1, "along": 1, "size": (2048, 2048), "bleed": 6, "base": "#1B2466",
        "roughness": 0.32, "metallic": 0.0, "glow": None, "draw": draw_paisley,
        "groups": {"body": ["Cube.006", "Cube.003", "Cube.005", "Cube.004", "Cube.007"]},
        "plain": {"Cube.008": ("#151B3D", 0.45, 0.0), "Cube.001": ("#2B2D31", 0.3, 0.5), "Cube.002": ("#111318", 0.4, 0.0),
                  "Cube.009": ("#111318", 0.4, 0.0), "Cube.010": ("#111318", 0.4, 0.0), "Cube.011": ("#111318", 0.4, 0.0)},
    },
    "inkriot": {   # the USP: the slide, frame and grip painted; black trigger guard and front sight, white rear sight
        "weapon": "usp", "picture": "USP_InkRiot", "out": "USP_InkRiot.blend",
        "visible": 1, "along": 1, "size": (2048, 2048), "bleed": 6, "base": INK,
        "roughness": 0.4, "metallic": 0.0, "glow": None, "draw": draw_ink_riot,
        "groups": {"slide": ["Cube.002"], "frame": ["Cube.003"], "grip": ["Cube.006"]},
        "plain": {"Cube.001": (INK, 0.4, 0.0), "Cube.008": (INK, 0.4, 0.0), "Cube.004": (INK, 0.4, 0.0),
                  "Cube.005": (PAPER, 0.4, 0.0)},
        "muffler": (PAPER, draw_ink_muffler, (INK, 0.4, 0.0)),   # the tube's ground and drawing, and its ends
    },
    "contour": {   # the Glock: the slide and the frame painted; navy trigger guard, black sights
        "weapon": "glock", "picture": "Glock18_DeepContour", "out": "Glock18_DeepContour.blend",
        "visible": -1, "along": -1, "size": (2048, 2048), "bleed": 6, "base": "#143D80",
        "roughness": 0.3, "metallic": 0.0, "glow": None, "draw": draw_contour,
        "groups": {"body": ["Cube.001", "Cube.008", "Cube.005"]},
        "plain": {"Cube.002": ("#0E1A33", 0.4, 0.0), "Cube.004": ("#0E1A33", 0.4, 0.0), "Cube.006": ("#0B0F18", 0.4, 0.0),
                  "Cube.007": ("#0B0F18", 0.4, 0.0)},
    },
    "synthwave": {   # the Glock: the slide and the frame painted, the neon glowing; dark violet trigger guard, glowing sights
        "weapon": "glock", "picture": "Glock18_Synthwave", "out": "Glock18_Synthwave.blend",
        "visible": -1, "along": -1, "size": (2048, 2048), "bleed": 6, "base": "#1B0B3D",
        "roughness": 0.28, "metallic": 0.0, "glow": "#B3B3B3", "draw": draw_synthwave,
        "groups": {"slide": ["Cube.001", "Cube.008"], "grip": ["Cube.005"]},
        "plain": {"Cube.002": ("#1A0C33", 0.35, 0.0), "Cube.004": ("#1A0C33", 0.35, 0.0),
                  "Cube.006": (CYAN, 0.35, 0.0, 0.8), "Cube.007": (CYAN, 0.35, 0.0, 0.8)},
    },
}


def material(name, colour="#808080", roughness=0.5, metallic=0.0, emission=0.0, image=None, glow_image=None, glow=None):
    """A Principled material: the picture as its base colour (else a plain colour); a glow picture times the `glow`
    colour as its emission (Tools/blender_looks.py reads that colour as the part's "emission"), else the colour
    itself glowing by `emission`."""
    mat = bpy.data.materials.new(name)
    if mat.node_tree is None:   # Blender before 5 (since 5.0 every material has its node tree)
        mat.use_nodes = True
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    if image is not None:
        texture = nodes.new("ShaderNodeTexImage")
        texture.image = image
        texture.interpolation = "Linear"
        texture.location = (bsdf.location.x - 360, bsdf.location.y + 100)
        links.new(texture.outputs["Color"], bsdf.inputs["Base Color"])
    else:
        bsdf.inputs["Base Color"].default_value = ws.linear(colour)
    if glow_image is not None:
        texture = nodes.new("ShaderNodeTexImage")
        texture.image = glow_image
        texture.location = (bsdf.location.x - 620, bsdf.location.y - 300)
        mix = nodes.new("ShaderNodeMix")
        mix.data_type, mix.blend_type = "RGBA", "MULTIPLY"
        mix.location = (bsdf.location.x - 300, bsdf.location.y - 300)
        mix.inputs["Factor"].default_value = 1.0
        a = next(i for i in mix.inputs if i.type == "RGBA" and i.name == "A")
        b = next(i for i in mix.inputs if i.type == "RGBA" and i.name == "B")
        b.default_value = ws.linear(glow)
        links.new(texture.outputs["Color"], a)
        links.new(next(o for o in mix.outputs if o.type == "RGBA"), bsdf.inputs["Emission Color"])
        bsdf.inputs["Emission Strength"].default_value = 1.0
    elif emission > 0:
        bsdf.inputs["Emission Color"].default_value = ws.linear(colour)
        bsdf.inputs["Emission Strength"].default_value = emission
    mat.diffuse_color = ws.linear(colour if image is None else "#909090")   # the viewport's solid view
    mat.roughness, mat.metallic = roughness, metallic
    return mat


def to_bytes(picture):
    """Floats 0..1, rows from the bottom -> 8-bit rows, top row first (as PNG stores them)."""
    return np.clip(np.round(picture * 255.0), 0, 255).astype(np.uint8)[::-1]


def add_muffler(spec, folder, copy_dir):
    """The USP's muffler (USP_Muffler.blend), its tube with a picture of its own: one side's design, on the far side
    turned front to back like the slide's, so its text reads the right way there too."""
    base, draw, ends = spec["muffler"]
    parts = usp_muffler.add_to(folder)
    tube, size = parts[usp_muffler.TUBE], 1024
    half = math.pi / 2 * usp_muffler.RADIUS
    design = Design(usp_muffler.TUBE_FRONT, usp_muffler.TUBE_BACK, -half, half, 0.0, size / (4 * half) * 1.3, base, False)
    draw(design, np.random.default_rng(20261228))
    along, near, up, _ = usp_muffler.picture_grid(size, size)
    u = np.where(near, along, usp_muffler.TUBE_FRONT + usp_muffler.TUBE_BACK - along)
    image = ws.packed_picture(spec["picture"] + "_Muffler", to_bytes(design.sample(u, up)), copy_dir)
    usp_muffler.own_picture(tube)
    looks = {usp_muffler.TUBE: material(spec["picture"] + " Muffler", roughness=spec["roughness"], metallic=spec["metallic"], image=image),
             usp_muffler.CAP: material(spec["picture"] + " Muffler Cap", *ends)}
    for name, look in looks.items():
        parts[name].data.materials.clear()
        parts[name].data.materials.append(look)


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    key, out = args[0].lower(), os.path.abspath(args[1])
    copy_dir = os.path.abspath(args[args.index("--picture-copy") + 1]) if "--picture-copy" in args else None
    spec = SPECS[key]
    source = os.path.abspath(bpy.data.filepath)
    if os.path.basename(out) != spec["out"] or os.path.normcase(out) == os.path.normcase(source):
        raise SystemExit(f"The output must be a new {spec['out']}, not the weapon's own file")

    meshes = {obj.name: obj for obj in bpy.data.objects if obj.type == "MESH"}
    group_of = {name: group for group, names in spec["groups"].items() for name in names}
    if set(meshes) != set(group_of) | set(spec["plain"]) or set(group_of) & set(spec["plain"]):
        raise SystemExit(f"The parts are not the expected ones: {sorted(meshes)}")
    for obj in meshes.values():
        if obj.data.users > 1:
            obj.data = obj.data.copy()   # one part's look must not change another's
        if not obj.data.uv_layers:
            obj.data.uv_layers.new(name="UVMap")

    # The painted parts' faces, laid out on the picture.
    painted = [meshes[name] for name in group_of]
    islands = [ws.Island(obj, *face) for obj in painted for face in ws.world_faces(obj)]
    width, height = spec["size"]
    scale = ws.pack(islands, width, height, spec["bleed"])
    ws.set_uvs(islands, scale, spec["bleed"], width, height)

    # Each group's design, over its range (folded faces included), a little finer than the picture.
    fold = Fold(spec["visible"], spec["along"], painted)
    designs = {}
    for group, names in spec["groups"].items():
        points = np.array([p for name in names for _, _, pts in ws.world_faces(meshes[name]) for p in pts])
        along = spec["along"] * points[:, 1]
        reach = max(np.ptp(points[:, 0]), 0.0) + 0.08
        designs[group] = Design(along.min() - reach, along.max() + reach, points[:, 2].min() - reach,
                                points[:, 2].max() + reach, along.min() + along.max(), scale * 1.3, spec["base"],
                                spec["glow"] is not None)
        if len(names) == 1:
            designs[group + " outline"] = seen_outline(meshes[names[0]], fold, designs[group].mirror)
    spec["draw"](designs, np.random.default_rng(20261216))

    # The picture (and the glow picture): every island's pixels from its design.
    atlas = np.empty((height, width, 3), np.float32)
    atlas[:] = rgb(spec["base"])
    glow = np.zeros((height, width, 3), np.float32) if spec["glow"] else None
    for island in islands:
        x, y, w, h = island.cell
        lx = island.lo[0] + (np.arange(w) + 0.5 - spec["bleed"]) / scale
        ly = island.lo[1] + (np.arange(h) + 0.5 - spec["bleed"]) / scale
        gx, gy = np.meshgrid(lx, ly)
        points = island.origin + gx[..., None] * island.e1 + gy[..., None] * island.e2
        design = designs[group_of[island.obj.name]]
        u, v = fold.uv(island.obj, island.normal, points, design.mirror)
        atlas[y:y + h, x:x + w] = design.sample(u, v)
        if glow is not None:
            glow[y:y + h, x:x + w] = design.sample(u, v, glow=True)
    image = ws.packed_picture(spec["picture"], to_bytes(atlas), copy_dir)
    glow_image = None
    if glow is not None:   # half the size is plenty for a glow
        half = glow.reshape(height // 2, 2, width // 2, 2, 3).mean(axis=(1, 3))
        glow_image = ws.packed_picture(spec["picture"] + "_glow", to_bytes(half), copy_dir)
    if copy_dir:
        for group, design in designs.items():
            if isinstance(design, Design):
                wm.write_png(os.path.join(copy_dir, f"{spec['picture']}_design_{group}.png"), to_bytes(design.canvas.rgb))

    # The looks, then the file (only the new one is saved).
    painted_look = material(spec["picture"], roughness=spec["roughness"], metallic=spec["metallic"], image=image,
                            glow_image=glow_image, glow=spec["glow"])
    for name, obj in meshes.items():
        if name in group_of:
            mat = painted_look
        else:
            colour, roughness, metallic, *glowing = spec["plain"][name]
            mat = material(f"{spec['picture']} {name}", colour, roughness, metallic, glowing[0] if glowing else 0.0)
        obj.data.materials.clear()
        obj.data.materials.append(mat)
        for poly in obj.data.polygons:
            poly.material_index = 0
    if "muffler" in spec:
        add_muffler(spec, os.path.dirname(source), copy_dir)
    bpy.data.orphans_purge(do_local_ids=True, do_linked_ids=True, do_recursive=True)
    bpy.context.scene["pattern_skin"] = f"Made by Tools/make_pattern_skins.py {key} from {os.path.basename(source)}"
    bpy.context.preferences.filepaths.save_version = 0   # making it again leaves no .blend1 behind
    bpy.ops.wm.save_as_mainfile(filepath=out)
    print(f"{spec['picture']}: {len(islands)} faces on a {width}x{height} picture at {scale:.1f} px per unit; saved {out}")


if __name__ == "__main__":
    main()
