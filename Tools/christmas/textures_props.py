"""Pictures for the Christmas decorations (written to Art/Textures by Tools/christmas_dress.py): fir needles with and
without snow, the big tree's snow-laden skirt, the huts' pale planks and snowy roofs, candy-cane stripes, gift paper,
the palette of plain colours, the village pictures the plan only tints (bark, hay, crates, chimney caps) and the
barn's frosted planks behind site A. See textures.py for the helpers.
"""
import numpy as np

import palette
from blender_build import load_rgb, save_rgb, tinted_texture
from textures import SIZE, SNOW, fractal, mix, noise, smoothstep, tile_offsets

NEEDLE = np.array([0.07, 0.2, 0.1], dtype=np.float32)


def needles_rgb(seed):
    """Dark fir needles: fine streaks across the bough (along x) over darker hollows between the boughs."""
    streaks = noise(blur=1.2, seed=seed, stretch=4.0)
    boughs = noise(blur=9, seed=seed + 1, stretch=2.5)
    shade = 0.85 + 0.35 * streaks + 0.25 * boughs
    rgb = NEEDLE * shade[..., None]
    tips = smoothstep(0.35, 0.6, streaks) * 0.5
    return mix(rgb, np.array([0.16, 0.34, 0.17], dtype=np.float32), tips)


def fir_needles():
    """christmas_Fir_Needles.png: plain needles (the big tree's hanging lower boughs, garlands, wreaths)."""
    return save_rgb("christmas_Fir_Needles", needles_rgb(91))


def fir_snow():
    """christmas_Fir.png: the firs' tiers, needles with snow lying in clumps along the boughs (about a quarter)."""
    rgb = needles_rgb(93)
    clumps = fractal(seed=95, blurs=(10, 4, 1.5), weights=(0.55, 0.3, 0.15), stretch=2.2)
    cover = smoothstep(0.1, 0.24, clumps)
    shade = (0.9 + 0.08 * noise(blur=3, seed=97))[..., None]
    return save_rgb("christmas_Fir", mix(rgb, SNOW * shade, cover * 0.95))


def fir_skirt():
    """christmas_Fir_Skirt.png: the big tree's lowest boughs (its skirt and the fringe over it), laden with snow:
    needles grey with hoarfrost under snow lying in long clumps along the boughs, about three quarters of it, the
    green showing in patches. A player in front of the tree is dark against it at night, as against the snow (the
    gameplay review asked for 2:1 or more): with plain needles he was dark on dark, and with half the skirt under
    snow (fix round 1) still only about 1.5:1 where the moon does not reach."""
    rgb = mix(needles_rgb(99), np.array([0.55, 0.63, 0.62], dtype=np.float32), 0.45)   # hoarfrost on the needles
    clumps = fractal(seed=111, blurs=(10, 4, 1.5), weights=(0.55, 0.3, 0.15), stretch=2.2)
    cover = smoothstep(-0.22, -0.1, clumps)
    shade = (0.9 + 0.08 * noise(blur=3, seed=113))[..., None]
    return save_rgb("christmas_Fir_Skirt", mix(rgb, SNOW * shade, cover * 0.95))


def hut_planks():
    """christmas_Hut_Planks.png: the huts' walls and counters, the village's planks (their light and shade, the dark
    joints) as pale spruce boards touched with frost. Dark brown planks were as dark as a player's clothes at night;
    these keep players standing in front of a hut about twice as dark as the wall (the gameplay review)."""
    planks = load_rgb("village_Wood_Planks.png")
    light = planks @ np.array([0.3, 0.59, 0.11], dtype=np.float32)
    light = light / max(float(light.mean()), 1e-3)
    spruce = light[..., None] * np.array([0.76, 0.64, 0.48], dtype=np.float32)
    return save_rgb("christmas_Hut_Planks", mix(spruce, SNOW, 0.12))


