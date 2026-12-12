"""Separate proposed 1x game module. Does not overwrite approved bare-M700 source."""
import bpy, math, json, hashlib
from pathlib import Path
from mathutils import Vector, Matrix

OUT=Path(__file__).resolve().parent.parent
def B(v): return Vector((v[0],v[2],v[1]))
def write(p,d): p.write_text(json.dumps(d,ensure_ascii=False,indent=2)+'\n')
def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest()
bpy.ops.wm.open_mainfile(filepath=str(OUT/'source/realism-fp-v4.blend'),use_scripts=False)
bpy.context.preferences.filepaths.save_version=0
scene=bpy.context.scene;scene.cycles.device='CPU';scene.cycles.samples=32
scene.render.threads_mode='FIXED';scene.render.threads=2
scene.render.resolution_x=1440;scene.render.resolution_y=810
scene.render.resolution_percentage=100;scene.render.image_settings.file_format='PNG'
root=bpy.data.objects.new('Optic1x_Root',None);bpy.context.collection.objects.link(root)
root.parent=bpy.data.objects['WeaponRoot'];root.matrix_parent_inverse=Matrix.Identity(4)
root['status']='Proposed external 1x game module; Unity rendering and ADS not yet verified'
root['attach']='WeaponRoot, local position0, rotation identity, scale1'

def material(name,color,metal,rough,alpha=1,transmission=0):
    ma=bpy.data.materials.new(name);ma.use_nodes=True
    sh=ma.node_tree.nodes.get('Principled BSDF');sh.inputs['Base Color'].default_value=(*color,1)
    sh.inputs['Metallic'].default_value=metal;sh.inputs['Roughness'].default_value=rough
    sh.inputs['Alpha'].default_value=alpha;sh.inputs['Transmission Weight'].default_value=transmission
    sh.inputs['IOR'].default_value=1.46
    ma.diffuse_color=(*color,alpha)
    return ma
body=material('FP_Optic1x_Anodized',(.018,.023,.025),.85,.39)
edge=material('FP_Optic1x_Steel',(.075,.079,.080),.9,.33)
rubber=material('FP_Optic1x_Rubber',(.012,.014,.014),0,.82)
glass=material('FP_Optic1x_Lens',(.36,.62,.65),0,.055,1,.97)
made=[]
def finish(ob,name,ma,bevel=0):
    ob.name='Optic1x_'+name;ob.parent=root;ob.matrix_parent_inverse=Matrix.Identity(4)
    ob.data.materials.clear();ob.data.materials.append(ma)
    if bevel:
        mod=ob.modifiers.new('Soft machined edges','BEVEL');mod.width=bevel;mod.segments=3
        mod=ob.modifiers.new('Weighted corner normals','WEIGHTED_NORMAL');mod.keep_sharp=True
    made.append(ob);return ob
def cube(name,pos,size,ma,bevel=.00045):
    bpy.ops.mesh.primitive_cube_add(size=1,location=(0,0,0));ob=bpy.context.object
    ob.location=B(pos)
    for v in ob.data.vertices:v.co.x*=size[0];v.co.y*=size[2];v.co.z*=size[1]
    return finish(ob,name,ma,bevel)
def cylinder(name,pos,radius,depth,ma,axis='up'):
    bpy.ops.mesh.primitive_cylinder_add(vertices=32,radius=radius,depth=depth,location=(0,0,0))
    ob=bpy.context.object;ob.location=B(pos)
    if axis=='side':ob.rotation_euler.y=math.pi/2
    elif axis=='forward':ob.rotation_euler.x=math.pi/2
    for p in ob.data.polygons:p.use_smooth=len(p.vertices)==4
    return finish(ob,name,ma,.0002)
def profile(w,h,r,steps=6):
    points=[]
    for cx,cy,base in [(w/2-r,h/2-r,0),(-w/2+r,h/2-r,90),(-w/2+r,-h/2+r,180),(w/2-r,-h/2+r,270)]:
        for i in range(steps+1):
            a=math.radians(base+i*90/steps);points.append((cx+r*math.cos(a),cy+r*math.sin(a)))
    return points
