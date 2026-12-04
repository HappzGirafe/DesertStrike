"""Blender -b -P Tools/export_characters.py. Bake the holiday rigs into CharacterBody's seven-joint rest pose."""
import struct
from pathlib import Path

import bpy
from mathutils import Vector


ROOT = Path(__file__).resolve().parents[1]
DEST = ROOT / "Assets/Resources/Characters"
DEST.mkdir(parents=True, exist_ok=True)


def split(poly, plane):
    """Cut the upper sleeves at the two edges of the team armband."""
    lower, upper = [], []
    prev, x0 = poly[-1]
    for cur, x in poly:
        if (x0 < plane) != (x < plane):
            edge = (prev.lerp(cur, (plane - x0) / (x - x0)), plane)
            lower.append(edge)
            upper.append(edge)
        (lower if x < plane else upper).append((cur, x))
        prev, x0 = cur, x
    return lower, upper


def export(name):
    bpy.ops.wm.open_mainfile(filepath=str(ROOT / "Art/Blender" / (name + ".blend")), use_scripts=False)
    obj = next(o for o in bpy.context.scene.objects if o.type == "MESH")
    mesh = obj.data
    rig = obj.find_armature()
    bones = {b.name: rig.matrix_world @ b.head_local for b in rig.data.bones}
    points = [obj.matrix_world @ v.co for v in mesh.vertices]
    floor = min(p.z for p in points)
    top = max(p.z for p in points)
    scale = 1.8 / (top - floor)
    heights = [(floor, 0), (bones["Shin.L"].z, .42), (bones["Hips"].z, .84),
               (bones["UpperArm.L"].z, 1.326), (top, 1.93)]

    def height(z):
        for (a, low), (b, high) in zip(heights, heights[1:]):
            if z <= b:
                return low + (high - low) * (z - a) / (b - a)
        raise ValueError(z)

    # Pose the arms at the game's shared hand positions. The source files use a straight T-pose.
    def to_unity(v):
        return Vector((-v.x, v.z, -v.y))

    limbs = {}
    for side, sign in (("L", -1), ("R", 1)):
        shoulder = Vector((sign * abs(bones["UpperArm.L"].x) * scale, 1.326, 0))
        elbow = Vector((sign * .285, 1.15, .17))
        wrist = Vector((sign * .083, 1.235, .424 if side == "L" else .29))
        for group, end, source, dest in (("UpperArm", "Forearm", shoulder, elbow),
                                          ("Forearm", "Hand", elbow, wrist)):
            key = group + "." + side
            pivot = bones[key]
            axis = to_unity(bones[end + "." + side] - pivot)
            direction = dest - source
            rot = axis.rotation_difference(direction)
            limbs[key] = (source, pivot, axis, direction, rot)
        limbs["Hand." + side] = (wrist, bones["Hand." + side], axis, direction, rot)

    def pose(p, group):
        if group in limbs:
            start, pivot, axis, direction, rotation = limbs[group]
            delta = to_unity(p - pivot)
            along = delta.dot(axis) / axis.length_squared
            if group.startswith("Hand"):
                return start + rotation @ delta * scale
            return start + direction * along + rotation @ (delta - axis * along) * scale
        return Vector((-p.x * scale, height(p.z), -p.y * scale))

    def joint(group):
        if group in limbs:
            return 6
        if group.startswith(("Thigh", "Shin", "Foot")):
            return (2 if group.endswith(".L") else 4) + int(not group.startswith("Thigh"))
        return 0 if group == "Hips" else 1

    posed, groups = [], []
    for vertex, p in zip(mesh.vertices, points):
        influences = [(obj.vertex_groups[g.group].name, g.weight) for g in vertex.groups if g.weight > 0]
        groups.append(max(influences, key=lambda item: item[1])[0])
        posed.append(sum((pose(p, group) * weight for group, weight in influences), Vector()) /
                     sum(weight for _, weight in influences))

    vertices, indices = {}, []
    def add(poly, mat, bone):
        for i in range(1, len(poly) - 1):
            a, b, c = poly[0][0], poly[i][0], poly[i + 1][0]
            normal = (b - a).cross(c - a)
            if normal.length_squared < 1e-17:
                continue
            normal.normalize()
            for point in (a, b, c):
                key = struct.pack("<3f3bBB", *point, *(round(x * 127) for x in normal), mat, bone)
                indices.append(vertices.setdefault(key, len(vertices)))

    mesh.calc_loop_triangles()
    for tri in mesh.loop_triangles:
        ids = tuple(reversed(tri.vertices))
        group = max((groups[i] for i in ids), key=lambda g: sum(groups[i] == g for i in ids))
        bone = joint(group)
        poly = [(posed[i], abs(points[i].x)) for i in ids]
        if group.startswith("UpperArm"):
            x = bones["UpperArm.L"].x
            length = bones["Forearm.L"].x - x
            before, rest = split(poly, x + length * .30)
            band, after = split(rest, x + length * .68) if rest else ([], [])
            add(before, tri.material_index, bone)
            add(band, len(mesh.materials), bone)
            add(after, tri.material_index, bone)
        else:
            add(poly, tri.material_index, bone)

    assert len(vertices) < 65536 and {v[-1] for v in vertices} == set(range(7))
    assert any(v[-2] == len(mesh.materials) for v in vertices)
    with (DEST / (name + ".bytes")).open("wb") as out:
        out.write(struct.pack("<iii", len(mesh.materials), len(vertices), len(indices)))
        for mat in mesh.materials:
            out.write(struct.pack("<3f", *mat.diffuse_color[:3]))
        out.write(b"".join(vertices))
        out.write(struct.pack(f"<{len(indices)}H", *indices))
    print(name, len(vertices), "vertices", len(indices) // 3, "triangles")


# The Ice Mummy (since 1.22.7, from the Ice case) uses the same rig, so it goes through the same baking.
for character in ("SantaClaus", "ChristmasElf", "Grinch", "IceMummy"):
    export(character)
