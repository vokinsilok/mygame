"""Независимый от Blender-генератора разбор фактических файлов пакета r2."""
from __future__ import annotations
import json,math,hashlib
from pathlib import Path
from PIL import Image
ROOT=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/environment/realism-v1');OUT=Path('/Users/vokinsilok/DevGame/work/visual-slice-environment/realism-v1')
registry=json.loads((ROOT/'materials-r2.json').read_text());errors=[];models=[]
for path in sorted((ROOT/'export/r3').glob('*.obj')):
    positions=[];uvs=[];normals=[];faces=[];materials=set();active=None
    for line in path.read_text().splitlines():
        row=line.split()
        if not row:continue
        if row[0]=='v':positions.append(tuple(map(float,row[1:])))
        elif row[0]=='vt':uvs.append(tuple(map(float,row[1:])))
        elif row[0]=='vn':normals.append(tuple(map(float,row[1:])))
        elif row[0]=='usemtl':active=row[1];materials.add(active)
        elif row[0]=='f':faces.append((active,[tuple(map(int,item.split('/'))) for item in row[1:]]))
    degenerate=0;bad_normals=0
    for mat,face in faces:
        if mat not in registry:errors.append(path.name+': unknown material '+str(mat))
        for v,t,n in face:
            if not(1<=v<=len(positions) and 1<=t<=len(uvs) and 1<=n<=len(normals)):errors.append(path.name+': invalid index')
        p,q,r=[positions[t[0]-1] for t in face[:3]]
        a=[q[i]-p[i] for i in range(3)];b=[r[i]-p[i] for i in range(3)]
        c=(a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0])
        if sum(v*v for v in c)<1e-18:degenerate+=1
    for n in normals:
        if abs(sum(v*v for v in n)-1)>.0001:bad_normals+=1
    if degenerate or bad_normals:errors.append(f'{path.name}: degenerate={degenerate}, bad_normals={bad_normals}')
    if not all(math.isfinite(v) for col in [positions,uvs,normals] for row in col for v in row):errors.append(path.name+': nonfinite')
    models.append({'path':str(path.relative_to(ROOT)),'vertices':len(positions),'uvs':len(uvs),'normals':len(normals),'triangles':len(faces),'bounds_min':[min(v[i] for v in positions) for i in range(3)],'bounds_max':[max(v[i] for v in positions) for i in range(3)],'materials':sorted(materials),'degenerate':degenerate,'bad_normals':bad_normals})
images={}
for name,material in registry.items():
    for channel,relative in material.get('maps',{}).items():
        p=ROOT/relative
        with Image.open(p) as im:
            im.load();images[relative]={'size':list(im.size),'mode':im.mode,'channels':list(im.getbands())}
            if channel=='MetallicSmoothness' and im.mode!='RGBA':errors.append(relative+': no alpha smoothness')
    if material.get('maps',{}).get('MetallicSmoothness') is None:errors.append(name+': missing packed Standard map')
# Vendor identity проверяется по его MD5 и нашему SHA256, не по имени файла.
provenance=json.loads((ROOT/'vendor/resource-provenance.json').read_text());vendor_maps=0
for asset in provenance['resources']:
    for channel,info in asset['maps'].items():
        data=(ROOT/info['file']).read_bytes();vendor_maps+=1
        if hashlib.sha256(data).hexdigest()!=info['sha256'] or hashlib.md5(data).hexdigest()!=info['vendor_md5']:errors.append('vendor hash mismatch '+info['file'])
report={'status':'passed' if not errors else 'failed','models':models,'decoded_images':images,'vendor_original_maps_verified':vendor_maps,'errors':errors,'not_verified':['Unity import/render/collision/LOD/performance','independent review','owner visual acceptance'],'scope':'actual OBJ indices/UV/unit normals/finite/nondegenerate; PNG decode/full PBR references; vendor original MD5+SHA256'}
(OUT/'export-validation-r3.json').write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n');print(json.dumps({'status':report['status'],'models':len(models),'triangles':sum(x['triangles'] for x in models),'images':len(images),'vendor_maps':vendor_maps,'errors':errors},ensure_ascii=False));raise SystemExit(bool(errors))
