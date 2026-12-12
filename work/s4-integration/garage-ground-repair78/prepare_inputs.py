from pathlib import Path
import re, struct, json, hashlib

root = Path(__file__).resolve().parents[3]
out = Path(__file__).resolve().parent
base = root/'apps/unity/DevGame/Assets/DevGame/S4/OriginalWorld/original-002'
candidate_path = root/'work/s3-t3-integration/candidate-77-s4-world/source-pins.json'
candidate = json.loads(candidate_path.read_text())

def pin(p):
    p=Path(p); p=p if p.is_absolute() else root/p
    rp=str(p.relative_to(root)); h=hashlib.sha256(p.read_bytes()).hexdigest()
    if rp.endswith('/S3_Meshy_S3B.unity'):
        assert h=='f2e2aea7a6d90bffd0c0c5a016cf9e5bcc09bbe5b38ae9f1a9f347c6cd1c3bc4'
    else:
        assert candidate.get(rp)==h,(rp,'not frozen77 exact')
    meta=p.with_suffix(p.suffix+'.meta')
    return {'path':rp.removeprefix('apps/unity/DevGame/'),'sha256':h,
            'guid':re.search(r'^guid: (\w+)',meta.read_text(),re.M).group(1) if meta.is_file() else ''}

def mesh(p):
    s=p.read_text(); count=int(re.search(r'm_VertexCount: (\d+)',s).group(1))
    data=bytes.fromhex(re.search(r'_typelessdata: ([0-9a-f]+)',s).group(1)); stride=len(data)//count
    vs=[struct.unpack_from('<3f',data,i*stride) for i in range(count)]
    ib=bytes.fromhex(re.search(r'm_IndexBuffer: ([0-9a-f]+)',s).group(1))
    fmt='H' if re.search(r'm_IndexFormat: (\d+)',s).group(1)=='0' else 'I'
    ix=struct.unpack('<'+fmt*(len(ib)//struct.calcsize(fmt)),ib)
    return vs,ix

targets=[]
for tile in ('15-15','16-15','15-16','16-16'):
    vp=base/f'Scenes/surface-{tile}-visual.unity'; cp=base/f'Scenes/surface-{tile}-collision.unity'
    sp=base/f'Meshes/surface-{tile}/legacy-collision-0.asset'; s=vp.read_text()
    blocks={int(i):(int(t),v) for t,i,v in re.findall(r'^--- !u!(\d+) &(\d+)\n(.*?)(?=^--- !u!|\Z)',s,re.M|re.S)}
    metas={re.search(r'^guid: (\w+)',p.read_text(),re.M).group(1):p.with_suffix('')
           for p in (base/f'Meshes/surface-{tile}').glob('legacy-ground-visual-*.asset.meta')}
    ground=[]
    for i,(typ,v) in blocks.items():
        if typ!=33: continue
        m=re.search(r'm_Mesh: .*guid: (\w+)',v)
        if not m or m.group(1) not in metas: continue
        go=int(re.search(r'm_GameObject: \{fileID: (\d+)',v).group(1))
        n=re.search(r'm_Name: (.*?)\n  m_TagString:',blocks[go][1],re.S).group(1).strip()
        n=re.sub(r'\\\n\s*','',n); n=re.sub(r'\n\s*',' ',n).strip('"')
        n=re.sub(r'\\[ux]([0-9a-fA-F]{4}|[0-9a-fA-F]{2})',lambda m:chr(int(m.group(1),16)),n)
        # Exact producer Ground() semantics, then materialized GUID allowlist. No arbitrary import/roof selection.
        allowed=('legacy-ground/LegacyGround/visual/S3 · одобренный участок VIS-v1/GEO_Ground_' in n
                 or n=='legacy-ground/LegacyGround/visual/S2 — выживание и мастерская/Продолжение дороги / грунт/0'
                 or n=='legacy-ground/LegacyGround/New apron / existing ground unchanged/0')
        assert allowed,n
        data=pin(metas[m.group(1)]); data['sceneObjectName']=n; data['goFileId']=go
        data['sourceKind']='approved GEO_Ground_*' if 'GEO_Ground_' in n else 'preserved S2 road' if 'Продолжение дороги' in n else 'new apron'
        data['meta']=pin(metas[m.group(1)].with_suffix('.asset.meta')); ground.append(data)
    sv,si=mesh(sp); lo=[min(v[j] for v in sv) for j in range(3)]; hi=[max(v[j] for v in sv) for j in range(3)]
    targets.append({'id':'surface-'+tile,'visual':pin(vp),'visualMeta':pin(vp.with_suffix('.unity.meta')),
                    'collision':pin(cp),'collisionMeta':pin(cp.with_suffix('.unity.meta')),
                    'support':pin(sp),'supportMeta':pin(sp.with_suffix('.asset.meta')),
                    'supportBounds':[lo,hi],'groundAllowlist':sorted(ground,key=lambda x:x['path'])})

old=base/'Repairs/world-polish-077-r3'
evidence=[old/'RECEIPT.json',old/'MEASUREMENTS.json',old/'MeasurementScratch.unity',old/'manifest-runtime.json',
          old/'manifest-navigable.json',root/'apps/unity/DevGame/Assets/DevGame/S4/Editor/S4WorldPolishRepair77.cs']
evidence += [old/f'Visual/surface-{t}-visual.unity' for t in ('19-21','11-25')]
for p in list(evidence):
    if p.with_suffix(p.suffix+'.meta').exists(): evidence.append(p.with_suffix(p.suffix+'.meta'))
hist=[pin(p) for p in evidence]
p=root/'work/s4-integration/world-polish77-execution-r3/ZoneWorld_S4.before.txt'
row=pin(p); row['path']='repo:'+str(p.relative_to(root)); hist.append(row)
inputs={'schema':'devgame-s4-garage-ground-repair078-inputs-v1',
        'sourceCandidate77Sha256':hashlib.sha256(candidate_path.read_bytes()).hexdigest(),'historical77':hist,
        'main':pin('apps/unity/DevGame/Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity'),
        'mainMeta':pin('apps/unity/DevGame/Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity.meta'),
        'sourceGround':pin('apps/unity/DevGame/Assets/DevGame/S4/AuthoringInputs/world-v4/LegacyGround.prefab'),
        'sourceGroundMeta':pin('apps/unity/DevGame/Assets/DevGame/S4/AuthoringInputs/world-v4/LegacyGround.prefab.meta'),
        'sourceObj':pin('apps/unity/DevGame/Assets/DevGame/S1/Content/Models/Ground_LOD0.obj'),
        'sourceObjMeta':pin('apps/unity/DevGame/Assets/DevGame/S1/Content/Models/Ground_LOD0.obj.meta'),
        'worldInputs':pin('apps/unity/DevGame/Assets/DevGame/S4/AuthoringInputs/world-v4/WorldInputs002.asset'),
        'material':pin(base/'Materials/terrain.mat'),'materialMeta':pin(base/'Materials/terrain.mat.meta'),
        'shader':pin('apps/unity/DevGame/Assets/DevGame/S4/Content/WorldShaders/S4BiomeSurface.shader'),
        'author':pin('apps/unity/DevGame/Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity'),'targets':targets}
p=out/'proposed/apps/unity/DevGame/Assets/DevGame/S4/Editor/S4GarageGroundRepair78.inputs.json'
p.parent.mkdir(parents=True,exist_ok=True);p.write_text(json.dumps(inputs,ensure_ascii=False,indent=2)+'\n')
print('input sha',hashlib.sha256(p.read_bytes()).hexdigest(),'explicit ground masks',[len(t['groundAllowlist']) for t in targets])
