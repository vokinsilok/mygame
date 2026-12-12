from pathlib import Path
import hashlib,json,math,re,struct
R=Path('/Users/vokinsilok/DevGame');P=R/'apps/unity/DevGame';D=Path(__file__).parent;H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
rows=json.loads((D/'REPAIRED-PLASTER-MESH-BOUNDS.json').read_text());triangles=[]
sub=lambda a,b:tuple(x-y for x,y in zip(a,b));dot=lambda a,b:sum(x*y for x,y in zip(a,b))
def cross(a,b):return (a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0])
for ri,row in enumerate(rows):
 p=P/row['path'];assert H(p)==row['sha256'];s=p.read_text();n=int(re.search(r'm_VertexCount: (\d+)',s)[1]);raw=bytes.fromhex(re.search(r'_typelessdata: ([0-9a-f]+)',s)[1]);stride=len(raw)//n;v=[struct.unpack_from('<fff',raw,k*stride) for k in range(n)];ib=bytes.fromhex(re.search(r'm_IndexBuffer: ([0-9a-f]+)',s)[1]);fmt='H' if 'm_IndexFormat: 0' in s else 'I';ix=struct.unpack('<'+str(len(ib)//struct.calcsize(fmt))+fmt,ib)
 for k in range(0,len(ix),3):
  t=[v[i] for i in ix[k:k+3]];normal=cross(sub(t[1],t[0]),sub(t[2],t[0]));length=math.sqrt(dot(normal,normal))
  if length<1e-10:continue
  normal=tuple(x/length for x in normal);triangles.append({'row':ri,'index':k//3,'v':t,'n':normal,'min':[min(x[j] for x in t) for j in range(3)],'max':[max(x[j] for x in t) for j in range(3)]})
def area(poly):return sum(poly[k-1][0]*p[1]-poly[k-1][1]*p[0] for k,p in enumerate(poly))/2
def intersection(poly,clip):
 if area(clip)<0:clip=clip[::-1]
 for k,a in enumerate(clip):
  b=clip[(k+1)%3];edge=(b[0]-a[0],b[1]-a[1]);dist=lambda p:edge[0]*(p[1]-a[1])-edge[1]*(p[0]-a[0]);out=[]
  if not poly:break
  prev=poly[-1];pd=dist(prev)
  for cur in poly:
   cd=dist(cur)
   if (pd>=0)!=(cd>=0):
    t=pd/(pd-cd);out.append((prev[0]+t*(cur[0]-prev[0]),prev[1]+t*(cur[1]-prev[1])))
   if cd>=0:out.append(cur)
   prev,pd=cur,cd
  poly=out
 return abs(area(poly)) if len(poly)>2 else 0
pairs=[];groups={}
for i,a in enumerate(triangles):
 for b in triangles[i+1:]:
  if any(a['max'][k]<b['min'][k]-1e-5 or b['max'][k]<a['min'][k]-1e-5 for k in range(3)):continue
  if dot(a['n'],b['n'])<.99999:continue
  delta=max(abs(dot(a['n'],sub(v,a['v'][0]))) for v in b['v'])
  if delta>1e-5:continue
  axis=max(range(3),key=lambda j:abs(a['n'][j]));xy=[j for j in range(3) if j!=axis];av=[tuple(v[j] for j in xy) for v in a['v']];bv=[tuple(v[j] for j in xy) for v in b['v']];overlap=intersection(av,bv)/abs(a['n'][axis])
  if overlap<=1e-6:continue
  key=str((a['row'],b['row']));g=groups.setdefault(key,{'meshA':rows[a['row']]['path'],'meshB':rows[b['row']]['path'],'pairs':0,'overlapPairAreaNotUnion':0});g['pairs']+=1;g['overlapPairAreaNotUnion']+=overlap
  if len(pairs)<40:pairs.append({'rowA':a['row'],'rowB':b['row'],'triangleA':a['index'],'triangleB':b['index'],'overlapAreaSquareMetres':overlap,'maximumPlaneDeltaMetres':delta})
assert all(H(P/r['path'])==r['sha256'] for r in rows)
report={'status':'STATIC_MESH_TRIANGLE_MEASUREMENT_NOT_RUNTIME_CAUSE_PROOF','triangles':len(triangles),'groups':list(groups.values()),'examples':pairs,'sameFacingPlaneToleranceMetres':1e-5,'positiveOverlapAreaThresholdSquareMetres':1e-6,'meshSources':rows,'allSourcesUnchanged':True,'sceneTransformWorldIdentityNotYetQualified':True,'dataOrSceneWritten':False};out=D/'REPAIRED-PLASTER-OVERLAP.json';assert not out.exists();out.write_text(json.dumps(report,indent=2)+'\n');print(json.dumps({k:v for k,v in report.items() if k not in ['examples','meshSources']}))
