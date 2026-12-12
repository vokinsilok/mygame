"""Контрольный рендер фактически экспортированных OBJ; не Unity-приёмка."""
import bpy, math, json
from pathlib import Path
from mathutils import Vector
ROOT=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/environment/v1')
OUT=Path('/Users/vokinsilok/DevGame/work/visual-slice-environment')
bpy.ops.object.select_all(action='SELECT'); bpy.ops.object.delete(use_global=False)
materials={}
for name,spec in json.loads((ROOT/'materials.json').read_text()).items():
    m=bpy.data.materials.new(name);m.use_nodes=True;p=m.node_tree.nodes.get('Principled BSDF')
    p.inputs['Roughness'].default_value=1-spec['smoothness'];p.inputs['Metallic'].default_value=spec['metallic']
    tex=m.node_tree.nodes.new('ShaderNodeTexImage');tex.image=bpy.data.images.load(str(ROOT/spec['base_color']));m.node_tree.links.new(tex.outputs['Color'],p.inputs['Base Color'])
    n=m.node_tree.nodes.new('ShaderNodeTexImage');n.image=bpy.data.images.load(str(ROOT/spec['normal']));n.image.colorspace_settings.name='Non-Color'
    nm=m.node_tree.nodes.new('ShaderNodeNormalMap');nm.inputs['Strength'].default_value=.35;m.node_tree.links.new(n.outputs['Color'],nm.inputs['Color']);m.node_tree.links.new(nm.outputs['Normal'],p.inputs['Normal'])
    materials[name]=m

def asset(name,x,y,angle=0,scale=1):
    before=set(bpy.data.objects)
    bpy.ops.wm.obj_import(filepath=str(ROOT/'models'/f'{name}_LOD0.obj'),forward_axis='NEGATIVE_Z',up_axis='Y')
    objects=[o for o in bpy.data.objects if o not in before]
    for ob in objects:
        if ob.type!='MESH': continue
        ob.location=(x,y,0);ob.rotation_euler.z=math.radians(angle);ob.scale=(scale,scale,scale)
        for slot in ob.material_slots:
            if slot.material:
                key=slot.material.name.split('.')[0]
                if key in materials:slot.material=materials[key]
    return objects[0]

asset('cottage_ivory',-10,0,-90)
asset('cottage_sage',10,9,90)
asset('cottage_clay',-10,19,-90)
asset('shed_timber',12,-3,90)
asset('woodpile',6,-2,0)
for y in (-12,0,12,24):asset('road_asphalt_12m',0,y,0)
for x,y in [(-5.2,-6),(-5.2,-2),(-5.2,6),(5.2,4),(5.2,8),(5.2,16),(-5.2,15),(-5.2,23)]:asset('fence_picket_4m',x,y,90)
asset('utility_pole',3.7,11)
for n,x,y in [('birch_young',-6,4),('birch_young',7,14),('birch_young',-14,22),('shrub_wild',-4.2,-1),('shrub_wild',4.2,2),('shrub_wild',-4.2,15),('shrub_wild',5.5,-4),('grass_verge',-3.6,-4),('grass_verge',3.6,-3)]:
    if (ROOT/'models'/f'{n}_LOD0.obj').exists():asset(n,x,y)
for i in range(64):
    x=(-1 if i%2 else 1)*(3.4+(i%4)*.29);y=-12+(i//2)*1.25
    asset('grass_verge',x,y,i*117,1+(i%3)*.1)
bpy.ops.mesh.primitive_plane_add(size=100,location=(0,5,-.045));ground=bpy.context.object;ground.data.materials.append(materials['EarthDry']);ground.scale=(1,1,1)
uv=ground.data.uv_layers.active
for d in uv.data:d.uv*=33
world=bpy.data.worlds.new('Overcast daylight');bpy.context.scene.world=world;world.use_nodes=True;world.node_tree.nodes['Background'].inputs[0].default_value=(.58,.68,.76,1);world.node_tree.nodes['Background'].inputs[1].default_value=.65
bpy.ops.object.light_add(type='SUN',location=(10,-15,25));sun=bpy.context.object;sun.rotation_euler=(math.radians(25),math.radians(-25),math.radians(-30));sun.data.energy=3;sun.data.angle=math.radians(8)
bpy.ops.object.camera_add(location=(9.2,-21.5,4.1));cam=bpy.context.object;target=Vector((-1,8,3.1));cam.rotation_euler=(target-cam.location).to_track_quat('-Z','Y').to_euler();cam.data.lens=35;bpy.context.scene.camera=cam
scene=bpy.context.scene;scene.render.engine='CYCLES';scene.cycles.samples=24;scene.cycles.use_denoising=True;scene.render.resolution_x=1600;scene.render.resolution_y=1000;scene.render.resolution_percentage=100;scene.view_settings.view_transform='AgX';scene.render.image_settings.file_format='PNG';scene.render.filepath=str(OUT/'environment-kit-v1-preview.png')
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'environment-kit-v1-preview.blend'));bpy.ops.render.render(write_still=True)
(OUT/'blender-import-report.json').write_text(json.dumps({'objects':len(scene.objects),'mesh_objects':len([o for o in scene.objects if o.type=='MESH']),'materials':len(materials),'renderer':'Blender 4.5.15 Cycles CPU 24samples','status':'rendered','importer':'Blender builtin Wavefront OBJ importer, forward -Z, up Y','source':'actual OBJ/PNG','not_unity':True},indent=2))
