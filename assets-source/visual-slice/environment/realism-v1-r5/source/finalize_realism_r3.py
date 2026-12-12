"""Последняя адресная правка: убрать прямоугольный скол, сохранить вмятины.

Проверочные PNG считаются по фактически импортированным OBJ/PBR slots.
Фотографический HDRI остаётся только светом/отражениями; фон прозрачный.
"""
import bpy,math,json,shutil
from pathlib import Path
from mathutils import Vector
ROOT=Path(__file__).resolve().parents[1];OUT=ROOT.parents[3]/'work/visual-slice-environment/realism-v1';EXPORT=ROOT/'export/r3';EXPORT.mkdir(exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=str(ROOT/'source/REALISM-ENV-001_r2.blend'))
scene=bpy.context.scene;scene.render.threads_mode='FIXED';scene.render.threads=4
for poly in bpy.data.objects['Bucket_320mm'].data.polygons:poly.material_index=0
REG=json.loads((ROOT/'materials-r2.json').read_text());groups={'Facade_Window_3m':[],'Bucket_32cm':[],'Context_Ground':[]}
originals=[o for o in scene.objects if o.type=='MESH']
for ob in originals:
    key='Bucket_32cm' if ob.name.startswith('Bucket_') else ('Context_Ground' if ob.name.startswith(('Context_','Footing_')) else 'Facade_Window_3m');groups[key].append(ob)
for name,objects in groups.items():
    bpy.ops.object.select_all(action='DESELECT')
    for ob in objects:ob.select_set(True)
    bpy.context.view_layer.objects.active=objects[0];path=EXPORT/(name+'.obj')
    bpy.ops.wm.obj_export(filepath=str(path),export_selected_objects=True,forward_axis='NEGATIVE_Z',up_axis='Y',export_materials=True,path_mode='RELATIVE',export_triangulated_mesh=True)
    # Штатный exporter печатает vn с4знаками; это не visual defect. Записываем unit-vn с8знаками.
    lines=[]
    for line in path.read_text().splitlines():
        if line.startswith('vn '):
            n=list(map(float,line.split()[1:]));length=math.sqrt(sum(v*v for v in n));line='vn '+' '.join(f'{v/length:.8f}' for v in n)
        lines.append(line)
    path.write_text('\n'.join(lines)+'\n');shutil.copy2(ROOT/'export/r2'/(name+'.mtl'),path.with_suffix('.mtl'))
for ob in originals:ob.hide_render=True
all_added=[];validation=[]
for name in groups:
    before=set(bpy.data.objects);bpy.ops.wm.obj_import(filepath=str(EXPORT/(name+'.obj')),forward_axis='NEGATIVE_Z',up_axis='Y');added=[o for o in bpy.data.objects if o not in before];all_added.extend(added);missing=[]
    for ob in added:
        if ob.type!='MESH':continue
        for slot in ob.material_slots:
            key=slot.material.name.split('.')[0] if slot.material else ''
            if key in REG:slot.material=bpy.data.materials[key]
            else:missing.append(key)
    validation.append({'path':'export/r3/'+name+'.obj','mesh_objects':len(added),'triangles':sum(len(o.data.polygons) for o in added if o.type=='MESH'),'missing_registry_materials':missing,'finite':all(math.isfinite(v) for o in added if o.type=='MESH' for vertex in o.data.vertices for v in vertex.co),'uv_layers':all(o.data.uv_layers.active is not None for o in added if o.type=='MESH'),'rendered_actual_import':True})
scene.cycles.samples=32;scene.render.film_transparent=True;scene.render.image_settings.color_mode='RGBA';cam=scene.camera
for name,position,target,lens in [('mid',(3.35,-5.2,2.40),(0,0,1.45),52),('prop',(-1.6,-1.7,.73),(-.95,-.45,.26),58)]:
    cam.location=position;cam.rotation_euler=(Vector(target)-cam.location).to_track_quat('-Z','Y').to_euler();cam.data.lens=lens;scene.render.filepath=str(OUT/f'REALISM-ENV-001_{name}_r3.png');bpy.ops.render.render(write_still=True)
for ob in all_added:bpy.data.objects.remove(ob,do_unlink=True)
for ob in originals:ob.hide_render=False
cam.location=(3.35,-5.2,2.40);cam.rotation_euler=(Vector((0,0,1.45))-cam.location).to_track_quat('-Z','Y').to_euler();cam.data.lens=52
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'source/REALISM-ENV-001_r3.blend'))
(OUT/'blender-validation-r3.json').write_text(json.dumps({'blender':bpy.app.version_string,'imports':validation,'unit_scale':1,'source_up_axis':'+Z','export_up_axis':'+Y','units':'metres','postprocessing':'same HDRI/area light/exposure0 as r1/r2; no DOF/fog/compositor. Photographic background hidden by film transparency, HDRI lighting/reflections preserved.','normal_serialization':'vendor Blender OBJ 4-decimal normals normalized and serialized with8decimals; no visual change claimed','proof_views':{'facade_close_unchanged':'REALISM-ENV-001_close_r2.png','assembly_actual_import':'REALISM-ENV-001_mid_r3.png','prop_actual_import':'REALISM-ENV-001_prop_r3.png'},'not_unity':True},indent=2)+'\n');print('REALISM_ENV_R3_COMPLETE',flush=True)
