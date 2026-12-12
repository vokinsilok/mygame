"""Independent serialized mesh/provenance and float geometry checks, not Unity."""
from pathlib import Path
import hashlib,json,re,time,argparse
import numpy as np
import shapely

D=Path(__file__).parent
S=D.parent/'ground-static-20261209'
script=S/'analyze.py'; g={'__file__':str(script)}
exec(compile(script.read_text().split('start=time.monotonic();result=[]')[0],str(script),'exec'),g)
H=g['H']; input=g['input']; missing=shapely.from_geojson((S/'MISSING-COVERAGE.geojson').read_text())
args=argparse.ArgumentParser();args.add_argument('--stable-origins',action='store_true');args=args.parse_args()
planPath=S/('FILL-PLAN-STABLE-ORIGINS.json' if args.stable_origins else 'FILL-PLAN-ORIENTED.json');plan=json.loads(planPath.read_text());assert H(planPath)==('32f3010b93d89ce28872fd542da708fb58225e57556776b8215167d8e5601f42' if args.stable_origins else 'd04f5ce8eadaee12f4d17581582f5f957064379b4a146999881ea82856e97b28')
start=time.monotonic(); rows=[]; cache={}
def arrays(path):
    if path in cache:return cache[path]
    text=g['text'](g['disk'](path));n=int(g['scalar'](text,'m_VertexCount'));raw=bytes.fromhex(g['scalar'](text,'_typelessdata'));stride=len(raw)//n
    channels=re.findall(r'- stream: (\d+)\n\s+offset: (\d+)\n\s+format: (\d+)\n\s+dimension: (\d+)',text)
    attrs=[]
    for channel,dim in [(0,3),(1,3),(4,2)]:
        stream,offset,fmt,size=map(int,channels[channel]);assert (stream,fmt,size)==(0,0,dim)
        attrs.append(np.ndarray((n,dim),dtype='<f4',buffer=raw,offset=offset,strides=(stride,4)).astype(np.float64))
    ib=bytes.fromhex(g['scalar'](text,'m_IndexBuffer'));ix=np.frombuffer(ib,dtype='<u2' if g['scalar'](text,'m_IndexFormat')=='0' else '<u4').reshape(-1,3)
    cache[path]=(*attrs,ix);return cache[path]
def barycentric(weights):
    w=np.array(weights,dtype=np.float64)
    assert np.isfinite(w).all() and w.min()>-1e-7 and w.max()<1+1e-7 and np.all(abs(w.sum(axis=-1)-1)<1e-8)
    return w
