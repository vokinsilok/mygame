"""Адресная очистка вырожденных граней после фасок без изменения видимых поверхностей."""
import bpy,json,time
from pathlib import Path
P=Path('/Users/vokinsilok/DevGame/assets-source/model-production/personal-locker-game-v1')
bpy.ops.wm.open_mainfile(filepath=str(P/'source/PersonalLocker_game_v1.blend'))
report={}
for o in bpy.data.objects:
 if not o.name.startswith('Locker_') or o.type!='MESH': continue
 old=o.data; old.update(); valid=[p for p in old.polygons if p.area>=1e-14]; faces=[[old.loops[i].vertex_index for i in p.loop_indices] for p in valid]; uv=[tuple(old.uv_layers.active.data[i].uv) for p in valid for i in p.loop_indices]; ns=[tuple(old.corner_normals[i].vector) for p in valid for i in p.loop_indices]
 assert all(sum(x*x for x in n)>.99 for n in ns)
 new=bpy.data.meshes.new(o.name+'_Clean'); new.from_pydata([v.co for v in old.vertices],[],faces)
 for m in old.materials: new.materials.append(m)
 layer=new.uv_layers.new(name='UVMap')
 for i,u in enumerate(uv): layer.data[i].uv=u
 for p,src in zip(new.polygons,valid): p.material_index=src.material_index; p.use_smooth=True
 new.normals_split_custom_set(ns); new.update(); o.data=new
 report[o.name]={'removedZeroAreaTriangles':len(old.polygons)-len(valid),'triangles':len(valid),'areaThresholdM2':1e-14,'remainingZeroNormals':sum(n.vector.length<.5 for n in new.corner_normals)}
 assert report[o.name]['remainingZeroNormals']==0
(P/'checks/GEOMETRY_CLEANUP.json').write_text(json.dumps(report,indent=2))
# Только render FBX: physics-файл не менялся.
bpy.ops.object.select_all(action='DESELECT'); objects=[bpy.data.objects['PersonalLocker_Game_v1'],bpy.data.objects['Door_Pivot']]+[o for o in bpy.data.objects if o.name.startswith('Locker_') and o.type=='MESH']
for o in objects: o.hide_set(False); o.select_set(True)
bpy.context.view_layer.objects.active=objects[0]
bpy.ops.export_scene.fbx(filepath=str(P/'export/PersonalLocker_game_v1.fbx'),use_selection=True,object_types={'EMPTY','MESH'},use_mesh_modifiers=True,mesh_smooth_type='OFF',use_tspace=True,add_leaf_bones=False,bake_anim=False,global_scale=1,apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y',path_mode='RELATIVE',embed_textures=False,use_custom_props=True)
counts=json.loads((P/'checks/BUILD_COUNTS.json').read_text())
for row in counts['meshes']:
 o=bpy.data.objects[row['name']]; row['triangles']=len(o.data.polygons); row['vertices']=len(o.data.vertices)
for i in range(3): counts['lodTotals'][f'LOD{i}']['triangles']=sum(r['triangles'] for r in counts['meshes'] if r['lod']==i)
(P/'checks/BUILD_COUNTS.json').write_text(json.dumps(counts,indent=2))
for o in objects:
 if o.type=='MESH': o.hide_render=not o.name.endswith('LOD0'); o.hide_set(o.hide_render)
bpy.ops.wm.save_as_mainfile(filepath=str(P/'source/PersonalLocker_game_v1.blend'))
print('CLEANUP_COMPLETE',report)
