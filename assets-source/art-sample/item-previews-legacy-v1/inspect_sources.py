import bpy,json
from pathlib import Path
out=Path(__file__).resolve().parent;root=out.parents[2]
report={}
for rel in ['assets-source/s1/zastava-pump/source/ZastavaPump.blend','assets-source/visual-slice/characters/owner-kolya-v1/preview/owner-kolya-v1-fbx-preview.blend']:
 bpy.ops.wm.open_mainfile(filepath=str(root/rel),load_ui=False,use_scripts=False)
 report[rel]=[{'name':o.name,'type':o.type,'vertices':len(o.data.vertices) if o.type=='MESH' else None,'materials':[m.name if m else None for m in o.data.materials] if o.type=='MESH' else [],'bounds':[list(o.matrix_world@__import__('mathutils').Vector(c)) for c in o.bound_box] if o.type=='MESH' else []} for o in bpy.data.objects if o.type=='MESH']
(out/'SOURCE_STRUCTURE.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print('SOURCE_STRUCTURE_READY')
