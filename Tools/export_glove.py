"""Run in Blender: blender -b -Y Art/Blender/Glove.blend --python Tools/export_glove.py -- Assets/Resources/Gloves/IceMesh.bytes"""

from pathlib import Path
import struct
import sys

import bpy
from mathutils import Vector


def to_unity(vector):
    # The modeled glove lies at the -X end of the display arm. Put its wrist at -Z.
    return Vector((vector.y, vector.z, -vector.x))


def export(path):
    glove = bpy.context.scene.objects["Glove"]
    mesh = glove.data
    mesh.calc_loop_triangles()
    uv = mesh.uv_layers.active
    if not uv:
        raise ValueError("The Glove mesh needs a UV map.")

    points = [to_unity(glove.matrix_world @ vertex.co) for vertex in mesh.vertices]
    center = Vector(tuple((min(p[dim] for p in points) + max(p[dim] for p in points)) / 2 for dim in range(3)))
    normal_matrix = glove.matrix_world.to_3x3().inverted().transposed()

    with path.open("wb") as output:
        # A little-endian vertex count, then interleaved position, normal and UV for each triangle corner.
        output.write(struct.pack("<i", 3 * len(mesh.loop_triangles)))
        for triangle in mesh.loop_triangles:
            a, b, c = triangle.loops
            for corner in (a, c, b):  # Reflecting the axes reverses winding.
                point = points[mesh.loops[corner].vertex_index] - center
                normal = to_unity(normal_matrix @ mesh.corner_normals[corner].vector).normalized()
                output.write(struct.pack("<8f", *point, *normal, *uv.uv[corner].vector))

    print(f"Exported {len(mesh.loop_triangles)} glove triangles to {path}")


if __name__ == "__main__":
    export(Path(sys.argv[sys.argv.index("--") + 1]))
