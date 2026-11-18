"""One small picture of plain colours (Art/Textures/christmas_Palette.png) for the Christmas map's small things:
bulbs, baubles, a snowman's coal and carrot, the sleigh's lacquer, the reindeer, the crib's figures, goods. Each
part's UVs point at the middle of one colour's cell. The game imports a picture named "...Palette..." without
blurring or smaller copies (Assets/Editor/MapImportSettings.cs), so every cell keeps its exact colour; it is used by
several parts, so the export keeps its own name. Plain Python (no Blender needed).
"""

CELLS = 8          # cells a side
CELL_PX = 4        # pixels a cell

# Colours as seen (sRGB 0..1), in cell order (row by row from the bottom left, as UVs count).
COLOURS = [
    # bulbs (they glow in their own colour)
    ("bulb_warm", (1.0, 0.8, 0.52)), ("bulb_red", (1.0, 0.2, 0.14)), ("bulb_green", (0.3, 1.0, 0.35)),
    ("bulb_blue", (0.32, 0.55, 1.0)), ("bulb_gold", (1.0, 0.7, 0.2)), ("bulb_cold", (0.78, 0.9, 1.0)),
    ("lantern", (1.0, 0.76, 0.42)), ("star_gold", (1.0, 0.82, 0.3)),
    # baubles
    ("bauble_red", (0.78, 0.06, 0.08)), ("bauble_gold", (0.88, 0.64, 0.16)), ("bauble_blue", (0.16, 0.32, 0.8)),
    ("bauble_silver", (0.82, 0.84, 0.88)), ("bauble_green", (0.1, 0.5, 0.2)), ("bauble_purple", (0.45, 0.12, 0.55)),
    ("nose_red", (1.0, 0.08, 0.06)), ("ice", (0.8, 0.9, 0.97)),
    # snowmen, ribbons and bows
    ("coal", (0.06, 0.06, 0.07)), ("carrot", (0.95, 0.45, 0.08)), ("scarf_red", (0.72, 0.1, 0.12)),
    ("twig", (0.3, 0.2, 0.12)), ("hat_black", (0.09, 0.09, 0.1)), ("bow_red", (0.82, 0.08, 0.1)),
    ("ribbon_gold", (0.92, 0.72, 0.25)), ("ribbon_silver", (0.85, 0.87, 0.9)),
    # the sleigh and the reindeer
    ("lacquer_red", (0.62, 0.05, 0.06)), ("trim_gold", (0.86, 0.66, 0.22)), ("sack", (0.45, 0.3, 0.17)),
    ("reindeer", (0.42, 0.27, 0.15)), ("reindeer_light", (0.72, 0.6, 0.44)), ("antler", (0.78, 0.68, 0.5)),
    ("harness", (0.6, 0.1, 0.1)), ("seat_green", (0.12, 0.32, 0.18)),
    # lamps, garlands, the crib
    ("iron", (0.1, 0.1, 0.11)), ("garland", (0.11, 0.33, 0.15)), ("berry", (0.85, 0.07, 0.07)),
    ("robe_blue", (0.3, 0.46, 0.82)), ("robe_brown", (0.52, 0.37, 0.23)), ("skin", (0.9, 0.72, 0.58)),
    ("ox", (0.5, 0.42, 0.35)), ("donkey", (0.55, 0.53, 0.5)),
    ("sheep", (0.9, 0.9, 0.86)), ("straw", (0.85, 0.72, 0.38)), ("manger", (0.5, 0.35, 0.2)),
    ("shepherd", (0.42, 0.38, 0.22)), ("white_veil", (0.92, 0.92, 0.9)), ("halo", (1.0, 0.86, 0.4)),
    # goods on the counters and in the crates
    ("gingerbread", (0.6, 0.35, 0.15)), ("icing", (0.97, 0.95, 0.9)), ("wine", (0.5, 0.05, 0.1)),
    ("mug", (0.9, 0.85, 0.75)), ("candle", (0.95, 0.9, 0.75)), ("toy_green", (0.2, 0.5, 0.25)),
    ("toy_blue", (0.2, 0.35, 0.7)), ("toy_yellow", (0.95, 0.8, 0.2)),
    ("apple", (0.75, 0.1, 0.08)), ("parcel", (0.7, 0.55, 0.38)), ("chestnut", (0.4, 0.22, 0.1)),
    ("cookie", (0.85, 0.65, 0.35)), ("toffee", (0.6, 0.12, 0.08)), ("wire", (0.1, 0.18, 0.11)),
    ("wood_dark", (0.3, 0.19, 0.1)), ("snow", (0.86, 0.88, 0.92)),
]
INDEX = {name: i for i, (name, _) in enumerate(COLOURS)}
assert len(COLOURS) <= CELLS * CELLS, "the palette has room for 64 colours"


def uv(name):
    """The UV of the middle of a colour's cell."""
    i = INDEX[name]
    return ((i % CELLS + 0.5) / CELLS, (i // CELLS + 0.5) / CELLS)


def pixels():
    """The palette as rows of pixels, top row first (as blender_build.save_rgb takes them): [[(r, g, b), ...], ...]."""
    size = CELLS * CELL_PX
    rows = []
    for y in range(size):                      # y = 0 is the top row: cell row CELLS - 1
        cell_row = CELLS - 1 - y // CELL_PX
        row = []
        for x in range(size):
            i = cell_row * CELLS + x // CELL_PX
            row.append(COLOURS[i][1] if i < len(COLOURS) else (1.0, 0.0, 1.0))
        rows.append(row)
    return rows
