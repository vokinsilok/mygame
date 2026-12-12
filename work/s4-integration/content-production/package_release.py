"""Сводный индекс законченного рабочего экспорта, без записи в Unity."""
from pathlib import Path
import json,hashlib,math
from PIL import Image,ImageDraw,ImageFont
ROOT=Path(__file__).resolve().parents[3];BASE=ROOT/'assets-source/s4/actors-and-vehicles';HERE=Path(__file__).resolve().parent
def digest(p):return hashlib.sha256(p.read_bytes()).hexdigest()
manifest=json.loads((BASE/'MANIFEST.json').read_text());inspection=json.loads((HERE/'export-inspection.json').read_text())
rows={a['key']:a for a in inspection['assets']}
actor_order=['blind-dog','flesh','boar','tushkano','rat','snork','bloodsucker','psy-dog','bayun','horned-elk','zombified-stalker','burer','controller','poltergeist','chimera','pseudogiant']
vehicle_order=['car','offroad','truck','bus','motorcycle','quad','bicycle','boat','helicopter'];order=actor_order+vehicle_order
issues=[];material_bindings={};summary=[]
for a in manifest['assets']:
 key=a.get('profile_key',a.get('model_id'));r=rows[key]
 for flag in ['root_identity','all_meshes_uv','fbx_all_uv','fbx_root_present','fbx_root_identity','source_sha_matches','fbx_sha_matches']:
  if not r[flag]:issues.append(key+': '+flag)
 for flag in ['foreign_asset_roots','source_meshes_without_parent','missing_textures']:
  if r[flag]:issues.append(key+': '+flag)
 if r['source_meshes']!=r['fbx_meshes']:issues.append(key+': FBX mesh count differs')
 if max(r['roundtrip_dimension_delta_m'])>.0001:issues.append(key+': FBX dimensions differ')
 if a['kind']=='actor':
  if r['fbx_armatures']!=1 or len(r['fbx_actions'])!=5 or r['unweighted_vertices'] or not all(any(n==c or n.endswith('|'+c) for n in r['fbx_actions']) for c in ['Idle','Walk','Run','Attack','Death']):issues.append(key+': rig/clip/weight')
  if r['aim_pivot_parent_type']!='BONE' or not r['aim_pivot_parent_bone']:issues.append(key+': aim parent')
  if key=='zombified-stalker' and r['weapon_pivot_death_displacement_m']<.3:issues.append(key+': weapon failed to follow death')
  if r['fbx_death_world_up_dot']>.2 or r['fbx_death_vertical_displacement_m']<a['collision_recommendation']['height_m']*.1:issues.append(key+': FBX Death did not lay down/lower pelvis')
 else:
  if r['seat_anchors']!=a['seats'] or not r['eyes_nested'] or r['fbx_seat_anchors']!=a['seats'] or not r['fbx_eyes_nested']:issues.append(key+': seats/eyes')
 material_bindings.update(r['material_bindings']);a['interchange_inspection']={'source_reopened':True,'fbx_reimported':True,'foreign_roots':len(r['foreign_asset_roots']),'max_dimension_delta_m':max(r['roundtrip_dimension_delta_m']),'uv_present':r['fbx_all_uv'],'root_identity':r['root_identity'],'report':'../../../work/s4-integration/content-production/export-inspection.json'}
 a['art_status']='рабочий игровой контент для интеграции; художественная и игровая приёмка не выполнены'
 a['integration_status']='Blender/FBX осмотрены; Unity импорт, controller, shader, коллизии и игра не проверены'
 a['provenance']='Собственная геометрия/rig/keyframes/пиксели DevGame, 21.11.2026; сторонние ассеты не переносились'
 # Actual source BLEND/FBX remain byte-for-byte the inspected files.
 folder='actors' if a['kind']=='actor' else 'vehicles';(BASE/folder/key/'asset.json').write_text(json.dumps(a,ensure_ascii=False,indent=2)+'\n')
 summary.append({'key':key,'kind':a['kind'],'triangles':[l['triangles'] for l in a['lods']],'size_m':a['lods'][0]['bounds_unity_m']['size'],'seats':a.get('seats'),'blend_sha256':a['files']['blend_sha256'],'fbx_sha256':a['files']['fbx_sha256']})
