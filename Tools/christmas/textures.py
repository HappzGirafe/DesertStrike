"""Pictures for the Christmas map, made with numpy and written to Art/Textures/christmas_*.png by
Tools/christmas_dress.py: the village under snow (snow, slush on the paths, snowy cobbles, frosted roofs and tiles,
snowy leaves, lit and dark windows, the market's festive cloth). The decorations' own pictures are in
textures_props.py and textures_signs.py. Every picture tiles without seams where the village's did; each function
returns the file name it wrote (as blender_build.save_rgb does). The colours are those plan.json's "materials" asks
for (snow #CDD4DE, slush #9A968F, cobbles #A9ADB4).
"""
import numpy as np

from blender_build import load_rgb, save_rgb

SIZE = 256
SNOW = np.array([0.86, 0.88, 0.92], dtype=np.float32)   # fresh snow in the light (a little brighter than the floor)


def hex_rgb(code):
    return np.array([int(code[i:i + 2], 16) / 255.0 for i in (1, 3, 5)], dtype=np.float32)


def noise(size=SIZE, blur=8.0, seed=0, stretch=1.0):
    """Soft noise in about -1..1 that tiles: white noise blurred by a Gaussian of `blur` pixels through the FFT
    (so it wraps round at the edges). stretch > 1 draws it out along x (wind ripples, needles)."""
    rng = np.random.default_rng(seed)
    white = rng.standard_normal((size, size))
    fy = np.fft.fftfreq(size)[:, None]
    fx = np.fft.fftfreq(size)[None, :]
    gauss = np.exp(-2.0 * np.pi ** 2 * ((blur * stretch * fx) ** 2 + (blur * fy) ** 2))
    soft = np.real(np.fft.ifft2(np.fft.fft2(white) * gauss))
    return (soft / (3.0 * soft.std() + 1e-9)).astype(np.float32)


def fractal(size=SIZE, seed=0, blurs=(40, 14, 5, 1.5), weights=(0.45, 0.3, 0.17, 0.08), stretch=1.0):
    """Several noises of falling size added up: clouds of light and shade at every scale."""
    return sum(w * noise(size, b, seed + i, stretch) for i, (b, w) in enumerate(zip(blurs, weights)))


