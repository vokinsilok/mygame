"""Одноразовая локальная сверка конкретных AK74M GLB и vendor FBX, без импорта."""
import array, hashlib, io, itertools, json, math, struct, sys, zlib
from pathlib import Path
from PIL import Image
ROOT=Path(__file__).resolve().parents[3]
BASE=ROOT/'assets-source/meshy/ak74m/v1'
OUT=Path(__file__).resolve().parent

def sha(p):
    with p.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()

vendor=json.loads((BASE/'VENDOR-FBX.json').read_text())
ready=json.loads((BASE/'READY.json').read_text())
refs=[BASE/'VENDOR-FBX.json',BASE/'READY.json',BASE/'raw/ak74m-original.glb',BASE/vendor['archive']['path']]+[BASE/x['path'] for x in vendor['files']]
hashes={str(p.relative_to(ROOT)):sha(p) for p in refs}
for x in vendor['files']+[vendor['archive']]:assert sha(BASE/x['path'])==x['sha256']
assert sha(BASE/'raw/ak74m-original.glb')=='92bde7b59add21058ee1e060efd16facb56e2cba1ae2a4c7378df309435c3042'
fbx_path=next(BASE/x['path'] for x in vendor['files'] if x['path'].endswith('.fbx'))
raw=fbx_path.read_bytes(); assert raw[:23]==b'Kaydara FBX Binary  \x00\x1a\x00'
version=struct.unpack_from('<I',raw,23)[0]; wide=version>=7500
# Разбираются только примитивы binary FBX; compressed arrays читаются zlib.
def prop(pos):
    kind=chr(raw[pos]);pos+=1
    scalar={'Y':'h','C':'?','I':'i','F':'f','D':'d','L':'q'}
    if kind in scalar:
        fmt='<'+scalar[kind];return struct.unpack_from(fmt,raw,pos)[0],pos+struct.calcsize(fmt)
    if kind in ('S','R'):
        n=struct.unpack_from('<I',raw,pos)[0];pos+=4
        if kind=='S':value=raw[pos:pos+n].decode('utf-8',errors='replace')
        else:value={'rawBytes':n}
        return value,pos+n
    if kind in 'fdlibc':
        n,encoding,length=struct.unpack_from('<III',raw,pos);pos+=12
        payload=memoryview(raw)[pos:pos+length]
        if encoding==1:payload=zlib.decompress(payload)
        elif encoding!=0:raise ValueError('Unsupported FBX array encoding')
        code={'f':'f','d':'d','l':'q','i':'i','b':'B','c':'b'}[kind]
        value=array.array(code);value.frombytes(payload)
        if sys.byteorder!='little':value.byteswap()
        assert len(value)==n
        return value,pos+length
    raise ValueError('Unknown property '+kind)

def nodes(pos,end):
    rows=[]; header=25 if wide else 13
    while pos+header<=end:
        stop,count,length=struct.unpack_from('<QQQ' if wide else '<III',raw,pos)
        name_len=raw[pos+header-1]
        if stop==0:break
        name=raw[pos+header:pos+header+name_len].decode('utf-8');cursor=pos+header+name_len
        values=[]
        for _ in range(count):
            value,cursor=prop(cursor);values.append(value)
        assert cursor==pos+header+name_len+length and cursor<=stop<=len(raw)
        children=nodes(cursor,stop) if cursor<stop-header else []
        rows.append((name,values,children));pos=stop
    return rows

tree=nodes(27,len(raw))
def child(rows,name):return next(x for x in rows if x[0]==name)
def properties(node):
    block=next((x for x in node[2] if x[0]=='Properties70'),None)
    return {x[1][0]:x[1][4:] for x in block[2] if x[0]=='P'} if block else {}
objects=child(tree,'Objects')[2]
geometry=[x for x in objects if x[0]=='Geometry' and x[1][-1]=='Mesh']
settings=properties(child(tree,'GlobalSettings'))
models=[{'name':x[1][1].split('\x00')[0],'transforms':{k:v for k,v in properties(x).items() if k in ('Lcl Translation','Lcl Rotation','Lcl Scaling','GeometricTranslation','GeometricRotation','GeometricScaling')}} for x in objects if x[0]=='Model']
assert len(geometry)==1
geo=geometry[0][2]
vertices=child(geo,'Vertices')[1][0];poly=child(geo,'PolygonVertexIndex')[1][0]
fbx_indices=array.array('I',(-x-1 if x<0 else x for x in poly))
polygon_sizes=[];last=0
for index,value in enumerate(poly):
    if value<0:polygon_sizes.append(index-last+1);last=index+1
