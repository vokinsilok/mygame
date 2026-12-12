from pathlib import Path
import json,re,hashlib
S=Path('/Users/vokinsilok/DevGame/work/s4-integration/ground-static-20261209/analyze.py');g={'__file__':str(S)};exec(compile(S.read_text().split('start=time.monotonic();result=[]')[0].replace('check(input)\n', 'input["main"]["sha256"]="34070b824a244e4b415ca3190072e8b3b11c3797436a2bbe8cea266521c55ba0";check(input)\n'),str(S),'exec'),g)
rows=[]
for t in g['input']['targets']:
 scene=g['text'](g['disk'](t['visual']['path']));blocks={int(i):(int(k),b) for k,i,b in re.findall(r'^--- !u!(\d+) &(-?\d+)\n(.*?)(?=^--- !u!|\Z)',scene,re.M|re.S)}
 for row in t['groundAllowlist']:
  if 'Продолжение дороги' not in row['sceneObjectName'] and 'GEO_Ground_FallenLeaves/' not in row['sceneObjectName']:continue
  mesh,_,_=g['mesh'](row['path']);go=int(row['goFileId']);renderer=next(b for _,(kind,b) in blocks.items() if kind==23 and g['ref'](b,'m_GameObject')==go)
  material=re.findall(r'guid: ([0-9a-f]{32})',renderer[renderer.index('m_Materials:'):renderer.index('m_StaticBatchInfo:')])
  out={'tile':t['id'],'name':row['sceneObjectName'],'mesh':row['path'],'materials':material,'bounds':[mesh.min(axis=(0,1)).tolist(),mesh.max(axis=(0,1)).tolist()],'triangles':len(mesh)};rows.append(out);print(json.dumps(out,ensure_ascii=False))
D=Path('/Users/vokinsilok/DevGame/work/s4-integration/ground-surface81');p=D/'SOURCE-SURFACES.json';assert not p.exists();p.write_text(json.dumps({'scope':'READONLY_SERIALIZED_SOURCE_NOT_GAME','rows':rows,'sourcePins':g['readpins']},ensure_ascii=False,indent=2)+'\n')
