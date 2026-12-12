from pathlib import Path
import hashlib,json,struct,time
import numpy as np,shapely
D=Path(__file__).parent; p=D/'MESH-PLAN.bin'; data=p.read_bytes(); start=time.monotonic(); offset=0
assert data[:8]==b'DG81MESH'; version,count=struct.unpack_from('<II',data,8);assert(version,count)==(1,4);offset=16;vertices=[];rows=[]
for _ in range(count):
 size,=struct.unpack_from('<I',data,offset);offset+=4;name=data[offset:offset+size].decode();offset+=size;n,=struct.unpack_from('<I',data,offset);offset+=4
 attrs=np.frombuffer(data,dtype='<f4',count=n*3*12,offset=offset).reshape(n,3,12);offset+=n*3*12*4;offset+=n*4
 xyz=attrs[:,:,:3].astype(np.float64);vertices.append(xyz);rows.append({'id':name,'triangles':n})
assert offset==len(data);v=np.concatenate(vertices);poly=shapely.polygons(v[:,:,[0,2]])
# Measure serialized float32 geometry independently. The 0.1mm guard is wider
# than four float32 ULP at z=460m; it neither moves vertices nor edits sources.
footprint=shapely.union_all(poly,grid_size=0.000001);expected=shapely.box(-50,-75,50,460);missing=shapely.difference(expected,footprint);outside=shapely.difference(footprint,expected)
uncoveredBeyondFloatGuard=shapely.difference(expected,shapely.buffer(footprint,.0001));outsideBeyondFloatGuard=shapely.difference(footprint,shapely.buffer(expected,.0001))
parts=list(shapely.get_parts(missing));largest=max(parts,key=lambda x:x.area) if parts else shapely.Polygon()
proof={'status':'INDEPENDENT_SERIALIZED_FLOAT32_FOOTPRINT_NOT_GAME_PASS','binarySha256':hashlib.sha256(data).hexdigest(),'triangles':len(v),'targets':rows,'overlayPrecisionMetres':.000001,'floatBoundaryGuardMetres':.0001,'uncoveredAreaMetresSquared':missing.area,'outsideAreaMetresSquared':outside.area,'areaSumMinusUnionMetresSquared':float(shapely.area(poly).sum()-footprint.area),'largestUncoveredPartAreaMetresSquared':largest.area,'largestUncoveredBounds':list(largest.bounds),'uncoveredAreaBeyondFloatGuard':uncoveredBeyondFloatGuard.area,'outsideAreaBeyondFloatGuard':outsideBeyondFloatGuard.area,'seconds':time.monotonic()-start}
q=D/'FLOAT-FOOTPRINT-PROOF.json';assert not q.exists();q.write_text(json.dumps(proof,indent=2)+'\n');print(json.dumps(proof),flush=True)
assert uncoveredBeyondFloatGuard.is_empty and outsideBeyondFloatGuard.is_empty,'FLOAT_FOOTPRINT_REVIEW_REQUIRED'
