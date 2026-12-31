"""The printed marks of the Whiteout skins (Tools/make_whiteout_skins.py), and the PNG writer for their pictures.

Marks are drawn in world units on one side of a gun, never in picture pixels, so they keep their size and shape
whatever the UV layout: a side's points are (along, up) = (world Y, world Z) on the +X and -X sides and (world Y,
world X) on the top (+Z). Each mark becomes simple shapes (boxes that can be turned, discs, rings); a pixel's ink is
how far it is inside the nearest shape, smoothed over one pixel so edges are not jagged. Text reads the right way on
both sides: from the muzzle (-Y) to the stock on +X (the side first person sees), from the stock to the muzzle on
-X. Everything here is plain numpy (no Blender), and the font is the skins' own: straight strokes on a 4 x 6 grid.
"""
import math
import struct
import zlib

import numpy as np

# Strokes of each character on a grid 6 high (x right, y up); a glyph is a list of polylines.
FONT = {
    "0": [[(1, 0), (3, 0), (4, 1), (4, 5), (3, 6), (1, 6), (0, 5), (0, 1), (1, 0)]],
    "1": [[(0.6, 4.7), (2, 6), (2, 0)], [(0.6, 0), (3.4, 0)]],
    "2": [[(0, 5), (1, 6), (3, 6), (4, 5), (4, 3.7), (0, 0.4), (0, 0), (4, 0)]],
    "3": [[(0, 6), (4, 6), (1.8, 3.6), (3, 3.6), (4, 2.6), (4, 1), (3, 0), (0, 0)]],
    "4": [[(3, 0), (3, 6), (0, 1.8), (4, 1.8)]],
    "5": [[(4, 6), (0, 6), (0, 3.6), (3, 3.6), (4, 2.6), (4, 1), (3, 0), (0, 0)]],
    "6": [[(3.6, 6), (1, 6), (0, 5), (0, 1), (1, 0), (3, 0), (4, 1), (4, 2.6), (3, 3.6), (0, 3.6)]],
    "7": [[(0, 6), (4, 6), (1.4, 0)]],
    "8": [[(1, 3.2), (0, 4.2), (0, 5.2), (0.8, 6), (3.2, 6), (4, 5.2), (4, 4.2), (3, 3.2), (1, 3.2),
           (0, 2.2), (0, 0.8), (0.8, 0), (3.2, 0), (4, 0.8), (4, 2.2), (3, 3.2)]],
    "9": [[(0.4, 0), (3, 0), (4, 1), (4, 5), (3, 6), (1, 6), (0, 5), (0, 3.4), (1, 2.4), (4, 2.4)]],
    "W": [[(0, 6), (1.2, 0), (2.5, 4.2), (3.8, 0), (5, 6)]],
    "H": [[(0, 0), (0, 6)], [(4, 0), (4, 6)], [(0, 3), (4, 3)]],
    "I": [[(0.5, 0), (0.5, 6)]],
    "T": [[(0, 6), (4, 6)], [(2, 6), (2, 0)]],
    "E": [[(4, 6), (0, 6), (0, 0), (4, 0)], [(0, 3), (3.2, 3)]],
    "O": [[(1, 0), (3, 0), (4, 1), (4, 5), (3, 6), (1, 6), (0, 5), (0, 1), (1, 0)]],
    "U": [[(0, 6), (0, 1), (1, 0), (3, 0), (4, 1), (4, 6)]],
    "-": [[(0.3, 3), (2.7, 3)]],
    " ": [],
}
WIDTH = {"W": 5.0, "I": 1.0, "-": 3.0, " ": 2.5}   # grid units; the rest are 4 wide
STROKE = 0.85                                      # a stroke's thickness in grid units
GAP = 1.5                                          # between characters


