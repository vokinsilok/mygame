"""Один native Null-graphics negative UI test + реальные owner view/move; не UI/GPU/capacity PASS."""
from pathlib import Path
import argparse,ast,contextlib,hashlib,io,json,os,re,sys,uuid

R=Path('/Users/vokinsilok/DevGame');P=R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private'
C=R/'work/s3-t3-integration/candidate-53-null-graphics-ui'
G=R/'work/s3-t3-load/candidate53-load-adapters-staged/generated53-r1'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def need(ok,code):
    if not ok:raise ValueError(code)
def save(p,v):
    fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
    with os.fdopen(fd,'w') as f:json.dump(v,f,ensure_ascii=False,indent=2);f.write('\n')
def ref(p):return {'path':str(p),'sha256':sha(p)}

a=argparse.ArgumentParser();a.add_argument('--execute-one-null-policy-probe',action='store_true',required=True);a.add_argument('--preflight',type=Path,required=True);args=a.parse_args()
need(args.preflight.is_absolute() and args.preflight.parent==G,'EXACT_53_PREFLIGHT_PARENT')
pre=json.loads(args.preflight.read_text());sp=C/'source-pins.json';bp=C/'FROZEN_BUILD_HASHES.json'
need(sha(sp)=='e62d14e9ab66aa02478ab898be930e617e9a269c5eeb15d2f4625f0e290d734c','REVIEWED53_SOURCE')
pins=json.loads(sp.read_text());need(len(pins)==587 and all(sha(R/k)==v for k,v in pins.items()),'ALL587_ACTIVE_EXACT')
need(json.loads((C/'build-sequence-complete.json').read_text())['status']=='ALL_THREE_BUILDS_EXIT0_SOURCES_EXACT','ALL_THREE_BUILDS')
reader=G/'Root-preflight-current53-workers2-live-pid-v2.py'
need(pre['source_manifest_sha256']==sha(sp) and pre['build_manifest_sha256']==sha(bp) and pre['reader_source_sha256']==sha(reader),'COHERENT_PREFLIGHT53')
need(pre['authoritative_online_before_native']==0 and pre['source587_exact'] and pre['server958_exact'],'ONLINE0_FULL_STRONG')
base=P/'retake-capture-cd4fc827bae94628b1e14ffbc5e93107';assessment=base/'baseline-assessment.json'
need(sha(assessment)=='421b02e43256adf9974aecdbd7659865a5fe5b20426d26755a698d69b7882be0','PROTECTED2154_AFTER_FAILED_PROBE_NOT_PARKED')
decoded=base/'decoded-current-baseline.json';need(sha(decoded)=='2b6bffa543d4834a2c5dac357583f843c2dd1d49bf36235d5302fa7ee766a063','SEALED_DECODED50')
v=json.loads(decoded.read_text());actor=next(x for x in v['characters'] if x['ordinal']==0)
pop=P/'population.json';need(sha(pop)=='5df0469ebb082a39f64c68c8d31c1809fa9a175a7746d1b9181390b874f9ae5f','SEALED_POPULATION')
target=next(x for x in json.loads(pop.read_text())['accounts'] if x['ordinal']==0)
f=json.loads(bp.read_text())['builds']['Mac53'];bundle=Path(f['path']);need({str(p.relative_to(bundle)):sha(p) for p in bundle.rglob('*') if p.is_file()}==f['files'] and len(f['files'])==311,'FULL_MAC53_311')
client=bundle/f['executable'];wrapper=R/'work/s3-t3-load/lease-confirmation-v12-staged/Root-native-bootstrap30-bounds-lease-confirmation.py'
need(sha(wrapper)=='f1a2c08684dadcd59e3a65d15ca432b319b63a4f20d255236546dd3d2ec6c802','EXACT_EXISTING_WRAPPER')
common={'ready':True,'owner_public_id':actor['public_id'],'life':0,'sleeping':False,'s3_control_blocked':False,'money':actor['money'],'inventory_count':len(actor['items']),'shots':0,'graphics_device':'Null'}
steps=[]
def add(id,kind,expect=None,**fields):steps.append(dict(id=id,kind=kind,timeout=25,expect=dict(common,**(expect or {})),**fields))
add('sealed','snapshot');add('continue-saved','arrival',choice=0);add('close-legacy','menu',menu='close')
add('null-policy-inventory-negative','menu',menu='inventory')
operation=str(uuid.uuid4());add('real-owner-view','request',action='view',args={},operation=operation)
add('actual-move-out','move',x=target['x']-.25,z=target['z'],tolerance=.05,sprint=False,stance=2)
add('one-prone-return','move',x=target['x'],z=target['z'],tolerance=.05,sprint=False,stance=2);add('prone-neutral','wait',seconds=1)
add('fresh-prone-settled','snapshot',{'owner_aim_projection.stance':2})
add('explicit-standing','move',x={'$ref':'fresh-prone-settled.current_position.x'},z={'$ref':'fresh-prone-settled.current_position.z'},tolerance=.05,sprint=False,stance=0);add('standing-neutral','wait',seconds=1)
final={'owner_aim_projection.stance':0}
for axis in ('x','y','z'):final['current_position.'+axis]={'$gte':target[axis]-.08,'$lte':target[axis]+.08}
add('final-standing-one','snapshot',final);add('final-standing-two','snapshot',final)
route=P/'load-handoff/null-policy53-probe0-r2.json';save(route,{'purpose':'devgame-s3-qa-v1','run_id':pre['run_id'],'server_id':pre['server_id'],'route_id':'null-policy53-r2-negative-and-owner-view-move','steps':steps})
save(P/'null-policy53-probe0-r2.once.json',{'preflight':ref(args.preflight),'baseline':ref(assessment),'route':ref(route),'helper':ref(Path(__file__).resolve()),'negative_ui_absence_only_not_GUI_PASS':True})
# Исполняется прежний проверенный wrapper без последнего CLI-вызова; все исходные guards остаются.
source=wrapper.read_text();tree=ast.parse(source);need(isinstance(tree.body[-1],ast.Raise) and ast.get_source_segment(source,tree.body[-1])=='raise SystemExit(n.main())','EXACT_WRAPPER_CLI_TAIL')
ns={'__file__':str(wrapper),'__name__':'null53_bound_existing_wrapper'}
exec(compile(ast.Module(body=tree.body[:-1],type_ignores=[]),str(wrapper),'exec'),ns)
n=ns['n'];original=n.expectations;negative=[]
def expected(sample,step):
    if step.get('id')!='null-policy-inventory-negative':return original(sample,step)
    need(step['kind']=='menu' and step['menu']=='inventory' and sample.get('graphics_device')=='Null' and sample.get('status')=='presentation_unavailable','EXACT_NULL_UI_ABSENCE_NOT_RENDER_PASS')
    # Только ожидаемый отрицательный status. Все остальные поля проверяет оригинальный SDK.
    negative.append({'status':sample['status'],'graphics_device':sample['graphics_device']})
    checked=dict(sample);checked['status']='presentation_hook_invoked';original(checked,step)
