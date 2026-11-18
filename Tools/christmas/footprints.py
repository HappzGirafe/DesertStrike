"""What each kind of Christmas decoration in plan.json takes up on the ground, seen from above, so the plan can be
checked (Tools/christmas/check_plan.py) and the dressing script builds things the same size. Plain Python: it works
inside Blender and outside it.

Positions are Blender metres in the village file's frame (x east, y north). An item's "rot" is the direction its
front faces, in degrees anticlockwise from +x (east): a stall's counter, a sleigh's nose, a snowman's face.
"""
import math

# Kinds that stand on the ground. "round": a circle of this radius (or "radius" from the item); "rect": the item's
# size [width along its front, depth front to back, height]; "pole": a thin post people walk round, which never
# makes a passage on its own.
KINDS = {
    "tree_big": "round", "tree_small": "round", "snowman": "round", "stall": "rect", "presents": "rect",
    "crate": "rect", "sleigh": "rect", "nativity": "rect", "candy_cane": "pole", "lamp": "pole", "snow_drift": "oval",
}
POLE_RADIUS = {"candy_cane": 0.12, "lamp": 0.18}
# Kinds hung on walls, roofs or wires, or put on top of other things: no footprint of their own.
HUNG = ("wreath", "lights_eave", "lights_string", "star", "snow_cap", "icicles")


def radius(item):
    """The radius of a round item's footprint: a tree's (or its plinth's) base, a snowman's bottom ball."""
    if "plinth" in item:
        return item["plinth"]["radius"]
    if "radius" in item:
        return item["radius"]
    if item["kind"] == "snowman":
        return 0.33 * item["size"]
    if item["kind"] == "tree_small":
        return 0.32 * item["size"]
    return POLE_RADIUS.get(item["kind"], 0.5)


def rect(cx, cy, along, across, facing):
    """A rectangle `along` wide (across the facing direction) and `across` deep (along it), centred on (cx, cy)."""
    f = math.radians(facing)
    fx, fy = math.cos(f), math.sin(f)        # front
    sx, sy = -fy, fx                          # side
    return [(cx + sx * u * along / 2 + fx * v * across / 2, cy + sy * u * along / 2 + fy * v * across / 2)
            for u, v in ((-1, -1), (1, -1), (1, 1), (-1, 1))]


def circle(cx, cy, r, n=16):
    return [(cx + r * math.cos(2 * math.pi * k / n), cy + r * math.sin(2 * math.pi * k / n)) for k in range(n)]


def footprint(item):
    """The item's outline on the ground [(x, y), ...], or None for things hung up or carried by something else.
    A sleigh with reindeer reaches forward over them."""
    shape = KINDS.get(item["kind"])
    x, y, rot = item["x"], item["y"], item.get("rot", 0.0)
    if shape in ("round", "pole"):
        return circle(x, y, radius(item), 16 if shape == "round" else 8)
    if shape == "rect":
        w, d = item["size"][0], item["size"][1]
        if item["kind"] == "sleigh" and item.get("reindeer"):
            reach = item["reindeer_reach"]          # how far in front of the sleigh's middle the team reaches
            back = d / 2
            f = math.radians(rot)
            mid = (reach - back) / 2
            return rect(x + math.cos(f) * mid, y + math.sin(f) * mid, w, reach + back, rot)
        return rect(x, y, w, d, rot)
    if shape == "oval":
        length, width = item["size"][0], item["size"][1]
        f = math.radians(rot)
        return [(x + math.cos(f) * length / 2 * math.cos(a) - math.sin(f) * width / 2 * math.sin(a),
                 y + math.sin(f) * length / 2 * math.cos(a) + math.cos(f) * width / 2 * math.sin(a))
                for a in (2 * math.pi * k / 12 for k in range(12))]
    return None


def body(item):
    """What the item takes up at body height, for the gap and walk checks: the footprint, except the big tree,
    whose plinth (0.35 m) is a step people walk onto; there it is the fir's skirt of lower boughs."""
    if item["kind"] == "tree_big":
        return circle(item["x"], item["y"], item["radius"])
    return footprint(item)


# ------------------------------------------------------------------------------------------------ climbing
# Unity's CharacterController does not slide off slopes steeper than its slopeLimit: a player who lands on a steep
# roof, a fir's tiers or a snowball stays there and may jump again. So every solid surface below counts as one a
# player can stand on, and only height and distance keep him off it (plan_reach.py).