class Side:
    """Shapes on one side of one part: boxes (centre, half sizes, angle), discs and rings, in that side's (along,
    up) world units. `reads` is +1 where text runs towards +Y (the +X side, the top), -1 where it runs towards -Y."""

    def __init__(self, reads=1):
        self.reads = reads
        self.boxes, self.discs, self.rings = [], [], []

    # ----------------------------------------------------------------- basic shapes
    def box(self, a, b, half_a, half_b, angle=0.0):
        self.boxes.append((a, b, half_a, half_b, angle))

    def rect(self, a0, b0, a1, b1):
        self.box((a0 + a1) / 2, (b0 + b1) / 2, abs(a1 - a0) / 2, abs(b1 - b0) / 2)

    def line(self, a0, b0, a1, b1, width, caps=True):
        """A straight stroke; caps=True lengthens it by half its width at both ends (square ends)."""
        length = math.hypot(a1 - a0, b1 - b0)
        half = length / 2 + (width / 2 if caps else 0.0)
        self.box((a0 + a1) / 2, (b0 + b1) / 2, half, width / 2, math.atan2(b1 - b0, a1 - a0))

    def polyline(self, points, width):
        """Strokes through the points: square ends, round bends (no corner sticks out at a sharp bend)."""
        closed = len(points) > 2 and math.dist(points[0], points[-1]) < 1e-9
        last = len(points) - 2
        for i, (p, q) in enumerate(zip(points, points[1:])):
            length = math.dist(p, q)
            if length < 1e-12:
                continue
            ua, ub = (q[0] - p[0]) / length, (q[1] - p[1]) / length
            start = 0.0 if closed or i > 0 else width / 2     # a free end gets a square cap
            end = 0.0 if closed or i < last else width / 2
            self.line(p[0] - ua * start, p[1] - ub * start, q[0] + ua * end, q[1] + ub * end, width, caps=False)
        for p in points[1:-1] + (points[:1] if closed else []):
            self.disc(p[0], p[1], width / 2)

    def disc(self, a, b, radius):
        self.discs.append((a, b, radius))

    def ring(self, a, b, radius, width):
        self.rings.append((a, b, radius, width / 2))

    # ----------------------------------------------------------------- marks
    def text(self, string, a, b, height, stroke=STROKE):
        """Text centred on (a, b), `height` tall, reading the right way from outside this side."""
        k = height / 6.0
        total = sum(WIDTH.get(c, 4.0) for c in string) + GAP * (len(string) - 1)
        x = -total / 2
        for char in string:
            for strokes in FONT[char]:
                pts = [(a + self.reads * (x + px) * k, b + (py - 3) * k) for px, py in strokes]
                self.polyline(pts, stroke * k)
            x += WIDTH.get(char, 4.0) + GAP

    def text_width(self, string, height):
        return (sum(WIDTH.get(c, 4.0) for c in string) + GAP * (len(string) - 1)) * height / 6.0

    def barcode(self, a0, a1, b0, b1, seed=7):
        """Upright bars between a0 and a1 (any order), widths and gaps from a fixed pattern of 1-3 units."""
        rng = np.random.default_rng(seed)
        widths = []
        while sum(widths) < 64:
            widths.append(int(rng.choice([1, 1, 2, 3])))
            widths.append(int(rng.choice([1, 1, 2])))
        widths[0] = 2                                   # starts and ends with a firm bar
        scale = (abs(a1 - a0)) / sum(widths[: len(widths) - (len(widths) % 2 == 0)])
        x, start = 0.0, min(a0, a1)
        for i, w in enumerate(widths):
            if i % 2 == 0 and (x + w) * scale <= abs(a1 - a0) + 1e-9:
                self.rect(start + x * scale, b0, start + (x + w) * scale, b1)
            x += w

    def ticks(self, a0, a1, b, step, short, long, width, every=5, down=True):
        """A ruler: a line from a0 to a1 at height b, with ticks every `step` (every `every`-th one longer)."""
        self.line(a0, b, a1, b, width)
        sign = -1 if down else 1
        count = int(round(abs(a1 - a0) / step))
        for i in range(count + 1):
            a = min(a0, a1) + i * step
            length = long if i % every == 0 else short
            self.line(a, b, a, b + sign * length, width, caps=False)

    def target(self, a, b, radius, width):
        """A ring with a cross through it (a print-registration sign)."""
        self.ring(a, b, radius, width)
        reach = radius * 1.55
        self.line(a - reach, b, a + reach, b, width * 0.8, caps=False)
        self.line(a, b - reach, a, b + reach, width * 0.8, caps=False)

    def squares(self, a, b, size, count=3, spacing=1.6, shrink=0.72, towards=1):
        """Filled squares in a row from (a, b) towards +along (towards=1) or -along, each smaller than the last."""
        for _ in range(count):
            self.box(a, b, size / 2, size / 2)
            a += towards * size * spacing * 0.5 + towards * size * shrink * spacing * 0.5
            size *= shrink

    def dots(self, a, b, radius, count=3, spacing=3.0):
        for i in range(count):
            self.disc(a + i * radius * spacing, b, radius)

    def chevrons(self, a, b, size, width, count=3, towards=-1):
        """Arrow heads in a row pointing along `towards` (-1: towards the muzzle)."""
        for i in range(count):
            tip = a + towards * i * size * 0.9
            back = tip - towards * size * 0.6
            self.polyline([(back, b + size / 2), (tip, b), (back, b - size / 2)], width)

    def brackets(self, a0, b0, a1, b1, arm, width):
        """Four corner marks (like a printer's crop marks) round the box a0..a1, b0..b1."""
        for a, da in ((a0, 1), (a1, -1)):
            for b, db in ((b0, 1), (b1, -1)):
                self.polyline([(a + da * arm, b), (a, b), (a, b + db * arm)], width)

    def slashes(self, a0, a1, b0, b1, count, width, lean=0.35):
        """Short parallel slanted strokes between a0 and a1 (like grip serrations)."""
        for i in range(count):
            a = a0 + (a1 - a0) * (i / max(1, count - 1))
            self.line(a - lean * (b1 - b0) / 2, b0, a + lean * (b1 - b0) / 2, b1, width, caps=False)


