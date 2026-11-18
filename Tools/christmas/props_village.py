"""Decorations round the village (Tools/christmas_dress.py): snowmen, piles of presents, candy canes, street lamps,
Santa's sleigh with its reindeer and the nativity crib by the church. Heights follow plan.json's "climbing" rules:
snowmen 1.9 m in all, canes solid up to 1.4 m and lamps up to 2.6 m (the parts above are see-through, no flat top
to stand on), the crib's eave 2.6 m.
"""
import math
import random

from mathutils import Vector

import shapes as sh
from blender_build import UP
from mats import paint, part
from props_market import WALL, Frame, gable_roof, gable_walls, gift_box, underside


def snowman(item, refs):
    """Three snowballs (the bottom one, the footprint's 0.33 x height, half sunk in the snow), coal eyes, mouth and
    buttons, a carrot nose, a red scarf, twig arms and a black top hat; `size` metres to the hat's top."""
    fr = Frame(item)
    h = item["size"]
    r1, r2, r3 = 0.33 * h, 0.21 * h, 0.137 * h
    c1 = fr.at(0, 0, 0.53 * h - r1)                 # the bottom ball's top at 0.53 x height (SHOULDER 1.0 at 1.9 m)
    c2 = fr.at(0, 0, 0.59 * h)
    c3 = fr.at(0, 0, 0.79 * h)
    body = part("Snowman")
    for centre, r in ((c1, r1), (c2, r2), (c3, r3)):
        sh.sphere(body, centre, r, 12, 7, uv_scale=1.0)
    hat = part("Snowman_Hat")
    brim = c3 + UP * (r3 * 0.72)
    paint(hat, hat.cylinder(brim, UP, r3 * 0.95, 0.03, 12, 1.0), "hat_black")
    crown = h - (brim.z - fr.origin.z) - 0.03
    paint(hat, hat.cylinder(brim + UP * 0.03, UP, r3 * 0.62, crown, 12, 1.0), "hat_black")
    paint(hat, hat.cylinder(brim + UP * 0.04, UP, r3 * 0.64, 0.05, 12, 1.0), "scarf_red")
    trim = part("Snowman_Trim")
    face = c3 + fr.front * (r3 * 0.93)
    for side in (-1, 1):
        paint(trim, sh.sphere(trim, face + fr.across * (side * r3 * 0.33) + UP * (r3 * 0.25), 0.028, 5, 3), "coal")
    paint(trim, trim.cone(face, fr.front, 0.035, 0.2, 6, 1.0), "carrot")
    for n in range(5):
        a = math.radians(-50 + 25 * n)
        spot = c3 + (fr.front * math.cos(a) * 0.95 + fr.across * math.sin(a) * 0.95) * r3 - UP * (r3 * 0.35 + 0.03 * math.cos(a))
        paint(trim, sh.sphere(trim, spot, 0.018, 4, 3), "coal")
    for n in range(3):
        a = math.radians(30 - 22 * n)
        spot = c2 + (fr.front * math.cos(a) + UP * math.sin(a)) * (r2 * 0.98)
        paint(trim, sh.sphere(trim, spot, 0.03, 5, 3), "coal")
    # The scarf round the neck: where the middle ball and the head meet (the circle the two spheres share).
    gap = c3.z - c2.z
    lift = (gap * gap + r2 * r2 - r3 * r3) / (2 * gap)
    neck = c2 + UP * lift
    girth = math.sqrt(max(r2 * r2 - lift * lift, 0.01)) + 0.02
    ring = [neck + (fr.front * math.cos(2 * math.pi * k / 10) + fr.across * math.sin(2 * math.pi * k / 10)) * girth
            for k in range(11)]
    paint(trim, sh.tube(trim, ring, 0.055, 5), "scarf_red")
    end = neck + fr.front * (girth * 0.85) + fr.across * (girth * 0.45)
    paint(trim, sh.tube(trim, [end, end + fr.front * 0.06 - UP * 0.3], 0.045, 4), "scarf_red")
    for side in (-1, 1):
        root = c2 + fr.across * (side * r2 * 0.9) + UP * 0.05
        hand = root + fr.across * (side * 0.55) + UP * 0.28
        paint(trim, sh.tube(trim, [root, (root + hand) / 2 + UP * 0.03, hand], 0.022, 4), "twig")
        paint(trim, sh.tube(trim, [hand - fr.across * (side * 0.12) + UP * 0.02, hand + UP * 0.14], 0.012, 3), "twig")


