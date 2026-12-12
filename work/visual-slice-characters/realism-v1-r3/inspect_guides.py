"""Чтение анатомической направляющей и суставов для кроя r3; frozen source не меняется."""
import bpy,json
from pathlib import Path
ROOT=Path.cwd();W=ROOT/'work/visual-slice-characters/realism-v1-r3'
bpy.ops.wm.open_mainfile(filepath=str(ROOT/'assets-source/visual-slice/characters/realism-v1-r2/REALISM-CHAR-001-r2-short04-source.blend'),load_ui=False,use_scripts=False)
o=bpy.data.objects['RealismMale_Source']
for m in o.modifiers:m.show_viewport=False;m.show_render=False
bpy.context.view_layer.update();e=o.evaluated_get(bpy.context.evaluated_depsgraph_get());me=e.to_mesh();coords=[o.matrix_world@v.co for v in me.vertices];report={}
for name in ['helper-tights','helper-hair','joint-neck','joint-head','joint-l-elbow','joint-r-elbow','joint-l-wrist','joint-r-wrist']:
 g=o.vertex_groups.get(name)
 if not g:continue
 ids=[v.index for v in o.data.vertices if any(a.group==g.index and a.weight>.1 for a in v.groups)];vs=[coords[i] for i in ids]
 report[name]={'vertices':len(ids),'bounds':[[min(v[i] for v in vs) for i in range(3)],[max(v[i] for v in vs) for i in range(3)]],'center':[sum(v[i] for v in vs)/len(vs) for i in range(3)]}
(W/'guide-stats.json').write_text(json.dumps(report,indent=2));print(json.dumps(report,indent=2))
e.to_mesh_clear()
