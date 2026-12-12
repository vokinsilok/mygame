"""Independent static XZ triangle intersections; no Unity, scene writes, physics or game PASS."""
from pathlib import Path
import hashlib,json,re,struct,sys,time
import numpy as np
import shapely
from shapely import STRtree
R=Path('/Users/vokinsilok/DevGame');P=R/'apps/unity/DevGame';D=Path(__file__).resolve().parent
IP=P/'Assets/DevGame/S4/Editor/S4GarageGroundRepair78.inputs.json'
H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
assert H(IP)=='dfe8436a648bcd0cd93e5a401b2439d706a13ac94316ec96c180dcb3bd852559'
input=json.loads(IP.read_text());readpins={};cache={}
def disk(p):return R/p[5:] if p.startswith('repo:') else P/p if p.startswith('Assets/') else R/p
def text(p):
 p=Path(p);readpins[str(p.relative_to(R))]=H(p);return p.read_text()
def scalar(s,k):
 m=re.search(r'^\s*'+re.escape(k)+r': ([^\n]+)',s,re.M);assert m,k;return m.group(1).strip()
def ref(s,k):return int(re.search(r'fileID: (-?\d+)',scalar(s,k))[1])
def serialized_name(s):
 n=re.search(r'm_Name: (.*?)\n  m_TagString:',s,re.S).group(1).strip()
 n=re.sub(r'\\\n\s*','',n);n=re.sub(r'\n\s*',' ',n).strip('"')
 return re.sub(r'\\[ux]([0-9a-fA-F]{4}|[0-9a-fA-F]{2})',lambda m:chr(int(m.group(1),16)),n)

def vec(s,k):return tuple(float(v) for v in re.findall(r'[xyzw]: ([^,}]+)',scalar(s,k)))
def check(x):
 if isinstance(x,dict):
  if 'path' in x and 'sha256' in x:assert H(disk(x['path']))==x['sha256'],x['path']
  for v in x.values():check(v)
 elif isinstance(x,list):
  for v in x:check(v)
check(input)
def mesh(path):
 if path in cache:return cache[path]
 s=text(disk(path));n=int(scalar(s,'m_VertexCount'));raw=bytes.fromhex(scalar(s,'_typelessdata'));stride=len(raw)//n
 assert stride*n==len(raw) and scalar(s,'m_MeshCompression')=='0'
 assert re.search(r'm_Channels:\n    - stream: 0\n      offset: 0\n      format: 0\n      dimension: 3',s)
 v=np.ndarray((n,3),dtype='<f4',buffer=raw,strides=(stride,4)).astype(np.float64)
 ib=bytes.fromhex(scalar(s,'m_IndexBuffer'));ix=np.frombuffer(ib,dtype='<u2' if scalar(s,'m_IndexFormat')=='0' else '<u4').reshape(-1,3);assert np.max(ix)<n
 assert all(int(x)==0 for x in re.findall(r'^\s+baseVertex: (\d+)',s,re.M))
 t=v[ix];cross=(t[:,1,2]-t[:,0,2])*(t[:,2,0]-t[:,0,0])-(t[:,1,0]-t[:,0,0])*(t[:,2,2]-t[:,0,2]);idx=np.flatnonzero(np.abs(cross)>1e-8)
 cache[path]=(t[idx],idx,cross[idx]);return cache[path]
def scene_objects(path):
 s=text(disk(path));blocks={int(i):(int(t),b) for t,i,b in re.findall(r'^--- !u!(\d+) &(-?\d+)\n(.*?)(?=^--- !u!|\Z)',s,re.M|re.S)}
 transforms={ref(b,'m_GameObject'):i for i,(t,b) in blocks.items() if t==4};filters={ref(b,'m_GameObject'):b for _,(t,b) in blocks.items() if t==33};renderers={ref(b,'m_GameObject'):b for _,(t,b) in blocks.items() if t==23}
 def validate(row):
  go=int(row['goFileId']);f=filters[go];assert re.search(r'guid: ([0-9a-f]+)',scalar(f,'m_Mesh'))[1]==row['guid'];assert serialized_name(blocks[go][1])==row['sceneObjectName'];assert scalar(renderers[go],'m_Enabled')=='1';tid=transforms[go]
  while tid:
   _,b=blocks[tid];g=ref(b,'m_GameObject');assert scalar(blocks[g][1],'m_IsActive')=='1';assert np.allclose(vec(b,'m_LocalPosition'),[0,0,0],atol=1e-6,rtol=0) and np.allclose(vec(b,'m_LocalScale'),[1,1,1],atol=1e-6,rtol=0) and np.allclose(vec(b,'m_LocalRotation'),[0,0,0,1],atol=1e-6,rtol=0);tid=ref(b,'m_Father')
 return validate
