"""Anti-aliased 2D drawing with numpy, for pictures made by scripts (Blender's Python has numpy; PIL is not installed).

Used by Tools/make_ak_skins.py (the Porcelain and Riptide AK-47 pictures) and Tools/make_case_pictures.py (the box
labels). A Canvas holds RGB floats 0..1: the values stored in the picture, which the game shows as they are (Unity's
gamma colour space). x goes right and y goes UP (row 0 is the bottom row), as in Blender's pixels and UV maps; a
pixel's centre is (i + 0.5, j + 0.5). Shapes are given in pixels; their edges are smoothed by the distance of each
pixel centre to the shape (no supersampling needed).
"""
import math
import struct
import zlib

import numpy as np


def hex_color(text):
    """'#RRGGBB' -> (r, g, b) floats 0..1 (stored values)."""
    text = text.lstrip("#")
    return tuple(int(text[i:i + 2], 16) / 255.0 for i in (0, 2, 4))


class Canvas:
    """An RGB picture of floats 0..1 that shapes are painted on. `clip` (i0, j0, i1, j1) limits painting to a
    rectangle of pixels (a part's place in a texture atlas), so a shape never spills into its neighbours."""

    def __init__(self, width, height, color=(0.0, 0.0, 0.0)):
        self.width, self.height = width, height
        self.rgb = np.empty((height, width, 3), np.float32)
        self.rgb[:] = color
        self.clip = None

    # ----------------------------------------------------------------- windows and blending

    def window(self, x0, y0, x1, y1):
        """The pixels (i0, j0, i1, j1), end exclusive, whose centres can lie in [x0, x1] x [y0, y1], inside the canvas
        and the clip rectangle; None when there are none."""
        i0, j0 = int(math.floor(x0)), int(math.floor(y0))
        i1, j1 = int(math.ceil(x1)) + 1, int(math.ceil(y1)) + 1
        c = self.clip or (0, 0, self.width, self.height)
        i0, j0 = max(i0, c[0], 0), max(j0, c[1], 0)
        i1, j1 = min(i1, c[2], self.width), min(j1, c[3], self.height)
        if i0 >= i1 or j0 >= j1:
            return None
        return i0, j0, i1, j1

    @staticmethod
    def grid(win):
        i0, j0, i1, j1 = win
        xs = np.arange(i0, i1, dtype=np.float32) + 0.5
        ys = np.arange(j0, j1, dtype=np.float32) + 0.5
        return np.meshgrid(xs, ys)

    def blend(self, win, coverage, color, alpha=1.0):
        """Paints `color` over the window, each pixel by its coverage (0..1) times alpha."""
        i0, j0, i1, j1 = win
        a = np.clip(coverage * alpha, 0.0, 1.0)[..., None].astype(np.float32)
        region = self.rgb[j0:j1, i0:i1]
        region *= 1.0 - a
        region += a * np.asarray(color, np.float32)

    def blend_field(self, win, coverage, colors, alpha=1.0):
        """Like blend, with a colour per pixel (an array of the window's shape + (3,))."""
        i0, j0, i1, j1 = win
        a = np.clip(coverage * alpha, 0.0, 1.0)[..., None].astype(np.float32)
        region = self.rgb[j0:j1, i0:i1]
        region *= 1.0 - a
        region += a * colors.astype(np.float32)

    # ----------------------------------------------------------------- shapes

    def rect(self, x0, y0, x1, y1, color, alpha=1.0):
        """A filled axis-aligned rectangle (pixel edges, no smoothing needed for whole pixels)."""
        win = self.window(x0, y0, x1 - 1, y1 - 1)
        if win:
            X, Y = self.grid(win)
            cov = np.clip(np.minimum(np.minimum(X - x0 + 0.5, x1 - X + 0.5), np.minimum(Y - y0 + 0.5, y1 - Y + 0.5)), 0, 1)
            self.blend(win, cov, color, alpha)

    def gradient(self, x0, y0, x1, y1, color0, color1, vertical=True, alpha=1.0):
        """A rectangle shading from color0 (bottom or left) to color1 (top or right)."""
        win = self.window(x0, y0, x1 - 1, y1 - 1)
        if not win:
            return
        X, Y = self.grid(win)
        t = (Y - y0) / max(1e-6, y1 - y0) if vertical else (X - x0) / max(1e-6, x1 - x0)
        t = np.clip(t, 0, 1)[..., None]
        colors = np.asarray(color0, np.float32) * (1 - t) + np.asarray(color1, np.float32) * t
        self.blend_field(win, np.ones(X.shape, np.float32), colors, alpha)

    def disc(self, center, radius, color, alpha=1.0):
        cx, cy = center
        win = self.window(cx - radius - 1, cy - radius - 1, cx + radius + 1, cy + radius + 1)
        if win:
            X, Y = self.grid(win)
            d = np.sqrt((X - cx) ** 2 + (Y - cy) ** 2)
            cov = np.clip(max(radius, 0.5) - d + 0.5, 0, 1) * min(1.0, radius * 2)
            self.blend(win, cov, color, alpha)

    def stroke(self, points, widths, color, alpha=1.0, closed=False):
        """A line through the points with round ends; `widths` is one width or one per point (a brush stroke that
        tapers to a point where its width is 0). Long segments are cut up so each is quick to measure."""
        P = np.asarray(points, np.float64)
        if len(P) == 0:
            return
        W = np.broadcast_to(np.asarray(widths, np.float64), (len(P),)).copy()
        if closed:
            P = np.vstack([P, P[:1]])
            W = np.append(W, W[0])
        half = W.max() / 2 + 1.5
        win = self.window(P[:, 0].min() - half, P[:, 1].min() - half, P[:, 0].max() + half, P[:, 1].max() + half)
        if win is None:
            return
        P, W = _subdivide(P, W, 16.0)
        i0, j0, i1, j1 = win
        cov = np.zeros((j1 - j0, i1 - i0), np.float32)
        if len(P) == 1:   # a dot
            P = np.vstack([P, P])
            W = np.append(W, W)
        for k in range(len(P) - 1):
            p0, p1, w0, w1 = P[k], P[k + 1], W[k], W[k + 1]
            h = max(w0, w1) / 2 + 1.5
            sw = self.window(min(p0[0], p1[0]) - h, min(p0[1], p1[1]) - h, max(p0[0], p1[0]) + h, max(p0[1], p1[1]) + h)
            if sw is None:
                continue
            X, Y = self.grid(sw)
            d = p1 - p0
            length2 = float(d @ d)
            if length2 < 1e-12:
                t = np.zeros_like(X)
            else:
                t = np.clip(((X - p0[0]) * d[0] + (Y - p0[1]) * d[1]) / length2, 0, 1)
            dx = X - (p0[0] + t * d[0])
            dy = Y - (p0[1] + t * d[1])
            dist = np.sqrt(dx * dx + dy * dy)
            w = w0 + t * (w1 - w0)
            c = np.clip(np.maximum(w, 1.0) / 2 - dist + 0.5, 0, 1) * np.minimum(w, 1.0)
            sub = cov[sw[1] - j0:sw[3] - j0, sw[0] - i0:sw[2] - i0]
            np.maximum(sub, c, out=sub)
        self.blend(win, cov, color, alpha)

    def fill(self, points, color, alpha=1.0):
        """A filled polygon (any shape; holes by even-odd), its edge smoothed."""
        cov, win = self.polygon_coverage(points)
        if win is not None:
            self.blend(win, cov, color, alpha)

    def polygon_coverage(self, points):
        P = np.asarray(points, np.float64)
        if len(P) < 3:
            return None, None
        win = self.window(P[:, 0].min() - 1, P[:, 1].min() - 1, P[:, 0].max() + 1, P[:, 1].max() + 1)
        if win is None:
            return None, None
        i0, j0, i1, j1 = win
        X, Y = self.grid(win)
        xs, ys = X[0], Y[:, 0]
        inside = np.zeros(X.shape, bool)
        dist = np.full(X.shape, 1e9, np.float32)
        n = len(P)
        for k in range(n):
            a, b = P[k], P[(k + 1) % n]
            # Crossings: only the rows between the edge's ends.
            lo, hi = min(a[1], b[1]), max(a[1], b[1])
            r0, r1 = np.searchsorted(ys, lo, side="left"), np.searchsorted(ys, hi, side="left")
            if r1 > r0 and abs(b[1] - a[1]) > 1e-12:
                yy = ys[r0:r1]
                xint = a[0] + (yy - a[1]) * (b[0] - a[0]) / (b[1] - a[1])
                inside[r0:r1] ^= xs[None, :] < xint[:, None]
            # Distance to the edge, near it only.
            c0, c1 = np.searchsorted(xs, min(a[0], b[0]) - 2), np.searchsorted(xs, max(a[0], b[0]) + 2)
            q0, q1 = np.searchsorted(ys, lo - 2), np.searchsorted(ys, hi + 2)
            if c1 > c0 and q1 > q0:
                SX, SY = X[q0:q1, c0:c1], Y[q0:q1, c0:c1]
                d = b - a
                length2 = float(d @ d)
                t = np.zeros_like(SX) if length2 < 1e-12 else np.clip(((SX - a[0]) * d[0] + (SY - a[1]) * d[1]) / length2, 0, 1)
                e = np.sqrt((SX - a[0] - t * d[0]) ** 2 + (SY - a[1] - t * d[1]) ** 2)
                np.minimum(dist[q0:q1, c0:c1], e, out=dist[q0:q1, c0:c1])
        signed = np.where(inside, dist, -dist)
        return np.clip(signed + 0.5, 0, 1).astype(np.float32), win

    def shape(self, points, fill=None, line=None, width=1.0, fill_alpha=1.0, line_alpha=1.0):
        """A filled polygon with an outline (either may be None)."""
        if fill is not None:
            self.fill(points, fill, fill_alpha)
        if line is not None:
            self.stroke(points, width, line, line_alpha, closed=True)

    # ----------------------------------------------------------------- output

    def to_bytes(self):
        """The picture as 8-bit RGB rows, top row first (as PNG stores them)."""
        return np.clip(np.round(self.rgb[::-1] * 255.0), 0, 255).astype(np.uint8)

    def save_png(self, path):
        write_png(path, self.to_bytes())

    def half(self):
        """A canvas half the size, each pixel the average of four."""
        h, w = self.height // 2, self.width // 2
        small = Canvas(w, h)
        small.rgb = self.rgb[:h * 2, :w * 2].reshape(h, 2, w, 2, 3).mean(axis=(1, 3))
        return small