ROOF_EDGE = 0.14      # from the underside of a roof's outer edge (its eave) up to the top of that edge
HUT_EAVE = 2.6        # huts' and the crib's eave: the outer, lowest edge of the roof (its underside)
LAMP_POST_TOP = 2.6   # a lamp's solid post ends in a ball this high; the lantern above it has no collider
CANE_POST_TOP = 1.4   # a candy cane's solid post; the stripes above it and the hook have no collider
TREE_SKIRT = 2.6      # the big tree's lower boughs hang straight down to the plinth from this height
SHOULDER = 1.0        # a snowman's bottom ball: the height a player first lands on


def _surface(poly, entry, top, part):
    """A place a player may stand: its outline from above, the lowest height he must get to (an edge) and the
    highest he can then climb to on it (a roof's ridge, a fir's tip)."""
    return {"poly": poly, "entry": round(entry, 2), "top": round(top, 2), "part": part}


def _front_rect(item, width, depth, out):
    """A rectangle across the item's front, `out` metres in front of its middle."""
    f = math.radians(item.get("rot", 0.0))
    return rect(item["x"] + math.cos(f) * out, item["y"] + math.sin(f) * out, width, depth, item.get("rot", 0.0))


def surfaces(item):
    """Every solid surface of an item a player could stand on (see above), for plan_reach.py."""
    kind, size = item["kind"], item.get("size")
    x, y = item["x"], item["y"]
    if kind == "tree_big":
        p = item["plinth"]
        on_plinth = p["height"] + item.get("gift_height", 0.45)      # gift boxes stand on the plinth's ring
        return [_surface(circle(x, y, p["radius"]), on_plinth, on_plinth, "plinth and gifts"),
                _surface(circle(x, y, item["radius"]), item.get("skirt", TREE_SKIRT), size, "fir")]
    if kind == "tree_small":
        return [_surface(circle(x, y, radius(item)), item.get("skirt", 0.3), size, "fir")]
    if kind == "snowman":
        return [_surface(circle(x, y, radius(item)), SHOULDER, size, "snowballs and hat")]
    if kind in ("presents", "crate"):
        return [_surface(footprint(item), size[2], size[2], "top")]
    if kind == "candy_cane":
        return [_surface(circle(x, y, 0.06, 8), item.get("post_top", CANE_POST_TOP), item.get("post_top", CANE_POST_TOP), "post")]
    if kind == "lamp":
        return [_surface(circle(x, y, 0.08, 8), item.get("post_top", LAMP_POST_TOP), item.get("post_top", LAMP_POST_TOP), "post ball")]
    if kind == "sleigh":
        return [_surface(footprint(item), 1.0, max(size[2], 1.3), "sleigh, sack and reindeer")]
    if kind in ("stall", "nativity"):
        w, d, ridge = size
        eave = item.get("eave", HUT_EAVE) + ROOF_EDGE
        found = [_surface(_front_rect(item, w + 0.4, d + 0.7, 0.15), eave, ridge, "roof")]
        if kind == "nativity":     # the manger, the shepherd and the sheep in front, no taller than this
            found.append(_surface(_front_rect(item, w, 0.8, d / 2 - 0.4), 0.7, 0.7, "front figures"))
        return found
    return []


def is_pole(item):
    return KINDS.get(item["kind"]) == "pole"


def in_version(item, version):
    """Whether the item belongs in this version of the map ("map", "closedA" or "closedB")."""
    if "only_in" in item:
        return version in item["only_in"]
    return version not in item.get("skip_in", [])


def turned(points, move):
    """Points of a village part as a plan "move" leaves them: turned by move["turn"] degrees (anticlockwise) about
    move["about"], then shifted by move["by"] (either may be left out; a bare [dx, dy] is a shift)."""
    if isinstance(move, (list, tuple)):
        move = {"by": move}
    a = math.radians(move.get("turn", 0.0))
    cx, cy = move.get("about", (0.0, 0.0))
    dx, dy = move.get("by", (0.0, 0.0))
    c, s = math.cos(a), math.sin(a)
    return [(cx + (px - cx) * c - (py - cy) * s + dx, cy + (px - cx) * s + (py - cy) * c + dy) for px, py in points]
