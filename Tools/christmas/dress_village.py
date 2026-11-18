"""The changes the Christmas plan makes to the village itself (Tools/christmas_dress.py): the parts it removes (the
market well, the two 1.2 m crates), the hay cart it turns, the windows it leaves dark (split off into Window_Dark),
the trees' leaves split into their snowy upper side (Tree_Leaves_Snow) and the rest, the hay's snowy tops (Hay_Snow)
split from its sides, the faces behind the bombsites that glow faintly at night (Wall_Stone_Lit: the church's south
and east faces and its tower's south face behind site B; Barn_Red_Lit: the barn's north and west walls behind site A;
see mats.CHURCH_GLOW),
the crates' snowy tops (Crate_Snow), and every village material it restyles for a snowy night (plan.json
"materials"; the closed versions' closing walls in hand_walls.py). Object names stay as they were: the game reads the
markings (TSpawn_Tiles, CTSpawn_Tiles, Site_Tiles, Decal_A, Decal_B) by name. The split-off parts keep solid names
and their faces stay where they were, so the colliders do not change.
"""
import math

import bmesh
import bpy
from mathutils import Matrix, Vector

import footprints as fp
import hand_walls
import mats
import textures as tx
import textures_props as tp

SNOW_UP = 0.3      # leaves' faces turned up more than this (the normal's z) carry snow
HAY_UP = 0.7       # the hay's faces turned up more than this (its bales' and the cart load's tops) carry snow
# The faces behind the bombsites: (the box their middles lie in: x from, x to, y from, y to; the flat directions they
# look to). Village parts Wall_Stone#2 (the church's nave), #3 (its tower) and Barn_Red#0. From the market lane a
# player on site B is seen against the church's south wall or, further north-east, its east gable.
CHURCH = [((6.9, 21.1, -20.1, -11.9), [(0.0, -1.0)]), ((20.9, 21.1, -20.1, -11.9), [(1.0, 0.0)]),
          ((2.9, 7.1, -18.1, -13.9), [(0.0, -1.0)])]
BARN = [((76.9, 91.1, -93.1, -82.9), [(0.0, 1.0), (-1.0, 0.0)])]


def _split_off(obj, keep_faces, name):
    """A copy of obj named `name` holding only the faces keep_faces(face) picks; those faces leave obj."""
    copy = obj.copy()
    copy.data = obj.data.copy()
    copy.name = copy.data.name = name
    for collection in obj.users_collection:
        collection.objects.link(copy)
    for target, keep in ((copy, True), (obj, False)):
        bm = bmesh.new()
        bm.from_mesh(target.data)
        bm.normal_update()
        bm.faces.ensure_lookup_table()
        gone = [f for f in bm.faces if keep_faces(f) != keep]
        bmesh.ops.delete(bm, geom=gone, context="FACES")
        loose = [v for v in bm.verts if not v.link_faces]
        bmesh.ops.delete(bm, geom=loose, context="VERTS")
        bm.to_mesh(target.data)
        bm.free()
        target.data.update()
    return copy


def _facing(obj, places):
    """Picks an object's faces whose middle lies in one of the places' boxes (x from, x to, y from, y to) and that
    look to one of that place's flat directions (x, y), for _split_off."""
    world = obj.matrix_world
    rot = world.to_3x3()

    def keep(face):
        c = world @ face.calc_center_median()
        n = (rot @ face.normal).normalized()
        return any(x0 <= c.x <= x1 and y0 <= c.y <= y1 and any(n.x * dx + n.y * dy > 0.9 for dx, dy in directions)
                   for (x0, x1, y0, y1), directions in places)
    return keep


def edit(plan, version, refs):
    """Removes, turns and splits the referenced parts (refs from dress_refs.find, on the untouched meshes)."""
    removed = [n for e in plan["removals"] if fp.in_version(e, version) for n in e["parts"]]
    moves = [e for e in plan["moves"] if fp.in_version(e, version)]
    dark = [w["part"] for w in plan["dark_windows"]]
    # The dark windows first, by vertex index on the untouched Window mesh.
    window = bpy.data.objects["Window"]
    dark_verts = {i for name in dark for i in refs[name]["verts"]}
    _split_off(window, lambda f: all(v.index in dark_verts for v in f.verts), "Window_Dark")
    # Turns, then removals, object by object (indices stay valid until something is deleted).
    for obj_name in sorted({refs[n]["object"] for n in removed + [p for m in moves for p in m["parts"]]}):
        obj = bpy.data.objects[obj_name]
        bm = bmesh.new()
        bm.from_mesh(obj.data)
        bm.verts.ensure_lookup_table()
        for move in moves:
            cx, cy = move.get("about", (0.0, 0.0))
            dx, dy = move.get("by", (0.0, 0.0))
            turn = (Matrix.Translation((cx + dx, cy + dy, 0)) @ Matrix.Rotation(math.radians(move.get("turn", 0.0)), 4, "Z")
                    @ Matrix.Translation((-cx, -cy, 0)))
            for name in move["parts"]:
                if refs[name]["object"] == obj_name:
                    for i in refs[name]["verts"]:
                        bm.verts[i].co = turn @ bm.verts[i].co
        gone = [bm.verts[i] for name in removed if refs[name]["object"] == obj_name for i in refs[name]["verts"]]
        bmesh.ops.delete(bm, geom=gone, context="VERTS")
        bm.to_mesh(obj.data)
        bm.free()
        obj.data.update()
    print(f"VILLAGE: removed {', '.join(removed)}; turned {', '.join(p for m in moves for p in m['parts'])}; "
          f"{len(dark)} windows dark")
    # The trees' leaves: the faces turned up carry snow.
    leaves = bpy.data.objects["Tree_Leaves"]
    rot = leaves.matrix_world.to_3x3()
    _split_off(leaves, lambda f: (rot @ f.normal).normalized().z > SNOW_UP, "Tree_Leaves_Snow")
    # The hay bales' and the cart load's tops carry the snow, their sides stay hay. Hay_Snow has no see-through word
    # in its name, so the tops stay solid like the rest of the bale.
    hay = bpy.data.objects["Hay"]
    rot = hay.matrix_world.to_3x3()
    _split_off(hay, lambda f: (rot @ f.normal).normalized().z > HAY_UP, "Hay_Snow")
    # The backstops behind the bombsites get looks of their own (restyle); the rest of the stone (the boundary and
    # garden walls, the houses' footings, the chimneys) and of the barn keep the village's.
    for source, places, name in (("Wall_Stone", CHURCH, "Wall_Stone_Lit"), ("Barn_Red", BARN, "Barn_Red_Lit")):
        lit = _split_off(bpy.data.objects[source], _facing(bpy.data.objects[source], places), name)
        assert len(lit.data.polygons) >= len(places), f"{name}: only {len(lit.data.polygons)} faces found"
        print(f"VILLAGE: {name} = {len(lit.data.polygons)} faces of {source}")


