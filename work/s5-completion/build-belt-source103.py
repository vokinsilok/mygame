"""Original artifact-belt geometry and icons only; no Unity/product/save writes."""
import bpy,bmesh,hashlib,json,math
from pathlib import Path
from mathutils import Vector
R=Path('/Users/vokinsilok/DevGame');D=R/'assets-source/s5/artifact-belt-v1';D.mkdir(parents=True,exist_ok=True);assert not list(D.iterdir())
V=R/'assets-source/art-sample/item-models-v2';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
bpy.ops.wm.read_factory_settings(use_empty=True);bpy.context.scene.unit_settings.system='METRIC';inputs={};parts={}
def material(name,mapName=None,colour=(.08,.09,.08),metal=0,rough=.7):
 m=bpy.data.materials.new(name);m.use_nodes=True;s=next(n for n in m.node_tree.nodes if n.type=='BSDF_PRINCIPLED');s.inputs['Base Color'].default_value=(*colour,1);s.inputs['Metallic'].default_value=metal;s.inputs['Roughness'].default_value=rough
 if mapName:
  for role,file in [('Base Color',mapName+'_BaseColor.png'),('Normal','Fine_NormalGL.png'if mapName!='Steel'else'Metal_NormalGL.png')]:
   p=V/'textures'/file;assert p.is_file();inputs[str(p.relative_to(R))]=H(p);im=bpy.data.images.load(str(p),check_existing=True);im.colorspace_settings.name='sRGB'if role=='Base Color'else'Non-Color';node=m.node_tree.nodes.new('ShaderNodeTexImage');node.image=im
   if role=='Normal':
    n=m.node_tree.nodes.new('ShaderNodeNormalMap');n.inputs['Strength'].default_value=.4;m.node_tree.links.new(node.outputs['Color'],n.inputs['Color']);m.node_tree.links.new(n.outputs['Normal'],s.inputs['Normal'])
   else:m.node_tree.links.new(node.outputs['Color'],s.inputs[role])
 return m
cloth=material('ArtifactBelt_CanvasOlive','CanvasOlive');metal=material('ArtifactBelt_DarkSteel','Steel',metal=.75,rough=.5);rubber=material('ArtifactBelt_InsulatingLiner','Rubber');thread=material('ArtifactBelt_Stitch',colour=(.33,.31,.20),rough=.85);label=material('ArtifactBelt_Label',colour=(.53,.39,.11),rough=.8)
def finish(o,name,mat,group,bevel=0):
 o.name=name;bpy.ops.object.select_all(action='DESELECT');o.select_set(True);bpy.context.view_layer.objects.active=o
 if o.type=='CURVE':bpy.ops.object.convert(target='MESH');o=bpy.context.object
 if bevel:
  mod=o.modifiers.new('Original sewn edges','BEVEL');mod.width=bevel;mod.segments=2;bpy.ops.object.modifier_apply(modifier=mod.name)
 bm=bmesh.new();bm.from_mesh(o.data);bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces));bm.to_mesh(o.data);bm.free();o.data.materials.clear();o.data.materials.append(mat)
 bpy.ops.object.select_all(action='DESELECT');o.select_set(True);bpy.context.view_layer.objects.active=o;bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT');bpy.ops.uv.smart_project(angle_limit=math.radians(66),island_margin=.015);bpy.ops.object.mode_set(mode='OBJECT');parts.setdefault(group,[]).append(o);return o

def box(name,loc,size,mat=cloth,group='Pouches',angle=0,bevel=.002):
 bpy.ops.mesh.primitive_cube_add(size=1,location=loc);o=bpy.context.object;o.scale=size;bpy.ops.object.transform_apply(location=False,rotation=False,scale=True);o.rotation_euler.z=angle;return finish(o,name,mat,group,bevel)

