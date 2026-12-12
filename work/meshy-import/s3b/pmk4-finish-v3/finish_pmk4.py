"""Local, bounded PMK4 static-display visor reconstruction; never imports raw highpoly."""
import bpy, bmesh, json, math, hashlib, sys, resource, shutil
from pathlib import Path
from mathutils import Vector
from mathutils.geometry import tessellate_polygon

ROOT=Path('/Users/vokinsilok/DevGame')
OUT=ROOT/'work/meshy-import/s3b/pmk4-finish-v3'
SOURCE=ROOT/'work/meshy-import/s3b/prepared/pmk4/PMK4_StaticLODs.blend'
MODE=sys.argv[sys.argv.index('--')+1] if '--' in sys.argv else 'diagnostic'
def save(name,v): (OUT/name).write_text(json.dumps(v,ensure_ascii=False,indent=2)+'\n')
def sha(p):
 with p.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
def aim(o,p):o.rotation_euler=(Vector(p)-o.location).to_track_quat('-Z','Y').to_euler()
def active(o):
 bpy.ops.object.select_all(action='DESELECT');o.select_set(True);bpy.context.view_layer.objects.active=o
def bounds(o):
 ps=[o.matrix_world@Vector(v) for v in o.bound_box]
 mi=[min(p[k] for p in ps) for k in range(3)];ma=[max(p[k] for p in ps) for k in range(3)]
 return {'min':mi,'max':ma,'size':[b-a for a,b in zip(mi,ma)]}

# Hand-authored contour based on approved reference and the derived mesh front view.
# x,z in Blender metres, clockwise from upper left. This is not semantic autodetection.
CONTOUR=[(-.082,.202),(-.077,.211),(-.062,.215),(-.039,.217),(-.018,.2175),(.008,.2165),(.030,.214),(.045,.208),(.052,.198),(.056,.182),(.056,.165),(.052,.153),(.044,.144),(.033,.141),(.022,.143),(.010,.152),(-.001,.167),(-.010,.180),(-.018,.185),(-.025,.185),(-.034,.180),(-.042,.168),(-.052,.153),(-.062,.144),(-.073,.142),(-.081,.146),(-.086,.156),(-.089,.172),(-.089,.188)]
def inside(x,z,poly=CONTOUR):
 c=False;j=len(poly)-1
 for i,(xi,zi) in enumerate(poly):
  xj,zj=poly[j]
  if (zi>z)!=(zj>z) and x<(xj-xi)*(z-zi)/(zj-zi)+xi:c=not c
  j=i
 return c
def lens_face(f, matrix):
 c=matrix@f.calc_center_median()
 return -.130<c.y<-.043 and inside(c.x,c.z)

def setup_render():
 s=bpy.context.scene;s.render.engine='CYCLES';s.cycles.device='CPU';s.cycles.samples=12
 s.cycles.use_denoising=True;s.render.threads_mode='FIXED';s.render.threads=2
 s.render.resolution_x=800;s.render.resolution_y=800;s.render.resolution_percentage=100
 s.render.image_settings.file_format='PNG';s.render.film_transparent=False
 s.world=bpy.data.worlds.new('PMK4_Studio');s.world.use_nodes=True
 s.world.node_tree.nodes.clear();back=s.world.node_tree.nodes.new('ShaderNodeBackground');wo=s.world.node_tree.nodes.new('ShaderNodeOutputWorld');s.world.node_tree.links.new(back.outputs[0],wo.inputs['Surface'])
 back.inputs['Color'].default_value=(.045,.055,.07,1);back.inputs['Strength'].default_value=.45
 s.view_settings.view_transform='AgX'
 target=Vector((0,0,.135));extent=.32
 bpy.ops.object.camera_add();cam=bpy.context.object;cam.data.type='ORTHO';cam.data.ortho_scale=.39;s.camera=cam
 for name,delta,power,size in [('Key',(-.6,-.9,1.5),180,1.1),('Fill',(1,-.1,.7),60,.8),('Rim',(-.7,.8,.8),90,.7)]:
  bpy.ops.object.light_add(type='AREA',location=target+Vector(delta)*extent)
  o=bpy.context.object;o.name=name;o.data.energy=.20*power*extent*extent;o.data.size=size*extent;aim(o,target)
 return s,cam,target
