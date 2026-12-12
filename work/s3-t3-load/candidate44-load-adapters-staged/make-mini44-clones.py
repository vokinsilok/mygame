"""Только literal перенос принятых readers/mini43 на coherent44; без запуска."""
from pathlib import Path
import hashlib,json
R=Path('/Users/vokinsilok/DevGame');HERE=Path(__file__).resolve().parent
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
C43=R/'work/s3-t3-integration/candidate-43-s3-elapsed-timings'
C44=R/'work/s3-t3-integration/candidate-44-inventory-preview'
assert json.loads((C44/'build-sequence-complete.json').read_text())['status']=='ALL_THREE_BUILDS_EXIT0_SOURCES_EXACT'
assert sha(C44/'source-pins.json')=='8f4fab2795933bad4f7941faa9f628159018e357a7e8397d5fd5d9a004d29bf5'
old=R/'work/s3-t3-load/candidate43-load-adapters-staged/generated43-r1';new=HERE/'generated44-r1';new.mkdir()
miniold=R/'work/s3-t3-load/transport-idle-view-mini43-staged';mininew=R/'work/s3-t3-load/transport-idle-view-mini44-staged';mininew.mkdir()
changes=[]
def clone(source,target,replacements):
    text=source.read_text();updated=text
    for a,b in replacements:
        assert a in updated,(str(source),a)
        updated=updated.replace(a,b)
    backwards=updated
    for a,b in reversed(replacements):backwards=backwards.replace(b,a)
    assert backwards==text
    with target.open('x') as f:f.write(updated)
    changes.append({'old':str(source),'old_sha256':sha(source),'new':str(target),'new_sha256':sha(target),'literal_replacements':replacements,'inverse_exact':True})
common=[('candidate-43-s3-elapsed-timings','candidate-44-inventory-preview'),(sha(C43/'source-pins.json'),sha(C44/'source-pins.json')),(sha(C43/'FROZEN_BUILD_HASHES.json'),sha(C44/'FROZEN_BUILD_HASHES.json'))]
oldpre=old/'Root-preflight-current43-workers2-live-pid.py';newpre=new/'Root-preflight-current44-workers2-live-pid.py'
clone(oldpre,newpre,[('Mac43/Linux28','Mac44/Linux29'),*common,('LinuxARM64r28','LinuxARM64r29'),('ACTUAL_LINUX28_WORKERS2_ROOT_PREFLIGHT','ACTUAL_LINUX29_WORKERS2_ROOT_PREFLIGHT'),('len(files)==956','len(files)==957')])
clone(old/'Root-live-common-rate2-candidate43-proof.py',new/'Root-live-common-rate2-candidate44-proof.py',[(str(oldpre),str(newpre)),(sha(oldpre),sha(newpre)),common[1],common[2],('SOURCE43','SOURCE44'),('BUILD43','BUILD44'),('LinuxARM64r28','LinuxARM64r29'),('DEFAULT43_WORKERS2_BEFORE_LOAD','DEFAULT44_WORKERS2_BEFORE_LOAD')])
clone(miniold/'run-mini.py',mininew/'run-mini.py',[('ROOT_TRANSPORT_IDLE_THEN_VIEW30_MINI43_STARTUP30','ROOT_TRANSPORT_IDLE_THEN_VIEW30_MINI44_STARTUP30'),common[1],("build['builds']['Mac43']","build['builds']['Mac44']"),('transport-idle-view-mini43-r1-startup30.once.json','transport-idle-view-mini44-r1-startup30.once.json')])
packet={'purpose':'CURRENT44_INVENTORY_PREFILTER_ADDRESSED_LITERAL_READERS_AND_MINI','status':'SOURCE_ONLY_REVIEW_PENDING','changes':changes,'workload_caps_deadlines_cleanup_and_FIFO_unchanged':True,'capacity_credit':False}
with (new/'mini44-packet.json').open('x') as f:json.dump(packet,f,ensure_ascii=False,indent=2);f.write('\n')
newmanifest={'purpose':'MINI44_SAME_BOUNDED_WORKLOAD_INVENTORY_PREFILTER','source_sha256':sha(mininew/'run-mini.py'),'packet':{'path':str(new/'mini44-packet.json'),'sha256':sha(new/'mini44-packet.json')},'parent_manifest':{'path':str(miniold/'manifest.json'),'sha256':sha(miniold/'manifest.json')},'source_only':True,'runtime_bindings_pending':True,'no_gameplay_or_threshold_changes':True}
with (mininew/'manifest.json').open('x') as f:json.dump(newmanifest,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'packet':str(new/'mini44-packet.json'),'sha256':sha(new/'mini44-packet.json'),'changes':[{k:x[k] for k in ['new','new_sha256']} for x in changes]}))
