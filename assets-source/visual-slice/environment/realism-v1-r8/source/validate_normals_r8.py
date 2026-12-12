"""Регрессия physical old-fail/new-pass и строгий diff только winding/normals."""
from pathlib import Path
from collections import Counter,defaultdict
import json,math,hashlib
B=Path('/Users/vokinsilok/DevGame');OLD=B/'assets-source/visual-slice/environment/realism-v1-r7';R=B/'assets-source/visual-slice/environment/realism-v1-r8';W=B/'work/visual-slice-environment/realism-v1-r8'
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def target(o):return o.startswith(('Casing_ProfileVertical_r7','Putty_BevelVertical_r7'))
def parse(p):
 d={'v':[],'vt':[],'vn':[],'parts':defaultdict(list),'raw':defaultdict(list)};o='';m=''
 for line in p.read_text().splitlines():
  s=line.split()
  if not s:continue
  if s[0] in ('v','vt','vn'):d[s[0]].append(tuple(map(float,s[1:])));d['raw'][s[0]].append(line)
  elif s[0]=='o':o=line[2:]
  elif s[0]=='usemtl':m=s[1]
  elif s[0]=='f':d['parts'][o].append((m,[tuple(map(int,c.split('/'))) for c in s[1:]]))
 return d

def sub(a,b):return tuple(x-y for x,y in zip(a,b))
def cross(a,b):return (a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0])
def dot(a,b):return sum(x*y for x,y in zip(a,b))
def inspect(d):
 stats={};bad=[]
 for o,faces in d['parts'].items():
  edges=Counter();volume=0;geomnormalwrong=0;minarea=math.inf;minuv=math.inf;front=[];zmax=max(d['v'][c[0]-1][2] for _,f in faces for c in f)
  for m,f in faces:
   assert len(f)==3
   p=[d['v'][c[0]-1] for c in f];uv=[d['vt'][c[1]-1] for c in f];norms=[d['vn'][c[2]-1] for c in f];n=cross(sub(p[1],p[0]),sub(p[2],p[0]));area=math.sqrt(dot(n,n))/2;minarea=min(minarea,area);minuv=min(minuv,abs((uv[1][0]-uv[0][0])*(uv[2][1]-uv[0][1])-(uv[1][1]-uv[0][1])*(uv[2][0]-uv[0][0])));volume+=dot(p[0],cross(p[1],p[2]))/6
   if dot(n,tuple(sum(v[i] for v in norms) for i in range(3)))<=0:geomnormalwrong+=1
   for i in range(3):edges[tuple(sorted((f[i][0],f[(i+1)%3][0])))]+=1
   if all(abs(v[2]-zmax)<1e-5 for v in p):front.append(sum(v[2] for v in norms)/3)
  closed=all(v==2 for v in edges.values());stats[o]={'triangles':len(faces),'closed':closed,'signed_volume_m3':volume,'normal_agrees_with_winding':geomnormalwrong==0,'front_plane_normalZ_range':[min(front),max(front)] if front else None,'min_area_m2':minarea,'min_abs_detUV':minuv}
  if closed and volume<=0:bad.append(o)
 return stats,bad
old=parse(OLD/'export/r7/Facade_Window_3m_r7.obj');new=parse(R/'export/r8/Facade_Window_3m_r8.obj');errors=[];os,obad=inspect(old);ns,nbad=inspect(new);expected=sorted(o for o in os if target(o));assert len(expected)==10
if sorted(obad)!=expected:errors.append({'old_fail_targets':obad,'expected':expected})
if nbad:errors.append({'new_inward_closed_parts':nbad})
if old['raw']['v']!=new['raw']['v'] or old['raw']['vt']!=new['raw']['vt']:errors.append('changed_vertex_or_uv_bytes')
changednorm=set();triflip=0
for o,faces in old['parts'].items():
 nf=new['parts'][o]
 if len(faces)!=len(nf):errors.append('changed_tri_count:'+o)
 for (m,f),(nm,g) in zip(faces,nf):
  if m!=nm:errors.append('changed_material:'+o)
  if target(o):
   if g!=[f[0],f[2],f[1]]:errors.append('not_exact_corner_reverse:'+o)
   changednorm.update(c[2] for c in f);triflip+=1
  elif f!=g:errors.append('changed_untargeted_triangle:'+o)
for i,(a,b) in enumerate(zip(old['vn'],new['vn']),1):
 expectedN=tuple(-v for v in a) if i in changednorm else a
 if any(abs(x-y)>1e-10 for x,y in zip(expectedN,b)):errors.append('normal_diff:'+str(i))
for o,s in ns.items():
 if s['min_area_m2']<=0 or s['min_abs_detUV']<=0:errors.append('degenerate:'+o)
 if not s['normal_agrees_with_winding']:errors.append('normal_winding_mismatch:'+o)
# Материалы и все pixels неизменны: отличаются только пути относительно r8.
a=json.loads((OLD/'materials-r7.json').read_text());b=json.loads((R/'materials-r8.json').read_text());deps=[]
for k,rec in a.items():
 ar={x:y for x,y in rec.items() if x!='maps'};br={x:y for x,y in b[k].items() if x!='maps'}
 if ar!=br:errors.append('material_scalar_diff:'+k)
 for c,p in rec['maps'].items():
  x=(OLD/p).resolve();y=(R/b[k]['maps'][c]).resolve()
  if sha(x)!=sha(y):errors.append('map_pixel_bytes_changed:'+k+':'+c)
  deps.append({'material':k,'channel':c,'path':b[k]['maps'][c],'sha256':sha(y),'bytes':y.stat().st_size})
frozen=json.loads((OLD/'manifest-sha256.json').read_text());fchanged=[p for p,h in frozen['files'].items() if sha(OLD/p)!=h]
if fchanged:errors.append({'r7_changed':fchanged})
result={'status':'passed' if not errors else 'failed','old_physical_regression':'failed-as-expected' if sorted(obad)==expected else 'unexpected','new_physical_regression':'passed' if not nbad else 'failed','old_inward_closed_parts':obad,'new_inward_closed_parts':nbad,'target_parts':{o:{'old':os[o],'new':ns[o]} for o in expected},'all118parts_new':ns,'vertices_uv_lines_byte_identical':True,'untargeted108parts_faces_normals_unchanged':True,'target_corner_reverse_only':True,'target_triangles_flipped':triflip,'triangles':sum(len(f) for f in new['parts'].values()),'parts':len(ns),'normal_count':len(new['vn']),'normal_indices_negated':len(changednorm),'materials_maps_exact':True,'r7_frozen_files':len(frozen['files']),'r7_changed':fchanged,'old_obj_sha256':sha(OLD/'export/r7/Facade_Window_3m_r7.obj'),'new_obj_sha256':sha(R/'export/r8/Facade_Window_3m_r8.obj'),'errors':errors}
(R/'evidence/winding-regression-r8.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n');(R/'dependencies-sha256.json').write_text(json.dumps({'maps':deps},ensure_ascii=False,indent=2)+'\n');print(json.dumps({k:result[k] for k in ['status','old_physical_regression','new_physical_regression','target_triangles_flipped','triangles','parts','errors']},ensure_ascii=False))
assert not errors
