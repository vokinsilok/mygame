"""Prepare clipped support geometry and measured seam proposal. Does not import or apply assets."""
from pathlib import Path
import json,hashlib,time,re
S=Path(__file__).with_name('analyze.py');g={'__file__':str(S)};exec(compile(S.read_text().split('start=time.monotonic();result=[]')[0],str(S),'exec'),g)
np=g['np'];shapely=g['shapely'];mesh=g['mesh'];planes=g['planes'];input=g['input'];R=g['R'];D=g['D'];H=g['H'];start=time.monotonic()
missing=shapely.from_geojson((D/'MISSING-COVERAGE.geojson').read_text());support_all=[];support_ref=[];visual_all=[];visual_ref=[];targets=[];attrs={}
def attributes(path):
 if path in attrs:return attrs[path]
 s=g['text'](g['disk'](path));n=int(g['scalar'](s,'m_VertexCount'));raw=bytes.fromhex(g['scalar'](s,'_typelessdata'));stride=len(raw)//n;assert stride*n==len(raw)
 channels=re.findall(r'- stream: (\d+)\n\s+offset: (\d+)\n\s+format: (\d+)\n\s+dimension: (\d+)',s)
 def channel(i,dim):
  stream,offset,fmt,size=map(int,channels[i]);assert stream==0 and fmt==0 and size==dim
  return np.ndarray((n,dim),dtype='<f4',buffer=raw,offset=offset,strides=(stride,4)).astype(np.float64)
 v=channel(0,3);norm=channel(1,3);uv=channel(4,2);ib=bytes.fromhex(g['scalar'](s,'m_IndexBuffer'));ix=np.frombuffer(ib,dtype='<u2' if g['scalar'](s,'m_IndexFormat')=='0' else '<u4').reshape(-1,3);attrs[path]=(v,norm,uv,ix);return attrs[path]
def bary(t,p):
 a=t[0];u=t[1]-a;v=t[2]-a;d=u[0]*v[2]-v[0]*u[2];q=p-a[[0,2]];b=(q[0]*v[2]-v[0]*q[1])/d;c=(u[0]*q[1]-q[0]*u[2])/d;w=np.array([1-b-c,b,c]);assert w.min()>-1e-7 and w.max()<1+1e-7;w=np.maximum(w,0);return w/w.sum()