def planes(t):
 a=t[:,0];u=t[:,1]-a;v=t[:,2]-a;det=u[:,0]*v[:,2]-v[:,0]*u[:,2];assert np.all(np.abs(det)>1e-8)
 sx=(u[:,1]*v[:,2]-v[:,1]*u[:,2])/det;sz=(u[:,0]*v[:,1]-v[:,0]*u[:,1])/det
 return np.stack((sx,sz,a[:,1]-sx*a[:,0]-sz*a[:,2]),axis=1)
start=time.monotonic();result=[]
for target in input['targets']:
 name=target['id'];support,si,cy=mesh(target['support']['path']);assert np.all(cy>0);lo=support.min(axis=(0,1));hi=support.max(axis=(0,1));validate=scene_objects(target['visual']['path']);tris=[];refs=[]
 for row in target['groundAllowlist']:
  validate(row);t,ids,_=mesh(row['path']);mn=t.min(axis=1);mx=t.max(axis=1);mask=(mn[:,0]<=hi[0])&(mx[:,0]>=lo[0])&(mn[:,2]<=hi[2])&(mx[:,2]>=lo[2]);t=t[mask];ids=ids[mask]
  tris.extend(t);refs.extend({'mesh':row['path'],'guid':row['guid'],'goFileId':int(row['goFileId']),'triangleIndex':int(i)} for i in ids)
 visual=np.array(tris);sg=shapely.polygons(support[:,:,[0,2]]);vg=shapely.polygons(visual[:,:,[0,2]]);pair=STRtree(vg).query(sg,predicate='intersects');assert pair.shape[1]<=2_000_000
 inter=shapely.intersection(sg[pair[0]],vg[pair[1]]);areas=shapely.area(inter);positive=areas>1e-6;pair=pair[:,positive];inter=inter[positive];areas=areas[positive];xy,polyidx=shapely.get_coordinates(inter,return_index=True)
 sp=planes(support)[pair[0]];vp=planes(visual)[pair[1]];dp=vp-sp;values=(dp[polyidx,:2]*xy).sum(axis=1)+dp[polyidx,2];low=np.full(len(inter),np.inf);high=np.full(len(inter),-np.inf);np.minimum.at(low,polyidx,values);np.maximum.at(high,polyidx,values)
 cop=np.maximum(np.abs(low),np.abs(high))<=1e-5;cross=(~cop)&(low < -1e-5)&(high>1e-5);near=(~cop)&(~cross)&(np.minimum(np.abs(low),np.abs(high))<.002);separated=~(cop|cross|near)
 summary={'id':name,'supportTriangles':len(support),'allowlistedVisualTrianglesInSupportBounds':len(visual),'positiveAreaPairs':len(inter),'coplanarPairs':int(cop.sum()),'coplanarPairAreaNotUnion':float(areas[cop].sum()),'crossingPairs':int(cross.sum()),'nearCoplanarOrTouchPairs':int(near.sum()),'separatedPairs':int(separated.sum()),'examples':[]}
 for kind,mask in [('coplanar',cop),('crossing',cross),('near',near)]:
  for i in np.flatnonzero(mask)[:8]:summary['examples'].append({'kind':kind,'supportTriangleIndex':int(si[pair[0,i]]),'visual':refs[pair[1,i]],'overlapArea':float(areas[i]),'minDepthDifference':float(low[i]),'maxDepthDifference':float(high[i])})
 result.append(summary);print(json.dumps({k:v for k,v in summary.items() if k!='examples'}),flush=True)
assert all(H(R/p)==h for p,h in readpins.items()),'SOURCE_CHANGED_DURING_ANALYSIS'
report={'scope':'STATIC_SERIALIZED_SOURCE_ONLY_NO_UNITY_NO_PHYSICS_NO_GAME_PASS','method':'independent Shapely/GEOS double-precision triangle intersections plus affine height differences','reference':'https://shapely.readthedocs.io/en/stable/strtree.html','shapelyVersion':shapely.__version__,'geosVersion':shapely.geos_version_string,'numpyVersion':np.__version__,'inputSha256':H(IP),'nonGroundRenderersChecked':False,'allSourceFilesUnchanged':True,'seconds':time.monotonic()-start,'targets':result,'sourcePins':readpins};out=D/'OVERLAP.json';assert not out.exists();out.write_text(json.dumps(report,indent=2)+'\n');print(json.dumps({'report':str(out),'sha256':H(out),'seconds':report['seconds'],'sources':len(readpins)}),flush=True)