def _subdivide(P, W, step):
    out_p, out_w = [P[0]], [W[0]]
    for k in range(1, len(P)):
        a, b = P[k - 1], P[k]
        n = max(1, int(math.ceil(np.linalg.norm(b - a) / step)))
        for s in range(1, n + 1):
            t = s / n
            out_p.append(a + (b - a) * t)
            out_w.append(W[k - 1] + (W[k] - W[k - 1]) * t)
    return np.array(out_p), np.array(out_w)


# --------------------------------------------------------------------- curves (lists of (x, y) points)

def bezier(p0, p1, p2, p3, n=24):
    t = np.linspace(0, 1, n)[:, None]
    p0, p1, p2, p3 = (np.asarray(p, float) for p in (p0, p1, p2, p3))
    return (1 - t) ** 3 * p0 + 3 * (1 - t) ** 2 * t * p1 + 3 * (1 - t) * t ** 2 * p2 + t ** 3 * p3


def quadratic(p0, p1, p2, n=20):
    t = np.linspace(0, 1, n)[:, None]
    p0, p1, p2 = (np.asarray(p, float) for p in (p0, p1, p2))
    return (1 - t) ** 2 * p0 + 2 * (1 - t) * t * p1 + t ** 2 * p2


def smooth(points, samples=12):
    """A Catmull-Rom curve through the points."""
    P = np.asarray(points, float)
    if len(P) < 3:
        return P
    P = np.vstack([2 * P[0] - P[1], P, 2 * P[-1] - P[-2]])
    out = []
    t = np.linspace(0, 1, samples, endpoint=False)[:, None]
    for k in range(1, len(P) - 2):
        p0, p1, p2, p3 = P[k - 1], P[k], P[k + 1], P[k + 2]
        out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t ** 2 + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3))
    out.append(P[-2][None, :])
    return np.vstack(out)


