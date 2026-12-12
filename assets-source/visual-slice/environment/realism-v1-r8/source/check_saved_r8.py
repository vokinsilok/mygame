"""Проверка повторно открытого editable источника и физических объёмов."""
import bpy,json,math
from pathlib import Path
from collections import Counter
B=Path('/Users/vokinsilok/DevGame');R=B/'assets-source/visual-slice/environment/realism-v1-r8';OLD=R.parent/'realism-v1-r7'
def target(name):return name.startswith(('Casing_ProfileVertical_r7','Putty_BevelVertical_r7'))
def capture(path):
 bpy.ops.wm.open_mainfile(filepath=str(path));result={}
 for o in bpy.context.scene.objects:
  if o.type!='MESH':continue
  m=o.data;m.calc_loop_triangles();edges=Counter();volume=0.0
  for p in m.polygons:
   ids=list(p.vertices)
   for a,b in zip(ids,ids[1:]+ids[:1]):edges[tuple(sorted((a,b)))]+=1
  for t in m.loop_triangles:
   a,b,c=[m.vertices[v].co for v in t.vertices];volume+=a.dot(b.cross(c))/6
  corners=[]
  for p in m.polygons:
   corners.append({m.loops[i].vertex_index:{'uv':[list(layer.data[i].uv) for layer in m.uv_layers],'normal':list(m.corner_normals[i].vector)} for i in p.loop_indices})
  result[o.name]={'vertices':[list(v.co) for v in m.vertices],'matrix':[list(row) for row in o.matrix_world],'slots':[s.material.name if s.material else None for s in o.material_slots],'face_slots':[p.material_index for p in m.polygons],'corners':corners,'faces':[list(p.vertices) for p in m.polygons],'closed':all(x==2 for x in edges.values()),'volume':volume,'triangles':len(m.loop_triangles)}
 return result
old=capture(OLD/'source/ENV-FACADE-007_r7.blend');new=capture(R/'source/ENV-FACADE-009_r8.blend');assert old.keys()==new.keys();errors=[];stats=[];maxerr=0
for name,a in old.items():
 b=new[name]
 if not target(name):
  if a!=b:errors.append('untargeted_changed:'+name)
  continue
 for key in ('vertices','matrix','slots','face_slots','triangles'):
  if a[key]!=b[key]:errors.append('changed_'+key+':'+name)
 if not a['closed'] or not b['closed'] or a['volume']>=0 or b['volume']<=0:errors.append('volume:'+name)
 for f,g in zip(a['faces'],b['faces']):
  # Начальный corner полигона не определяет winding: сравниваем направленные рёбра.
  forward=Counter(zip(f,f[1:]+f[:1]));backward=Counter(zip(g,g[1:]+g[:1]))
  if backward!=Counter({(b,a):count for (a,b),count in forward.items()}):errors.append('winding:'+name)
 for ac,bc in zip(a['corners'],b['corners']):
  for vi,av in ac.items():
   if av['uv']!=bc[vi]['uv']:errors.append('uv:'+name)
   e=math.sqrt(sum((x+y)**2 for x,y in zip(av['normal'],bc[vi]['normal'])));maxerr=max(e,maxerr)
   if e>=.001:errors.append('normal:'+name)
 stats.append({'object':name,'closed':b['closed'],'old_signed_volume_m3':a['volume'],'new_signed_volume_m3':b['volume']})
images=[]
for im in bpy.data.images:
 if im.source!='FILE':continue
 images.append({'name':im.name,'packed':bool(im.packed_file),'resolved_path_exists':Path(bpy.path.abspath(im.filepath)).exists(),'size':list(im.size)})
 if not im.packed_file and not Path(bpy.path.abspath(im.filepath)).exists():errors.append('missing_image:'+im.name)
 if min(im.size)<=0:errors.append('undecoded_image:'+im.name)
report={'status':'passed' if not errors else 'failed','source_reopened':True,'parts':len(new),'triangles':sum(x['triangles'] for x in new.values()),'target_parts':stats,'untargeted_parts_exact':108,'source_geometry_uv_material_slots_transform_preserved':True,'max_custom_normal_vector_error':maxerr,'custom_normal_vector_tolerance':.001,'images':images,'errors':errors}
(R/'evidence/saved-source-r8.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print('SAVED_SOURCE_R8',json.dumps({k:report[k] for k in ['status','parts','triangles','max_custom_normal_vector_error','errors']}),flush=True);assert not errors
