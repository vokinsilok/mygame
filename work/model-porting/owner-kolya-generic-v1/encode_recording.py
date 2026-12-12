from pathlib import Path
from PIL import Image,ImageDraw
import json,subprocess
p=Path(__file__).parent;records=json.loads((p/'play-recording.json').read_text());sheet=Image.new('RGB',(1680,980),(20,23,27));dr=ImageDraw.Draw(sheet)
for row,view in enumerate(['front','side']):
 for col,n in enumerate([10,20,30,40,50,60]):
  im=Image.open(p/f'play-{view}/{n:04}.png');im.thumbnail((280,460));sheet.paste(im,(280*col,490*row+25));dr.text((280*col+8,490*row+6),f'{view} {n}',fill='white')
 rows=[r for r in records if r['view']==view];lines=[]
 for i,r in enumerate(rows):
  lines.append("file '"+str((p/f'play-{view}/{r["frame"]:04}.png').resolve())+"'")
  if i+1<len(rows):lines.append('duration '+str(max(.001,rows[i+1]['time']-r['time'])))
 lines.append(lines[-1]);f=p/f'{view}-concat.txt';f.write_text('\n'.join(lines)+'\n')
 subprocess.run(['/opt/homebrew/bin/ffmpeg','-y','-v','error','-f','concat','-safe','0','-i',str(f),'-fps_mode','vfr','-c:v','libx264','-threads','2','-crf','20','-pix_fmt','yuv420p','-movflags','+faststart',str(p/f'{view}-play.mp4')],check=True)
sheet.save(p/'motion-final.png');print('frames',len(records))
