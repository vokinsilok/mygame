from pathlib import Path
import hashlib,json,re,struct,time
import numpy as np,shapely
S=Path(__file__).parent/'surface-atlas-r2.py';g={'__file__':str(S)};exec(compile(S.read_text().split('rows=[]\nfor x,z')[0],str(S),'exec'),g)
D=Path(__file__).parent;R=g['R'];P=g['P'];start=time.monotonic();parts=json.loads((D/'TOP-ENVELOPE-r5.json').read_text());cs=g['cs'];planes=g['cplanes'];refs=parts['sources'];physicalTree=g['ct'];physicalPolys=g['cp'];I=g['I'];sourcePins=dict(g['g']['readpins']);freeze=json.loads((R/'work/s3-t3-integration/candidate-80-s4-world/source-pins.json').read_text());H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
for p,h in sourcePins.items():assert freeze[p]==h,p
triangles=[];parents=[]
for item in parts['parts']:
 geom=shapely.from_wkb(item['wkb']);parent=item['source']
 if geom.area==0:continue
 for poly in shapely.get_parts(shapely.constrained_delaunay_triangles(geom)):
  if poly.geom_type!='Polygon' or poly.area==0:continue
  # CDT is constrained; never accept a triangle that fills a polygon hole.
  assert poly.difference(geom).area<1e-9
  pending=[np.array(poly.exterior.coords[:3],dtype=np.float64)]
  while pending:
   t=pending.pop();edges=np.sum((np.roll(t,-1,axis=0)-t)**2,axis=1);k=int(np.argmax(edges))
   if edges[k]>4.00000001:
    a,b,c=t[k],t[(k+1)%3],t[(k+2)%3];m=(a+b)*.5;pending.extend([np.array([a,m,c]),np.array([m,b,c])]);continue
   y=t@planes[parent,:2]+planes[parent,2];v=np.column_stack((t[:,0],y,t[:,1])).astype(np.float32);cross=np.cross(v[1]-v[0],v[2]-v[0])[1]
   if cross==0:continue # exact float32 projected degeneracy, not an area cutoff
   if cross<0:v[[1,2]]=v[[2,1]]
   triangles.append(v);parents.append(parent)
v=np.array(triangles,dtype=np.float32);parents=np.array(parents,dtype=np.int32)
def top_at(xz):
 points=shapely.points(xz);pairs=physicalTree.query(points,predicate='intersects');best=np.full(len(xz),-np.inf);owner=np.full(len(xz),-1,dtype=np.int32)
 ys=np.sum(planes[pairs[1],:2]*xz[pairs[0]],axis=1)+planes[pairs[1],2];np.maximum.at(best,pairs[0],ys)
 # Deterministic tie owner (only diagnostics/reparenting; original surfaces remain untouched).
 for point,source,y in zip(pairs[0],pairs[1],ys):
  if y==best[point] and (owner[point]<0 or source<owner[point]):owner[point]=source
 return best,owner
centres=v.astype(np.float64).mean(axis=1);top,owner=top_at(centres[:,[0,2]]);assert np.isfinite(top).all()
error=top-centres[:,1];before=float(error.max());corrections=0;unresolved=[]
for n in np.flatnonzero(error>2e-5):
 j=int(owner[n]);xz=v[n][:,[0,2]].astype(np.float64);distance=shapely.distance(shapely.points(xz),physicalPolys[j])
 if float(np.max(distance))>2e-6:unresolved.append({'triangle':int(n),'error':float(error[n]),'source':int(parents[n]),'higherSource':j});continue
 parents[n]=j;v[n,:,1]=(xz@planes[j,:2]+planes[j,2]).astype(np.float32);corrections+=1
centres=v.astype(np.float64).mean(axis=1);top,_=top_at(centres[:,[0,2]]);error=top-centres[:,1]
# Welding duplicate float32 faces is exact (all three XYZ bit patterns), never approximate.
keys=np.sort(v.view(np.uint32).reshape(-1,3,3).view('V12').reshape(-1,3),axis=1);_,unique=np.unique(keys.view('V36').reshape(-1),return_index=True);keep=np.sort(unique);duplicates=len(v)-len(keep);v=v[keep];parents=parents[keep]
normal=np.empty_like(v);sourceOutDistance=0.;sourceYError=0.;attrs={}
for parent in np.unique(parents):
 ix=np.flatnonzero(parents==parent);ref=refs[int(parent)];path=P/ref['path'];text=path.read_text();sourcePins[str(path.relative_to(R))]=H(path)
 if ref['path'] not in attrs:
  n=int(g['g']['scalar'](text,'m_VertexCount'));raw=bytes.fromhex(g['g']['scalar'](text,'_typelessdata'));stride=len(raw)//n;channels=re.findall(r'- stream: (\d+)\n\s+offset: (\d+)\n\s+format: (\d+)\n\s+dimension: (\d+)',text);stream,offset,fmt,size=map(int,channels[1]);assert (stream,fmt,size)==(0,0,3)
  normals=np.ndarray((n,3),dtype='<f4',buffer=raw,offset=offset,strides=(stride,4)).astype(np.float64);indices=np.frombuffer(bytes.fromhex(g['g']['scalar'](text,'m_IndexBuffer')),dtype='<u2' if g['g']['scalar'](text,'m_IndexFormat')=='0' else '<u4').reshape(-1,3);attrs[ref['path']]=(normals,indices)
 src=cs[parent];a=src[0,[0,2]];u=src[1,[0,2]]-a;w=src[2,[0,2]]-a;matrix=np.column_stack((u,w));q=v[ix][:,:,[0,2]].astype(np.float64);bary=(q-a)@np.linalg.inv(matrix).T;bary=np.stack((1-bary[...,0]-bary[...,1],bary[...,0],bary[...,1]),axis=-1)
 normals,indices=attrs[ref['path']];nrm=bary@normals[indices[ref['triangle']]];nrm/=np.linalg.norm(nrm,axis=-1)[...,None];normal[ix]=nrm.astype(np.float32)
 expected=q@planes[parent,:2]+planes[parent,2];sourceYError=max(sourceYError,float(np.max(abs(expected-v[ix,:,1]))));sourceOutDistance=max(sourceOutDistance,float(np.max(shapely.distance(shapely.points(q.reshape(-1,2)),physicalPolys[parent]))))
