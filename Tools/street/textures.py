"""Pictures for the Street map, made with numpy and written to Art/Textures/street_*.png by Tools/street_map.py: the
palette (one small cell for every plain colour), glass, floors, wallpapers, a rug, paving, the abandoned house's
walls, the orchards' ground and the marks on the road. What has letters on it is in signs.py.
"""
import os

import bpy
import numpy as np

from blender_build import load_rgb, save_rgb, textures_dir
from christmas.textures import fractal, hex_rgb, mix, noise, smoothstep, to_mean

SIZE = 256
CELL, ACROSS = 8, 16      # the palette: 16 x 16 cells of 8 x 8 pixels

PALETTE = {
    # plain
    "black": "#17181B", "dark": "#2B2E33", "slate": "#454B54", "steel": "#777E88", "silver": "#A9B0B8", "light": "#CDD2D6",
    "white": "#ECEBE6", "cream": "#EADFC2", "sand": "#CDB98C", "bone": "#D9D2BE",
    # wheels and lamps
    "tyre": "#1D1D20", "rim": "#9BA2AA", "rim_dark": "#4A4E55", "headlight": "#F3F1DC", "taillight": "#A81414", "blinker": "#E88A1A",
    "blue_lamp": "#1F56D8", "red_lamp": "#D8261F", "plate": "#E9ECEF", "plate_blue": "#1C4FA8", "plate_yellow": "#F2C81E",
    # car paint
    "car_red": "#A92420", "car_blue": "#23498F", "car_white": "#DDE0E2", "car_grey": "#7C838A", "car_black": "#22252A",
    "car_green": "#2E5D3C", "car_yellow": "#E0AE1E", "car_beige": "#C4B28A", "car_cherry": "#5E1B22", "car_sky": "#6FA3C8",
    "car_orange": "#CF6420", "car_mint": "#86B5A0", "inside": "#33343A", "seat": "#4B4A4F", "seat_brown": "#6B4A32",
    # burnt and rusty
    "burnt": "#2A2624", "soot": "#1B1918", "rust": "#7B4526", "rust_light": "#A2643A", "ash": "#5A5552",
    # wood
    "wood": "#8A5F38", "wood_dark": "#5B3C23", "wood_light": "#B58A56", "wood_pale": "#D2B07A", "wood_grey": "#857B6C",
    "wood_red": "#7A3B22", "varnish": "#6F4322",
    # cloth
    "sofa": "#7C8F5A", "sofa_dark": "#5F7043", "blanket": "#A4434A", "blanket_blue": "#4A6B9A", "sheet": "#E4E0D3",
    "pillow": "#F0EDE4", "curtain": "#D9C48A", "cloth_red": "#B03A34", "cloth_green": "#48784C", "tarp": "#2E5C93", "tarp_dark": "#24476F",
    # paint and trim
    "trim": "#F0ECE0", "trim_blue": "#4E7FA6", "trim_green": "#4F8062", "trim_brown": "#6A4529", "pick_green": "#5E9470",
    "pick_blue": "#5B8DB5", "whitewash": "#EFEDE4", "concrete": "#A8A69F", "concrete_dark": "#85837C", "kerb": "#BDBBB3",
    "road_white": "#D9D9D2", "road_yellow": "#D9A92A", "brick": "#9A4A33", "brick_dark": "#7A3826", "plaster": "#DCD0B4",
    "ochre": "#D2A85E", "gravel": "#8D897F",
    # nature
    "apple": "#C22B23", "apple_green": "#9DB83C", "leaf": "#4E8A35", "leaf_dark": "#38692A", "leaf_dry": "#A88A3E", "grass": "#6BA044",
    "bark": "#6A4E36", "soil": "#6E5136", "flower_red": "#D8443C", "flower_yellow": "#F0C63A", "flower_white": "#F4F1E6",
    "flower_blue": "#5D77C9", "sunflower": "#EDB421",
    # things at home and on the street
    "enamel": "#F2F4F3", "chrome": "#C3C9CF", "screen": "#12181F", "screen_blue": "#2D5C86", "book_red": "#9A2F2B", "book_blue": "#2F4F86",
    "book_green": "#3C6B4A", "book_ochre": "#C28F35", "pot": "#B5633A", "gold": "#D3A23C", "copper": "#B0683C", "skin": "#D9A781",
    "cone": "#E8621C", "tape_red": "#D2382E", "police": "#1D3E8C", "bin": "#3F6E4F", "phone": "#C2282D", "toy_yellow": "#F1C232",
    "toy_blue": "#3F8AD0", "toy_red": "#DB4B3F", "toy_green": "#58A55C", "rubber_pink": "#E59BA6", "water": "#6FA9C4",
}
_NAMES = {name: k for k, name in enumerate(PALETTE)}


