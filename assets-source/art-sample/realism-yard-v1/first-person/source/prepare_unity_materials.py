"""Детерминированная упаковка документированных PBR каналов; Python3/Pillow.
Вызывать после build_first_person.py. Не перекодирует owner base/normal/UV.
"""
import json
from pathlib import Path
from PIL import Image,ImageChops
OUT=Path(__file__).resolve().parent.parent
REPO=OUT.parents[3]
OWNER=REPO/'assets-source/visual-slice/characters/owner-kolya-v1'
def read(p):return json.loads(p.read_text())
def write(p,d):p.write_text(json.dumps(d,ensure_ascii=False,indent=2)+'\n')
legacy=read(OUT/'MATERIALS.json')
if 'schemaVersion' in legacy:legacy=read(OUT/'SOURCE_MATERIALS.json')
write(OUT/'SOURCE_MATERIALS.json',legacy)
bindings={m['material']:m for m in read(OWNER/'MATERIAL_BINDING.json')['bindings']}
materials=[]
def rel(p):return str(p.relative_to(REPO))
for desc in legacy['materials']:
    name=desc['name'];maps=desc['maps'];owner=name in bindings
    diffuse=maps['base_color' if owner else 'basecolor'];normal=maps['normal'];packed=maps['packed' if owner else 'orm']
    p=Path(packed['absolute_path']);im=Image.open(p).convert('RGBA');channels=dict(zip('RGBA',im.split()))
    if owner:
        b=bindings[name];rough_channel=b['roughness_channel'];metal_channel=b['metallic_channel']
    else:rough_channel='G';metal_channel='B'
    neutral=Image.new('L',im.size,0);smooth=ImageChops.invert(channels[rough_channel])
    output=OUT/'textures'/(name+'_MetallicSmoothness.png')
    Image.merge('RGBA',(channels[metal_channel],neutral,neutral,smooth)).save(output)
    materials.append({'materialName':name,'baseColor':[1,1,1,1],'metallic':1,'roughness':.5,'normalStrength':1 if owner else .28,'alphaMode':'Opaque','maps':{'BaseColor':rel(Path(diffuse['absolute_path'])),'Normal':rel(Path(normal['absolute_path'])),'MetallicSmoothness':rel(output)},'mapColorSpaces':{'BaseColor':'sRGB','Normal':'linear tangent +Y, importer NormalMap','MetallicSmoothness':'linear'},'channelProvenance':{'source':rel(p),'roughness':rough_channel,'metallic':metal_channel,'output':'R=metallic, A=1-roughness; G/B=0; AO neutral1'},'sourceMaps':maps})
materials.extend([{'materialName':'FP_OpticGlass','baseColor':[.04,.20,.16,.24],'metallic':.15,'roughness':.08,'normalStrength':0,'alphaMode':'Transparent','maps':{},'sourceNote':'Blender transmission .88 / IOR1.45. Unity transparent scalar approximation; confirm actual sample.'},{'materialName':'FP_Reticle','baseColor':[1,.01,.001,1],'metallic':0,'roughness':.4,'normalStrength':0,'alphaMode':'Opaque','emissionColor':[5,.02,.005,1],'maps':{}}])
write(OUT/'MATERIALS.json',{'schemaVersion':1,'pathBase':'repo-root','materials':materials,'sourceContract':'SOURCE_MATERIALS.json','wrapMode':'Repeat','notes':['Unity Standard metallic layout Rmetallic/Asmoothness is already generated; never reuse source RMA as a Unity metallic map.','Only source sleeves/gloves slots actually used by extracted arms are included.','No AO was inferred from undocumented source B or alpha.']})
print('Unity materials:',len(materials),'ready-packed maps:',len(materials)-2)
