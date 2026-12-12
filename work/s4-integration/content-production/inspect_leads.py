import bpy,json
from pathlib import Path
R=Path(__file__).resolve().parents[3];B=R/'assets-source/s4/actors-and-vehicles';out={}
for kind,key in [('actors','blind-dog'),('vehicles','car')]:
 bpy.ops.wm.open_mainfile(filepath=str(B/kind/key/(key+'.blend')))
 a={}
 for o in bpy.context.scene.objects:
  if o.type=='MESH':a[o.name]={'verts':len(o.data.vertices),'faces':len(o.data.polygons),'smooth':sum(p.use_smooth for p in o.data.polygons),'hide_render':o.hide_render,'hide_viewport':o.hide_viewport,'custom_normals':o.data.has_custom_normals,'mods':[(m.name,m.type) for m in o.modifiers]}
 out[key]=a
(Path(__file__).parent/'lead-mesh-inspection.json').write_text(json.dumps(out,indent=2)+'\n')
print('LEAD_INSPECTION_SAVED',len(out))
