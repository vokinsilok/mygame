"""Root-only: точный переход двух диагностических C# helpers, без product motor."""
from pathlib import Path
import argparse,hashlib,json,subprocess
S=Path(__file__).resolve().parent;B=S.parent;R=S.parents[3];P=R/'apps/unity/DevGame'
a=argparse.ArgumentParser();a.add_argument('--execute',action='store_true');args=a.parse_args()
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
j=json.loads((S/'PINS.json').read_text());previous=B/'PINS.json'
assert sha(previous)==j['previousPinsSha256'],'PREVIOUS_PINS_EXACT';old=json.loads(previous.read_text())
for n,h in j['helpersSha256'].items():assert sha(S/n)==h,'R2_HELPER_PIN'
assert old['protectedOnly']==j['protectedOnly'],'PROTECTED_GUARDS_UNCHANGED'
old_inputs=B/old['actualInputs'];new_inputs=S/j['actualInputs']
assert old_inputs.read_bytes()==new_inputs.read_bytes(),'ALL_INPUTS_UNCHANGED'
inputs=json.loads(new_inputs.read_text());assert len(inputs['inputs'])==46,'46_INPUTS_REQUIRED'
for x in inputs['inputs']:assert sha(P/x['asset'])==x['sha256'],'INPUT_PIN'
for n,h in j['protectedOnly'].items():assert sha(R/n)==h,'PROTECTED_PIN'
assert not any(line.strip().endswith('/Unity.app/Contents/MacOS/Unity') for line in subprocess.run(['ps','-axo','comm='],capture_output=True,text=True,check=True).stdout.splitlines()),'EDITOR_ACTIVE'
for n in j['guardedNewTargets']:assert not (R/n).exists(),'R2_NEW_DIAGNOSTIC_PATH'
# Старый reflection linker обязан быть снят exact и сохранён в evidence до r2.
oldfolder=P/'Assets/DevGame/S4/Diagnostics/vehicle-motor-078';retired=B/'production/actual-001-retired-linker'
build=json.loads((B/'production/actual-001-linux-arm64/BUILD.json').read_text())
retirement=json.loads((retired/'RETIRED.json').read_text());assert retirement['allOwnedOriginalsAbsent'],'OLD_RETIREMENT_RECEIPT'
for name,key in [('link.xml','linkXmlSha256'),('link.xml.meta','linkXmlMetaSha256')]:
 assert not (oldfolder/name).exists() and sha(retired/name)==build[key],'OLD_LINKER_RETIRED_EXACT'
expected={'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S4VehicleMotorNativeProbe78.cs','apps/unity/DevGame/Assets/DevGame/S4/SceneBinding/Editor/S4VehicleMotorNativeProbeBuilder78.cs'}
trans=j['transitionTargets'];assert len(trans)==2 and {x['target'] for x in trans}==expected,'EXACT_TWO_HELPERS'
oldtargets={t['target']:t for t in old['targets']};newtargets={t['target']:t for t in j['targets']};assert oldtargets.keys()==newtargets.keys(),'TARGET_SET_UNCHANGED'
for target,t in oldtargets.items():assert sha(R/target)==t['afterSha256'],'ACTIVE_OLD_TARGET_EXACT'
for target,t in newtargets.items():
 if target not in expected:assert t['afterSha256']==oldtargets[target]['afterSha256'],'UNCHANGED_OTHER_TARGET'
for t in trans:
 assert t['beforeSha256']==oldtargets[t['target']]['afterSha256'] and t['afterSha256']==newtargets[t['target']]['afterSha256'],'TRANSITION_PINS'
 before=(R/t['target']).read_text();replacement=t['exactReplacement'];assert before.count(replacement['before'])==1,'EXACT_SINGLE_HUNK'
 proposed=S/t['proposed'];assert proposed.read_text()==before.replace(replacement['before'],replacement['after']) and sha(proposed)==t['afterSha256'],'EXACT_PROPOSAL'
assert not (S/'APPLIED.json').exists() and not (S/'execution').exists(),'CREATE_ONLY_TRANSITION_RECEIPT'
print(json.dumps({'checkedTransitionTargets':2,'unchangedInputs':46,'executed':args.execute,'productMotorTouched':False}))
if args.execute:
 evidence=S/'execution/preimages';evidence.mkdir(parents=True,exist_ok=False)
 for t in trans:
  dst=evidence/t['target'];dst.parent.mkdir(parents=True,exist_ok=True)
  with dst.open('xb') as f:f.write((R/t['target']).read_bytes())
  assert sha(dst)==t['beforeSha256']
 for t in trans:
  assert sha(R/t['target'])==t['beforeSha256'];(R/t['target']).write_bytes((S/t['proposed']).read_bytes());assert sha(R/t['target'])==t['afterSha256']
 with (S/'APPLIED.json').open('x') as f:json.dump({'schema':'devgame-vehicle78-r2-two-helper-transition-v1','oldPinsSha256':j['previousPinsSha256'],'newPinsSha256':sha(S/'PINS.json'),'targets':trans,'productMotorTouched':False,'gamePass':False},f,indent=2);f.write('\n')
