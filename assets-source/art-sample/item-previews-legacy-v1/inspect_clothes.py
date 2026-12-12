import bpy,json,bmesh
from pathlib import Path
out=Path(__file__).resolve().parent;root=out.parents[2]
bpy.ops.wm.open_mainfile(filepath=str(root/'assets-source/visual-slice/characters/owner-kolya-v1/preview/owner-kolya-v1-fbx-preview.blend'),load_ui=False,use_scripts=False)
o=next(o for o in bpy.data.objects if o.type=='MESH' and len(o.data.vertices)>60000)
report={}
for idx in [0,1,2,3]:
 vs={vi for p in o.data.polygons if p.material_index==idx for vi in p.vertices};points=[o.matrix_world@o.data.vertices[i].co for i in vs]
 report[str(idx)]={'bounds':[[min(p[i] for p in points) for i in range(3)],[max(p[i] for p in points) for i in range(3)]],'vertices':len(vs)}
(out/'CLOTH_SECTIONS.json').write_text(json.dumps(report,indent=2)+'\n')
