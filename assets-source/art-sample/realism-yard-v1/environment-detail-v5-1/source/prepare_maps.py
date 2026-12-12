#!/usr/bin/env python3
"""Производные PBR/data-карты v5. Только Pillow; запись только в v5."""
import hashlib
import json
import math
import shutil
from pathlib import Path
from PIL import Image, ImageFilter, ImageStat

ROOT=Path(__file__).resolve().parents[5]
OUT=Path(__file__).resolve().parents[1]
PARENT=OUT.parent/'environment-detail-v5'
TEX=OUT/'textures'
V4=ROOT/'assets-source/art-sample/realism-yard-v1/environment-detail-v4'
ENV=ROOT/'assets-source/art-sample/realism-yard-v1/environment'
TEX.mkdir(parents=True,exist_ok=True)

def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def rel(p):return p.relative_to(ROOT).as_posix()
def savejson(p,d):p.write_text(json.dumps(d,ensure_ascii=False,indent=2)+'\n')
def decode(v):
    v/=255
    return v/12.92 if v<=.04045 else ((v+.055)/1.055)**2.4
def encode(v):
    v=max(0,min(1,v))
    return round(255*(12.92*v if v<=.0031308 else 1.055*v**(1/2.4)-.055))
def blob(x,z,cx,cz,sx,sz):return math.exp(-.5*((x-cx)/sx)**2-.5*((z-cz)/sz)**2)
def clamp(v,a=0,b=1):return max(a,min(b,v))

vendor=OUT/'vendor/gravel_floor'
vendor.mkdir(parents=True,exist_ok=True)
for n in ['info.json','files.json']:
    shutil.copyfile(ENV/'vendor/gravel_floor'/n,vendor/n)
plan=json.loads((vendor/'files.json').read_text())['Displacement']['2k']['png']
height=vendor/'gravel_floor_disp_2k.png'
if not height.exists():
    shutil.copyfile(PARENT/'vendor/gravel_floor/gravel_floor_disp_2k.png',height)
assert height.stat().st_size==plan['size']
assert hashlib.md5(height.read_bytes()).hexdigest()==plan['md5']
licenses=OUT/'vendor/licenses'
licenses.mkdir(exist_ok=True)
for n in ['PolyHaven-license-2026-10-30.html']:
    shutil.copyfile(ENV/'vendor'/n,licenses/n)
shutil.copyfile(V4/'vendor/licenses/CC0-1.0-legalcode-2026-10-22.html',licenses/'CC0-1.0-legalcode-2026-10-22.html')
# Реальное измеренное displacement. Для сетки12,5см фильтруем до
# footprint≈6см; tile-фаза не меняется, новый шум не добавляется.
h=Image.open(height)
assert h.size==(2048,2048)
h8=h.convert('I').point(lambda v:v/257).convert('L') if h.mode in ['I;16','I'] else h.convert('L')
hfiltered=h8.filter(ImageFilter.GaussianBlur(18))
hfiltered.save(TEX/'Gravel_Displacement_FilteredForMesh_2048.png')

# Более читаемая фотографическая вариация без sharpen и без возврата
# жёлтого гравия: 15% исходной chroma, контраст80%, среднее101sRGB8.
photo=Image.open(ENV/'vendor/gravel_floor/gravel_floor_diff_2k.jpg').convert('RGB')
lum=photo.convert('L',(0.2126,.7152,.0722,0));mean=ImageStat.Stat(lum).mean[0]
chroma=Image.blend(Image.merge('RGB',(lum,lum,lum)),photo,.15)
channels=[]
for c,tint in zip(chroma.split(),[1.025,1,.975]):
    channels.append(c.point(lambda v,t=tint:round(clamp((101+(v-mean)*.80)*t,18,205))))
Image.merge('RGB',tuple(channels)).save(TEX/'Ground_PhotoGravel_BaseColor_2048.png')

# Общее поле материала и геометрии; исходная мастерская имеет вход z≈4.
def ground_fields(x,z):
    # Колея заканчивается у пандуса; две полосы вдоль пути машины.
    centre=-.4+8.4*clamp((2-z)/18)
    route=math.exp(-.5*((z+6.7)/6.2)**6)
    rut=max(math.exp(-.5*((x-(centre+d))/.42)**2) for d in [-.85,.85])*route
    # Отдельный привычный проход от калитки: уплотнение, без газона.
    walk=blob(x,z,-5.8,-1.7,.55,3.0)*.5
    broad=1.045+.045*math.sin(x*math.tau/14)*math.cos(z*math.tau/17)
    # Адресный finish actual r2: те же зоны перенесены перед игроком(0,-6),
    # в коридор x±6/z-4…2; размеры/сила и фотографический detail сохранены.
    patches=[(-3.8,-2.6,2.8,2.0,.36),(3.6,-1.8,2.5,1.6,.48),
             (-.6,.2,3.2,1.6,.30),(5.5,1.3,1.4,1.8,.22)]
    damp=max([.02]+[a*blob(x,z,cx,cz,sx,sz) for cx,cz,sx,sz,a in patches])
    # Скопление воды возле реального водостока и три неглубокие зоны.
    pools=[(2.7,1.7,1.15,.65,.86),(-3.8,-2.6,1.7,.85,.82),
           (3.6,-1.8,1.8,.95,.92),(-.6,.2,1.8,.85,.73)]
    # Уплотнение перемещается с теми же зонами; эта R/А карта затем
    # управляет height, normal и wetness без независимого смещения shaderUV.
    pool_compaction=max(.8*a/.92*blob(x,z,cx,cz,sx*1.12,sz*1.15)
                        for cx,cz,sx,sz,a in pools)
    compact=clamp(max(rut,walk,pool_compaction))
    wet=max([damp*.7,compact*.59]+[a*blob(x,z,cx,cz,sx,sz) for cx,cz,sx,sz,a in pools])
    broad-=.30*damp+.13*compact+.21*wet
    # Пыльный промежуток между колеями и более сухие наружные края.
    broad+=.06*blob(x,z,centre,-6.5,.65,5)
    return clamp(compact),clamp(damp),clamp(wet),clamp(broad,.48,1.20)

