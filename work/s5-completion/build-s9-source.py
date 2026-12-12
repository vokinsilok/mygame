"""Original fictional DevGame S9 asset source; no product import or template adoption."""
import bpy,bmesh,math,json,hashlib
from pathlib import Path
from mathutils import Vector
R=Path('/Users/vokinsilok/DevGame');D=R/'assets-source/s5/compact-smg-s9-v1';D.mkdir(parents=True,exist_ok=True);assert not list(D.iterdir())
V=R/'assets-source/art-sample/item-models-v2'
bpy.ops.wm.read_factory_settings(use_empty=True);bpy.context.scene.unit_settings.system='METRIC'
parts={};materials={};inputs={}
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def material(name,prefix=None,colour=(.08,.09,.10),metal=.8,rough=.4):
 m=bpy.data.materials.new(name);m.use_nodes=True;s=next(n for n in m.node_tree.nodes if n.type=='BSDF_PRINCIPLED');s.inputs['Base Color'].default_value=(*colour,1);s.inputs['Metallic'].default_value=metal;s.inputs['Roughness'].default_value=rough
 if prefix:
  maps={'Base Color':prefix+'_BaseColor.png','Normal':'Metal_NormalGL.png'if prefix=='Steel'else'Fine_NormalGL.png'}
  for role,file in maps.items():
   p=V/'textures'/file;assert p.is_file();inputs[str(p.relative_to(R))]=sha(p);im=bpy.data.images.load(str(p),check_existing=True);im.colorspace_settings.name='sRGB'if role=='Base Color'else'Non-Color'
   node=m.node_tree.nodes.new('ShaderNodeTexImage');node.image=im
   if role=='Normal':
    n=m.node_tree.nodes.new('ShaderNodeNormalMap');n.inputs['Strength'].default_value=.35;m.node_tree.links.new(node.outputs['Color'],n.inputs['Color']);m.node_tree.links.new(n.outputs['Normal'],s.inputs['Normal'])
   else:
    tint=m.node_tree.nodes.new('ShaderNodeMixRGB');tint.blend_type='MULTIPLY';tint.inputs[0].default_value=1;tint.inputs[2].default_value=(.16,.19,.23,1)if prefix=='Steel'else(.38,.40,.42,1);m.node_tree.links.new(node.outputs['Color'],tint.inputs[1]);m.node_tree.links.new(tint.outputs[0],s.inputs[role])
 materials[name]=m;return m
steel=material('S9_Steel','Steel');poly=material('S9_Polymer','Rubber',metal=0,rough=.7);dark=material('S9_Bore',colour=(.012,.014,.016),metal=.3,rough=.75);detail=material('S9_DarkSteel',colour=(.045,.055,.065),metal=.75,rough=.38);sight=material('S9_SightPaint',colour=(.74,.81,.63),metal=0,rough=.6)
def finish(o,name,mat,group,bevel=0):
 o.name=name;bpy.context.view_layer.objects.active=o;o.select_set(True)
 if o.type=='CURVE':bpy.ops.object.convert(target='MESH');o=bpy.context.object
 bm=bmesh.new();bm.from_mesh(o.data);bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces));bm.to_mesh(o.data);bm.free()
 if bevel:
  mod=o.modifiers.new('Machined edges','BEVEL');mod.width=bevel;mod.segments=3;bpy.ops.object.modifier_apply(modifier=mod.name)
 o.data.materials.clear();o.data.materials.append(mat)
 for face in o.data.polygons:face.use_smooth=False
 bpy.ops.object.select_all(action='DESELECT');o.select_set(True);bpy.context.view_layer.objects.active=o
 bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT');bpy.ops.uv.smart_project(angle_limit=math.radians(66),island_margin=.015);bpy.ops.object.mode_set(mode='OBJECT')
 parts.setdefault(group,[]).append(o);return o
