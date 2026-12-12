"""Офлайн сверка имён/границ и единиц binary FBX. Unity не запускает."""
import struct,zlib,json,array,collections
from pathlib import Path
OUT=Path(__file__).resolve().parent

def inspect(path):
 f=path.open('rb');assert f.read(23)==b'Kaydara FBX Binary  \x00\x1a\x00';version=struct.unpack('<I',f.read(4))[0];header='<QQQB' if version>=7500 else '<IIIB';header_size=struct.calcsize(header)
 def prop():
  t=f.read(1)
  if t in [b'Y',b'C',b'I',b'F',b'D',b'L']:
   fmt={b'Y':'h',b'C':'?',b'I':'i',b'F':'f',b'D':'d',b'L':'q'}[t];return struct.unpack('<'+fmt,f.read(struct.calcsize(fmt)))[0]
  if t in [b'S',b'R']:
   n=struct.unpack('<I',f.read(4))[0];d=f.read(n);return d.decode('utf8','replace') if t==b'S' else d
  if t in [b'f',b'd',b'l',b'i',b'b',b'c']:
   count,encoding,length=struct.unpack('<III',f.read(12));d=f.read(length);d=zlib.decompress(d) if encoding else d;a=array.array({b'f':'f',b'd':'d',b'l':'q',b'i':'i',b'b':'b',b'c':'b'}[t]);a.frombytes(d);assert len(a)==count;return a
  raise ValueError(t)
 def node():
  end,nprops,proplen,namelen=struct.unpack(header,f.read(header_size))
  if end==0:return None
  name=f.read(namelen).decode('utf8');props=[prop() for _ in range(nprops)];children=[]
  while f.tell()<end:
   child=node()
   if child is None:break
   children.append(child)
  f.seek(end);return (name,props,children)
 nodes=[]
 while True:
  n=node()
  if n is None:break
  nodes.append(n)
 objects=next(n for n in nodes if n[0]=='Objects');geometries=[];models=[]
 for name,props,children in objects[2]:
  if name=='Geometry':
   vertices=next(c[1][0] for c in children if c[0]=='Vertices');uv=any(c[0]=='LayerElementUV' for c in children);normals=any(c[0]=='LayerElementNormal' for c in children)
   polygons=next(c[1][0] for c in children if c[0]=='PolygonVertexIndex');edges=collections.Counter();face=[]
   for idx in polygons:
    face.append(idx if idx>=0 else -idx-1)
    if idx<0:
     for a,b in zip(face,face[1:]+face[:1]):edges[tuple(sorted((a,b)))]+=1
     face=[]
   unusual=[{'vertices':[[vertices[i*3+k] for k in range(3)] for i in pair],'adjacentFaces':n} for pair,n in edges.items() if n!=2]
   geometries.append({'nonManifoldFaceEdges':unusual,'name':props[1].split('\x00')[0],'vertices':len(vertices)//3,'bounds':[[fun(vertices[k::3]) for k in range(3)] for fun in (min,max)],'uv0':uv,'normalChannel':normals})
  if name=='Model':models.append(props[1].split('\x00')[0])
 settings=next(n for n in nodes if n[0]=='GlobalSettings');properties=next(c for c in settings[2] if c[0]=='Properties70');units={p[1][0]:p[1][-1] for p in properties[2] if p[0]=='P' and p[1][0] in ['UnitScaleFactor','UpAxis','UpAxisSign','FrontAxis','FrontAxisSign']}
 return {'file':path.name,'version':version,'geometry':geometries,'models':models,'globalSettings':units}
if __name__=='__main__':
 result=[inspect(OUT/'exports'/f'FP_{side}Hand_3LOD.fbx') for side in ['Left','Right']]
 (OUT/'fbx_geometry_inspection.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n')
 print(json.dumps(result,ensure_ascii=False,indent=2))
