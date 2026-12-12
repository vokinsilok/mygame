"""Original flat bottle label; Pillow, no downloaded/AI images."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

OUT=Path(__file__).resolve().parent
ROOT=OUT.parents[2]
FONT=ROOT/'assets-source/ui/UI-001/approved-runtime-v1/Runtime/Resources/DevGamePresentation/RobotoCondensed-SemiBold.ttf'
image=Image.new('RGB',(1024,768),(220,226,216))
d=ImageDraw.Draw(image)
font=lambda n:ImageFont.truetype(str(FONT),n)
ink=(28,47,52)
d.rectangle((0,0,1024,108),fill=(44,76,85))
def line(y,text,size,color=ink): d.text((512,y),text,font=font(size),fill=color,anchor='mm')
line(55,'DEVGAME MEDICAL',44,(237,241,228))
line(168,'SODIUM CHLORIDE',46)
line(292,'0.9%',140)
line(421,'500 ml',69)
d.line((280,480,744,480),fill=(44,76,85),width=5)
line(524,'STERILE INFUSION',36)
line(575,'SINGLE USE / NaCl 4.5 g',28)
line(622,'FICTIONAL GAME PROP',25,(67,78,79))
for i in range(60):
    if i%3!=1: d.rectangle((388+i*4,673,389+i*4+i%2,725),fill=ink)
(OUT/'textures').mkdir(exist_ok=True)
image.save(OUT/'textures/Saline_Label.png')