def box(name,loc,size,mat=detail,group='Frame',bevel=.0008):
 bpy.ops.mesh.primitive_cube_add(size=1,location=loc);o=bpy.context.object;o.scale=size;bpy.ops.object.transform_apply(location=False,rotation=False,scale=True);return finish(o,name,mat,group,bevel)
def profile(name,yz,width,mat,group,bevel=.001):
 n=len(yz);v=[(x,y,z)for x in[-width/2,width/2]for y,z in yz];f=[tuple(range(n-1,-1,-1)),tuple(range(n,2*n))]+[(i,(i+1)%n,(i+1)%n+n,i+n)for i in range(n)]
 me=bpy.data.meshes.new(name);me.from_pydata(v,[],f);me.update();o=bpy.data.objects.new(name,me);bpy.context.collection.objects.link(o);return finish(o,name,mat,group,bevel)
def ring(name,y0,y1,z,outer,inner,mat=steel,group='Barrel'):
 n=40;v=[]
 for y,r in[(y0,outer),(y1,outer),(y0,inner),(y1,inner)]:v.extend((r*math.cos(a*2*math.pi/n),y,z+r*math.sin(a*2*math.pi/n))for a in range(n))
 f=[]
 for a in range(n):
  b=(a+1)%n;f.extend([(a,b,n+b,n+a),(2*n+a,3*n+a,3*n+b,2*n+b),(a,2*n+a,2*n+b,b),(n+a,n+b,3*n+b,3*n+a)])
 me=bpy.data.meshes.new(name);me.from_pydata(v,[],f);me.update();o=bpy.data.objects.new(name,me);bpy.context.collection.objects.link(o);return finish(o,name,mat,group)

# Original compact closed-bolt silhouette, metres; no real brand or copied mesh.
body=box('S9 receiver',(0,0,.026),(.048,.265,.059),steel,'Receiver',.003)
cut=box('S9 port cutter',(.025,-.008,.036),(.018,.056,.024),dark,'Temporary',.001)
bpy.context.view_layer.objects.active=body;mod=body.modifiers.new('Open receiver port','BOOLEAN');mod.operation='DIFFERENCE';mod.object=cut;bpy.ops.object.modifier_apply(modifier=mod.name);bpy.data.objects.remove(cut,do_unlink=True);parts.pop('Temporary')
box('S9 lower chassis',(0,-.015,-.014),(.044,.235,.026),poly,'Receiver',.003)
box('S9 foreend',(0,-.183,.010),(.050,.105,.052),poly,'Receiver',.004)
ring('S9 barrel',-.294,-.09,.028,.009,.0045)
ring('S9 muzzle sleeve',-.312,-.286,.028,.012,.007,detail)
ring('S9 front sight hoop',-.263,-.257,.073,.011,.007,detail,'Receiver')
box('S9 front sight base',(0,-.260,.054),(.022,.020,.023),detail,'Receiver',.001)
box('S9 front sight post',(0,-.260,.068),(.002,.003,.012),detail,'Receiver',.0004)
box('S9 rear sight base',(0,.105,.061),(.030,.021,.010),detail,'Receiver',.001)
for side in [-1,1]:
 box('S9 rear sight ear',(side*.010,.105,.071),(.006,.014,.017),detail,'Receiver',.0008)
 for y in [-.218,-.200,-.182,-.164]:
  box('S9 foreend recessed panel',(side*.0255,y,.015),(.0015,.010,.022),dark,'Receiver',.0006)
 for n in range(8):
  o=box('S9 grip traction',(side*.019,.055+n*.0018,-.045-n*.007),(.0015,.030,.002),detail,'Receiver',.0004);o.rotation_euler.x=math.radians(-9)
