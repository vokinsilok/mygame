"""VIS-QA-REALISM-ENV-001: только planar UV торцов, без изменения геометрии."""
from __future__ import annotations
import json,math,shutil,hashlib
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1];OUT=ROOT.parents[3]/'work/visual-slice-environment/realism-v1-r4';DEST=ROOT/'export/r4';DEST.mkdir(exist_ok=True)
TARGETS={'Bucket_32cm.obj':('Bucket_320mm','Bucket_AgedPaint_r2',(-.99,0,.49),124),'Facade_Window_3m.obj':('Downpipe_90mm','Oxidized_PaintedSteel',(1.155,0,0),48)}

def det(a,b,c):return (b[0]-a[0])*(c[1]-a[1])-(b[1]-a[1])*(c[0]-a[0])
def normal(points):
 a,b,c=points[:3];u=[b[i]-a[i] for i in range(3)];v=[c[i]-a[i] for i in range(3)];return(u[1]*v[2]-u[2]*v[1],u[2]*v[0]-u[0]*v[2],u[0]*v[1]-u[1]*v[0])
def project(points,center):
 n=normal(points);dominant=max(range(3),key=lambda i:abs(n[i]));axes=[i for i in range(3) if i!=dominant]
 return [((p[axes[0]]-center[axes[0]])+.5,(p[axes[1]]-center[axes[1]])+.5) for p in points]

reports=[]
for src in sorted((ROOT/'export/r3').glob('*.obj')):
 lines=src.read_text().splitlines();positions=[];uv=[];obj=None;mat=None;fixes={};new_uv=[];face_no=0;before_zero=0
 for ln,line in enumerate(lines):
  f=line.split()
  if not f:continue
  if f[0]=='v':positions.append(tuple(map(float,f[1:])))
  elif f[0]=='vt':uv.append(tuple(map(float,f[1:3])))
  elif f[0]=='o':obj=f[1]
  elif f[0]=='usemtl':mat=f[1]
  elif f[0]=='f':
   corners=[tuple(map(int,v.split('/'))) for v in f[1:]];face_no+=1
   target=TARGETS.get(src.name)
   if not target or (obj,mat)!=target[:2]:continue
   coords=[uv[v[1]-1] for v in corners]
   if abs(det(*coords[:3]))>=1e-12:continue
   points=[positions[v[0]-1] for v in corners];mapped=project(points,target[2]);start=len(new_uv)+1;new_uv.extend(mapped);fixes[ln]=(corners,list(range(start,start+len(corners))));before_zero+=1
 if src.name in TARGETS:assert before_zero==TARGETS[src.name][3],(src.name,before_zero)
 if not fixes:
  shutil.copy2(src,DEST/src.name);shutil.copy2(src.with_suffix('.mtl'),DEST/src.with_suffix('.mtl').name);reports.append({'file':src.name,'fixed_triangles':0,'unchanged_file':True});continue
 # Новые vt стоят перед original vt: старые UV индексы сдвигаются, значения UV остальных faces неизменны.
 result=['# r4 UV-only cap charts; original v/vn/f vertex-normal indices unchanged']+['vt %.8f %.8f'%p for p in new_uv]
 for ln,line in enumerate(lines):
  f=line.split()
  if f and f[0]=='f':
   corners=[tuple(map(int,v.split('/'))) for v in f[1:]]
   if ln in fixes:ids=fixes[ln][1]
   else:ids=[c[1]+len(new_uv) for c in corners]
   line='f '+' '.join(f'{c[0]}/{t}/{c[2]}' for c,t in zip(corners,ids))
  result.append(line)
 (DEST/src.name).write_text('\n'.join(result)+'\n');shutil.copy2(src.with_suffix('.mtl'),DEST/src.with_suffix('.mtl').name)
 reports.append({'file':src.name,'fixed_triangles':before_zero,'new_uv_entries':len(new_uv),'unchanged_file':False,'changed_scope':'only target face UV coordinates; all other UV values, v/vn and face vertex-normal indices unchanged'})
(OUT/'uv-patch-operation.json').write_text(json.dumps({'issue':'VIS-QA-REALISM-ENV-001','target_triangles':172,'projection':'planar dominant-normal projection in metres, explicit seam from cylindrical shell','files':reports},indent=2)+'\n')
print(json.dumps(reports,indent=2))