assert last==len(poly)
layers={}
for kind in ('LayerElementUV','LayerElementNormal'):
    row=next((x for x in geo if x[0]==kind),None)
    if row:layers[kind]={x[0]:x[1][0] for x in row[2] if x[1]}

glb=(BASE/'raw/ak74m-original.glb').read_bytes();assert struct.unpack_from('<4sII',glb)==(b'glTF',2,len(glb))
pos=12;document=None;binary=None
while pos<len(glb):
    n,kind=struct.unpack_from('<II',glb,pos);pos+=8
    if kind==0x4e4f534a:document=json.loads(glb[pos:pos+n])
    if kind==0x004e4942:binary=memoryview(glb)[pos:pos+n]
    pos+=n
assert len(document['meshes'])==1 and len(document['meshes'][0]['primitives'])==1
primitive=document['meshes'][0]['primitives'][0]
def accessor(index):
    spec=document['accessors'][index];view=document['bufferViews'][spec['bufferView']]
    code={5126:'f',5125:'I',5123:'H',5121:'B'}[spec['componentType']]
    components={'SCALAR':1,'VEC2':2,'VEC3':3}[spec['type']];a=array.array(code)
    start=view.get('byteOffset',0)+spec.get('byteOffset',0);size=a.itemsize*components
    assert view.get('byteStride',size)==size and not spec.get('normalized')
    a.frombytes(binary[start:start+spec['count']*size]);return a
