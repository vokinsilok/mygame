"""Адресная отрисовка исходного albedo пальцев с ±Y без Blender; файлы только grip-v1."""
import struct,json,array,math
from pathlib import Path
from PIL import Image,ImageDraw
OUT=Path(__file__).resolve().parent;BASE=OUT.parent;ROOT=BASE.parents[3]
manifest=json.loads((BASE/'manifest.json').read_text());t=manifest['hands']['Right']['transform'];wrist=t['sourceWrist'];basis=[t['sourceBasisColumns'][k] for k in ['x','y','z']];scale=t['uniformScale']
with (ROOT/manifest['source']['path']).open('rb') as f:
 f.read(12);n,k=struct.unpack('<II',f.read(8));doc=json.loads(f.read(n));n,k=struct.unpack('<II',f.read(8));blob=f.read(n)
def accessor(i,typ):
 a=doc['accessors'][i];v=doc['bufferViews'][a['bufferView']];off=v.get('byteOffset',0)+a.get('byteOffset',0);size={'VEC3':3,'VEC2':2,'SCALAR':1}[a['type']];q=array.array(typ);q.frombytes(blob[off:off+a['count']*size*4]);return q
prim=doc['meshes'][0]['primitives'][0];raw=accessor(prim['attributes']['POSITION'],'f');uv=accessor(prim['attributes']['TEXCOORD_0'],'f');ids=accessor(prim['indices'],'I');pts=[]
for i in range(len(raw)//3):
 p=raw[i*3:i*3+3]
 if p[0]<0:pts.append(None);continue
 delta=[p[k]-wrist[k] for k in range(3)];pts.append(tuple(sum(delta[k]*v[k] for k in range(3))*scale for v in basis))
tex=Image.open(ROOT/'assets-source/meshy/fp_arms/v1/previews/texture_0_base_color.png').convert('RGB');px=tex.load();tw,th=tex.size
tri=[]
for a,b,c in zip(ids[::3],ids[1::3],ids[2::3]):
 ps=[pts[a],pts[b],pts[c]]
 if any(p is None for p in ps) or max(p[2] for p in ps)<.108 or min(p[2] for p in ps)>.219:continue
 u=sum(uv[i*2] for i in (a,b,c))/3;v=sum(uv[i*2+1] for i in (a,b,c))/3;col=px[min(tw-1,int(u*tw)),min(th-1,int(v*th))];tri.append((sum(p[1] for p in ps)/3,ps,col))
canvas=Image.new('RGB',(2000,1100),(40,43,47));draw=ImageDraw.Draw(canvas)
for tile,sgn in enumerate([1,-1]):
 for depth,ps,col in sorted(tri,key=lambda t:t[0]*sgn):
  coords=[(tile*1000+500-sgn*(p[0]+.025)*7000,1015-(p[2]-.10)*7000) for p in ps];draw.polygon(coords,fill=col)
 draw.text((tile*1000+25,20),'Canonical '+(' +Y view' if sgn>0 else ' -Y view')+' / unlit source albedo',fill='white')
canvas.save(OUT/'finger_surface_semantics.png')
print('source finger triangles',len(tri),'source frame preserved; output',OUT/'finger_surface_semantics.png')
