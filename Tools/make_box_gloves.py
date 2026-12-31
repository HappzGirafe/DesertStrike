"""Blender -b --factory-startup -P Tools/make_box_gloves.py: draws the Glove box's three pairs (1.22.8, online-server
tokens.py "glove/shadow", "glove/skulls", "glove/rider") to Assets/Resources/Gloves/Shadow.png, SkullWraps.png and
TealRider.png. Original designs for the cube gloves (GloveSkins), with no text or logos:

  - Shadow: black sport gloves, dark padded panels with steel-blue piping, a black wrist strap and a grey tab;
  - Skull Wraps: cobalt-blue cloth hand wraps, wound on the slant, printed with small dark-blue skulls, a darker band
    round the wrist with a white tag;
  - Teal Rider: white leather riding gloves, teal geometric shards on the back and the fingers, a charcoal hard
    knuckle with vents, coral stitching and a slate wrist strap with a steel ring.

They use the White gloves' layout (Tools/make_white_gloves.py: Blender's default cube unwrap, a face a quarter of the
picture across; its docstring says which way each face's s and t run on the hand) and its shape helpers. Every random
choice is seeded, so a run draws the same pictures. Colours are the pictures' own (sRGB, 0-1).
"""
import math
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import make_white_gloves as wg  # noqa: E402  (the layout and the shape helpers; its own main() does not run)
import whiteout_marks as wm  # noqa: E402  (write_png)

GLOVES = wg.ROOT / "Assets/Resources/Gloves"
FACE, SIZE, AA = wg.FACE, wg.SIZE, wg.AA
blend, fill, line, rounded_box, dashes = wg.blend, wg.fill, wg.line, wg.rounded_box, wg.dashes
STRAP = wg.STRAP_WIDTH


def panel(image, s, t, box, radius, colour, rim, stitch=None, puff=0.10, period=0.034):
    """A padded panel: `colour`, a little darker toward its rim, a `rim` line round it and (if given) a dashed stitch
    line inside its edge. Returns its signed distance."""
    sdf = rounded_box(s, t, *box, radius)
    inside = fill(sdf)
    shade = (1.0 - puff) + puff * np.sqrt(np.clip(-sdf / 0.06, 0.0, 1.0))
    cover = inside[..., None]
    image[:] = image * (1.0 - cover) + np.asarray(colour)[None, None, :] * shade[..., None] * cover
    blend(image, rim, line(sdf + 0.004, 0.009))
    if stitch is not None:
        blend(image, stitch, line(sdf + 0.03, 0.007) * dashes(s, t, period) * inside)
    return sdf


def strap(image, s, t, t0, t1, colour, stitch, along_s=False):
    """A strap across a face from t0 to t1 (or from s0 to s1 with along_s), stitched along both edges."""
    a, b = (s, t) if along_s else (t, s)
    blend(image, colour, fill(np.maximum(t0 - a, a - t1)))
    for edge in (t0 + 0.035, t1 - 0.035):
        blend(image, stitch, line(a - edge, 0.007) * (((b / 0.034) % 1.0) < 0.55))


def wrist_opening(image, s, t, colour, inner, stitch):
    """The wrist end: the strap's colour, darker where the sleeve goes in, stitched round."""
    blend(image, colour, np.ones_like(s))
    blend(image, inner, fill(rounded_box(s, t, 0.2, 0.8, 0.2, 0.8, 0.07)))
    blend(image, stitch, line(rounded_box(s, t, 0.0, 1.0, 0.0, 1.0, 0.0) + 0.06, 0.007) * dashes(s, t))


def edge_light(image, s, t, amount):
    """The cube's edges a little lighter (amount > 0) or darker (< 0), so its shape reads."""
    d = np.minimum(np.minimum(s, 1.0 - s), np.minimum(t, 1.0 - t))
    image += amount * (1.0 - np.clip(d / 0.08, 0.0, 1.0))[..., None]


