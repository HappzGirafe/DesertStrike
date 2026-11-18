"""Finds the village parts the Christmas plan names (plan.json "references"), on the untouched meshes, before
anything is changed: the well and the crates it removes, the hay cart it turns, the old stalls it dresses and the
windows it leaves dark.

A part's number (Wood_Planks#20) is only the order geometry.pieces() happened to give it, so each part is found by
its "at" instead: its middle (within 0.15 m in x and y) and its bottom and top (within 0.05 m). Every part must be
found exactly once, or the dressing stops before it changes anything.
"""
import bmesh
import bpy

import footprints as fp
from blender_build import loose_parts

NEAR_XY, NEAR_Z = 0.15, 0.05


def wanted(plan, version):
    """{part name: at} for every part this version's removals, moves, dressed stalls and dark windows name."""
    found = {}
    for section in ("removals", "moves"):
        for entry in plan[section]:
            if fp.in_version(entry, version):
                found.update(entry["at"])
    for item in plan["items"]:
        if item["kind"] == "stall_dress" and fp.in_version(item, version):
            found.update(item["at"])
    for window in plan["dark_windows"]:
        found[window["part"]] = window["at"]
    return found


def object_parts(obj):
    """The object's loose parts: [(vertex indices, corners (world), (middle x, middle y, bottom, top))]."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.transform(obj.matrix_world)
    found = []
    for verts in loose_parts(bm):
        xs, ys, zs = [v.co.x for v in verts], [v.co.y for v in verts], [v.co.z for v in verts]
        box = ((min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2, min(zs), max(zs))
        found.append(([v.index for v in verts], [v.co.copy() for v in verts], box))
    bm.free()
    return found


def find(plan, version):
    """{part name: {"object", "verts" (indices into the object's mesh), "corners", "box"}}. Stops (raises) when a part
    is missing or found more than once."""
    parts = {}
    by_object = {}
    for name in wanted(plan, version):
        by_object.setdefault(name.split("#")[0], []).append(name)
    problems = []
    for obj_name, names in sorted(by_object.items()):
        obj = bpy.data.objects.get(obj_name)
        if obj is None:
            problems.append(f"no object {obj_name}")
            continue
        pieces = object_parts(obj)
        for name in names:
            x, y, bottom, top = wanted(plan, version)[name]
            hits = [p for p in pieces if abs(p[2][0] - x) <= NEAR_XY and abs(p[2][1] - y) <= NEAR_XY
                    and abs(p[2][2] - bottom) <= NEAR_Z and abs(p[2][3] - top) <= NEAR_Z]
            if len(hits) != 1:
                problems.append(f"{name} at {x, y, bottom, top}: found {len(hits)} times")
                continue
            verts, corners, box = hits[0]
            parts[name] = {"object": obj_name, "verts": verts, "corners": corners, "box": box}
    if problems:
        raise RuntimeError("REFERENCES NOT FOUND: " + "; ".join(problems))
    print(f"REFERENCES: all {len(parts)} parts found once each ({', '.join(sorted(by_object))})")
    return parts
