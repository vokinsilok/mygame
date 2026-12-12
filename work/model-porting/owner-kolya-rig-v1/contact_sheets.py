from PIL import Image,ImageDraw
from pathlib import Path
p=Path(__file__).parent; names=['bind','avatar-roundtrip','humanoid-fist','hand','elbow','shoulder','crouch']
for kind,seq,w,h,cols in [('full',names,320,400,4),('hand',names[:4],440,400,4),('upper',['bind','elbow','shoulder'],560,400,3)]:
 sheet=Image.new('RGB',(cols*w,((len(seq)+cols-1)//cols)*(h+28)),(25,28,30));draw=ImageDraw.Draw(sheet)
 for i,n in enumerate(seq):
  im=Image.open(p/'frames'/f'{n}-FourBones-{kind}.png'); im.thumbnail((w,h));x=(i%cols)*w;y=(i//cols)*(h+28);sheet.paste(im,(x,y+28));draw.text((x+10,y+8),n,fill='white')
 sheet.save(p/f'contact-{kind}.png')
