"""R2: finish source-only factory after exact two redundant ordered literals were refused."""
from pathlib import Path
import ast,hashlib,json,re
R=Path('/Users/vokinsilok/DevGame');C0=R/'work/s3-t3-integration/candidate-55-paired-network-diagnostics';C=Path(__file__).resolve().parent;O=R/'work/s3-t3-load/candidate55-load-adapters-staged';D=R/'work/s3-t3-load/candidate56-load-adapters-staged'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();ref=lambda p:{'path':str(p),'sha256':sha(p)}
def write(p,d):
 with p.open('x') as f:json.dump(d,f,ensure_ascii=False,indent=2);f.write('\n')
old=O/'prepare-diag55-v14.py';s=old.read_text();repl=[
 ('coherent55/V14 diagnostic90','coherent56/V15 full600'),('generated55-r1','generated56-r1'),('awake-v14-r5-diag90','awake-v15-paired-full600'),('candidate-55-paired-network-diagnostics','candidate-56-paired-callback-rate'),('candidate55','candidate56'),('canonical55','canonical56'),('current55','current56'),('CURRENT55','CURRENT56'),('SOURCE55','SOURCE56'),('BUILD55','BUILD56'),('Mac55','Mac56'),('LinuxARM64r40','LinuxARM64r41'),(sha(C0/'source-pins.json'),sha(C/'source-pins.json')),(sha(C0/'FROZEN_BUILD_HASHES.json'),sha(C/'FROZEN_BUILD_HASHES.json')),('len(delta)==15','len(delta)==16'),('canonical41_to55_source_deltas15','canonical41_to56_source_deltas16'),('terminal-control-v14-staged/load-clients-terminal-drain-v14.py','paired-callback-rate-v15-staged/load-clients-paired-callback-v15.py'),('c1458e038bf6cc064fb3bff1b73f083c90c19b117714028f2291d25fdb7dcd7c','0dbd3b22d83ccbd2b038d7b08597cbf37bba3bbae67a6d91899228d25a5fb7b8'),('load-material-r4-v14-terminal-common-rate2-candidate56-diag90','load-material-r4-v15-paired-common-rate2-candidate56-full600'),('run_atomic_awake_phase_candidate56_v14_diag90.py','run_atomic_awake_phase_candidate56_v15_full600.py'),('guard-preliminary-v14-terminal-candidate56-diag90.py','guard-preliminary-v15-paired-candidate56-full600.py'),('Root-manifest-candidate56-v14-terminal-diag90-template.json','Root-manifest-candidate56-v15-paired-full600-template.json'),('CURRENT56_V14_DIAGNOSTIC90_SOURCE_ONLY_REVIEW_PENDING','CURRENT56_V15_PAIRED_FULL600_SOURCE_ONLY_REVIEW_PENDING'),('CURRENT56_V13_AWAKE_SOURCE_ONLY_FORWARD','CURRENT56_V15_PAIRED_FULL600_SOURCE_ONLY_FORWARD'),('material_first_valid_v13_candidate56','material_paired_callback_v15_candidate56'),("(\"RUNS[1]:(50,30,600,5,False)\",\"RUNS[1]:(50,30,90,5,False)\"),",''),("m['diagnostic_only_window_seconds']=90;","m['original_full_gate_seconds']=600;"),("'diagnostic_only90_not_original600_gate':True","'full600_original_gate_source_only_not_executed':True"),('source-only coherent55 pairedclock diagnostic +V14R5; separate90seconds short50 experiment, OLD27/500 guards/per-commandTTL/FIFO/cadences unchanged, NOT original600capacity or8hPASS','source-only coherent56 +V15 paired REAL callback rate required +V14R5 cleanup; original600 full50/30/14roles, thresholds27/p99frame500/per-commandTTL/FIFO/cadences unchanged; NOT actual capacity or8hPASS')]
for a,b in repl:
 assert a in s,a;s=s.replace(a,b)
# Add accepted V15 source/test provenance to the explicit input graph; no execution-ready flags.
a="C55/'compiled-timing-member-proof.json']";b="C55/'compiled-timing-member-proof.json',R/'work/s3-t3-load/paired-callback-rate-v15-staged/manifest-source-only.json',R/'work/s3-t3-load/paired-callback-rate-v15-staged/offline-cases-r1.json',R/'work/s3-t3-load/paired-callback-rate-v15-staged/check-offline.py']";assert s.count(a)==1;s=s.replace(a,b);repl.append((a,b))
new=D/'prepare-full56-v15.py';ast.parse(s)
with new.open('x') as h:h.write(s)
back=s
for a,b in reversed(repl):
 if b:back=back.replace(b,a)
# Empty deletion is explicitly attested by full forward replay; remaining inverse cannot locate insertion.
forward=old.read_text()
for a,b in repl:forward=forward.replace(a,b)
assert forward==s
write(D/'preparation-factory-source-forward.json',{'old':ref(old),'new':ref(new),'ordered_literal_replacements':repl,'full_forward_exact':True,'one_original90_override_removed_to_retain_original_donor600':True,'source_only':True})
print(json.dumps({'factory':ref(new),'metadata_proof':ref(C/'compiled-timing-member-proof.json'),'readers_inverse':ref(D/'live-readers-source-inverse.json')}))
