#!/usr/bin/env python3
"""v5.2: offline CC0 PBR calibration, source-aware masks; writes only this delivery."""
import hashlib
import json
import math
import shutil
from pathlib import Path
from PIL import Image, ImageFilter, ImageStat, ImageDraw, ImageFont

ROOT=Path(__file__).resolve().parents[5]
OUT=Path(__file__).resolve().parents[1]
PARENT=OUT.parent/'environment-detail-v5-1'
V5=OUT.parent/'environment-detail-v5'
V4=OUT.parent/'environment-detail-v4'
ENV=OUT.parent/'environment'
TEX=OUT/'textures'
TILE=6.75
HEIGHT_SPAN=.030
def clamp(v,a=0,b=1):return max(a,min(b,v))
def smooth(a,b,x):
    t=clamp((x-a)/(b-a));return t*t*(3-2*t)
def blob(x,z,cx,cz,sx,sz):return math.exp(-.5*((x-cx)/sx)**2-.5*((z-cz)/sz)**2)
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def rel(p):return p.relative_to(ROOT).as_posix()
def savejson(p,d):p.write_text(json.dumps(d,ensure_ascii=False,indent=2)+'\n')
def decode(v):
    v=v/255;return v/12.92 if v<=.04045 else ((v+.055)/1.055)**2.4
def encode(v):
    v=clamp(v);return round(255*(12.92*v if v<=.0031308 else 1.055*v**(1/2.4)-.055))
def mean_linear(im):
    hist=[c.histogram() for c in im.convert('RGB').split()]
    return [sum(n*decode(i) for i,n in enumerate(h))/(im.width*im.height) for h in hist]
def blend3(a,b,t):return tuple(x*(1-t)+y*t for x,y in zip(a,b))

TEX.mkdir(exist_ok=True)
vendor=OUT/'vendor/gravel_floor';vendor.mkdir(exist_ok=True)
for name,src in [('info.json',ENV/'vendor/gravel_floor/info.json'),
                 ('files.json',ENV/'vendor/gravel_floor/files.json'),
                 ('gravel_floor_diff_2k.jpg',ENV/'vendor/gravel_floor/gravel_floor_diff_2k.jpg'),
                 ('gravel_floor_disp_2k.png',PARENT/'vendor/gravel_floor/gravel_floor_disp_2k.png')]:
    shutil.copyfile(src,vendor/name)
for src in (PARENT/'vendor/licenses').iterdir():shutil.copyfile(src,OUT/'vendor/licenses'/src.name)
plan=json.loads((vendor/'files.json').read_text())
for p,k,fmt in [(vendor/'gravel_floor_diff_2k.jpg','Diffuse','jpg'),(vendor/'gravel_floor_disp_2k.png','Displacement','png')]:
    original=plan[k]['2k'][fmt]
    assert hashlib.md5(p.read_bytes()).hexdigest()==original['md5']

# The entire scan is enlarged by3: 6.75m for albedo, normal, surface maps and
# displacement. Raw UV0 remains the32m yard atlas. No separate detail UV shift.
photo=Image.open(vendor/'gravel_floor_diff_2k.jpg').convert('RGB')
lum=photo.convert('L',(0.2126,.7152,.0722,0));photo_mean=ImageStat.Stat(lum).mean[0]
chroma=Image.blend(Image.merge('RGB',(lum,lum,lum)),photo,.36)
channels=[]
for c,tint in zip(chroma.split(),[1.045,1,.91]):
    channels.append(c.point(lambda v,t=tint:round(clamp((108+(v-photo_mean)*.92)*t,16,218))))
detail=Image.merge('RGB',tuple(channels));detail.save(TEX/'Ground_PhotoGravel_BaseColor_2048.png')
detailMean=mean_linear(detail)

height=Image.open(vendor/'gravel_floor_disp_2k.png')
h8=height.convert('I').point(lambda v:v/257).convert('L') if height.mode in ['I;16','I'] else height.convert('L')
hist=h8.histogram();total=sum(hist)
def quant(q):
    count=0
    for i,n in enumerate(hist):
        count+=n
        if count>=q*total:return i/255
