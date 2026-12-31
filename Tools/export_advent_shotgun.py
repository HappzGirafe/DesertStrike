"""Export the Advent Pump Shotgun's evaluated mesh, authored UVs and material groups.

Run Blender in background with pumpshotgunskin.blend open and pass the .bytes output after --.
"""
import bpy
import struct
import sys
from pathlib import Path


output = Path(sys.argv[sys.argv.index("--") + 1])
scene = bpy.context.scene
parts = [obj for obj in scene.objects if obj.type == "MESH" and min(obj.dimensions) > 0.0001]
if not parts:
    raise ValueError("No shotgun meshes found")


def midpoint_y(objects):
    return sum((obj.matrix_world @ vertex.co).y for obj in objects for vertex in obj.data.vertices) / sum(
        len(obj.data.vertices) for obj in objects
    )


barrels = [obj for obj in parts if obj.name.startswith("Cylinder")]
stock = [obj for obj in parts if obj.name == "Cube.010"]
forward = 1 if not barrels or not stock or midpoint_y(barrels) > midpoint_y(stock) else -1
groups = [bytearray() for _ in range(4)]
depsgraph = bpy.context.evaluated_depsgraph_get()


def material_kind(material):
    name = material.name.lower() if material else ""
    if "evergreen" in name:
        return 1
    if "brass" in name:
        return 2
    if "graphite" in name:
        return 3
    return 0


for obj in parts:
    evaluated = obj.evaluated_get(depsgraph)
    mesh = evaluated.to_mesh(preserve_all_data_layers=True, depsgraph=depsgraph)
    try:
        mesh.calc_loop_triangles()
        uv = mesh.uv_layers.active
        if uv is None:
            raise ValueError(f"{obj.name} has no active UV layer")
        world = evaluated.matrix_world
        normal_matrix = world.to_3x3().inverted().transposed()
        # Swapping Blender's Y and Z reverses each triangle's winding (and the barrel sign may undo it). A part with a
        # negative scale (the stock, grip, receiver, pump and trigger guard are mirrored in X) reverses it once more:
        # without this they were inside out in the game (1.22.7: the pump was invisible and the stock looked hollow).
        reverse = (forward > 0) != (world.determinant() < 0)
        for triangle in mesh.loop_triangles:
            index = triangle.material_index
            group = groups[material_kind(mesh.materials[index] if index < len(mesh.materials) else None)]
            a, b, c = triangle.loops
            for corner in ((a, c, b) if reverse else (a, b, c)):
                point = world @ mesh.vertices[mesh.loops[corner].vertex_index].co
                normal = (normal_matrix @ mesh.corner_normals[corner].vector).normalized()
                u, v = uv.data[corner].uv
                group.extend(struct.pack("<8f", point.x, point.z, point.y * forward,
                                         normal.x, normal.z, normal.y * forward, u, v))
    finally:
        evaluated.to_mesh_clear()

output.parent.mkdir(parents=True, exist_ok=True)
with output.open("wb") as target:
    target.write(struct.pack("<i", sum(bool(group) for group in groups)))
    for kind, group in enumerate(groups):
        if group:
            target.write(struct.pack("<ii", kind, len(group) // 32))
            target.write(group)
print(f"Exported {sum(len(group) for group in groups) // 96} triangles from {len(parts)} shotgun parts; barrel sign {forward}")