def crate_tops():
    """The crates' tops under snow (Crate_Snow, christmas_Snow.png; solid like the rest of each crate), split off
    after the market's new crates were added to Crate_Wood (mats.finish)."""
    crates = bpy.data.objects["Crate_Wood"]
    rot = crates.matrix_world.to_3x3()
    tops = _split_off(crates, lambda f: (rot @ f.normal).normalized().z > HAY_UP, "Crate_Snow")
    tops.data.materials.clear()
    tops.data.materials.append(mats.make_material("Village_Crate_Snow", ("christmas_Snow.png", 0.2, 0.0, None)))
    for poly in tops.data.polygons:
        poly.material_index = 0
    print(f"VILLAGE: Crate_Snow = the tops of the crates ({len(tops.data.polygons)} faces)")


def restyle(version):
    """New pictures for the village's materials (written to Art/Textures), each object given its new material."""
    lit, glow, dark = tx.windows()
    tints = tp.village_tints()
    snow = tx.snow()
    looks = {
        "Ground_Grass": (snow, 0.25, None),
        "Hay_Snow": (snow, 0.2, None),
        "Ground_Dirt": (tx.slush(), 0.3, None),
        "Ground_Cobble": (tx.cobble_snow(), 0.3, None),
        "Site_Tiles": (tx.frosted_tiles("village_Site_Tiles.png", "christmas_Site_Tiles", 0.5), 0.15, None),
        "TSpawn_Tiles": (tx.frosted_tiles("village_TSpawn_Tiles.png", "christmas_TSpawn_Tiles", 0.4), 0.15, None),
        "CTSpawn_Tiles": (tx.frosted_tiles("village_CTSpawn_Tiles.png", "christmas_CTSpawn_Tiles", 0.4), 0.15, None),
        "Roof_Red": (tx.frosted_roof("village_Roof_Red.png", "christmas_Roof_Red_Snow"), 0.12, None),
        "Roof_Brown": (tx.frosted_roof("village_Roof_Brown.png", "christmas_Roof_Brown_Snow"), 0.12, None),
        "Roof_Slate": (tx.frosted_roof("village_Roof_Slate.png", "christmas_Roof_Slate_Snow"), 0.12, None),
        "Tree_Leaves": (tx.leaves(), 0.05, None),
        "Tree_Leaves_Snow": (tx.leaves_snow(), 0.15, None),
        "Window": (lit, 0.3, (glow, (1.0, 0.706, 0.353))),
        "Window_Dark": (dark, 0.3, None),
        "Water": ((0.749, 0.851, 0.918), 0.55, None),
        "Market_Cloth": (tx.stall_cloth(), 0.1, None),
        # Behind the bombsites (mats.CHURCH_GLOW): the stone floodlit, the barn's planks frosted and lamplit.
        "Wall_Stone_Lit": ("village_Wall_Stone.png", 0.06, ("village_Wall_Stone.png", mats.CHURCH_GLOW)),
        "Barn_Red_Lit": (tp.barn_frost(), 0.06, ("christmas_Barn_Frost.png", mats.BARN_GLOW)),
    }
    for name, file in tints.items():
        looks[name] = (file, 0.05, (file, mats.CRATE_GLOW) if name == "Crate_Wood" else None)
    changed = []
    for name, (picture, smoothness, glow) in looks.items():
        obj = bpy.data.objects.get(name)
        if obj is None or obj.type != "MESH":
            continue
        mat = mats.make_material("Village_" + name, (picture, smoothness, 0.0, glow))
        obj.data.materials.clear()
        obj.data.materials.append(mat)
        for poly in obj.data.polygons:
            poly.material_index = 0
        changed.append(name)
    print(f"RESTYLED ({version}): {', '.join(changed)}")
    hand_walls.restyle()


def remove_empty():
    """Village objects left with nothing in them (the well's Water when the well goes) are removed."""
    gone = [o.name for o in bpy.data.objects if o.type == "MESH" and len(o.data.polygons) == 0]
    for name in gone:
        bpy.data.objects.remove(bpy.data.objects[name], do_unlink=True)
    if gone:
        print("EMPTY, REMOVED:", ", ".join(gone))
