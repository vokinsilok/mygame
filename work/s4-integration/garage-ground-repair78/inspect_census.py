#!/usr/bin/env python3
"""Read serialized meshes of ONE owner tile; no Unity/physics/runtime claims."""
from pathlib import Path
import hashlib, json, re, struct

ROOT = Path(__file__).resolve().parents[3]
BASE = ROOT / 'apps/unity/DevGame/Assets/DevGame/S4/OriginalWorld/original-002'
OUT = Path(__file__).resolve().parent
POINTS = [('owner',41.045536,-13.1289091),('forward5',44.2742695,-9.3111506),
          ('forward10',47.503003,-5.4933921),('forward15',50.7317365,-1.6756336)]
CAMERA_Y = 2.59437847
READ = set()

def read(p):
    READ.add(p)
    return p.read_text()

def scalar(s,key,default=None):
    m=re.search(r'^\s*'+re.escape(key)+r': ([^\n]+)',s,re.M)
    return m.group(1).strip() if m else default

def vec(s,key):
    v=scalar(s,key)
    return tuple(float(x) for x in re.findall(r'[xyzw]: ([^,}]+)',v))

def ref(s,key):
    return int(re.search(r'fileID: (\d+)',scalar(s,key)).group(1))

def rotate(p,q):
    x,y,z,w=q; a,b,c=p
    tx,ty,tz=2*(y*c-z*b),2*(z*a-x*c),2*(x*b-y*a)
    return a+w*tx+y*tz-z*ty,b+w*ty+z*tx-x*tz,c+w*tz+x*ty-y*tx

