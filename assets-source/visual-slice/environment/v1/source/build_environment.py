"""Собственный воспроизводимый авторский набор окружения VIS-002.

Геометрия в метрах, Y вверх, фасад дома направлен к -Z. Экспорт Wavefront
с явными UV/нормалями не требует стороннего mesh importer. Изменённые версии
выгружаются в новый каталог, существующий стабильный пакет не перезаписывается.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import math
import random
from collections import Counter
from dataclasses import dataclass, field
from pathlib import Path
from typing import Iterable

from PIL import Image, ImageChops, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[1]
Vec = tuple[float, float, float]
UV = tuple[float, float]


def add(a: Vec, b: Vec) -> Vec:
    return tuple(a[i] + b[i] for i in range(3))


def sub(a: Vec, b: Vec) -> Vec:
    return tuple(a[i] - b[i] for i in range(3))


def mul(a: Vec, k: float) -> Vec:
    return tuple(v * k for v in a)


def cross(a: Vec, b: Vec) -> Vec:
    return (a[1]*b[2]-a[2]*b[1], a[2]*b[0]-a[0]*b[2], a[0]*b[1]-a[1]*b[0])


def unit(v: Vec) -> Vec:
    n = math.sqrt(sum(c*c for c in v))
    return mul(v, 1/n) if n > 1e-10 else (0, 1, 0)


@dataclass
class Mesh:
    name: str
    vertices: list[Vec] = field(default_factory=list)
    uvs: list[UV] = field(default_factory=list)
    normals: list[Vec] = field(default_factory=list)
    faces: list[tuple[str, tuple[int, ...]]] = field(default_factory=list)

    def poly(self, pts: list[Vec], material: str, uv: list[UV] | None = None, reverse: bool = False) -> None:
        if reverse:
            pts = list(reversed(pts))
            uv = list(reversed(uv)) if uv else None
        normal = unit(cross(sub(pts[1], pts[0]), sub(pts[2], pts[0])))
        if uv is None:
            dominant = max(range(3), key=lambda i: abs(normal[i]))
            axes = [i for i in range(3) if i != dominant]
            tile = MATERIALS[material][4]
            uv = [(p[2 if dominant==0 else 0]/tile, p[2 if dominant==1 else 1]/tile) for p in pts]
        base = len(self.vertices)+1
        self.vertices.extend(pts)
        self.uvs.extend(uv)
        self.normals.extend([normal]*len(pts))
        self.faces.append((material, tuple(range(base, base+len(pts)))))

    def box(self, center: Vec, size: Vec, material: str, yaw: float = 0, uv_scale: float = 1) -> None:
        x,y,z = [v/2 for v in size]
        local = [(-x,-y,-z),(x,-y,-z),(x,y,-z),(-x,y,-z),(-x,-y,z),(x,-y,z),(x,y,z),(-x,y,z)]
        c,s = math.cos(yaw),math.sin(yaw)
        pts = [add(center,(p[0]*c+p[2]*s,p[1],-p[0]*s+p[2]*c)) for p in local]
        for indexes in [(0,3,2,1),(4,5,6,7),(0,4,7,3),(1,2,6,5),(3,7,6,2),(0,1,5,4)]:
            face = [pts[i] for i in indexes]
            self.poly(face,material)

    def beam(self, a: Vec, b: Vec, width: float, depth: float, material: str) -> None:
        d=unit(sub(b,a)); ref=(0,1,0) if abs(d[1])<.9 else (1,0,0)
        u=mul(unit(cross(d,ref)),width/2); v=mul(unit(cross(d,u)),depth/2)
        pts = [add(q,add(mul(u,i),mul(v,j))) for q in (a,b) for i,j in [(-1,-1),(1,-1),(1,1),(-1,1)]]
        for face in [(0,3,2,1),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)]:
            self.poly([pts[i] for i in face],material)

    def tube(self, a: Vec, b: Vec, r0: float, r1: float, material: str, sides: int = 10, cap: bool = True) -> None:
        d=unit(sub(b,a)); ref=(0,1,0) if abs(d[1])<.9 else (1,0,0)
        u=unit(cross(d,ref)); v=unit(cross(d,u)); rings=[]
        for p,r in [(a,r0),(b,r1)]:
            rings.append([add(p,add(mul(u,math.cos(i*math.tau/sides)*r),mul(v,math.sin(i*math.tau/sides)*r))) for i in range(sides)])
        length=math.dist(a,b)
        for i in range(sides):
            j=(i+1)%sides
            self.poly([rings[0][i],rings[0][j],rings[1][j],rings[1][i]],material,[(i/sides*math.tau*r0,0),((i+1)/sides*math.tau*r0,0),((i+1)/sides*math.tau*r0,length),(i/sides*math.tau*r0,length)])
        if cap:
            self.poly(list(reversed(rings[0])),material)
            self.poly(rings[1],material)

    def save(self, target: Path, mtl: str = '../materials.mtl') -> dict:
        target.parent.mkdir(parents=True,exist_ok=True)
        lines=['# DevGame VIS-002, собственная геометрия; метры, Y вверх',f'mtllib {mtl}',f'o {self.name}']
        for v in self.vertices: lines.append('v '+' '.join(f'{c:.6f}' for c in v))
        for uv in self.uvs: lines.append('vt '+' '.join(f'{c:.6f}' for c in uv))
        for n in self.normals: lines.append('vn '+' '.join(f'{c:.6f}' for c in n))
        last=None
        for material,ids in self.faces:
            if material!=last: lines.append(f'usemtl {material}'); last=material
            lines.append('f '+' '.join(f'{i}/{i}/{i}' for i in ids))
        target.write_text('\n'.join(lines)+'\n',encoding='utf8')
        mn=[min(v[i] for v in self.vertices) for i in range(3)]
        mx=[max(v[i] for v in self.vertices) for i in range(3)]
        return {'path':str(target.relative_to(ROOT)), 'vertices':len(self.vertices),'faces':len(self.faces),'triangles':sum(len(ids)-2 for _,ids in self.faces),'materials':sorted(set(m for m,_ in self.faces)), 'bounds_min':mn,'bounds_max':mx,'size_m':[mx[i]-mn[i] for i in range(3)]}


def noise(size: int, seed: int) -> Image.Image:
    rng=random.Random(seed)
    total=Image.new('L',(size,size),0)
    for scale,weight in [(8,45),(32,35),(128,35),(size,40)]:
        data=bytes(rng.randrange(256) for _ in range(scale*scale))
        layer=Image.frombytes('L',(scale,scale),data).resize((size,size),Image.Resampling.BICUBIC)
        total=ImageChops.add(total,layer.point(lambda x:x*weight//255))
    return total


MATERIALS = {
    'PlasterIvory':((181,176,151),'plaster',.91,0,4),
    'PlasterSage':((135,145,120),'plaster',.93,0,4),
    'PlasterClay':((166,146,116),'plaster',.91,0,4),
    'FoundationStone':((94,94,83),'stone',.95,0,2),
    'BrickOld':((133,83,57),'brick',.92,0,1),
    'SlateWeathered':((92,96,87),'slate',.89,0,2),
    'RoofOxide':((108,66,49),'metal',.79,.38,2),
    'WoodGrey':((103,96,76),'wood',.93,0,1),
    'WoodDark':((71,64,49),'wood',.94,0,1),
    'PaintTeal':((76,103,94),'paint',.81,0,1),
    'PaintIvory':((177,179,159),'paint',.82,0,1),
    'IronRust':((86,69,52),'metal',.86,.25,1),
    'GlassDusty':((44,62,65),'glass',.31,0,1),
    'AsphaltPatched':((71,72,66),'asphalt',.93,0,8),
    'GravelShoulder':((116,107,86),'gravel',.98,0,3),
    'EarthDry':((88,77,53),'soil',.99,0,3),
    'BirchBark':((177,177,153),'bark',.95,0,1),
    'BarkDark':((76,73,53),'bark_dark',.96,0,1),
    'LeafBirch':((91,112,47),'leaf',.9,0,1),
    'LeafLight':((118,130,56),'leaf',.91,0,1),
    'LeafShrub':((66,91,40),'leaf',.9,0,1),
    'GrassDry':((109,116,57),'grass',.96,0,1),
    'GrassGreen':((77,97,46),'grass',.96,0,1),
    'LogEnd':((145,117,79),'rings',.98,0,1),
}


def create_texture(name: str, spec: tuple, target: Path) -> None:
    base,kind,rough,metal,tile=spec
    n=512 if kind in ('leaf','grass','rings','glass') else 1024
    seed=int.from_bytes(hashlib.sha256(name.encode()).digest()[:4],'big'); rng=random.Random(seed)
    h=noise(n,seed)
    tex=Image.merge('RGB',tuple(h.point(lambda x,b=b:max(0,min(255,int(b+(x-75)*.32)))) for b in base))
    d=ImageDraw.Draw(tex); height=h.copy(); hd=ImageDraw.Draw(height)
    if kind=='plaster':
        for _ in range(100):
            x,y=rng.randrange(n),rng.randrange(n); rad=rng.randrange(2,21)
            color=tuple(max(0,c-rng.randrange(3,14)) for c in base)
            d.ellipse((x,y,x+rad*2,y+rad),fill=color); hd.ellipse((x,y,x+rad*2,y+rad),fill=65)
        for _ in range(16):
            x,y=rng.randrange(n),rng.randrange(n); pts=[(x,y)]
            for j in range(rng.randrange(4,10)):
                x+=rng.randrange(-25,25); y+=rng.randrange(9,28); pts.append((x,y))
            d.line(pts,fill=tuple(int(c*.60) for c in base),width=1); hd.line(pts,fill=30,width=1)
        stain=noise(128,seed+8).resize((n,n)).filter(ImageFilter.GaussianBlur(16))
        tex=Image.blend(tex,Image.merge('RGB',(stain.point(lambda p:p//2+65),stain.point(lambda p:p//2+70),stain.point(lambda p:p//2+45))),.10)
    elif kind in ('wood','paint'):
        for _ in range(950):
            x=rng.randrange(n); y=rng.randrange(n); length=rng.randrange(10,350)
            col=tuple(max(0,c+rng.randrange(-35,15)) for c in base)
            d.line([(x,y),(x+rng.randrange(-5,6),min(n,y+length))],fill=col,width=rng.choice([1,1,2,3]))
            hd.line([(x,y),(x+2,min(n,y+length))],fill=rng.randrange(55,95),width=2)
        for _ in range(9):
            x,y=rng.randrange(n),rng.randrange(n); w=rng.randrange(8,19)
            for j in range(4):
                d.ellipse((x-j*3,y-j*8,x+w+j*3,y+w*2+j*8),outline=tuple(int(c*.7) for c in base),width=1)
        if kind=='paint':
            for _ in range(120):
                x,y=rng.randrange(n),rng.randrange(n); w=rng.randrange(1,8); z=rng.randrange(3,30)
                d.rectangle((x,y,x+w,y+z),fill=(101,91,69)); hd.rectangle((x,y,x+w,y+z),fill=45)
    elif kind in ('stone','brick'):
        rowh=n//(8 if kind=='brick' else 5); colw=n//(4 if kind=='brick' else 3)
        for row in range(9 if kind=='brick' else 6):
            offset=colw//2 if row%2 else 0
            for col in range(-1,6):
                x=col*colw+offset; y=row*rowh; jitter=rng.randrange(-14,15)
                if x >= n or x+colw <= 0 or y >= n: continue
                c=tuple(max(0,v+jitter) for v in base)
                rect=(x+3,y+4,x+colw-3,y+rowh-4)
                d.rounded_rectangle(rect,radius=3,fill=c); hd.rounded_rectangle(rect,radius=3,fill=125+rng.randrange(-12,13))
                d.line([(x,y),(x+colw,y),(x+colw,y+rowh)],fill=(68,64,52),width=5)
                hd.line([(x,y),(x+colw,y),(x+colw,y+rowh)],fill=50,width=5)
                for _ in range(16):
                    px,py=rng.randrange(max(0,x),min(n,max(1,x+colw))),rng.randrange(min(n,y+1),min(n+1,y+rowh)) if y<n else n
                    d.point((px,py),fill=tuple(max(0,v-22) for v in c))
    elif kind in ('slate','metal'):
        for x in range(0,n,40):
            shade=tuple(max(0,c-10) for c in base)
            d.line((x,0,x,n),fill=shade,width=4); hd.line((x,0,x,n),fill=55,width=4)
        for _ in range(3000):
            x,y=rng.randrange(n),rng.randrange(n); r=rng.choice([1,1,2,3,8])
            c=(111+rng.randrange(25),83+rng.randrange(20),49) if kind=='metal' else (104+rng.randrange(25),111+rng.randrange(20),70)
            d.ellipse((x,y,x+r,y+r),fill=c)
    elif kind in ('asphalt','gravel','soil'):
        for _ in range(48000 if kind!='soil' else 20000):
            x,y=rng.randrange(n),rng.randrange(n); r=rng.choice([1,1,1,2,2,3])*(2 if kind=='gravel' else 1)
            k=rng.randrange(-32,40); c=tuple(max(0,min(255,v+k)) for v in base)
            d.ellipse((x,y,x+r*1.5,y+r),fill=c); hd.ellipse((x,y,x+r*1.5,y+r),fill=90+k)
        if kind=='asphalt':
            for _ in range(10):
                x,y=rng.randrange(n),rng.randrange(n); pts=[(x,y)]
                for j in range(10): x+=rng.randrange(-50,50); y+=rng.randrange(10,60); pts.append((x,y))
                d.line(pts,fill=(39,39,34),width=3); hd.line(pts,fill=22,width=3)
            for _ in range(5):
                x,y=rng.randrange(n),rng.randrange(n); pts=[(x,y),(x+180,y+20),(x+210,y+130),(x-30,y+140)]
                d.polygon(pts,fill=(62,63,58)); d.line(pts+[pts[0]],fill=(43,44,38),width=5); hd.line(pts+[pts[0]],fill=45,width=3)
    elif kind.startswith('bark'):
        for _ in range(400):
            x,y=rng.randrange(n),rng.randrange(n)
            if kind=='bark': d.line([(x,y),(x+rng.randrange(8,100),y+2)],fill=(55,56,46),width=rng.randrange(1,8))
            else: d.line([(x,y),(x+4,y+rng.randrange(20,150))],fill=(45,45,33),width=rng.randrange(1,5))
        for _ in range(9):
            x,y=rng.randrange(n),rng.randrange(n); d.ellipse((x,y,x+35,y+14),outline=(53,53,42),width=4)
    elif kind in ('leaf','grass'):
        for y in range(n):
            shade=.7+.3*math.sin(math.pi*y/n)
            d.line((0,y,n,y),fill=tuple(int(v*shade) for v in base))
        d.line((n//2,0,n//2,n),fill=tuple(int(c*.7) for c in base),width=3)
        if kind=='leaf':
            for y in range(40,n,40):
                for sign in (-1,1): d.line([(n//2,y),(n//2+sign*n*.38,y-40)],fill=tuple(int(c*.82) for c in base),width=2)
    elif kind=='rings':
        for r in range(7,n,11): d.ellipse((n/2-r,n/2-r,n/2+r,n/2+r),outline=(106,81,52),width=2)
        for _ in range(12):
            angle=rng.random()*math.tau; d.line([(n/2,n/2),(n/2+math.cos(angle)*n,n/2+math.sin(angle)*n)],fill=(78,64,43),width=2)
    elif kind=='glass':
        d.rectangle((0,n*.6,n,n),fill=(50,61,56))
        d.polygon([(0,0),(n*.15,0),(n,n*.8),(n,n)],fill=(65,81,78))
        for _ in range(18):
            x=rng.randrange(n); d.line((x,0,x+30,n),fill=(54,68,64),width=1)
    tex.save(target/f'{name}_BaseColor.png')
    # Tangent-space normal: производные собственной height-маски, OpenGL +Y.
    hp=height.filter(ImageFilter.GaussianBlur(.6)); px=hp.load(); out=[]
    strength=1.0 if kind not in ('glass','leaf','grass') else .15
    for y in range(n):
        for x in range(n):
            dx=(px[(x+1)%n,y]-px[(x-1)%n,y])*strength/255
            dy=(px[x,(y+1)%n]-px[x,(y-1)%n])*strength/255
            v=unit((-dx,-dy,1)); out.append(tuple(int((c*.5+.5)*255) for c in v))
    normal=Image.new('RGB',(n,n));normal.putdata(out);normal.save(target/f'{name}_Normal.png')
    smooth=max(0,min(255,int((1-rough)*255)))
    packed=Image.new('RGBA',(n,n),(int(metal*255),0,0,smooth));packed.save(target/f'{name}_MetallicSmoothness.png')


def materials(target: Path) -> dict:
    target.mkdir(parents=True,exist_ok=True)
    registry={};mtl=[]
    for name,spec in MATERIALS.items():
        create_texture(name,spec,target)
        base,kind,rough,metal,tile=spec
        mtl += [f'newmtl {name}','Ka 0 0 0','Kd 1 1 1',f'Ks {1-rough:.3f} {1-rough:.3f} {1-rough:.3f}',f'Ns {max(1,int((1-rough)*300))}','d 1','illum 2',f'map_Kd textures/{name}_BaseColor.png',f'map_Bump -bm 0.35 textures/{name}_Normal.png','']
        registry[name]={'shader':'Standard','base_color':f'textures/{name}_BaseColor.png','normal':f'textures/{name}_Normal.png','metallic_smoothness':f'textures/{name}_MetallicSmoothness.png','metallic':metal,'smoothness':1-rough,'normal_scale':.35,'texture_repeat':True,'source_tile_m':tile,'normal_convention':'OpenGL +Y','alpha_mode':'Opaque','double_sided_geometry':kind in ('leaf','grass')}
    (ROOT/'materials.mtl').write_text('\n'.join(mtl),encoding='utf8')
    (ROOT/'materials.json').write_text(json.dumps(registry,indent=2,ensure_ascii=False)+'\n',encoding='utf8')
    return registry


def wall(mesh: Mesh, width: float, low: float, high: float, z: float, openings: list[tuple[float,float,float,float]], mat: str, rotate: bool=False) -> None:
    xs=sorted(set([-width/2,width/2]+[q for a,_,b,_ in openings for q in (a,b)]))
    ys=sorted(set([low,high]+[q for _,a,_,b in openings for q in (a,b)]))
    for xa,xb in zip(xs,xs[1:]):
        for ya,yb in zip(ys,ys[1:]):
            xc=(xa+xb)/2; yc=(ya+yb)/2
            if any(a<xc<b and c<yc<d for a,c,b,d in openings): continue
            if rotate:mesh.box((z,yc,xc),(.26,yb-ya,xb-xa),mat)
            else:mesh.box((xc,yc,z),(xb-xa,yb-ya,.26),mat)


def window(mesh: Mesh, x: float, y: float, z: float, width: float=1.12,height: float=1.38,frame: str='PaintIvory',side: bool=False, shutters: bool=False,lod:int=0) -> None:
    def b(c:Vec,s:Vec,mat:str) -> None:
        depth=c[2]*(-1 if z>0 else 1)
        if side:mesh.box((z+depth,c[1],x+c[0]),(s[2],s[1],s[0]),mat)
        else:mesh.box((x+c[0],c[1],z+depth),s,mat)
    b((0,y,.03),(width,height,.06),'GlassDusty')
    for xx in (-width/2,width/2): b((xx,y,-.07),(.09,height+.14,.15),frame)
    for yy in (-height/2,height/2):b((0,y+yy,-.07),(width+.16,.085,.15),frame)
    b((0,y,-.095),(.055,height,.10),frame)
    b((0,y+.12,-.09),(width,.045,.09),frame)
    b((0,y-height/2-.09,-.16),(width+.28,.12,.32),'FoundationStone')
    b((0,y+height/2+.1,-.06),(width+.24,.08,.2),frame)
    if lod==0:
        for xx in (-width/2+.065,width/2-.065):b((xx,y,-.126),(.018,height,.018),'WoodDark')
        if shutters:
            for sign in (-1,1):
                b((sign*(width/2+.28),y,-.015),(.38,height,.065),'PaintTeal')
                for i in range(10):b((sign*(width/2+.28),y-height/2+.05+i*height/10,-.06),(.36,.025,.055),'PaintTeal')


def corrugated_roof(mesh: Mesh, half: float, depth: float, eaves: float, ridge: float, mat:str,lod:int=0) -> None:
    steps=int(half/(.035 if lod==0 else .14)); along=8 if lod==0 else 2
    for side in (-1,1):
        for i in range(steps):
            xs=[half*i/steps,half*(i+1)/steps]
            for j in range(along):
                zs=[-depth/2+depth*j/along,-depth/2+depth*(j+1)/along]
                pts=[]
                for x,z in [(xs[0],zs[0]),(xs[1],zs[0]),(xs[1],zs[1]),(xs[0],zs[1])]:
                    y=ridge-(ridge-eaves)*x/half+(.035*math.sin(x*math.tau/.16) if lod==0 else 0)
                    pts.append((side*x,y,z))
                uv=[(abs(x)/2,z/2) for x,_,z in pts]
                mesh.poly(pts,mat,uv,reverse=side==1)
    mesh.tube((0,ridge+.045,-depth/2-.03),(0,ridge+.045,depth/2+.03),.13,.13,mat,8)


def house(name: str, variant: int,lod:int=0) -> Mesh:
    rng=random.Random(710+variant); mesh=Mesh(name)
    w,d,h,pitch=[(9.0,7.2,3.35,2.0),(10.2,6.8,3.45,1.85),(7.2,6.0,3.15,1.65)][variant]
    plaster=['PlasterIvory','PlasterSage','PlasterClay'][variant]; roof='RoofOxide' if variant==1 else 'SlateWeathered'
    frame='PaintTeal' if variant==2 else 'PaintIvory'
    foundation=.48
    mesh.box((0,foundation/2,0),(w+.12,foundation,d+.12),'FoundationStone')
    # Проёмы являются геометрическими: откосы затеняют окно, дверь закрыта.
    openings=[(-w*.32-.56,1.13,-w*.32+.56,2.51),(w*.27-.56,1.13,w*.27+.56,2.51),(-.49,foundation,.49,2.65)]
    wall(mesh,w,foundation,h,-d/2,openings,plaster)
    wall(mesh,w,foundation,h,d/2,[(-.65,1.13,.65,2.51)],plaster)
    side_open=[(-1.55,1.13,-.43,2.51),(.65,1.13,1.77,2.51)]
    for sign in (-1,1):wall(mesh,d,foundation,h,sign*w/2,side_open,plaster,True)
    for x in (-w*.32,w*.27):window(mesh,x,1.82,-d/2-.08,frame=frame,shutters=variant==1,lod=lod)
    window(mesh,0,1.82,d/2+.08,width=1.30,frame=frame,lod=lod)
    for sign in (-1,1):
        for z in (-.99,1.21):
            # Левая/правая стороны имеют одинаковую глубину; поворот задаётся внешним z.
            window(mesh,z,1.82,sign*(w/2+.08),frame=frame,side=True,lod=lod)
    for z,reverse in [(-d/2-.13,False),(d/2+.13,True)]:
        mesh.poly([(-w/2,h,z),(w/2,h,z),(0,h+pitch-.12,z)],plaster,reverse=not reverse)
    mesh.box((0,(foundation+2.65)/2,-d/2+.04),(.94,2.65-foundation,.09),'WoodDark')
    for i in range(7):mesh.box((-.4+i*.13,1.56,-d/2-.025),(.115,1.98,.045),'PaintTeal' if variant!=2 else 'WoodGrey')
    for x in (-.54,.54):mesh.box((x,1.55,-d/2-.07),(.10,2.29,.18),frame)
    mesh.box((0,2.71,-d/2-.08),(1.18,.12,.20),frame)
    mesh.tube((.30,1.52,-d/2-.15),(.30,1.67,-d/2-.15),.018,.018,'IronRust',8)
    for i in range(3):mesh.box((0,.08+(i*.13),-d/2-.72+i*.17),(1.55,.16,.85-i*.17),'FoundationStone')
    # Карнизы и свес создают крупную тень; кровля имеет реальную гофру.
    corrugated_roof(mesh,w/2+.34,d+.68,h-.02,h+pitch,roof,lod)
    for z in (-d/2-.33,d/2+.33):
        mesh.beam((-w/2-.32,h-.05,z),(0,h+pitch-.04,z),.15,.14,'WoodDark')
        mesh.beam((0,h+pitch-.04,z),(w/2+.32,h-.05,z),.15,.14,'WoodDark')
    for side in (-1,1):
        mesh.box((side*(w/2+.11),h-.14,0),(.22,.22,d+.5),'WoodGrey')
        mesh.tube((side*(w/2+.3),h-.11,-d/2-.34),(side*(w/2+.3),h-.11,d/2+.34),.072,.072,'IronRust',8)
        if lod==0:
            for z in range(-int(d/2),int(d/2)+1):mesh.beam((side*(w/2-.20),h-.30,z),(side*(w/2+.24),h-.16,z),.10,.10,'WoodDark')
    mesh.tube((-w/2-.32,h-.12,-d/2+.20),(-w/2-.32,.28,-d/2+.20),.052,.052,'IronRust',10)
    mesh.tube((-w/2-.32,.28,-d/2+.20),(-w/2-.52,.18,-d/2+.20),.052,.052,'IronRust',10)
    cx,cz=w*.20,1.10
    cy=h+pitch-(pitch*abs(cx)/(w/2))
    mesh.box((cx,cy+.60,cz),(.56,1.5,.62),'BrickOld')
    mesh.box((cx,cy+1.34,cz),(.74,.16,.80),'FoundationStone')
    mesh.box((cx,cy+1.44,cz),(.46,.07,.52),'WoodDark')
    if lod==0:
        for _ in range(7):
            xx=rng.uniform(-w/2+.2,w/2-.7); yy=rng.uniform(.5,.85); size=rng.uniform(.2,.55)
            mesh.poly([(xx,yy,-d/2-.133),(xx+size,yy-.08,-d/2-.133),(xx+size*.82,yy+.22,-d/2-.133),(xx+.12,yy+.35,-d/2-.133)],'BrickOld',reverse=True)
        # Простая входная навесная кровля, без обещания доступного интерьера.
        mesh.box((0,2.80,-d/2-.47),(1.75,.10,1.05),roof)
        for x in (-.74,.74):mesh.beam((x,2.17,-d/2-.12),(x,2.74,-d/2-.87),.06,.06,'WoodGrey')
    return mesh


def fence(name:str,gate:bool=False,lod:int=0) -> Mesh:
    rng=random.Random(16); mesh=Mesh(name); width=3.4 if gate else 4
    for x in (-width/2,width/2):
        mesh.box((x,.83,0),(.17,1.66,.17),'WoodDark')
        mesh.poly([(x-.1,1.64,-.1),(x+.1,1.64,-.1),(x+.1,1.64,.1),(x-.1,1.64,.1)],'WoodGrey')
    for y in (.42,1.20):mesh.box((0,y,.07),(width,.10,.10),'WoodDark')
    count=int(width/(.14 if gate else .17))
    for i in range(count):
        x=-width/2+.13+i*(width-.26)/(count-1); top=1.50+rng.uniform(-.08,.08)
        mesh.box((x,(top-.15)/2+.15,-.025),(.105,top-.15,.055),'WoodGrey' if i%4 else 'WoodDark',yaw=rng.uniform(-.035,.035))
        mesh.poly([(x-.052,top,-.054),(x+.052,top,-.054),(x,top+.06,-.054)],'WoodGrey')
        if lod==0:
            for y in (.43,1.20):mesh.box((x,y,-.058),(.018,.018,.008),'IronRust')
    if gate:
        for sign in (-1,1):
            mesh.beam((sign*.06,.38,.14),(sign*(width/2-.10),1.26,.14),.075,.075,'WoodDark')
            for y in (.43,1.20):mesh.box((sign*(width/2-.2),y,-.08),(.35,.04,.04),'IronRust')
        mesh.box((0,.88,-.11),(.24,.07,.10),'IronRust')
    return mesh


def shed(lod:int=0) -> Mesh:
    m=Mesh('shed_timber'); w,d=3.6,3.0
    m.box((0,.10,0),(w+.1,.2,d+.1),'FoundationStone')
    for side in (-1,1):
        for i in range(18 if lod==0 else 6):
            n=18 if lod==0 else 6; x=-w/2+(i+.5)*w/n
            m.box((x,1.22,side*d/2),(w/n-.015,2.04,.09),'WoodGrey' if i%4 else 'WoodDark')
        for i in range(15 if lod==0 else 5):
            n=15 if lod==0 else 5; z=-d/2+(i+.5)*d/n
            m.box((side*w/2,1.22,z),(.09,2.04,d/n-.015),'WoodDark' if i%3 else 'WoodGrey')
    for sign in (-1,1):m.box((sign*.53,1.14,-d/2-.08),(1.03,1.86,.06),'WoodDark')
    for x in (-1.10,0,1.10):m.box((x,1.20,-d/2-.15),(.08,2.05,.10),'WoodGrey')
    m.beam((-1.0,.33,-d/2-.16),(1.0,2.02,-d/2-.16),.10,.08,'WoodGrey')
    corrugated_roof(m,w/2+.2,d+.4,2.28,2.84,'RoofOxide',lod)
    return m


def logs(lod:int=0) -> Mesh:
    m=Mesh('woodpile');rng=random.Random(9)
    for row in range(3):
        for i in range(4-row):
            x=(i-(3-row)/2)*.33; y=.16+row*.29; z=rng.uniform(-.07,.07); r=rng.uniform(.145,.17)
            m.tube((x,y,z-.65),(x,y,z+.65),r,r*.93,'BarkDark',12 if lod==0 else 7)
            for zz in (z-.655,z+.655):
                pts=[(x+math.cos(a*math.tau/12)*r*.90,y+math.sin(a*math.tau/12)*r*.90,zz) for a in range(12)]
                uv=[(.5+math.cos(a*math.tau/12)*.48,.5+math.sin(a*math.tau/12)*.48) for a in range(12)]
                m.poly(pts,'LogEnd',uv,reverse=zz<z)
    return m


def road(lod:int=0) -> Mesh:
    m=Mesh('road_asphalt_12m'); length=12; strips=[(-4.4,-.025,'EarthDry'),(-3.6,.005,'GravelShoulder'),(-3.05,.025,'GravelShoulder'),(-2.8,.035,'AsphaltPatched'),(0,.105,'AsphaltPatched'),(2.8,.035,'AsphaltPatched'),(3.05,.025,'GravelShoulder'),(3.6,.005,'GravelShoulder'),(4.4,-.025,'EarthDry')]
    for i in range(len(strips)-1):
        xa,ya,ma=strips[i]; xb,yb,mb=strips[i+1]; material=mb if i<4 else ma
        tile=MATERIALS[material][4]
        m.poly([(xa,ya,-length/2),(xa,ya,length/2),(xb,yb,length/2),(xb,yb,-length/2)],material,[(xa/tile,-length/tile/2),(xa/tile,length/tile/2),(xb/tile,length/tile/2),(xb/tile,-length/tile/2)])
    return m


def utility_pole() -> Mesh:
    m=Mesh('utility_pole');m.box((0,3.35,0),(.20,6.7,.20),'FoundationStone');m.box((0,6.3,0),(1.45,.12,.12),'IronRust')
    for x in (-.61,0,.61):
        m.tube((x,6.32,0),(x,6.55,0),.035,.035,'IronRust',8)
        for y in (6.42,6.49):m.tube((x,y,0),(x,y+.04,0),.07,.07,'PaintIvory',10)
    return m


def leaf(m:Mesh,p:Vec,direction:Vec,length:float,width:float,mat:str,roll:float) -> None:
    d=unit(direction); ref=(0,1,0) if abs(d[1])<.9 else (1,0,0); u=unit(cross(d,ref)); v=unit(cross(d,u))
    u=add(mul(u,math.cos(roll)),mul(v,math.sin(roll)))
    a=p; b=add(p,mul(d,length)); c=add(add(p,mul(d,length*.45)),mul(u,width*.5)); e=add(add(p,mul(d,length*.45)),mul(u,-width*.5)); center=add(add(p,mul(d,length*.43)),mul(unit(cross(d,u)),width*.10))
    pts=[a,c,b,e];uv=[(.5,0),(0,.45),(.5,1),(1,.45)]
    for i in range(4):
        j=(i+1)%4; tri=[pts[i],center,pts[j]]; tuv=[uv[i],(.5,.43),uv[j]]
        m.poly(tri,mat,tuv);m.poly(tri,mat,tuv,True)


def birch(lod:int=0) -> Mesh:
    m=Mesh('birch_young');rng=random.Random(77);sides=12 if lod==0 else 8
    trunk=[(0,0,0),(.04,2,0),(.17,4.1,.07),(.08,6,.11),(.28,8.1,.02),(.40,9.2,.16)]
    for i in range(len(trunk)-1):m.tube(trunk[i],trunk[i+1],.15*(1-i*.17),.15*(1-(i+1)*.17),'BirchBark',sides)
    tips=[]
    for i in range(23 if lod==0 else 16):
        t=i/(22 if lod==0 else 15);y=3.0+t*5.8;ang=i*2.39996;reach=(1.9*(1-t)+.45)*rng.uniform(.8,1.2)
        a=(.1,y,.06);b=(math.cos(ang)*reach*.65,y+.6,math.sin(ang)*reach*.65);c=(math.cos(ang)*reach,y+.35,math.sin(ang)*reach)
        m.tube(a,b,.044*(1-t)+.01,.022,'BirchBark',7);m.tube(b,c,.022,.007,'BarkDark',6)
        for j in range(4):
            angle=ang+(-.8+j*.53);end=add(c,(math.cos(angle)*rng.uniform(.25,.65),rng.uniform(-.45,.50),math.sin(angle)*rng.uniform(.25,.65)))
            m.tube(b,end,.012,.003,'BarkDark',5);tips.append(end)
    for p in tips:
        for j in range(38 if lod==0 else 15):
            az=rng.random()*math.tau;rr=math.sqrt(rng.random())*.65; yy=rng.uniform(-.5,.55)
            pos=add(p,(math.cos(az)*rr,yy,math.sin(az)*rr));direction=unit((rng.uniform(-1,1),rng.uniform(-.4,.8),rng.uniform(-1,1)))
            leaf(m,pos,direction,rng.uniform(.12,.21)*(1 if lod==0 else 1.32),rng.uniform(.075,.13)*(1 if lod==0 else 1.32),'LeafBirch' if rng.random()<.72 else 'LeafLight',rng.random()*math.tau)
    return m


def shrub(lod:int=0) -> Mesh:
    m=Mesh('shrub_wild');rng=random.Random(331);tips=[]
    for i in range(13 if lod==0 else 8):
        a=(rng.uniform(-.15,.15),0,rng.uniform(-.15,.15));ang=i*2.4;b=(math.cos(ang)*rng.uniform(.4,.8),rng.uniform(1,1.6),math.sin(ang)*rng.uniform(.4,.8))
        m.tube(a,b,.025,.004,'BarkDark',7)
        for j in range(3):
            t=(j+1)/3; q=add(mul(a,1-t),mul(b,t));end=add(q,(rng.uniform(-.4,.4),rng.uniform(.1,.35),rng.uniform(-.4,.4)));m.tube(q,end,.009,.002,'BarkDark',5);tips.append(end)
    for p in tips:
        for j in range(30 if lod==0 else 13):
            pos=add(p,(rng.uniform(-.32,.32),rng.uniform(-.25,.25),rng.uniform(-.32,.32)))
            leaf(m,pos,unit((rng.uniform(-1,1),rng.uniform(-.5,.6),rng.uniform(-1,1))),rng.uniform(.13,.22),rng.uniform(.07,.11),'LeafShrub',rng.random()*math.tau)
    return m


def grass(lod:int=0) -> Mesh:
    m=Mesh('grass_verge');rng=random.Random(92)
    for i in range(125 if lod==0 else 40):
        angle=rng.random()*math.tau;r=math.sqrt(rng.random())*.62;x,z=math.cos(angle)*r,math.sin(angle)*r
        h=rng.uniform(.19,.65);az=rng.random()*math.tau;w=rng.uniform(.012,.03);dx,dz=math.cos(az),math.sin(az);bend=rng.uniform(.05,.18)
        pts=[(x-dx*w,0,z-dz*w),(x+dx*w,0,z+dz*w),(x+dx*w*.4+dz*bend*.3,h*.55,z+dz*w*.4+dx*bend*.3),(x+dz*bend,h,z+dx*bend),(x-dx*w*.4+dz*bend*.3,h*.55,z-dz*w*.4+dx*bend*.3)]
        uv=[(0,0),(1,0),(1,.55),(.5,1),(0,.55)];mat='GrassDry' if i%3==0 else 'GrassGreen'
        m.poly(pts,mat,uv);m.poly(pts,mat,uv,True)
    # Семенные метёлки придают обочине нерегулярный верхний контур.
    if lod==0:
        for i in range(11):
            x,z=rng.uniform(-.5,.5),rng.uniform(-.5,.5);h=rng.uniform(.6,.9)
            m.beam((x,0,z),(x+.06,h,z+.03),.008,.008,'GrassDry')
            for j in range(4):leaf(m,(x+.03,h-.15+j*.05,z+.02),(rng.uniform(-1,1),.5,rng.uniform(-1,1)),.07,.025,'GrassDry',rng.random()*math.tau)
    return m


def collision(name:str,kind:str,size:Vec) -> Mesh:
    m=Mesh(name)
    if kind=='house':
        w,h,d=size
        m.box((0,.24,0),(w+.12,.48,d+.12),'FoundationStone')
        for sign in (-1,1):
            m.box((0,h/2,sign*d/2),(w,h,.26),'WoodDark')
            m.box((sign*w/2,h/2,0),(.26,h,d),'WoodDark')
        for i in range(3):m.box((0,.08+i*.13,-d/2-.72+i*.17),(1.55,.16,.85-i*.17),'FoundationStone')
    elif kind=='fence':m.box((0,.83,0),(size[0]+.17,1.66,.20),'WoodDark')
    elif kind=='trunk':m.tube((0,0,0),(.1,3,0),.17,.12,'BarkDark',8)
    else:m.box((0,size[1]/2,0),size,'WoodDark')
    return m


def main() -> None:
    parser=argparse.ArgumentParser();parser.add_argument('--part',choices=['all','architecture','vegetation'],default='all');parser.add_argument('--textures',action='store_true');args=parser.parse_args()
    if args.textures:materials(ROOT/'textures')
    specs=[]
    if args.part in ('all','architecture'):
        for i,label in enumerate(('cottage_ivory','cottage_sage','cottage_clay')):
            specs.append((label,'architecture',lambda lod,i=i,label=label:house(label,i,lod),('house',[(9,3.35,7.2),(10.2,3.45,6.8),(7.2,3.15,6)][i])))
        specs += [('fence_picket_4m','fence',lambda lod:fence('fence_picket_4m',False,lod),('fence',(4,1.66,.2))),('gate_closed_34m','fence',lambda lod:fence('gate_closed_34m',True,lod),('fence',(3.4,1.66,.2))),('shed_timber','architecture',shed,('box',(3.7,2.3,3.1))),('woodpile','prop',logs,('box',(1.4,.85,1.35))),('road_asphalt_12m','road',road,None),('utility_pole','prop',lambda lod:utility_pole(),('box',(.22,6.7,.22)))]
    if args.part in ('all','vegetation'):
        specs += [('birch_young','tree',birch,('trunk',(.3,3,.3))),('shrub_wild','shrub',shrub,None),('grass_verge','grass',grass,None)]
    report=[]
    for name,category,build,col in specs:
        obj={'id':name,'category':category,'lods':[],'collision':None}
        for lod in (0,1):obj['lods'].append(build(lod).save(ROOT/'models'/f'{name}_LOD{lod}.obj'))
        if col:obj['collision']=collision(name+'_COL',col[0],col[1]).save(ROOT/'models'/f'{name}_COL.obj')
        report.append(obj)
    (ROOT/f'geometry-{args.part}.json').write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n',encoding='utf8')
    print(json.dumps({'assets':len(report),'lod0_triangles':sum(o['lods'][0]['triangles'] for o in report),'exports':str(ROOT/'models')},ensure_ascii=False))


if __name__=='__main__':main()