def spiral(center, r0, r1, a0, a1, n=48):
    """From angle a0 at radius r0 to angle a1 at radius r1 (radians; a1 > a0 turns anticlockwise)."""
    t = np.linspace(0, 1, n)
    r = r0 + (r1 - r0) * t
    a = a0 + (a1 - a0) * t
    return np.stack([center[0] + r * np.cos(a), center[1] + r * np.sin(a)], axis=1)


def resample(points, step):
    """Points evenly spaced along the line."""
    P = np.asarray(points, float)
    seg = np.linalg.norm(np.diff(P, axis=0), axis=1)
    s = np.concatenate([[0], np.cumsum(seg)])
    if s[-1] <= 0:
        return P[:1]
    n = max(2, int(math.ceil(s[-1] / step)) + 1)
    u = np.linspace(0, s[-1], n)
    return np.stack([np.interp(u, s, P[:, 0]), np.interp(u, s, P[:, 1])], axis=1)


def arc_lengths(points):
    P = np.asarray(points, float)
    s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))])
    return s / max(s[-1], 1e-9)


def point_at(points, t):
    """The point and unit direction at fraction t of the line's length."""
    P = np.asarray(points, float)
    s = arc_lengths(P)
    k = int(np.clip(np.searchsorted(s, t) - 1, 0, len(P) - 2))
    f = (t - s[k]) / max(s[k + 1] - s[k], 1e-9)
    d = P[k + 1] - P[k]
    return P[k] + d * f, d / max(np.linalg.norm(d), 1e-9)