lo,hi=quant(.025),quant(.975)
filtered=h8.filter(ImageFilter.GaussianBlur(18))
filtered.save(TEX/'Gravel_Displacement_FilteredForMesh_2048.png')
# Physically derived tangent normal, OpenGL +Y. Derivative is with respect to
# metres, from the same .030m displacement range used by the mesh generator.
# Texture rows run toward -V; therefore green uses +row derivative.
hm=h8.filter(ImageFilter.GaussianBlur(.65));hp=hm.load();size=hm.width
span=HEIGHT_SPAN/max(.001,hi-lo);spacing=TILE/size
norm=[]
for y in range(size):
    ym=(y-1)%size;yp=(y+1)%size
    for x in range(size):
        dx=(hp[(x+1)%size,y]-hp[(x-1)%size,y])/255*span/(2*spacing)
        dy=(hp[x,yp]-hp[x,ym])/255*span/(2*spacing)
        length=math.sqrt(dx*dx+dy*dy+1)
        norm.append((round(127.5-127.5*dx/length),round(127.5+127.5*dy/length),round(127.5+127.5/length)))
normal=Image.new('RGB',(size,size));normal.putdata(norm);normal.save(TEX/'Ground_CompactedGrayGravel_Normal.png')
del norm

# Nonperiodic silhouettes come from the saved measured scan, lowpassed at two
# scales. These are scalar material masks; no concept colour/shadow is sampled.
large=h8.filter(ImageFilter.GaussianBlur(58)).resize((256,256))
fine=h8.filter(ImageFilter.GaussianBlur(9)).resize((512,512))
lp=large.load();fp=fine.load()
lstat=ImageStat.Stat(large);fstat=ImageStat.Stat(fine)
lmean=lstat.mean[0]/255;fmean=fstat.mean[0]/255
lstd=max(.001,lstat.stddev[0]/255);fstd=max(.001,fstat.stddev[0]/255)
def measured(x,z):
    a=lp[int((x+18.7)*11.3)%256,int((z+21.9)*10.7)%256]/255-lmean
    b=fp[int((x+19.1)*41.7)%512,int((z+18.3)*39.1)%512]/255-fmean
    return clamp(a/lstd*.50+b/fstd*.20,-1,1)
pools=[(-3.7,-2.4,1.65,.76,.98),(3.8,-1.35,1.85,.95,.99),
       (-.65,.30,1.38,.53,.96),(2.75,1.55,1.10,.59,.99)]
def ground_fields(x,z):
    m=measured(x,z)
    centre=-.4+8.4*clamp((2-z)/18)
    route=math.exp(-.5*((z+6.7)/6.2)**6)
    rut=max(math.exp(-.5*((x-(centre+d))/.30)**2) for d in [-.85,.85])*route
    walk=blob(x,z,-5.8,-1.7,.55,3)*.55
    wet=0;surround=0
    for cx,cz,sx,sz,a in pools:
        r=math.sqrt(((x-cx+.16*m)/sx)**2+((z-cz-.12*m)/sz)**2)
        boundary=1-r+m*.52
        wet=max(wet,a*smooth(-.07,.19,boundary))
        surround=max(surround,.83*clamp((1.65-r+m*.28)/.82))
    damp=clamp(max(surround*.90,rut*.53,walk*.50))
    bare=.88*blob(x,z,-.65,-2.10,1.35,.80)*clamp(.90+m*.24,.65,1.10)
    soil=clamp(max(surround*.90,rut*.78,walk*.66,bare)+m*.07)
    comp=clamp(max(wet*.92,soil*.80,rut*.93,walk))
    wet=max(wet,damp*.28)
    dry=tuple(v*(1+m*.16) for v in (.174,.162,.142))
    colour=blend3(dry,(.124,.095,.065),soil*.85)
    colour=blend3(colour,(.078,.064,.045),damp*.54)
    colour=blend3(colour,(.043,.037,.028),smooth(.52,.96,wet)*.89)
    return comp,damp,soil,clamp(wet),colour

colors=[];masks=[];visible=[]
for py in range(512):
    z=16-(py+.5)*32/512
    for px in range(512):
        x=-16+(px+.5)*32/512
        comp,damp,soil,wet,color=ground_fields(x,z)
        colors.append(tuple(encode(c) for c in color))
        masks.append(tuple(round(v*255) for v in [comp,damp,soil,wet]))
        if -6<=x<=6 and -4<=z<=2:visible.append((comp,damp,soil,wet,color))