for target,p in zip(input['targets'],plan['targets']):
    assert target['id']==p['id'] and p['sourceSupportMesh']==target['support']
    sv,sn,su,si=arrays(target['support']['path']);f=p['fill'];fv=np.array(f['positions']);fi=np.array(f['triangles']).reshape(-1,3);proof=np.array(f['sourceTriangleAndBarycentric']);tri=proof[:,0].astype(int);w=barycentric(proof[:,1:]);assert (proof[:,0]==tri).all()
    lifted=np.einsum('ij,ijk->ik',w,sv[si[tri]]);liftError=float(abs(fv-lifted).max());assert liftError<4e-6
    normal=np.einsum('ij,ijk->ik',w,sn[si[tri]]);normal/=np.linalg.norm(normal,axis=1)[:,None]
    assert abs(np.array(f['normals'])-normal).max()<1e-7
    expectedUV=np.einsum('ij,ijk->ik',w,su[si[tri]])
    assert np.array_equal(np.array(f['uv0'],dtype=np.float32),expectedUV.astype(np.float32))
    assert np.array_equal(fi.reshape(-1),np.arange(len(fv)))
    cross=np.cross(fv[fi[:,1]]-fv[fi[:,0]],fv[fi[:,2]]-fv[fi[:,0]]);assert (cross[:,1]>0).all()
    if args.stable_origins:
        fp=fv.astype(np.float32);assert (np.cross(fp[fi[:,1]]-fp[fi[:,0]],fp[fi[:,2]]-fp[fi[:,0]])[:,1]>0).all()
    coverage=shapely.union_all(shapely.polygons(fv[fi][:,:,[0,2]]));support=shapely.union_all(shapely.polygons(sv[si][:,:,[0,2]]));expected=shapely.intersection(support,missing)
    err=float(shapely.area(shapely.symmetric_difference(coverage,expected)));assert err<1e-8
    seam=p['seam'];sp=np.array(seam['positions']);sx=np.array(seam['triangles']).reshape(-1,3);maxEndpointError=0.;allRefs={(r['path'],r['goFileId']) for t in input['targets'] for r in t['groundAllowlist']}
    for index,pair in enumerate(seam['sourceEndpointPairs']):
        sr=pair['support'];vr=pair['oldVisual'];assert sr['target']==target['id'] and sr['mesh']==target['support']['path'] and (vr['mesh'],vr['goFileId']) in allRefs
        vv,vn,vu,vi=arrays(vr['mesh']);sweights=barycentric(pair['supportBarycentric']);vweights=barycentric(pair['oldVisualBarycentric'])
        a=sweights@sv[si[sr['triangle']]];b=vweights@vv[vi[vr['triangle']]];out=sp[index*4:index*4+4]
        error=max(float(abs(out[:2]-a).max()),float(abs(out[[3,2]]-b).max()));assert error<4e-6;maxEndpointError=max(maxEndpointError,error)
        assert np.array_equal(out[:2,[0,2]],out[[3,2]][:,[0,2]])
        assert abs(float(np.max(abs(a[:,1]-b[:,1])))-pair['maxMeasuredGap'])<1e-7
        assert np.array_equal(sx[index*2:index*2+2],np.array([[0,1,2],[0,2,3]])+index*4)
    # Match the C# float operations for the exact zero-area omission rule.
    sf=sp.astype(np.float32);sc=np.cross(sf[sx[:,1]]-sf[sx[:,0]],sf[sx[:,2]]-sf[sx[:,0]]);sq=np.sum(sc*sc,axis=1,dtype=np.float32);zero=sq==0
    assert np.isfinite(sc).all() and np.all(sc[:,1]==0)
    remaining=sc[~zero]/np.sqrt(sq[~zero])[:,None];assert np.isfinite(remaining).all() and np.max(abs(np.linalg.norm(remaining,axis=1)-1))<2e-7
    rows.append({'id':target['id'],'fillTriangles':len(fi),'fillVertices':len(fv),'float32CoverageDifferenceSquareMetres':err,'maximumSupportPositionErrorMetres':liftError,'maximumSeamEndpointErrorMetres':maxEndpointError,'rawSeamTriangles':len(sx),'exactZeroAreaSeamTrianglesOmitted':int(zero.sum()),'retainedSeamTriangles':int((~zero).sum()),'expectedCombinedVertices':len(fv)+int((~zero).sum())*3,'expectedCombinedTriangles':len(fi)+int((~zero).sum())})
assert all(g['H'](g['R']/p)==h for p,h in g['readpins'].items())
out=D/('PLAN-VALIDATION-STABLE-ORIGINS.json' if args.stable_origins else 'PLAN-VALIDATION.json');assert not out.exists()
doc={'scope':'STATIC_SERIALIZED_SOURCE_ONLY_NO_UNITY_NO_RENDER_NO_GAME_PASS','planSha256':H(planPath),'inputSha256':H(g['IP']),'allReadSourceFilesUnchanged':True,'targets':rows,'seamMaterial':input['material'],'seamShader':input['shader'],'seamShaderUsesWorldXZ':True,'verticalTextureStretchAndGameAppearanceRequireActualInspection':True,'seconds':time.monotonic()-start}
out.write_text(json.dumps(doc,indent=2)+'\n');print(json.dumps(doc))
