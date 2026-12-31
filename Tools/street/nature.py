"""What grows on the Street map: the orchards' apple trees, poplars behind the walls, bushes to hide in, grass,
sunflowers and other flowers. Leaves have no collider (people walk and bullets fly through them), trunks do.
"""
import math
import random

from .kit import UP, Vector, recipe


def _branch(m, look, start, end, thick, thin, bend=0.12, seed=0):
    dice = random.Random(seed)
    start, end = Vector(start), Vector(end)
    middle = (start + end) / 2 + Vector((dice.uniform(-bend, bend), dice.uniform(-bend, bend), bend * 0.6))
    m.tube(look, [start, middle, end], [thick, (thick + thin) / 2, thin], 5)


def _within(spots, squash):
    """A test for points: well inside one of these balls (centre, radius)."""
    return lambda p: any(Vector((p.x - c[0], p.y - c[1], (p.z - c[2]) / squash)).length < r * 0.87 for c, r in spots)


def apple_tree(m, seed=1, high=4.3, wide=1.0, apples=11, fruit="apple"):
    """An old apple tree, its trunk painted white with lime against the sun, as in every orchard in Ukraine."""
    dice = random.Random(seed)
    lean = Vector((dice.uniform(-0.12, 0.12), dice.uniform(-0.12, 0.12), 0.0))
    fork = 1.55 + dice.uniform(-0.1, 0.12)
    m.tube("whitewash", [(0, 0, -0.1), (0, 0, 0.12), tuple(lean * 0.6 + UP * 1.0)], [0.27, 0.2, 0.165], 7)
    m.tube("bark", [tuple(lean * 0.6 + UP * 0.98), tuple(lean + UP * fork)], [0.16, 0.14], 7)
    top = lean + UP * fork
    crown = []
    turn = dice.uniform(0, math.pi)
    for k in range(5):
        a = turn + 2 * math.pi * k / 5 + dice.uniform(-0.2, 0.2)
        far = wide * dice.uniform(0.95, 1.2)
        spot = Vector((math.cos(a) * far, math.sin(a) * far, 2.95 + dice.uniform(-0.1, 0.3))) + lean
        crown.append((spot, wide * dice.uniform(0.92, 1.12)))
        _branch(m, "bark", top - UP * 0.08, spot - UP * 0.1, 0.085, 0.03, seed=seed * 10 + k)
    crown.append((lean + Vector((0, 0, high - 0.85)), wide * 1.15))
    _branch(m, "bark", top - UP * 0.08, lean + UP * (high - 1.0), 0.1, 0.04, seed=seed)
    for n, (spot, r) in enumerate(crown):
        m.ball("~@village_Tree_Leaves/1.6", spot, r, 2, (1.0, 1.0, 0.78), 0.09, seed * 100 + n, _within(crown[:n] + crown[n + 1:], 0.78))
    for n in range(apples):
        spot, r = crown[n % len(crown)]
        a, h = dice.uniform(0, 2 * math.pi), dice.uniform(-0.75, 0.25)
        flat = math.sqrt(1 - h * h) * r * 1.0
        away = spot + Vector((math.cos(a) * flat, math.sin(a) * flat, h * r * 0.78))
        m.ball("~" + fruit, away, 0.095, 1, hide=lambda p: (p - away).dot(away - spot) < 0)


def poplar(m, high=11.0, seed=1):
    """A tall narrow poplar (they stand behind the walls)."""
    m.tube("bark", [(0, 0, -0.1), (0, 0, high * 0.35)], [0.24, 0.16], 6)
    m.ball("~@village_Tree_Leaves/2.2", (0, 0, high * 0.57), 1.0, 2, (1.2, 1.2, high * 0.43), 0.09, seed)


def round_tree(m, high=6.5, seed=1):
    """A lime or chestnut tree along the street."""
    m.tube("bark", [(0, 0, -0.1), (0, 0, 0.3), (0.05, 0.02, high * 0.45)], [0.3, 0.2, 0.14], 7)
    dice = random.Random(seed)
    crown = []
    for k in range(6):
        a = 2 * math.pi * k / 5
        spot = (0, 0, high - 1.4) if k == 5 else (math.cos(a) * 1.15, math.sin(a) * 1.15, high * 0.56 + dice.uniform(-0.2, 0.3))
        crown.append((spot, 1.55 + dice.uniform(-0.15, 0.15)))
    for k, (spot, r) in enumerate(crown):
        m.ball("~@village_Tree_Leaves/2", spot, r, 2, (1, 1, 0.92), 0.08, seed * 70 + k, _within(crown[:k] + crown[k + 1:], 0.92))


def bush(m, seed=1, size=1.0, flowers=None):
    """A bush one can hide in."""
    dice = random.Random(seed)
    spots = [(0, 0, 0.62 * size, 0.8 * size)] + [(math.cos(a) * 0.62 * size, math.sin(a) * 0.62 * size, 0.46 * size, 0.6 * size)
                                                   for a in (dice.uniform(0, 1) + 2 * math.pi * k / 4 for k in range(4))]
    balls = [((x, y, z), r) for x, y, z, r in spots]
    for n, (spot, r) in enumerate(balls):
        inside = _within(balls[:n] + balls[n + 1:], 0.9)
        m.ball("~@village_Tree_Leaves/1.4", spot, r, 2, (1, 1, 0.9), 0.1, seed * 30 + n, lambda p: p.z < 0 or inside(p))
    if flowers:
        for n in range(14):
            x, y, z, r = spots[n % 5]
            a, h = dice.uniform(0, 2 * math.pi), dice.uniform(0.0, 0.8)
            f = math.sqrt(1 - h * h) * r
            way = Vector((math.cos(a) * f, math.sin(a) * f, h * r * 0.9))
            at = Vector((x, y, z)) + way
            m.ball("~" + flowers, at, 0.07, 1, hide=lambda p: (p - at).dot(way) < 0)