macro=Image.new('RGB',(512,512));macro.putdata(colors);macro.save(TEX/'Ground_MacroColor_512.png')
mask=Image.new('RGBA',(512,512));mask.putdata(masks);mask.save(TEX/'Ground_CompactionWetness_512.png')
macroMean=mean_linear(macro)

# Source-aware four-face UV3 atlas: contact soil, splash and opening edges.
# Large worn patches remain local; intact upper plaster does not inherit holes.
worn=Image.open(V4/'textures/Wall_WornPlaster_BaseColor.png').convert('L').filter(ImageFilter.GaussianBlur(16)).resize((512,512))
wp=worn.load();wm=ImageStat.Stat(worn).mean[0]
wallcolors=[];wallmasks=[]
for py in range(1024):
    row=1 if py<512 else 0;h=(1-((py%512)+.5)/512)*5.6
    for px in range(1024):
        col=px//512;u=((px%512)+.5)/512
        face=['front','right','back','left'][row*2+col]
        s=(-10+u*13) if face=='front' else ((4+u*10) if face=='right' else ((3-u*13) if face=='back' else (14-u*10)))
        p=(wp[(px*3+row*71)%512,(py+col*103)%512]-wm)/255
        foot=1-smooth(.12,.78+p*.78,h)
        contact=1-smooth(.05,.36+p*.34,h)
        splash=0;edge=0;drip=0
        if face=='front':
            splash=.84*blob(s,h,2.55,.42,.57,.56)
            for cx,cy,sx,sy,a in [(-6.65,1.20,.16,1.18,.50),(-4.95,1.18,.15,1.14,.43),(-2.28,1.58,.16,1.50,.60),(1.48,1.58,.17,1.50,.69),(-8.4,.92,.77,.25,.65)]:
                edge=max(edge,a*blob(s,h,cx,cy,sx,sy)*(1+p*2))
            for cx,a,length,width in [(2.55,.88,3.0,.17),(-6.6,.40,1.5,.10),(-2.2,.42,1.8,.12),(1.4,.44,2.0,.13)]:
                drip=max(drip,a*math.exp(-.5*((s-cx-p*.12)/width)**2)*smooth(3.8,3.4,h)*smooth(3.55-length,4.1-length,h))
        elif face=='right':
            splash=.50*blob(s,h,4.25,.39,.75,.50)
            drip=.35*math.exp(-.5*((s-4.18-p*.10)/.19)**2)*smooth(3.8,3.4,h)
        else:splash=.16*foot
        eave=math.exp(-.5*((h-3.64)/.17)**2)*.27
        dirt=clamp(.72*foot+.33*contact+splash*.45+edge*.54)
        damp=clamp(.34*foot+splash*.40+drip*.62)
        wear=clamp(.055+foot*.29+contact*.22+splash*.12+edge*.40+p*.05,0,.72)
        streak=clamp(drip+eave)
        value=clamp(1+p*.90-edge*.16-foot*.09,.76,1.10)
        wallcolors.append(tuple(encode(.215*value*t) for t in [1.025,1,.965]))
        wallmasks.append(tuple(round(v*255) for v in [wear,damp,dirt,streak]))
wallcolor=Image.new('RGB',(1024,1024));wallcolor.putdata(wallcolors);wallcolor.save(TEX/'Wall_PhotoWeatheringColor_1024.png')
wallmask=Image.new('RGBA',(1024,1024));wallmask.putdata(wallmasks);wallmask.save(TEX/'Wall_SourceAwareWeatheringMask_1024.png')
wallMean=mean_linear(wallcolor)

