"""Один ограниченный offline cloth-run; итог копируется в редактируемый baked mesh."""
from pathlib import Path
import bpy,json,math,time
from mathutils import Vector
from mathutils.bvhtree import BVHTree
P=Path(__file__).resolve().parents[1];W=P.parents[3]/'work/visual-slice-characters/cloth-study-v1'
bpy.ops.wm.open_mainfile(filepath=str(P/'source/CLOTH-STUDY-001-pattern.blend'),load_ui=False,use_scripts=False)
scene=bpy.context.scene;scene.render.threads_mode='FIXED';scene.render.threads=4;ob=bpy.data.objects['SIM_FieldJacket_RestPattern'];initial=[v.co.copy() for v in ob.data.vertices];start=time.monotonic();samples=[]
for frame in range(1,49):
 scene.frame_set(frame);dg=bpy.context.evaluated_depsgraph_get();dg.update();ev=ob.evaluated_get(dg)
 assert all(math.isfinite(x) for v in ev.data.vertices for x in v.co)
 if frame%4==0 or frame==1:
  dist=[(v.co-initial[i]).length for i,v in enumerate(ev.data.vertices)];record={'frame':frame,'seconds':time.monotonic()-start,'max_displacement_m':max(dist),'mean_displacement_m':sum(dist)/len(dist)};samples.append(record);print('CLOTH_FRAME',json.dumps(record),flush=True)
 assert max((v.co-initial[i]).length for i,v in enumerate(ev.data.vertices))<.20,'CLOTH_EXPLOSION_LIMIT'
mesh=bpy.data.meshes.new_from_object(ob.evaluated_get(dg),preserve_all_data_layers=True,depsgraph=dg);mesh.name='Baked_Cloth_Frame48_EditableQuads';baked=bpy.data.objects.new('CLOTH_BakedSurface_Frame48',mesh);scene.collection.objects.link(baked)
for poly in mesh.polygons:poly.use_smooth=True
body=bpy.data.objects['GUIDE_AnatomicalCollision_MPFB_CC0'];tree=BVHTree.FromObject(body,dg);signed=[]
for v in mesh.vertices:
 hit,n,face,dist=tree.find_nearest(v.co)
 if hit is not None:signed.append((v.co-hit).dot(n))
report={'status':'simulated','simulation_runs':2,'addressed_corrections':1,'frames':48,'fps':24,'seconds':time.monotonic()-start,'samples':samples,'quads':len(mesh.polygons),'vertices':len(mesh.vertices),'signed_nearest_body_distance_m':{'min':min(signed),'vertices_below_minus_2mm':sum(d<-.002 for d in signed)},'method':'Настоящий Blender Cloth с gravity/self-collision/body collision и animated cuff pin-goals; никаких геометрических sin/noise складок.','limits':['Cloth — офлайн-формообразование; параметры solver не выдаются за измеренные свойства конкретной ткани.','Baked result не rigged avatar; столкновения/форма требуют реального просмотра.']}
(W/'cloth-simulation.json').write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n')
ob.hide_render=True;ob.hide_set(True);body.hide_render=True
scene.world=bpy.data.worlds.new('ClothStudy_FixedNeutralStudio');scene.world.use_nodes=True;scene.world.node_tree.nodes['Background'].inputs['Color'].default_value=(.12,.14,.15,1);scene.world.node_tree.nodes['Background'].inputs['Strength'].default_value=.4
mat=bpy.data.materials.new('Study_InspectionClay');mat.use_nodes=True;bs=mat.node_tree.nodes.get('Principled BSDF');bs.inputs['Base Color'].default_value=(.25,.28,.30,1);bs.inputs['Roughness'].default_value=.8;mesh.materials.append(mat)
for loc,power,size in [((1,-2,3),180,2),((-2,-1,2),90,2),((0,2,3),200,2)]:
 bpy.ops.object.light_add(type='AREA',location=loc);lamp=bpy.context.object;lamp.data.energy=power;lamp.data.size=size;lamp.rotation_euler=(Vector((0,0,1.4))-lamp.location).to_track_quat('-Z','Y').to_euler()
bpy.ops.object.camera_add(location=(1.2,-1.8,1.62));cam=bpy.context.object;cam.rotation_euler=(Vector((0,0,1.34))-cam.location).to_track_quat('-Z','Y').to_euler();cam.data.type='ORTHO';cam.data.ortho_scale=1.02;scene.camera=cam
scene.render.engine='CYCLES';scene.cycles.device='CPU';scene.cycles.samples=32;scene.cycles.use_denoising=False;scene.render.resolution_x=1400;scene.render.resolution_y=1200;scene.render.resolution_percentage=100;scene.view_settings.view_transform='AgX';scene.view_settings.look='AgX - Medium High Contrast';scene.view_settings.exposure=0
bpy.context.preferences.filepaths.save_version=0;bpy.ops.wm.save_as_mainfile(filepath=str(P/'source/CLOTH-STUDY-001-simulated.blend'),relative_remap=False)
scene.render.filepath=str(W/'simulation-raw-clay.png');bpy.ops.render.render(write_still=True);print('CLOTH_RUN_2_FINAL_COMPLETE',flush=True)
