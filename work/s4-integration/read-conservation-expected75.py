#!/usr/bin/env python3
"""Readonly-аудит сохранности50 персонажей; записывает новый private proof, БД не меняет."""
from pathlib import Path
import argparse,importlib.util,json,re,sys,time
sys.dont_write_bytecode=True
R=Path('/Users/vokinsilok/DevGame')
spec=importlib.util.spec_from_file_location('s4_readonly_recovery',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec)
p=argparse.ArgumentParser();p.add_argument('--baseline',required=True,type=Path);p.add_argument('--tag',required=True);p.add_argument('--expected-from',required=True,type=Path);args=p.parse_args()
rec.require(re.fullmatch(r'[a-z0-9][a-z0-9-]{0,79}',args.tag),'AUDIT_TAG')
values,_=rec.load_recovery('t4-world-migration-r1');directory=rec.iso.run_path(values['run']);evidence=directory/'evidence'
baseline=args.baseline.resolve();rec.require(baseline.parent==evidence.resolve(),'AUDIT_BASELINE_PATH')
expectation=json.loads(args.expected_from.read_text());deltas={int(k):v for k,v in expectation['expectedMoneyDeltasFromPostBankBaseline'].items()};assert all(isinstance(v,int) for v in deltas.values());
before=rec.read_typed(baseline);rows=before.get('current');rec.require(isinstance(rows,list) and len(rows)==50,'AUDIT_BASELINE_COUNT')
rec.require(values['common_port']==5380 and values['world_port']==8077,'AUDIT_ONLY_VERIFIED_CLONE')
for which in ('common','world'):rec.marker(values,which)
out=evidence/(args.tag+'.json');rec.require(not out.exists(),'AUDIT_NO_OVERWRITE')
deadline=time.monotonic()+240;current=[];comparisons=[]
for ordinal,old in enumerate(rows):
 now=rec.fixture(values,['inspect','--account-id',old['account_id']],deadline)
 rec.require(now.get('account_id')==old['account_id'] and now.get('readonly_inspection') is True,'AUDIT_READONLY_IDENTITY')
 a,b=old['snapshot'],now['snapshot'];uids=lambda s:sorted(i['uid'] for i in s['items'])
 comparisons.append({'ordinal':ordinal,'moneyExact':a['money']+deltas.get(ordinal,0)==b['money'],'expectedMoneyDelta':deltas.get(ordinal,0),'itemUIDsExact':uids(a)==uids(b),'bodyExact':a['body_id']==b['body_id'],'characterExact':a['character_id']==b['character_id'],'changedSnapshotFields':[k for k in sorted(set(a)|set(b)) if a.get(k)!=b.get(k)],'changedEnvelopeFields':[k for k in sorted(set(old)|set(now)) if k!='snapshot' and old.get(k)!=now.get(k)]})
 current.append(now)
world=rec.table_metadata(values,'world');summary={'characters':50,'allMoneyExact':all(c['moneyExact'] for c in comparisons),'allItemUIDsExact':all(c['itemUIDsExact'] for c in comparisons),'allBodiesExact':all(c['bodyExact'] for c in comparisons),'allCharactersExact':all(c['characterExact'] for c in comparisons),'readOnly':True,'resetOrReseed':False,'changedSnapshotOrdinals':[c['ordinal'] for c in comparisons if c['changedSnapshotFields']]}
rec.write(out,{'baseline':str(baseline),'baselineSHA256':rec.file_hash(baseline),'expectation':str(args.expected_from.resolve()),'expectationSHA256':rec.file_hash(args.expected_from),'current':current,'comparisons':comparisons,'summary':summary,'worldTables':world})
print(json.dumps({'proof':str(out),'sha256':rec.file_hash(out),'summary':summary,'worldRows':{k:v['rows'] for k,v in world.items()}},ensure_ascii=False))
rec.require(all(summary[k] for k in ('allMoneyExact','allItemUIDsExact','allBodiesExact','allCharactersExact')),'AUDIT_CONSERVATION_FAILED_PROOF_RETAINED')
