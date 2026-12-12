from pathlib import Path
import json,math
p=Path(__file__).parent;data=json.loads((p/'play-recording.json').read_text());groups={}
for r in data:
 if not any('Walk' in c['name'] and c['weight']>.999 for c in r['clips']):continue
 for side,name in enumerate(['jnt_l_foot','jnt_r_foot']):
  cycle=r['normalized']+side*.5;phase=cycle%1
  if .12<=phase<=.48:
   key=(r['view'],side,math.floor(cycle));pos=next(f['position'] for f in r['feet'] if f['name']==name);groups.setdefault(key,[]).append(pos)
results=[]
for (view,side,cycle),positions in groups.items():
 if len(positions)<2:continue
 drift=max(math.dist(v,positions[0]) for v in positions);results.append({'view':view,'side':side,'cycle':cycle,'samples':len(positions),'ankleWorldDriftM':drift})
assert results
sway=[]
for row in data:
 if not any('Walk' in c['name'] and c['weight']>.999 for c in row['clips']):continue
 for side in range(2):
  phase=(row['normalized']+side*.5)%1
  if .12<=phase<=.48:
   toward=row['hips'][0]<0 if side==0 else row['hips'][0]>0
   assert toward,(row['view'],row['frame'],side,row['hips'])
   sway.append({'view':row['view'],'frame':row['frame'],'side':side,'toward':toward})
result={'episodes':results,'swaySamples':sway,'maxObservedM':max(r['ankleWorldDriftM'] for r in results),'recordedFrames':len(data),'rootMotionOffEveryFrame':all(not r['applyRootMotion'] for r in data),'clipStates':sorted({c['name'] for r in data for c in r['clips']}),'lastClips':{view:[r['clips'] for r in data if r['view']==view][-1] for view in ['front','side']}}
(p/'play-contact-check.json').write_text(json.dumps(result,indent=2));print('episodes',len(results),'maxObservedM',result['maxObservedM'],'last',result['lastClips'])
