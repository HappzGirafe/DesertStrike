"""Draws the Christmas plan seen from above, for checking it by eye: the village's paths, cobbles, sites and spawns,
its buildings (labelled H0, H1, ...) and other solid parts, and the planned decorations, each with its number from
plan.json (solid ones filled, see-through ones outlined, light strings as dotted lines). Runs inside Blender (numpy).
"""
import numpy as np

# A tiny 3x5 font for the labels.
GLYPHS = {
    "0": "111101101101111", "1": "010110010010111", "2": "111001111100111", "3": "111001111001111",
    "4": "101101111001001", "5": "111100111001111", "6": "111100111101111", "7": "111001010010010",
    "8": "111101111101111", "9": "111101111001111", "H": "101101111101101", "-": "000000111000000",
    "C": "111100100100111", "A": "010101111101101", "B": "110101110101110", "T": "111010010010010",
}


class Canvas:
    def __init__(self, x0=-2.0, y1=2.0, size=104.0, ppm=10):
        """A picture of the square from (x0, y1 - size) to (x0 + size, y1), ppm pixels a metre."""
        self.x0, self.y1, self.ppm, self.n = x0, y1, ppm, int(size * ppm)
        self.img = np.ones((self.n, self.n, 3), dtype=np.float32) * np.array([0.93, 0.95, 0.98], dtype=np.float32)
        self.cx = self.x0 + (np.arange(self.n) + 0.5) / self.ppm
        self.cy = self.y1 - (np.arange(self.n) + 0.5) / self.ppm

    def pixel(self, x, y):
        return int((x - self.x0) * self.ppm), int((self.y1 - y) * self.ppm)

    def polygon(self, poly, colour, alpha=1.0):
        """Fills a polygon (any shape, by crossings)."""
        if len(poly) < 3:
            return
        xs, ys = [p[0] for p in poly], [p[1] for p in poly]
        c0, c1 = max(0, int((min(xs) - self.x0) * self.ppm)), min(self.n, int((max(xs) - self.x0) * self.ppm) + 2)
        r0, r1 = max(0, int((self.y1 - max(ys)) * self.ppm)), min(self.n, int((self.y1 - min(ys)) * self.ppm) + 2)
        if c0 >= c1 or r0 >= r1:
            return
        X, Y = np.meshgrid(self.cx[c0:c1], self.cy[r0:r1])
        hit = np.zeros(X.shape, dtype=bool)
        for i in range(len(poly)):
            (x1, y1), (x2, y2) = poly[i][:2], poly[(i + 1) % len(poly)][:2]
            if y1 == y2:
                continue
            crossing = ((y1 > Y) != (y2 > Y)) & (X < x1 + (Y - y1) * (x2 - x1) / (y2 - y1))
            hit ^= crossing
        sub = self.img[r0:r1, c0:c1]
        sub[hit] = sub[hit] * (1 - alpha) + np.array(colour, dtype=np.float32) * alpha

    def disc(self, x, y, r, colour, alpha=1.0):
        self.polygon([(x + r * np.cos(a), y + r * np.sin(a)) for a in np.linspace(0, 2 * np.pi, 16, endpoint=False)], colour, alpha)

    def line(self, a, b, colour, width=1, dotted=False):
        (x1, y1), (x2, y2) = a[:2], b[:2]
        steps = max(2, int(np.hypot(x2 - x1, y2 - y1) * self.ppm * 1.5))
        for k, t in enumerate(np.linspace(0.0, 1.0, steps)):
            if dotted and (k // 3) % 2:
                continue
            c, r = self.pixel(x1 + (x2 - x1) * t, y1 + (y2 - y1) * t)
            if 0 <= r < self.n and 0 <= c < self.n:
                self.img[max(0, r - width // 2):r + width // 2 + 1, max(0, c - width // 2):c + width // 2 + 1] = colour

    def outline(self, poly, colour, width=1):
        for i in range(len(poly)):
            self.line(poly[i], poly[(i + 1) % len(poly)], colour, width)

    def text(self, x, y, label, colour=(0.05, 0.05, 0.05), scale=2):
        c, r = self.pixel(x, y)
        c -= len(label) * 4 * scale // 2
        r -= 5 * scale // 2
        for ch in label:
            glyph = GLYPHS.get(ch.upper())
            if glyph:
                for k, bit in enumerate(glyph):
                    if bit == "1":
                        rr, cc = r + (k // 3) * scale, c + (k % 3) * scale
                        if 0 <= rr < self.n - scale and 0 <= cc < self.n - scale:
                            self.img[rr:rr + scale, cc:cc + scale] = colour
            c += 4 * scale

    def grid(self, step=10):
        """Red lines every `step` metres, numbered (y as its distance south of the top, 0..100)."""
        for g in range(0, 101, step):
            c, r = self.pixel(g, -g)
            if 0 <= c < self.n:
                self.img[:, c] = self.img[:, c] * 0.6 + np.array([1, 0, 0]) * 0.4
                self.text(g, self.y1 - 0.8 * 10 / self.ppm, str(g), (0.6, 0, 0), 1)
            if 0 <= r < self.n:
                self.img[r, :] = self.img[r, :] * 0.6 + np.array([1, 0, 0]) * 0.4
                self.text(self.x0 + 0.8 * 10 / self.ppm, -g, str(g), (0.6, 0, 0), 1)

    def save(self, path):
        import bpy
        image = bpy.data.images.new("christmas_plan", self.n, self.n, alpha=False)
        rgba = np.concatenate([np.clip(self.img, 0, 1), np.ones((self.n, self.n, 1), dtype=np.float32)], axis=2)[::-1]
        image.pixels = rgba.ravel()
        image.filepath_raw = path
        image.file_format = "PNG"
        image.save()


# ------------------------------------------------------------------------------------------------ what is drawn

KIND_COLOURS = {   # filled when solid
    "tree_big": (0.05, 0.45, 0.15), "tree_small": (0.15, 0.6, 0.25), "stall": (0.75, 0.35, 0.1),
    "snowman": (0.55, 0.75, 0.95), "presents": (0.9, 0.15, 0.3), "candy_cane": (0.95, 0.3, 0.3),
    "sleigh": (0.8, 0.05, 0.05), "lamp": (0.1, 0.1, 0.1), "nativity": (0.55, 0.4, 0.2),
    "snow_drift": (0.7, 0.85, 1.0), "wreath": (0.0, 0.5, 0.1), "ice": (0.6, 0.85, 0.95),
}


def draw_village(canvas, ground, obstacles, buildings):
    """The village under the plan: paths brown, cobbles grey, sites green, spawns red / blue, solid parts dark,
    buildings labelled with their ids and their doors marked yellow."""
    for poly in ground["paths"]:
        canvas.polygon(poly, (0.78, 0.68, 0.56))
    for poly in ground["cobbles"]:
        canvas.polygon(poly, (0.7, 0.7, 0.72))
    for poly in ground["sites"]:
        canvas.polygon(poly, (0.55, 0.85, 0.55), 0.6)
    for poly in ground["t_spawn"]:
        canvas.polygon(poly, (0.95, 0.5, 0.45), 0.6)
    for poly in ground["ct_spawn"]:
        canvas.polygon(poly, (0.5, 0.6, 0.95), 0.6)
    for obstacle in obstacles:
        canvas.polygon(obstacle["hull"], (0.3, 0.3, 0.33))
    for building in buildings:
        canvas.polygon(building["corners"], (0.22, 0.22, 0.26))
        if building["roof"]:
            for a, b in building["roof"]["eaves"]:
                canvas.line(a, b, (0.6, 0.3, 0.3), 2)
        for door in building["doors"]:
            x, y = door["centre"]
            out = np.radians(door["out"])
            canvas.line((x, y), (x + 1.5 * np.cos(out), y + 1.5 * np.sin(out)), (0.95, 0.8, 0.1), 3)
        canvas.text(*building["centre"], building["id"], (1, 1, 1))


def draw_items(canvas, items, footprints):
    """The planned decorations: footprints (solid filled, see-through outlined), light strings dotted, numbers."""
    for item, poly in zip(items, footprints):
        colour = KIND_COLOURS.get(item["kind"], (0.9, 0.6, 0.0))
        if item.get("points"):
            for a, b in zip(item["points"], item["points"][1:]):
                canvas.line(a, b, (0.95, 0.65, 0.0), 1, dotted=True)
        if poly and item.get("solid"):
            canvas.polygon(poly, colour)
        elif poly:
            canvas.outline(poly, colour)
    for n, item in enumerate(items):
        if not item.get("points") or item["kind"] not in ("lights_eave",):
            canvas.text(item["x"], item["y"] + 1.2, str(n), (0.0, 0.0, 0.5), 1)