def curve(name,points,radius,mat,group):
 c=bpy.data.curves.new(name,'CURVE');c.dimensions='3D';c.resolution_u=1;c.bevel_depth=radius;c.bevel_resolution=2;c.use_fill_caps=True;sp=c.splines.new('POLY');sp.points.add(len(points)-1)
 for p,co in zip(sp.points,points):p.co=(*co,1)
 o=bpy.data.objects.new(name,c);bpy.context.collection.objects.link(o);return finish(o,name,mat,group)
# An original ellipse strap with real thickness; units metres, front=-Y, up=Z.
n=64;vertices=[]
for rx,ry,z in[(.166,.119,-.027),(.166,.119,.027),(.158,.111,-.027),(.158,.111,.027)]:vertices.extend((rx*math.sin(2*math.pi*i/n),-ry*math.cos(2*math.pi*i/n),z)for i in range(n))
faces=[]
for i in range(n):
 k=(i+1)%n;faces.extend([(i,k,n+k,n+i),(2*n+i,3*n+i,3*n+k,2*n+k),(i,2*n+i,2*n+k,k),(n+i,n+k,3*n+k,3*n+i)])
me=bpy.data.meshes.new('Original webbing');me.from_pydata(vertices,[],faces);me.update();o=bpy.data.objects.new('Belt webbing',me);bpy.context.collection.objects.link(o);finish(o,o.name,cloth,'Base')
for z in[-.022,.022]:curve('Continuous stitch',[(.167*math.sin(2*math.pi*i/n),-.120*math.cos(2*math.pi*i/n),z)for i in range(n+1)],.00065,thread,'Base')
# Simple original hardware; no copied brand or printed claim of real protective properties.
curve('Front buckle',[(x,-.129,z)for x,z in[(-.030,-.024),(.030,-.024),(.030,.024),(-.030,.024),(-.030,-.024)]],.0035,metal,'Base')
box('Buckle centre',(0,-.132,0),(.037,.009,.034),metal,'Base',bevel=.002)
box('Buckle release',(0,-.139,0),(.012,.006,.020),rubber,'Base',bevel=.001)
anchors={}
for i,angle in enumerate([-.55,.55,-1.55,1.55,-2.60,2.60]):
 def point(x,y,z):
  # Local pouch front points away from the torso; widths keep clear of adjacent pouches.
  return (math.sin(angle)*.166+math.cos(angle)*x-math.sin(angle)*y,-math.cos(angle)*.119+math.sin(angle)*x+math.cos(angle)*y,z)
 box('Cell '+str(i+1),point(0,-.026,-.036),(.060,.049,.096),cloth,angle=angle,bevel=.004)
 box('Cell rigid liner '+str(i+1),point(0,-.053,-.031),(.047,.004,.071),rubber,angle=angle,bevel=.002)
 box('Cell lid '+str(i+1),point(0,-.030,.016),(.064,.055,.014),cloth,angle=angle,bevel=.003)
 box('Cell front strap '+str(i+1),point(0,-.058,-.017),(.016,.006,.063),cloth,angle=angle,bevel=.001)
 box('Cell snap '+str(i+1),point(0,-.063,-.027),(.012,.005,.014),metal,angle=angle,bevel=.0015)
 for x in[-.023,.023]:
  curve('Cell stitched side '+str(i+1),[point(x,-.052,z)for z in[-.075,-.020,.012]],.0006,thread,'Pouches')
 for x in[-.016,0,.016]:box('Original label stripe '+str(i+1),point(x,-.057,-.062),(.006,.002,.013),label,angle=angle,bevel=.0005)
 anchors['Artifact'+str(i+1)]=point(0,-.026,-.022)
groups=[]
for name,objects in parts.items():
 bpy.ops.object.select_all(action='DESELECT')
 for o in objects:o.select_set(True)
 bpy.context.view_layer.objects.active=objects[0];bpy.ops.object.join();o=bpy.context.object;o.name='ArtifactBelt_'+name+'_LOD0';bpy.ops.object.transform_apply(location=True,rotation=True,scale=True);groups.append(o)
