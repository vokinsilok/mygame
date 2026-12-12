from PIL import Image,ImageChops,ImageStat,ImageDraw
from pathlib import Path
import json
p=Path(__file__).parent;records=[]
for state in ['closed','open']:
 for i in range(3):
  a=Image.open(p/'frames'/f'{state}-forced{i}-distance.png');b=Image.open(p/'frames'/f'{state}-auto{i}-distance.png');d=ImageChops.difference(a,b);near=ImageChops.difference(Image.open(p/'frames'/f'{state}-lod0-near.png'),Image.open(p/'frames'/f'{state}-lod{i}-near.png'))
  records.append({'state':state,'level':i,'autoEqualsForced':d.getbbox() is None,'nearDiffersFromLOD0':near.getbbox() is not None,'meanAbsRGB':ImageStat.Stat(d).mean})
(p/'lod-pixel-check.json').write_text(json.dumps(records,indent=2));print(records)
frames=[Image.open(p/'frames'/f'door-{a:03}.png') for a in range(0,106,15)];frames+=list(reversed(frames[1:-1]));frames[0].save(p/'door-preview.gif',save_all=True,append_images=frames[1:],duration=160,loop=0)
sheet=Image.new('RGB',(1200,920),(28,30,32));dr=ImageDraw.Draw(sheet)
for row,state in enumerate(['closed','open']):
 for col in range(3):
  im=Image.open(p/'frames'/f'{state}-lod{col}-near.png');im.thumbnail((400,430));sheet.paste(im,(col*400,row*460+30));dr.text((col*400+12,row*460+10),f'{state} LOD{col}',fill='white')
sheet.save(p/'lod-contact.png')
