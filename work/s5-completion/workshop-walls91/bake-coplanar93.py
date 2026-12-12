from pathlib import Path
import hashlib,json,math,re,struct,uuid
R=Path('/Users/vokinsilok/DevGame');P=R/'apps/unity/DevGame';D=Path(__file__).parent
H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
rows=json.loads((D/'ALL-PLASTER-MESH-BOUNDS.json').read_text())
O=P/'Assets/DevGame/S4/OriginalWorld/original-002/Repairs/workshop-walls-093/Meshes';assert not O.exists();O.mkdir(parents=True)
sub=lambda a,b:tuple(x-y for x,y in zip(a,b));dot=lambda a,b:sum(x*y for x,y in zip(a,b))
def cross(a,b):return (a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0])
def normal(t):
 n=cross(sub(t[1][:3],t[0][:3]),sub(t[2][:3],t[0][:3]));length=math.sqrt(dot(n,n));return tuple(x/length for x in n) if length>1e-12 else None
def area(t):return math.sqrt(dot(cross(sub(t[1][:3],t[0][:3]),sub(t[2][:3],t[0][:3])),cross(sub(t[1][:3],t[0][:3]),sub(t[2][:3],t[0][:3]))))*.5
def polyarea(poly,n):
 if len(poly)<3:return 0
 return sum(area([poly[0],poly[i],poly[i+1]]) for i in range(1,len(poly)-1))
def half(poly,a,b,xy,inside):
 if not poly:return []
 side=lambda p:(b[xy[0]]-a[xy[0]])*(p[xy[1]]-a[xy[1]])-(b[xy[1]]-a[xy[1]])*(p[xy[0]]-a[xy[0]])
 out=[];prev=poly[-1];pd=side(prev)
 for cur in poly:
  cd=side(cur);pin=pd>=0 if inside else pd<=0;cin=cd>=0 if inside else cd<=0
  if pin!=cin:
   t=pd/(pd-cd);out.append(tuple(x+(y-x)*t for x,y in zip(prev,cur)))
  if cin:out.append(cur)
  prev,pd=cur,cd
 return out
def difference(poly,clip,n):
 axis=max(range(3),key=lambda j:abs(n[j]));xy=[j for j in range(3) if j!=axis]
 signed=sum(clip[k-1][xy[0]]*v[xy[1]]-clip[k-1][xy[1]]*v[xy[0]] for k,v in enumerate(clip))
 if signed<0:clip=clip[::-1]
 intersection=poly
 for i,a in enumerate(clip):intersection=half(intersection,a,clip[(i+1)%3],xy,True)
 if polyarea(intersection,n)<=1e-6:return [poly]
 result=[];remaining=poly
 for i,a in enumerate(clip):
  b=clip[(i+1)%3];outside=half(remaining,a,b,xy,False)
  if polyarea(outside,n)>1e-10:result.append(outside)
  remaining=half(remaining,a,b,xy,True)
 return result
def priority(row):
 name=row['name'];return (0 if 'FrontUpperBand' in name else 1 if 'DoorLintel' in name else 2 if 'GarageLintel' in name else 3 if 'FrontPier' in name else 4,row['path'])