def leaf(base, tip, width, bend=0.0, n=16):
    """A leaf (two curves meeting in points at both ends) from base to tip, `width` across; `bend` (fraction of the
    length) curves it sideways."""
    base, tip = np.asarray(base, float), np.asarray(tip, float)
    d = tip - base
    length = np.linalg.norm(d)
    normal = np.array([-d[1], d[0]]) / max(length, 1e-9)
    mid = base + d * 0.45 + normal * bend * length
    left = quadratic(base, mid + normal * width, tip, n)
    right = quadratic(tip, mid - normal * width, base, n)
    return np.vstack([left, right[1:-1]])


def ellipse(center, rx, ry, angle=0.0, n=48):
    a = np.linspace(0, 2 * math.pi, n, endpoint=False)
    x, y = rx * np.cos(a), ry * np.sin(a)
    c, s = math.cos(angle), math.sin(angle)
    return np.stack([center[0] + x * c - y * s, center[1] + x * s + y * c], axis=1)


def petal(center, angle, inner, outer, width, n=28):
    """A rounded petal pointing out from a flower's centre at `angle`, from radius `inner` to `outer`."""
    d = np.array([math.cos(angle), math.sin(angle)])
    nrm = np.array([-d[1], d[0]])
    c = np.asarray(center, float)
    base = c + d * inner
    tip = c + d * outer
    span = outer - inner
    left = bezier(base, base + d * span * 0.25 + nrm * width * 0.9, tip - d * span * 0.05 + nrm * width * 0.75, tip, n)
    right = bezier(tip, tip - d * span * 0.05 - nrm * width * 0.75, base + d * span * 0.25 - nrm * width * 0.9, base, n)
    return np.vstack([left, right[1:-1]])


def offset_line(points, distance):
    """The line moved sideways (to its left for a positive distance)."""
    P = np.asarray(points, float)
    d = np.gradient(P, axis=0)
    n = np.stack([-d[:, 1], d[:, 0]], axis=1)
    n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)
    return P + n * distance


# --------------------------------------------------------------------- PNG

def write_png(path, rgb):
    """Writes 8-bit RGB (or RGBA) rows, top row first, as a PNG (each row with the filter that packs it best)."""
    h, w, c = rgb.shape
    cur = rgb.reshape(h, w * c).astype(np.int16)
    prev = np.vstack([np.zeros((1, w * c), np.int16), cur[:-1]])
    left = np.hstack([np.zeros((h, c), np.int16), cur[:, :-c]])
    upleft = np.hstack([np.zeros((h, c), np.int16), prev[:, :-c]])
    p = left + prev - upleft
    pa, pb, pc = np.abs(p - left), np.abs(p - prev), np.abs(p - upleft)
    paeth = np.where((pa <= pb) & (pa <= pc), left, np.where(pb <= pc, prev, upleft))
    filters = np.stack([cur, cur - left, cur - prev, cur - (left + prev) // 2, cur - paeth]) % 256
    signed = np.where(filters > 127, 256 - filters, filters).sum(axis=2)
    best = np.argmin(signed, axis=0)
    rows = np.empty((h, 1 + w * c), np.uint8)
    rows[:, 0] = best
    rows[:, 1:] = filters[best, np.arange(h)]

    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xFFFFFFFF)

    header = struct.pack(">IIBBBBB", w, h, 8, 6 if c == 4 else 2, 0, 0, 0)
    with open(path, "wb") as file:
        file.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) + chunk(b"IDAT", zlib.compress(rows.tobytes(), 9))
                   + chunk(b"IEND", b""))
