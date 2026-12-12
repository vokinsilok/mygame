#!/usr/bin/env python3
"""Отдельная локальная TEST_ONLY доставка S4; QA13 и его trust/install не меняются."""
from pathlib import Path
import argparse,hashlib,importlib.util,json,os,stat,time

ROOT=Path('/Users/vokinsilok/DevGame'); HERE=ROOT/'work/s4-integration'
FROZEN=ROOT/'work/s3-t3-integration/candidate-101-s5-world'; OUT=HERE/'local-release42'
OLD=ROOT.parent/'DevGame-local-s3-qa/releases';SIGNER=ROOT.parent/'DevGame-local-s1/signing.pem'
RELEASE='s5.0.0-dev-qa-r42';SEQUENCE=42;PROFILE='s5.0.0-dev'
spec=importlib.util.spec_from_file_location('s4_delivery',ROOT/'tools/release-delivery/release_delivery.py');d=importlib.util.module_from_spec(spec);spec.loader.exec_module(d)
def sha(p):
 with Path(p).open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
def need(v,code):
 if not v:raise RuntimeError(code)
def create(p,value):
 raw=value if isinstance(value,bytes) else d.canonical(value);fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
 with os.fdopen(fd,'wb') as f:f.write(raw);f.flush();os.fsync(f.fileno())
def inventory(p):
 result={}
 for f in sorted(p.rglob('*')):
  need(not f.is_symlink(),'S4_PACKAGE_SYMLINK')
  if f.is_file():result[str(f.relative_to(p))]=sha(f)
 return result
def prepared():
 need(not OUT.is_symlink() and OUT.is_dir(),'S4_RELEASE_NOT_PREPARED');j=json.loads((OUT/'PACKAGE.json').read_text())
 need(j['release']==RELEASE and j['sequence']==SEQUENCE and j['status']=='SIGNED_VERIFIED_NOT_ACTIVE','S4_PACKAGE_STATUS')
 need(sha(FROZEN/'FROZEN_BUILD_HASHES.json')==j['frozen_manifest_sha256'],'S4_PACKAGE_BUILD_DRIFT')
 for file,h in j['files'].items():need(sha(OUT/file)==h,'S4_PREPARED_DRIFT')
 return j
