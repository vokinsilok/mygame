from pathlib import Path
import bpy,json
P=Path('/Users/vokinsilok/DevGame');O=P/'assets-source/visual-slice/characters/realism-v1-r3';W=P/'work/visual-slice-characters/cloth-study-v1'
bpy.ops.wm.open_mainfile(filepath=str(O/'REALISM-CHAR-001-r3-source.blend'),load_ui=False,use_scripts=False)
out=[]
for ob in bpy.data.objects:
 if ob.type!='MESH':continue
 if not (ob.name.startswith('CONSTRUCTION_MPFB') or ob.name=='R3_FieldJacket'):continue
 vs=[ob.matrix_world@v.co for v in ob.data.vertices]
 out.append({'name':ob.name,'vertices':len(vs),'polygons':len(ob.data.polygons),'quads':sum(len(p.vertices)==4 for p in ob.data.polygons),'bbox':[[min(v[i] for v in vs) for i in range(3)],[max(v[i] for v in vs) for i in range(3)]],'groups':[(g.name,sum(1 for v in ob.data.vertices if any(w.group==g.index and w.weight>.1 for w in v.groups))) for g in ob.vertex_groups if g.name in ['body','helper-tights']],'modifiers':[(m.name,m.type) for m in ob.modifiers]})
(W/'source-inspection.json').write_text(json.dumps(out,indent=2)+'\n');print(json.dumps(out))
