"""Read-only source geometry/UV inspection; writes only hands previews."""
import array,json,struct,math
from pathlib import Path
from PIL import Image,ImageDraw
ROOT=Path(__file__).resolve().parents[4]
OUT=Path(__file__).resolve().parent
SRC=ROOT/'assets-source/meshy/fp_arms/v1'
with open(SRC/'raw/fp_arms-original.glb','rb') as f:
 f.read(12);n,k=struct.unpack('<II',f.read(8));doc=json.loads(f.read(n));n,k=struct.unpack('<II',f.read(8));blob=f.read(n)
def get(i):
 a=doc['accessors'][i];view=doc['bufferViews'][a['bufferView']];off=view.get('byteOffset',0)+a.get('byteOffset',0);q=array.array('f');q.frombytes(blob[off:off+a['count']*{'VEC3':3,'VEC2':2}[a['type']]*4]);return q
pos=get(0);uv=get(1);normal=get(2)
tex=Image.open(SRC/'previews/texture_0_base_color.png').convert('RGB');tex.thumbnail((2048,2048));px=tex.load();w,h=tex.size
canvas=Image.new('RGB',(1800,740),(26,30,34));draw=ImageDraw.Draw(canvas)
for tile,(a,b,depth,label) in enumerate([(0,1,2,'+X right / +Y up (view from +Z)'),(0,2,1,'+X right / +Z up (view from +Y)'),(2,1,0,'+Z right / +Y up (view from +X)')]):
 points=[]
 for i in range(0,len(pos)//3,3):
  p=pos[i*3:i*3+3];u,v=uv[i*2:i*2+2];col=px[max(0,min(w-1,int(u*w))),max(0,min(h-1,int(v*h)))];shade=.38+.62*max(0,normal[i*3+depth]);col=tuple(int(c*shade) for c in col)
  points.append((p[depth],int(tile*600+300+p[a]*280),int(355-p[b]*280),col))
 for _,x,y,c in sorted(points):draw.ellipse((x-1,y-1,x+1,y+1),fill=c)
 draw.text((tile*600+12,18),label,fill='white');draw.line((tile*600+300,55,tile*600+300,680),fill=(60,60,60));draw.line((tile*600+20,355,tile*600+580,355),fill=(60,60,60))
canvas.save(OUT/'source_orthographic_inspection.png')