# Presents: boxes as (u from, u to), (v from, v to) of the pile's footprint, (bottom, top) as parts of its height,
# and whether it shows a bow (nothing stands on it).
PILE_BIG = [((0.0, 0.54), (0.0, 1.0), (0.0, 0.52), False), ((0.56, 1.0), (0.0, 0.62), (0.0, 0.46), False),
            ((0.1, 0.5), (0.14, 0.78), (0.52, 1.0), True), ((0.62, 0.94), (0.08, 0.5), (0.46, 0.76), True),
            ((0.58, 0.98), (0.66, 1.0), (0.0, 0.34), True)]
PILE_LOW = [((0.0, 0.6), (0.0, 0.55), (0.0, 1.0), True), ((0.0, 0.5), (0.6, 1.0), (0.0, 0.7), True),
            ((0.62, 1.0), (0.1, 0.7), (0.0, 0.8), True), ((0.6, 0.95), (0.75, 1.0), (0.0, 0.5), True)]


def presents(item, refs):
    """A pile of wrapped presents (Xmas_Gift, solid) filling the item's footprint up to its height; the biggest at
    the bottom, a bow on each."""
    fr = Frame(item)
    w, d, h = item["size"]
    rng = random.Random(item["id"])
    pile = PILE_BIG if h > 0.8 else PILE_LOW
    for n, ((u0, u1), (v0, v1), (z0, z1), bow) in enumerate(pile):
        middle = fr.at((u0 + u1 - 1) / 2 * w, (v0 + v1 - 1) / 2 * d, z0 * h)
        size = ((u1 - u0) * w * 0.97, (v1 - v0) * d * 0.97, (z1 - z0) * h)
        gift_box(middle, fr.across, fr.front, size, (n + rng.randrange(4)) % 4, bow)


def candy_cane(item, refs):
    """A candy-cane post: solid (Candy_Cane) up to post_top, the striped post above it and the hook see-through
    (Candy_Cane_Trim); the hook curls towards `rot`."""
    fr = Frame(item)
    h, post_top = item["size"], item.get("post_top", 1.4)
    r, bend = 0.06, 0.17
    part("Candy_Cane").cylinder(fr.at(0, 0, -0.05), UP, r, post_top + 0.05, 10, 0.6)
    centre = fr.at(0, bend, h - bend - r)
    points = [fr.at(0, 0, post_top - 0.02), fr.at(0, 0, centre.z - fr.origin.z)]
    for k in range(1, 10):
        a = math.pi * k / 9
        points.append(centre - fr.front * (math.cos(a) * bend) + UP * (math.sin(a) * bend))
    points.append(points[-1] - UP * 0.12)
    sh.tube(part("Candy_Cane_Trim"), points, r, 8, 0.6)


