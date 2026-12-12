"""Сверка compiled metadata, не runtime/пропускная способность."""
from pathlib import Path
import hashlib,json
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).parent
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
ref=lambda p:{'path':str(p),'sha256':sha(p)}
f=json.loads((D/'FROZEN_BUILD_HASHES.json').read_text())
assert f['source_flat_pins_sha256']==sha(D/'source-pins.json')
pins=json.loads((D/'source-pins.json').read_text());assert len(pins)==587 and all(sha(R/k)==v for k,v in pins.items())
p=Path(f['builds']['LinuxARM64r35']['path'])/'DevGameS1Server_Data/il2cpp_data/Metadata/global-metadata.dat'
old=R/'work/s3-t3-integration/candidate-48-view-copy-supply/FrozenBuilds/LinuxARM64r33/DevGameS1Server_Data/il2cpp_data/Metadata/global-metadata.dat'
data=p.read_bytes();previous=old.read_bytes()
names=['S3MainThreadLane','ReleaseInline','RefreshBudget','Drain']
assert all((n+'\0').encode() in data for n in names)
assert b'S3MainThreadLane\0' not in previous and b'ReleaseInline\0' not in previous
assert b'CommitDirect' in data and b'CommitDirect' not in previous
prior=json.loads((R/'work/s3-t3-integration/candidate-48-view-copy-supply/compiled-timing-member-proof.json').read_text())
assert prior['parts']==37 and all((n+'\0').encode() in data for n in prior['new_names_present_old_absent'])
out={'purpose':'COMPILED_LINUX35_CURRENT50_B0_AND_FIXED37_TIMING_METADATA_WITNESS','status':'DIAGNOSTIC_AND_B0_MEMBERS_PRESENT_NOT_RUNTIME_PROOF','source_manifest':ref(D/'source-pins.json'),'build_manifest':ref(D/'FROZEN_BUILD_HASHES.json'),'compile_witness':ref(D/'compile-witness.json'),'metadata':ref(p),'previous_metadata':ref(old),'B0_names_present':names,'new_gate_and_CommitDirect_absent_old48':True,'fixed37_names_present':prior['new_names_present_old_absent'],'parts':37,'actual_Unity_handoff_or_event_fence_verified':False,'capacity_PASS':False}
with (D/'compiled-timing-member-proof.json').open('x') as f:json.dump(out,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'proof':ref(D/'compiled-timing-member-proof.json'),'metadata':ref(p)}))
