"""Checks the Christmas plan (Tools/christmas/plan.json) against the village it dresses, and draws it from above:

    blender -b -Y Art/Blender/village_map.blend --python Tools/christmas/check_plan.py -- [picture.png]
    blender -b -Y Art/Blender/village_closedA.blend --python Tools/christmas/check_plan.py -- [picture.png] --version closedA

(--zoom x0 y1 size ppm draws only that square; --perches also lists the perches the village already has.)

Prints every solid decoration that stands on a spawn, a bombsite's floor, a path or in front of a door, every gap
narrower than 3 m it leaves (and every one a moved village part makes), everything that goes through a closed
version's walls, every new perch the decorations let players climb onto (plan_reach.py: steep slopes do not stop
Unity's CharacterController, so only height and distance count), and the walks between the spawns, the market and
the sites before and after (they must not get longer). Nothing in the .blend is changed. The last line says
"PLAN OK" or how many problems there are.
"""
import json
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [HERE, os.path.dirname(HERE)]
import footprints as fp      # noqa: E402
import geometry as g         # noqa: E402
import plan_checks as pc     # noqa: E402
import plan_picture as pp    # noqa: E402
import plan_reach as pr      # noqa: E402

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
version = args[args.index("--version") + 1] if "--version" in args else "map"
picture = next((a for a in args if a.endswith(".png")), None)
with open(os.path.join(HERE, "plan.json"), encoding="utf-8") as file:
    plan = json.load(file)

# The barn's big door (planks on its south wall) is not a Door part.
EXTRA_DOORS = [{"part": "barn door", "centre": (84.0, -93.1), "width": 4.0, "out": 270.0}]

def parts(section):
    """The village parts a plan section names in this version: {name: its entry} (an entry may name several)."""
    return {name: entry for entry in plan.get(section, []) if fp.in_version(entry, version) for name in entry["parts"]}


removed = set(parts("removals"))
moved = parts("moves")          # {part: the move (by, turn, about)}
buildings = g.buildings()
ground = g.ground_areas()
everything = pc.solid_things(set())
things = pc.solid_things(removed, moved)
walls = pc.hand_walls()
zones = pc.door_zones(buildings, EXTRA_DOORS)
items = [item for item in plan["items"] if fp.in_version(item, version)]
shapes = [fp.footprint(item) for item in items]
# On the ground (spawns, sites, paths, doors) an item is its footprint; for gaps and walks, what it takes up at
# body height (the big tree's plinth is a step).
solid = [(item, poly) for item, poly in zip(items, shapes) if item.get("solid") and poly]
bodies = [(item, fp.body(item)) for item, _ in solid]

before = pc.blocked_grid([t["hull"] for t in everything if not t["low"]])
after = pc.blocked_grid([t["hull"] for t in things if not t["low"]] + [poly for _, poly in bodies])
lines, worse = pc.walks(before, after, version)
# What people can walk up to: in a closed version, things on the shut side are only scenery over the wall, so only
# the walls themselves matter for them.
spawns = [pc.PLACES["T spawn"], pc.PLACES["SWAT spawn"]]
seen = pc.reach(after, spawns)
seen_before = pc.reach(before, spawns)

problems, scenery = [], []


def note(item, text):
    """A problem, unless the item's "accepted" notes name it (each note is a piece of the problem's text)."""
    if not any(piece in text for piece in item.get("accepted", [])):
        problems.append(f"{item['id']} ({item['kind']}): {text}")


for (item, poly), (_, body) in zip(solid, bodies):
    if not pc.in_play(seen, poly):
        scenery.append(item["id"])
        continue
    for text in pc.ground_problems(item, poly, ground, zones) + pc.gap_problems(item, body, things, bodies):
        note(item, text)
for item in items:
    for text in pc.wall_problems(item, walls):
        note(item, text)
problems += ["village: " + text for text in pc.moved_problems(everything, things)]
# Perches: what the decorations let players climb onto that they could not reach before (plan_reach.py).
for blame, text in pr.perch_problems(removed, moved, items, seen_before, seen):
    if blame is None:
        problems.append("village: " + text)
    else:
        note(blame, text)
ids = [item["id"] for item in plan["items"]]
problems += [f"id {i} used twice" for i in sorted(set(ids)) if ids.count(i) > 1]

kinds = {}
for item in items:
    kinds[item["kind"]] = kinds.get(item["kind"], 0) + 1
print(f"CHECK {version}: {len(items)} items ({len(solid)} solid): " + ", ".join(f"{k} {n}" for k, n in sorted(kinds.items())))
print("WALKS (before -> after):")
print("\n".join(lines))
if scenery:
    print("OUT OF REACH (scenery beyond the closing walls, gaps not checked):", ", ".join(scenery))
if "--perches" in args:     # the perches the village already has (by plan_reach's model), for comparison
    print("VILLAGE PERCHES (before the decorations):")
    print("\n".join(pr.village_perches(seen_before)))
for text in problems:
    print("PROBLEM", text)

if picture:
    # --zoom x0 y1 size ppm: only that square (left edge, top edge, metres across, pixels a metre).
    zoom = [float(v) for v in args[args.index("--zoom") + 1:args.index("--zoom") + 5]] if "--zoom" in args else None
    canvas = pp.Canvas(zoom[0], zoom[1], zoom[2], int(zoom[3])) if zoom else pp.Canvas()
    canvas.grid(5 if zoom else 10)
    pp.draw_village(canvas, ground, things, buildings)
    for _, zone in zones:
        canvas.outline(zone, (0.95, 0.8, 0.1))
    for wall in walls:
        canvas.polygon(wall["hull"], (0.6, 0.1, 0.6))
    pp.draw_items(canvas, items, shapes)
    canvas.save(os.path.abspath(picture))
    print("PICTURE", picture)
print("PLAN OK" if not problems and not worse else f"PLAN HAS {len(problems)} PROBLEMS{' AND LONGER WALKS' if worse else ''}")