n=512;color=[];mask=[]
for py in range(n):
    z=16-(py+.5)*32/n
    for px in range(n):
        x=-16+(px+.5)*32/n
        comp,damp,wet,value=ground_fields(x,z)
        color.append(tuple(encode(.19*value*t) for t in [1.035,1,.965]))
        # R=уплотнение, G=сырая почва, B=reserved0, A=wetness.
        mask.append((round(comp*255),round(damp*255),0,round(wet*255)))
im=Image.new('RGB',(n,n));im.putdata(color);im.save(TEX/'Ground_MacroColor_512.png')
im=Image.new('RGBA',(n,n));im.putdata(mask);im.save(TEX/'Ground_CompactionWetness_512.png')
macroMean=[sum(decode(p[c]) for p in color)/(n*n) for c in range(3)]

# Фасадные atlas/maps неизменны; 5.1 меняет только совместимый shader delta.
wallMean=json.loads((PARENT/'FIELD_PARAMETERS.json').read_text())['wallColorMeanLinearRGB']

groundMaps={'BaseColor':rel(TEX/'Ground_PhotoGravel_BaseColor_2048.png'),
            **{k:rel(V4/'textures'/f'Ground_CompactedGrayGravel_{k}.png') for k in ['Normal','Roughness','MetallicSmoothness','AO']}}
savejson(OUT/'MATERIAL_OVERRIDES.json',{'materials':[{'materialName':'Yard_GravelWet','shader':'DevGame/RealismSample/GroundDetailV5',
    'maps':groundMaps,'normalStrength':.7,'tileMeters':2.25,'textureScale':[1,1],
    'macroTexture':rel(TEX/'Ground_MacroColor_512.png'),'macroMaskTexture':rel(TEX/'Ground_CompactionWetness_512.png'),
    'macroMean':macroMean}], 'wall':{'materialName':'Building_WeatheredPlaster','shader':'DevGame/RealismSample/WallWeatheringV5',
    'additionalMaps':{'_WeatheringColor':rel(PARENT/'textures/Wall_PhotoWeatheringColor_1024.png'),
                      '_WeatheringMask':rel(PARENT/'textures/Wall_SourceAwareWeatheringMask_1024.png')},
    'weatheringMean':wallMean,'retainExistingCleanWornPBR':True}})
savejson(OUT/'FIELD_PARAMETERS.json',{'groundMacroMeanLinearRGB':macroMean,'wallColorMeanLinearRGB':wallMean,
    'boundsXZ_m':[-16,-16,16,16],'heightBase_m':-.034,'meshSpacing_m':.125,'detailTile_m':2.25,
    'heightOperation':'filtered measured displacement remapped to1–3cm; compaction/wetness reduce amplitude; no invented noise',
    'staticExclusionsXZ_m':[[-10.25,3.75,3.25,14.25],[-6.65,2.6,-4.95,4.3],[-2.28,1.95,1.48,4.35]],
    'integrationWaterExclusions':'S2 waterBounds must be cut by integrator before placement; no water surfaces produced',
    'wallAtlas':{'front':[0,0],'right':[.5,0],'back':[0,.5],'left':[.5,.5],'tileSizeUV':.5,
                 'heightRange_m':[0,5.6],'channel':'UV3 / Mesh.SetUVs(2), raw; not lightmap UV2'}})
savejson(OUT/'PROVENANCE.json',{'date':'2026-10-30','deliveryVersion':'5.1','parentSource':rel(PARENT),'credit':'Powered by Poly Haven — https://polyhaven.com','license':'CC0-1.0',
    'gravel':{'id':'gravel_floor','page':'https://polyhaven.com/a/gravel_floor',
       'authors':{'Matterfield':'Photography','Jenelle van Heerden':'Processing'},'tileMeters':2.25,
       'displacement':{'file':rel(height),'url':plan['url'],'bytes':height.stat().st_size,'vendorMD5':plan['md5'],'verifiedVendorMD5':True,'sha256':sha(height)},
       'otherPBRProvenance':rel(V4/'PROVENANCE.json')},
    'wallPhotoSource':{'id':'worn_plaster_wall','author':'Dimitrios Savva','source':rel(V4/'textures/Wall_WornPlaster_BaseColor.png'),'sha256':sha(V4/'textures/Wall_WornPlaster_BaseColor.png')},
    'ownWork':'DevGame: data masks related to actual workshop roof/downpipe/door/window/ramp and routes; no concept pixels or screen-space AO',
    'licenses':[{'file':rel(p),'sha256':sha(p)} for p in licenses.iterdir()]})
checks=[]
for p in sorted(TEX.glob('*.png')):
    im=Image.open(p);ext=im.getextrema();bands=im.getbands();ranges=[ext] if len(bands)==1 else ext
    checks.append({'file':rel(p),'size':im.size,'mode':im.mode,'channelRanges':dict(zip(bands,ranges)),'sha256':sha(p),'bytes':p.stat().st_size})
savejson(OUT/'MAP_CHANNELS.json',{'maps':checks,'groundMacroMeanLinearRGB':macroMean,'wallColorMeanLinearRGB':wallMean,
    'status':'Производные data-карты записаны; Unity не запускался'})
print('v5.1 maps ready; displacement MD5 verified; macroMean',macroMean,'wallMean',wallMean)
