"""Матовые ткань/кожа: адресная roughness-коррекция с прежним UV-рисунком."""
from pathlib import Path
from PIL import Image
import json
OUT=Path(__file__).resolve().parent.parent;REPO=OUT.parents[3];V3=OUT.parent/'first-person-v3'
data=json.loads((V3/'MATERIALS.json').read_text());report=[]
settings={'MI_tor_ban_01_a_01':('Fabric',.74,.20,.55),'MI_thr_01_a':('Fabric',.74,.20,.55),'MI_han_01_a_01':('Skin',.42,.25,.75),'MI_glo_gen_01_a_01':('Gloves',.58,.30,.75)}
for e in data['materials']:
    if e['materialName'] not in settings:continue
    label,floor,variation,strength=settings[e['materialName']]
    src=REPO/e['maps']['MetallicSmoothness'];im=Image.open(src).convert('RGBA');alpha=im.getchannel('A')
    # Preserve location/order of the original roughness features; remove wet
    # plastic gloss from dielectric cloth, suede/leather and skin separately.
    lut=[round((1-floor-variation*(1-v/255))*255) for v in range(256)]
    newalpha=alpha.point(lut);zero=Image.new('L',im.size,0);dest=OUT/'textures'/('FPv4_'+label+'_MetallicSmoothness.png')
    Image.merge('RGBA',(zero,zero,zero,newalpha)).save(dest)
    e['maps']=dict(e['maps']);e['maps']['MetallicSmoothness']=str(dest.relative_to(REPO));e['metallic']=0;e['roughness']=floor+variation*.5;e['normalStrength']=strength
    report.append({'materialName':e['materialName'],'source':str(src.relative_to(REPO)),'output':str(dest.relative_to(REPO)),'sourceSmoothnessRange':list(alpha.getextrema()),'outputSmoothnessRange':list(newalpha.getextrema()),'roughnessFormula':f'{floor}+{variation}*sourceRoughness','normalStrength':strength,'metallic':0,'sourceUVColorNormalUnchanged':True})
data['sourceContract']='HANDOFF.md';data['notes']=['Оружие M700, его shader/maps и каналы из frozen v3 сохранены.','Arm roughness remap отделяет матовую ткань, потёртую кожу перчаток и кожу пальцев; source UV/color/normal разрешение не менялись.','Normal/MS/AO linear, BaseColor sRGB; Standard MS.R=metal,MS.A=1-roughness.']
(OUT/'MATERIALS.json').write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n')
(OUT/'source/material-adjustments.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print('V4_MATTE_MATERIALS_READY')
