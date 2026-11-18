"""The Christmas market huts' lit sign boards and the lit shelves seen through their counters, all five huts in one
picture each (written to Art/Textures by Tools/christmas_dress.py):

  christmas_Hut_Sign.png (+ _glow): 512 x 512, five signs of 512 x 56 from the top (GOODS order), the rest plain
  dark wood for the board above them (hidden under the roof's overhang), its edges and back. A sign is the strip of
  the board players see under the 0.5 m overhang and the garland: 0.3 m tall right above the counter's gap.
  christmas_Hut_Shelves.png (+ _glow): 256 x 640, five shelf walls of 256 x 128 from the top. sign_v / shelves_v
  give a hut's band in UVs.
"""
import numpy as np

from blender_build import save_rgb
from textures import mix, noise, star_mask

# What each hut sells (plan.json "goods") -> the words on its sign and the picture beside them.
GOODS = [("gingerbread hearts", "GINGERBREAD", "heart"), ("mulled wine", "MULLED WINE", "mug"),
         ("glass baubles", "BAUBLES", "bauble"), ("candles and stars", "CANDLES", "candle"),
         ("wooden toys", "WOODEN TOYS", "train")]
SIGN_W, SIGN_H, SIGN_ROWS = 512, 56, 512
SHELF_W, SHELF_H = 256, 128

# A 5 x 7 pixel font, just the letters the signs use.
FONT = {
    "A": ".###.#...##...#######...##...##...#","B": "####.#...##...#####.#...##...#####.",
    "C": ".###.#...##....#....#....#...#.###.", "D": "###..#..#.#...##...##...##..#.###..",
    "E": "######....#....####.#....#....#####", "G": ".###.#...##....#.####...##...#.###.",
    "I": ".###...#....#....#....#....#...###.", "L": "#....#....#....#....#....#....#####",
    "M": "#...###.###.#.##.#.##...##...##...#", "N": "#...###..##.#.##..###...##...##...#",
    "O": ".###.#...##...##...##...##...#.###.", "R": "####.#...##...#####.#.#..#..#.#...#",
    "S": ".#####....#.....###.....#....#####.", "T": "#####..#....#....#....#....#....#..",
    "U": "#...##...##...##...##...##...#.###.", "W": "#...##...##...##.#.##.#.###.###...#",
    "Y": "#...##...#.#.#...#....#....#....#..", " ": "." * 35,
}


def goods_index(goods):
    return next(i for i, (name, _, _) in enumerate(GOODS) if name == goods)


def sign_v(k):
    """The v range (bottom, top) of hut k's board in christmas_Hut_Sign.png."""
    return 1.0 - (k + 1) * SIGN_H / SIGN_ROWS, 1.0 - k * SIGN_H / SIGN_ROWS


WOOD_V = (0.0, (SIGN_ROWS - 5 * SIGN_H) / SIGN_ROWS * 0.9)       # the plain wood under the five boards


def shelves_v(k):
    return 1.0 - (k + 1) / 5.0, 1.0 - k / 5.0


def text_mask(text, width, height, scale):
    """Where the letters of `text` are, centred in a width x height area (each font pixel `scale` pixels)."""
    mask = np.zeros((height, width), dtype=bool)
    total = len(text) * 6 * scale - scale
    x0, y0 = (width - total) // 2, (height - 7 * scale) // 2
    for n, char in enumerate(text):
        bits = FONT[char]
        for row in range(7):
            for col in range(5):
                if bits[row * 5 + col] == "#":
                    x, y = x0 + (n * 6 + col) * scale, y0 + row * scale
                    mask[y:y + scale, x:x + scale] = True
    return mask


def picture_mask(kind, size):
    """A little picture of the goods (size x size): a heart, a steaming mug, a bauble, a candle, a toy train.
    Returns (shape, detail): the outline filled, and the lines drawn on it."""
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32) / size
    if kind == "heart":
        x, y = (xx - 0.5) * 2.4, (0.45 - yy) * 2.4
        shape = (x ** 2 + y ** 2 - 1) ** 3 - x ** 2 * y ** 3 < 0
        inner = (x ** 2 * 1.3 + y ** 2 * 1.3 - 1) ** 3 - x ** 2 * 1.3 * (y * 1.14) ** 3 < 0
        return shape, shape & ~inner
    if kind == "mug":
        body = (xx > 0.2) & (xx < 0.68) & (yy > 0.35) & (yy < 0.9)
        handle = ((xx - 0.7) ** 2 + (yy - 0.6) ** 2 < 0.03) & ((xx - 0.7) ** 2 + (yy - 0.6) ** 2 > 0.012) & (xx > 0.66)
        steam = (np.abs(xx - 0.35 - 0.04 * np.sin(yy * 30)) < 0.025) | (np.abs(xx - 0.52 - 0.04 * np.sin(yy * 30 + 1)) < 0.025)
        return body | handle | (steam & (yy < 0.3) & (yy > 0.05)), steam & (yy < 0.3)
    if kind == "bauble":
        ball = (xx - 0.5) ** 2 + (yy - 0.58) ** 2 < 0.13
        cap = (np.abs(xx - 0.5) < 0.08) & (yy > 0.12) & (yy < 0.24)
        band = ball & (np.abs(yy - 0.58) < 0.05)
        return ball | cap, band | cap
    if kind == "candle":
        stick = (np.abs(xx - 0.5) < 0.13) & (yy > 0.38) & (yy < 0.95)
        flame = ((xx - 0.5) ** 2 / 0.006 + (yy - 0.24) ** 2 / 0.02) < 1
        return stick | flame, flame
    body = ((xx > 0.1) & (xx < 0.62) & (yy > 0.45) & (yy < 0.78)) | ((xx > 0.5) & (xx < 0.88) & (yy > 0.25) & (yy < 0.78))
    chimney = (xx > 0.2) & (xx < 0.32) & (yy > 0.25) & (yy < 0.45)
    wheels = ((xx - 0.25) ** 2 + (yy - 0.84) ** 2 < 0.008) | ((xx - 0.72) ** 2 + (yy - 0.84) ** 2 < 0.008)
    return body | chimney | wheels, wheels