n.expectations=expected
sys.argv=[str(wrapper),'--run','t3-load-meshy-r1','--ordinal','0','--client',str(client),'--route',str(route),'--seconds','180','--headless','--expected-owner',actor['public_id']]
output=io.StringIO()
with contextlib.redirect_stdout(output):code=n.main()
stdout=output.getvalue();need(len(stdout)<=8192,'BOUNDED_CLI_STDOUT');matches=re.findall(r'S3 native: route complete; ([^\n]+/summary.json)',stdout)
save(P/'null-policy53-probe0-r2-cli-result.json',{'exit_code':code,'stdout':stdout,'negative_observations':negative,'no_automatic_retry':True})
need(code==0 and len(matches)==1 and len(negative)==1,'NATIVE_NULL_NEGATIVE_OR_OWNER_ROUTE_FAILED_RETAINED')
summary=Path(matches[0]);s=json.loads(summary.read_text());need(s['route_complete'] and s['client']['native_exit_code']==0 and s['client']['lease_cleanup_confirmed'],'ACTUAL_ROUTE_CLEAN')
out=json.loads((summary.parent/'step-0006.json').read_text());end=json.loads((summary.parent/'step-0013.json').read_text());initial=json.loads((summary.parent/'step-0001.json').read_text())
need(abs(out['current_position']['x']-target['x'])>.08 and abs(out['current_position']['x']-initial['current_position']['x'])>.08 and end['network_input']['accepted']>initial['network_input']['accepted'],'ACTUAL_INTENT_MOVEMENT_REQUIRED')
save(P/'null-policy53-probe0-r2-scoped-result.json',{'status':'ACTUAL_NULL_UI_ABSENCE_AND_REAL_OWNER_VIEW_MOVE_SCOPED_PASS_NOT_UI_GPU_CAPACITY_PASS','summary':ref(summary),'preflight':ref(args.preflight),'route':ref(route),'negative_observations':negative,'actual_movement_and_inputs':True,'fresh_RO50_parked_and_all2154_core_check_still_required':True,'no_saved_state_grants_or_forcepose':True})
print(json.dumps({'result':ref(P/'null-policy53-probe0-r2-scoped-result.json'),'native_summary':ref(summary)}))