fields=json.loads((PARENT/'FIELD_PARAMETERS.json').read_text())
fields.update({'deliveryVersion':'5.2','groundMacroMeanLinearRGB':macroMean,'groundDetailMeanLinearRGB':detailMean,
    'wallColorMeanLinearRGB':wallMean,'detailTile_m':TILE,'heightSpan_m':HEIGHT_SPAN,
    'heightInputQuantiles025_975':[lo,hi],'meshSpacing_m':.125,
    'heightOperation':'Same raw measured displacement quantiles and .030m height range for normal and mesh; mesh Gaussian18px=.0593m sigma; wet/soil/compaction attenuate relief',
    'integrationWaterExclusions':'Intersection x/z±16 with S2water x[-10,0]/z[28,39] is empty; preserve integrator GateApproach water-cut.',
    'visibleCorridorXZ_m':[-6,-4,6,2], 'puddleCentersXZ_m':[[a,b] for a,b,*_ in pools],
    'groundMaskChannels':{'R':'compaction','G':'damp','B':'soil coverage (v5.2, formerly reserved0)','A':'wetness'},
    'normalBasis':'OpenGL tangent normal reconstructed from same saved displacement; horizontal6.75m, vertical.030m; PBR maps all repeat6.75m'})
savejson(OUT/'FIELD_PARAMETERS.json',fields)
groundMaps={'BaseColor':rel(TEX/'Ground_PhotoGravel_BaseColor_2048.png'),'Normal':rel(TEX/'Ground_CompactedGrayGravel_Normal.png'),
            **{k:rel(V4/'textures'/f'Ground_CompactedGrayGravel_{k}.png') for k in ['Roughness','MetallicSmoothness','AO']}}
savejson(OUT/'MATERIAL_OVERRIDES.json',{'ground':{'materialName':'Yard_GravelWet_V5','shader':'DevGame/RealismSample/GroundDetailV5','maps':groundMaps,
    '_TileMeters':TILE,'_BumpScale':.85,'_MacroMean':macroMean,'_DetailMean':detailMean,
    '_AtlasSizeMeters':32,'_AtlasMinMeters':[-16,-16,0,0],'textureScale':[1,1],
    '_MacroTex':rel(TEX/'Ground_MacroColor_512.png'),'_MacroMask':rel(TEX/'Ground_CompactionWetness_512.png')},
    'wall':{'materialName':'Building_WeatheredPlaster_V5','shader':'DevGame/RealismSample/WallWeatheringV5',
    '_WeatheringColor':rel(TEX/'Wall_PhotoWeatheringColor_1024.png'),'_WeatheringMask':rel(TEX/'Wall_SourceAwareWeatheringMask_1024.png'),
    '_WeatheringMean':wallMean,'_WeatheringEnabled':1,'retainExistingCleanWornPBRAndUV3':True}})
calibration={'sourcePhysicalTile_m':2.25,'deliveryPhysicalTile_m':TILE,'horizontalScaleFactor':3,
    'sourcePixels':2048,'delivery_mmPerPixel':1000*TILE/2048,'targetGrainDiameter_m':[.03,.06],
    'targetGrainWidthInSourcePixels':[.03*2048/TILE,.06*2048/TILE],
    'measurement':'9.10–18.20px scan grains map to3–6cm. Calibration of rescaled CC0 scan, not a new surveyed material. Source photograph has mixed grain sizes.',
    'rawHeightQuantiles025_975':[lo,hi],'heightSpan_m':HEIGHT_SPAN,'meshFilterSigma_px':18,'meshFilterSigma_m':18*TILE/2048,
    'visibleCorridorArea_m2':72,'wetAreaOver0_85_m2':sum(v[3]>.85 for v in visible)*.0625**2,
    'soilAreaOver0_55_m2':sum(v[2]>.55 for v in visible)*.0625**2,
    'macroMeanLinearRGB':macroMean,'detailMeanLinearRGB':detailMean,'wallMeanLinearRGB':wallMean,
    'poolCentreSamples':[{'xz_m':[cx,cz],'R_G_B_A':list(ground_fields(cx,cz)[:4]),'linearMacroRGB':ground_fields(cx,cz)[4]} for cx,cz,*_ in pools],
    'status':'Source/data calibration only; no Unity/native view or shader compilation performed'}
