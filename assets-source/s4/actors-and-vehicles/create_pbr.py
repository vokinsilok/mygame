"""Original tileable micro-surface maps, independently editable pixels and seed.
No downloaded images. Normal maps are OpenGL tangent normals, roughness linear.
"""
from pathlib import Path
import numpy as np, json, hashlib
import struct,zlib
N=1024
OUT=Path(__file__).resolve().parent/'materials'/'pbr';OUT.mkdir(exist_ok=True)
rng=np.random.default_rng(21112026)
def field(size):
 a=rng.random((size+1,size+1),dtype=np.float32);a[-1]=a[0];a[:,-1]=a[:,0]
 xx=np.linspace(0,size,N,endpoint=False);i=xx.astype(int);t=(xx-i).astype(np.float32);t=t*t*(3-2*t)
 a0=a[i[:,None],i[None,:]];a1=a[i[:,None]+1,i[None,:]];a2=a[i[:,None],i[None,:]+1];a3=a[i[:,None]+1,i[None,:]+1]
 return (a0*(1-t[:,None])+a1*t[:,None])*(1-t[None,:])+(a2*(1-t[:,None])+a3*t[:,None])*t[None,:]
def png(path,a):
 a=np.asarray(a,dtype=np.uint8);rgb=a.ndim==3;raw=b''.join(b'\0'+a[y].tobytes() for y in range(N))
 def chunk(t,d):return struct.pack('>I',len(d))+t+d+struct.pack('>I',zlib.crc32(t+d)&0xffffffff)
 path.write_bytes(b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('>IIBBBBB',N,N,8,2 if rgb else 0,0,0,0))+chunk(b'IDAT',zlib.compress(raw,7))+chunk(b'IEND',b''))
def put(name,base,height,rough,metal):
 base=np.clip(base,0,255).astype('uint8');h=np.asarray(height,dtype=np.float32)
 gy,gx=np.gradient(h);normal=np.stack([-gx*4,-gy*4,np.ones_like(h)],-1);normal/=np.linalg.norm(normal,axis=-1,keepdims=True)
 maps={'BaseColor':base,'NormalGL':((normal*.5+.5)*255).astype('uint8'),'Roughness':np.clip(rough*255,0,255).astype('uint8'),'Metallic':np.clip(metal*255,0,255).astype('uint8') if isinstance(metal,np.ndarray) else np.full((N,N),int(metal*255),dtype='uint8')}
 for kind,a in maps.items():png(OUT/(name+'_'+kind+'.png'),a)
large=field(12);fine=field(230);pores=field(500)
for name,colour in [('DogFur',(57,43,29)),('DogSkin',(111,73,57)),('MutantPallid',(119,108,91)),('MutantAsh',(75,79,70)),('FeralUmber',(62,48,37)),('FeralPale',(137,113,99))]:
 fibre=np.full((N,N),128,dtype=np.float32)
 for i in range(34000 if name=='DogFur' else 5000):
  x=int(rng.integers(0,N));y=int(rng.integers(0,N));ln=int(rng.integers(9,40));dy=int(rng.integers(-2,3));value=int(rng.integers(65,190))
  xi=np.arange(ln);yi=(y+xi*dy//ln)%N;fibre[yi,(x+xi)%N]=value
 a=fibre/255-.5
 mottle=(large-.5)*.55+(fine-.5)*.20+a*.33
 base=np.array(colour)[None,None,:]*(1+mottle[:,:,None]);height=(pores-.5)*.06+a*.11
 # Sparse pale healed abrasions live in the skin map, not a uniform noise tint.
 if name=='DogSkin':
  ss=np.zeros((N,N),np.float32)
  for x,y in [(150,210),(760,670),(510,390)]:
   for j in range(80):ss[(y+j)%N,(x+int(j*.2)+int(2*np.sin(j*.2)))%N]=.7
  ss=(ss+np.roll(ss,1,axis=1)+np.roll(ss,-1,axis=1))/3;base+=ss[:,:,None]*25;height+=ss*.06
 put(name,base,height,np.clip(.82+mottle*.10,0,1),0)
# Layered old paint: broad fading, fine orange peel, chipped paint with rust edges.
large=field(8);mid=field(65);fine=field(380);chip=np.clip((mid-.85)*9,0,1);rust=np.clip((mid-.80)*7,0,1)
paint=np.array((105,117,110))[None,None,:]*(.89+large[:,:,None]*.19)
paint=paint*(1-rust[:,:,None]) +np.array((79,59,38))[None,None,:]*rust[:,:,None]
paint=paint*(1-chip[:,:,None]) +np.array((48,45,40))[None,None,:]*chip[:,:,None]
height=(fine-.5)*.005-chip*.04;rough=.34+(large-.5)*.05+rust*.38
put('CarPaint',paint,height,rough,np.clip(.16+chip*.45,0,1))
fine=field(440);rubber=np.array((23,25,25))[None,None,:]*(.8+fine[:,:,None]*.35);height=(fine-.5)*.05
put('RubberTyre',rubber,height,np.ones((N,N))*.88,0)
manifest={'seed':21112026,'resolution':[N,N],'source':'create_pbr.py; own procedural pixel authoring','texture_space':'BaseColor=sRGB; NormalGL/Roughness/Metallic=linear','normal':'OpenGL tangent, +Y green','sets':['DogFur','DogSkin','MutantPallid','MutantAsh','FeralUmber','FeralPale','CarPaint','RubberTyre'],'files':{p.name:hashlib.sha256(p.read_bytes()).hexdigest() for p in OUT.glob('*.png')}}
(OUT/'PROVENANCE.json').write_text(json.dumps(manifest,indent=2)+'\n')
print('PBR maps authored:',len(manifest['files']))
