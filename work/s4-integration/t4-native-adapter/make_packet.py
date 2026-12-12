#!/usr/bin/env python3
"""Produce source pins only; never import/launch the QA script, Unity, clients or services."""
from pathlib import Path
import json,hashlib
packet=Path(__file__).resolve().parent;repo=packet.parents[2];overlay=packet/'proposed'
h=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
before=json.loads((packet/'BEFORE.json').read_text());composition=json.loads((packet/'COMPOSITION.json').read_text())
rows=[]
for p in sorted(overlay.rglob('*')):
 if not p.is_file():continue
 rel=p.relative_to(overlay).as_posix();current=repo/rel;sha=before.get(rel)
 if current.exists():assert sha is not None and h(current)==sha,'Unexpected current target drift: '+rel
 else:assert sha is None,'Missing current target: '+rel
 rows.append({'target':rel,'source':'proposed/'+rel,'beforeSha256':sha,'afterSha256':h(p),'bytes':p.stat().st_size,'executable':p.suffix=='.py'})
dependencies=[]
for rel in ['tools/s3/gameplay-probe.py','tools/s3/isolated-world.py','apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Game.cs','apps/unity/DevGame/Assets/DevGame/S1/Runtime/S4WorldBootstrap.cs','apps/unity/DevGame/Assets/DevGame/S1/Runtime/S4SurfaceStreaming.cs','apps/unity/DevGame/Assets/DevGame/S1/Runtime/S4VehicleReplicaData.cs','apps/unity/DevGame/Assets/DevGame/S3/Verification/S3PrivateFiles.cs']:
 dependencies.append({'path':rel,'sha256':h(repo/rel),'mode':'read-only dependency; no target overwrite'})
manifest={'schema':'devgame-t4-native-adapter-proposal-v1','status':'proposed source only; no compilation/QA/game PASS','scope':'work/s4-integration/t4-native-adapter','targets':rows,'composition':composition,'dependencies':dependencies,'profile':{'version':'s4.0.0-dev','network':205,'common':'http://127.0.0.1:5380','worldHost':'127.0.0.1','worldPort':8077,'purpose':'devgame-s3-qa-v1','currentStand':'t4-world-migration-r1'},'contract':{'developmentOnly':True,'syntheticEnvRequired':True,'explicitFlags':['--s3-gameplay-probe','--s4-qa-adapter','--s4-world','--s4-probe-vehicle-input for driving opt-in'],'grantCanBeProvidedByCaller':False,'existingGrantAndArmedRequired':True,'inputMaximumSeconds':29,'neutralOnEnd':True,'serverAckInvented':False,'physicsOrPoseWrites':False,'neutralHandoffMaximumSeconds':2},'proof':{'sourceReviewed':True,'activeWritten':False,'unityRun':False,'clientsRun':False,'servicesDbTestsRun':False},'limitations':['Root must merge narrow presentation forwarding patch with sibling world-resources before compilation','Only an already current ordinary UI/control-view grant can drive; real focus and locked cursor are required','No server input ACK exists in current public motion; local enqueued input and replicated motion are separate evidence','Transport/body/admission loss cannot guarantee packet delivery; adapter clears local input, uses permitted neutral tail, and retains server deadman','Wrapper does not replace build/runtime runner, create/reset/seed data or run multiple clients itself']}
(packet/'MANIFEST.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')
(packet/'PINS.json').write_text(json.dumps({'schema':'devgame-t4-native-adapter-pins-v1','fullTargets':[{k:v for k,v in row.items() if k in ['target','beforeSha256','afterSha256']} for row in rows],'compositionTarget':{k:composition[k] for k in ['target','beforeSha256','standaloneAfterSha256','patchSha256','insertionSha256']},'dependencies':dependencies},ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'targets':len(rows),'compositionPatches':1,'manifestSha256':h(packet/'MANIFEST.json'),'bytes':sum(r['bytes'] for r in rows)}))