positions=accessor(primitive['attributes']['POSITION']);indices=accessor(primitive['indices'])
uv=accessor(primitive['attributes']['TEXCOORD_0']);normals=accessor(primitive['attributes']['NORMAL'])
def bounds(v):return {'min':[min(v[i::3]) for i in range(3)],'max':[max(v[i::3]) for i in range(3)]}
def descriptor(v,components=1):return {'values':len(v),'elements':len(v)//components,'type':v.typecode}
# Сначала прямая идентичность массивов; только 48 перестановок осей/знаков
# и три обычных unit scale рассматриваются на малой выборке при различии.
position_match={'sameVertexCount':len(vertices)==len(positions),'mapping':None}
if len(vertices)==len(positions):
    candidate=None
    samples=range(min(len(positions)//3,20))
    for permutation in itertools.permutations(range(3)):
        for signs in itertools.product((1,-1),repeat=3):
            for scale in (1,.01,100):
                if all(abs(vertices[3*i+permutation[k]]*signs[k]*scale-positions[3*i+k])<=2e-6 for i in samples for k in range(3)):
                    candidate=(permutation,signs,scale);break
            if candidate:break
        if candidate:break
    if candidate:
        permutation,signs,scale=candidate
        error=max(abs(vertices[3*i+permutation[k]]*signs[k]*scale-positions[3*i+k]) for i in range(len(positions)//3) for k in range(3))
        position_match.update({'mapping':{'fbxAxesToGlb':list(permutation),'signs':list(signs),'uniformScale':scale},'maxAbsoluteError':error,'allVerticesMatchWithin2eMinus6':error<=2e-6})
index_match={'sameCornerCount':len(fbx_indices)==len(indices),'allPolygonsTriangles':all(n==3 for n in polygon_sizes)}
if index_match['sameCornerCount'] and index_match['allPolygonsTriangles']:
    index_match['exactIndexOrder']=fbx_indices==indices
    index_match['sameTriangleVertexSetPerFace']=all(sorted(fbx_indices[i:i+3])==sorted(indices[i:i+3]) for i in range(0,len(indices),3))
layer_summary={};layer_matches={}
for kind,components,data_name,index_name,glb_values in [('LayerElementUV',2,'UV','UVIndex',uv),('LayerElementNormal',3,'Normals','NormalsIndex',normals)]:
    layer=layers.get(kind,{})
    data=layer.get(data_name);index=layer.get(index_name)
    layer_summary[kind]={'mapping':layer.get('MappingInformationType'),'reference':layer.get('ReferenceInformationType'),'data':descriptor(data,components) if data is not None else None,'indices':descriptor(index) if index is not None else None}
    if data is None:continue
    # Быстрая точная сверка Direct arrays, если это тот же vertex-order.
    if len(data)==len(glb_values):
        direct=max(abs(a-b) for a,b in zip(data,glb_values))
        layer_matches[kind]={'directArrayMaxError':direct}
        if components==2:
            flipped=max(abs((1-data[i] if i%2 else data[i])-glb_values[i]) for i in range(len(data)))
            layer_matches[kind]['flippedVArrayMaxError']=flipped
        elif position_match['mapping']:
            m=position_match['mapping'];p=m['fbxAxesToGlb'];s=m['signs']
            layer_matches[kind]['axisMappedArrayMaxError']=max(abs(data[i+p[k]]*s[k]-glb_values[i+k]) for i in range(0,len(data),3) for k in range(3))

# Прямая corner-сверка: одна очевидная координатная смена из Model Rx=-90,
# LclScale=100 и UnitScaleFactor=1 cm. Поиск геометрического matching не строится.
corner={'count':len(indices),'positionMaxError':None,'uvDirectMaxError':None,'uvFlippedVMaxError':None,'normalMaxError':None}
if len(fbx_indices)==len(indices):
    pe=ud=uf=ne=0.0
    uv_layer=layers['LayerElementUV'];uv_data=uv_layer['UV'];uv_index=uv_layer['UVIndex']
    normal_layer=layers['LayerElementNormal'];normal_data=normal_layer['Normals'];normal_index=normal_layer['NormalsIndex']
    assert uv_layer['MappingInformationType']==normal_layer['MappingInformationType']=='ByPolygonVertex'
    assert uv_layer['ReferenceInformationType']==normal_layer['ReferenceInformationType']=='IndexToDirect'
    assert len(uv_index)==len(normal_index)==len(indices)
    for c,(fi,gi) in enumerate(zip(fbx_indices,indices)):
        a,b=fi*3,gi*3
        pe=max(pe,abs(vertices[a]-positions[b]),abs(vertices[a+2]-positions[b+1]),abs(-vertices[a+1]-positions[b+2]))
        ui,gu=uv_index[c]*2,gi*2
        ud=max(ud,abs(uv_data[ui]-uv[gu]),abs(uv_data[ui+1]-uv[gu+1]))
        uf=max(uf,abs(uv_data[ui]-uv[gu]),abs(1-uv_data[ui+1]-uv[gu+1]))
        ni=normal_index[c]*3
        ne=max(ne,abs(normal_data[ni]-normals[b]),abs(normal_data[ni+2]-normals[b+1]),abs(-normal_data[ni+1]-normals[b+2]))
    corner.update({'positionMaxError':pe,'uvDirectMaxError':ud,'uvFlippedVMaxError':uf,'normalMaxError':ne,'samePositionEveryCorner':pe==0,'uvMatchesWithin2eMinus6':min(ud,uf)<=2e-6,'normalMatchesWithin2eMinus6':ne<=2e-6,'fbxToGlbAxes':[0,2,1],'fbxToGlbSigns':[1,1,-1],'fbxModelScaleTimesUnitMeters':1.0})

def topology(index,vertex_count):
    parent=array.array('I',range(vertex_count));rank=bytearray(vertex_count);edge_count={}
    def find(a):
        while parent[a]!=a:
            parent[a]=parent[parent[a]];a=parent[a]
        return a
    for off in range(0,len(index),3):
        a,b,c=index[off:off+3]
        for x,y in ((a,b),(b,c),(c,a)):
            lo,hi=(x,y) if x<y else (y,x);key=(lo<<32)|hi
            edge_count[key]=edge_count.get(key,0)+1
            x,y=find(x),find(y)
            if x!=y:
                if rank[x]<rank[y]:x,y=y,x
                parent[y]=x
                if rank[x]==rank[y]:rank[x]+=1
    sizes={}
    for i in range(vertex_count):
        root=find(i);sizes[root]=sizes.get(root,0)+1
    return {'vertices':vertex_count,'edges':len(edge_count),'triangles':len(index)//3,'connectedComponents':len(sizes),'largestComponentVertices':sorted(sizes.values(),reverse=True)[:5],'boundaryEdges':sum(n==1 for n in edge_count.values()),'nonManifoldEdgesMoreThanTwoFaces':sum(n>2 for n in edge_count.values())}
topologies={'glbIndexTopology':topology(indices,len(positions)//3),'fbxControlVertexTopology':topology(fbx_indices,len(vertices)//3),'glbUniqueExactPositions':len({struct.pack('<fff',*positions[i:i+3]) for i in range(0,len(positions),3)})}
textures=[]
for i,image in enumerate(document.get('images',[])):
    view=document['bufferViews'][image['bufferView']];data=binary[view.get('byteOffset',0):view.get('byteOffset',0)+view['byteLength']]
    with Image.open(io.BytesIO(data)) as picture:size=list(picture.size);mode=picture.mode
    textures.append({'kind':'glb-embedded','imageIndex':i,'mime':image.get('mimeType'),'sha256':hashlib.sha256(data).hexdigest(),'bytes':len(data),'size':size,'mode':mode})
for entry in vendor['files']:
    path=BASE/entry['path']
    if path.suffix.lower()=='.png':
        with Image.open(path) as picture:size=list(picture.size);mode=picture.mode
        textures.append({'kind':'vendor-png','file':path.name,'sha256':entry['sha256'],'bytes':path.stat().st_size,'size':size,'mode':mode})
matching=corner.get('samePositionEveryCorner',False)
report={'status':'SAME_GEOMETRY_ARRAYS_CONFIRMED' if matching else 'UNCONFIRMED','inputs':hashes,'fbx':{'version':version,'geometryCount':len(geometry),'vertices':descriptor(vertices,3),'polygonCorners':descriptor(poly),'polygons':len(polygon_sizes),'triangles':sum(n-2 for n in polygon_sizes),'boundsRaw':bounds(vertices),'globalUnitAxis':{k:v for k,v in settings.items() if k in ('UpAxis','UpAxisSign','FrontAxis','FrontAxisSign','CoordAxis','CoordAxisSign','UnitScaleFactor','OriginalUnitScaleFactor')},'modelTransforms':models,'layers':layer_summary},'glb':{'meshCount':1,'primitiveCount':1,'vertices':len(positions)//3,'triangles':len(indices)//3,'indices':len(indices),'uvElements':len(uv)//2,'normalElements':len(normals)//3,'bounds':bounds(positions),'coordinateConvention':'right-handed +Y up; metre convention; not calibrated object length'},'comparison':{'positions':position_match,'indices':index_match,'layerArrays':layer_matches,'indexedCorners':corner,'topology':topologies},'textures':textures,'recommendation':'Текущий native-proven R2/R4 GLB-derived пакет сохранить. Для следующего артпакета vendor FBX предпочтителен как LOD source: та же corner-геометрия с уже объединёнными control vertices и отдельными UV indices; необходимы обычные axis/unit/material/visual проверки.' if matching else 'Сохранить текущий native-proven GLB-derived пакет; новой геометрии vendor FBX лёгкая сверка не доказала.','verification':{'readStructZlibOnly':True,'texturePixelsCompared':False,'blender':False,'unity':False,'inGame':False,'artQuality':False},'limitations':['Размеры и хеши PNG/JPEG не доказывают пиксельное/художественное равенство текстур; форматы различаются.','Модельные transforms и unit/axis metadata записаны; совпадение массивов не является новым Unity import proof.','Текущий R4 freeze не изменён.']}
assert all(sha(ROOT/p)==value for p,value in hashes.items()),'INPUT_CHANGED_STOP'
report['allInputsHashesUnchangedAfter']=True
(OUT/'COMPARISON.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'status':report['status'],'vertices':report['glb']['vertices'],'triangles':report['glb']['triangles'],'positions':position_match,'indices':index_match,'fbxLayers':layer_summary,'layerArrays':layer_matches,'indexedCorners':corner,'topology':topologies,'unitAxis':report['fbx']['globalUnitAxis'],'modelTransforms':models,'textureSizes':[(x.get('imageIndex',x.get('file')),x['size']) for x in textures]},ensure_ascii=False,indent=2))
