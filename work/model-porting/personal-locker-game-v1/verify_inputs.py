from pathlib import Path
from PIL import Image,ImageChops
import hashlib,json
r=Path('/Users/vokinsilok/DevGame');p=Path(__file__).parent;s=r/'assets-source/model-production/personal-locker-game-v1';d=r/'apps/unity/DevGame/Assets/DevGame/Content/ZoneV01/Props/PersonalLockerGameV1'
sha=lambda f:hashlib.sha256(f.read_bytes()).hexdigest()
m=json.loads((s/'MANIFEST.json').read_text());assert sha(s/'MANIFEST.json')=='a9c7f673bceacbabe87e5a0d8fae7ad81126b483e5a5654fa0513db787ba7081'
assert all(sha(s/f)==v['sha256'] for f,v in m['files'].items())
for folder in ['textures','export']:
 for f in (s/folder).iterdir():assert sha(f)==sha(d/folder/f.name)
metal=Image.open(s/'textures/Paint_v2_Metallic.png').convert('RGB').getchannel('R');rough=Image.open(s/'textures/Paint_v2_Roughness.png').convert('RGB').getchannel('R');zero=Image.new('L',metal.size,0);expected=Image.merge('RGBA',(metal,zero,zero,ImageChops.invert(rough)));assert expected.tobytes()==Image.open(d/'Derived/Paint_MetalSmooth.png').convert('RGBA').tobytes()
v=json.loads((p/'validation.json').read_text());errors=[]
for sample in v['samples']:
 x,y=sample['x'],sample['y'];e=expected.getpixel((x,expected.height-1-y));errors.extend(abs(sample[k]-value/255) for k,value in zip('rgba',e))
assert max(errors)<1e-6
baseline=json.loads((p/'baseline.json').read_text())['files'];changes=[name for name,value in baseline.items() if not (r/name).exists() or sha(r/name)!=value];assert not changes,changes
result={'sourceFiles':len(m['files']),'copiedExportTexturesByteEqual':True,'packedFullPixelsEqual':True,'GPUmaxError':max(errors),'protectedFiles':len(baseline),'changes':changes};(p/'input-final-check.json').write_text(json.dumps(result,indent=2));print(result)