def hash01(i, j, k=0):
    """A repeatable random number in [0, 1) for each integer cell (i, j) and channel k."""
    h = (np.asarray(i, dtype=np.int64) * 374761393 + np.asarray(j, dtype=np.int64) * 668265263 + k * 1274126177) & 0xFFFFFFFF
    h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((h ^ (h >> 16)) & 0xFFFFFF) / float(1 << 24)


# ------------------------------------------------------------------------------------------------------ Shadow

class Shadow:
    file = "Shadow.png"
    base = (0.090, 0.095, 0.112)
    panel, rim, stitch = (0.165, 0.175, 0.205), (0.040, 0.040, 0.050), (0.32, 0.34, 0.40)
    piping, strap, tab = (0.38, 0.50, 0.68), (0.050, 0.050, 0.060), (0.20, 0.21, 0.24)

    def draw(self, name, image, s, t):
        if name == "top":         # the back of the hand: knuckle pads, two panels with piping between, the strap
            for k in range(4):
                middle = 0.125 + 0.25 * k
                panel(image, s, t, (middle - 0.095, middle + 0.095, 0.06, 0.22), 0.05, self.panel, self.rim)
            for box in ((0.12, 0.485, 0.30, 0.70), (0.515, 0.88, 0.30, 0.70)):
                sdf = panel(image, s, t, box, 0.08, self.panel, self.rim, self.stitch)
                blend(image, self.piping, line(sdf + 0.012, 0.010) * 0.85)
            blend(image, self.piping, line(t - 0.262, 0.012) * fill(np.abs(s - 0.5) - 0.40))
            strap(image, s, t, 1.0 - STRAP, 1.0, self.strap, self.stitch)
            tab = rounded_box(s, t, 0.22, 0.78, 0.795, 0.965, 0.04)
            blend(image, self.tab, fill(tab))
            blend(image, self.rim, line(tab + 0.003, 0.007))
            # a small steel-blue chevron pressed into the tab, pointing to the wrist
            v = np.abs(s - 0.5)
            blend(image, self.piping, fill(np.abs(t - (0.905 - v * 0.9)) - 0.012) * fill(v - 0.09))
        elif name == "front":     # the fingers' face: seams between the fingers, a pad on each middle knuckle
            blend(image, self.stitch, line(s - 0.24, 0.006) * 0.6)
            for k in range(4):
                middle = 0.125 + 0.25 * k
                panel(image, s, t, (0.56, 0.86, middle - 0.085, middle + 0.085), 0.045, self.panel, self.rim)
            for seam in (0.25, 0.5, 0.75):
                blend(image, self.rim, line(t - seam, 0.011) * fill(np.abs(s - 0.51) - 0.47))
        elif name in ("right", "left"):   # a seam with piping along the middle, the strap at the wrist end
            wrist_first = name == "left"
            reach = fill(STRAP - t) if wrist_first else fill(t - (1.0 - STRAP))
            blend(image, self.piping, line(s - 0.5, 0.010) * (1.0 - reach) * 0.85)
            strap(image, s, t, *((0.0, STRAP) if wrist_first else (1.0 - STRAP, 1.0)), self.strap, self.stitch)
        elif name == "back":
            wrist_opening(image, s, t, self.strap, (0.02, 0.02, 0.025), self.stitch)
        else:                     # the palm: a grip patch dotted for grip, the strap
            sdf = panel(image, s, t, (0.14, 0.86, 0.16, 0.66), 0.09, self.tab, self.rim, self.stitch)
            ds, dt = (s % 0.06) - 0.03, (t % 0.06) - 0.03
            blend(image, self.rim, fill(np.hypot(ds, dt) - 0.009) * fill(sdf + 0.05) * 0.9)
            strap(image, s, t, 1.0 - STRAP, 1.0, self.strap, self.stitch)
        edge_light(image, s, t, 0.035)


# ------------------------------------------------------------------------------------------------- Skull Wraps