# Preserve the original material footprints as smooth paint masks, without old floor heights.
forest=[];road=[]
for k,ref in enumerate(g['vRefs']):
 name=ref['name']
 if 'GEO_Ground_Forest_' in name or 'GEO_Ground_FallenLeaves/' in name:forest.append(g['vp'][k])
 elif 'GEO_Ground_Road' in name or 'GEO_Ground_GateApproach/' in name:road.append(g['vp'][k])
fg=shapely.union_all(forest);rg=shapely.union_all(road);xz=v[:,:,[0,2]].reshape(-1,2).astype(np.float64)
def paint(shape,width):
 distance=shapely.distance(shapely.points(xz),shape.boundary);inside=shapely.contains_xy(shape,xz[:,0],xz[:,1]);signed=np.where(inside,distance,-distance);t=np.clip((signed+width)/(2*width),0,1);return t*t*(3-2*t)
f=paint(fg,3);r=paint(rg,1);border=np.min(np.column_stack((xz[:,0]+50,50-xz[:,0],xz[:,1]+75,460-xz[:,1])),axis=1);alpha=np.clip(border/4,0,1);alpha=alpha*alpha*(3-2*alpha);colour=np.column_stack((f,r,np.zeros(len(f)),alpha)).astype(np.float32).reshape(-1,3,4);uv=(v[:,:,[0,2]]/2).astype(np.float32)
output=D/'MESH-PLAN.bin';assert not output.exists();tiles=['surface-15-15','surface-16-15','surface-15-16','surface-16-16'];summary=[]
with output.open('xb') as stream:
 stream.write(b'DG81MESH');stream.write(struct.pack('<II',1,len(tiles)))
 for tile in tiles:
  selected=np.array([('/'+tile+'/') in refs[int(p)]['path'] for p in parents]);count=int(selected.sum());name=tile.encode();stream.write(struct.pack('<I',len(name)));stream.write(name);stream.write(struct.pack('<I',count));data=np.concatenate((v[selected],normal[selected],uv[selected],colour[selected]),axis=2).astype('<f4');stream.write(data.tobytes());stream.write(parents[selected].astype('<i4').tobytes());summary.append({'id':tile,'triangles':count,'vertices':count*3,'boundsMin':v[selected].min(axis=(0,1)).tolist(),'boundsMax':v[selected].max(axis=(0,1)).tolist()})
sourceMap=[{'mesh':r['path'],'triangle':r['triangle']} for r in refs];sourceMapPath=D/'SOURCE-MAP.json';assert not sourceMapPath.exists();sourceMapPath.write_text(json.dumps(sourceMap,separators=(',',':'))+'\n')
proof={'status':'PROPOSED_STATIC_FLOAT32_MESH_NOT_EDITOR_APPLIED_OR_GAME_PASS','format':'DG81MESH-v1; tile UTF8 int32 length/count; triangle[3][12] float32 XYZ,normal,UV,RGBA; parent-source int32 per triangle','xyOverlayPrecisionMetres':1e-6,'maximumEdgeMetres':2,'float32DegenerateRule':'exact CrossY==0 only','triangleCount':len(v),'exactDuplicateTrianglesRemoved':duplicates,'physicalTopCentroidErrorBeforeCorrectionMetres':before,'parentCorrections':corrections,'unresolvedTopCases':unresolved[:12],'maximumPhysicalTopCentroidErrorMetres':float(error.max()),'maximumParentSourceHeightErrorMetres':sourceYError,'maximumParentProjectedDistanceMetres':sourceOutDistance,'maskForestTransitionMetres':3,'maskRoadTransitionMetres':1,'outerBiomeBlendMetres':4,'targets':summary,'binarySha256':H(output),'sourceMapSha256':H(sourceMapPath),'sourcePins':sourcePins,'sourceFreeze80Sha256':H(R/'work/s3-t3-integration/candidate-80-s4-world/source-pins.json'),'allReadSourcesUnchanged':all(H(R/p)==h and freeze[p]==h for p,h in sourcePins.items()),'seconds':time.monotonic()-start}
q=D/'MESH-PLAN-PROOF.json';assert not q.exists();q.write_text(json.dumps(proof,indent=2)+'\n');print(json.dumps({k:v for k,v in proof.items() if k not in ['sourcePins','unresolvedTopCases']},ensure_ascii=False),flush=True)
assert not unresolved and float(error.max())<2e-5 and sourceYError<4e-6 and sourceOutDistance<4e-6 and proof['allReadSourcesUnchanged'],'MESH_PLAN_NOT_ACCEPTED_PROOF_SAVED'
