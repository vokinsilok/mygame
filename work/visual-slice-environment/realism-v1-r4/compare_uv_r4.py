"""Узкая регрессия P2: геометрия/материалы прежние, UV изменены только у172tri."""
from pathlib import Path
import json,math,hashlib
REPO=Path('/Users/vokinsilok/DevGame');OLD=REPO/'assets-source/visual-slice/environment/realism-v1';NEW=REPO/'assets-source/visual-slice/environment/realism-v1-r4';OUT=REPO/'work/visual-slice-environment/realism-v1-r4'
TARGET={('Bucket_320mm','Bucket_AgedPaint_r2'):124,('Downpipe_90mm','Oxidized_PaintedSteel'):48}
def det(t):
 a,b,c=t[:3];return(b[0]-a[0])*(c[1]-a[1])-(b[1]-a[1])*(c[0]-a[0])
def parse(path):
 vs=[];vts=[];vns=[];faces=[];rawvs=[];rawns=[];ob=None;mat=None
 for line in path.read_text().splitlines():
  f=line.split()
  if not f:continue
  if f[0]=='v':vs.append(tuple(map(float,f[1:])));rawvs.append(line)
  elif f[0]=='vt':vts.append(tuple(map(float,f[1:3])))
  elif f[0]=='vn':vns.append(tuple(map(float,f[1:])));rawns.append(line)
  elif f[0]=='o':ob=f[1]
  elif f[0]=='usemtl':mat=f[1]
  elif f[0]=='f':
   idx=[tuple(map(int,x.split('/'))) for x in f[1:]];faces.append({'object':ob,'material':mat,'idx':idx,'uv':[vts[t-1] for _,t,_ in idx]})
 return {'v':vs,'vt':vts,'vn':vns,'rawv':rawvs,'rawvn':rawns,'faces':faces}
report=[];errors=[];changed={};target_zero_after=0;solid_zero_before=solid_zero_after=0
for oldpath in sorted((OLD/'export/r3').glob('*.obj')):
 newpath=NEW/'export/r4'/oldpath.name;a=parse(oldpath);b=parse(newpath);changes=[];minfixed=math.inf
 geo_same=a['rawv']==b['rawv'] and a['rawvn']==b['rawvn'] and len(a['faces'])==len(b['faces'])
 if not geo_same:errors.append(oldpath.name+': geometry/normal text changed')
 for i,(f,g) in enumerate(zip(a['faces'],b['faces'])):
  if (f['object'],f['material'])!=(g['object'],g['material']) or [(v,n) for v,_,n in f['idx']]!=[(v,n) for v,_,n in g['idx']]:errors.append(oldpath.name+': face topology/context changed')
  key=(f['object'],f['material']);was=abs(det(f['uv']))<1e-12;now=abs(det(g['uv']))<1e-12
  if key in TARGET and now:target_zero_after+=1
  if f['material']=='Bare_SteelFastener':solid_zero_before+=was;solid_zero_after+=now
  if f['uv']!=g['uv']:
   changes.append(i);changed[str(key)]=changed.get(str(key),0)+1
   if key not in TARGET or not was or now:errors.append(oldpath.name+': non-target/invalid UV change '+str(i))
   minfixed=min(minfixed,abs(det(g['uv'])))
 if hashlib.sha256(oldpath.with_suffix('.mtl').read_bytes()).hexdigest()!=hashlib.sha256(newpath.with_suffix('.mtl').read_bytes()).hexdigest():errors.append(oldpath.name+': material library changed')
 report.append({'file':oldpath.name,'triangles_before':len(a['faces']),'triangles_after':len(b['faces']),'vertices_before':len(a['v']),'vertices_after':len(b['v']),'v_lines_byte_identical':a['rawv']==b['rawv'],'vn_lines_byte_identical':a['rawvn']==b['rawvn'],'bounds_min':[min(v[i] for v in b['v']) for i in range(3)],'bounds_max':[max(v[i] for v in b['v']) for i in range(3)],'changed_uv_triangle_count':len(changes),'changed_face_indices_zero_based':changes,'min_abs_det_fixed':None if not changes else minfixed})
for key,count in TARGET.items():
 if changed.get(str(key))!=count:errors.append('unexpected change count '+str(key))
if target_zero_after:errors.append('remaining target zeroUV '+str(target_zero_after))
if solid_zero_before!=solid_zero_after:errors.append('plain hardware UV changed')
# Ранее frozen r3 остаётся тем же стабильным объектом ревью.
oldmanifest=json.loads((OLD/'manifest-sha256.json').read_text());oldchanged=[p for p,sha in oldmanifest['files'].items() if hashlib.sha256((OLD/p).read_bytes()).hexdigest()!=sha]
if oldchanged:errors.append('frozen r3 changed')
# Все фотографические карты и parameters — без изменений.
reg_same=(OLD/'materials-r2.json').read_bytes()==(NEW/'materials-r2.json').read_bytes();tex_same=all((OLD/p).read_bytes()==(NEW/p).read_bytes() for p in oldmanifest['files'] if p.startswith(('textures/','vendor/')))
if not reg_same or not tex_same:errors.append('PBR/vendor changed')
data={'issue':'VIS-QA-REALISM-ENV-001','status':'passed' if not errors else 'failed','files':report,'changed_uv_triangles':changed,'remaining_zero_uv_target_triangles':target_zero_after,'plain_hardware_zero_uv_before':solid_zero_before,'plain_hardware_zero_uv_after':solid_zero_after,'material_registry_byte_identical':reg_same,'textures_vendor_byte_identical':tex_same,'frozen_r3_146files_changed':oldchanged,'geometry_triangles_total':sum(f['triangles_after'] for f in report),'errors':errors}
(OUT/'uv-only-diff-r4.json').write_text(json.dumps(data,indent=2)+'\n');print(json.dumps({k:data[k] for k in ['status','remaining_zero_uv_target_triangles','plain_hardware_zero_uv_before','plain_hardware_zero_uv_after','geometry_triangles_total','errors']}));raise SystemExit(bool(errors))
