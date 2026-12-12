from pathlib import Path
import hashlib,json
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/weapon-malfunction90';rows=[]
paths={
 'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Game.cs':('NetworkProtocol = 207','NetworkProtocol = 208',1),
 'apps/unity/DevGame/Assets/DevGame/S3/Verification/S3GameplayProbe.cs':('S1Game.NetworkProtocol==207','S1Game.NetworkProtocol==208',1),
 'apps/unity/DevGame/Assets/DevGame/S3/Presentation/S4VehicleClientBridge.cs':('S1Game.NetworkProtocol==207','S1Game.NetworkProtocol==208',1),
 'apps/unity/DevGame/Assets/DevGame/S4/Editor/S4Builder.cs':('S1Game.NetworkProtocol==207','S1Game.NetworkProtocol==208',2),
 'contracts/platform/GameplayProfileCompatibility.cs':('"Зона", 207, 1000','"Зона", 208, 1000',1)}
for rel,(a,b,count) in paths.items():
 p=D/'proposed'/rel
 if not p.exists():
  source=R/rel;pre=D/'before'/rel;pre.parent.mkdir(parents=True,exist_ok=True);assert not pre.exists();pre.write_bytes(source.read_bytes());p.parent.mkdir(parents=True,exist_ok=True);p.write_bytes(source.read_bytes())
 raw=p.read_bytes();s=raw.decode();assert s.count(a)==count,(rel,s.count(a));p.write_text(s.replace(a,b));rows.append({'path':rel,'beforeSha256':hashlib.sha256((D/'before'/rel).read_bytes()).hexdigest(),'proposedSha256':hashlib.sha256(p.read_bytes()).hexdigest()})
p=D/'proposed/apps/unity/DevGame/Assets/DevGame/S3/Presentation/S3GameplayPresentationAdapter.cs';s=p.read_text();line=next(x for x in s.splitlines() if 'неподвижности' in x);fixed=line.replace(chr(92)*2+'n',chr(92)+'n');s=s.replace(line,fixed);p.write_text(s)
(D/'PROTOCOL-PROPOSAL.json').write_text(json.dumps({'status':'STAGED_NOT_APPLIED','protocol':[207,208],'semanticChange':'new persisted BoltState.Jammed and distinct appended clear action; prevent old client/server semantics','S3Protocol':204,'S4Protocol':205,'changes':rows,'commonLauncherBinariesNotBuilt':True,'strictDebugOwnerSessionProfileRunLoopbackGuardsPreserved':True},indent=2)+'\n')
for name in ['CORE-PROPOSAL.json','SERVER-CLIENT-PROPOSAL.json']:
 p=D/name;j=json.loads(p.read_text())
 for row in j['changes']:row['proposedSha256']=hashlib.sha256((D/'proposed'/row['path']).read_bytes()).hexdigest()
 p.write_text(json.dumps(j,indent=2)+'\n')
print('PROTOCOL208_AND_ALL_EXISTING_S5_STRICT_GUARDS_STAGED_S3_S4_RETAINED')