for name,point in dict(WaistMount=(0,0,0),**anchors).items():
 o=bpy.data.objects.new(name,None);bpy.context.collection.objects.link(o);o.location=point
low=[]
for o in groups:
 c=o.copy();c.data=o.data.copy();c.name=o.name.replace('LOD0','LOD1');bpy.context.collection.objects.link(c);bpy.context.view_layer.objects.active=c;mod=c.modifiers.new('Distance-only LOD','DECIMATE');mod.ratio=.38;bpy.ops.object.modifier_apply(modifier=mod.name);low.append(c)
blend=D/'ArtifactBelt.blend';bpy.ops.wm.save_as_mainfile(filepath=str(blend));bpy.ops.object.select_all(action='SELECT');fbx=D/'ArtifactBelt.fbx';bpy.ops.export_scene.fbx(filepath=str(fbx),use_selection=True,object_types={'MESH','EMPTY'},axis_forward='-Z',axis_up='Y',bake_anim=False,path_mode='AUTO',add_leaf_bones=False)
bounds=[o.matrix_world@Vector(v)for o in groups for v in o.bound_box]
report={'status':'ORIGINAL_BELT_SOURCE_TWO_LODS_NOT_IMPORTED_OR_RUNTIME_READY','sourceSha256':H(blend),'fbxSha256':H(fbx),'generatorSha256':H(Path(__file__)),'geometry':'Original DevGame six-cell waist belt, no external model or copied brand','materialsProvenance':'assets-source/art-sample/item-models-v2/PROVENANCE.json; existing own derivations of CC0 bases','textureInputs':inputs,'parts':[{'name':o.name,'vertices':len(o.data.vertices),'triangles':sum(len(f.vertices)-2 for f in o.data.polygons)}for o in groups+low],'anchors':anchors,'boundsMetres':{'min':[min(v[i]for v in bounds)for i in range(3)],'max':[max(v[i]for v in bounds)for i in range(3)]},'publicVisualPolicy':'All6closed cells, no actual contents/UID/condition shown; gameplay remains existing template80/slots13..19','activeProductOrSaveChanged':False,'sceneWritten':False,'paidOrDownloadedResources':False}
(D/'SOURCE.json').write_text(json.dumps(report,indent=2)+'\n')
for o in low:o.hide_render=True
scene=bpy.context.scene;scene.render.engine='CYCLES';scene.cycles.samples=32;scene.render.film_transparent=True;scene.render.image_settings.file_format='PNG';scene.render.image_settings.color_mode='RGBA';scene.world=bpy.data.worlds.new('Belt studio');scene.world.use_nodes=True;next(n for n in scene.world.node_tree.nodes if n.type=='BACKGROUND').inputs['Strength'].default_value=.5

def aim(o,p=(0,0,-.025)):o.rotation_euler=(Vector(p)-o.location).to_track_quat('-Z','Y').to_euler()
for loc,power,size in [((.6,-.6,.7),40,.6),((-.5,-.1,.4),20,.5),((.1,.6,.6),50,.45)]:
 bpy.ops.object.light_add(type='AREA',location=loc);o=bpy.context.object;o.data.energy=power;o.data.shape='DISK';o.data.size=size;aim(o)
bpy.ops.object.camera_add(location=(.65,-.8,.65));cam=bpy.context.object;cam.data.type='ORTHO';cam.data.ortho_scale=.63;aim(cam);scene.camera=cam
for name,x,y in [('preview',1200,900),('ArtifactBelt',256,256)]:
 scene.render.resolution_x=x;scene.render.resolution_y=y;scene.render.resolution_percentage=100;scene.render.filepath=str(D/(name+'.png'));bpy.ops.render.render(write_still=True)
print('BELT_ORIGINAL_GEOMETRY_LODS_AND_ICON_COMPLETE_NO_PRODUCT_SAVE_WRITES')
