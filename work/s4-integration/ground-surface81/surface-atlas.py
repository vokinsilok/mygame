from pathlib import Path
import hashlib,json,re,time
import numpy as np,shapely
from shapely import STRtree
R=Path('/Users/vokinsilok/DevGame');P=R/'apps/unity/DevGame';D=Path(__file__).parent
S=R/'work/s4-integration/ground-static-20261209/analyze.py';g={'__file__':str(S)};prefix=S.read_text().split('start=time.monotonic();result=[]')[0];prefix=prefix.replace('check(input)\n','input["main"]["sha256"]="34070b824a244e4b415ca3190072e8b3b11c3797436a2bbe8cea266521c55ba0";check(input)\n');exec(compile(prefix,str(S),'exec'),g)
I=g['input'];meta={};H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
for t in I['targets']:
 folder=P/Path(t['support']['path']).parent
 for p in folder.glob('*.asset.meta'):
  guid=re.search(r'^guid: ([0-9a-f]{32})$',p.read_text(),re.M).group(1);meta[guid]=str(p.with_suffix('').relative_to(P))
C=json.loads((D/'COLLISION-GROUND-r2.json').read_text());ci=[];vi=[];cRefs=[];vRefs=[]
for row in C['rows']:
 assert row['enabled']=='1' and row['trigger']=='0';path=meta[row['meshGuid']];t,ids,cross=g['mesh'](path);normal=np.cross(t[:,1]-t[:,0],t[:,2]-t[:,0]);up=cross/np.linalg.norm(normal,axis=1)>.7;ci.extend(t[up]);cRefs.extend({'path':path,'triangle':int(n),'name':row['name']} for n in ids[up])
for tile in I['targets']:
 for row in tile['groundAllowlist']:
  t,ids,cross=g['mesh'](row['path']);up=cross>1e-8;vi.extend(t[up]);vRefs.extend({'path':row['path'],'triangle':int(n),'name':row['sceneObjectName']} for n in ids[up])
cs=np.array(ci);vs=np.array(vi);cp=shapely.polygons(cs[:,:,[0,2]]);vp=shapely.polygons(vs[:,:,[0,2]]);ct=STRtree(cp);vt=STRtree(vp);cplanes=g['planes'](cs);vplanes=g['planes'](vs)
rows=[]
for x,z in [(41.045536,-13.1289091),(32.47469,-24.3770313),(41.4319,-12.738183),(40,35),(0,100),(-40,-30),(45,440),(0,460)]:
 point=shapely.Point(x,z);a=ct.query(point,predicate='intersects');b=vt.query(point,predicate='intersects');cy=cplanes[a,:2]@np.array([x,z])+cplanes[a,2];vy=vplanes[b,:2]@np.array([x,z])+vplanes[b,2];j=int(np.argmax(cy)) if len(cy) else None;k=int(np.argmax(vy)) if len(vy) else None
 rows.append({'xz':[x,z],'physicsGroundY':float(cy[j]) if j is not None else None,'oldVisualGroundY':float(vy[k]) if k is not None else None,'difference':float(cy[j]-vy[k]) if j is not None and k is not None else None,'physicsSource':cRefs[int(a[j])] if j is not None else None,'visualSource':vRefs[int(b[k])] if k is not None else None})
cu=shapely.union_all(cp);vu=shapely.union_all(vp);rect=shapely.box(-50,-75,50,460);out={'scope':'STATIC_SERIALIZED_WORLD_GROUND_NOT_NEW_EDITOR_OR_GAME','physicalUpTriangles':len(cs),'oldVisualUpTriangles':len(vs),'physicalProjectedArea':float(cu.area),'visualProjectedArea':float(vu.area),'physicalCoverageMissingFromLegacyRect':float(shapely.difference(rect,cu).area),'oldVisualCoverageMissingFromPhysics':float(shapely.difference(cu,vu).area),'samples':rows,'sourcePins':g['readpins'],'baseInputsSha256':H(g['IP']),'mainAtReviewedApplied78Sha256':I['main']['sha256']}
p=D/'SURFACE-ATLAS.json';assert not p.exists();p.write_text(json.dumps(out,ensure_ascii=False,indent=2)+'\n');print(json.dumps({k:v for k,v in out.items() if k not in ['sourcePins','samples']},ensure_ascii=False));print(json.dumps([{'xz':r['xz'],'physical':r['physicsGroundY'],'visual':r['oldVisualGroundY'],'delta':r['difference']} for r in rows],ensure_ascii=False))