if set(rows)!=set(order) or len(summary)!=25:issues.append('Неполная матрица25')
if issues:raise RuntimeError('\n'.join(issues))
manifest['assets'].sort(key=lambda a:order.index(a.get('profile_key',a.get('model_id'))))
manifest['status']='Стабильный рабочий пакет25 для Unity binding; не финальная художественная/игровая приёмка'
manifest['interchange_inspection']={'assets':25,'actors':16,'vehicle_families':9,'all_sources_reopened':True,'all_fbx_reimported':True,'foreign_roots':0,'all_uv':True,'unweighted_lod0_vertices':0,'actor_action_count':80,'max_dimension_delta_m':max(max(r['roundtrip_dimension_delta_m']) for r in rows.values()),'report_sha256':digest(HERE/'export-inspection.json'),'report':'../../../work/s4-integration/content-production/export-inspection.json'}
manifest['interchange_inspection']['death_world_up_dot_max']=max(r.get('fbx_death_world_up_dot',0) for r in rows.values())
manifest['interchange_inspection']['blender_roundtrip_note']='Временная сцена: отключены автоматически выведенные importer edit-bone connections и явно назначен action slot. Реальные FBX LclTranslation/quaternion кривые сохранены. Unity playback не проверен.'
manifest['preview_limitations']='Только студийный Blender review; кадры не являются показом игры. Художественные ограничения перечислены в HANDOFF.md.'
manifest['material_bindings']='MATERIALS.json';manifest['requirements']={'actors':16,'vehicle_families':9,'matrix_present':True,'lods_per_asset':3,'clips_per_actor':5,'art_accepted':False,'unity_verified':False}
(BASE/'MATERIALS.json').write_text(json.dumps({'description_ru':'Реальные node/image bindings в осмотренных BLEND. Перенести карты в renderer проекта вручную, сохранив sRGB/linear и OpenGL normals. FBX не переносит shader _PopulationOpacity.','materials':material_bindings},ensure_ascii=False,indent=2)+'\n')
lines=['# Фактические метрики S4 content','', '21.11.2026. Треугольники после производства LOD; размеры в метрах, Unity X/Y/Z. Это геометрические данные, не игровой PASS.','', '| Profile/model key | LOD0 / LOD1 / LOD2, triangles | Размер X × Y × Z, м | Rig / clips или seats / kg |','|---|---:|---|---|']
for a in manifest['assets']:
 key=a.get('profile_key',a.get('model_id'));tr=' / '.join(str(l['triangles']) for l in a['lods']);sz=' × '.join(f'{v:.3f}' for v in a['lods'][0]['bounds_unity_m']['size'])
 detail=f"{rows[key]['source_bones']} bones / 5 clips" if a['kind']=='actor' else f"{a['seats']} seats / {a['empty_chassis_kg']} kg"
 lines.append(f'| {key} | {tr} | {sz} | {detail} |')
lines+=['','Для точных mesh names, bounds min/max, radius/anchors, masses и хешей см. MANIFEST.json. Массы — исходные предложения автора; физика в игре не проверена.','']
(BASE/'METRICS.md').write_text('\n'.join(lines))
font=ImageFont.truetype('/System/Library/Fonts/Supplemental/Arial.ttf',16)
for typ,cols in [('actor',4),('vehicle',3)]:
 assets=[a for a in manifest['assets'] if a['kind']==typ];r=(len(assets)+cols-1)//cols;im=Image.new('RGB',(cols*300,r*326),'#25282a');d=ImageDraw.Draw(im)
 for i,a in enumerate(assets):
  xx=i%cols*300;yy=i//cols*326;key=a.get('profile_key',a.get('model_id'));tile=Image.open(BASE/a['preview']).convert('RGB').resize((300,300));im.paste(tile,(xx,yy));d.text((xx+8,yy+304),key,font=font,fill='white')
 im.save(BASE/'previews'/(typ+'-overview.png'))
pose=Image.new('RGB',(5*180,16*204),'#25282a');d=ImageDraw.Draw(pose)
for i,key in enumerate(actor_order):
 for j,clip in enumerate(['Idle','Walk','Run','Attack','Death']):
  tile=Image.open(BASE/'previews/poses'/(key+'_'+clip+'.png')).convert('RGB');pose.paste(tile,(j*180,i*204));d.text((j*180+4,i*204+181),key+' '+clip,font=font,fill='white')
pose.save(BASE/'previews'/'actor-poses.png')
manifest['files_index']={str(p.relative_to(BASE)):digest(p) for p in sorted(BASE.rglob('*')) if p.is_file() and p.name!='MANIFEST.json' and '__pycache__' not in p.parts}
(BASE/'MANIFEST.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')
proof={'manifest_sha256':digest(BASE/'MANIFEST.json'),'assets':summary,'interchange_issues':issues,'status_ru':manifest['status'],'blender_processes_left':'проверить ps после завершения; фоновые расписания/сервисы не созданы'}
(HERE/'RELEASE.json').write_text(json.dumps(proof,ensure_ascii=False,indent=2)+'\n')
print('RELEASE',proof['manifest_sha256'],'assets',len(summary),'max_delta_m',manifest['interchange_inspection']['max_dimension_delta_m'])
