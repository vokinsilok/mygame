"""Стабильная versioned передача v2; общие метаданные v1 не перезаписываются."""
from pathlib import Path
import json,hashlib,shutil
ROOT=Path('assets-source/visual-slice/characters');P=ROOT/'v2'
sha=lambda p:hashlib.file_digest(p.open('rb'),'sha256').hexdigest()
old=json.loads((ROOT/'HANDOFF.json').read_text())
history=P/'history';history.mkdir(exist_ok=True)
for name in ['HANDOFF.json','manifest-sha256.json','PASSPORT.md']:shutil.copyfile(ROOT/name,history/('v1-'+name))
bindings=[];variants=[]
for v in ['male','female']:
    folder=P/v;check=json.loads((folder/'verification.json').read_text())
    names=sorted({f.name.removesuffix('_albedo.png') for f in folder.glob('*_albedo.png') if f.name!='studio_ground_albedo.png'})
    for name in names:
        bindings.append({'variant':v,'material':name,'shader':'Standard','color':[1,1,1,1],'mode':'Opaque','keywords':['_NORMALMAP','_METALLICGLOSSMAP'],'textures':{'_MainTex':{'path':str(folder/(name+'_albedo.png')),'sRGB':True},'_BumpMap':{'path':str(folder/(name+'_normal.png')),'type':'NormalMap','tangent_space':True},'_MetallicGlossMap':{'path':str(folder/(name+'_metallic_smoothness.png')),'sRGB':False,'R':'metallic','A':'1 - roughness'}},'roughness_source':str(folder/(name+'_roughness.png')),'_GlossMapScale':1,'_BumpScale':.7,'verified_in_unity':False})
    variants.append({'variant':v,'source':str(folder/(v+'.blend')),'fbx':str(folder/(v+'.fbx')),'render':str(folder/(v+'_render.png')),'head_detail':str(folder/(v+'_head_detail.png')),'views':[str(folder/(v+'_'+w+'.png')) for w in ['front','side','back']],'vertices':check['source']['vertices'],'triangles':check['source']['triangles'],'skinned_meshes':1,'material_slots':check['source']['materials'],'max_influences':check['source']['max_influences'],'height_with_hair_m':check['fbx']['bounds_m']['max'][2],'checks':str(folder/'verification.json')})
(P/'MATERIAL_BINDING.json').write_text(json.dumps({'version':'CHAR3D-001-v2','renderer':'Unity Built-in','bindings':bindings},ensure_ascii=False,indent=2))
h=dict(old);h.update({'package':'CHAR3D-001-v2','status':'frozen-art-iteration-import-candidate','frozen':True,'manifest':str(P/'manifest-sha256.json'),'passport':str(P/'PASSPORT.md'),'material_binding':str(P/'MATERIAL_BINDING.json'),'variants':variants,'source_generator':str(P/'source/build_characters.py'),'checks':[str(P/'male/verification.json'),str(P/'female/verification.json'),str(P/'pbr-map-check.json'),str(P/'measurements-v1-v2.json'),str(P/'v1-preservation-check.json')],'comparison':[str(f) for f in sorted((P/'comparison').glob('*.png'))],'review':'pending','owner_final_acceptance':'pending','version_history':[{'package':'CHAR3D-001-v1','handoff':str(history/'v1-HANDOFF.json'),'handoff_sha256':sha(history/'v1-HANDOFF.json'),'manifest':str(history/'v1-manifest-sha256.json'),'manifest_sha256':sha(history/'v1-manifest-sha256.json'),'source_directory':str(ROOT/'v1'),'preserved':True}],'top_level_handoff_note':'Общий HANDOFF пока остаётся v1 для текущего QA. Для переключения Unity использовать именно versioned v2/HANDOFF.json и v2/manifest-sha256.json; общий указатель обновляется при координированном переключении, чтобы не смешивать QA v1 и v2.','limitations':['Реальные лица/волосы/кисти всё ещё упрощены и не достигли одобренного реалистичного концепта','94 тысячи треугольников на вариант, больше v1; нет LOD/atlas и измеренного performance budget','Нет face/finger rig, тела под одеждой, смены гардероба, IK/ground contact, сокетов','WalkProbe только diagnostic; не назначать игровой походкой автоматически','Standard PBR binding и фактический вид в Unity не проверены; назначить карты явно по MATERIAL_BINDING.json','Smart UV и повторяемые procedural maps — промежуточный уровень; швы/плотность требуют доработки','Rest arm dimensions изменены, Generic clip retarget из v1 не гарантирован'],'integration_notes':['Импортировать versioned FBX/PNG; .blend оставить вне product Assets','Применить Standard binding по MATERIAL_BINDING.json, normal texture import отдельно; не менять renderer','Проверить scale=1, +Z face-forward, стопы Y=0, Generic idle; не менять capsule/hitbox/gameplay','v1 и top-level manifest/HANDOFF не изменены; переключать сцены только после получения этой versioned поставки','Не перезаписывать frozen v2; последующие правки в v3']})
h['rig']=dict(old['rig']);h['rig'].update({'max_vertex_influences':4,'same_rest_dimensions':False,'v1_arm_rest_dimensions_compatible':False})
(P/'HANDOFF.json').write_text(json.dumps(h,ensure_ascii=False,indent=2))
manifest={str(f.relative_to(P)):sha(f) for f in sorted(P.rglob('*')) if f.is_file() and f.name!='manifest-sha256.json' and not f.name.endswith('.blend1')}
# Исторический v1-manifest сохраняется в manifest как обычный исходный контрольный файл.
manifest['history/v1-manifest-sha256.json']=sha(history/'v1-manifest-sha256.json')
(P/'manifest-sha256.json').write_text(json.dumps(manifest,indent=2))
for name,wanted in manifest.items():assert sha(P/name)==wanted
previous=json.loads((ROOT/'manifest-sha256.json').read_text())
assert all(sha(ROOT/name)==wanted for name,wanted in previous.items())
print(json.dumps({'files_v2':len(manifest),'manifest_sha256':sha(P/'manifest-sha256.json'),'v1_verified_files':len(previous),'handoff':str(P/'HANDOFF.json')},indent=2))
