"""Create a packed Christmas skin variant without changing the source weapon."""
import bpy, math, os, shutil
import numpy as np
from mathutils import Vector

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TEX = os.path.join(ROOT, 'Art', 'Textures')
OUT = os.path.join(ROOT, 'Art', 'Blender', 'pumpshotgunskin.blend')
PREVIEW = os.path.join(ROOT, 'Art', 'Previews')
os.makedirs(PREVIEW, exist_ok=True)
src = r'C:\Users\NOTHAC~1\AppData\Local\Temp\codex-clipboard-e38fc9c4-a384-4b83-9211-615db7ddd920.png'
candy_path = os.path.join(TEX, 'pumpshotgunskin_CandyCane.png')
shutil.copyfile(src, candy_path)
candy = bpy.data.images.load(candy_path, check_existing=True)

# Seamless jacquard: cream snowflakes and gold stitch rows on evergreen yarn.
size = 1024
y, x = np.mgrid[0:size, 0:size]
cx, cy = (x % 256)-128, (y % 256)-128
flake = ((abs(cx)<5)&(abs(cy)<57)) | ((abs(cy)<5)&(abs(cx)<57))
flake |= (abs(abs(cx)-abs(cy))<5)&(abs(cx)<43)
for sign in [-1,1]:
    flake |= (abs(abs(cx)-18)<4)&(abs(cy-sign*38)<13)
    flake |= (abs(abs(cy)-18)<4)&(abs(cx-sign*38)<13)
gold = ((y%256>216)&(y%256<222)) | ((y%256>234)&(y%256<238))
chevron = ((x%16-8)/8.0)
thread = .92+.065*np.cos((y/5.0+abs(chevron)*1.8)*math.pi)+.025*np.cos(x*math.pi/4)
rgb = np.zeros((size,size,4), dtype=np.float32)
rgb[:,:,:3] = np.array([.025,.19,.105])[None,None,:]*thread[:,:,None]
rgb[flake,:3] = np.array([.92,.89,.72])*thread[flake,None]
rgb[gold,:3] = np.array([.66,.39,.10])*thread[gold,None]
rgb[:,:,3]=1
knit=bpy.data.images.new('pumpshotgunskin_EvergreenKnit',width=size,height=size)
knit.pixels.foreach_set(rgb.ravel())
knit.filepath_raw=os.path.join(TEX,'pumpshotgunskin_EvergreenKnit.png')
knit.file_format='PNG'
knit.save()

def material(name, image=None, color=(.1,.1,.1,1), metal=0, rough=.4):
    m=bpy.data.materials.new(name); m.use_nodes=True
    bs=m.node_tree.nodes.get('Principled BSDF')
    bs.inputs['Base Color'].default_value=color
    bs.inputs['Metallic'].default_value=metal
    bs.inputs['Roughness'].default_value=rough
    if image:
        n=m.node_tree.nodes.new('ShaderNodeTexImage'); n.image=image
        n.label='Original supplied candy texture' if image==candy else 'Evergreen snowflake jacquard'
        m.node_tree.links.new(n.outputs['Color'],bs.inputs['Base Color'])
    m.diffuse_color=color
    return m
peppermint=material('Christmas | Peppermint lacquer',candy,color=(.8,.04,.035,1),metal=.16,rough=.29)
evergreen=material('Christmas | Evergreen snowflake knit',knit,color=(.02,.16,.07,1),rough=.78)
goldmat=material('Christmas | Champagne brass',color=(.58,.32,.075,1),metal=.78,rough=.28)
dark=material('Christmas | Graphite hardware',color=(.018,.026,.025,1),metal=.7,rough=.32)