def ring(name,pos,outer,inner,depth,ma):
    op=profile(*outer);ip=profile(*inner);n=len(op);verts=[];faces=[]
    for z in [-depth/2,depth/2]:
        for pp in [op,ip]:verts.extend([tuple(B((pos[0]+x,pos[1]+y,pos[2]+z))) for x,y in pp])
    for i in range(n):
        j=(i+1)%n
        faces.extend([(i,j,n+j,n+i),(2*n+j,2*n+i,3*n+i,3*n+j),(j,i,2*n+i,2*n+j),(n+i,n+j,3*n+j,3*n+i)])
    me=bpy.data.meshes.new('Optic1x_'+name);me.from_pydata(verts,[],faces);me.update()
    ob=bpy.data.objects.new('Optic1x_'+name,me);bpy.context.collection.objects.link(ob)
    # Recalculate explicit outward normals; these are genuine hollow windows.
    bpy.ops.object.select_all(action='DESELECT');ob.select_set(True);bpy.context.view_layer.objects.active=ob
    bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT');bpy.ops.mesh.normals_make_consistent(inside=False);bpy.ops.object.mode_set(mode='OBJECT')
    return finish(ob,name,ma,.0004)

cube('MountBase',(0,.056,.145),(.034,.009,.062),body,.00065)
cube('ClampLeft',(-.017,.0498,.145),(.006,.008,.050),edge)
cube('ClampRight',(.017,.0498,.145),(.006,.008,.050),body)
cube('HousingFoot',(0,.063,.145),(.038,.010,.043),body,.0011)
ring('Hood',(0,.083,.145),(.045,.042,.008),(.034,.031,.005),.034,body)
ring('RearRubberRim',(0,.083,.1275),(.0435,.0405,.0075),(.034,.031,.005),.0014,rubber)
ring('FrontMetalRim',(0,.083,.1625),(.044,.041,.0075),(.035,.032,.0055),.0014,edge)
# Slightly curved two-sided window with a real closed rim; local +Y is forward.
pp=profile(.0335,.0305,.0048,8);verts=[]
for x,y in [(0,0)]+pp:
    # Shallow visual curvature, not a prescription for a real optical element.
    verts.append(tuple(B((x,.083+y,.147+.0012*((x/.017)**2+(y/.0155)**2)))))
faces=[(0,i+1,(i+1)%len(pp)+1) for i in range(len(pp))]
me=bpy.data.meshes.new('Optic1x_Lens');me.from_pydata(verts,[],faces);me.update()
ob=bpy.data.objects.new('Optic1x_Lens',me);bpy.context.collection.objects.link(ob);finish(ob,'Lens',glass)
for p in me.polygons:p.use_smooth=True
solid=ob.modifiers.new('Glass visual thickness','SOLIDIFY');solid.thickness=.0006
cylinder('Windage',(.0252,.078,.148),.006,.006,body,'side')
cylinder('WindageInset',(.0284,.078,.148),.0045,.0007,edge,'side')
cube('WindageSlot',(.02885,.078,.148),(.00025,.0008,.0052),rubber,.0001)
cylinder('Elevation',(0,.1068,.147),.0065,.0042,body)
cylinder('ElevationInset',(0,.1091,.147),.0047,.0006,edge)
cube('ElevationSlot',(0,.1095,.147),(.0053,.00025,.0008),rubber,.0001)
cylinder('BatteryCap',(-.0244,.077,.148),.008,.0044,body,'side')
ring('HoodInnerBaffle',(0,.083,.155),(.036,.033,.0056),(.034,.031,.005),.0016,rubber)
for z in [.128,.162]:
    cylinder('ClampFastener'+str(z),(.0207,.052,z),.0031,.0018,edge,'side')
    cube('ClampFastenerSlot'+str(z),(.02165,.052,z),(.00025,.0006,.0038),rubber,.00008)
for x,z in [(-.013,.132),(.013,.158)]:
    cylinder('FootFastener'+str(x),(x,.0682,z),.0021,.0006,edge)
    cube('FootFastenerSlot'+str(x),(x,.0686,z),(.0025,.0002,.00045),rubber,.00006)
ads=bpy.data.objects.new('ADS_Optic',None);bpy.context.collection.objects.link(ads);ads.parent=root;ads.location=B((0,.083,.145))
ads['role']='Aim camera line through window centre; forward uses WeaponRoot->Muzzle direction'
ret=bpy.data.objects.new('Optic1x_ReticleAnchor',None);bpy.context.collection.objects.link(ret);ret.parent=root;ret.location=B((0,.083,.147))
ret['role']='Rendering anchor; no baked near-plane dot. Infinite-direction reticle candidate is an external source shader.'

