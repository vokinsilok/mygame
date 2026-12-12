"""Static source coverage and candidate clipped fill; never Editor/game verification."""
from pathlib import Path
import json,hashlib,time
S=Path(__file__).with_name('analyze.py');namespace={'__file__':str(S)};exec(compile(S.read_text().split('start=time.monotonic();result=[]')[0],str(S),'exec'),namespace)
np=namespace['np'];shapely=namespace['shapely'];mesh=namespace['mesh'];input=namespace['input'];scene_objects=namespace['scene_objects'];R=namespace['R'];D=namespace['D'];H=namespace['H'];start=time.monotonic();all_support=[];all_visual=[];all_up=[];by_target=[]
for target in input['targets']:
 support,ids,cy=mesh(target['support']['path']);assert np.all(cy>0);all_support.extend(support);validator=scene_objects(target['visual']['path']);vis=[];up=[]
 for row in target['groundAllowlist']:
  validator(row);t,_,cy=mesh(row['path']);vis.extend(t);up.extend(t[cy>0])
 all_visual.extend(vis);all_up.extend(up);by_target.append((target,support))
footprint=shapely.union_all(shapely.polygons(np.asarray(all_support)[:,:,[0,2]]));visual=shapely.union_all(shapely.polygons(np.asarray(all_visual)[:,:,[0,2]]));upvisual=shapely.union_all(shapely.polygons(np.asarray(all_up)[:,:,[0,2]]));missing=shapely.difference(footprint,visual);up_missing=shapely.difference(footprint,upvisual)
result=[]
for target,support in by_target:
 domain=shapely.union_all(shapely.polygons(support[:,:,[0,2]]));holes=shapely.intersection(domain,missing);covered=shapely.intersection(domain,visual);assert abs(shapely.area(holes)+shapely.area(covered)-shapely.area(domain))<1e-7
 result.append({'id':target['id'],'supportAreaSquareMetres':float(shapely.area(domain)),'missingProjectedGroundAreaSquareMetres':float(shapely.area(holes)),'existingProjectedGroundAreaSquareMetres':float(shapely.area(covered)),'missingBoundaryLengthMetres':float(shapely.length(holes))})
probes=[('owner',41.045536,-13.1289091),('forward5',44.2742695,-9.3111506),('forward10',47.503003,-5.4933921),('forward15',50.7317365,-1.6756336)]
probe_results=[{'name':n,'xz':[x,z],'inMissingProjectedGround':bool(shapely.covers(missing,shapely.Point(x,z))),'inOriginalSupport':bool(shapely.covers(footprint,shapely.Point(x,z)))} for n,x,z in probes]
assert abs(shapely.area(footprint)-96*96)<1e-7
p=D/'MISSING-COVERAGE.geojson';assert not p.exists();p.write_text(shapely.to_geojson(missing))
report={'scope':'STATIC_SERIALIZED_SOURCE_ONLY_NOT_EDITOR_NOT_GAME_PASS','allOriginalSupportTriangles':len(all_support),'supportAreaSquareMetres':float(shapely.area(footprint)),'missingAreaSquareMetres':float(shapely.area(missing)),'allFacesVersusUpFacesMissingDifferenceArea':float(shapely.area(shapely.symmetric_difference(missing,up_missing))),'sourceFilesUnchanged':all(H(R/p)==h for p,h in namespace['readpins'].items()),'targets':result,'probes':probe_results,'missingGeometrySha256':H(p),'shapelyVersion':shapely.__version__,'geosVersion':shapely.geos_version_string,'supportsConstrainedTriangulation':hasattr(shapely,'constrained_delaunay_triangles'),'seconds':time.monotonic()-start};assert report['sourceFilesUnchanged'];out=D/'COVERAGE.json';assert not out.exists();out.write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(report),flush=True)