def palette_uv(name):
    """The middle of the colour's cell."""
    k = _NAMES[name]
    return ((k % ACROSS + 0.5) / ACROSS, 1.0 - (k // ACROSS + 0.5) / ACROSS)


def save_rgba(name, rgba):
    """Writes Art/Textures/<name>.png from a (height, width, 4) array in 0..1, top row first."""
    old = bpy.data.images.get(name)
    if old is not None:
        bpy.data.images.remove(old)
    h, w = rgba.shape[:2]
    image = bpy.data.images.new(name, w, h, alpha=True)
    image.alpha_mode = "STRAIGHT"
    image.pixels = np.clip(rgba, 0.0, 1.0)[::-1].astype(np.float32).ravel()
    image.filepath_raw = os.path.join(textures_dir(), name + ".png")
    image.file_format = "PNG"
    image.save()
    return name + ".png"


def palette():
    side = CELL * ACROSS
    rgb = np.ones((side, side, 3), dtype=np.float32) * 0.5
    for name, k in _NAMES.items():
        r, c = divmod(k, ACROSS)
        rgb[r * CELL:(r + 1) * CELL, c * CELL:(c + 1) * CELL] = hex_rgb(PALETTE[name])
    save_rgb("street_Palette", rgb)


def glass():
    """Dark car glass (a heap of cars lets very little through) and the houses' clear panes."""
    for name, colour, alpha in (("street_Glass", (0.09, 0.12, 0.15), 0.6), ("street_Pane", (0.62, 0.76, 0.84), 0.3)):
        rgba = np.ones((32, 32, 4), dtype=np.float32)
        rgba[..., :3] = colour
        rgba[..., 3] = alpha
        save_rgba(name, rgba)


def film():
    """The milky film of the bigger Street's greenhouse."""
    rgba = np.ones((32, 32, 4), dtype=np.float32)
    rgba[..., :3] = (0.84, 0.92, 0.88)
    rgba[..., 3] = 0.42
    save_rgba("street_Film", rgba)


# ------------------------------------------------------------------------------------------------ floors and walls indoors

def _boards(rows, seed, colour, spread=0.1, length=2.2):
    """Floor boards running along x, `rows` of them, their ends staggered."""
    dice = np.random.default_rng(seed)
    rgb = np.ones((SIZE, SIZE, 3), dtype=np.float32) * np.array(hex_rgb(colour))
    grain = noise(blur=1.2, seed=seed, stretch=14.0) * 0.05 + noise(blur=5, seed=seed + 1, stretch=6.0) * 0.05
    high = SIZE // rows
    for r in range(rows):
        cut = int(dice.integers(0, SIZE))
        for part in range(2):
            shade = 1.0 + dice.uniform(-spread, spread)
            xs = (np.arange(SIZE // 2) + cut + part * SIZE // 2) % SIZE
            rgb[r * high:(r + 1) * high][:, xs] *= shade
        for x in (cut, (cut + SIZE // 2) % SIZE):
            rgb[r * high:(r + 1) * high, x] *= 0.6
        rgb[r * high] *= 0.62
        rgb[r * high + 1] *= 0.85
    return rgb * (1.0 + grain)[..., None]


def indoors():
    save_rgb("street_Parquet", _boards(8, 5, "#A9794A"))
    save_rgb("street_Old_Planks", _boards(6, 9, "#7E7565", 0.16))
    save_rgb("street_Lorry_Floor", _boards(8, 12, "#93714C", 0.08))

    yy, xx = np.mgrid[0:SIZE, 0:SIZE]
    # kitchen: a cream and brick-red checker; bathroom: small pale tiles
    check = ((xx // 64 + yy // 64) % 2)[..., None]
    rgb = np.where(check, hex_rgb("#E4DAC2"), hex_rgb("#A85C44")).astype(np.float32) * (1.0 + 0.05 * fractal(seed=3))[..., None]
    rgb[(xx % 64 < 2) | (yy % 64 < 2)] = hex_rgb("#8E8474")
    save_rgb("street_Tile_Kitchen", rgb)
    dice = np.random.default_rng(8)
    tint = dice.uniform(0.94, 1.05, (8, 8))[yy // 32, xx // 32]
    rgb = np.ones((SIZE, SIZE, 3), dtype=np.float32) * hex_rgb("#A9CBD3") * tint[..., None]
    rgb[(xx % 32 < 2) | (yy % 32 < 2)] = hex_rgb("#E8EEEE")
    save_rgb("street_Tile_Bath", rgb.astype(np.float32))

    # wallpapers: stripes with little flowers, diamonds, and stars for the children's room
    stripe = (np.cos(2 * np.pi * xx / 64) > 0.2)[..., None]
    rgb = np.where(stripe, hex_rgb("#C7D0A6"), hex_rgb("#B3C08E")).astype(np.float32)
    for cy in range(16, SIZE, 64):
        for cx in range(32, SIZE, 64):
            y0 = (cy + (32 if (cx // 64) % 2 else 0)) % SIZE
            d = np.hypot((xx - cx + 128) % 256 - 128, (yy - y0 + 128) % 256 - 128)
            a = np.arctan2(yy - y0, xx - cx)
            rgb[d < 6.5 + 2.5 * np.cos(5 * a)] = hex_rgb("#F1E7C6")
            rgb[d < 2.6] = hex_rgb("#C88B3C")
    save_rgb("street_Wallpaper_Green", rgb * (1.0 + 0.03 * fractal(seed=21))[..., None])
    diamond = np.abs((xx % 64) - 32) + np.abs((yy % 64) - 32)
    rgb = np.ones((SIZE, SIZE, 3), dtype=np.float32) * hex_rgb("#D9C3AC")
    rgb[(diamond > 29) & (diamond < 34)] = hex_rgb("#B98C74")
    rgb[diamond < 6] = hex_rgb("#B05E52")
    save_rgb("street_Wallpaper_Rose", rgb * (1.0 + 0.03 * fractal(seed=22))[..., None])
    rgb = np.ones((SIZE, SIZE, 3), dtype=np.float32) * hex_rgb("#9DBAD3")
    for cx, cy, r, c in ((40, 50, 9, "#F5E9A8"), (150, 30, 6, "#F2F2EC"), (210, 120, 10, "#F5E9A8"), (90, 150, 7, "#F2F2EC"), (30, 215, 8, "#F2F2EC"), (170, 215, 9, "#F5E9A8")):
        a = np.arctan2(yy - cy, xx - cx)
        d = np.hypot((xx - cx + 128) % 256 - 128, (yy - cy + 128) % 256 - 128)
        rgb[d < r * (0.62 + 0.38 * np.cos(5 * a - np.pi / 2))] = hex_rgb(c)
    save_rgb("street_Wallpaper_Blue", rgb * (1.0 + 0.03 * fractal(seed=23))[..., None])


def rug():
    """A woven rug: a dark red field with rows of stepped diamonds, a black and cream border."""
    n = 64
    yy, xx = np.mgrid[0:n, 0:n]
    red, dark, cream, black, gold = (hex_rgb(c) for c in ("#9C2B2B", "#6E1B22", "#E9DCBC", "#241A1C", "#C9973F"))
    rgb = np.ones((n, n, 3), dtype=np.float32) * red
    for cy in (16, 32, 48):
        for cx in (12, 32, 52):
            d = np.abs(xx - cx) + np.abs(yy - cy)
            for limit, colour in ((9, black), (8, cream), (6, dark), (4, gold), (2, black)):
                rgb[d < limit] = colour
    edge = np.minimum(np.minimum(xx, n - 1 - xx), np.minimum(yy, n - 1 - yy))
    rgb[edge < 6] = black
    rgb[(edge < 5) & (((xx + yy) % 6) < 3)] = cream
    rgb[edge < 1] = dark
    rgb[edge == 6] = gold
    weave = 1.0 + 0.05 * (np.mgrid[0:SIZE, 0:SIZE].sum(axis=0) % 3 - 1)
    save_rgb("street_Rug", np.repeat(np.repeat(rgb, 4, axis=0), 4, axis=1) * weave[..., None])


# ------------------------------------------------------------------------------------------------ outdoors

def outdoors():
    yy, xx = np.mgrid[0:SIZE, 0:SIZE]
    dice = np.random.default_rng(31)
    # pavement: square slabs, some a little darker, moss in a few joints
    tint = dice.uniform(0.9, 1.07, (4, 4))[yy // 64, xx // 64]
    rgb = np.ones((SIZE, SIZE, 3), dtype=np.float32) * hex_rgb("#A7A59D") * (tint * (1.0 + 0.09 * fractal(seed=33)))[..., None]
    joint = (xx % 64 < 3) | (yy % 64 < 3)
    rgb[joint] = mix(np.ones((SIZE, SIZE, 3), dtype=np.float32) * hex_rgb("#6C6A62"), np.ones((SIZE, SIZE, 3), dtype=np.float32) * hex_rgb("#6F7F4C"),
                     smoothstep(0.1, 0.3, noise(blur=14, seed=34)))[joint]
    save_rgb("street_Paving", rgb.astype(np.float32))

    # the orchards: grass with bare soil showing through
    grass, dirt = load_rgb("village_Ground_Grass.png"), load_rgb("village_Ground_Dirt.png")
    bare = smoothstep(0.12, 0.34, fractal(seed=41, blurs=(30, 12, 4), weights=(0.5, 0.35, 0.15)))
    save_rgb("street_Orchard_Ground", mix(grass * np.array([0.88, 0.94, 0.8], dtype=np.float32), dirt * 0.82, bare * 0.85))

    # the abandoned house: old bricks under plaster that has come off in patches; its floor: cracked concrete and dirt
    big = 512
    brick = np.tile(load_rgb("industrial_Building_Brick.png"), (2, 2, 1)) * np.array([0.82, 0.78, 0.76], dtype=np.float32)
    plaster = np.tile(load_rgb("village_House_Plaster.png"), (2, 2, 1)) * np.array([0.8, 0.8, 0.74], dtype=np.float32)
    cloud = fractal(size=big, seed=51, blurs=(60, 24, 9, 3), weights=(0.45, 0.3, 0.17, 0.08))
    cover = smoothstep(-0.02, 0.02, cloud)
    shadow = smoothstep(0.0, 0.05, np.roll(np.roll(cloud, 3, axis=0), 2, axis=1)) * (1.0 - cover)
    rgb = mix(brick * (1.0 - 0.45 * shadow)[..., None], plaster * (1.0 + 0.1 * fractal(size=big, seed=52))[..., None], cover)
    damp = smoothstep(0.1, 0.4, noise(size=big, blur=40, seed=53))
    save_rgb("street_Old_Wall", rgb * (1.0 - 0.22 * damp)[..., None])
    concrete = load_rgb("industrial_Wall_Concrete.png")
    dust = smoothstep(0.0, 0.3, fractal(seed=54))
    rgb = mix(concrete * 0.72, dirt * 0.75, dust * 0.7)
    crack = np.abs(noise(blur=16, seed=55)) < 0.012
    rgb[crack] *= 0.55
    save_rgb("street_Old_Floor", rgb)


def road_marks():
    """See-through marks on the road: two skid marks, an oil stain, and dirt with broken glass."""
    yy, xx = np.mgrid[0:SIZE, 0:SIZE].astype(np.float32)
    rgba = np.zeros((SIZE, SIZE, 4), dtype=np.float32)
    rgba[..., :3] = 0.045
    bend = 26 * np.sin(xx / SIZE * np.pi * 0.9)
    fade = smoothstep(0, 60, xx) * smoothstep(255, 170, xx)
    for y0 in (70, 150):
        band = smoothstep(13, 8, np.abs(yy - y0 - bend))
        rgba[..., 3] = np.maximum(rgba[..., 3], band * fade * (0.55 + 0.35 * noise(blur=3, seed=61, stretch=5.0)))
    save_rgba("street_Decal_Skid", rgba)

    rgba = np.zeros((SIZE, SIZE, 4), dtype=np.float32)
    d = np.hypot(xx - 128, yy - 128) + 34 * noise(blur=16, seed=62)
    rgba[..., :3] = mix(np.ones((SIZE, SIZE, 3), dtype=np.float32) * 0.03, np.array([0.12, 0.1, 0.16], dtype=np.float32), smoothstep(0.0, 0.4, noise(blur=9, seed=63)))
    rgba[..., 3] = smoothstep(96, 78, d) * 0.85
    save_rgba("street_Decal_Oil", rgba)

    dice = np.random.default_rng(64)
    rgba = np.zeros((SIZE, SIZE, 4), dtype=np.float32)
    for _ in range(230):
        cx, cy = 128 + dice.normal(0, 42, 2)
        w, h, turn = dice.uniform(1.5, 4.5), dice.uniform(1.5, 4.5), dice.uniform(0, np.pi)
        u, v = (xx - cx) * np.cos(turn) + (yy - cy) * np.sin(turn), -(xx - cx) * np.sin(turn) + (yy - cy) * np.cos(turn)
        inside = np.abs(u) / w + np.abs(v) / h < 1.0
        rgba[inside, :3] = hex_rgb("#C9DDE2") * dice.uniform(0.65, 1.1)
        rgba[inside, 3] = 0.9
    save_rgba("street_Decal_Glass", rgba)


def make_all():
    palette()
    glass()
    indoors()
    rug()
    outdoors()
    road_marks()


__all__ = ["make_all", "palette_uv", "PALETTE", "save_rgba", "to_mean"]