for ob in made:
    bpy.ops.object.select_all(action='DESELECT');ob.select_set(True);bpy.context.view_layer.objects.active=ob
    bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT');bpy.ops.uv.smart_project(angle_limit=math.radians(66),island_margin=.015);bpy.ops.object.mode_set(mode='OBJECT')
    mod=ob.modifiers.new('Export triangles','TRIANGULATE');mod.keep_custom_normals=True
bpy.context.view_layer.update()
def cam(name,pos,target,lens):
    d=bpy.data.cameras.new(name);o=bpy.data.objects.new(name,d);bpy.context.collection.objects.link(o);o.location=B(pos);o.rotation_euler=(B(target)-o.location).to_track_quat('-Z','Y').to_euler();d.lens=lens;d.clip_start=.01;return o
scene.camera=cam('Optic1x_CloseupCamera',(.40,-.005,.365),(.16,-.088,.565),65)
scene.render.filepath=str(OUT/'preview/v4-optic-proposed-closeup.png');bpy.ops.render.render(write_still=True)
# Store the proposed assembled scene in neutral hip/rest pose, same SUN2.
scene.camera=bpy.data.objects['FP_Camera']
bpy.ops.file.make_paths_relative()
variant=OUT/'source/realism-fp-v4-optic-proposed.blend';bpy.ops.wm.save_as_mainfile(filepath=str(variant))
root.parent=None;root.matrix_world=Matrix.Identity(4);bpy.context.view_layer.update()
bpy.ops.object.select_all(action='DESELECT')
for ob in [root,ads,ret]+made:ob.select_set(True)
bpy.context.view_layer.objects.active=root
fbx=OUT/'export/optic-1x-proposed.fbx'
bpy.ops.export_scene.fbx(filepath=str(fbx),use_selection=True,object_types={'MESH','EMPTY'},apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y',add_leaf_bones=False,bake_anim=False,path_mode='RELATIVE',use_mesh_modifiers=True,use_tspace=True,mesh_smooth_type='OFF')
stats=[]
for ob in made:
    ev=ob.evaluated_get(bpy.context.evaluated_depsgraph_get());me=ev.to_mesh();me.calc_loop_triangles();stats.append({'name':ob.name,'vertices':len(me.vertices),'triangles':len(me.loop_triangles),'material':ob.data.materials[0].name});ev.to_mesh_clear()
write(OUT/'OPTIC_PROPOSED.json',{'schemaVersion':1,'version':'realism-fp-v4-optic-proposed','status':'Предложенный отдельный 1× модуль; Blender source/export готовы; Unity/ADS/reticle не проверены','sourceBaseUnchanged':True,'baseFbxSha256':sha(OUT/'export/realism-fp-v4.fbx'),'attachTo':'WeaponRoot','attachLocalPosition':[0,0,0],'attachLocalEuler':[0,0,0],'attachLocalScale':[1,1,1],'socketsWeaponLocal':{'ADS_Optic':[0,.083,.145],'Optic1x_ReticleAnchor':[0,.083,.147]},'forwardDirection':'normalize(Muzzle.worldPosition - WeaponRoot.worldPosition)','AimWeaponRootPosition':[0,-.083,.18],'AimDeltaFromHip':[-.16,.087,-.24],'AimNote':'Передвигать общий wrapper/руки на одну дельту; не менять внутренний offset второй раз. Legacy ADS относится к bare M700 и не является прицелом.','materials':[{'materialName':ma.name,'baseColor':list(ma.diffuse_color),'metallic':ma.node_tree.nodes.get('Principled BSDF').inputs['Metallic'].default_value,'roughness':ma.node_tree.nodes.get('Principled BSDF').inputs['Roughness'].default_value,'alphaMode':'Transparent' if ma==glass else 'Opaque'} for ma in [body,edge,rubber,glass]],'reticle':'source/Optic1xReticle.shader — предложенный непроверенный Unity shader; forward WS должен обновляться из actual Muzzle direction. Запечённой точки на ближнем стекле нет.','meshes':stats,'files':{str(p.relative_to(OUT)):{'bytes':p.stat().st_size,'sha256':sha(p)} for p in [variant,fbx]},'notReady':['Unity import/material assignment/tangent check','native ADS alignment and camera clipping','source reticle shader compile and rendered parallax test','game attachment and gameplay stats','hand bolt/reload clips']})
print('OPTIC_PROPOSED_READY',flush=True)