def skull(x, y):
    """A small cartoon skull in its own units (about 1 across): the head's and the eyes' (and nose's) signed distances."""
    head = np.minimum(np.hypot(x, y - 0.12) - 0.52, rounded_box(x, y, -0.30, 0.30, -0.56, -0.02, 0.12))
    eyes = np.minimum(np.hypot(x - 0.21, y - 0.06) - 0.15, np.hypot(x + 0.21, y - 0.06) - 0.15)
    nose = np.maximum(np.abs(x) * 1.6 + (y + 0.14) - 0.10, -(y + 0.26))
    return head, np.minimum(eyes, nose)


class SkullWraps:
    file = "SkullWraps.png"
    cloth, cloth_dark, seam = (0.16, 0.37, 0.86), (0.10, 0.25, 0.66), (0.07, 0.17, 0.48)
    ink, fill_tint, eye = (0.05, 0.11, 0.36), (0.12, 0.29, 0.74), (0.04, 0.08, 0.26)
    tag, tag_stripe = (0.93, 0.94, 0.96), (0.16, 0.37, 0.86)
    bands = {"top": 32.0, "palm": -32.0, "front": 0.0, "right": 18.0, "left": -18.0, "back": 0.0}
    band_width = 0.135

    def wraps(self, image, s, t, angle, seed):
        """The cloth wound on the slant: bands a little lighter and darker in turn, a dark line where they overlap."""
        a = math.radians(angle)
        w = (s * math.cos(a) + t * math.sin(a)) / self.band_width + seed * 0.37
        shade = 0.93 + 0.07 * (np.floor(w) % 2) + 0.04 * np.cos((w % 1.0) * math.pi)   # each band rounds over
        image *= shade[..., None]
        d = np.abs(w - np.round(w)) * self.band_width
        blend(image, self.seam, np.clip(0.5 - (d - 0.004) / AA, 0.0, 1.0) * 0.9)
        # the cloth's weave
        weave = 0.5 + 0.5 * np.sin((s + t) * 2 * math.pi * 55) * np.sin((s - t) * 2 * math.pi * 55)
        image *= (0.975 + 0.025 * weave)[..., None]

    def skulls(self, image, s, t, seed, spacing=0.2, size=0.066):
        """Small skulls on a jittered grid, each turned a little: a darker fill, a dark outline, dark eyes and nose."""
        gi, gj = np.floor(s / spacing), np.floor(t / spacing)
        heads = np.full(s.shape, 9.0)
        holes = np.full(s.shape, 9.0)
        for di in (-1, 0, 1):
            for dj in (-1, 0, 1):
                ci, cj = gi + di, gj + dj
                cx = (ci + 0.5 + 0.5 * (hash01(ci, cj, seed) - 0.5)) * spacing
                cy = (cj + 0.5 + 0.5 * (hash01(ci, cj, seed + 1) - 0.5)) * spacing
                turn = (hash01(ci, cj, seed + 2) - 0.5) * 0.9
                r = size * (0.85 + 0.3 * hash01(ci, cj, seed + 3))
                dx, dy = s - cx, t - cy
                x = (dx * np.cos(turn) + dy * np.sin(turn)) / r
                y = (-dx * np.sin(turn) + dy * np.cos(turn)) / r
                head, hole = skull(x, y)
                heads = np.minimum(heads, head * r)
                holes = np.minimum(holes, np.maximum(hole, head) * r)
        blend(image, self.fill_tint, fill(heads) * 0.55)
        blend(image, self.ink, line(heads, 0.0085))
        blend(image, self.eye, fill(holes))

    def draw(self, name, image, s, t):
        seed = {"top": 3, "front": 5, "right": 7, "left": 9, "back": 11, "palm": 13}[name]
        if name == "back":
            wrist_opening(image, s, t, self.cloth_dark, (0.05, 0.12, 0.34), self.seam)
            edge_light(image, s, t, -0.03)
            return
        self.wraps(image, s, t, self.bands[name], seed)
        self.skulls(image, s, t, seed * 10)
        # the darker band wound round the wrist, and a white tag on the hand's right side
        if name in ("top", "palm", "right"):
            band = fill(np.maximum((1.0 - STRAP) - t, t - 1.0))
        elif name == "left":
            band = fill(t - STRAP)
        else:
            band = np.zeros_like(s)
        image[:] = image * (1.0 - band[..., None] * 0.45) + np.asarray(self.cloth_dark) * band[..., None] * 0.45
        if name in ("top", "palm", "right", "left"):
            edge = (1.0 - STRAP) if name != "left" else STRAP
            blend(image, self.seam, line(t - edge, 0.010))
        if name == "right":
            tag = rounded_box(s, t, 0.30, 0.70, 0.80, 0.95, 0.015)
            blend(image, self.tag, fill(tag))
            for stripe in (0.845, 0.905):
                blend(image, self.tag_stripe, fill(np.abs(t - stripe) - 0.008) * fill(tag + 0.03))
        edge_light(image, s, t, -0.03)


