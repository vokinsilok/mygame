"""Стабильная передача r2 без перезаписи ранее проверенных snapshots."""
from pathlib import Path
import json,hashlib,shutil,ast
P=Path('assets-source/visual-slice/characters/realism-v1-r2');R=P.parent;W=Path('work/visual-slice-characters/realism-v1-r2');sha=lambda p:hashlib.file_digest(p.open('rb'),'sha256').hexdigest()
verify=json.loads((P/'verification.json').read_text());reimport=json.loads((W/'reimport-short04.json').read_text())
assert verify['default_reimport_eye']['linked'] and verify['default_reimport_eye']['from_socket']=='Alpha';assert abs(verify['default_reimport_cornea']['default']-.025)<1e-6
preserved=[]
for base in [R,R/'v2',R/'realism-v1']:
 m=json.loads((base/'manifest-sha256.json').read_text());bad=[n for n,h in m.items() if sha(base/n)!=h];assert not bad,bad
 preserved.append({'manifest':str(base/'manifest-sha256.json'),'sha256':sha(base/'manifest-sha256.json'),'files':len(m),'changed':[]})
(P/'predecessor-preservation-check.json').write_text(json.dumps(preserved,indent=2))
(P/'reimport-report.json').write_text(json.dumps(reimport,ensure_ascii=False,indent=2))
shutil.copyfile(W/'prepare-short04.json',P/'author-hair-adaptation.json')
for f in ['prepare_r2.py','preview_reimport.py','verify_r2.py','pack_preview.py']:
 shutil.copyfile(W/f,P/'source'/f);ast.parse((P/'source'/f).read_text())
# Backups относятся к рабочей истории, а не к stable import.
for backup in P.glob('*.blend1'):shutil.move(str(backup),str(W/backup.name))
qa=Path('work/visual-slice-qa/realism-char-r1/eye-alpha-results.json')
(P/'QA_INPUT_REFERENCE.json').write_text(json.dumps({'report':str(qa),'sha256_read':sha(qa),'finding':'high-poly eye binding Opaque ignored brown_eye alpha','r2_independent_retest':'pending'},ensure_ascii=False,indent=2))
handoff={'task':'VIS-003 / REALISM-CHAR-001-r2','package':'REALISM-CHAR-001-r2','status':'frozen-narrow-alpha-retest-and-static-import-candidate','frozen':True,'component':'neutral-core/client-static-character-reference','backend':'N/A','server_id':'N/A','units':'meters','source_axes':{'up':'+Z','forward':'-Y'},'fbx_axes':{'axis_forward':'-Z','axis_up':'Y','scale':1},'unity_required_axes':{'up':'+Y','forward':'+Z','verified':False},'variants':[{'variant':'adult-male-static-short04-crop','source':str(P/'REALISM-CHAR-001-r2-short04-source.blend'),'fbx':str(P/'REALISM-CHAR-001-r2-short04.fbx'),'actual_reimport_preview':str(P/'REALISM-CHAR-001-r2-reimport-preview.blend'),'render':str(P/'reimport-bound-short04-portrait.png'),'upperbody':str(P/'reimport-bound-upperbody.png'),'default_import_render':str(P/'reimport-default-short04.png'),'vertices':verify['vertices'],'triangles':verify['triangles'],'meshes':6,'height_with_hair_m':verify['bounds_m']['max'][2]}],'rig':None,'skinning':None,'animation':None,'lod':None,'collision':None,'material_binding':str(P/'MATERIAL_BINDING.json'),'passport':str(P/'PASSPORT.md'),'provenance':str(P/'PROVENANCE.json'),'manifest':str(P/'manifest-sha256.json'),'verification':str(P/'verification.json'),'eye_alpha_regression':str(P/'evidence/eye-alpha-regression.png'),'resources':{'blender_threads_max':4,'mode':'background CPU'},'quality':{'eye_alpha_author_checks':'passed source + actual FBX defaults + canonical render and Opaque negative','hair_quality':'partial/unresolved; bulk reduced but cap-like atlas/strands limitation remains','independent_r2_qa':'pending','unity_verified':False,'owner_approved':False},'integration_notes':['Брать только r2 FBX/textures; frozen r1/старые варианты не заменять на месте','Eye material обязательно Fade, alpha_from_albedo=true; _Color.a=1, texture alpha FromInput. Старый consumer Opaque должен быть исправлен','Source/default FBX eye Alpha linked; cornea default alpha .025. Проверить фактическое поведение в Unity, не считать Blender proof engine acceptance','Волосы short04 scalp-fit 2.5 mm, CC0; не считать финальной решённой стрижкой','Static reference без rig; не подменять gameplay avatar/capsule/authority','После narrow QA — actual Unity показ. Не расширять в female/rig/LOD/карту этим пакетом'],'predecessors':preserved,'limitations':['Тонкие пряди/естественный hair silhouette не достигнуты; новый core вариант всё ещё имеет эффект сплошной поверхности','Fade/alpha sorting/cards/cornea в Unity не проверены','Анатомия/skin/одежда унаследованы из r1 без новой художественной полировки','Нет rig/female/анимации/LOD/performance proof']}
(P/'HANDOFF.json').write_text(json.dumps(handoff,ensure_ascii=False,indent=2))
manifest={str(f.relative_to(P)):sha(f) for f in sorted(P.rglob('*')) if f.is_file() and f.name!='manifest-sha256.json'}
(P/'manifest-sha256.json').write_text(json.dumps(manifest,indent=2))
for f,h in manifest.items():assert sha(P/f)==h
for entry in json.loads((P/'PROVENANCE.json').read_text())['assets']:assert (P/entry['stored']).is_file(),entry
print('R2_FROZEN',json.dumps({'files':len(manifest),'manifest_sha256':sha(P/'manifest-sha256.json'),'fbx_triangles':verify['triangles'],'r1_and_older_unchanged':True}))