def lamp(item, refs):
    """A black iron street lamp: base, post and a ball ending at post_top (Lamp_Post, solid); above it the lantern's
    frame, cap and finial (Lamp_Trim) round its glowing glass (Lamp_Glow), up to `size`; a red bow and a bit of
    garland on the post."""
    fr = Frame(item)
    top, post_top = item["size"], item.get("post_top", 2.6)
    post = part("Lamp_Post")
    paint(post, post.cylinder(fr.at(0, 0, -0.02), UP, 0.16, 0.27, 8, 1.0), "iron")
    paint(post, post.cylinder(fr.at(0, 0, 0.25), UP, 0.11, 0.12, 8, 1.0), "iron")
    paint(post, post.cylinder(fr.at(0, 0, 0.37), UP, 0.055, post_top - 0.37 - 0.17, 8, 1.0), "iron")
    paint(post, sh.sphere(post, fr.at(0, 0, post_top - 0.1), 0.1, 8, 5), "iron")
    trim = part("Lamp_Trim")
    base, roof = post_top + 0.06, top - 0.42
    paint(trim, trim.cylinder(fr.at(0, 0, post_top - 0.04), UP, 0.03, 0.1, 6, 1.0), "iron")
    paint(trim, sh.upright_box(trim, fr.at(0, 0, base), fr.across, fr.front, (0.34, 0.34, 0.04)), "iron")
    for su in (-1, 1):
        for sv in (-1, 1):
            paint(trim, sh.upright_box(trim, fr.at(su * 0.15, sv * 0.15, base + 0.04), fr.across, fr.front,
                                       (0.03, 0.03, roof - base - 0.04)), "iron")
    paint(trim, sh.upright_box(trim, fr.at(0, 0, roof), fr.across, fr.front, (0.42, 0.42, 0.04)), "iron")
    paint(trim, trim.cone(fr.at(0, 0, roof + 0.04), UP, 0.3, 0.24, 4, 1.0), "iron")
    paint(trim, sh.sphere(trim, fr.at(0, 0, top - 0.08), 0.05, 6, 4), "iron")
    glass = part("Lamp_Glow")
    paint(glass, sh.upright_box(glass, fr.at(0, 0, base + 0.04), fr.across, fr.front, (0.26, 0.26, roof - base - 0.04)), "lantern")
    bow = fr.at(0, 0, 2.05) + fr.front * 0.07
    for side in (-1, 1):
        paint(trim, sh.sphere(trim, bow + fr.across * (side * 0.09) + UP * 0.03, 0.08, 5, 3, (1.0, 1.0, 0.55)), "bow_red")
        paint(trim, sh.tube(trim, [bow, bow + fr.across * (side * 0.07) - UP * 0.25], 0.02, 3), "bow_red")
    spiral = [fr.at(math.cos(a) * 0.09, math.sin(a) * 0.09, 1.25 + a * 0.05) for a in [k * 0.9 for k in range(16)]]
    paint(trim, sh.tube(trim, spiral, 0.045, 3, twist=300.0), "garland")


def sleigh(item, refs):
    """Santa's sleigh (Sleigh, solid): a red lacquered body with a curled front and gold trim on gold runners, a
    green seat and a big sack of presents in the back; in front of it the reindeer in harness (Reindeer bodies, legs
    and necks solid up to 1.6 m; heads, antlers and harness see-through), one with a glowing red nose."""
    fr = Frame(item)
    b = part("Sleigh")
    for side in (-1, 1):
        u = side * 0.62
        paint(b, sh.upright_box(b, fr.at(u, -0.2, 0.0), fr.across, fr.front, (0.07, 2.9, 0.07)), "trim_gold")
        curl = [fr.at(u, v, z) for v, z in ((1.2, 0.035), (1.45, 0.1), (1.62, 0.32), (1.6, 0.58), (1.46, 0.7), (1.35, 0.62))]
        paint(b, sh.tube(b, curl, 0.035, 4), "trim_gold")
        for v in (-1.2, -0.2, 0.8):
            paint(b, sh.upright_box(b, fr.at(u, v, 0.07), fr.across, fr.front, (0.06, 0.06, 0.4)), "trim_gold")
        paint(b, sh.upright_box(b, fr.at(side * 0.76, -0.25, 1.1), fr.across, fr.front, (0.05, 2.5, 0.05)), "trim_gold")
    paint(b, sh.upright_box(b, fr.at(0, -0.25, 0.45), fr.across, fr.front, (1.5, 2.5, 0.65)), "lacquer_red")
    dash = [fr.at(0, v, z) for v, z in ((0.9, 0.45), (1.25, 0.45), (1.55, 1.2), (1.38, 1.32), (0.95, 1.1))]
    paint(b, sh.prism(b, dash, fr.across, 1.5), "lacquer_red")
    paint(b, sh.upright_box(b, fr.at(0, -1.38, 1.1), fr.across, fr.front, (1.5, 0.25, 0.46)), "lacquer_red")
    paint(b, sh.upright_box(b, fr.at(0, -1.38, 1.56), fr.across, fr.front, (1.56, 0.29, 0.04)), "trim_gold")
    paint(b, sh.upright_box(b, fr.at(0, -0.2, 1.1), fr.across, fr.front, (1.3, 0.7, 0.15)), "seat_green")
    paint(b, sh.sphere(b, fr.at(0, -0.95, 1.32), 0.45, 10, 6, (0.95, 0.85, 0.62)), "sack")
    gift_box(fr.at(-0.18, -1.0, 1.38), fr.across, fr.front, (0.26, 0.22, 0.22), 0, False)
    gift_box(fr.at(0.2, -0.85, 1.4), fr.across, fr.front, (0.2, 0.2, 0.2), 3, False)
    for n in range(item.get("reindeer", 2)):
        reindeer(fr, (n - (item.get("reindeer", 2) - 1) / 2) * 0.84, 3.6, n == 0)


