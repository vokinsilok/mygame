from pathlib import Path
import json,hashlib,time
import numpy as np,shapely
S=Path(__file__).parent/'surface-atlas-r2.py';g={'__file__':str(S)};exec(compile(S.read_text().split('rows=[]\nfor x,z')[0],str(S),'exec'),g)
D=Path(__file__).parent;cs=g['cs'];cp=g['cp'];ct=g['ct'];planes=g['cplanes'];H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
# Robust overlay uses a one-micrometre XY precision model. Source meshes/physics
# stay untouched; emitted Y remains the selected original collider plane.
precision=1e-6;cp=shapely.set_precision(cp,precision);ct=shapely.STRtree(cp)
start=time.monotonic();out=[];pieces=[];parents=[];maxHeightError=0.;heightCases=[];tieTolerance=1e-7
# This tolerance only identifies float-source coplanar faces. Geometry is still clipped
# at exact plane equality; it never raises, lowers, or synthesises a support surface.
def above(j,i):
 delta=planes[j]-planes[i];pts=cs[j][:,[0,2]];values=pts@delta[:2]+delta[2]
 values[np.abs(values)<1e-12]=0 # same-plane vertex roundoff, far below float32 precision; no coordinate shift
 if np.max(np.abs(values))<=tieTolerance:return cp[j] if j<i else None
 if np.max(values)<=0:return None
 if np.min(values)>=0:return cp[j]
 result=[];prev=pts[-1];pv=values[-1]
 for curr,cv in zip(pts,values):
  if (pv>=0)!=(cv>=0):result.append(prev+(curr-prev)*(pv/(pv-cv)))
  if cv>=0:result.append(curr)
  prev=curr;pv=cv
 return shapely.Polygon(result) if len(result)>=3 else None
def area_only(value):
 if value.geom_type in ('Polygon','MultiPolygon'):return value
 polygons=[];pending=list(shapely.get_parts(value))
 while pending:
  part=pending.pop()
  if part.geom_type=='Polygon' and part.area>0:polygons.append(part)
  elif part.geom_type in ('MultiPolygon','GeometryCollection'):pending.extend(shapely.get_parts(part))
 return shapely.union_all(polygons,grid_size=precision) if polygons else shapely.Polygon()
for i,poly in enumerate(cp):
 visible=poly
 for j in ct.query(poly,predicate='intersects'):
  j=int(j)
  if j==i:continue
  # Shared edges cannot hide an area and should not produce boolean slivers.
  overlap=shapely.intersection(poly,cp[j],grid_size=precision)
  if shapely.area(overlap)==0:continue
  cut=above(j,i)
  if cut is not None and cut.area>0:visible=area_only(shapely.difference(visible,cut,grid_size=precision))
  if shapely.is_empty(visible):break
 for piece in shapely.get_parts(visible):
  if piece.geom_type!='Polygon' or piece.area==0:continue
  point=piece.representative_point();xy=np.array([point.x,point.y]);ix=ct.query(point,predicate='intersects');ys=planes[ix,:2]@xy+planes[ix,2];own=planes[i,:2]@xy+planes[i,2];maxHeightError=max(maxHeightError,float(np.max(ys)-own))
  if float(np.max(ys)-own)>2e-7:heightCases.append({'source':i,'area':piece.area,'point':xy.tolist(),'error':float(np.max(ys)-own),'higherSource':int(ix[int(np.argmax(ys))])})
  out.append({'source':i,'wkb':shapely.to_wkb(piece,hex=True)});pieces.append(piece);parents.append(i)
 if i%4000==0:print(json.dumps({'processed':i,'sourceTriangles':len(cp),'visiblePieces':len(pieces)}),flush=True)
union=shapely.union_all(pieces,grid_size=precision);areaSum=sum(p.area for p in pieces);expected=shapely.union_all(cp,grid_size=precision);difference=shapely.symmetric_difference(union,expected).area
proof={'scope':'STATIC_GROUND_TOP_ENVELOPE_ONLY_NO_ASSETS_EDITOR_GAME_OR_DB_WRITES','sourceTriangles':len(cp),'visiblePieces':len(pieces),'area':union.area,'areaSum':areaSum,'overlapAreaSumMinusUnion':areaSum-union.area,'coverageDifference':difference,'maximumRepresentativeHeightBelowPhysicalTop':maxHeightError,'coplanarIdentificationToleranceMetres':tieTolerance,'overlayXYPrecisionMetres':precision,'allReadSourceFilesExact':all(g['g']['H'](g['g']['R']/p)==h for p,h in g['g']['readpins'].items()),'sourcePins':g['g']['readpins'],'seconds':time.monotonic()-start}
proof['heightCases']=sorted(heightCases,key=lambda x:x['error'],reverse=True)[:12];proof['missingBounds']=list(shapely.difference(expected,union).bounds)
p=D/'TOP-ENVELOPE-r5.json';assert not p.exists();p.write_text(json.dumps({'sources':g['cRefs'],'parts':out},separators=(',',':'))+'\n');proof['envelopeSha256']=H(p);p=D/'TOP-ENVELOPE-PROOF-r5.json';assert not p.exists();p.write_text(json.dumps(proof,indent=2)+'\n');print(json.dumps({k:v for k,v in proof.items() if k!='sourcePins'}),flush=True)

assert difference<1e-7 and abs(areaSum-union.area)<1e-5 and maxHeightError<2e-7 and proof['allReadSourceFilesExact'],'TOP_ENVELOPE_NOT_ACCEPTED_PROOF_SAVED'
