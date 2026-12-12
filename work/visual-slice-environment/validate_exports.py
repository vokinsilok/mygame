"""Проверка фактического Wavefront-экспорта, не исходного генератора."""
from __future__ import annotations
import hashlib
import json
import math
from pathlib import Path
from PIL import Image

ROOT=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/environment')
records=[]; errors=[]
for path in sorted((ROOT/'v1/models').glob('*.obj')):
    vs=[];uv=[];ns=[];faces=[]; mats=set(); material=None
    for line in path.read_text().splitlines():
        fields=line.split()
        if not fields:continue
        if fields[0]=='v':vs.append(tuple(map(float,fields[1:])))
        elif fields[0]=='vt':uv.append(tuple(map(float,fields[1:])))
        elif fields[0]=='vn':ns.append(tuple(map(float,fields[1:])))
        elif fields[0]=='usemtl':material=fields[1];mats.add(material)
        elif fields[0]=='f':faces.append((material,[tuple(int(p) for p in q.split('/')) for q in fields[1:]]))
    for values in (vs,uv,ns):
        if not values or not all(math.isfinite(v) for row in values for v in row):errors.append(f'{path.name}: nonfinite/empty')
    degenerate=0; mismatch=0
    for mat,face in faces:
        if mat is None:errors.append(f'{path.name}: no material')
        for a,b,c in face:
            if not(1<=a<=len(vs) and 1<=b<=len(uv) and 1<=c<=len(ns)):errors.append(f'{path.name}: invalid index')
        p,q,r=[vs[f[0]-1] for f in face[:3]]
        a=[q[i]-p[i] for i in range(3)];b=[r[i]-p[i] for i in range(3)]
        n=(a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0]); area=math.sqrt(sum(c*c for c in n))
        if area<1e-10:degenerate+=1
        else:
            actual=ns[face[0][2]-1]
            if sum(n[i]/area*actual[i] for i in range(3))<.999:mismatch+=1
    if degenerate or mismatch:errors.append(f'{path.name}: degenerate={degenerate}, normal_mismatch={mismatch}')
    if any(abs(math.sqrt(sum(v*v for v in n))-1)>.00001 for n in ns):errors.append(f'{path.name}: nonunit normal')
    records.append({'file':str(path.relative_to(ROOT)),'vertices':len(vs),'faces':len(faces),'triangles':sum(len(f)-2 for _,f in faces),'materials':sorted(mats),'bounds_min':[min(v[i] for v in vs) for i in range(3)],'bounds_max':[max(v[i] for v in vs) for i in range(3)],'degenerate_faces':degenerate,'normal_mismatch':mismatch})
materials=json.loads((ROOT/'v1/materials.json').read_text())
for record in records:
    for name in record['materials']:
        if name not in materials:errors.append(f'unknown material {name}')
images=[]
for name,m in materials.items():
    for channel in ['base_color','normal','metallic_smoothness']:
        path=ROOT/'v1'/m[channel]
        with Image.open(path) as image:
            image.load();images.append({'file':str(path.relative_to(ROOT)),'size':image.size,'mode':image.mode})
report={'status':'passed' if not errors else 'failed','scope':'actual OBJ syntax/index/finite/UV/unit normals/face orientation/material references; actual PNG decoding','models':records,'textures':images,'errors':errors,'not_verified':['Unity import/scale/culling/tangents/lightmap','collision behaviour','LOD transitions','game performance','owner visual acceptance']}
output=Path('/Users/vokinsilok/DevGame/work/visual-slice-environment/export-validation.json');output.write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n')
print(json.dumps({'status':report['status'],'models':len(records),'textures':len(images),'triangles':sum(r['triangles'] for r in records),'errors':errors},ensure_ascii=False))
raise SystemExit(bool(errors))
