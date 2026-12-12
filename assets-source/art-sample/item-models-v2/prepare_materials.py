"""Own labels and portable PBR derivatives of two locally licensed CC0 photosets."""
from pathlib import Path
import hashlib, json, random
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

OUT=Path(__file__).resolve().parent; ROOT=OUT.parents[2]; TEX=OUT/'textures'; TEX.mkdir(parents=True,exist_ok=True)
FAB=ROOT/'assets-source/visual-slice/characters/cloth-study-v1'
MET=ROOT/'assets-source/visual-slice/environment/realism-v1-r6'
FONT=ROOT/'assets-source/ui/UI-001/approved-runtime-v1/Runtime/Resources/DevGamePresentation/RobotoCondensed-SemiBold.ttf'
N=1024; INPUTS={}; mats=[]
def read(path,mode='RGB'):
    path=Path(path); INPUTS[str(path.relative_to(ROOT))]=hashlib.sha256(path.read_bytes()).hexdigest()
    return np.asarray(Image.open(path).convert(mode).resize((N,N),Image.Resampling.LANCZOS)).astype(np.float32)/255
def save(name,a):
    Image.fromarray(np.uint8(np.clip(a,0,1)*255)).save(TEX/name,optimize=True)
def add(name,color,rough,metal,normal,ao,alpha=1):
    color=np.broadcast_to(color,(N,N,3)).copy();rough=np.broadcast_to(rough,(N,N));metal=np.broadcast_to(metal,(N,N));alpha=np.broadcast_to(alpha,(N,N))
    save(name+'_BaseColor.png',np.dstack((color,alpha)))
    save(name+'_MetallicSmoothness.png',np.dstack((metal,np.zeros((N,N)),np.zeros((N,N)),1-rough)))
    mats.append({'name':name,'maps':{'BaseColor':'textures/'+name+'_BaseColor.png','Normal':'textures/'+normal,'MetallicSmoothness':'textures/'+name+'_MetallicSmoothness.png','AO':'textures/'+ao},'normalStrength':.70 if normal.startswith('Fabric') else .16,'tileMetres':.40 if normal.startswith('Fabric') else .25,'alphaMode':'Opaque','ior':1.45,'transmission':0})
fab=read(FAB/'textures/Cloth_Denim_BaseColor.jpg');fr=read(FAB/'textures/Cloth_Denim_Roughness.jpg','L');fa=read(FAB/'textures/Cloth_Denim_AO.jpg','L');fn=read(FAB/'textures/Cloth_Denim_NormalGL.png')
mc=read(MET/'textures/rusty_metal_02_BaseColor.png');mr=read(MET/'textures/rusty_metal_02_Roughness.png','L');mn=read(MET/'textures/rusty_metal_02_Normal.png');ma=read(MET/'textures/rusty_metal_02_AO.png','L')
fl=fab.mean(2); ml=mc.mean(2);fl=np.clip((fl-np.mean(fl))/max(float(fl.std()),.001)*.12+1,.55,1.5); ml=(ml-np.mean(ml))*.55+1
save('Fabric_NormalGL.png',fn);save('Fabric_AO.png',fa);save('Metal_NormalGL.png',mn);save('Metal_AO.png',ma)
flat=np.zeros((N,N,3));flat[:]=(.5,.5,1);save('Fine_NormalGL.png',flat);save('Neutral_AO.png',np.ones((N,N)))
for name,tint in [('CanvasOlive',(0.30,.32,.22)),('CanvasRed',(.39,.105,.075)),('Webbing',(.105,.12,.085)),('Gauze',(.79,.77,.65)),('Thread',(.49,.46,.32))]:
    add(name,fl[...,None]*tint,.68+.24*fr,0,'Fabric_NormalGL.png','Fabric_AO.png')
rng=np.random.default_rng(711);noise=rng.normal(0,.009,(N,N))
wear=Image.new('L',(N,N));d=ImageDraw.Draw(wear);rr=random.Random(711)
for _ in range(1100):
    x,y=rr.randrange(N),rr.randrange(N);length=rr.randrange(2,32);d.line((x,y,x+length,y+rr.randrange(-2,3)),fill=rr.randrange(60,240),width=1)
