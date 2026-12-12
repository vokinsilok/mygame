import bpy,json
from pathlib import Path
P=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/characters/cloth-study-v1');bpy.ops.wm.open_mainfile(filepath=str(P/'source/CLOTH-STUDY-001-pattern.blend'),load_ui=False,use_scripts=False)
ob=bpy.data.objects['SIM_FieldJacket_RestPattern'];vs=[v.co for v in ob.data.vertices];report={'bbox':[[min(v[i] for v in vs) for i in range(3)],[max(v[i] for v in vs) for i in range(3)]],'slices':[]}
for x in [0,.08,.15,.20,.25,.30,.38,.445]:
 p=[v for v in vs if abs(v.x-x)<.015];report['slices'].append({'x':x,'n':len(p),'bounds':[[min(v[i] for v in p) for i in range(3)],[max(v[i] for v in p) for i in range(3)]] if p else None})
print(json.dumps(report),flush=True)