# -------------------------------------------------------------------------------------------------- Teal Rider

class TealRider:
    file = "TealRider.png"
    leather, shade = (0.905, 0.915, 0.905), (0.80, 0.82, 0.82)
    teals = ((0.20, 0.58, 0.57), (0.33, 0.73, 0.70), (0.52, 0.85, 0.81), (0.14, 0.44, 0.46))
    knuckle, knuckle_rim, vent = (0.165, 0.175, 0.195), (0.34, 0.36, 0.39), (0.06, 0.06, 0.07)
    strap_colour, stitch, ring = (0.19, 0.23, 0.25), (0.93, 0.43, 0.39), (0.64, 0.66, 0.69)

    def shards(self, image, s, t, inside, seed, cell=0.11):
        """Teal shards (cells round jittered points, four in five of them teal, light rims between them) where `inside`."""
        gi, gj = np.floor(s / cell), np.floor(t / cell)
        best = np.full(s.shape, 9.0)
        second = np.full(s.shape, 9.0)
        pick = np.zeros(s.shape)
        for di in (-1, 0, 1):
            for dj in (-1, 0, 1):
                ci, cj = gi + di, gj + dj
                px = (ci + hash01(ci, cj, seed)) * cell
                py = (cj + hash01(ci, cj, seed + 1)) * cell
                d = np.abs(s - px) + np.abs(t - py) * 0.8          # a diamond metric: straight, sharp edges
                closer = d < best
                second = np.where(closer, best, np.minimum(second, d))
                pick = np.where(closer, hash01(ci, cj, seed + 2), pick)
                best = np.where(closer, d, best)
        colour = np.zeros(s.shape + (3,))
        chosen = np.zeros(s.shape)
        for k, teal in enumerate(self.teals):   # four teals on four fifths of the cells; the rest stay white
            mask = (pick >= 0.2 + k * 0.2) & (pick < 0.2 + (k + 1) * 0.2)
            colour[mask] = teal
            chosen[mask] = 1.0
        cover = inside * chosen * np.clip((second - best - 0.006) / AA, 0.0, 1.0)
        image[:] = image * (1.0 - cover[..., None]) + colour * cover[..., None]

    def strap(self, image, s, t, t0, t1):
        strap(image, s, t, t0, t1, self.strap_colour, self.stitch)
        middle = (t0 + t1) / 2
        blend(image, self.teals[1], fill(np.abs(t - middle) - 0.012))

    def draw(self, name, image, s, t):
        if name == "top":         # shards on the back, the hard knuckle, the strap with a ring
            sdf = rounded_box(s, t, 0.08, 0.92, 0.29, 0.74, 0.07)
            self.shards(image, s, t, fill(sdf), 21)
            blend(image, self.stitch, line(sdf + 0.02, 0.007) * dashes(s, t))
            guard = panel(image, s, t, (0.06, 0.94, 0.045, 0.245), 0.07, self.knuckle, self.knuckle_rim, puff=0.25)
            blend(image, self.knuckle_rim, line(guard + 0.035, 0.010) * 0.8)
            for k in range(3):
                middle = 0.3 + 0.2 * k
                blend(image, self.vent, fill(rounded_box(s, t, middle - 0.045, middle + 0.045, 0.125, 0.165, 0.018)))
            self.strap(image, s, t, 1.0 - STRAP, 1.0)
            ring = np.hypot(s - 0.84, t - 0.88)
            blend(image, self.ring, line(ring - 0.045, 0.022))
            blend(image, self.vent, line(ring - 0.045, 0.004) * 0.5)
        elif name == "front":     # the fingers: a shard pad on each, seams between them
            blend(image, self.shade, line(s - 0.24, 0.006) * 0.7)
            for k in range(4):
                middle = 0.125 + 0.25 * k
                pad = rounded_box(s, t, 0.50, 0.90, middle - 0.09, middle + 0.09, 0.04)
                blend(image, self.teals[3], fill(pad))
                self.shards(image, s, t, fill(pad + 0.012), 31 + k)
                blend(image, self.stitch, line(pad + 0.018, 0.006) * dashes(s, t, 0.03))
            for seam in (0.25, 0.5, 0.75):
                blend(image, self.shade, line(t - seam, 0.011) * fill(np.abs(s - 0.51) - 0.47))
        elif name in ("right", "left"):   # a coral seam along the middle, a teal panel up front, the strap
            wrist_first = name == "left"
            front = fill(rounded_box(s, t, 0.55, 0.95, *((0.45, 0.95) if wrist_first else (0.05, 0.55)), 0.05))
            self.shards(image, s, t, front, 41 if wrist_first else 43)
            reach = fill(STRAP - t) if wrist_first else fill(t - (1.0 - STRAP))
            blend(image, self.stitch, line(s - 0.42, 0.007) * dashes(s, t) * (1.0 - reach))
            self.strap(image, s, t, *((0.0, STRAP) if wrist_first else (1.0 - STRAP, 1.0)))
        elif name == "back":
            wrist_opening(image, s, t, self.strap_colour, (0.09, 0.11, 0.12), self.stitch)
        else:                     # the palm: a grey grip patch dotted for grip, a teal edge, the strap
            sdf = panel(image, s, t, (0.14, 0.86, 0.16, 0.66), 0.09, self.shade, (0.62, 0.64, 0.66), self.stitch)
            ds, dt = (s % 0.06) - 0.03, (t % 0.06) - 0.03
            blend(image, (0.62, 0.64, 0.66), fill(np.hypot(ds, dt) - 0.009) * fill(sdf + 0.05) * 0.8)
            blend(image, self.teals[0], line(sdf + 0.004, 0.012))
            self.strap(image, s, t, 1.0 - STRAP, 1.0)
        edge_light(image, s, t, -0.04)