GOLD = np.array([1.0, 0.8, 0.42], dtype=np.float32)
BOARD = np.array([0.24, 0.13, 0.07], dtype=np.float32)
PICTURE_COLOURS = {"heart": (0.62, 0.34, 0.14), "mug": (0.75, 0.12, 0.14), "bauble": (0.8, 0.1, 0.12),
                   "candle": (0.95, 0.9, 0.75), "train": (0.2, 0.45, 0.25)}


def signs():
    """christmas_Hut_Sign.png and its glow: each hut's sign, dark planks in a gold frame with a row of bulbs, its
    goods' name in big letters and a picture of them at both ends. Returns (picture, glow)."""
    rgb = np.zeros((SIGN_ROWS, SIGN_W, 3), dtype=np.float32)
    glow = np.zeros_like(rgb)
    grain = (0.8 + 0.3 * noise(SIGN_ROWS, blur=2, seed=111, stretch=10))[:, :SIGN_W]
    planks = ((np.arange(SIGN_ROWS) % 40) < 2)[:, None]
    rgb[:] = BOARD * grain[..., None] * np.where(planks, 0.6, 1.0)[..., None]
    yy, xx = np.mgrid[0:SIGN_H, 0:SIGN_W]
    for k, (_, words, kind) in enumerate(GOODS):
        top = k * SIGN_H
        board, light = rgb[top:top + SIGN_H], glow[top:top + SIGN_H]
        board[:] = BOARD * 0.8
        frame = (xx < 4) | (xx >= SIGN_W - 4) | (yy < 4) | (yy >= SIGN_H - 4)
        board[frame] = GOLD * 0.75
        bulbs = frame & (((xx + yy) % 16) < 4)
        board[bulbs] = GOLD
        light[bulbs] = GOLD
        scale = min(5, (SIGN_W - 2 * 64) // (6 * len(words)))
        letters = text_mask(words, SIGN_W - 2 * 60, SIGN_H, scale)
        area = (slice(None), slice(60, SIGN_W - 60))
        board[area][letters] = np.array([1.0, 0.93, 0.78], dtype=np.float32)
        light[area][letters] = np.array([1.0, 0.85, 0.55], dtype=np.float32)
        shape, detail = picture_mask(kind, 42)
        colour = np.array(PICTURE_COLOURS[kind], dtype=np.float32)
        for x0 in (10, SIGN_W - 52):
            spot = (slice(7, 49), slice(x0, x0 + 42))
            board[spot][shape] = colour
            board[spot][detail] = np.array([0.97, 0.95, 0.9], dtype=np.float32)
            light[spot][shape] = colour * 0.55
            light[spot][detail] = np.array([1.0, 0.8, 0.5], dtype=np.float32)
    return save_rgb("christmas_Hut_Sign", rgb), save_rgb("christmas_Hut_Sign_glow", glow)


def shelves():
    """christmas_Hut_Shelves.png and its glow: the back wall inside each hut, lit warm, three shelves of its goods.
    Returns (picture, glow)."""
    rng = np.random.default_rng(121)
    rgb = np.zeros((5 * SHELF_H, SHELF_W, 3), dtype=np.float32)
    back = np.array([0.55, 0.36, 0.2], dtype=np.float32) * (0.85 + 0.2 * noise(5 * SHELF_H, blur=3, seed=123, stretch=6))[:, :SHELF_W, None]
    rgb[:] = back
    yy, xx = np.mgrid[0:SHELF_H, 0:SHELF_W]
    for k, (_, _, kind) in enumerate(GOODS):
        wall = rgb[k * SHELF_H:(k + 1) * SHELF_H]
        colour = np.array(PICTURE_COLOURS[kind], dtype=np.float32)
        for shelf in (38, 78, 118):
            wall[shelf:shelf + 5] = np.array([0.32, 0.19, 0.1], dtype=np.float32)
            for x in range(8, SHELF_W - 16, 22):
                size = int(rng.integers(14, 22))
                shape, detail = picture_mask(kind, size)
                spot = (slice(shelf - size, shelf), slice(x, x + size))
                tint = colour * rng.uniform(0.8, 1.15)
                wall[spot][shape] = np.clip(tint, 0, 1)
                wall[spot][detail] = np.array([0.97, 0.93, 0.85], dtype=np.float32)
        lamp = np.exp(-((xx - SHELF_W / 2) ** 2 / (2 * 90.0 ** 2) + (yy - 10) ** 2 / (2 * 70.0 ** 2)))
        wall *= (0.75 + 0.35 * lamp)[..., None]
    glow = rgb * np.array([1.0, 0.85, 0.65], dtype=np.float32)
    return save_rgb("christmas_Hut_Shelves", np.clip(rgb, 0, 1)), save_rgb("christmas_Hut_Shelves_glow", np.clip(glow, 0, 1))
