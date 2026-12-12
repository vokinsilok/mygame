import bpy,pathlib,json,math,hashlib,collections
from mathutils import Vector
base=pathlib.Path(__file__).resolve().parents[1];out=base/'diagnostic-next'
source=bpy.data.objects['Tree_LOD0'];mats={m.name:m for m in source.data.materials}
def stats(o):
 mesh=o.data;mesh.calc_loop_triangles(); uv=mesh.uv_layers.active
 by=collections.Counter();canonical=[];bounds=[]
 for tri in mesh.loop_triangles:
  material=mesh.materials[tri.material_index].name.split('.')[0]; by[material]+=1
  vertices=[]
  for v,li in zip(tri.vertices,tri.loops):
   co=o.matrix_world@mesh.vertices[v].co; tex=uv.data[li].uv
   vertices.append(tuple(round(float(x),5) for x in (*co,*tex)))
  canonical.append((material,tuple(sorted(vertices))))
 for i in range(3):bounds.append([min((o.matrix_world@v.co)[i] for v in mesh.vertices),max((o.matrix_world@v.co)[i] for v in mesh.vertices)])
 return dict(vertices=len(mesh.vertices),polygons=len(mesh.polygons),triangles=len(mesh.loop_triangles),materials=dict(by),uv0=uv.name if uv else None,bounds=bounds,canonicalTrianglesSha256=hashlib.sha256(repr(sorted(canonical)).encode()).hexdigest())
srcstat=stats(source)
source.hide_render=True
for ob in list(bpy.data.objects):ob.hide_set(False);ob.hide_render=True
before=set(bpy.data.objects)
bpy.ops.import_scene.fbx(filepath=str(base.parents[3]/'packages/com.devgame.realism-sample/Content/vegetation/TreePrefab.fbx'))
new=set(bpy.data.objects)-before
imported=next(o for o in new if o.type=='MESH')
for o in new:o.hide_render=False
impstat=stats(imported)
for i,m in enumerate(imported.data.materials):imported.data.materials[i]=mats[m.name.split('.')[0]]
scene=bpy.context.scene;scene.unit_settings.system='METRIC';scene.unit_settings.scale_length=1
bpy.ops.mesh.primitive_plane_add(size=200,location=(0,0,-.002));ground=bpy.context.object
gm=bpy.data.materials.new('Preview_MatteGround');gm.use_nodes=True;gbs=next(n for n in gm.node_tree.nodes if n.type=='BSDF_PRINCIPLED');gbs.inputs['Base Color'].default_value=(.115,.135,.10,1);gbs.inputs['Roughness'].default_value=.92;ground.data.materials.append(gm)
world=bpy.data.worlds.new('Preview_Daylight');world.use_nodes=True;bg=next(n for n in world.node_tree.nodes if n.type=='BACKGROUND');bg.inputs['Color'].default_value=(.65,.77,1,1);bg.inputs['Strength'].default_value=.45;scene.world=world
bpy.ops.object.light_add(type='SUN',location=(5,-6,12));sun=bpy.context.object;sun.data.energy=3;sun.data.angle=math.radians(1.2);sun.rotation_euler=(math.radians(24),math.radians(-25),math.radians(-28))
bpy.ops.object.camera_add(location=(10,-16,7));camera=bpy.context.object;camera.rotation_euler=(Vector((0,0,4.4))-camera.location).to_track_quat('-Z','Y').to_euler();camera.data.type='ORTHO';camera.data.ortho_scale=10.5;scene.camera=camera
scene.render.engine='CYCLES';scene.cycles.device='CPU';scene.cycles.samples=32;scene.cycles.use_denoising=True;scene.render.resolution_x=1250;scene.render.resolution_y=1450;scene.render.resolution_percentage=100;scene.render.image_settings.file_format='PNG';scene.render.filepath=str(out/'roundtrip-production.png');scene.view_settings.view_transform='AgX';scene.view_settings.look='AgX - Medium High Contrast';scene.render.film_transparent=False
report=dict(source=srcstat,packageFbx=impstat,canonicalTrianglesEqual=srcstat['canonicalTrianglesSha256']==impstat['canonicalTrianglesSha256'],render='roundtrip-production.png',note='Из package FBX восстановлены source-материалы по точному имени. Это проверяет geometry/UV/submesh, не Unity shader.')
(out/'ROUNDTRIP.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(report),flush=True)
bpy.ops.render.render(write_still=True)
