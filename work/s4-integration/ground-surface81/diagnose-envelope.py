from pathlib import Path
import json,shapely,numpy as np
from shapely import STRtree
S=Path(__file__).parent/'surface-atlas-r2.py';g={'__file__':str(S)};exec(compile(S.read_text().split('rows=[]\nfor x,z')[0],str(S),'exec'),g)
D=Path(__file__).parent;x=json.loads((D/'TOP-ENVELOPE-r2.json').read_text());parts=x['parts'];geoms=np.array([shapely.from_wkb(p['wkb']) for p in parts]);union=shapely.union_all(geoms);missing=shapely.difference(shapely.union_all(g['cp']),union)
print('missing',[(p.area,list(p.bounds)) for p in shapely.get_parts(missing) if p.area>1e-8][:10])
tree=STRtree(geoms);pairs=tree.query(geoms,predicate='intersects');pairs=pairs[:,pairs[0]<pairs[1]];over=shapely.intersection(geoms[pairs[0]],geoms[pairs[1]]);area=shapely.area(over);ix=np.flatnonzero(area>1e-8);print('positive overlap pairs',len(ix))
for k in ix[:5]:
 a,b=(int(z) for z in pairs[:,k]);ci,cj=parts[a]['source'],parts[b]['source'];print('pair',{'visibleParts':[a,b],'sources':[ci,cj],'area':area[k],'bounds':list(over[k].bounds),'refs':[x['sources'][ci],x['sources'][cj]],'planes':[g['cplanes'][ci].tolist(),g['cplanes'][cj].tolist()]})
bad=[]
for k,p in enumerate(parts):
 geom=geoms[k];point=geom.representative_point();q=np.array([point.x,point.y]);cs=g['ct'].query(point,predicate='intersects');ys=g['cplanes'][cs,:2]@q+g['cplanes'][cs,2];own=g['cplanes'][p['source'],:2]@q+g['cplanes'][p['source'],2];delta=float(np.max(ys)-own)
 if delta>2e-7:bad.append({'part':k,'source':p['source'],'area':geom.area,'error':delta})
print('bad area',sum(p['area'] for p in bad),'badCount',len(bad),'badLarge',[p for p in bad if p['area']>1e-10][:8])
(D/'ENVELOPE-DIAGNOSIS.json').write_text(json.dumps({'missingArea':missing.area,'positiveOverlapPairs':len(ix),'badCount':len(bad),'badArea':sum(p['area'] for p in bad),'badLarge':[p for p in bad if p['area']>1e-10]},indent=2)+'\n')