def ink(along, up, side, pixel):
    """How much ink (0..1) covers each point (arrays of world units on that side); `pixel` is one pixel's world
    size, over which edges fade."""
    lo_a, hi_a, lo_b, hi_b = along.min(), along.max(), up.min(), up.max()
    dist = np.full(along.shape, np.inf, dtype=np.float64)
    for a, b, ha, hb, angle in side.boxes:
        reach = math.hypot(ha, hb) + pixel
        if a + reach < lo_a or a - reach > hi_a or b + reach < lo_b or b - reach > hi_b:
            continue
        c, s = math.cos(angle), math.sin(angle)
        da, db = along - a, up - b
        u = np.abs(da * c + db * s) - ha
        v = np.abs(-da * s + db * c) - hb
        d = np.hypot(np.maximum(u, 0), np.maximum(v, 0)) + np.minimum(np.maximum(u, v), 0)
        np.minimum(dist, d, out=dist)
    for a, b, r in side.discs:
        if a + r + pixel < lo_a or a - r - pixel > hi_a or b + r + pixel < lo_b or b - r - pixel > hi_b:
            continue
        np.minimum(dist, np.hypot(along - a, up - b) - r, out=dist)
    for a, b, r, hw in side.rings:
        reach = r + hw + pixel
        if a + reach < lo_a or a - reach > hi_a or b + reach < lo_b or b - reach > hi_b:
            continue
        np.minimum(dist, np.abs(np.hypot(along - a, up - b) - r) - hw, out=dist)
    return np.clip(0.5 - dist / pixel, 0.0, 1.0)


def write_png(path, rgb):
    """Writes an (height, width, 3) uint8 array (top row first) as an 8-bit RGB PNG, each row with the filter that
    packs it best (none, sub, up or Paeth), squeezed at zlib's level 9."""
    h, w, _ = rgb.shape
    cur = rgb.reshape(h, w * 3).astype(np.int16)
    left = np.zeros_like(cur)
    left[:, 3:] = cur[:, :-3]
    up = np.zeros_like(cur)
    up[1:] = cur[:-1]
    upleft = np.zeros_like(cur)
    upleft[1:, 3:] = cur[:-1, :-3]
    p = left + up - upleft
    pa, pb, pc = np.abs(p - left), np.abs(p - up), np.abs(p - upleft)
    paeth = np.where((pa <= pb) & (pa <= pc), left, np.where(pb <= pc, up, upleft))
    candidates = [cur, cur - left, cur - up, cur - paeth]                      # filter types 0, 1, 2, 4
    kinds = [0, 1, 2, 4]
    filtered = [(c & 0xFF).astype(np.uint8) for c in candidates]
    cost = np.stack([np.abs(f.astype(np.int8).astype(np.int16)).sum(axis=1) for f in filtered])
    best = cost.argmin(axis=0)
    raw = bytearray()
    for row in range(h):
        raw.append(kinds[best[row]])
        raw.extend(filtered[best[row]][row].tobytes())

    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xFFFFFFFF)

    with open(path, "wb") as file:
        file.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0))
                   + chunk(b"IDAT", zlib.compress(bytes(raw), 9)) + chunk(b"IEND", b""))