previous=[];result=[];total_before=total_after=0
for row in sorted(rows,key=priority):
 p=P/row['path'];assert H(p)==row['sha256'];s=p.read_text();n=int(re.search(r'm_VertexCount: (\d+)',s)[1]);raw=bytes.fromhex(re.search(r'_typelessdata: ([0-9a-f]+)',s)[1]);assert len(raw)==48*n
 channels=[tuple(map(int,m)) for m in re.findall(r'- stream: (\d+)\n\s+offset: (\d+)\n\s+format: (\d+)\n\s+dimension: (\d+)',s)];assert [(o,f,d) for st,o,f,d in channels if d]==[(0,0,3),(12,0,3),(24,0,4),(40,0,2)]
 assert s.count('    firstByte: ')==1 and 'm_IndexFormat: 0' in s and 'm_BindPose: []' in s
 v=[struct.unpack_from('<12f',raw,k*48) for k in range(n)];ib=bytes.fromhex(re.search(r'm_IndexBuffer: ([0-9a-f]+)',s)[1]);ix=struct.unpack('<'+str(len(ib)//2)+'H',ib);assert len(ix)==int(re.search(r'indexCount: (\d+)',s)[1]);out=[];before=after=0
 for k in range(0,len(ix),3):
  tri=[v[i] for i in ix[k:k+3]];norm=normal(tri)
  if norm is None:continue
  before+=area(tri);pieces=[tri]
  for old,on,omin,omax in previous:
   if dot(norm,on)<.99999 or max(abs(dot(norm,sub(a[:3],tri[0][:3]))) for a in old)>1e-5:continue
   if any(max(a[j] for a in tri)<omin[j]-1e-5 or omax[j]<min(a[j] for a in tri)-1e-5 for j in range(3)):continue
   pieces=[part for piece in pieces for part in difference(piece,old,norm)]
   if not pieces:break
  for piece in pieces:
   for i in range(1,len(piece)-1):
    t=[piece[0],piece[i],piece[i+1]]
    if area(t)>1e-9:out.extend(t);after+=area(t)
  previous.append((tri,norm,[min(a[j] for a in tri) for j in range(3)],[max(a[j] for a in tri) for j in range(3)]))
 assert 0<after<=before+1e-5 and len(out)<65536
 total_before+=before;total_after+=after
 if abs(before-after)<1e-6:continue
 # Same channel layout and conservative original bounds; positions never leave their source triangles.
 encoded=b''.join(struct.pack('<12f',*vertex) for vertex in out);indices=struct.pack('<'+str(len(out))+'H',*range(len(out)))
 s=re.sub(r'(?m)^    indexCount: \d+$','    indexCount: '+str(len(out)),s)
 s=re.sub(r'(?m)^    vertexCount: \d+$','    vertexCount: '+str(len(out)),s)
 s=re.sub(r'(?m)^    m_VertexCount: \d+$','    m_VertexCount: '+str(len(out)),s)
 s=re.sub(r'(?m)^    m_DataSize: \d+$','    m_DataSize: '+str(len(encoded)),s)
 s=re.sub(r'm_IndexBuffer: [0-9a-f]+','m_IndexBuffer: '+indices.hex(),s)
 s=re.sub(r'_typelessdata: [0-9a-f]+','_typelessdata: '+encoded.hex(),s)
 new=O/(p.parent.name+'-'+p.name);new.write_text(s);guid=uuid.uuid4().hex;Path(str(new)+'.meta').write_text('fileFormatVersion: 2\nguid: '+guid+'\nNativeFormatImporter:\n  externalObjects: {}\n  mainObjectFileID: 4300000\n  userData: Derived coplanar workshop repair93\n  assetBundleName: \n  assetBundleVariant: \n')
 oldguid=re.search(r'(?m)^guid: ([a-f0-9]+)',Path(str(p)+'.meta').read_text())[1]
 result.append({'old':row['path'],'oldGuid':oldguid,'oldSha256':H(p),'new':str(new.relative_to(P)),'newGuid':guid,'newSha256':H(new),'scene':row['scene'],'name':row['name'],'beforeTriangles':len(ix)//3,'afterTriangles':len(out)//3,'beforeArea':before,'afterArea':after,'removedSameFacingCoplanarArea':before-after})
assert len(result)>0 and all(H(P/r['path'])==r['sha256'] for r in rows)
proof={'status':'DERIVED_VISUAL_MESH_COPLANAR_SUBTRACTION_STAGED_NOT_BOUND_OR_RENDER_VERIFIED','meshes':result,'sourceRows':rows,'totalBeforeArea':total_before,'totalAfterArea':total_after,'removedOverdrawArea':total_before-total_after,'sameFacingPlaneToleranceMetres':1e-5,'sourcePositionsNormalsTangentsUVsBarycentricallyPreserved':True,'originalMeshesSceneMaterialsLightsCollisionOrDataChanged':False}
out=D/'COPLANAR93.json';assert not out.exists();out.write_text(json.dumps(proof,indent=2)+'\n');print(json.dumps({'changedMeshes':len(result),'removedOverdrawArea':total_before-total_after,'beforeTriangles':sum(r['beforeTriangles'] for r in result),'afterTriangles':sum(r['afterTriangles'] for r in result)}))