# --------------------------------------------------------------------------------------------------- the files

def picture(glove):
    """The whole picture (rows from v = 0 up), every face drawn and the unused parts filled from the faces."""
    image = np.zeros((SIZE, SIZE, 3))
    used = np.zeros((SIZE, SIZE), dtype=bool)
    base = getattr(glove, "base", None) or getattr(glove, "cloth", None) or glove.leather
    for name, (u0, v0) in wg.SQUARES.items():
        t, s = (np.mgrid[0:FACE, 0:FACE] + 0.5) / FACE
        face = np.ones((FACE, FACE, 3)) * np.asarray(base)
        glove.draw(name, face, s, t)
        row, col = round(v0 * SIZE), round(u0 * SIZE)
        image[row:row + FACE, col:col + FACE] = face
        used[row:row + FACE, col:col + FACE] = True
    image, used = wg.spread(image, used)
    image[~used] = base
    return image


def main():
    GLOVES.mkdir(parents=True, exist_ok=True)
    for glove in (Shadow(), SkullWraps(), TealRider()):
        image = picture(glove)
        rgb = np.clip(np.round(image * 255.0), 0, 255).astype(np.uint8)[::-1]   # PNG rows go down from the top
        wm.write_png(str(GLOVES / glove.file), rgb)
        print(f"make_box_gloves: {SIZE} x {SIZE} -> {GLOVES / glove.file}")


if __name__ == "__main__":
    main()
