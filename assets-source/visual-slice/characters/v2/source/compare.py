"""Листы сравнения без подмены исходных рендеров или дорисовки геометрии."""
from pathlib import Path
from PIL import Image,ImageDraw,ImageFont
import json
R=Path('assets-source/visual-slice/characters');O=R/'v2'/'comparison';O.mkdir(exist_ok=True)
font='/System/Library/Fonts/Supplemental/Arial.ttf'
f=lambda n:ImageFont.truetype(font,n)
concept=Image.open('assets-source/visual-proposals/VIS-DIR-001/char-v1/CHAR-001-v1-turnaround.png').convert('RGB')
for variant in ['male','female']:
    for view in ['front','side']:
        canvas=Image.new('RGB',(2400,1100),'#151b20');d=ImageDraw.Draw(canvas)
        d.text((25,20),f'{variant} / {view} — одобренный 2D-концепт и actual Blender 3D',font=f(30),fill='#ecece5')
        cols=[concept,Image.open(R/'v1'/variant/(variant+'_'+view+'.png')).convert('RGB'),Image.open(R/'v2'/variant/(variant+'_'+view+'.png')).convert('RGB')]
        for i,(im,label) in enumerate(zip(cols,['CHAR-001-v1 / 2D-концепт','3D v1 / до','3D v2 / после'])):
            d.text((25+i*800,85),label,font=f(26),fill='#d8c58e')
            im.thumbnail((770,880));canvas.paste(im,(i*800+(800-im.width)//2,140))
        d.text((25,1030),'Камера, фон, свет и масштаб рендеров v1/v2 одинаковы. Сравнение не является Unity QA или одобрением v2.',font=f(24),fill='#bbc6ca')
        canvas.save(O/(variant+'_'+view+'_concept_v1_v2.png'))