def smoothstep(edge0, edge1, x):
    t = np.clip((x - edge0) / (edge1 - edge0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def to_mean(rgb, target):
    """Scales a picture so its average colour is `target` (the radar and the bloom are tuned to it)."""
    mean = rgb.reshape(-1, 3).mean(axis=0)
    return np.clip(rgb * (np.asarray(target, dtype=np.float32) / np.maximum(mean, 1e-4)), 0.0, 1.0)


def mix(a, b, t):
    t = np.asarray(t, dtype=np.float32)
    if t.ndim == 2:
        t = t[..., None]
    return a * (1.0 - t) + b * t


# ------------------------------------------------------------------------------------------------ the ground

def snow_rgb(seed=11):
    """Deep fresh snow: soft light and shade, gentle wind ripples, a faint blue in the hollows, a few sparkles."""
    clouds = fractal(seed=seed)
    ripples = np.sin(2 * np.pi * (np.arange(SIZE)[:, None] / (SIZE / 6.0)) + 2.5 * noise(blur=24, seed=seed + 7))
    ripples = ripples * (0.5 + 0.5 * noise(blur=30, seed=seed + 8))
    shade = 1.0 + 0.06 * clouds + 0.018 * ripples
    rgb = np.ones((SIZE, SIZE, 3), dtype=np.float32) * hex_rgb("#CDD4DE") * shade[..., None]
    hollow = np.clip(-clouds, 0.0, 1.0)[..., None]
    rgb += hollow * np.array([-0.025, -0.01, 0.02], dtype=np.float32)       # blue in the hollows
    sparkle = np.random.default_rng(seed).random((SIZE, SIZE)) < 0.0025
    rgb[sparkle] += 0.07
    return to_mean(rgb, hex_rgb("#CDD4DE"))


def snow():
    """christmas_Snow.png: the village floor (Ground_Grass), snowmen, drifts and caps."""
    return save_rgb("christmas_Snow", snow_rgb())


def slush():
    """christmas_Slush.png: the paths (Ground_Dirt), packed grey-brown snow with boot prints, two sled tracks and wet
    patches. The paths' UVs run v along the lane and u across it (6 m a tile), so the tracks are columns."""
    rng = np.random.default_rng(23)
    clouds = fractal(seed=31)
    rgb = np.ones((SIZE, SIZE, 3), dtype=np.float32) * hex_rgb("#9A968F") * (1.0 + 0.09 * clouds)[..., None]
    wet = smoothstep(0.18, 0.35, noise(blur=18, seed=33))
    rgb = mix(rgb, rgb * np.array([0.78, 0.8, 0.84], dtype=np.float32), wet * 0.8)
    trodden = smoothstep(0.1, 0.4, noise(blur=6, seed=35, stretch=0.3))        # streaks along the lane
    rgb = mix(rgb, rgb * 0.9, trodden * 0.5)
    yy, xx = np.mgrid[0:SIZE, 0:SIZE]
    for _ in range(46):                                                      # boot prints: ovals 5 x 13 pixels
        cx, cy = rng.uniform(0, SIZE), rng.uniform(0, SIZE)
        for side in (-1, 1):
            px, py = (cx + side * 4) % SIZE, (cy + side * 9) % SIZE
            dx = (xx - px + SIZE / 2) % SIZE - SIZE / 2
            dy = (yy - py + SIZE / 2) % SIZE - SIZE / 2
            inside = (dx / 2.6) ** 2 + (dy / 6.5) ** 2 < 1.0
            rgb[inside] *= 0.87
    for track in (98, 140):                                                  # two sled runners, ~0.9 m apart
        wobble = (2.0 * np.sin(2 * np.pi * np.arange(SIZE) / SIZE * 2)).astype(int)
        for y in range(SIZE):
            x = track + wobble[y]
            rgb[y, x - 1:x + 2] *= 0.8
            rgb[y, x + 2] = np.minimum(rgb[y, x + 2] * 1.08, 1.0)
    return save_rgb("christmas_Slush", to_mean(rgb, hex_rgb("#9A968F")))


def cobble_snow():
    """christmas_Cobble_Snow.png: the village's cobbles (60%) with snow lying in the joints and a light dusting."""
    stones = load_rgb("village_Ground_Cobble.png")
    lum = stones @ np.array([0.3, 0.59, 0.11], dtype=np.float32)
    joints = smoothstep(np.percentile(lum, 38), np.percentile(lum, 18), lum)
    dust = 0.22 + 0.12 * noise(blur=10, seed=41)
    rgb = mix(stones, SNOW, np.clip(dust + 0.7 * joints, 0.0, 0.95))
    return save_rgb("christmas_Cobble_Snow", to_mean(rgb, hex_rgb("#A9ADB4")))


def frosted_tiles(source, name, snow_part):
    """A marking's tiles (sites, spawns) under a thin layer of snow: `snow_part` of the snow mixed in."""
    rgb = mix(load_rgb(source), snow_rgb(seed=13), snow_part)
    return save_rgb(name, rgb)


# ------------------------------------------------------------------------------------------------ roofs and leaves

def tile_offsets(rows_of, row_px, col_px, seed, spread):
    """A random shift (-spread..spread pixels) for every tile of a roof picture, as a per-pixel array: the tiles
    are row_px high and col_px wide, every other row moved half a tile along (as the village's and the huts'
    roofs are laid), so each tile's snow edge is its own."""
    rng = np.random.default_rng(seed)
    table = rng.uniform(-spread, spread, (SIZE // row_px + 1, SIZE // col_px + 1))
    band = rows_of // row_px
    xx = np.arange(SIZE)[None, :]
    col = ((xx - (band % 2) * (col_px // 2)) % SIZE) // col_px
    return table[band % table.shape[0], col % table.shape[1]]


def frosted_roof(source, name):
    """A roof's tiles under snow: the village roof pictures have a dark line every 32 pixels (rows 31-34, 63-66, ...)
    and tiles 32 pixels wide, every other row half a tile along; v grows up the slope, so snow lies from just under
    the line of the row above down to about the 21st of each row's 28 lit pixels. The edge is ragged, each tile's
    its own (a few pixels up or down), so only the dark row lines and a thin, broken sliver of tile show: about 75%
    snow over all, as white as the ground seen from the street. The dark lines stay, so each house still reads as
    a roof from above and on the radar."""
    tiles = load_rgb(source)
    yy = np.arange(SIZE)[:, None]
    rows = (yy - 3) % 32                                              # 0 just under a dark line, 28..31 the line
    edge = 21.5 + tile_offsets((yy - 3) % SIZE, 32, 32, 53, 3.0) + 4.0 * noise(blur=5, seed=51)
    cover = smoothstep(edge + 1.0, edge - 1.0, rows) * (rows < 28)
    shade = (0.94 + 0.05 * noise(blur=4, seed=52))[..., None]
    rgb = mix(tiles, SNOW * shade, cover * 0.97)
    rgb = mix(rgb, SNOW, 0.15 * (rows < 28))                          # powder on the tile that still shows
    return save_rgb(name, rgb)


def leaves():
    """christmas_Tree_Leaves.png: the village trees' leaves darkened towards pine green (their sides and undersides)."""
    green = load_rgb("village_Tree_Leaves.png")
    lum = (green @ np.array([0.3, 0.59, 0.11], dtype=np.float32))[..., None]
    pine = np.array([0.1, 0.27, 0.14], dtype=np.float32) * lum / max(float(lum.mean()), 1e-3)
    return save_rgb("christmas_Tree_Leaves", mix(green * 0.75, pine, 0.65))


def leaves_snow():
    """christmas_Tree_Leaves_Snow.png: the leaves' upper side under snow, the dark green showing in gaps."""
    green = load_rgb("christmas_Tree_Leaves.png")
    gaps = smoothstep(0.12, 0.3, fractal(seed=61, blurs=(10, 4, 1.5), weights=(0.5, 0.35, 0.15)))
    shade = (0.93 + 0.06 * noise(blur=3, seed=62))[..., None]
    return save_rgb("christmas_Tree_Leaves_Snow", mix(SNOW * shade, green, gaps * 0.9))


# ------------------------------------------------------------------------------------------------ windows, cloth

def windows():
    """The village's window (dark frame and bars, blue-grey panes) three ways: christmas_Window_Lit.png with warm
    panes, its glow christmas_Window_glow.png (the panes bright, the frame black; the material multiplies it by
    #FFB45A) and christmas_Window_Dark.png for rooms with the lights off (the plain window tinted blue-grey).
    Returns (lit, glow, dark)."""
    window = load_rgb("village_Window.png")
    panes = smoothstep(0.04, 0.12, window[..., 2] - window[..., 0])        # glass is bluer than the wood
    yy = np.arange(SIZE)[:, None] / SIZE
    warmth = (0.86 + 0.14 * yy) * (1.0 + 0.05 * noise(blur=20, seed=71))   # a little brighter low down
    lamp = np.array([1.0, 0.8, 0.5], dtype=np.float32) * warmth[..., None]
    lit = mix(window, lamp * 0.92, panes)
    glow = np.array([1.0, 0.93, 0.8], dtype=np.float32) * warmth[..., None] * panes[..., None]
    dark = window * np.array([0.72, 0.78, 0.9], dtype=np.float32)
    return (save_rgb("christmas_Window_Lit", lit), save_rgb("christmas_Window_glow", glow),
            save_rgb("christmas_Window_Dark", dark))


def star_mask(xx, yy, cx, cy, radius, turn=0.0):
    """Pixels inside a five-pointed star (a polar test: the outline's radius at each angle)."""
    angle = np.arctan2(yy - cy, xx - cx) - turn
    r = np.hypot(xx - cx, yy - cy)
    sector = np.abs(((angle * 5 / (2 * np.pi)) % 1.0) - 0.5) * 2         # 1 at a point, 0 between two
    outline = radius * (0.42 + 0.58 * sector ** 1.6)
    return r < outline


def stall_cloth():
    """christmas_Stall_Cloth.png: the old stalls' cloth roofs, deep red with small gold stars and a gold scalloped
    edge along the bottom (every face of the cloth shows the whole picture)."""
    red = np.array([0.55, 0.05, 0.07], dtype=np.float32)
    gold = np.array([0.92, 0.7, 0.24], dtype=np.float32)
    rgb = np.ones((SIZE, SIZE, 3), dtype=np.float32) * red * (1.0 + 0.06 * fractal(seed=81))[..., None]
    yy, xx = np.mgrid[0:SIZE, 0:SIZE].astype(np.float32)
    for row in range(5):
        for col in range(5):
            cx = (col + 0.5 + (0.5 if row % 2 else 0.0)) * SIZE / 5 % SIZE
            cy = 18 + row * 40
            rgb[star_mask(xx, yy, cx, cy, 8.0, turn=np.pi / 2)] = gold
    scallop = (yy - 228) ** 2 + ((xx % 32) - 16) ** 2 < 15 ** 2              # half circles hanging from y = 228
    band = (yy > 214) & (yy < 222)
    rgb[(yy >= 228) & ~scallop] = red * 0.6
    rgb[scallop & (yy >= 228)] = gold * 0.95
    rgb[band] = gold
    return save_rgb("christmas_Stall_Cloth", rgb)