savejson(OUT/'CALIBRATION.json',calibration)
savejson(OUT/'PROVENANCE.json',{'date':'2026-10-30','deliveryVersion':'5.2','parentSource':rel(PARENT),
    'credit':'Powered by Poly Haven — https://polyhaven.com','license':'CC0-1.0',
    'gravel':{'id':'gravel_floor','page':'https://polyhaven.com/a/gravel_floor','authors':{'Matterfield':'Photography','Jenelle van Heerden':'Processing'},
    'originalTile_m':2.25,'rescaledTile_m':TILE,'maps':[{'file':rel(p),'sha256':sha(p)} for p in sorted(vendor.iterdir())],
    'retainedSurfaceMapSource':rel(V4/'PROVENANCE.json')},
    'wallSource':{'id':'worn_plaster_wall','author':'Dimitrios Savva','page':'https://polyhaven.com/a/worn_plaster_wall','source':rel(V4/'textures/Wall_WornPlaster_BaseColor.png'),'sha256':sha(V4/'textures/Wall_WornPlaster_BaseColor.png')},
    'ownWork':'DevGame authored source-aware scalar masks and physical displacement-derived normal. No AI texture, concept pixels, painted lighting or screen-space AO.',
    'actualEvidence':{'file':'docs/art/evidence/S3-VIS-final/01-yard.png','sha256':sha(ROOT/'docs/art/evidence/S3-VIS-final/01-yard.png')},
    'licenses':[{'file':rel(p),'sha256':sha(p)} for p in sorted((OUT/'vendor/licenses').iterdir())]})
checks=[]
for p in sorted(TEX.glob('*.png')):
    im=Image.open(p);checks.append({'file':rel(p),'size':im.size,'mode':im.mode,'channelRanges':im.getextrema(),'sha256':sha(p),'bytes':p.stat().st_size})
savejson(OUT/'MAP_CHANNELS.json',{'maps':checks,'groundMacroMeanLinearRGB':macroMean,'groundDetailMeanLinearRGB':detailMean,'wallColorMeanLinearRGB':wallMean})

# Contact sheet is labelled source/data, not a claimed Unity result.
fontpath='/System/Library/Fonts/Supplemental/Arial.ttf'
font=ImageFont.truetype(fontpath,21);small=ImageFont.truetype(fontpath,17)
sheet=Image.new('RGB',(1600,1370),(28,30,31));draw=ImageDraw.Draw(sheet)
draw.text((24,12),'v5.2 • PBR-ИСТОЧНИКИ И МАСКИ • НЕ КАДР ИГРЫ',font=font,fill='white')
def panel(im,xy,title,size=(490,330)):
    x,y=xy;sheet.paste(im.convert('RGB').resize(size,Image.Resampling.LANCZOS),(x,y+30));draw.text((x,y),title,font=small,fill='white')
panel(photo,(24,58),'CC0 gravel_floor • исходный scan2.25м')
crop=detail.crop((600,650,1055,1105))
panel(crop,(554,58),'Тот же scan • crop1.50м при tile6.75м')
panel(normal.crop((600,650,1055,1105)),(1084,58),'Normal из displacement • span30мм')
draw.line((574,382,904,382),fill=(255,220,90),width=4);draw.text((580,354),'1 метр',font=small,fill=(255,220,90))
panel(macro,(24,468),'Цвет atlas32м • sRGB')
panel(Image.merge('RGB',(mask.getchannel('B'),mask.getchannel('G'),mask.getchannel('A'))),(554,468),'R=земля / G=сырость / B=мокрые ядра')
corridor=(int(10/32*512),int(14/32*512),int(22/32*512),int(20/32*512))
panel(macro.crop(corridor),(1084,468),'Видимый x±6 / z−4…2 • цветовой atlas')
panel(wallcolor.crop((0,512,512,1024)),(24,878),'Front: lowpass фотоцвет • UV3')
panel(Image.merge('RGB',(wallmask.getchannel('R'),wallmask.getchannel('B'),wallmask.getchannel('A'))).crop((0,512,512,1024)),(554,878),'Front: R=износ / G=грязь / B=сток')
panel(detail,(1084,878),'Производный albedo • сохранён PBR-source')
draw.text((24,1282),'Все карты грунта и FBX: tile6.75м; atlas32м; mesh0.125м; 16чанков; без collider.',font=font,fill='white')
draw.text((24,1320),'Изменены только новые source-файлы. Влажные участки требуют проверки света/отражений в Unity.',font=small,fill=(220,220,220))
sheet.save(OUT/'CONTACT_SHEET.png')
print('v5.2 maps ready. macroMean=',macroMean,'detailMean=',detailMean,'wallMean=',wallMean)
print('visible wet>0.85 area=',calibration['wetAreaOver0_85_m2'],'soil>0.55=',calibration['soilAreaOver0_55_m2'])
