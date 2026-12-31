"""Blender -b --factory-startup -P Tools/make_white_gloves.py: draws the White gloves' picture (the White box,
"glove/white") to Assets/Resources/Gloves/White.png.

An original white sport glove for the cube gloves (GloveSkins): a white base, light-grey padded panels on the back of
the hand and on the knuckles, seams between the fingers on the fingers' face, a grey wrist strap round the wrist end
with a tab on top, and a grip patch on the palm. No text or logos. It is laid out in Blender's default cube unwrap, the
LS gloves' layout, and sits on the hand the way GloveSkins puts that cube on it (Blender's front view is the player's
view: the cube's top is the back of the hand, Blender's -Y side is the wrist):

    face (hand)            square in the picture (u, v)   s (u) runs        t (v) runs
    back of the hand +Y    0.625-0.875, 0.5-0.75          to the left (-X)  to the wrist (-Z)
    fingers' face +Z       0.375-0.625, 0.25-0.5          up (+Y)           to the right (+X)
    right side +X          0.375-0.625, 0.5-0.75          up                to the wrist
    wrist end -Z           0.375-0.625, 0.75-1            up                to the left
    left side -X           0.375-0.625, 0-0.25            up                to the front (+Z)
    palm -Y                0.125-0.375, 0.5-0.75          to the right      to the wrist

The design is the same on the left and the right, as both hands wear the same picture. Colours are the picture's own
(sRGB). The unused parts of the picture take the colour of the nearest face, so the smaller mipmaps do not draw lines
along the cube's edges.
"""
from pathlib import Path

import bpy
import numpy as np

ROOT = Path(__file__).resolve().parents[1]
DEST = ROOT / "Assets/Resources/Gloves/White.png"
SIZE = 1024                     # pixels across (a face is a quarter of it)
FACE = SIZE // 4
AA = 1.0 / FACE                 # one pixel, in face units: the width of an edge's fade

WHITE = (0.925, 0.925, 0.915)
PAD = (0.80, 0.81, 0.83)        # the padded panels
PAD_EDGE = (0.64, 0.65, 0.68)   # a panel's rim
SEAM = (0.60, 0.61, 0.65)
STITCH = (0.66, 0.67, 0.70)
STRAP = (0.52, 0.54, 0.58)
STRAP_STITCH = (0.70, 0.71, 0.74)
TAB = (0.62, 0.64, 0.68)
STRAP_WIDTH = 0.24              # of the hand's length, at the wrist end

# The face squares: name -> (u, v) of the square's lower left corner.
SQUARES = {
    "top": (0.625, 0.5),
    "front": (0.375, 0.25),
    "right": (0.375, 0.5),
    "back": (0.375, 0.75),
    "left": (0.375, 0.0),
    "palm": (0.125, 0.5),
}


def blend(image, colour, cover):
    """Paints `colour` over `image` where `cover` (0..1) says."""
    cover = np.clip(cover, 0.0, 1.0)[..., None]
    image[:] = image * (1.0 - cover) + np.asarray(colour) * cover


def fill(sdf):
    """How much of each pixel is inside a shape, from its signed distance (negative inside)."""
    return np.clip(0.5 - sdf / AA, 0.0, 1.0)


def line(sdf, width):
    """How much of each pixel is on a line `width` wide along a shape's edge (sdf == 0)."""
    return np.clip(0.5 - (np.abs(sdf) - width / 2) / AA, 0.0, 1.0)


def rounded_box(s, t, s0, s1, t0, t1, radius):
    """Signed distance to a rectangle with round corners."""
    cs, ct = (s0 + s1) / 2, (t0 + t1) / 2
    hs, ht = (s1 - s0) / 2 - radius, (t1 - t0) / 2 - radius
    ds, dt = np.abs(s - cs) - hs, np.abs(t - ct) - ht
    outside = np.hypot(np.maximum(ds, 0.0), np.maximum(dt, 0.0))
    return outside + np.minimum(np.maximum(ds, dt), 0.0) - radius


