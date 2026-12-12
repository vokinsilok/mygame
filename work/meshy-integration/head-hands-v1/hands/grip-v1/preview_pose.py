"""Адресный software preview до Blender production; сохраняет только grip-v1."""
import sys,math,json,struct,array
from pathlib import Path
from PIL import Image,ImageDraw
OUT=Path(__file__).resolve().parent;BASE=OUT.parent;sys.path.insert(0,str(OUT));import grip_deform as g
with (BASE/'exports/FP_RightHand_LOD0.glb').open('rb') as f:
 f.read(12);n,k=struct.unpack('<II',f.read(8));doc=json.loads(f.read(n));n,k=struct.unpack('<II',f.read(8));blob=f.read(n)
def accessor(i):
 a=doc['accessors'][i];v=doc['bufferViews'][a['bufferView']];off=v.get('byteOffset',0)+a.get('byteOffset',0);fmt={5126:'f',5125:'I',5123:'H'}[a['componentType']];count=a['count']*{'VEC3':3,'VEC2':2,'SCALAR':1}[a['type']];q=array.array(fmt);q.frombytes(blob[off:off+count*q.itemsize]);return q
primitive=next(m for m in doc['meshes'] if m.get('name')=='Right_LOD0')['primitives'][0];raw=accessor(primitive['attributes']['POSITION']);uv=accessor(primitive['attributes']['TEXCOORD_0']);ids=accessor(primitive['indices']);points=[tuple(raw[i:i+3]) for i in range(0,len(raw),3)]
config=g.calibrate(points);posed=[g.contact_surface(g.deform_point(p,config))[0] for p in points];(OUT/'pose_parameters.json').write_text(json.dumps(config,indent=2)+'\n')
tex=Image.open(BASE/'textures/FPHands_BaseColor.png').convert('RGB');px=tex.load();tw,th=tex.size;triangles=[]
for a,b,c in zip(ids[::3],ids[1::3],ids[2::3]):
 u=sum(uv[i*2] for i in (a,b,c))/3;v=sum(uv[i*2+1] for i in (a,b,c))/3;col=px[min(tw-1,int(u*tw)),min(th-1,int(v*th))];triangles.append(([posed[a],posed[b],posed[c]],col))
for i in range(128):
 a=2*math.pi*i/128;b=2*math.pi*(i+1)/128
 corners=[(g.CENTER[0]+x,g.CENTER[1]+g.CYLINDER_RADIUS*math.cos(t),g.CENTER[2]+g.CYLINDER_RADIUS*math.sin(t)) for x,t in [(-.07,a),(.07,a),(.07,b),(-.07,b)]]
 triangles.append(([corners[0],corners[1],corners[2]],(108,137,147)));triangles.append(([corners[0],corners[2],corners[3]],(108,137,147)))
 for x,j in [(-.07,0),(.07,1)]:triangles.append(([(g.CENTER[0]+x,g.CENTER[1],g.CENTER[2]),corners[j],corners[(j+3)%4 if j==0 else 2]],(90,112,120)))
canvas=Image.new('RGB',(1800,1100),(36,40,45));draw=ImageDraw.Draw(canvas);center=(-.025,.035,.065);light=g.normalize((-.2,.8,.7))
for tile,eye in enumerate([(0,1,.18),(.75,1,.5)]):
 forward=g.normalize(g.mul(eye,-1));right=g.normalize(g.cross(forward,(0,0,1)));up=g.normalize(g.cross(right,forward));entries=[]
 for ps,color in triangles:
  near=sum(g.dot(g.sub(p,center),eye) for p in ps)/3;normal=g.normalize(g.cross(g.sub(ps[1],ps[0]),g.sub(ps[2],ps[0])));shade=.55+.45*max(0,g.dot(normal,light));col=tuple(int(c*shade) for c in color);xy=[(tile*900+450+g.dot(g.sub(p,center),right)*3300,600-g.dot(g.sub(p,center),up)*3300) for p in ps];entries.append((near,xy,col))
 for d,xy,col in sorted(entries):draw.polygon(xy,fill=col)
 draw.text((tile*900+20,20),('Palm +Y' if tile==0 else 'Quarter +X/+Y')+' / software pose preview',fill='white')
canvas.save(OUT/'pose_software_preview.png')
print([(name,round(c['sourceLength'],4),round(c['radius'],4),round(c['arcAngleDegrees'],1)) for name,c in config.items()])
print('output',OUT/'pose_software_preview.png')