meshes=[o for o in bpy.context.scene.objects if o.type=='MESH']
for o in meshes:
    o.data.materials.clear()
    is_knit=o.name in {'Cube.001','Cube.004'}
    is_hardware=o.name in {'Cube.005','Cube.006','Cube.007'}
    main=evergreen if is_knit else goldmat if is_hardware else peppermint
    o.data.materials.append(main);o.data.materials.append(goldmat);o.data.materials.append(dark)
    # Continuous planar UVs on each visible side, retaining the original UV map.
    uv=o.data.uv_layers.get('ChristmasUV') or o.data.uv_layers.new(name='ChristmasUV')
    o.data.uv_layers.active=uv
    uv.active_render=True
    pts=[o.matrix_world@v.co for v in o.data.vertices]
    lo=min(p.y for p in pts); hi=max(p.y for p in pts)
    for p in o.data.polygons:
        p.material_index=0
        normal=(o.matrix_world.to_3x3().inverted().transposed()@p.normal).normalized()
        center=o.matrix_world@p.center
        if o.name=='Cube.010' and center.y<lo+.025: p.material_index=2
        if o.name in {'Cylinder','Cylinder.001'} and abs(normal.y)>.9: p.material_index=2
        if o.name in {'Cube.002','Cube.004'} and abs(normal.y)>.9: p.material_index=1
        for li in p.loop_indices:
            q=pts[o.data.loops[li].vertex_index]
            across=q.z if abs(normal.x)>.55 else q.x
            scale=1.25 if is_knit else .43
            uv.data[li].uv=((q.y-lo)*scale,across*(1.6 if is_knit else .8))
    bevel=o.modifiers.new('Skin edge highlights','BEVEL');bevel.width=.012;bevel.segments=2
    bevel.limit_method='ANGLE'
    o['skin']='Christmas Peppermint / Evergreen'

# Keep only used image dependencies and embed both textures in the deliverable.
for img in [candy,knit]:
    img.filepath='//../Textures/'+os.path.basename(img.filepath)
    img.pack()
for img in list(bpy.data.images):
    if img not in [candy,knit] and img.users==0: bpy.data.images.remove(img)
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type=='VIEW_3D':
            area.spaces.active.shading.type='MATERIAL'
            area.spaces.active.region_3d.view_distance=8
            area.spaces.active.region_3d.view_location=Vector((.28,0,2))
bpy.context.scene['skin_notes']='Original candy-cane image on receiver, stock and tubes; evergreen snowflake knit on pump and grip; brass accents. Both textures packed.'
bpy.ops.wm.save_as_mainfile(filepath=OUT)

# A separate temporary studio scene leaves the saved asset free of preview props.
scene=bpy.data.scenes.new('Christmas skin studio')
bpy.context.window.scene=scene
for o in meshes: scene.collection.objects.link(o)
scene.render.engine='CYCLES';scene.cycles.samples=40
scene.render.resolution_x=1600;scene.render.resolution_y=900;scene.render.resolution_percentage=100
scene.world=bpy.data.worlds.new('Studio midnight');scene.world.use_nodes=True
scene.world.node_tree.nodes['Background'].inputs[0].default_value=(.055,.075,.09,1)
scene.world.node_tree.nodes['Background'].inputs[1].default_value=.45
scene.view_settings.view_transform='AgX'
target=Vector((.28,-.05,2.0))
def point(o,p):o.rotation_euler=(Vector(p)-o.location).to_track_quat('-Z','Y').to_euler()
bpy.ops.object.camera_add(location=(10,-5.5,6.4));cam=bpy.context.object;point(cam,target)
cam.data.type='ORTHO';cam.data.ortho_scale=8.4;scene.camera=cam
for loc,power,scale in [((4,0,8),1600,7),((-4,1,5),1300,5),((2,-6,3),750,4)]:
    bpy.ops.object.light_add(type='AREA',location=loc);lamp=bpy.context.object
    lamp.data.energy=power;lamp.data.shape='DISK';lamp.data.size=scale;point(lamp,target)
scene.render.filepath=os.path.join(PREVIEW,'pumpshotgunskin_Christmas.png')
bpy.ops.render.render(write_still=True)
print('CHRISTMAS_SKIN_SAVED',OUT)
