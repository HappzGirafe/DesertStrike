"""Blender -b Art/Blender/LSGloves.blend --factory-startup -P Tools/export_ls_gloves.py: the LS gloves' picture.

The owner's LS gloves (they come out of the LS box, "glove/ls") are the cube of Art/Blender/LSGloves.blend: a 2 m cube
with a packed 1024 x 1024 picture (black with cyan "LS" letters) in Blender's default cube unwrap. This saves that
picture byte for byte, unchanged, to Assets/Resources/Gloves/LS.png, where GloveSkins puts it on its cube glove with the
same unwrap. It first checks that the cube still has that unwrap (GloveSkins builds its cube for it), so a changed
.blend is noticed instead of giving gloves with the picture in the wrong places.
"""
import sys
from pathlib import Path

import bpy

ROOT = Path(__file__).resolve().parents[1]
DEST = ROOT / "Assets/Resources/Gloves/LS.png"
PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"

# Blender's default cube unwrap, the one GloveSkins builds: each face's outward normal and its square in the picture
# (u from, v from; each square is 0.25 across, u to the right and v up from the picture's bottom left corner).
UNWRAP = {
    (-1, 0, 0): (0.375, 0.0),
    (0, 1, 0): (0.375, 0.25),
    (1, 0, 0): (0.375, 0.5),
    (0, -1, 0): (0.375, 0.75),
    (0, 0, -1): (0.125, 0.5),
    (0, 0, 1): (0.625, 0.5),
}


def fail(message):
    print("export_ls_gloves: " + message)
    sys.exit(1)


def the_cube():
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    if len(meshes) != 1:
        fail(f"expected one mesh (the cube), found {len(meshes)}")
    return meshes[0]


def check_unwrap(cube):
    mesh = cube.data
    uv = mesh.uv_layers.active
    if uv is None or len(mesh.polygons) != 6:
        fail("the cube needs 6 faces and a UV map")
    for face in mesh.polygons:
        normal = tuple(round(c) for c in face.normal)
        if normal not in UNWRAP:
            fail(f"face {face.index} does not face along an axis: {tuple(face.normal)}")
        u0, v0 = UNWRAP[normal]
        us = [uv.data[i].uv.x for i in face.loop_indices]
        vs = [uv.data[i].uv.y for i in face.loop_indices]
        if abs(min(us) - u0) > 1e-3 or abs(max(us) - u0 - 0.25) > 1e-3 or \
                abs(min(vs) - v0) > 1e-3 or abs(max(vs) - v0 - 0.25) > 1e-3:
            fail(f"the face facing {normal} is not where Blender's default cube unwrap puts it "
                 f"(u {min(us):.3f}..{max(us):.3f}, v {min(vs):.3f}..{max(vs):.3f}; GloveSkins expects "
                 f"u {u0}..{u0 + 0.25}, v {v0}..{v0 + 0.25})")


def the_picture(cube):
    """The picture the cube's material takes its base colour from."""
    for slot in cube.material_slots:
        material = slot.material
        if not material or material.node_tree is None:
            continue
        for node in material.node_tree.nodes:
            if node.type == "TEX_IMAGE" and node.image and any(link.to_socket.name == "Base Color"
                                                               for output in node.outputs for link in output.links):
                return node.image
    fail("the cube's material has no picture for its base colour")


def main():
    cube = the_cube()
    check_unwrap(cube)
    image = the_picture(cube)
    if image.packed_file is not None:
        data = bytes(image.packed_file.data)
    else:
        path = Path(bpy.path.abspath(image.filepath))
        if not path.is_file():
            fail(f"the picture {image.name!r} is neither packed nor at {path}")
        data = path.read_bytes()
    if not data.startswith(PNG_SIGNATURE):
        fail(f"the picture {image.name!r} is not a PNG")
    DEST.parent.mkdir(parents=True, exist_ok=True)
    DEST.write_bytes(data)
    width, height = image.size
    print(f"export_ls_gloves: {image.name!r} ({width} x {height}, {len(data)} bytes) -> {DEST}")


if __name__ == "__main__":
    main()
