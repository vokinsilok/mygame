#!/usr/bin/env python3
"""Read-only, strict Format6→7 conservation audit. No world or character writes."""
from pathlib import Path
import argparse,copy,hashlib,importlib.util,json,re,sys,time,uuid
sys.dont_write_bytecode=True
R=Path('/Users/vokinsilok/DevGame');spec=importlib.util.spec_from_file_location('s5_migration_readonly',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec)
def chamber_uid(gun):return str(uuid.UUID(bytes_le=hashlib.sha256(('devgame-s1-inventory-v2:'+gun+':k1-chamber-ammo-v1').encode()).digest()[:16]))
def expected_snapshot(snapshot):
 result=copy.deepcopy(snapshot);items=result['items'];original_ids={i['uid'] for i in items};added=[]
 for gun in list(items):
  if gun['template']!='Rifle' or gun['bolt']!=0 or gun['chamber']!=0:continue
  uid=chamber_uid(gun['uid']);assert uid not in original_ids and uid not in added,'MIGRATION_UID_COLLISION'
  magazines=[i for i in items if i['parent_uid']==gun['uid'] and i['template']=='Magazine'];assert len(magazines)<=1
  rounds=[] if not magazines else [i for i in items if i['parent_uid']==magazines[0]['uid'] and i['template']=='Ammo'];assert not magazines or len(rounds)==1
  source=rounds[0] if rounds and rounds[0]['quantity']>0 else None
  chamber={'uid':uid,'template':'Ammo','quantity':int(source is not None),'slot':'Chamber','parent_uid':gun['uid'],'water_ml':0,'h':(source or gun)['h'],'m':(source or gun)['m'],'bolt':0,'chamber':0,'charge_seconds':0.0,'contaminated':False,'origin':(source or gun)['origin']}
  if source is not None:source['quantity']-=1
  gun['bolt']=1;gun['chamber']=2 if source else 1;items.append(chamber);added.append(uid)
 result['items']=sorted(items,key=lambda i:i['uid']);return result,added

def main():
 p=argparse.ArgumentParser(description=__doc__);p.add_argument('--baseline',required=True,type=Path);p.add_argument('--tag',required=True);args=p.parse_args();rec.require(re.fullmatch(r'[a-z0-9][a-z0-9-]{0,79}',args.tag),'S5_AUDIT_TAG')
 values,_=rec.load_recovery('t4-world-migration-r1');directory=rec.iso.run_path(values['run']);evidence=directory/'evidence';baseline=args.baseline.resolve();rec.require(baseline.parent==evidence.resolve(),'S5_AUDIT_BASELINE_SCOPE')
 before=rec.read_typed(baseline);rows=before.get('current');rec.require(isinstance(rows,list) and len(rows)==50,'S5_AUDIT_BASELINE_50')
 rec.require((values['common_port'],values['world_port'])==(5380,8077),'S5_AUDIT_VERIFIED_CLONE');out=evidence/(args.tag+'.json');rec.require(not out.exists(),'S5_AUDIT_CREATE_ONLY')
 for which in ('common','world'):rec.marker(values,which)
 current=[];comparisons=[];deadline=time.monotonic()+240
 for ordinal,old in enumerate(rows):
  rec.require(old['format']==6,'S5_AUDIT_FORMAT6_BASELINE');now=rec.fixture(values,['inspect','--account-id',old['account_id']],deadline);rec.require(now.get('account_id')==old['account_id'] and now.get('readonly_inspection') is True,'S5_AUDIT_IDENTITY')
  expected,added=expected_snapshot(old['snapshot']);actual=copy.deepcopy(now['snapshot']);actual['items']=sorted(actual['items'],key=lambda i:i['uid']);fields=[k for k in sorted(set(expected)|set(actual)) if expected.get(k)!=actual.get(k)]
  comparisons.append({'ordinal':ordinal,'canonicalFormat7':now['format']==7,'exactExpectedSnapshot':not fields,'unexpectedSnapshotFields':fields,'originalUIDsPreserved':set(i['uid'] for i in old['snapshot']['items']).issubset(i['uid'] for i in actual['items']),'expectedNewChamberUIDs':added,'exactUIDSet':set(i['uid'] for i in actual['items'])==set(i['uid'] for i in expected['items']),'moneyExact':old['snapshot']['money']==actual['money'],'bodyExact':old['snapshot']['body_id']==actual['body_id'],'ammunitionExact':old['snapshot']['ammunition']==actual['ammunition'],'weightExact':old['snapshot']['weight_grams']==actual['weight_grams']});current.append(now)
 old_uids=[i['uid'] for row in rows for i in row['snapshot']['items']];all_uids=[i['uid'] for row in current for i in row['snapshot']['items']];new_uids=[uid for c in comparisons for uid in c['expectedNewChamberUIDs']]
 summary={name:all(c[name] for c in comparisons) for name in ['canonicalFormat7','exactExpectedSnapshot','originalUIDsPreserved','exactUIDSet','moneyExact','bodyExact','ammunitionExact','weightExact']};summary.update(globalCharacterUIDsUnique=len(all_uids)==len(set(all_uids)),newUIDsUniqueAndDisjointFromAllOld=len(new_uids)==len(set(new_uids)) and not set(new_uids).intersection(old_uids));summary.update(characters=len(rows),newChambers=sum(len(c['expectedNewChamberUIDs']) for c in comparisons),readOnly=True,resetOrReseed=False)
 rec.write(out,{'scope':'STRICT_COLD_BOOT_FORMAT6_TO_7_MIGRATION_AUDIT_BEFORE_NATIVE_GAMEPLAY','baseline':str(baseline),'baselineSHA256':rec.file_hash(baseline),'current':current,'comparisons':comparisons,'summary':summary});print(json.dumps({'proof':str(out),'sha256':rec.file_hash(out),'summary':summary}));rec.require(all(summary[n] for n in ['canonicalFormat7','exactExpectedSnapshot','originalUIDsPreserved','exactUIDSet','moneyExact','bodyExact','ammunitionExact','weightExact','globalCharacterUIDsUnique','newUIDsUniqueAndDisjointFromAllOld']),'S5_MIGRATION_CONSERVATION_FAILED_PROOF_RETAINED')
if __name__=='__main__':main()
