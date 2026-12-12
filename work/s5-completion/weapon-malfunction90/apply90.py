from pathlib import Path
import hashlib,json,subprocess
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/weapon-malfunction90';A=R/'work/s5-completion/active-integration90';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
if A.exists():assert not (A/'APPLIED.json').exists() and list(A.iterdir())==[]
else:A.mkdir()
qualified=json.loads((D/'READER8-QUALIFIED.json').read_text());assert qualified['summary']['allPersistedTableDigestsExact']
overlay=json.loads((D/'overlay-r2/RESULT.json').read_text());assert len(overlay['assemblies'])==5 and all(x['exitCode']==0 for x in overlay['assemblies']) and all(H(R/p)==h for p,h in overlay['sourcePins'].items())
run=subprocess.run(['dotnet',str(D/'probe/bin/Release/net10.0/MalfunctionProbe.dll')],capture_output=True,text=True,check=True);probe=json.loads(run.stdout);assert probe['checks']==86
(D/'CORE-CHECKS-r2.json').write_text(json.dumps({'result':probe,'pins':{str(p.relative_to(R)):H(p) for p in [D/'probe/Program.cs',D/'probe/bin/Release/net10.0/MalfunctionProbe.dll',*sorted((D/'proposed').rglob('*.cs'))]},'activeSourceChanged':False,'DBWritten':False},indent=2)+'\n')
relative='apps/unity/DevGame/Assets/DevGame/S4/Editor/S4BuildReadiness.cs';src=R/relative;old=src.read_bytes();s=old.decode();assert s.count('ExportBuildPackageRoots89')==1 and s.count('READINESS89.json')==2 and s.count('PACKAGE-ROOTS89.json')==1
s=s.replace('ExportBuildPackageRoots89','ExportBuildPackageRoots90').replace('READINESS89.json','READINESS90.json').replace('PACKAGE-ROOTS89.json','PACKAGE-ROOTS90.json')
for base,b in [('before',old),('proposed',s.encode())]:
 p=D/base/relative;p.parent.mkdir(parents=True,exist_ok=True)
 if p.exists():assert p.read_bytes()==b
 else:p.write_bytes(b)
expected={}
for name in ['CORE-PROPOSAL.json','SERVER-CLIENT-PROPOSAL.json','PROTOCOL-PROPOSAL.json']:
 for x in json.loads((D/name).read_text())['changes']:
  assert expected.get(x['path'],x['beforeSha256'])==x['beforeSha256'];expected[x['path']]=x['beforeSha256'];assert H(D/'proposed'/x['path'])==x['proposedSha256']
rows=[]
for p in sorted((D/'proposed').rglob('*')):
 if not p.is_file():continue
 rel=str(p.relative_to(D/'proposed'));target=R/rel;before=D/'before'/rel
 if before.exists():assert target.is_file() and target.read_bytes()==before.read_bytes() and (rel not in expected or H(target)==expected[rel])
 else:assert not target.exists()
 rows.append({'path':rel,'beforeSha256':H(target) if target.exists() else None,'afterSha256':H(p)})
author=json.loads((R/'work/s4-integration/ground-surface81/BINDINGS-r2.json').read_text())
assert H(R/'apps/unity/DevGame'/author['authorPath'])==author['authorSha256']=='f2e2aea7a6d90bffd0c0c5a016cf9e5bcc09bbe5b38ae9f1a9f347c6cd1c3bc4'
for x in rows:(R/x['path']).write_bytes((D/'proposed'/x['path']).read_bytes())
assert all(H(R/x['path'])==x['afterSha256'] for x in rows)
(A/'APPLIED.json').write_text(json.dumps({'status':'APPLIED_SOURCE_CORE86_OVERLAY5_READER50_PASS_NOT_NATIVE_OR_MIGRATION','changes':rows,'networkProtocol':208,'characterFormat':8,'corpseFormat':6,'readerQualificationSha256':H(D/'READER8-QUALIFIED.json'),'coreChecksSha256':H(D/'CORE-CHECKS-r2.json'),'overlaySha256':H(D/'overlay-r2/RESULT.json'),'DBWritten':False,'authorSceneChanged':False,'resetReseedRefund':False},indent=2)+'\n');print('SOURCE90_APPLIED '+str(len(rows))+' FILES; DB_UNCHANGED')