def hut_roof():
    """christmas_Hut_Roof.png: a hut's (and the crib's) roof. The top three quarters (v 0.25..1) are dark wooden
    shingles in rows of 24 pixels under snow down to about the 17th of each row's 22 lit pixels, the edge ragged
    shingle by shingle (as on the houses' roofs: only the dark row lines and a broken sliver of wood show, so a hut
    reads as a snowy roof from the street and still as a roof from above and on the radar); the bottom quarter is
    plain boards for the roof's underside and edges (the roof's UVs pick the part, see shapes.slab)."""
    yy = np.arange(SIZE)[:, None]
    grain = 0.85 + 0.25 * noise(blur=2, seed=103, stretch=8)
    shingles = np.array([0.4, 0.25, 0.14], dtype=np.float32) * grain[..., None]
    offset = ((yy // 24) % 2) * 16
    joints = ((np.arange(SIZE)[None, :] + offset) % 32) < 2
    shingles = np.where(joints[..., None], shingles * 0.6, shingles)
    rows = yy % 24                                          # 0 just under the row above, 22..23 the dark line
    edge = 17.0 + tile_offsets(yy, 24, 32, 105, 2.5) + 3.0 * noise(blur=5, seed=104)
    cover = np.clip((edge - rows) / 1.5, 0.0, 1.0) * (rows < 22)
    snow = SNOW * (0.93 + 0.05 * fractal(seed=101))[..., None]
    rgb = mix(shingles, snow, cover * 0.97)
    rgb = mix(rgb, SNOW, 0.12 * (rows < 22))                 # powder on the wood that still shows
    rgb = np.where((rows >= 22)[..., None], shingles * 0.5, rgb)
    boards = np.array([0.36, 0.23, 0.13], dtype=np.float32) * grain[..., None]
    rgb[192:] = boards[192:]
    rgb[192:, ::32] *= 0.6
    return save_rgb("christmas_Hut_Roof", rgb)


def candy_cane():
    """christmas_Candy_Cane.png: diagonal red and white stripes; wrapped round a post (u once round, v along it)
    they make a spiral. 128 pixels, a stripe pair every 32, so it tiles both ways."""
    size = 128
    yy, xx = np.mgrid[0:size, 0:size]
    red = ((xx + yy) % 32) < 13
    rgb = np.where(red[..., None], np.array([0.8, 0.07, 0.09]), np.array([0.95, 0.93, 0.9])).astype(np.float32)
    thin = ((xx + yy) % 32 >= 19) & ((xx + yy) % 32 < 22)
    rgb[thin] = np.array([0.75, 0.15, 0.12], dtype=np.float32)
    return save_rgb("christmas_Candy_Cane", rgb)


# Gift paper: four papers in the picture's quarters, a box's face shows one whole quarter (props_village.py).
GIFT_PAPERS = [((0.72, 0.06, 0.08), (0.95, 0.76, 0.26)),      # red with a gold ribbon (bottom left)
               ((0.1, 0.42, 0.2), (0.85, 0.1, 0.12)),          # green with red (bottom right)
               ((0.88, 0.66, 0.2), (0.75, 0.06, 0.08)),        # gold with red (top left)
               ((0.15, 0.27, 0.66), (0.88, 0.9, 0.94))]        # blue with silver (top right)


def gift_paper():
    """christmas_Gift.png: wrapping paper in four quarters, each with small dots and a ribbon cross."""
    rgb = np.zeros((SIZE, SIZE, 3), dtype=np.float32)
    half = SIZE // 2
    yy, xx = np.mgrid[0:half, 0:half]
    for k, (paper, ribbon) in enumerate(GIFT_PAPERS):
        tile = np.ones((half, half, 3), dtype=np.float32) * np.array(paper, dtype=np.float32)
        dots = ((xx % 16 - 8) ** 2 + (yy % 16 - 8) ** 2 < 5) & (((xx // 16) + (yy // 16)) % 2 == 0)
        tile[dots] = tile[dots] * 0.6 + np.array(ribbon, dtype=np.float32) * 0.4
        band = (np.abs(xx - half / 2) < 9) | (np.abs(yy - half / 2) < 9)
        tile[band] = np.array(ribbon, dtype=np.float32)
        edge = (np.abs(xx - half / 2) == 9) | (np.abs(yy - half / 2) == 9)
        tile[edge] *= 0.7
        row = 1 - k // 2                                         # top-first rows: quarters 2, 3 are on top
        rgb[row * half:(row + 1) * half, (k % 2) * half:(k % 2 + 1) * half] = tile
    return save_rgb("christmas_Gift", rgb)


def gift_uv(k, u, v):
    """Where a point (u, v in 0..1 on one face) of gift paper k lands in christmas_Gift.png (a 2 % margin keeps the
    quarters apart when the picture is blurred)."""
    return (0.5 * (k % 2) + 0.01 + 0.48 * u, 0.5 * (k // 2) + 0.01 + 0.48 * v)


def palette_picture():
    """christmas_Palette.png from palette.py."""
    return save_rgb("christmas_Palette", np.array(palette.pixels(), dtype=np.float32))


def barn_frost():
    """christmas_Barn_Frost.png: the barn's red planks (village_Barn_Red.png) under hoarfrost, for its north and west
    walls behind site A (Barn_Red_Lit, which also glows faintly in this picture's colours, mats.BARN_GLOW): about a
    quarter pale frost over all, a little more in the dark joints between the planks, so the wall stays a red barn
    but a player in front of it is a dark shape (the gameplay review, fix round 2)."""
    planks = load_rgb("village_Barn_Red.png")
    light = planks @ np.array([0.3, 0.59, 0.11], dtype=np.float32)
    joints = smoothstep(np.percentile(light, 25), np.percentile(light, 6), light)
    cover = 0.22 + 0.06 * noise(blur=8, seed=121) + 0.12 * joints
    return save_rgb("christmas_Barn_Frost", mix(planks, np.array([0.8, 0.84, 0.88], dtype=np.float32), cover))


def village_tints():
    """The village pictures the plan only changes a little: {material: file}."""
    # The hay all over with a faint frost: the snow lies only on the bales' tops (Hay_Snow, dress_village.edit). A
    # snowy upper half of the picture made a hard grey line across every face, the grey half flipping from bale to
    # bale with their UVs.
    hay = mix(load_rgb("village_Hay.png"), SNOW, 0.06)
    stone = load_rgb("village_Wall_Stone.png")
    # The crates paler and touched with frost (and glowing faintly, mats.CRATE_GLOW): stacked on site B they were the
    # background of a player there, as dark as his clothes (fix round 2). Their tops are snow (Crate_Snow).
    crate = mix(load_rgb("village_Crate_Wood.png") * 1.12, SNOW, 0.15)
    return {
        "Tree_Bark": tinted_texture("village_Tree_Bark.png", "christmas_Tree_Bark", (0.75, 0.75, 0.75)),
        "Crate_Wood": save_rgb("christmas_Crate_Wood", crate),
        "Hay": save_rgb("christmas_Hay", hay),
        "Chimney_Cap": save_rgb("christmas_Chimney_Cap", mix(stone, np.ones(3, dtype=np.float32), 0.6)),
    }
