"""Чтение canonical GLB готовой Right руки для анатомического плана; source не меняет."""
import json,struct,array,math
from pathlib import Path
BASE=Path(__file__).resolve().parents[1]
with (BASE/'exports/FP_RightHand_LOD0.glb').open('rb') as f:
 f.read(12);n,k=struct.unpack('<II',f.read(8));doc=json.loads(f.read(n));n,k=struct.unpack('<II',f.read(8));blob=f.read(n)
mesh=next(m for m in doc['meshes'] if m.get('name')=='Right_LOD0');a=doc['accessors'][mesh['primitives'][0]['attributes']['POSITION']];v=doc['bufferViews'][a['bufferView']];q=array.array('f');off=v.get('byteOffset',0)+a.get('byteOffset',0);q.frombytes(blob[off:off+a['count']*12]);points=[tuple(q[i:i+3]) for i in range(0,len(q),3)]
# Coordinate samples and connected x-intervals in narrow distal sections.
result=[]
for z in [.07,.08,.09,.10,.11,.12,.13,.14,.15,.16,.17,.18,.19,.20,.21]:
 ps=[p for p in points if abs(p[2]-z)<.0018 and p[1]<.06]
 xs=sorted(set(round(p[0],4) for p in ps));groups=[]
 for x in xs:
  if not groups or x-groups[-1][-1]>.0035:groups.append([x])
  else:groups[-1].append(x)
 data=[]
 for group in groups:
  lo,hi=min(group)-.0001,max(group)+.0001;g=[p for p in ps if lo<=p[0]<=hi]
  if g:data.append({'x':[round(lo,4),round(hi,4)],'center':[round(sum(p[k] for p in g)/len(g),4) for k in range(3)],'y':[round(min(p[1] for p in g),4),round(max(p[1] for p in g),4)],'n':len(g)})
 result.append({'z':z,'groups':data})
(BASE/'grip-v1/source_sections.json').write_text(json.dumps(result,indent=2)+'\n')
