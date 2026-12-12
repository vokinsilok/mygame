"""Перепаковка известных каналов CC0; авторские RGB/UV не изменяются."""
from pathlib import Path
from PIL import Image,ImageOps
import json,math
OUT=Path(__file__).resolve().parent.parent
VENDOR=OUT.parent/'vendor/stein-m700/extracted/Assets'
packed=Image.open(VENDOR/'T_SniperR700_MAOR.png').convert('RGB')
r,g,b=packed.split();zero=Image.new('L',packed.size,0)
Image.merge('RGBA',(r,zero,zero,b)).save(OUT/'textures/T_M700_MetallicSmoothness.png')
Image.merge('RGB',(g,g,g)).save(OUT/'textures/T_M700_AO.png')
normal=Image.open(VENDOR/'T_SniperR700_N.png').convert('RGB')
nr,ng,nb=normal.split()
Image.merge('RGB',(nr,ImageOps.invert(ng),nb)).save(OUT/'textures/T_M700_Normal_YFlip_Candidate.png')
px=normal.load()
def slope(x,y,c):
    p=px[x,y];return (p[c]-127.5)/max(p[2]-127.5,38.25)
regions={'wood_checkering':(900,1300,150,600),'receiver_details':(240,470,1180,1840),'bolt_detail':(640,900,940,1450),'buttplate':(820,1500,60,270)}
scores={}
for name,(y0,y1,x0,x1) in regions.items():
    unchanged=flipped=0;n=0
    for y in range(y0+1,y1-1,2):
        for x in range(x0+1,x1-1,2):
            dx=(slope(x,y+1,0)-slope(x,y-1,0))*.5
            dy=(slope(x+1,y,1)-slope(x-1,y,1))*.5
            if .008<abs(dx)+abs(dy)<.35:
                unchanged+=abs(dx+dy);flipped+=abs(dx-dy);n+=1
    scores[name]={'sourceCropXY':[x0,y0,x1,y1],'sampleCount':n,'unchangedMixedDerivativeResidual':unchanged/n,'greenFlipMixedDerivativeResidual':flipped/n}
(OUT/'source/normal-comparison.json').write_text(json.dumps({'status':'Both normal conventions must be visually compared. Mixed derivative scores are supporting evidence only; UV seams and non-height-field baked normals can violate integrability. No assumption from Unreal package name.','normalSource':'T_SniperR700_N.png','candidates':['original','G=255-G derivative'],'heightFieldComparison':scores},ensure_ascii=False,indent=2)+'\n')
print('M700_MATERIAL_CHANNELS_READY')
