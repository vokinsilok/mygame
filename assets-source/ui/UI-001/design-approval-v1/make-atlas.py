#!/usr/bin/env python3
"""Артефактный экспорт: исходные browser JPEG → PNG без изменения размера, плюс обзорный атлас."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
import json,math,hashlib
root=Path(__file__).resolve().parent
catalog=json.loads((root/'screen-catalog.json').read_text())
font=ImageFont.truetype(str(root/'fonts/RobotoCondensed-Variable.ttf'),24)
small=ImageFont.truetype(str(root/'fonts/RobotoCondensed-Variable.ttf'),20)
columns=6; cell_w=480; cell_h=302; top=74
atlas=Image.new('RGB',(columns*cell_w,top+math.ceil(len(catalog)/columns)*cell_h),(5,10,7));draw=ImageDraw.Draw(atlas)
draw.text((18,14),'DEVGAME / GUI DESIGN v1 — 44 РЕАЛЬНЫХ БРАУЗЕРНЫХ КАДРА',font=font,fill=(196,221,204))
draw.text((18,43),'Дизайн на примерах · не игра / не T3 / не owner approval · 8 переиспользуемых шаблонов',font=small,fill=(116,155,128))
previous_path=root/'evidence/capture-manifest.json'
previous={x['id']:x for x in json.loads(previous_path.read_text())} if previous_path.exists() else {}
manifest=[]
for n,item in enumerate(catalog):
 raw=root/'evidence'/(item['id']+'.jpg')
 image=Image.open(raw).convert('RGB')
 if image.size!=(1920,1080):raise RuntimeError(str(raw)+': неверный размер')
 png=raw.with_suffix('.png')
 jpeg_hash=hashlib.sha256(raw.read_bytes()).hexdigest()
 if not png.exists() or previous.get(item['id'],{}).get('jpeg_sha256')!=jpeg_hash:image.save(png,optimize=True)
 x=n%columns*cell_w;y=top+n//columns*cell_h
 atlas.paste(image.resize((cell_w,270),Image.Resampling.LANCZOS),(x,y+32))
 draw.rectangle((x,y,x+cell_w-1,y+31),fill=(16,31,21))
 draw.text((x+9,y+4),item['id']+' · '+item['title'],font=small,fill=(167,203,177))
 manifest.append({'id':item['id'],'title':item['title'],'template':item['template'],'native_capture':str(raw.relative_to(root)),'native_format':'JPEG','png':str(png.relative_to(root)),'pixels':[1920,1080],'png_method':'decode native browser JPEG to PNG; no resize/crop beyond captured frame; no UI redrawing','jpeg_sha256':hashlib.sha256(raw.read_bytes()).hexdigest(),'png_sha256':hashlib.sha256(png.read_bytes()).hexdigest()})
atlas.save(root/'GUI_ATLAS.png',optimize=True)
(root/'evidence/capture-manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2))
print('Созданы',len(manifest),'PNG 1920×1080 и один GUI_ATLAS.png',atlas.size)
