"""Dresses the Village for Christmas, as Tools/christmas/plan.json says, and saves the result as a new .blend (the
village's own file is never saved):

    blender -b -Y Art/Blender/village_map.blend --python Tools/christmas_dress.py -- Art/Blender/christmas_map.blend
    blender -b -Y Art/Blender/village_closedA.blend --python Tools/christmas_dress.py -- Art/Blender/christmas_closedA.blend --closed A
    blender -b -Y Art/Blender/village_closedB.blend --python Tools/christmas_dress.py -- Art/Blender/christmas_closedB.blend --closed B

Then export them to the game with Tools/export_maps.ps1 christmas. In order:
 1. the village parts the plan names are found by position on the untouched meshes (christmas/dress_refs.py), and
    what the footprint checks measure against is read (christmas/dress_checks.py);
 2. the village is changed: the well and two crates go, the hay cart turns, some windows stay dark, the trees'
    leaves and the hay bales get snowy tops, the walls behind the bombsites get faintly glowing looks of their own,
    and the materials get snowy pictures (christmas/dress_village.py, textures*.py, written to
    Art/Textures/christmas_*.png); a closed version's closing walls become the boundary wall's stone with drifts,
    garlands and wreaths on the players' side (christmas/hand_walls.py);
 3. every decoration of this version is built (christmas/props_market.py, props_village.py, lights.py), each solid
    one first checked against the spawns, the sites, the paths, the doors, the village and the hand walls (a clash
    is printed and the item left out);
 4. the new objects (one per material, named so the game gives colliders only to solid things) are written, the
    crates' tops become snow (Crate_Snow), and the file is saved. The markings TSpawn_Tiles, CTSpawn_Tiles, Site_Tiles, Decal_A and Decal_B keep their names.
"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [os.path.join(HERE, "christmas"), HERE]

import bpy  # noqa: E402

import dress_checks  # noqa: E402
import dress_refs  # noqa: E402
import dress_village  # noqa: E402
import footprints as fp  # noqa: E402
import hand_walls  # noqa: E402
import lights  # noqa: E402
import mats  # noqa: E402
import props_market  # noqa: E402
import props_village  # noqa: E402
import textures_props as tp  # noqa: E402
import textures_signs as ts  # noqa: E402

BUILDERS = {
    "tree_big": props_market.tree_big, "tree_small": props_market.tree_small, "stall": props_market.stall,
    "stall_dress": props_market.stall_dress, "crate": props_market.crate,
    "snowman": props_village.snowman, "presents": props_village.presents, "candy_cane": props_village.candy_cane,
    "sleigh": props_village.sleigh, "lamp": props_village.lamp, "nativity": props_village.nativity,
    "lights_eave": lights.lights_eave, "lights_string": lights.lights_string, "garland": lights.garland,
    "star": lights.star, "wreath": lights.wreath, "snow_drift": lights.snow_drift, "snow_cap": lights.snow_cap,
}
MARKINGS = ("TSpawn_Tiles", "CTSpawn_Tiles", "Site_Tiles", "Decal_A", "Decal_B")


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    out = os.path.abspath(args[0])
    closed = args[args.index("--closed") + 1].upper() if "--closed" in args else None
    version = {"A": "closedA", "B": "closedB", None: "map"}[closed]
    if not os.path.basename(out).startswith("christmas") or os.path.abspath(bpy.data.filepath) == out:
        raise SystemExit("The output must be a new christmas_*.blend, not the village's own file")
    with open(os.path.join(HERE, "christmas", "plan.json"), encoding="utf-8") as file:
        plan = json.load(file)
    markings = {name: len(bpy.data.objects[name].data.polygons) for name in MARKINGS if name in bpy.data.objects}

    refs = dress_refs.find(plan, version)
    check = dress_checks.prepare(plan, version)

    dress_village.edit(plan, version, refs)
    for make in (tp.fir_needles, tp.fir_snow, tp.fir_skirt, tp.hut_planks, tp.hut_roof, tp.candy_cane, tp.gift_paper,
                 tp.palette_picture, ts.signs, ts.shelves):
        make()
    dress_village.restyle(version)
    hand_walls.dress(plan, version)

    items = [item for item in plan["items"] if fp.in_version(item, version)]
    built, skipped = [], []
    for item in items:
        problems = dress_checks.clashes(item, check)
        if problems:
            skipped.append(item["id"])
            print(f"SKIPPED {item['id']} ({item['kind']}): {'; '.join(problems)}")
            continue
        BUILDERS[item["kind"]](item, refs)
        built.append(item["id"])
    counts = mats.finish()
    dress_village.crate_tops()
    dress_village.remove_empty()

    for name, faces in markings.items():
        obj = bpy.data.objects.get(name)
        assert obj is not None and len(obj.data.polygons) == faces, f"marking {name} changed"
    kinds = {}
    for item in items:
        if item["id"] in built:
            kinds[item["kind"]] = kinds.get(item["kind"], 0) + 1
    print(f"BUILT {version}: {len(built)} of {len(items)} items ({', '.join(f'{k} {n}' for k, n in sorted(kinds.items()))})")
    print("OBJECTS:", ", ".join(f"{name} {faces}" for name, faces in sorted(counts.items()) if faces))
    if skipped:
        print("SKIPPED ITEMS:", ", ".join(skipped))
    bpy.context.preferences.filepaths.save_version = 0      # no .blend1 copy of the last run
    bpy.ops.wm.save_as_mainfile(filepath=out)
    print("SAVED", out)


main()