def dashes(s, t, period=0.034, duty=0.55):
    """A stitch pattern: dashes along lines that run along s, along t or round a corner."""
    return ((s + t) / period) % 1.0 < duty


def padded_panel(image, s, t, box, radius, stitched=True):
    """A light-grey padded panel: lighter in the middle, a darker rim, and a stitch line inside its edge."""
    sdf = rounded_box(s, t, *box, radius)
    inside = fill(sdf)
    # Padding: the panel shades darker toward its rim, as a puffed-up panel catches less light there.
    depth = np.clip(-sdf / 0.06, 0.0, 1.0)
    shade = 0.90 + 0.10 * np.sqrt(depth)
    panel = np.asarray(PAD)[None, None, :] * shade[..., None]
    cover = inside[..., None]
    image[:] = image * (1.0 - cover) + panel * cover
    blend(image, PAD_EDGE, line(sdf + 0.004, 0.009))
    if stitched:
        blend(image, STITCH, line(sdf + 0.03, 0.007) * dashes(s, t) * inside)


def strap_band(image, s, t, t0, t1, along_s=False):
    """The wrist strap across a face, from t0 to t1 (or from s0 to s1 with along_s), with its stitching."""
    a = s if along_s else t
    b = t if along_s else s
    sdf = np.maximum(t0 - a, a - t1)
    blend(image, STRAP, fill(sdf))
    for edge in (t0 + 0.035, t1 - 0.035):
        blend(image, STRAP_STITCH, line(a - edge, 0.007) * (((b / 0.034) % 1.0) < 0.55))


def edge_shade(image, s, t):
    """A little darker toward each face's edges, so the white cube's edges read."""
    d = np.minimum(np.minimum(s, 1.0 - s), np.minimum(t, 1.0 - t))
    image *= (0.955 + 0.045 * np.clip(d / 0.08, 0.0, 1.0))[..., None]


def draw_top(image, s, t):
    """The back of the hand: four knuckle pads along the front, two padded panels, the strap with its tab."""
    for k in range(4):
        middle = 0.125 + 0.25 * k
        padded_panel(image, s, t, (middle - 0.095, middle + 0.095, 0.06, 0.22), 0.05, stitched=False)
    padded_panel(image, s, t, (0.12, 0.485, 0.29, 0.70), 0.08)
    padded_panel(image, s, t, (0.515, 0.88, 0.29, 0.70), 0.08)
    strap_band(image, s, t, 1.0 - STRAP_WIDTH, 1.0)
    tab = rounded_box(s, t, 0.22, 0.78, 0.795, 0.965, 0.04)
    blend(image, TAB, fill(tab))
    blend(image, PAD_EDGE, line(tab + 0.003, 0.007))
    blend(image, STRAP_STITCH, line(tab + 0.025, 0.006) * dashes(s, t, 0.03))


def draw_front(image, s, t):
    """The fingers' face: three seams between four fingers, a pad on each finger's middle knuckle, the crease where
    the fingertips curl under."""
    blend(image, STITCH, line(s - 0.24, 0.006) * 0.6)
    for k in range(4):
        middle = 0.125 + 0.25 * k
        padded_panel(image, s, t, (0.56, 0.86, middle - 0.085, middle + 0.085), 0.045, stitched=False)
    for seam in (0.25, 0.5, 0.75):
        blend(image, SEAM, line(t - seam, 0.011) * fill(np.abs(s - 0.51) - 0.47))


def draw_side(image, s, t, wrist_at_start):
    """A side of the hand: a seam along its middle and the strap at the wrist end."""
    if wrist_at_start:
        blend(image, SEAM, line(s - 0.5, 0.008) * fill(STRAP_WIDTH - t))
        strap_band(image, s, t, 0.0, STRAP_WIDTH)
    else:
        blend(image, SEAM, line(s - 0.5, 0.008) * fill(t - (1.0 - STRAP_WIDTH)))
        strap_band(image, s, t, 1.0 - STRAP_WIDTH, 1.0)