def plain(name,color,rough=.8):
 m=bpy.data.materials.new(name);m.use_nodes=True;m.node_tree.nodes.clear()
 p=m.node_tree.nodes.new('ShaderNodeBsdfPrincipled');o=m.node_tree.nodes.new('ShaderNodeOutputMaterial');m.node_tree.links.new(p.outputs['BSDF'],o.inputs['Surface'])
 p.inputs['Base Color'].default_value=color;p.inputs['Alpha'].default_value=color[3];p.inputs['Roughness'].default_value=rough;return m
def render(s,cam,target,name,delta,override=None):
 cam.location=target+Vector(delta)*.32;aim(cam,target)
 s.view_layers[0].material_override=override;s.render.filepath=str(OUT/name);bpy.ops.render.render(write_still=True)

bpy.ops.wm.open_mainfile(filepath=str(OUT/'PMK4_StaticLODs.blend' if MODE in ['aperture','material_test','deliver'] else SOURCE),load_ui=False)
for o in list(bpy.context.scene.objects):
 if o.type!='MESH':bpy.data.objects.remove(o,do_unlink=True)
original=bpy.data.objects['PMK4_LOD0']
for o in bpy.context.scene.objects:o.hide_render=o!=original
if MODE=='deliver':
 active(original);single=OUT/'PMK4_StaticDisplay_LOD0.fbx'
 bpy.ops.export_scene.fbx(filepath=str(single),use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',global_scale=1,apply_unit_scale=True,bake_anim=False,add_leaf_bones=False,path_mode='STRIP',embed_textures=False,mesh_smooth_type='FACE')
 for o in bpy.context.scene.objects:
  if o.type=='MESH':o.hide_render=o.name!='PMK4_LOD1'
 s,cam,t=setup_render();render(s,cam,t,'LOD1-front-pbr.png',(.35,-1.8,.45))
 bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.fbx(filepath=str(single),use_image_search=False)
 results=[]
 for o in bpy.context.scene.objects:
  if o.type=='MESH':
   o.data.calc_loop_triangles();results.append({'name':o.name,'triangles':len(o.data.loop_triangles),'boundsBlenderZUpMeters':bounds(o),'materials':[m.name for m in o.data.materials],'uvLayers':[u.name for u in o.data.uv_layers]})
 save('STATIC-DISPLAY-VERIFY.json',{'fbx':single.name,'sha256':sha(single),'roundTrip':'Blender FBX export/import','meshes':results,'unityVerified':False})
 print('PMK4_STATIC_LOD0_EXPORTED',flush=True);sys.exit(0)
if MODE=='aperture':
 bm=bmesh.new();bm.from_mesh(original.data);bmesh.ops.delete(bm,geom=[f for f in bm.faces if f.material_index==1],context='FACES');bm.to_mesh(original.data);bm.free()
 s,cam,t=setup_render();render(s,cam,t,'aperture-front.png',(.35,-1.8,.45));sys.exit(0)
if MODE=='material_test':
 m=original.data.materials[1];p=next(n for n in m.node_tree.nodes if n.type=='BSDF_PRINCIPLED')
 p.inputs['Alpha'].default_value=.12;p.inputs['Base Color'].default_value=(.32,.42,.45,.12);p.inputs['Transmission Weight'].default_value=0
 s,cam,t=setup_render();render(s,cam,t,'material-test-front.png',(.35,-1.8,.45));sys.exit(0)
bm=bmesh.new();bm.from_mesh(original.data);bm.faces.ensure_lookup_table()
chosen=[f for f in bm.faces if lens_face(f,original.matrix_world)]
save('SELECTION.json',{'source':str(SOURCE.relative_to(ROOT)),'sha256':sha(SOURCE),'manualContourXZ':CONTOUR,'removedFaceIndices':[f.index for f in chosen],'selectedFaces':len(chosen)})

if MODE=='diagnostic':
 red=plain('ManualVisorSelection',(1,.012,.006,1),.6);original.data.materials.append(red)
 for f in chosen:f.material_index=len(original.data.materials)-1
 bm.to_mesh(original.data);bm.free();original.data.update()
 save('MESH-DIAGNOSTIC.json',{'matrix':list(map(list,original.matrix_world)),'bounds':bounds(original),'materials':[m.name for m in original.data.materials],'images':[{'name':i.name,'size':list(i.size),'path':i.filepath} for i in bpy.data.images], 'chosenCenters':[(list(original.matrix_world@f.center),f.index) for f in original.data.polygons if f.material_index==len(original.data.materials)-1]})
 s,cam,t=setup_render();render(s,cam,t,'selection-front.png',(0,-1.8,.05));render(s,cam,t,'selection-angle.png',(.35,-1.8,.45))
 print('PMK4_SELECTION_RENDERED',flush=True)
 sys.exit(0)

# Remove the old lens, including overlapping back sheets, only inside the manual
# front aperture. Any-vertex selection avoids leaving opaque sawteeth under glass.
def near_contour(c):
 p=Vector((c.x,c.z))
 for i,aa in enumerate(CONTOUR):
  a=Vector(aa);b=Vector(CONTOUR[(i+1)%len(CONTOUR)]);ab=b-a;t=max(0,min(1,(p-a).dot(ab)/ab.length_squared))
  if (p-(a+ab*t)).length<.0015:return True
 return False
chosen=[f for f in bm.faces if lens_face(f,original.matrix_world) or (
 -.130<(original.matrix_world@f.calc_center_median()).y<-.043 and near_contour(original.matrix_world@f.calc_center_median()) and any(
 -.130<(original.matrix_world@v.co).y<-.043 and inside((original.matrix_world@v.co).x,(original.matrix_world@v.co).z) for v in f.verts))]
uv=bm.loops.layers.uv.active
retained_uv_before=[tuple(tuple(loop[uv].uv) for loop in f.loops) for f in bm.faces if f not in set(chosen)]
removed=len(chosen);bmesh.ops.delete(bm,geom=chosen,context='FACES')
retained_uv_after=[tuple(tuple(loop[uv].uv) for loop in f.loops) for f in bm.faces]
assert retained_uv_before==retained_uv_after
bm.to_mesh(original.data);bm.free();original.data.update()
for o in list(bpy.context.scene.objects):
 if o.type=='MESH' and o!=original:bpy.data.objects.remove(o,do_unlink=True)
original.parent=None;active(original);bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
body=original.data.materials[0];body.name='PMK4_RubberBody_M0';body.node_tree.nodes.clear()
# Remap unchanged source maps. Only this new package receives copies.
texdir=OUT/'textures';texdir.mkdir(exist_ok=True)
stage=ROOT/'work/meshy-import/s3b/staged/pmk4-v1/textures'
maps={key:'m000_material-0_'+key+'.png' for key in ['BaseColor','Normal','MetallicSmoothness','AO']}
for name in maps.values():shutil.copy2(stage/name,texdir/name)
for img in list(bpy.data.images):bpy.data.images.remove(img)
nodes=body.node_tree.nodes;links=body.node_tree.links
shader=nodes.new('ShaderNodeBsdfPrincipled');output=nodes.new('ShaderNodeOutputMaterial');links.new(shader.outputs[0],output.inputs['Surface'])
textures={}
for key,name in maps.items():
 n=nodes.new('ShaderNodeTexImage');n.label=key;n.image=bpy.data.images.load(str(texdir/name),check_existing=True)
 n.image.colorspace_settings.name='sRGB' if key=='BaseColor' else 'Non-Color';textures[key]=n
links.new(textures['BaseColor'].outputs['Color'],shader.inputs['Base Color'])
normal=nodes.new('ShaderNodeNormalMap');links.new(textures['Normal'].outputs['Color'],normal.inputs['Color']);links.new(normal.outputs['Normal'],shader.inputs['Normal'])
sep=nodes.new('ShaderNodeSeparateColor');links.new(textures['MetallicSmoothness'].outputs['Color'],sep.inputs['Color']);links.new(sep.outputs[0],shader.inputs['Metallic'])
inv=nodes.new('ShaderNodeMath');inv.operation='SUBTRACT';inv.inputs[0].default_value=1;links.new(textures['MetallicSmoothness'].outputs['Alpha'],inv.inputs[1]);links.new(inv.outputs[0],shader.inputs['Roughness'])
glass=plain('PMK4_ClearVisor_M1',(.32,.42,.45,.12),.075)
gs=next(n for n in glass.node_tree.nodes if n.type=='BSDF_PRINCIPLED');gs.inputs['Transmission Weight'].default_value=0;gs.inputs['IOR'].default_value=1.47
glass.diffuse_color=(.32,.42,.45,.12);glass.surface_render_method='DITHERED';glass.use_transparency_overlap=False

def contour(steps):
 result=[]
 for i,b in enumerate(CONTOUR):
  a=Vector(CONTOUR[(i-1)%len(CONTOUR)]);b=Vector(b);c=Vector(CONTOUR[(i+1)%len(CONTOUR)]);d=Vector(CONTOUR[(i+2)%len(CONTOUR)])
  for j in range(steps):
   t=j/steps;p=.5*((2*b)+(-a+c)*t+(2*a-5*b+4*c-d)*t*t+(-a+3*b-3*c+d)*t*t*t)
   result.append(p)
 return result
def surface_y(x,z):return -.098+6.0*(x+.018)**2+.025*(z-.185)
def add_glass(lod,steps,rings,rim_sides):
 boundary=contour(steps);n=len(boundary);center=Vector((-.020,.201));verts=[];faces=[];mats=[]
 def add(x,z):verts.append((x,surface_y(x,z),z));return len(verts)-1
 add(center.x,center.y)
 for ring in range(1,rings+1):
  r=ring/rings
  for v in boundary:
   p=center+(v-center)*r;add(p.x,p.y)
 for i in range(n):faces.append((0,1+i,1+(i+1)%n));mats.append(1)
 for ring in range(rings-1):
  a=1+ring*n;b=a+n
  for i in range(n):faces.append((a+i,b+i,b+(i+1)%n,a+(i+1)%n));mats.append(1)
 rim_start=len(verts)
 for i,p in enumerate(boundary):
  tangent=(boundary[(i+1)%n]-boundary[(i-1)%n]).normalized();outward=Vector((-tangent.y,tangent.x))
  for j in range(rim_sides):
   a=math.tau*j/rim_sides;q=p+outward*(.0032*math.cos(a))
   verts.append((q.x,surface_y(q.x,q.y)-.001+.0020*math.sin(a),q.y))
 for i in range(n):
  for j in range(rim_sides):
   faces.append((rim_start+i*rim_sides+j,rim_start+((i+1)%n)*rim_sides+j,rim_start+((i+1)%n)*rim_sides+(j+1)%rim_sides,rim_start+i*rim_sides+(j+1)%rim_sides));mats.append(0)
 mesh=bpy.data.meshes.new('PMK4_RebuiltVisor');mesh.from_pydata(verts,[],faces);mesh.materials.append(body);mesh.materials.append(glass)
 uvs=mesh.uv_layers.new(name='UVMap')
 for f,mi in zip(mesh.polygons,mats):
  f.material_index=mi;f.use_smooth=True
  for li in f.loop_indices:
   x,y,z=verts[mesh.loops[li].vertex_index]
   uvs.data[li].uv=((x+.1)/.18,(z-.135)/.09) if mi else (.5436+(x+.02)*.02,.873+(z-.18)*.02)
 piece=bpy.data.objects.new('RebuiltVisor',mesh);bpy.context.scene.collection.objects.link(piece)
 active(lod);piece.select_set(True);bpy.ops.object.join()

lods=[];rows=[]
for index,(budget,steps,rings,rim_sides) in enumerate([(18000,2,4,6),(6000,1,3,5),(1800,1,2,4)]):
 lod=original if index==0 else original.copy()
 if index:
  # copy the repaired body without the previously added visor
  lod.data=body_base.copy();bpy.context.scene.collection.objects.link(lod)
 lod.name='PMK4_LOD'+str(index)
 if index==0:body_base=lod.data.copy()
 if index:
  active(lod);bb=bmesh.new();bb.from_mesh(lod.data)
  bmesh.ops.dissolve_degenerate(bb,dist=.000002,edges=list(bb.edges))
  over=[e for e in bb.edges if len(e.link_faces)>2]
  if over:bmesh.ops.split_edges(bb,edges=over)
  bb.to_mesh(lod.data);bb.free()
  lod.data.calc_loop_triangles();initial=len(lod.data.loop_triangles)
  modifier=lod.modifiers.new('DisplayLOD','DECIMATE');modifier.ratio=max(.01,(budget-650 if index==1 else budget-290)/initial);modifier.use_collapse_triangulate=True
  bpy.ops.object.modifier_apply(modifier=modifier.name)
 add_glass(lod,steps,rings,rim_sides)
 active(lod)
 if lod.data.has_custom_normals:bpy.ops.mesh.customdata_custom_splitnormals_clear()
 bb=bmesh.new();bb.from_mesh(lod.data);bmesh.ops.recalc_face_normals(bb,faces=list(bb.faces))
 # Source rubber keeps its authored smooth/sharp settings; the new lens is smooth.
 bb.to_mesh(lod.data);bb.free();lod.data.update();lod.data.calc_loop_triangles()
 rows.append({'name':lod.name,'budget':budget,'triangles':len(lod.data.loop_triangles),'vertices':len(lod.data.vertices),'boundsBlenderZUpMeters':bounds(lod),'materials':[m.name for m in lod.data.materials]})
 lods.append(lod)

# Export only the three meshes, no camera/lights or source/raw dependencies.
bpy.ops.object.select_all(action='DESELECT')
for o in lods:o.select_set(True)
fbx=OUT/'PMK4_StaticLODs.fbx'
bpy.ops.export_scene.fbx(filepath=str(fbx),use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',global_scale=1,apply_unit_scale=True,bake_anim=False,add_leaf_bones=False,path_mode='STRIP',embed_textures=False,mesh_smooth_type='FACE')
for o in lods:o.hide_render=o!=lods[0]
blend=OUT/'PMK4_StaticLODs.blend';bpy.ops.wm.save_as_mainfile(filepath=str(blend))
save('PREPARED.json',{'assetId':'pmk4','status':'derived-static-visual-review-pending','sourceDerived':str(SOURCE.relative_to(ROOT)),'sourceSHA256':sha(SOURCE),'sourceRawSHA256':'6a64d1aff37b6e50fb1ecb0ee26732c368faed457002ea4ea27710c8073c8fee','fbx':fbx.name,'fbxSHA256':sha(fbx),'blend':blend.name,'blendSHA256':sha(blend),'removedOldVisorFaces':removed,'retainedBodyUVExact':retained_uv_before==retained_uv_after,'bodyReunwrap':False,'lods':rows,'peakGiB':resource.getrusage(resource.RUSAGE_SELF).ru_maxrss/1024**3,'unityVerified':False,'inGameVerified':False,'ownerAccepted':False})
save('MATERIALS.json',{'fbxAxes':{'forward':'-Z','up':'Y'},'globalScale':1,'materials':[{'fbxMaterialName':body.name,'shader':'Standard','mode':'Opaque','maps':{k:'textures/'+v for k,v in maps.items()},'normalConvention':'OpenGL+Y','occlusionStrength':1,'bodyUVPreserved':True},{'fbxMaterialName':glass.name,'shader':'Standard','mode':'Transparent','colorLinearRGBA':[.32,.42,.45,.12],'metallic':0,'roughness':.075,'smoothness':.925,'alpha':.12,'cull':'Off','suggestedUnityProperties':{'_Mode':3,'_SrcBlend':1,'_DstBlend':10,'_ZWrite':0,'renderQueue':3000,'keyword':'_ALPHAPREMULTIPLY_ON'},'blenderPreviewTransmission':0,'IOR':1.47,'doubleSided':True,'notes':'Thin smooth display visor. Unity Standard alpha material needs explicit remap; FBX alone cannot encode full transparency policy.'}]})
s,cam,t=setup_render();clay=plain('PreviewBodyClay',(.22,.25,.28,1),.8)
for view,delta in [('front',(.35,-1.8,.45)),('back',(-.35,1.8,.45)),('side',(1.8,.05,.25))]:
 for style in ['neutral','pbr']:
  # Keep clear visor in neutral view so the replaced opaque surface is observable.
  lods[0].data.materials[0]=clay if style=='neutral' else body
  render(s,cam,t,'LOD0-'+view+'-'+style+'.png',delta)
lods[0].data.materials[0]=body
for o in lods:o.hide_render=o!=lods[2]
render(s,cam,t,'LOD2-front-pbr.png',(.35,-1.8,.45))
save('PREVIEW.json',{'images':['LOD0-'+v+'-'+s+'.png' for v in ['front','back','side'] for s in ['neutral','pbr']],'renderer':'Cycles CPU','threads':2,'samples':12,'neutralBodyOnly':True,'newVisorRetainsTransparency':True,'unityScreenshot':False,'agentVisualReviewCompleted':False})
assert sha(SOURCE)=='380ef40a88736c0816ee33a8a08d0db8b3d347b07c7b04ee4758ebf7201c4f32'
print('PMK4_PRODUCTION_COMPLETE '+json.dumps(rows),flush=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(fbx),use_image_search=False)
verified=[]
for o in bpy.context.scene.objects:
 if o.type=='MESH':
  o.data.calc_loop_triangles();verified.append({'name':o.name,'triangles':len(o.data.loop_triangles),'bounds':bounds(o),'materials':[m.name for m in o.data.materials],'uvLayers':[u.name for u in o.data.uv_layers]})
save('FBX-VERIFY.json',{'roundTrip':'Blender FBX export/import','unityVerified':False,'fbxSHA256':sha(fbx),'meshes':verified})
