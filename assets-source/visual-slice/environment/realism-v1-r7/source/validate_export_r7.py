"""Проверка фактического OBJ: индексы, конечность, геометрия, UV и зависимости."""
from pathlib import Path
import json, math, hashlib
ROOT=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/environment/realism-v1-r7')
P=ROOT/'export/r7/Facade_Window_3m_r7.obj'
V=[];UV=[];N=[];faces=[];obj='';mat='';errors=[];by={}
for lineno,line in enumerate(P.read_text().splitlines(),1):
 s=line.split()
 if not s:continue
 if s[0]=='v':V.append(tuple(map(float,s[1:4])))
 elif s[0]=='vt':UV.append(tuple(map(float,s[1:3])))
 elif s[0]=='vn':N.append(tuple(map(float,s[1:4])))
 elif s[0]=='o':obj=' '.join(s[1:])
 elif s[0]=='usemtl':mat=s[1]
 elif s[0]=='f':faces.append((lineno,obj,mat,[tuple(int(k) for k in c.split('/')) for c in s[1:]]))
registry=json.loads((ROOT/'materials-r7.json').read_text())
def sub(a,b):return tuple(x-y for x,y in zip(a,b))
def cross(a,b):return (a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0])
def norm(a):return math.sqrt(sum(x*x for x in a))
mins={'area_m2':float('inf'),'abs_det_uv':float('inf')};uvzero={};newuvzero={};deg=[]
for ln,o,m,f in faces:
 if len(f)!=3:errors.append({'line':ln,'issue':'nontriangle'});continue
 if not all(len(c)==3 and 1<=c[0]<=len(V) and 1<=c[1]<=len(UV) and 1<=c[2]<=len(N) for c in f):errors.append({'line':ln,'issue':'index'});continue
 if m not in registry:errors.append({'line':ln,'issue':'missing_material','material':m})
 points=[V[c[0]-1] for c in f];uv=[UV[c[1]-1] for c in f];area=norm(cross(sub(points[1],points[0]),sub(points[2],points[0])))/2;det=(uv[1][0]-uv[0][0])*(uv[2][1]-uv[0][1])-(uv[1][1]-uv[0][1])*(uv[2][0]-uv[0][0]);mins['area_m2']=min(mins['area_m2'],area);mins['abs_det_uv']=min(mins['abs_det_uv'],abs(det))
 if area<1e-14:deg.append({'object':o,'line':ln,'area':area})
 if abs(det)<1e-14:uvzero[m]=uvzero.get(m,0)+1;newuvzero[o]=newuvzero.get(o,0)+1
 by[o]=by.get(o,0)+1
if not all(math.isfinite(x) for arr in (V,UV,N) for p in arr for x in p):errors.append('nonfinite')
if deg:errors.append({'degenerate_geometry':deg})
deps=[]
for m,rec in registry.items():
 for channel,p in rec.get('maps',{}).items():
  path=(ROOT/p).resolve()
  if not path.is_file():errors.append({'missing_map':p});continue
  deps.append({'material':m,'channel':channel,'path':p,'bytes':path.stat().st_size,'sha256':hashlib.sha256(path.read_bytes()).hexdigest(),'external_frozen':not path.is_relative_to(ROOT)})
result={'status':'passed' if not errors else 'failed','obj_sha256':hashlib.sha256(P.read_bytes()).hexdigest(),'triangles':len(faces),'parts':len(by),'vertices':len(V),'normals':len(N),'uv_vertices':len(UV),'normal_length_range':[min(map(norm,N)),max(map(norm,N))],'minimum':mins,'zero_uv_triangles_by_material':uvzero,'zero_uv_triangles_by_part':newuvzero,'part_triangles':by,'material_count':len(registry),'errors':errors,'limits':'Статическая проверка экспорта; не Unity/tangent/runtime/owner approval.'}
(ROOT/'evidence/export-validation-r7.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n')
(ROOT/'dependencies-sha256.json').write_text(json.dumps({'maps':deps},ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:result[k] for k in ('status','triangles','parts','material_count','minimum','zero_uv_triangles_by_material','errors')},ensure_ascii=False))
