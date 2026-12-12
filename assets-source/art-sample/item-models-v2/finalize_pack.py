"""Create the source handoff, image contact sheet and exact hash manifest."""
from pathlib import Path
import json,hashlib,shutil,re
from PIL import Image,ImageDraw,ImageFont

OUT=Path(__file__).resolve().parent;ROOT=OUT.parents[2]
ORDER=['Food','Water','Bandage','Medkit','RepairKit','ArmorVest','Helmet','M700','Ammo308']
ROWS=json.loads((OUT/'MODELS.json').read_text());source=json.loads((OUT/'SOURCE_SHA256.json').read_text());entries=[];qa=[]
enum_path=ROOT/'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Inventory.cs';body=re.search(r'enum S1ItemTemplate\s*:\s*byte\s*\{([^}]+)',enum_path.read_text()).group(1);ids={};next_id=0
for token in body.split(','):
    parts=token.strip().split('=')
    if len(parts)==2:next_id=int(parts[1])
    ids[parts[0].strip()]=next_id;next_id+=1
FONT=ROOT/'assets-source/ui/UI-001/approved-runtime-v1/Runtime/Resources/DevGamePresentation/RobotoCondensed-SemiBold.ttf'
sheet=Image.new('RGB',(1152,1236),(30,33,34));draw=ImageDraw.Draw(sheet);font=ImageFont.truetype(str(FONT),23)
for i,name in enumerate(ORDER):
    row=ROWS[name]
    if row['templateId']!=ids[name]:raise ValueError(name+' enum changed')
    path=OUT/row['png'];im=Image.open(path)
    if im.mode!='RGBA' or im.size!=(512,512):raise ValueError(name+' format')
    alpha=im.getchannel('A');hist=alpha.histogram();edge=max(alpha.crop(b).getextrema()[1] for b in [(0,0,512,1),(0,511,512,512),(0,0,1,512),(511,0,512,512)])
    if hist[0]==0 or edge>10:raise ValueError(name+' transparent border')
    entry={'itemType':name,'templateId':row['templateId'],'png':row['png'],'sha256':hashlib.sha256(path.read_bytes()).hexdigest(),'status':'source_preview_ready','source':row['source'],'runtimeImported':False,'inGameVerified':False}
    if 'fbx'in row:entry['fbx']=row['fbx']
    entries.append(entry);qa.append({'itemType':name,'size':[512,512],'mode':'RGBA','transparentPixels':hist[0],'borderMaximumAlpha':edge,'alpha128Bounds':alpha.point(lambda x:255 if x>=128 else 0).getbbox()})
    x=(i%3)*384;y=(i//3)*412;small=im.resize((384,384),Image.Resampling.LANCZOS);sheet.paste(small,(x,y),small);draw.text((x+14,y+382),name+' / '+str(row['templateId']),font=font,fill=(221,224,215))
sheet.save(OUT/'CONTACT_SHEET.png',optimize=True)
J=lambda p,v:p.write_text(json.dumps(v,ensure_ascii=False,indent=2)+'\n')
J(OUT/'ICONS.json',{'schemaVersion':2,'packId':'item-models-v2','pathBase':'this-directory unless source starts assets-source/','templateEnum':'DevGame.S1.S1ItemTemplate','format':'PNG512 RGBA8 straight alpha sRGB','entries':entries,'fallback':'Unlisted template preserves explicit missing preview; no arbitrary icon substitution.'})
J(OUT/'IMAGE_QA.json',{'images':qa,'review':'VISUAL_REVIEW.md','notRuntimeEvidence':True})
fp=ROOT/'assets-source/art-sample/realism-yard-v1/first-person-v4';vendor=fp.parent/'vendor/stein-m700';ammo=fp.parent/'first-person-animation-v1'
additional=[fp/'source/realism-fp-v4.blend',fp/'MATERIALS.json',vendor/'PROVENANCE.md',vendor/'extracted/license.txt',ammo/'export/load-round-visual.fbx',ammo/'ROUND_PROP.json',ROOT/'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Inventory.cs']
weap=next(x for x in json.loads((fp/'MATERIALS.json').read_text())['materials'] if x['materialName']=='FP_M700')
additional.extend(ROOT/p for p in weap['maps'].values())
for path in additional:source[str(path.relative_to(ROOT))]=hashlib.sha256(path.read_bytes()).hexdigest()
J(OUT/'SOURCE_SHA256.json',source)
lic=OUT/'licenses';lic.mkdir(exist_ok=True)
for src,dest in [(ROOT/'assets-source/visual-slice/characters/cloth-study-v1/vendor/licenses/CC0-1.0-Universal.txt','CC0-1.0-Universal.txt'),(ROOT/'assets-source/ui/UI-001/approved-runtime-v1/Runtime/Resources/DevGamePresentation/OFL.txt','Roboto-OFL.txt'),(vendor/'extracted/license.txt','Stein-M700-license.txt')]:shutil.copyfile(src,lic/dest)
fabric=json.loads((ROOT/'assets-source/visual-slice/characters/cloth-study-v1/PROVENANCE.json').read_text())['fabric']
metal=json.loads((ROOT/'assets-source/visual-slice/environment/realism-v1-r6/BUCKET_PROVENANCE_R6.json').read_text())['resources'][0]['original_resource_record']
J(OUT/'PROVENANCE.json',{'geometryAuthor':'DevGame','newGeometry':ORDER[:7],'existingReusedGeometry':{'M700':ROWS['M700']['source'],'Ammo308':ROWS['Ammo308']['source']},'photographicInputs':[{'record':fabric,'localRoot':'assets-source/visual-slice/characters/cloth-study-v1','usedExportMaps':'textures/Cloth_Denim_*','derivation':'Photo luminance contrast normalized; recolored for canvas/webbing/gauze; physical tile adapted0.40m, shared original OpenGL normal resampled1024.'},{'record':metal,'localRoot':'assets-source/visual-slice/environment/realism-v1-r6','usedExportMaps':'textures/rusty_metal_02_*','derivation':'Luminance/normal/roughness used for own steel and paint derivatives; desaturated/tinted, authored scratch masks. Polymer/rubber are authored PBR treatments, not claimed as scanned polymer.'}],'authoredLabels':'Fictional Zastava/Istok labels drawn in Pillow using bundled OFL RobotoCondensed; own wear/scratches. No AI labels, no existing real product branding.','m700':'Stein Games CC0; actual v4 geometry/materials preserved','ammo308':'DevGame authored visual prop from approved_fp_source, exact source SHA in MODELS/ICONS/SOURCE_SHA; no duplicate cartridge geometry','noExtractedGameAssets':True,'runtimeStatus':'Source-only. Unity/import/in-game/owner acceptance not claimed.'})
lines=[]
for path in sorted(OUT.rglob('*')):
    if not path.is_file() or any(x.startswith('.') for x in path.relative_to(OUT).parts) or path.suffix=='.log' or path.name=='SHA256SUMS':continue
    lines.append(hashlib.sha256(path.read_bytes()).hexdigest()+'  '+str(path.relative_to(OUT)))
(OUT/'SHA256SUMS').write_text('\n'.join(lines)+'\n')
print('PACK_READY',len(entries),'sprites;7 new model sources;existing M700/.308;SHA files',len(lines))
