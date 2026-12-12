"""Фактически импортированный FBX: defaults, canonical binding и контролируемый Opaque fail."""
import bpy,json,sys,math
from pathlib import Path
from mathutils import Vector
ROOT=Path.cwd();P=ROOT/'assets-source/visual-slice/characters/realism-v1-r2';W=ROOT/'work/visual-slice-characters/realism-v1-r2'
style=sys.argv[sys.argv.index('--')+1] if '--' in sys.argv else 'short04';quick='--quick' in sys.argv
bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.fbx(filepath=str(P/('REALISM-CHAR-001-r2-'+style+'.fbx')),use_anim=False)
meshes=[o for o in bpy.context.scene.objects if o.type=='MESH'];report={'hair':style,'default_materials':[],'meshes':[],'threads':4,'renders':[]}
for ob in meshes:
 assert ob.data.uv_layers
 report['meshes'].append({'name':ob.name,'vertices':len(ob.data.vertices),'triangles':sum(len(p.vertices)-2 for p in ob.data.polygons)})
 for mat in ob.data.materials:
  p=next((n for n in mat.node_tree.nodes if n.type=='BSDF_PRINCIPLED'),None)
  report['default_materials'].append({'name':mat.name,'alpha':p.inputs['Alpha'].default_value if p else None,'alpha_linked':p.inputs['Alpha'].is_linked if p else None})
s=bpy.context.scene;s.render.engine='CYCLES';s.cycles.device='CPU';s.cycles.samples=32 if quick else 64;s.cycles.use_denoising=False;s.render.threads_mode='FIXED';s.render.threads=4;s.render.resolution_x=750;s.render.resolution_y=900;s.render.resolution_percentage=100
s.world=bpy.data.worlds.new('QA neutral studio');s.world.use_nodes=True;s.world.node_tree.nodes['Background'].inputs['Color'].default_value=(.12,.14,.15,1);s.world.node_tree.nodes['Background'].inputs['Strength'].default_value=.5
for loc,power,size in [((1,-2,3),180,2),((-2,-1,2),90,2),((0,2,3),200,2)]:
 bpy.ops.object.light_add(type='AREA',location=loc);l=bpy.context.object;l.data.energy=power;l.data.size=size;l.rotation_euler=(Vector((0,0,1.6))-l.location).to_track_quat('-Z','Y').to_euler()
bpy.ops.object.camera_add();camera=bpy.context.object;s.camera=camera
camera.location=(.25,-3,1.65);camera.rotation_euler=(Vector((0,-.04,1.61))-camera.location).to_track_quat('-Z','Y').to_euler();camera.data.type='ORTHO';camera.data.ortho_scale=.52
if not quick:
 s.render.filepath=str(P/('reimport-default-'+style+'.png'));bpy.ops.render.render(write_still=True);report['renders'].append(s.render.filepath)
entries=json.loads((P/'MATERIAL_BINDING.json').read_text())['bindings']
materials={};eye=None
for entry in entries:
 name=entry['material']
 if 'short04' in name:name=name.replace('short04',style);entry=dict(entry);entry['material']=name;entry['albedo']='textures/DevGame_'+style+'_brown_albedo.png'
 mat=bpy.data.materials.new('Bound '+name);mat.use_nodes=True;mat.use_backface_culling=False;nt=mat.node_tree;p=nt.nodes.get('Principled BSDF');p.inputs['Roughness'].default_value=1-entry.get('smoothness',.2)
 if 'albedo' in entry:
  tx=nt.nodes.new('ShaderNodeTexImage');tx.image=bpy.data.images.load(str(P/entry['albedo']),check_existing=True);tx.image.colorspace_settings.name='sRGB';nt.links.new(tx.outputs['Color'],p.inputs['Base Color'])
  if entry.get('alpha_from_albedo'):nt.links.new(tx.outputs['Alpha'],p.inputs['Alpha']);eye=(p,tx,nt)
  if entry['mode']=='Cutout':
   threshold=nt.nodes.new('ShaderNodeMath');threshold.operation='GREATER_THAN';threshold.inputs[1].default_value=entry['cutoff'];nt.links.new(tx.outputs['Alpha'],threshold.inputs[0]);nt.links.new(threshold.outputs[0],p.inputs['Alpha'])
 if entry['mode']=='Transparent':p.inputs['Alpha'].default_value=entry['color_rgba'][3];p.inputs['Base Color'].default_value=(1,1,1,1);p.inputs['Specular IOR Level'].default_value=.025
 if 'normal' in entry:
  tx=nt.nodes.new('ShaderNodeTexImage');tx.image=bpy.data.images.load(str(P/entry['normal']),check_existing=True);tx.image.colorspace_settings.name='Non-Color';nm=nt.nodes.new('ShaderNodeNormalMap');nm.inputs['Strength'].default_value=entry['normal_scale'];nt.links.new(tx.outputs['Color'],nm.inputs['Color']);nt.links.new(nm.outputs['Normal'],p.inputs['Normal'])
 if 'metallic_smoothness' in entry:
  tx=nt.nodes.new('ShaderNodeTexImage');tx.image=bpy.data.images.load(str(P/entry['metallic_smoothness']),check_existing=True);tx.image.colorspace_settings.name='Non-Color';sep=nt.nodes.new('ShaderNodeSeparateColor');nt.links.new(tx.outputs['Color'],sep.inputs['Color']);nt.links.new(sep.outputs['Red'],p.inputs['Metallic']);inv=nt.nodes.new('ShaderNodeMath');inv.operation='SUBTRACT';inv.inputs[0].default_value=1;nt.links.new(tx.outputs['Alpha'],inv.inputs[1]);nt.links.new(inv.outputs[0],p.inputs['Roughness'])
 materials[name]=mat
for ob in meshes:
 for slot in ob.material_slots:
  original=slot.material.name;assert original in materials,original;slot.material=materials[original]
assert eye and eye[0].inputs['Alpha'].is_linked
s.render.filepath=str(P/('reimport-bound-'+style+'-portrait.png'));bpy.ops.render.render(write_still=True);report['renders'].append(s.render.filepath)
if not quick:
 bpy.ops.wm.save_as_mainfile(filepath=str(P/'REALISM-CHAR-001-r2-reimport-preview.blend'))
 camera.location=(.4,-3,1.65);camera.rotation_euler=(Vector((0,-.01,1.4))-camera.location).to_track_quat('-Z','Y').to_euler();camera.data.ortho_scale=.95
 s.render.filepath=str(P/'reimport-bound-upperbody.png');bpy.ops.render.render(write_still=True);report['renders'].append(s.render.filepath)
 camera.location=(.25,-3,1.65);camera.rotation_euler=(Vector((0,-.04,1.61))-camera.location).to_track_quat('-Z','Y').to_euler();camera.data.ortho_scale=.52
 p,tx,nt=eye
 for link in list(p.inputs['Alpha'].links):nt.links.remove(link)
 p.inputs['Alpha'].default_value=1
 s.render.filepath=str(W/'regression-opaque-eye-negative.png');bpy.ops.render.render(write_still=True);report['negative_render']=s.render.filepath
report['eye_alpha_binding_pass']=True;report['unity_verified']=False
(W/('reimport-'+style+'.json')).write_text(json.dumps(report,ensure_ascii=False,indent=2));print('REIMPORT_CHECK',json.dumps({'hair':style,'default_materials':report['default_materials'],'eye_alpha_binding_pass':True}))