def draw_back(image, s, t):
    """The wrist end (the sleeve goes in here): the strap's grey, darker where the opening is, stitched round."""
    blend(image, STRAP, np.ones_like(s))
    opening = rounded_box(s, t, 0.2, 0.8, 0.2, 0.8, 0.07)
    blend(image, (0.42, 0.44, 0.48), fill(opening))
    border = rounded_box(s, t, 0.0, 1.0, 0.0, 1.0, 0.0)
    blend(image, STRAP_STITCH, line(border + 0.06, 0.007) * dashes(s, t))


def draw_palm(image, s, t):
    """The palm: a padded grip patch dotted for grip, and the strap at the wrist end."""
    padded_panel(image, s, t, (0.14, 0.86, 0.16, 0.66), 0.09)
    patch = rounded_box(s, t, 0.14, 0.86, 0.16, 0.66, 0.09)
    ds, dt = (s % 0.06) - 0.03, (t % 0.06) - 0.03
    dots = fill(np.hypot(ds, dt) - 0.009) * fill(patch + 0.05)
    blend(image, PAD_EDGE, dots * 0.8)
    strap_band(image, s, t, 1.0 - STRAP_WIDTH, 1.0)


def draw_face(name):
    """One face, FACE x FACE pixels (row 0 at t = 0), with s and t at the pixels' middles."""
    t, s = (np.mgrid[0:FACE, 0:FACE] + 0.5) / FACE
    image = np.ones((FACE, FACE, 3)) * np.asarray(WHITE)
    if name == "top":
        draw_top(image, s, t)
    elif name == "front":
        draw_front(image, s, t)
    elif name == "right":
        draw_side(image, s, t, wrist_at_start=False)
    elif name == "left":
        draw_side(image, s, t, wrist_at_start=True)
    elif name == "back":
        draw_back(image, s, t)
    else:
        draw_palm(image, s, t)
    edge_shade(image, s, t)
    return image


def spread(picture, used, steps=48):
    """Gives each unused pixel the colour of the used ones next to it, a ring at a time; returns the picture and
    which pixels now have a colour."""
    for _ in range(steps):
        total = np.zeros_like(picture)
        count = np.zeros(used.shape)
        for dr, dc in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            shifted_used = np.roll(used, (dr, dc), axis=(0, 1))
            total += np.roll(picture, (dr, dc), axis=(0, 1)) * shifted_used[..., None]
            count += shifted_used
        grow = ~used & (count > 0)
        if not grow.any():
            break
        picture[grow] = total[grow] / count[grow][:, None]
        used = used | grow
    return picture, used


def main():
    picture = np.zeros((SIZE, SIZE, 3))
    used = np.zeros((SIZE, SIZE), dtype=bool)
    for name, (u0, v0) in SQUARES.items():
        row, col = round(v0 * SIZE), round(u0 * SIZE)
        picture[row:row + FACE, col:col + FACE] = draw_face(name)
        used[row:row + FACE, col:col + FACE] = True
    picture, used = spread(picture, used)
    picture[~used] = WHITE   # far from every face: only the smallest mipmaps see it

    rgba = np.ones((SIZE, SIZE, 4), dtype=np.float32)
    rgba[..., :3] = np.clip(picture, 0.0, 1.0)
    image = bpy.data.images.new("White gloves", SIZE, SIZE, alpha=False)
    image.pixels.foreach_set(rgba.ravel())   # Blender's rows go up from the bottom, as v does
    DEST.parent.mkdir(parents=True, exist_ok=True)
    image.filepath_raw = str(DEST)
    image.file_format = "PNG"
    image.save()
    print(f"make_white_gloves: {SIZE} x {SIZE} -> {DEST}")


if __name__ == "__main__":
    main()