def reindeer(fr, u, v, glowing):
    """One reindeer standing at (u, v) of the sleigh's frame, facing where it points."""
    body = part("Reindeer")
    paint(body, sh.upright_box(body, fr.at(u, v, 0.85), fr.across, fr.front, (0.4, 1.1, 0.5)), "reindeer")
    paint(body, sh.upright_box(body, fr.at(u, v, 0.8), fr.across, fr.front, (0.34, 0.9, 0.06)), "reindeer_light")
    for du in (-0.12, 0.12):
        for dv in (-0.42, 0.42):
            paint(body, sh.upright_box(body, fr.at(u + du, v + dv, 0.0), fr.across, fr.front, (0.09, 0.09, 0.87)), "reindeer")
    paint(body, sh.tube(body, [fr.at(u, v + 0.45, 1.22), fr.at(u, v + 0.62, 1.38), fr.at(u, v + 0.72, 1.5)], 0.1, 6), "reindeer")
    t = part("Reindeer_Trim")
    head = fr.at(u, v + 0.86, 1.47)
    paint(t, sh.upright_box(t, head, fr.across, fr.front, (0.2, 0.36, 0.2)), "reindeer")
    paint(t, sh.upright_box(t, head + fr.front * 0.2 + UP * 0.02, fr.across, fr.front, (0.15, 0.14, 0.12)), "reindeer_light")
    for side in (-1, 1):
        root = head + fr.across * (side * 0.06) - fr.front * 0.08 + UP * 0.2
        tip = root + fr.across * (side * 0.22) - fr.front * 0.12 + UP * 0.34
        paint(t, sh.tube(t, [root, root + UP * 0.15 + fr.across * (side * 0.08), tip], 0.022, 4), "antler")
        paint(t, sh.tube(t, [root + UP * 0.16 + fr.across * (side * 0.09), root + UP * 0.3 + fr.front * 0.1 + fr.across * (side * 0.08)], 0.016, 3), "antler")
        paint(t, sh.upright_box(t, head + fr.across * (side * 0.13) + UP * 0.14 - fr.front * 0.1, fr.across, fr.front, (0.08, 0.04, 0.1)), "reindeer")
    paint(t, sh.upright_box(t, fr.at(u, v + 0.25, 0.82), fr.across, fr.front, (0.44, 0.08, 0.56)), "harness")
    collar = [fr.at(u + math.cos(a) * 0.15, v + 0.55, 1.3 + math.sin(a) * 0.15) for a in [k * math.pi / 5 for k in range(11)]]
    paint(t, sh.tube(t, collar, 0.03, 4), "harness")
    for side in (-1, 1):
        paint(t, sh.sphere(t, fr.at(u + side * 0.13, v + 0.62, 1.2), 0.035, 5, 3), "trim_gold")
        paint(t, sh.tube(t, [fr.at(u + side * 0.2, v + 0.25, 1.05), fr.at(u * 0.7 + side * 0.15, 1.45, 0.95)], 0.02, 3), "harness")
    paint(t, sh.upright_box(t, fr.at(u, v - 0.58, 1.22), fr.across, fr.front, (0.1, 0.08, 0.14)), "reindeer_light")
    nose = head + fr.front * 0.28 + UP * 0.07
    if glowing:
        glow = part("Reindeer_Nose_Glow")
        paint(glow, sh.sphere(glow, nose, 0.055, 8, 5), "nose_red")
    else:
        paint(t, sh.sphere(t, nose, 0.04, 6, 4), "coal")