profile('S9 pistol grip',[(.025,-.018),(.064,-.018),(.091,-.117),(.045,-.124),(.025,-.100)],.037,poly,'Receiver',.004)
box('S9 grip heel',(0,.068,-.122),(.040,.049,.008),poly,'Receiver',.0015)
profile('S9 magazine well',[(-.114,-.010),(-.067,-.012),(-.060,-.043),(-.106,-.044)],.039,detail,'Receiver',.0015)
profile('S9 detachable magazine',[(-.107,-.030),(-.070,-.030),(-.047,-.184),(-.085,-.188)],.027,steel,'Magazine',.002)
box('S9 magazine base',(0,-.067,-.186),(.032,.046,.006),poly,'Magazine',.001)
for side in [-1,1]:
 for z in [-.073,-.123,-.163]:
  box('S9 magazine witness recess',(side*.0137,-.080,z),(.001,.006,.007),dark,'Magazine',.0004)
box('S9 magazine catch',(.024,-.089,-.038),(.005,.017,.007),detail,'Receiver',.0008)
curve=bpy.data.curves.new('S9 trigger guard','CURVE');curve.dimensions='3D';curve.resolution_u=1;curve.bevel_depth=.0035;curve.bevel_resolution=3;curve.use_fill_caps=True
sp=curve.splines.new('POLY');points=[(0,-.035,-.024),(0,-.040,-.051),(0,-.024,-.063),(0,.018,-.063),(0,.031,-.040)];sp.points.add(len(points)-1)
for p,co in zip(sp.points,points):p.co=(*co,1)
o=bpy.data.objects.new('S9 trigger guard',curve);bpy.context.collection.objects.link(o);finish(o,o.name,poly,'Receiver')
profile('S9 trigger',[(-.008,-.027),(-.002,-.027),(.006,-.047),(.003,-.054),(-.003,-.049)],.006,detail,'Receiver',.0007)
box('S9 bolt visible through port',(.019,-.010,.035),(.008,.045,.018),detail,'Bolt',.001)
box('S9 charging handle stem',(-.031,.057,.032),(.018,.010,.010),detail,'Bolt',.0008)
box('S9 charging handle knob',(-.044,.057,.032),(.014,.019,.016),poly,'Bolt',.0018)
box('S9 selector',(.027,.043,-.018),(.005,.022,.005),detail,'Receiver',.0008)
box('S9 stock hinge',(0,.143,.017),(.054,.025,.052),detail,'Stock',.002)
for x in [-.015,.015]:
 box('S9 stock strut',(x,.237,.020),(.009,.180,.012),steel,'Stock',.0014)
box('S9 stock cheek support',(0,.227,.035),(.040,.135,.020),poly,'Stock',.003)
box('S9 buttpad',(0,.333,-.005),(.045,.018,.105),poly,'Stock',.004)
for z in [-.042,-.030,-.018,-.006,.006,.018,.030]:
 box('S9 buttpad traction',(0,.343,z),(.034,.002,.003),detail,'Stock',.0005)
for y in [-.111,-.093,-.075,-.057,-.039,-.021,.001,.019,.037,.055,.073]:
 box('S9 top accessory rail',(0,y,.060),(.034,.006,.006),detail,'Receiver',.0006)
for y in [-.231,-.217,-.203,-.189,-.175,-.161]:
 box('S9 lower foreend rail',(0,y,-.021),(.035,.005,.006),detail,'Receiver',.0006)
for x,y,z in [(.025,.100,.024),(-.025,.100,.024),(.025,-.114,.024),(-.025,-.114,.024)]:
 box('S9 receiver fastener',(x,y,z),(.002,.007,.007),detail,'Receiver',.0006)
groups=[]
for name,objects in parts.items():
 bpy.ops.object.select_all(action='DESELECT')
 for o in objects:o.select_set(True)
 bpy.context.view_layer.objects.active=objects[0];bpy.ops.object.join();o=bpy.context.object;o.name='S9_'+name+'_LOD0';bpy.ops.object.transform_apply(location=True,rotation=True,scale=True);groups.append(o)
