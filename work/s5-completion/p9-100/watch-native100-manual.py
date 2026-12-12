import json,time
from pathlib import Path
D=Path('/Users/vokinsilok/DevGame/work/s5-completion/native100-p9-r7');end=time.monotonic()+25
while time.monotonic()<end:
 p=D/'native.log'
 if p.exists():
  lines=p.read_text().splitlines();marker=[x for x in lines if x.startswith('S4 native evidence: ')]
  if marker:
   N=Path(marker[0].split(': ',1)[1]);f=N/'status.json'
   if f.exists():
    s=json.loads(f.read_text())
    if s.get('sequence',-1)>=28 or s.get('failure'):
     print(json.dumps({k:s.get(k)for k in ['sequence','status','complete','failure','weapon_template','p9_projection','money','current_position']}));break
 time.sleep(.2)
else:print('MANUAL_PHASE_NOT_YET_REACHED')
