import bpy,json
from pathlib import Path
bpy.ops.wm.open_mainfile(filepath=str(Path.cwd()/'work/visual-slice-characters/realism-v1-r3/draft-stage.blend'),load_ui=False,use_scripts=False)
o=bpy.data.objects['RealismMale_Source'];idx=o.vertex_groups['helper-tights'].index
for m in o.modifiers:m.show_viewport=False
bpy.context.view_layer.update();ev=o.evaluated_get(bpy.context.evaluated_depsgraph_get());me=ev.to_mesh();vs=[o.matrix_world@me.vertices[v.index].co for v in o.data.vertices if any(g.group==idx for g in v.groups)]
for z in [1.515,1.55,1.57,1.59,1.60]:
 p=[v for v in vs if abs(v.z-z)<.008];print('BAND',z,len(p),[[min(v[i] for v in p) for i in range(3)],[max(v[i] for v in p) for i in range(3)]])
