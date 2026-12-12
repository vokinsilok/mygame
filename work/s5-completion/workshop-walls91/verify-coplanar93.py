from pathlib import Path
import hashlib,json,math,re,struct
from shapely.geometry import Polygon
from shapely.ops import unary_union
R=Path('/Users/vokinsilok/DevGame');P=R/'apps/unity/DevGame';D=Path(__file__).parent
H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
proof=json.loads((D/'COPLANAR93.json').read_text());repaired={x['old']:x for x in proof['meshes']}
sub=lambda a,b:tuple(x-y for x,y in zip(a,b));dot=lambda a,b:sum(x*y for x,y in zip(a,b))
def cross(a,b):return (a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0])
def mesh(path):
 s=(P/path).read_text();n=int(re.search(r'm_VertexCount: (\d+)',s)[1]);raw=bytes.fromhex(re.search(r'_typelessdata: ([0-9a-f]+)',s)[1]);assert len(raw)==48*n
 v=[struct.unpack_from('<12f',raw,k*48) for k in range(n)];raw=bytes.fromhex(re.search(r'm_IndexBuffer: ([0-9a-f]+)',s)[1]);ix=struct.unpack('<'+str(len(raw)//2)+'H',raw);return v,[[v[i] for i in ix[k:k+3]] for k in range(0,len(ix),3)]
def triangles(rows):return [t for path in rows for t in mesh(path)[1]]
oldtris=triangles([r['path'] for r in proof['sourceRows']]);newtris=triangles([repaired[r['path']]['new'] if r['path'] in repaired else r['path'] for r in proof['sourceRows']])
def normal_area(tri):
 n=cross(sub(tri[1][:3],tri[0][:3]),sub(tri[2][:3],tri[0][:3]));length=math.sqrt(dot(n,n))
 return (tuple(x/length for x in n),length*.5) if length>1e-12 else (None,0)
canonical=[]
# Large source triangles define stable planes; rounding the normals of new sliver triangles is unstable.
def matched(tri,n):
 return next((i for i,(ref,point) in enumerate(canonical) if dot(n,ref)>.999 and max(abs(dot(ref,sub(v[:3],point))) for v in tri)<2e-5),None)
for tri in sorted(oldtris,key=lambda t:normal_area(t)[1],reverse=True):
 n,a=normal_area(tri)
 if n is not None and matched(tri,n) is None:canonical.append((n,tri[0][:3]))
unmatchedArea=0
def planes(tris):
 global unmatchedArea
 groups={}
 for tri in tris:
  n,a=normal_area(tri)
  if n is None:continue
  index=matched(tri,n)
  if index is None:
   assert a<1e-6,('unmatched source plane',a)
   unmatchedArea+=a;continue
  ref,_=canonical[index];axis=max(range(3),key=lambda j:abs(ref[j]));xy=[j for j in range(3) if j!=axis]
  poly=Polygon([tuple(v[j] for j in xy) for v in tri]);assert poly.is_valid
  if poly.area>1e-10:groups.setdefault(index,[]).append(poly)
 return {k:unary_union(v) for k,v in groups.items()}
old=planes(oldtris);new=planes(newtris);assert set(old)==set(new) and unmatchedArea<2e-5
errors=[]
for key,a in old.items():
 difference=a.symmetric_difference(new[key]).area;assert difference<max(2e-5,a.area*1e-6),(key,difference,a.area)
 errors.append(difference)
vertices=0
for r in proof['meshes']:
 assert H(P/r['old'])==r['oldSha256'] and H(P/r['new'])==r['newSha256']
 out,_=mesh(r['new']);_,before=mesh(r['old'])
 for v in out:
  matched=False
  for a,b,c in before:
   u=sub(b[:3],a[:3]);w=sub(c[:3],a[:3]);q=sub(v[:3],a[:3]);uu=dot(u,u);ww=dot(w,w);uw=dot(u,w);denom=uu*ww-uw*uw
   if denom<1e-18:continue
   beta=(ww*dot(q,u)-uw*dot(q,w))/denom;gamma=(uu*dot(q,w)-uw*dot(q,u))/denom;alpha=1-beta-gamma
   expected=[alpha*x+beta*y+gamma*z for x,y,z in zip(a,b,c)]
   distance=math.sqrt(sum((x-y)**2 for x,y in zip(v[:3],expected[:3]))) if min(alpha,beta,gamma)>=0 else float('inf')
   for left,right in [(a,b),(b,c),(c,a)]:
    edge=sub(right[:3],left[:3]);length=dot(edge,edge)
    if length==0:continue
    t=max(0,min(1,dot(sub(v[:3],left[:3]),edge)/length));point=[left[j]+edge[j]*t for j in range(3)]
    distance=min(distance,math.sqrt(sum((x-y)**2 for x,y in zip(v[:3],point))))
   if distance>2e-6:continue
   if max(abs(x-y) for x,y in zip(v,expected))<2e-4:matched=True;break
  assert matched,(r['new'],v);vertices+=1
j={'status':'DERIVED_COPLANAR93_ORIENTED_SURFACE_UNION_AND_ALL_VERTEX_ATTRIBUTES_PASS','orientedPlanes':len(old),'maximumProjectedUnionSymmetricDifferenceSquareMetres':max(errors),'sumProjectedUnionSymmetricDifferenceSquareMetres':sum(errors),'unmatchedTinyFloat32TriangleAreaSquareMetres':unmatchedArea,'allRepairedVerticesOnSourceTrianglesWithNormalsTangentsUVsInterpolated':vertices,'meshCount':len(proof['meshes']),'sourceAndProposedHashesExact':True,'notNativeGameplayProof':True}
out=D/'COPLANAR93-VERIFIED.json';assert not out.exists();out.write_text(json.dumps(j,indent=2)+'\n');print(json.dumps(j))
