from PIL import Image, ImageOps, ImageStat
import json,pathlib,shutil,hashlib
base=pathlib.Path(__file__).resolve().parents[1];src=base/'original/textures';out=base/'textures';out.mkdir(exist_ok=True)
materials=[]
prefix='assets-source/art-sample/realism-yard-v1/vegetation-v3/'
for source,tag,mat,cutout in [('branches','FirBark','TreeV3_Bark',False),('twigs','FirFoliage','TreeV3_Foliage',True)]:
 root='fir_sapling_medium_'+source
 albedo=Image.open(src/(root+'_diff_2k.png')).convert('RGBA')
 if cutout: albedo.putalpha(Image.open(src/(root+'_alpha_2k.png')).convert('L'))
 albedo.save(out/(tag+'_BaseColor_2K.png'))
 for suffix,name in [('nor_gl','Normal'),('ao','AO')]:shutil.copy2(src/(root+'_'+suffix+'_2k.png'),out/(tag+'_'+name+'_2K.png'))
 rough=Image.open(src/(root+'_rough_2k.png'))
 rough8=rough.convert('I').point(lambda v:v/257).convert('L') if rough.mode in ['I;16','I'] else rough.convert('L')
 packed=Image.new('RGBA',(2048,2048),(0,0,0,0));packed.putalpha(ImageOps.invert(rough8))
 packed.save(out/(tag+'_MetallicSmoothness_2K.png'))
 m=dict(materialName=mat,shader='Standard',baseColor=[1,1,1,1],metallic=0,roughness=ImageStat.Stat(rough8).mean[0]/255,normalStrength=1,alphaMode='Cutout' if cutout else 'Opaque',maps={n:prefix+'textures/'+tag+'_'+n+'_2K.png' for n in ['BaseColor','Normal','MetallicSmoothness','AO']},srgb={n:n=='BaseColor' for n in ['BaseColor','Normal','MetallicSmoothness','AO']},normalConvention='OpenGL +Y',metallicChannel='R',smoothnessChannel='A')
 if cutout:m.update(alphaCutoff=.38,doubleSided=True,shadowCasting='TwoSided',notes='BaseColor.a = author alpha; preserve authored branch cards; Standard Cutout needs Cull Off variant or two-sided mesh.')
 materials.append(m)
(base/'MATERIALS.json').write_text(json.dumps(dict(schemaVersion=1,pathBase='repo-root',target='Unity Built-in Standard / Linear',assignment='Exact imported materialName. FBX graph is preview only.',materials=materials),indent=2)+'\n')
print('TEXTURES_READY',len(list(out.glob('*.png'))))