def _blade(m, look, x, y, a, high, wide, lean):
    r = Vector((math.cos(a), math.sin(a), 0))
    out = Vector((-r.y, r.x, 0)) * lean
    p = [Vector((x, y, 0)) - r * wide / 2, Vector((x, y, 0)) + r * wide / 2, Vector((x, y, high)) + out]
    m.leaf(look, p)


def tuft(m, seed=1, blades=9, high=0.38, look="grass"):
    dice = random.Random(seed)
    for _ in range(blades):
        a, far = dice.uniform(0, 2 * math.pi), dice.uniform(0, 0.16)
        _blade(m, "~" + look, math.cos(a) * far, math.sin(a) * far, dice.uniform(0, math.pi), high * dice.uniform(0.6, 1.1), 0.06, dice.uniform(-0.16, 0.16))


def flowers(m, seed=1, colours=("flower_red", "flower_yellow", "flower_white"), many=9, high=0.42):
    """A clump of garden flowers."""
    dice = random.Random(seed)
    for n in range(many):
        a, far = dice.uniform(0, 2 * math.pi), math.sqrt(dice.uniform(0, 1)) * 0.42
        x, y, z = math.cos(a) * far, math.sin(a) * far, high * dice.uniform(0.7, 1.15)
        _blade(m, "~leaf", x, y, dice.uniform(0, math.pi), z, 0.05, 0.0)
        _blade(m, "~leaf_dark", x, y, dice.uniform(0, math.pi), z * 0.55, 0.08, 0.14)
        m.cylinder("~" + colours[n % len(colours)], (x, y, z - 0.02), (dice.uniform(-0.3, 0.3), dice.uniform(-0.3, 0.3), 1), 0.045, 0.045, sides=6, top=0.075, caps=(False, True))
        m.cylinder("~flower_yellow" if colours[n % len(colours)] != "flower_yellow" else "~soil", (x, y, z + 0.015), (0, 0, 1), 0.03, 0.025, sides=5, top=0.0, caps=(False, False))


def sunflowers(m, seed=1, many=4):
    """Sunflowers taller than a man, their heads towards the sun (-y)."""
    dice = random.Random(seed)
    for n in range(many):
        x, y, z = (n - (many - 1) / 2) * 0.5 + dice.uniform(-0.1, 0.1), dice.uniform(-0.16, 0.16), dice.uniform(1.55, 2.05)
        m.tube("~leaf_dark", [(x, y, 0), (x + 0.03, y, z * 0.6), (x, y - 0.05, z)], 0.025, 4)
        for k in range(5):
            h = z * (0.25 + 0.13 * k)
            a = dice.uniform(0, 2 * math.pi)
            r = Vector((math.cos(a), math.sin(a), 0))
            s = Vector((-r.y, r.x, 0)) * 0.12
            c = Vector((x, y, h))
            m.leaf("~leaf", [c, c + r * 0.18 + s + UP * 0.04, c + r * 0.4 - UP * 0.08, c + r * 0.18 - s + UP * 0.04])
        face = Vector((dice.uniform(-0.25, 0.25), -1.0, -0.25)).normalized()
        head = Vector((x, y - 0.06, z))
        m.cylinder("~sunflower", head, face, 0.2, 0.03, sides=12)
        m.cylinder("~wood_dark", head + face * 0.028, face, 0.105, 0.03, sides=9)
        m.cylinder("~leaf_dark", head - face * 0.03, face, 0.07, 0.04, sides=6, top=0.12)


def register():
    for n, (seed, high, wide, apples, fruit) in enumerate(((3, 4.3, 1.0, 14, "apple"), (7, 4.7, 1.08, 16, "apple"), (12, 4.0, 0.95, 14, "apple_green")), 1):
        recipe(f"Tree_Apple_{'ABC'[n - 1]}", apple_tree, seed=seed, high=high, wide=wide, apples=apples, fruit=fruit)
    recipe("Tree_Poplar", poplar, high=11.5, seed=2)
    recipe("Tree_Lime", round_tree, high=6.6, seed=4)
    recipe("Bush_Leaves_A", bush, seed=2)
    recipe("Bush_Leaves_B", bush, seed=5, size=1.2)
    recipe("Bush_Leaves_Rose", bush, seed=8, size=0.85, flowers="flower_red")
    recipe("Grass_Leaves_A", tuft, seed=1)
    recipe("Grass_Leaves_B", tuft, seed=2, blades=12, high=0.5)
    recipe("Grass_Leaves_Dry", tuft, seed=3, blades=10, high=0.6, look="leaf_dry")
    recipe("Flowers_Leaves_A", flowers, seed=1)
    recipe("Flowers_Leaves_B", flowers, seed=2, colours=("flower_blue", "flower_white", "rubber_pink"))
    recipe("Sunflowers_Leaves", sunflowers, seed=4)
