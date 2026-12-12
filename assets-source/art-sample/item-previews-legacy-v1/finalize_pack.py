"""Package metadata/contact sheet and bounded image validation; no Unity."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
import json, hashlib

OUT=Path(__file__).resolve().parent;ROOT=OUT.parents[2]
ITEMS=[('Rifle',1),('Magazine',2),('Torso',4),('Pants',5),('Boots',6),('Backpack',7),('Knife',8),('Saline',20)]
FONT=ROOT/'assets-source/ui/UI-001/approved-runtime-v1/Runtime/Resources/DevGamePresentation/RobotoCondensed-SemiBold.ttf'
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def J(p,value):p.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n')

report=json.loads((OUT/'RENDER_REPORT.json').read_text())
sheet=Image.new('RGB',(1400,740),(20,27,24));draw=ImageDraw.Draw(sheet)
font=ImageFont.truetype(str(FONT),26);sprites=[];qa=[]
for i,(name,template) in enumerate(ITEMS):
    path=OUT/'icons'/f'{name}.png';im=Image.open(path)
    if im.mode!='RGBA' or im.size!=(512,512):raise ValueError('PNG_FORMAT '+name)
    alpha=im.getchannel('A');bounds=alpha.point(lambda a:255 if a>16 else 0).getbbox()
    if not bounds or min(bounds[:2])<10 or max(bounds[2:])>502:raise ValueError('PNG_EDGE '+name)
    for edge in [(0,0,512,1),(0,511,512,512),(0,0,1,512),(511,0,512,512)]:
        if alpha.crop(edge).getextrema()!=(0,0):raise ValueError('PNG_BORDER '+name)
    qa.append({'itemType':name,'size':[512,512],'mode':'RGBA','alpha16Bounds':bounds,'transparentBorder':True,'nativeVerified':False})
    sprites.append({'itemType':name,'templateId':template,'path':f'icons/{name}.png','sha256':sha(path)})
    x=i%4*350;y=i//4*370
    draw.rectangle((x+10,y+10,x+339,y+325),fill=(40,47,42),outline=(75,88,76))
    thumb=im.copy();thumb.thumbnail((308,308));sheet.paste(thumb,(x+21+(308-thumb.width)//2,y+14+(308-thumb.height)//2),thumb)
    draw.text((x+18,y+332),f'{template} / {name}',font=font,fill=(230,234,222))
sheet.save(OUT/'CONTACT_SHEET.png')
J(OUT/'IMAGE_QA.json',qa)
J(OUT/'IMPORT.json',{'schemaVersion':1,'pack':'item-previews-legacy-v1','sprites':sprites})
J(OUT/'ICONS.json',{'schemaVersion':1,'spriteSize':[512,512],'nativeVerified':False,'items':[dict(s,source=report[s['itemType']]) for s in sprites]})

source_hashes=json.loads((OUT/'SOURCE_SHA256.json').read_text())
dependencies=[FONT,
 ROOT/'assets-source/ui/UI-001/approved-runtime-v1/Runtime/Resources/DevGamePresentation/OFL.txt',
 ROOT/'assets-source/visual-slice/characters/cloth-study-v1/vendor/licenses/CC0-1.0-Universal.txt',
 ROOT/'assets-source/art-sample/item-models-v2/PROVENANCE.json',
 ROOT/'assets-source/visual-slice/environment/realism-v1-r7/PROVENANCE_R7.json',
 ROOT/'assets-source/visual-slice/environment/realism-v1-r5/PASSPORT.md',
 ROOT/'assets-source/visual-slice/characters/cloth-study-v1/PROVENANCE.json']
for p in dependencies:
    if not p.is_file():raise FileNotFoundError(p)
    source_hashes[str(p.relative_to(ROOT))]=sha(p)
J(OUT/'SOURCE_SHA256.json',source_hashes)
for path,expected in source_hashes.items():
    if sha(ROOT/path)!=expected:raise ValueError('SOURCE_CHANGED '+path)

importer=ROOT/'apps/unity/DevGame/Assets/DevGame/S1/Editor/S3LegacyItemPreviews.cs'
text=importer.read_text();manifest_sha=sha(OUT/'IMPORT.json')
import re
text=re.sub(r'const string FrozenManifestSha256 = "[^"]+";',f'const string FrozenManifestSha256 = "{manifest_sha}";',text)
importer.write_text(text)
J(OUT/'IMPORTER_SHA256.json',{'path':str(importer.relative_to(ROOT)),'sha256':sha(importer),'metaSha256':sha(importer.with_suffix('.cs.meta')),'manifestSha256':manifest_sha})
files=[p for p in OUT.rglob('*') if p.is_file() and p.name!='SHA256SUMS' and p.suffix not in ['.log','.blend1'] and '__pycache__' not in p.parts]
(OUT/'SHA256SUMS').write_text(''.join(f'{sha(p)}  {p.relative_to(OUT)}\n' for p in sorted(files)))
print('LEGACY_PACK_READY sprites=8 source_sha=verified native=not_verified manifest='+manifest_sha)