for name,point in {'RightHandGrip':(0,.052,-.057),'LeftHandGrip':(0,-.186,-.017),'Muzzle':(0,-.313,.028),'MagazineSocket':(0,-.089,-.045),'StockContact':(0,.343,.005)}.items():
 o=bpy.data.objects.new(name,None);bpy.context.collection.objects.link(o);o.location=point
low=[]
for o in groups:
 copy=o.copy();copy.data=o.data.copy();copy.name=o.name.replace('LOD0','LOD1');bpy.context.collection.objects.link(copy);bpy.context.view_layer.objects.active=copy
 mod=copy.modifiers.new('Distance-only derived LOD','DECIMATE');mod.ratio=.38;bpy.ops.object.modifier_apply(modifier=mod.name);low.append(copy)
source=D/'S9.blend';bpy.ops.wm.save_as_mainfile(filepath=str(source));bpy.ops.object.select_all(action='SELECT')
fbx=D/'S9.fbx';bpy.ops.export_scene.fbx(filepath=str(fbx),use_selection=True,object_types={'MESH','EMPTY'},axis_forward='-Z',axis_up='Y',bake_anim=False,path_mode='AUTO',add_leaf_bones=False)
bounds=[o.matrix_world@Vector(v)for o in groups for v in o.bound_box]
report={'status':'ORIGINAL_FICTIONAL_S9_SOURCE_AND_TWO_LODS_NOT_IMPORTED_OR_GAMEPLAY_READY','sourceSha256':sha(source),'fbxSha256':sha(fbx),'generatorSha256':sha(Path(__file__)),'geometry':'Original DevGame geometry; no external model or copied brand','materialsProvenance':'assets-source/art-sample/item-models-v2/PROVENANCE.json; existing own derivations of CC0 texture bases','textureInputs':inputs,'parts':[{'name':o.name,'vertices':len(o.data.vertices),'triangles':sum(len(f.vertices)-2 for f in o.data.polygons)}for o in groups+low],'boundsMetres':{'min':[min(v[i]for v in bounds)for i in range(3)],'max':[max(v[i]for v in bounds)for i in range(3)]},'activeProductOrSaveChanged':False,'newTemplateAdopted':False,'paidOrDownloadedResources':False}
(D/'SOURCE.json').write_text(json.dumps(report,indent=2)+'\n')
for o in low:o.hide_render=True
scene=bpy.context.scene;scene.render.engine='CYCLES';scene.cycles.samples=32;scene.render.resolution_x=1200;scene.render.resolution_y=800;scene.render.resolution_percentage=100;scene.render.film_transparent=True
scene.world=bpy.data.worlds.new('S9 preview studio');scene.world.use_nodes=True;next(n for n in scene.world.node_tree.nodes if n.type=='BACKGROUND').inputs['Color'].default_value=(.24,.27,.31,1);next(n for n in scene.world.node_tree.nodes if n.type=='BACKGROUND').inputs['Strength'].default_value=.5
def aim(o,target):o.rotation_euler=(Vector(target)-o.location).to_track_quat('-Z','Y').to_euler()
for loc,power,size in [((.65,-.5,.7),40,.6),((-.5,-.1,.4),20,.5),((.1,.6,.6),50,.45)]:
 bpy.ops.object.light_add(type='AREA',location=loc);o=bpy.context.object;o.data.energy=power;o.data.shape='DISK';o.data.size=size;aim(o,(0,0,-.025))
bpy.ops.object.camera_add(location=(.65,-.75,.39));cam=bpy.context.object;cam.data.type='ORTHO';cam.data.ortho_scale=.82;aim(cam,(0,.015,-.030));scene.camera=cam;scene.render.image_settings.file_format='PNG';scene.render.image_settings.color_mode='RGBA';scene.render.filepath=str(D/'preview.png');bpy.ops.render.render(write_still=True)
print('S9_ORIGINAL_SOURCE_AND_STUDIO_PREVIEW_COMPLETE_NOT_RUNTIME')
