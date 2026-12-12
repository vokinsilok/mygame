from pathlib import Path
import hashlib,json,re
R=Path('/Users/vokinsilok/DevGame');P=R/'apps/unity/DevGame';D=Path(__file__).parent;H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();proof=json.loads((D/'MESH-PLAN-PROOF.json').read_text());I=json.loads((P/'Assets/DevGame/S4/Editor/S4GarageGroundRepair78.inputs.json').read_text());baseRuntime='Assets/DevGame/S4/OriginalWorld/original-002/Repairs/garage-ground-078-r2/manifest-runtime.json';baseFull=baseRuntime.replace('manifest-runtime','manifest-navigable');runtime=json.loads((P/baseRuntime).read_text());pins=dict(proof['sourcePins'])
for p in list(pins):
 m=R/(p+'.meta')
 if m.exists():pins[p+'.meta']=H(m)
def pin(asset):
 p=P/asset;pins[str(p.relative_to(R))]=H(p)
 if Path(str(p)+'.meta').exists():pins[str(p.relative_to(R))+'.meta']=H(Path(str(p)+'.meta'))
 return {'path':asset,'sha256':H(p),'guid':re.search('guid: ([0-9a-f]{32})',Path(str(p)+'.meta').read_text()).group(1)}
targets=[]
for t in I['targets']:
 scene=(P/t['visual']['path']).read_text();blocks={int(i):(int(k),b) for k,i,b in re.findall(r'^--- !u!(\d+) &(-?\d+)\n(.*?)(?=^--- !u!|\Z)',scene,re.M|re.S)};rows=[]
 for row in t['groundAllowlist']:
  fid=next(i for i,(k,b) in blocks.items() if k==23 and re.search(r'^  m_GameObject: \{fileID: '+str(row['goFileId'])+r'\}$',b,re.M));rows.append({'goFileId':row['goFileId'],'rendererFileId':fid,'mesh':row['path'],'meshGuid':row['guid'],'name':row['sceneObjectName']})
 old=next(r['VisualScene'] for r in runtime['Surface']['Tiles'] if r['Id']==t['id'])
 targets.append({'id':t['id'],'visual':t['visual'],'oldRuntimeVisual':old,'groundRenderers':rows})
for asset in [baseRuntime,baseFull,'Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity',I['author']['path'],I['material']['path'],'Assets/DevGame/S4/OriginalWorld/original-002/Materials/road.mat','Assets/DevGame/S4/Content/WorldShaders/S4BiomeSurface.shader']:pin(asset)
newShader='Assets/DevGame/S4/Content/WorldShaders/S5UnifiedGroundSurface.shader';shader=pin(newShader)
x={'schema':'devgame-unified-ground81-bindings-v1','sourceFreeze80Sha256':proof['sourceFreeze80Sha256'],'mainPath':'Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity','mainBeforeSha256':'34070b824a244e4b415ca3190072e8b3b11c3797436a2bbe8cea266521c55ba0','authorPath':I['author']['path'],'authorSha256':'f2e2aea7a6d90bffd0c0c5a016cf9e5bcc09bbe5b38ae9f1a9f347c6cd1c3bc4','baseRuntime':pin(baseRuntime),'baseFull':pin(baseFull),'baseMaterial':pin(I['material']['path']),'roadMaterial':pin('Assets/DevGame/S4/OriginalWorld/original-002/Materials/road.mat'),'shader':shader,'binaryPath':'work/s4-integration/ground-surface81/MESH-PLAN.bin','binarySha256':H(D/'MESH-PLAN.bin'),'sourceMapPath':'work/s4-integration/ground-surface81/SOURCE-MAP.json','sourceMapSha256':H(D/'SOURCE-MAP.json'),'meshPlanProofPath':'work/s4-integration/ground-surface81/MESH-PLAN-PROOF.json','meshPlanProofSha256':H(D/'MESH-PLAN-PROOF.json'),'targets':targets,'sourcePins':pins,'templateSource80HelperSha256':H(P/'Assets/DevGame/S4/Editor/S4GarageGroundClipRepair78.cs')}
# Main changes only by two exact fields; enforce its before/after whitelist separately.
pins.pop('apps/unity/DevGame/'+x['mainPath'])
# Main meta and all author/source asset pins remain immutable.
p=D/'BINDINGS.json';assert not p.exists();p.write_text(json.dumps(x,ensure_ascii=False,indent=2)+'\n');print('bindings SHA',H(p),'sources',len(pins),'disabledGroundRenderers',sum(len(t['groundRenderers']) for t in targets))
