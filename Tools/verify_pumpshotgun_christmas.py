"""Verify the skin keeps source meshes and uses two embedded base textures."""
import bpy, os, hashlib
root=os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
def geometry():
    return {o.name:([tuple(v.co) for v in o.data.vertices], [tuple(p.vertices) for p in o.data.polygons])
            for o in bpy.context.scene.objects if o.type=='MESH'}
bpy.ops.wm.open_mainfile(filepath=os.path.join(root,'Art','Blender','pumpshotgun.blend'))
original=geometry()
bpy.ops.wm.open_mainfile(filepath=os.path.join(root,'Art','Blender','pumpshotgunskin.blend'))
assert geometry()==original, 'Source mesh geometry changed'
images=set()
for o in bpy.context.scene.objects:
    if o.type!='MESH':continue
    assert o.data.uv_layers.active.name=='ChristmasUV'
    assert o.data.uv_layers['ChristmasUV'].active_render
    for m in o.data.materials:
        for n in m.node_tree.nodes:
            if n.type=='TEX_IMAGE': images.add(n.image)
assert len(images)==2
assert all(i.packed_file for i in images)
src=r'C:\Users\NOTHAC~1\AppData\Local\Temp\codex-clipboard-e38fc9c4-a384-4b83-9211-615db7ddd920.png'
with open(src,'rb') as f: supplied=hashlib.sha256(f.read()).digest()
with open(os.path.join(root,'Art','Textures','pumpshotgunskin_CandyCane.png'),'rb') as f:
    assert hashlib.sha256(f.read()).digest()==supplied
print('PASS: 9 source meshes unchanged; Christmas UV active for rendering; two packed base textures; supplied candy texture byte-identical.')
