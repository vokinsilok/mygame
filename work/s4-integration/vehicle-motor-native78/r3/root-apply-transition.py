"""Root-only R3 helper transition. Product motor обязан быть отдельно reviewed/applied Root."""
from pathlib import Path
import argparse,hashlib,json,subprocess
S=Path(__file__).resolve().parent;B=S.parent;R=S.parents[3];P=R/'apps/unity/DevGame'
a=argparse.ArgumentParser();a.add_argument('--execute',action='store_true');args=a.parse_args()
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
j=json.loads((S/'PINS.json').read_text());previous=S/j['previousPinsPath'];assert sha(previous)==j['previousPinsSha256'],'R2_PINS_EXACT';old=json.loads(previous.read_text())
for n,h in j['helpersSha256'].items():assert sha(S/n)==h,'R3_HELPER_PIN'
assert old['protectedOnly']==j['protectedOnly'],'PROTECTED_GUARDS_UNCHANGED'
oldinputs=json.loads((B/'r2'/old['actualInputs']).read_text());inputs=json.loads((S/j['actualInputs']).read_text());assert len(inputs['inputs'])==len(oldinputs['inputs'])==46,'46_INPUTS'
delta=j['authorizedInputDelta'];expected=json.loads(json.dumps(oldinputs));entry=next(v for v in expected['inputs'] if v['asset']==delta['asset']);assert entry['sha256']==delta['beforeSha256'];entry['sha256']=delta['afterSha256'];assert inputs==expected,'EXACT_ONE_MOTOR_HASH_DELTA'
assert sha(R/delta['rootProposal'])==delta['afterSha256'],'ROOT_FIX_PROPOSAL_PIN'
# Не применяем product fix: его отдельный Root apply — необходимое условие helper transition/build.
assert sha(P/delta['asset'])==delta['afterSha256'],'ROOT_REVIEWED_MOTOR_FIX_MUST_ALREADY_BE_APPLIED'
for v in inputs['inputs']:assert sha(P/v['asset'])==v['sha256'],'INPUT_PIN'
for n,h in j['protectedOnly'].items():assert sha(R/n)==h,'PROTECTED_PIN'
assert not any(line.strip().endswith('/Unity.app/Contents/MacOS/Unity') for line in subprocess.run(['ps','-axo','comm='],capture_output=True,text=True,check=True).stdout.splitlines()),'EDITOR_ACTIVE'
for n in j['guardedNewTargets']:assert not (R/n).exists(),'R3_CREATE_NEW_PATH'
build=json.loads((B/'production/actual-002-linux-arm64/BUILD.json').read_text());retired=B/'production/actual-002-retired-linker';receipt=json.loads((retired/'RETIRED.json').read_text());assert receipt['allOwnedOriginalsAbsent'],'R2_RETIREMENT_RECEIPT'
for n,key in [('link.xml','linkXmlSha256'),('link.xml.meta','linkXmlMetaSha256')]:assert not (P/'Assets/DevGame/S4/Diagnostics/vehicle-motor-078-r2'/n).exists() and sha(retired/n)==build[key],'R2_LINKER_RETIRED_EXACT'
oldtargets={v['target']:v for v in old['targets']};targets={v['target']:v for v in j['targets']};trans=j['transitionTargets'];expected_helpers={'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S4VehicleMotorNativeProbe78.cs','apps/unity/DevGame/Assets/DevGame/S4/SceneBinding/Editor/S4VehicleMotorNativeProbeBuilder78.cs'}
assert len(trans)==2 and {v['target'] for v in trans}==expected_helpers,'EXACT_TWO_HELPERS'
assert len(targets)==8 and set(oldtargets).issubset(targets),'OLD_TARGETS_PLUS_FRESH_INPUT_AND_META'
for n,t in oldtargets.items():
 assert sha(R/n)==t['afterSha256'],'ACTIVE_R2_TARGET_EXACT'
 if n not in expected_helpers:assert targets[n]['afterSha256']==t['afterSha256'],'OTHER_HELPERS_UNCHANGED'
for t in trans:assert t['beforeSha256']==oldtargets[t['target']]['afterSha256'] and t['afterSha256']==targets[t['target']]['afterSha256'] and sha(S/t['proposed'])==t['afterSha256'],'HELPER_TRANSITION_PIN'
newtargets=[v for v in j['targets'] if v['target'] not in oldtargets];assert len(newtargets)==2 and {v['target'] for v in newtargets}=={str(Path('apps/unity/DevGame')/'Assets/DevGame/S4/SceneBinding/Editor/VehicleMotorNative78R3Inputs.json'),str(Path('apps/unity/DevGame')/'Assets/DevGame/S4/SceneBinding/Editor/VehicleMotorNative78R3Inputs.json.meta')},'EXACT_FRESH_INPUTS'
for t in newtargets:assert t['before']=='MUST_NOT_EXIST' and not (R/t['target']).exists() and sha(S/t['proposed'])==t['afterSha256'],'CREATE_NEW_INPUT_PIN'
assert not (S/'APPLIED.json').exists() and not (S/'execution').exists(),'CREATE_ONLY_APPLY_EVIDENCE'
print(json.dumps({'checkedHelperTransitions':2,'newInputFiles':2,'unchangedInputs':45,'reviewedMotorInputDelta':1,'executed':args.execute,'productFixAppliedByHelper':False}))
if args.execute:
 evidence=S/'execution/preimages';evidence.mkdir(parents=True,exist_ok=False)
 for t in trans:
  dst=evidence/t['target'];dst.parent.mkdir(parents=True,exist_ok=True)
  with dst.open('xb') as f:f.write((R/t['target']).read_bytes())
  assert sha(dst)==t['beforeSha256']
 for t in newtargets:
  dst=R/t['target'];dst.parent.mkdir(parents=True,exist_ok=True)
  with dst.open('xb') as f:f.write((S/t['proposed']).read_bytes())
 for t in trans:
  assert sha(R/t['target'])==t['beforeSha256'];(R/t['target']).write_bytes((S/t['proposed']).read_bytes());assert sha(R/t['target'])==t['afterSha256']
 with (S/'APPLIED.json').open('x') as f:json.dump({'schema':'devgame-vehicle78-r3-helper-apply-v1','pinsSha256':sha(S/'PINS.json'),'helperTransitions':trans,'createdInputFiles':newtargets,'productFixAppliedByHelper':False,'requiredProductMotorSha256':delta['afterSha256'],'gamePass':False},f,indent=2);f.write('\n')
