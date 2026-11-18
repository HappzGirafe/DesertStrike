"""Last checks before the dressing script builds a solid decoration (Tools/christmas_dress.py): the plan was checked
already (check_plan.py: PLAN OK), so these only catch a plan and a village that no longer match. A solid item that
would stand on a spawn's or a bombsite's tiles, a path (unless the plan allows it), in front of a door, through
something solid of the village or another decoration, or in a closed version's hand wall is printed and left out.
Hung decorations (lights, wreaths, caps) are only checked against the hand walls.

prepare() must run on the untouched village: the solid things are named by their numbers there.
"""
import footprints as fp
import geometry as g
import plan_checks as pc

# The barn's big door (planks on its south wall) is not a Door part (as in check_plan.py).
EXTRA_DOORS = [{"part": "barn door", "centre": (84.0, -93.1), "width": 4.0, "out": 270.0}]


def prepare(plan, version):
    """What the checks measure against, read from the untouched village."""
    removed = {n for e in plan["removals"] if fp.in_version(e, version) for n in e["parts"]}
    moved = {n: e for e in plan["moves"] if fp.in_version(e, version) for n in e["parts"]}
    return {"ground": g.ground_areas(), "things": pc.solid_things(removed, moved), "walls": pc.hand_walls(),
            "zones": pc.door_zones(g.buildings(), EXTRA_DOORS), "placed": []}


def clashes(item, data):
    """Why the item cannot go where the plan puts it ([] when it can). A solid item that passes is remembered, so
    later ones are checked against it."""
    found = [text for text in pc.wall_problems(item, data["walls"])]
    poly = fp.footprint(item)
    if not item.get("solid") or poly is None:
        return found
    found += pc.ground_problems(item, poly, data["ground"], data["zones"])
    for thing in data["things"]:
        if not thing["low"] and g.polys_distance(poly, thing["hull"]) == 0.0:
            found.append(f"overlaps {thing['name']}")
    for other, other_poly in data["placed"]:
        if other.get("group") and other.get("group") == item.get("group"):
            continue
        if g.polys_distance(poly, other_poly) == 0.0:
            found.append(f"overlaps item {other['id']}")
    if not found:
        data["placed"].append((item, poly))
    return found