def scene(p,kind):
    s=read(p); blocks={int(i):(int(t),b) for t,i,b in re.findall(r'^--- !u!(\d+) &(\d+)\n(.*?)(?=^--- !u!|\Z)',s,re.M|re.S)}
    trans={ref(b,'m_GameObject'):i for i,(t,b) in blocks.items() if t==4}
    def world(v,go):
        tid=trans[go]
        while tid:
            t,b=blocks[tid]; scale=vec(b,'m_LocalScale'); pos=vec(b,'m_LocalPosition')
            v=rotate(tuple(v[j]*scale[j] for j in range(3)),vec(b,'m_LocalRotation'))
            v=tuple(v[j]+pos[j] for j in range(3)); tid=ref(b,'m_Father')
        return v
    def chain(go):
        result=[]; tid=trans[go]
        while tid:
            _,b=blocks[tid]; g=ref(b,'m_GameObject'); _,gb=blocks[g]
            result.append({'go':g,'name':scalar(gb,'m_Name'),'active':scalar(gb,'m_IsActive'),
                           'pos':vec(b,'m_LocalPosition'),'scale':vec(b,'m_LocalScale'),'rotation':vec(b,'m_LocalRotation')})
            tid=ref(b,'m_Father')
        return result
    guidpaths={}
    for mp in (BASE/('Meshes/surface-'+TILE)).glob('*.asset.meta'):
        ms=read(mp); m=re.search(r'^guid: (\w+)',ms,re.M)
        if m: guidpaths[m.group(1)]=mp.with_suffix('')
    for asset in (BASE/'Meshes/shape-box-0.35-4.5-0.35-2.asset',
                  BASE.parents[1]/'AuthoringInputs/world-v4/Meshes/00002-rock-lod1.asset'):
        meta=read(asset.with_suffix('.asset.meta'))
        guidpaths[re.search(r'^guid: (\w+)',meta,re.M).group(1)]=asset
    refs=set(re.findall(r'm_Mesh: \{fileID: \d+, guid: (\w+)',s))
    unresolved=sorted(refs-guidpaths.keys())
    # Non-ground external meshes are recorded; the candidate inventory stays bounded to generated tile meshes.
    # Quarters/road probes here are source-only census, not an Editor execution.
    objects=[]
    for i,(t,b) in blocks.items():
        if t != (33 if kind=='visual' else 64): continue
        m=re.search(r'm_Mesh: \{fileID: \d+, guid: (\w+)',b)
        if not m or m.group(1) not in guidpaths: continue
        go=ref(b,'m_GameObject'); path=guidpaths[m.group(1)]; ms=read(path)
        # AABB is only a candidate filter. Triangle intersections establish coverage.
        am=re.search(r'^  m_LocalAABB:\n    m_Center: (.+)\n    m_Extent: (.+)',ms,re.M)
        if not am: raise ValueError('missing mesh AABB '+str(path))
        center=tuple(float(x) for x in re.findall(r'[xyz]: ([^,}]+)',am.group(1)))
        extent=tuple(float(x) for x in re.findall(r'[xyz]: ([^,}]+)',am.group(2)))
        corners=[world(tuple(center[j]+sign[j]*extent[j] for j in range(3)),go)
                 for sign in ((a,b,c) for a in (-1,1) for b in (-1,1) for c in (-1,1))]
        lo=[min(v[j] for v in corners) for j in range(3)]; hi=[max(v[j] for v in corners) for j in range(3)]
        if not any(lo[0]-1e-5<=x<=hi[0]+1e-5 and lo[2]-1e-5<=z<=hi[2]+1e-5 for _,x,z in POINTS): continue
        count=int(scalar(ms,'m_VertexCount')); data=bytes.fromhex(scalar(ms,'_typelessdata'))
        stride=len(data)//count
        if stride*count!=len(data) or scalar(ms,'m_MeshCompression')!='0': raise ValueError('unsupported mesh format')
        poschannel=re.search(r'm_Channels:\n    - stream: 0\n      offset: 0\n      format: 0\n      dimension: 3',ms)
        if not poschannel: raise ValueError('unsupported vertex position channel')
        vertices=[world(struct.unpack_from('<3f',data,j*stride),go) for j in range(count)]
        ib=bytes.fromhex(scalar(ms,'m_IndexBuffer')); fmt='H' if scalar(ms,'m_IndexFormat')=='0' else 'I'
        indices=struct.unpack('<'+fmt*(len(ib)//struct.calcsize(fmt)),ib)
        enabled=True; mats=[]
        if kind=='visual':
            rr=[(ri,rb) for ri,(rt,rb) in blocks.items() if rt==23 and ref(rb,'m_GameObject')==go]
            if len(rr)!=1: raise ValueError('renderer count')
            rid,rb=rr[0]; enabled=scalar(rb,'m_Enabled')=='1'
            matpart=rb.split('m_Materials:',1)[1].split('m_StaticBatchInfo:',1)[0]
            mats=re.findall(r'guid: (\w+)',matpart)
        else: rid=i; enabled=scalar(b,'m_Enabled')=='1'
        active=all(x['active']=='1' for x in chain(go))
        hits={n:[] for n,_,_ in POINTS}; up=down=flat=0
        for j in range(0,len(indices),3):
            a,b,c=(vertices[indices[j+k]] for k in range(3))
            crossy=(b[2]-a[2])*(c[0]-a[0])-(b[0]-a[0])*(c[2]-a[2])
            if crossy>1e-8: up+=1
            elif crossy < -1e-8: down+=1
            else: flat+=1; continue
            den=(b[2]-c[2])*(a[0]-c[0])+(c[0]-b[0])*(a[2]-c[2])
            for n,x,z in POINTS:
                u=((b[2]-c[2])*(x-c[0])+(c[0]-b[0])*(z-c[2]))/den
                v=((c[2]-a[2])*(x-c[0])+(a[0]-c[0])*(z-c[2]))/den
                if u>=-1e-7 and v>=-1e-7 and u+v<=1+1e-7:
                    y=u*a[1]+v*b[1]+(1-u-v)*c[1]
                    hits[n].append({'triangle':j//3,'y':y,'crossY':crossy,'belowCamera':y<=CAMERA_Y})
        objects.append({'mesh':str(path.relative_to(ROOT)),'meshGuid':m.group(1),'go':go,'rendererOrCollider':rid,
                        'enabled':enabled,'activeHierarchy':active,'materials':mats,'chain':chain(go),
                        'worldAABB':[lo,hi],'vertexCount':count,'stride':stride,'triangles':len(indices)//3,
                        'windingCounts':{'up':up,'down':down,'edgeOn':flat},'hits':hits})
    return {'directMeshGuids':len(refs),'unresolvedDirectMeshGuids':unresolved,
            'prefabSourceCounts':{g:len(re.findall(r'm_SourcePrefab: \{fileID: \d+, guid: '+g,s))
                                  for g in set(re.findall(r'm_SourcePrefab: \{fileID: \d+, guid: (\w+)',s))},
            'candidateMeshes':objects}

RESULT={}
for TILE,POINTS in [('15-15',[('quarterSW',-24,-37)]),('16-15',[('quarterSE',24,-37),('owner',41.045536,-13.1289091)]),('15-16',[('quarterNW',-24,11),('road50L',-2,50),('road200L',-2,200),('road400L',-2,400)]),('16-16',[('quarterNE',24,11),('road50R',2,50),('road200R',2,200),('road400R',2,400)])]:
    CAMERA_Y=8
    RESULT[TILE]={'points':POINTS}
    for KIND in ('visual','collision'):
        objs=scene(BASE/('Scenes/surface-'+TILE+'-'+KIND+'.unity'),KIND)['candidateMeshes']
        RESULT[TILE][KIND]={}
        for name,x,z in POINTS:
            hits=[]
            for o in objs:
                for h in o['hits'][name]:
                    if h['belowCamera'] and o['enabled'] and o['activeHierarchy'] and h['crossY']>0:
                        hits.append({'y':h['y'],'mesh':o['mesh'],'guid':o['meshGuid']})
            RESULT[TILE][KIND][name]=sorted(hits,key=lambda v:v['y'],reverse=True)[:4]
    print(TILE,{n:{k:[(round(x['y'],5),Path(x['mesh']).name) for x in RESULT[TILE][k][n]] for k in ('visual','collision')} for n,_,_ in POINTS})
(OUT/'SOURCE-CENSUS.json').write_text(json.dumps({'mode':'STATIC_SOURCE_ONLY_NOT_EDITOR','tiles':RESULT},ensure_ascii=False,indent=2)+'\n')
