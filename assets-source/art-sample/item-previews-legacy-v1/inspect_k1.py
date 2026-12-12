import bpy,bmesh,json
from pathlib import Path
out=Path(__file__).resolve().parent;root=out.parents[2]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.wm.obj_import(filepath=str(root/'apps/unity/DevGame/Assets/DevGame/S1/Content/Models/Carbine_LOD0.obj'),forward_axis='NEGATIVE_Z',up_axis='Y')
o=bpy.context.selected_objects[0];o.data.transform(o.matrix_world);o.matrix_world.identity();bm=bmesh.new();bm.from_mesh(o.data)
remaining=set(bm.verts);islands=[]
while remaining:
 s=remaining.pop();island={s};pending=[s]
 while pending:
  for e in pending.pop().link_edges:
   for v in e.verts:
    if v in remaining:remaining.remove(v);island.add(v);pending.append(v)
 ps=[v.co for v in island];islands.append({'vertices':len(ps),'center':[sum(p[i] for p in ps)/len(ps) for i in range(3)],'materials':list({f.material_index for v in island for f in v.link_faces})})
(out/'K1_COMPONENTS.json').write_text(json.dumps(islands,indent=2)+'\n')