for target in input['targets']:
 t,idx,cy=mesh(target['support']['path']);assert np.all(cy>0);support_all.extend(t);support_ref.extend({'target':target['id'],'mesh':target['support']['path'],'triangle':int(i)} for i in idx)
 fill={'positions':[],'normals':[],'uv0':[],'triangles':[],'sourceTriangleAndBarycentric':[]};v,norm,uv,ix=attributes(target['support']['path'])
 for tri,source_id in zip(t,idx):
  region=shapely.intersection(shapely.Polygon(tri[:,[0,2]]),missing)
  if region.is_empty or region.area<1e-10:continue
  triangulated=shapely.constrained_delaunay_triangles(region)
  parts=list(shapely.get_parts(triangulated));area=0
  for part in parts:
   if part.is_empty or part.area<1e-10:continue
   xy=np.asarray(part.exterior.coords)[:3];weights=[bary(tri,p) for p in xy];positions=np.array([w@v[ix[source_id]] for w in weights]);cross=np.cross(positions[1]-positions[0],positions[2]-positions[0])[1]
   if cross<0:weights[1],weights[2]=weights[2],weights[1];positions[[1,2]]=positions[[2,1]]
   assert abs(cross)>1e-10;offset=len(fill['positions'])
   for w,pos in zip(weights,positions):
    n=w@norm[ix[source_id]];assert np.linalg.norm(n)>1e-8;n=n/np.linalg.norm(n)
    fill['positions'].append(pos.astype(np.float32).tolist());fill['normals'].append(n.astype(np.float32).tolist());fill['uv0'].append((w@uv[ix[source_id]]).astype(np.float32).tolist());fill['sourceTriangleAndBarycentric'].append([int(source_id),*w.tolist()])
   fill['triangles'].extend([offset,offset+1,offset+2]);area+=part.area
  assert abs(area-region.area)<1e-7
 expected=shapely.intersection(shapely.union_all(shapely.polygons(t[:,:,[0,2]])),missing);outxy=np.array(fill['positions'])[:,[0,2]];outpoly=shapely.union_all(shapely.polygons(outxy[np.array(fill['triangles']).reshape(-1,3)]));error=shapely.area(shapely.symmetric_difference(expected,outpoly));leak=shapely.area(shapely.difference(outpoly,missing))
 targets.append({'id':target['id'],'sourceSupportMesh':target['support'],'fill':fill,'seam':{'positions':[],'triangles':[],'sourceEndpointPairs':[]},'metrics':{'triangles':len(fill['triangles'])//3,'vertices':len(fill['positions']),'expectedArea':expected.area,'float32ProjectedArea':outpoly.area,'float32AreaSymmetricDifference':float(error),'float32LeakArea':float(leak)}})
 for row in target['groundAllowlist']:
  tv,ids,cy=mesh(row['path']);visual_all.extend(tv[cy>0]);visual_ref.extend({'mesh':row['path'],'goFileId':int(row['goFileId']),'triangle':int(i)} for i in ids[cy>0])
support=np.array(support_all);visual=np.array(visual_all);sp=planes(support);vp=planes(visual);sg=shapely.polygons(support[:,:,[0,2]]);vg=shapely.polygons(visual[:,:,[0,2]]);st=shapely.STRtree(sg);vt=shapely.STRtree(vg);by_id={t['id']:t for t in targets};unresolved=[];seam_segments=0;max_gap=0.;area3d=0.
def candidates(tree,geoms,p,tol):
 ids=tree.query(shapely.box(p[0]-tol,p[1]-tol,p[0]+tol,p[1]+tol));pt=shapely.Point(p)
 return [int(i) for i in ids if shapely.distance(geoms[i],pt)<=tol]
def height(plane,p):return float(plane[0]*p[0]+plane[1]*p[1]+plane[2])
def components(p):
 if p.geom_type=='Polygon':yield p
 elif hasattr(p,'geoms'):
  for x in p.geoms:yield from components(x)
for poly in components(shapely.orient_polygons(missing,exterior_cw=False)):
 for ring in [poly.exterior,*poly.interiors]:
  points=np.asarray(ring.coords)
  for a,b in zip(points[:-1],points[1:]):
   delta=b-a;length2=float(delta@delta)
   if length2<1e-18:continue
   line=shapely.LineString([a,b]);cuts=[0.,1.]
   for tree,geoms in [(st,sg),(vt,vg)]:
    for i in tree.query(line,predicate='intersects'):
     inter=shapely.intersection(line,geoms[i]);xy=shapely.get_coordinates(inter)
     for p in xy:cuts.append(float(np.clip((p-a)@delta/length2,0,1)))
   cuts=sorted(set(round(v,13) for v in cuts));tol=float(64*np.spacing(max(abs(a).max(),abs(b).max(),1.)))
   for left,right in zip(cuts[:-1],cuts[1:]):
    if right-left<1e-12:continue
    mid=a+delta*((left+right)/2);ss=candidates(st,sg,mid,tol);vv=candidates(vt,vg,mid,tol)
    if not ss or not vv:
     unresolved.append({'a':(a+delta*left).tolist(),'b':(a+delta*right).tolist(),'supportCandidates':len(ss),'visualCandidates':len(vv)});continue
    # Split at every change of the upper existing visual plane and at support/visual equality.
    extra=[left,right];sid=max(ss,key=lambda i:height(sp[i],mid))
    for q,i in enumerate(vv):
     for j in vv[q+1:]:
      diff=vp[i]-vp[j];den=float(diff[:2]@delta)
      if abs(den)>1e-14:
       root=-float(diff[:2]@a+diff[2])/den
       if left<root<right:extra.append(root)
     diff=vp[i]-sp[sid];den=float(diff[:2]@delta)
     if abs(den)>1e-14:
      root=-float(diff[:2]@a+diff[2])/den
      if left<root<right:extra.append(root)
    extra=sorted(set(round(v,13) for v in extra))
    for l,r in zip(extra[:-1],extra[1:]):
     if r-l<1e-12:continue
     pm=a+delta*((l+r)/2);vid=max(vv,key=lambda i:height(vp[i],pm));p0=a+delta*l;p1=a+delta*r;sy=[height(sp[sid],p) for p in [p0,p1]];vy=[height(vp[vid],p) for p in [p0,p1]];gap=max(abs(vy[0]-sy[0]),abs(vy[1]-sy[1]));max_gap=max(max_gap,gap)
     if gap<=1e-5:continue
     pos=np.array([[p0[0],sy[0],p0[1]],[p1[0],sy[1],p1[1]],[p1[0],vy[1],p1[1]],[p0[0],vy[0],p0[1]]]);ar=.5*(np.linalg.norm(np.cross(pos[1]-pos[0],pos[2]-pos[0]))+np.linalg.norm(np.cross(pos[2]-pos[0],pos[3]-pos[0])))
     if ar<1e-10:continue
     seam=by_id[support_ref[sid]['target']]['seam'];offset=len(seam['positions']);seam['positions'].extend(pos.astype(np.float32).tolist());seam['triangles'].extend([offset,offset+1,offset+2,offset,offset+2,offset+3]);seam['sourceEndpointPairs'].append({'support':support_ref[sid],'oldVisual':visual_ref[vid],'supportBarycentric':[bary(support[sid],p).tolist() for p in [p0,p1]],'oldVisualBarycentric':[bary(visual[vid],p).tolist() for p in [p0,p1]],'maxMeasuredGap':gap});seam_segments+=1;area3d+=ar
plan={'schema':'devgame-ground78-clipped-geometry-proposal-v1','status':'SOURCE_PROPOSAL_NOT_IMPORTED_NOT_EDITOR_OR_GAME_PASS','inputSha256':H(g['IP']),'overlapSourceReportSha256':H(D/'OVERLAP.json'),'missingCoverageSha256':H(D/'MISSING-COVERAGE.geojson'),'sourceSupportPositionsAndUVInterpolated':True,'existingRenderersUnchanged':True,'seamGeometryIsMeasuredBoundaryConnectionNotOffsetOrPlane':True,'seamWindingFacesLowerSurfaceAfterOrientedMissingBoundary':True,'seamMaterialAndGameAppearanceStillRequireReview':True,'unresolvedBoundarySegments':unresolved,'seamSegments':seam_segments,'maxMeasuredSeamHeight':max_gap,'seamSurfaceAreaSquareMetres':area3d,'targets':targets,'seconds':time.monotonic()-start};out=D/'FILL-PLAN-ORIENTED.json';assert not out.exists();out.write_text(json.dumps(plan,separators=(',',':'))+'\n');print(json.dumps({'plan':str(out),'sha256':H(out),'bytes':out.stat().st_size,'seamSegments':seam_segments,'maxMeasuredSeamHeight':max_gap,'unresolvedBoundarySegments':len(unresolved),'seconds':plan['seconds'],'targets':[{'id':t['id'],**t['metrics'],'seamTriangles':len(t['seam']['triangles'])//3} for t in targets]}),flush=True)