def prepare():
 need(not OUT.exists(),'S4_LOCAL_RELEASE_REFUSE_OVERWRITE')
 freeze=json.loads((FROZEN/'FROZEN_BUILD_HASHES.json').read_text());witness=json.loads((FROZEN/'compile-witness.json').read_text())
 need(freeze['profile']==PROFILE and freeze['network_protocol']==210 and witness['all_three_compiled_from_same_sources'] is True and witness['build_manifest_sha256']==sha(FROZEN/'FROZEN_BUILD_HASHES.json'),'S4_COHERENT_TRIPLE_REQUIRED')
 pins=json.loads((FROZEN/'source-pins.json').read_text());need(sha(FROZEN/'source-pins.json')==freeze['source_flat_pins_sha256'],'S4_SOURCE_MANIFEST')
 for p,h in pins.items():need(sha(ROOT/p)==h,'S4_FROZEN_SOURCE_DRIFT')
 preserved={name:sha(OLD/name) for name in ('selected.json','dev-trust.json')};trust=json.loads((HERE/'test-security-20261209/test-release-trust.json').read_text());need(trust['channel']=='TEST_ONLY','S4_ONLY_TEST_TRUST')
 info=SIGNER.lstat();metadata=(info.st_dev,info.st_ino,info.st_mode,info.st_uid,info.st_nlink,info.st_size,info.st_mtime_ns)
 need(stat.S_ISREG(info.st_mode) and stat.S_IMODE(info.st_mode)==0o600 and info.st_uid==os.getuid() and info.st_nlink==1 and not SIGNER.is_symlink(),'S4_READONLY_SIGNER_METADATA')
 from cryptography.hazmat.primitives import serialization
 key=serialization.load_pem_private_key(SIGNER.read_bytes(),password=None);public=key.public_key().public_bytes(serialization.Encoding.PEM,serialization.PublicFormat.SubjectPublicKeyInfo)
 keyid='s1-local-dev-'+hashlib.sha256(key.public_key().public_bytes(serialization.Encoding.DER,serialization.PublicFormat.SubjectPublicKeyInfo)).hexdigest()[:16]
 need(key.key_size==3072 and trust['keys'].get(keyid)==public.decode() and keyid not in trust['revoked'],'S4_EXISTING_TEST_SIGNER_MATCH')
 now=int(time.time());expires=min(now+3*86400,int(trust['trust_until']));need(expires>now+600,'S4_EXISTING_TEST_TRUST_EXPIRED')
 OUT.mkdir(mode=0o700);release=OUT/RELEASE;release.mkdir(mode=0o700);variants=[]
 for label,target in [('Mac101',{'os':'macos','arch':'universal2','role':'client'}),('Windows77',{'os':'windows','arch':'x86_64','role':'client'})]:
  row=freeze['builds'][label];source=Path(row['path']);need(source==FROZEN/'FrozenBuilds'/label and inventory(source)==row['files'],'S4_FULL_FROZEN_CLIENT')
  archive=release/d.artifact_name(target);variant=d.package_variant(source,sorted(row['files']),target,row['executable'],archive)
  need({v['path']:v['sha256'] for v in variant['files']}==row['files'],'S4_ARCHIVE_EXACT_BUILD');d.verify_artifact(archive,variant,time.monotonic()+300);variants.append(variant)
 content=hashlib.sha256(d.canonical([v['files'] for v in variants])).hexdigest()
 compatibility={'protocol':'s1-v1','profile_id':'s5','profile_revision':PROFILE,'profile_sha256':hashlib.sha256(PROFILE.encode()).hexdigest(),'content_sha256':content}
 payload={'release_id':RELEASE,'sequence':SEQUENCE,'issued_at':now,'expires_at':expires,'channel':'TEST_ONLY','compatibility':compatibility,
  'provenance':{'source_sha256':freeze['source_flat_pins_sha256'],'deps_sha256':sha(ROOT/'apps/unity/DevGame/Packages/packages-lock.json'),'evidence_sha256':sha(FROZEN/'FROZEN_BUILD_HASHES.json')},'variants':variants}
 signed=d.sign(payload,keyid,key);create(release/'manifest.json',signed)
 expected={'release_id':RELEASE,'compatibility':compatibility,'variant_target':{'os':'macos','arch':'arm64','role':'client'}}
 need(d.verify_manifest(signed,{keyid:public},now=now,minimum_sequence=SEQUENCE,expected=expected,revoked=frozenset(trust['revoked']))==payload,'S4_PUBLIC_SIGNATURE')
 descriptor={'release_id':RELEASE,'sequence':SEQUENCE,'payload_sha256':hashlib.sha256(d.canonical(payload)).hexdigest(),'compatibility':compatibility}
 create(OUT/'selected-proposal.json',descriptor);create(OUT/'dev-trust.json',{'channel':'TEST_ONLY','keys':{keyid:public.decode()},'revoked':trust['revoked'],'trust_until':expires,'minimum_sequence':SEQUENCE})
 after=SIGNER.lstat();need(metadata==(after.st_dev,after.st_ino,after.st_mode,after.st_uid,after.st_nlink,after.st_size,after.st_mtime_ns),'S4_SIGNER_UNCHANGED')
 need(all(sha(OLD/n)==h for n,h in preserved.items()),'S4_OLD_QA13_PRESERVED')
 files={str(p.relative_to(OUT)):sha(p) for p in OUT.rglob('*') if p.is_file()};create(OUT/'PACKAGE.json',{'release':RELEASE,'sequence':SEQUENCE,'status':'SIGNED_VERIFIED_NOT_ACTIVE','frozen_manifest_sha256':sha(FROZEN/'FROZEN_BUILD_HASHES.json'),'source_sha256':freeze['source_flat_pins_sha256'],'files':files,'old_qa13_public_pins':preserved,'signer_copied_or_printed':False,'external_publication':False,'installation_started':False})
 print(json.dumps({'release':RELEASE,'status':'LOCAL_SIGNED_VERIFIED_NOT_ACTIVE','variants':len(variants),'files':sum(len(v['files']) for v in variants)}),flush=True)
def activate():
 j=prepared();need(not (OUT/'selected.json').exists(),'S4_LOCAL_SELECTED_EXISTS');need(all(sha(OLD/n)==h for n,h in j['old_qa13_public_pins'].items()),'S4_OLD_QA13_PRESERVED')
 create(OUT/'selected.json',(OUT/'selected-proposal.json').read_bytes());create(OUT/'ACTIVATED.json',{'release':RELEASE,'sequence':SEQUENCE,'channel':'TEST_ONLY','selected_sha256':sha(OUT/'selected.json'),'package_sha256':sha(OUT/'PACKAGE.json'),'external_publication':False,'old_qa13_unchanged':True,'installation_started':False})
 print('S4_LOCAL_TEST_ONLY_SELECTED; QA13 untouched; installation/game pending',flush=True)
if __name__=='__main__':
 p=argparse.ArgumentParser(description=__doc__);p.add_argument('phase',choices=['prepare','activate']);a=p.parse_args();prepare() if a.phase=='prepare' else activate()