def robed(b, fr, u, v, height, radius, robe, head=0.11):
    """A simple figure: a robe (a cone cut off at the shoulders) and a head."""
    paint(b, b.cylinder(fr.at(u, v, 0.0), UP, radius, height - 2 * head, 10, 1.0, top_radius=radius * 0.45), robe)
    paint(b, sh.sphere(b, fr.at(u, v, height - head), head, 8, 5), "skin")


def nativity(item, refs):
    """A nativity crib against the church: a small open stable (plank back and gable walls, a steep snowy roof with
    its eave at 2.6 m and the ridge along the width), straw on the floor, Mary, Joseph, the ox and the donkey at the
    back, the manger, a kneeling shepherd and two sheep at the front (0.7 m at most), two straw bales at the sides,
    a lantern, and a glowing star on a pole over the ridge."""
    fr = Frame(item)
    w, d, ridge = item["size"]
    eave = item.get("eave", 2.6)
    gable_walls(fr, w, d, eave, ridge, "Nativity", front=0.3, back=0.2)
    gable_roof(fr, w, d, eave, ridge, "Nativity_Roof", front=0.3, back=0.2, side=0.2)
    # Inside, the back and side walls glow warm as if the lantern lit them (see-through panels just off the planks,
    # mats.CRIB_GLOW), so the figures stand in front of them as darker shapes.
    lit = part("Nativity_Wall_Glow")
    back, front = -d / 2 + WALL + 0.012, d / 2 - 0.02
    high = lambda v: underside(v, d, eave, ridge, 0.3, 0.2) - 0.06
    sh.upright_box(lit, fr.at(0.0, back, 0.0), fr.across, fr.front, (w - 2 * WALL - 0.05, 0.02, high(back)), 1.5)
    for side in (-1, 1):
        u = side * (w / 2 - WALL - 0.012)
        outline = [fr.at(u, back, 0.0), fr.at(u, front, 0.0), fr.at(u, front, high(front)), fr.at(u, 0.0, ridge - 0.2),
                   fr.at(u, back, high(back))]
        sh.prism(lit, outline, fr.across, 0.02)
    trim = part("Nativity_Trim")
    paint(trim, sh.upright_box(trim, fr.at(0, 0.02, -0.01), fr.across, fr.front, (w - 0.25, d - 0.15, 0.04)), "straw")
    fig = part("Nativity_Figures")
    robed(fig, fr, -0.5, -0.5, 1.05, 0.32, "robe_blue")                   # Mary, kneeling
    paint(fig, sh.sphere(fig, fr.at(-0.5, -0.53, 0.98), 0.13, 8, 5, (1.0, 1.0, 1.1)), "white_veil")
    robed(fig, fr, 0.55, -0.55, 1.6, 0.3, "robe_brown")                   # Joseph
    paint(trim, sh.tube(trim, [fr.at(0.85, -0.45, 0.0), fr.at(0.88, -0.45, 1.75)], 0.025, 4), "manger")
    paint(fig, sh.upright_box(fig, fr.at(-1.35, -0.6, 0.0), fr.across, fr.front, (0.5, 0.9, 0.55)), "ox")
    paint(fig, sh.upright_box(fig, fr.at(-1.35, -0.05, 0.42), fr.across, fr.front, (0.3, 0.3, 0.3)), "ox")
    for side in (-1, 1):
        paint(trim, sh.tube(trim, [fr.at(-1.35 + side * 0.1, -0.05, 0.7), fr.at(-1.35 + side * 0.25, -0.02, 0.85)], 0.02, 3), "icing")
    paint(fig, sh.upright_box(fig, fr.at(1.4, -0.6, 0.45), fr.across, fr.front, (0.35, 0.85, 0.45)), "donkey")
    for dv in (-0.3, 0.3):
        paint(fig, sh.upright_box(fig, fr.at(1.4, -0.6 + dv, 0.0), fr.across, fr.front, (0.25, 0.08, 0.46)), "donkey")
    paint(fig, sh.upright_box(fig, fr.at(1.4, -0.12, 0.85), fr.across, fr.front, (0.2, 0.32, 0.38)), "donkey")
    for side in (-1, 1):
        paint(trim, sh.upright_box(trim, fr.at(1.4 + side * 0.07, -0.18, 1.22), fr.across, fr.front, (0.05, 0.04, 0.18)), "donkey")
    paint(fig, sh.upright_box(fig, fr.at(0.0, 0.35, 0.0), fr.across, fr.front, (0.9, 0.5, 0.45)), "manger")
    paint(trim, sh.upright_box(trim, fr.at(0.0, 0.35, 0.45), fr.across, fr.front, (0.8, 0.4, 0.06)), "straw")
    paint(trim, sh.sphere(trim, fr.at(0.0, 0.35, 0.53), 0.12, 8, 4, (1.6, 0.8, 0.6)), "white_veil")
    paint(trim, sh.sphere(trim, fr.at(0.17, 0.35, 0.56), 0.06, 6, 4), "skin")
    glow = part("Nativity_Glow")
    paint(glow, sh.sphere(glow, fr.at(0.17, 0.35, 0.68), 0.11, 8, 3, (1.0, 1.0, 0.2)), "halo")
    robed(fig, fr, -0.95, 0.75, 0.7, 0.25, "shepherd", head=0.1)          # the shepherd, kneeling
    for u in (0.75, 1.1):
        paint(fig, sh.upright_box(fig, fr.at(u, 0.8, 0.15), fr.across, fr.front, (0.3, 0.5, 0.3)), "sheep")
        paint(fig, sh.upright_box(fig, fr.at(u, 1.08, 0.33), fr.across, fr.front, (0.14, 0.16, 0.16)), "coal")
    for side in (-1, 1):
        paint(fig, sh.upright_box(fig, fr.at(side * (w / 2 - 0.35), 0.5, 0.0), fr.across, fr.front, (0.45, 0.9, 0.5)), "straw")
    # The lantern hangs from the roof over the front, big enough to read from the street (it lights nothing: the
    # crib's walls and figures glow faintly instead, mats.FIGURE_GLOW).
    lantern = fr.at(0.0, d / 2 - 0.18, 2.25)
    paint(trim, sh.tube(trim, [lantern + UP * 0.3, fr.at(0.0, d / 2 - 0.18, underside(d / 2 - 0.18, d, eave, ridge, 0.3, 0.2) + 0.05)], 0.012, 3), "iron")
    paint(glow, sh.upright_box(glow, lantern, fr.across, fr.front, (0.22, 0.22, 0.3)), "lantern")
    pole_base = fr.at(0.0, 0.0, ridge + 0.1)
    paint(trim, sh.tube(trim, [pole_base, pole_base + UP * 0.85], 0.03, 4), "manger")
    for facing in (fr.front, fr.across):
        paint(glow, sh.star(glow, pole_base + UP * 1.1, facing, 0.3, 0.45, 0.07), "star_gold")
