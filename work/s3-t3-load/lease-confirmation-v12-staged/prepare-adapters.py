from pathlib import Path
import ast,hashlib,json
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).parent;A=D/'adapters41';A.mkdir()
O=R/'work/s3-t3-load/world-view-busy-v11-staged/adapters41'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
changes=[]
def clone(old,name,reps):
    p=O/old;before=p.read_text();after=before
    for a,b in reps:
        assert after.count(a)>0,(name,a);after=after.replace(a,b)
    inverse=after
    for a,b in reversed(reps):inverse=inverse.replace(b,a)
    assert inverse==before
    out=A/name
    with out.open('x') as f:f.write(after)
    changes.append({'old':str(p),'old_sha256':sha(p),'new':str(out),'new_sha256':sha(out),'replacements':reps,'inverse_exact':True})
    return out
profile_old='perimeter14-fifo-storage-v11-head-wake-wait-refresh-cleanup-parking-resource-audit-busy-retry-start-clock-workers-client1-server2-host-receipt-clock-exact-world-view-retry'
profile_new=profile_old.replace('-v11-','-v12-')+'-lease-confirmation'
outer=clone('load-material-r4-v11-world-view-common-rate2-candidate41.py','load-material-r4-v12-lease-common-rate2-candidate41.py',[
 ('work/s3-t3-load/world-view-busy-v11-staged/load-clients-world-view-busy-v11.py','work/s3-t3-load/lease-confirmation-v12-staged/load-clients-lease-confirmation-v12.py'),
 ('52a5f898fbd6c4ff05c64d2a3d736c7a88596062f5b6ddc5777f5b07b1f03846',sha(D/'load-clients-lease-confirmation-v12.py')),
 ('material_world_view_busy_v11_candidate41','material_lease_confirmation_v12_candidate41'),
 ('load-material-r4-v11-world-view-common-rate2-candidate41-started.once.json','load-material-r4-v12-lease-common-rate2-candidate41-started.once.json'),
 (profile_old,profile_new)])
phase=clone('run_atomic_awake_phase_candidate41_v11.py','run_atomic_awake_phase_candidate41_v12.py',[
 (str(O.relative_to(R)),str(A.relative_to(R))),
 ('load-material-r4-v11-world-view-common-rate2-candidate41','load-material-r4-v12-lease-common-rate2-candidate41'),
 ('27dab469fb351d6eec8bd40e97afb273efeb60cc01a28d6781c7b0fa5dddcef5',sha(outer)),
 ('run_atomic_awake_phase_candidate41_v11.py','run_atomic_awake_phase_candidate41_v12.py')])
newinputs=[D/'manifest.json',D/'gameplay-probe-lease-confirmation.py',D/'load-clients-lease-confirmation-v12.py',D/'Root-native-bootstrap30-bounds-lease-confirmation.py',D/'offline-cleanup-regression.py',D/'offline-request-regression.py',outer,phase]
oldguard=O/'guard-preliminary-v11-world-view-candidate41.py';g=oldguard.read_text();node=next(x for x in ast.parse(g).body if isinstance(x,ast.Assign) and any(isinstance(t,ast.Name) and t.id=='PINS' for t in x.targets));pins=ast.literal_eval(node.value);oldpins=dict(pins)
for p in newinputs:pins[str(p.relative_to(R))]=sha(p)
lines=g.splitlines(keepends=True);g=''.join(lines[:node.lineno-1])+'PINS = '+repr(pins)+'\n'+''.join(lines[node.end_lineno:])
guard=A/'guard-preliminary-v12-lease-candidate41.py'
with guard.open('x') as f:f.write(g)
m=json.loads((O/'Root-manifest-candidate41-v11-world-view-ready-r1.json').read_text())
m['execution_ready']=False;m['source_review_accepted']=False;m['state']='V12_SOURCE_REVIEW_PENDING_RUNTIME_BINDINGS_SEPARATE';m['wrapper_sha256']=sha(outer);m['traffic_profile']=profile_new
for p in newinputs:m['source_inputs'][str(p)]=sha(p)
m['V12_cleanup_source']={'path':str(D/'manifest.json'),'sha256':sha(D/'manifest.json')}
m['V12_offline_cleanup']={'path':str(D/'offline-cleanup-result-r1.json'),'sha256':sha(D/'offline-cleanup-result-r1.json')}
m['V12_offline_request']={'path':str(D/'offline-request-result-r1.json'),'sha256':sha(D/'offline-request-result-r1.json')}
template=A/'Root-manifest-candidate41-v12-lease-template.json'
with template.open('x') as f:json.dump(m,f,ensure_ascii=False,indent=2);f.write('\n')
for k,h in pins.items():assert sha(R/k)==h,k
for k,h in m['source_inputs'].items():assert sha(Path(k))==h,k
report={'purpose':'V12_LEASE_CONFIRMATION_LITERAL_ADAPTERS41','changes':changes,'guard_old_sha256':sha(oldguard),'guard_new_sha256':sha(guard),'historical_guard_pins_unchanged':all(pins[k]==v for k,v in oldpins.items()),'new_guard_pins':{str(p.relative_to(R)):sha(p) for p in newinputs},'guard_pin_count':len(pins),'source_pin_count':len(m['source_inputs']),'template_sha256':sha(template),'resource_dir_unchanged':True,'runtime_bindings_created':False,'old_once_retained_new_once_unstarted':True}
with (A/'manifest.json').open('x') as f:json.dump(report,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'manifest':sha(A/'manifest.json'),'outer':sha(outer),'phase':sha(phase),'guard':sha(guard),'template':sha(template),'pin_counts':[len(pins),len(m['source_inputs'])]}))