wear=np.asarray(wear).astype(np.float32)/255
steel=np.clip(ml[...,None]*np.array([.52,.55,.57])+wear[...,None]*.18,0,1)
add('Steel',steel,.26+.28*mr,.9,'Metal_NormalGL.png','Metal_AO.png')
paint=ml[...,None]*np.array([.19,.23,.13]);paint=paint*(1-wear[...,None]) + steel*wear[...,None]
add('PaintOlive',paint,.42+.25*mr,.05+.8*wear,'Metal_NormalGL.png','Metal_AO.png')
poly=(.85+ml*.15+noise)[...,None]*np.array([.055,.062,.058]);add('Polymer',poly,.48+.15*mr,0,'Metal_NormalGL.png','Metal_AO.png');mats[-1]['normalStrength']=.065
rubber=(1+noise)[...,None]*np.array([.025,.029,.027]);add('Rubber',rubber,.75+.1*mr,0,'Fine_NormalGL.png','Neutral_AO.png')
add('PET',np.ones((N,N,3))*np.array([.43,.62,.66]),.18+.11*mr,0,'Fine_NormalGL.png','Neutral_AO.png',alpha=.72);mats[-1].update(alphaMode='Blend',ior=1.47,transmission=.62,normalStrength=.03)
add('WaterLiquid',np.ones((N,N,3))*np.array([.59,.75,.77]),.08,0,'Fine_NormalGL.png','Neutral_AO.png',alpha=.82);mats[-1].update(alphaMode='Blend',ior=1.333,transmission=.85)
def label(name,brand,title,subtitle,bg,accent):
    base=np.ones((N,N,3))*np.array(bg)/255; grain=1+(ml-1)*.16+noise*.55;base*=grain[...,None]
    im=Image.fromarray(np.uint8(np.clip(base,0,1)*255)).convert('RGBA');dr=ImageDraw.Draw(im)
    dr.rectangle((25,25,998,998),outline=accent,width=12);dr.rectangle((42,45,982,210),fill=accent)
    f=lambda s:ImageFont.truetype(str(FONT),s)
    def center(text,y,size,fill):
        box=dr.textbbox((0,0),text,font=f(size));dr.text(((N-box[2]+box[0])/2,y),text,font=f(size),fill=fill)
    center(brand,61,110,(235,225,194));center(title,300,92,accent);center(subtitle,440,54,accent)
    dr.line((100,570,924,570),fill=accent,width=5);center('ПОЛЕВОЙ ЗАПАС',610,47,accent);center('СЕРИЯ 04  •  ПАРТИЯ 26',690,39,accent)
    for i in range(110):
        x=125+i*7;w=2 if i%3 else 4;dr.rectangle((x,795,x+w,892 if i%4 else 915),fill=accent)
    center('ЗАСТАВА / СНАБЖЕНИЕ',937,27,accent)
    arr=np.asarray(im).copy();alpha=np.full((N,N),255,dtype=np.uint8)
    for _ in range(850):
        x,y=rr.randrange(N),rr.randrange(N);length=rr.randrange(2,19)
        alpha[y:y+rr.randrange(1,3),x:min(x+length,N)]=rr.randrange(45,190)
    yy,xx=np.mgrid[0:N,0:N];edge=np.minimum.reduce([xx,yy,N-1-xx,N-1-yy]);alpha[edge<3]=0
    arr[:,:,3]=alpha;Image.fromarray(arr).save(TEX/(name+'_BaseColor.png'),optimize=True)
    save(name+'_MetallicSmoothness.png',np.dstack((np.zeros((N,N)),np.zeros((N,N)),np.zeros((N,N)),np.ones((N,N))*.28)))
    mats.append({'name':name,'maps':{'BaseColor':'textures/'+name+'_BaseColor.png','Normal':'textures/Fine_NormalGL.png','MetallicSmoothness':'textures/'+name+'_MetallicSmoothness.png','AO':'textures/Neutral_AO.png'},'normalStrength':0,'tileMetres':None,'alphaMode':'Clip','ior':1.45,'transmission':0,'authoredLabel':True})
label('FoodLabel','ЗАСТАВА','ГОВЯДИНА','РАЦИОН / 400 г',(191,177,129),(63,67,43,255))
label('WaterLabel','ИСТОК','ПИТЬЕВАЯ ВОДА','1 л / ПОЛЕВОЙ РЕЗЕРВ',(182,193,183),(39,68,74,255))
label('BandageLabel','ЗАСТАВА','ПЕРЕВЯЗЬ','БИНТ / 5 м × 10 см',(208,199,165),(73,79,62,255))
label('RepairLabel','ЗАСТАВА','РЕМКОМПЛЕКТ','РК-04 / ИНСТРУМЕНТ',(180,161,107),(40,43,35,255))
label('AidLabel','ЗАСТАВА','ПОМОЩЬ','АПТЕЧКА / П-01',(183,174,145),(99,42,33,255))
INPUTS[str(FONT.relative_to(ROOT))]=hashlib.sha256(FONT.read_bytes()).hexdigest()
for p in [FAB/'PROVENANCE.json',MET/'BUCKET_PROVENANCE_R6.json']:
    INPUTS[str(p.relative_to(ROOT))]=hashlib.sha256(p.read_bytes()).hexdigest()
(OUT/'MATERIALS.json').write_text(json.dumps({'schemaVersion':2,'pathBase':'this-directory','mapsConvention':'BaseColor sRGB RGBA; NormalGL linear; MS linear R=metallic A=smoothness; AO linear','materials':mats},ensure_ascii=False,indent=2)+'\n')
(OUT/'SOURCE_SHA256.json').write_text(json.dumps(INPUTS,ensure_ascii=False,indent=2)+'\n')
print('MATERIALS_READY',len(mats))
