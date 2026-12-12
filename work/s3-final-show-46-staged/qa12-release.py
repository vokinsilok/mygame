#!/usr/bin/env python3
"""Fixed local TEST_ONLY QA12: reviewed packaging/promotion and readonly installed-tree proof; no installer replacement."""
import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import shutil
import signal
import stat
import struct
import sys
import time
import uuid

sys.dont_write_bytecode=True
ROOT=Path('/Users/vokinsilok/DevGame')
HERE=ROOT/'work/s3-final-show-46-staged'
OLD=ROOT/'work/s3-t3-launcher/qa9-remote-equipment'
QA=Path('/Users/vokinsilok/DevGame-local-s3-qa/releases')
RELEASE='s3.0.0-dev-qa-macos-r12'
KEY_ID='s1-local-dev-01cf683821f6223e'
PUBLIC_SHA='671177bdd8203ab81b94f128bda2a931995ba7815538417dd08b5d337b690040'
SIGNER=Path('/Users/vokinsilok/DevGame-local-s1/signing.pem')
FRESH=HERE/'fresh-launcher-data'


def need(ok,code):
    if not ok:raise ValueError(code)


def guard(path):
    path=Path(path);need(not any(p.is_symlink() for p in (path,*path.parents)),'SYMLINK_REJECTED');return path


def sha(path):
    with guard(path).open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()


def load(path):
    path=guard(path);need(path.stat().st_size<=4*1024*1024,'JSON_BOUND');return json.loads(path.read_bytes())


def create(path,value):
    path=guard(path);raw=value if isinstance(value,bytes) else json.dumps(value,ensure_ascii=False,indent=2,allow_nan=False).encode()+b'\n'
    fd=os.open(path,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
    with os.fdopen(fd,'wb') as f:f.write(raw);f.flush();os.fsync(f.fileno())


def tree(path):
    path=guard(path);entries=list(path.rglob('*'));need(not any(p.is_symlink() for p in entries),'TREE_SYMLINK')
    return {str(p.relative_to(path)):sha(p) for p in entries if p.is_file()}


def checked(ref):
    p=Path(ref['path']);need(re.fullmatch(r'[0-9a-f]{64}',ref['sha256']) and sha(p)==ref['sha256'],'EXACT_REVIEWED_REF');return p


def candidate(b):
    c=b['candidate'];manifest=checked(c['manifest']);source=checked(c['source']);witness=checked(c['witness'])
    frozen=load(manifest);pins=load(source);compiled=load(witness);mac=frozen['builds'][c['mac_key']];server=frozen['builds'][c['server_key']]
    need(frozen['profile']=='s3.0.0-dev' and frozen['ngo']==204 and frozen['character_format']==6 and frozen['corpse_format']==3,'CANONICAL_S3_PROTOCOL')
    need(len(pins)==c['counts']['source'] and frozen['source_flat_pins_sha256']==sha(source),'ACTUAL_FULL_SOURCE_BINDING')
    for p,h in pins.items():
        need(not Path(p).is_absolute() and '..' not in Path(p).parts and sha(ROOT/p)==h,'FULL_SOURCE_CURRENT_EXACT')
    need(compiled['build_exit_code']==compiled['windows_build_exit_code']==compiled['linux_build_exit_code']==0 and compiled['sources_unchanged'] is True and compiled['universal2'] is True and compiled['source_files']==len(pins) and compiled['full_bundle_files']==c['counts']['app'] and compiled['mac_build']==c['mac_key'] and compiled['server_build']==c['server_key'] and compiled['source_flat_pins_sha256']==sha(source) and compiled['build_manifest_sha256']==sha(manifest),'THREE_TARGET_COHERENT_WITNESS')
    app=Path(mac['path']);need(app.name=='DevGameS1.app' and len(mac['files'])==mac['full_file_count']==c['counts']['app'] and tree(app)==mac['files'],'FULL_GENUINE_APP_INVENTORY')
    need(server['full_file_count']==len(server['files'])==c['counts']['server'] and server['files'][server['game_assembly']]==server['game_assembly_sha256'],'COHERENT_SERVER_FULL_REFERENCE')
    need(set(p.name for p in app.parent.iterdir())=={'DevGameS1.app','s3-build.json'} and sha(app.parent/'s3-build.json')==mac['marker_sha256'] and sha(app/mac['executable'])==mac['executable_sha256'],'GENUINE_BUILD_MARKER_ENTRYPOINT')
    with (app/mac['executable']).open('rb') as f:header=f.read(1024)
    magic,count=struct.unpack('>II',header[:8]);need(magic in (0xcafebabe,0xcafebabf) and count==2,'UNIVERSAL2')
    stride=20 if magic==0xcafebabe else 32;need({struct.unpack_from('>I',header,8+i*stride)[0] for i in range(count)}=={0x01000007,0x0100000c},'UNIVERSAL2_ARCHES')
    return frozen,mac,pins


def preservation(b,selected_after=None):
    old=load(OLD/'offline-summary.json');proof=load(OLD/'preservation-pins.json');sealed=load(OLD/'manifest-offline.json')
    pins=dict(old['preserved_public_inputs_sha256']);pins.update(proof['before_sha256'])
    pins.update({str(ROOT/p):h for p,h in sealed['input_and_deliverable_sha256'].items()})
    pins[str(OLD/'manifest-offline.json')]=b['input_sha256'][str(OLD/'manifest-offline.json')]
    pins[str(QA/'s3.0.0-dev-qa-macos-r9/manifest.json')]=old['manifest_sha256'];pins[str(QA/'s3.0.0-dev-qa-macos-r9/macos-universal2-client.tar')]=old['archive_sha256']
    # QA9 was deliberately published/installed after the old QA4-bound offline snapshot.
    pins[str(QA/'selected.json')]=selected_after or b['selected11_sha256']
    for p,h in b['old_QA9_install_state_sha256'].items():pins[p]=h
    need(str(SIGNER) not in pins,'NO_PRIVATE_KEY_IN_PRESERVATION_MAP');need(all(sha(p)==h for p,h in pins.items()),'OLD_QA4_TO9_NORMAL29_TRUST_WITNESSES_EXACT')
    for name in ('qa5-s3b','qa6-medical-preview','qa7-display-r2'):
        packet=ROOT/'work/s3-t3-launcher'/name;m=load(packet/'manifest.json');expected={str(ROOT/p) for p in m['input_and_deliverable_sha256'] if p.startswith(str(packet.relative_to(ROOT))+'/')}|{str(packet/'manifest.json')}
        need(expected=={str(p) for p in packet.rglob('*') if p.is_file()} and not any(p.is_symlink() for p in packet.rglob('*')),'WHOLE_OLD_SEALED_PACKET')
    old8=ROOT/'work/s3-t3-launcher/qa8-counter-final';expected8=proof['QA8_exact_packet_files']
    need(len(expected8)==19 and {str(ROOT/p) for p in expected8}=={str(p) for p in old8.rglob('*') if p.is_file()} and all(sha(ROOT/p)==h for p,h in expected8.items()),'ENTIRE_QA8_NINETEEN_FILES')
    obsolete_absences={str(OLD/'fresh-launcher-data'),str(QA/'s3.0.0-dev-qa-macos-r9')}
    need(obsolete_absences<=set(proof['must_remain_absent']),'EXPLICIT_QA9_PUBLISHED_INSTALL_TRANSITION')
    need(all(not Path(p).exists() and not Path(p).is_symlink() for p in proof['must_remain_absent'] if p not in obsolete_absences),'ALL_OTHER_OLD_ABSENCES_REMAIN_STRICT')
    old_installed=load(OLD/'ordinary-GUI-r1/installed-proof.json');old_frozen=load(checked(b['old_QA9_canonical_manifest']))['builds']['Mac33']
    need(old_installed['sequence']==9 and tree(Path(old_installed['installed_app']))==old_frozen['files'] and sha(Path(old_installed['installed_app']).parent/'s3-build.json')==old_frozen['marker_sha256'],'OLD_QA9_INSTALLED_APP_AND_GENUINE_MARKER_PRESERVED')


def prepare(b,d,parser):
    need(not (HERE/'prepared').exists() and not FRESH.exists() and not (QA/RELEASE).exists(),'FIRST_QA12_PREP_FRESH_PATHS')
    frozen,mac,_=candidate(b);preservation(b);selected=load(QA/'selected.json')
    need(selected['sequence']==11 and selected['release_id']=='s3.0.0-dev-qa-macos-r11','CURRENT_SELECTED11_NOT_OLD4')
    trust=load(QA/'dev-trust.json');need(trust['channel']=='TEST_ONLY' and set(trust['keys'])=={KEY_ID} and KEY_ID not in trust['revoked'],'EXISTING_TEST_ONLY_PUBLIC_TRUST')
    spec=importlib.util.spec_from_file_location('qa12_existing_build_contract',ROOT/'apps/common-server/package-s1.py');contract=importlib.util.module_from_spec(spec);spec.loader.exec_module(contract)
    source=Path(mac['path']).parent;entry='DevGameS1.app/'+mac['executable'];contract.verify_s3_build(source,entry,'macos',parser)
    work=HERE/'prepared';work.mkdir(mode=0o700);create(work/'prepare-once.json',{'release':RELEASE,'sequence':12,'binding_sha256':sha(Path(b['_binding']))})
    info=guard(SIGNER).lstat();identity=(info.st_dev,info.st_ino,info.st_mode,info.st_uid,info.st_nlink,info.st_size,info.st_mtime_ns)
    need(stat.S_ISREG(info.st_mode) and stat.S_IMODE(info.st_mode)==0o600 and info.st_uid==os.getuid() and info.st_nlink==1,'READONLY_EXISTING_SIGNER_METADATA')
    from cryptography.hazmat.primitives import serialization
    key=serialization.load_pem_private_key(SIGNER.read_bytes(),password=None);public=key.public_key().public_bytes(serialization.Encoding.PEM,serialization.PublicFormat.SubjectPublicKeyInfo)
    keyid='s1-local-dev-'+hashlib.sha256(key.public_key().public_bytes(serialization.Encoding.DER,serialization.PublicFormat.SubjectPublicKeyInfo)).hexdigest()[:16]
    need(key.key_size==3072 and keyid==KEY_ID and hashlib.sha256(public).hexdigest()==PUBLIC_SHA and public.decode()==trust['keys'][KEY_ID],'EXISTING_SIGNER_PUBLIC_MATCH')
    release=work/'release';release.mkdir(mode=0o700);archive=release/'macos-universal2-client.tar'
    expected={'DevGameS1.app/'+p:h for p,h in mac['files'].items()};expected['s3-build.json']=mac['marker_sha256']
    variant=d.package_variant(source,sorted(expected),{'os':'macos','arch':'universal2','role':'client'},entry,archive)
    need({r['path']:r['sha256'] for r in variant['files']}==expected and len(variant['files'])==b['candidate']['counts']['app']+1,'ALL_APP_PLUS_GENUINE_MARKER_IN_TAR')
    digest=hashlib.sha256(d.canonical(variant['files'])).hexdigest();now=int(time.time());expires=now+7*86400
    compat={'protocol':'s1-v1','profile_id':'s3','profile_revision':'s3.0.0-dev','profile_sha256':hashlib.sha256(b's3.0.0-dev').hexdigest(),'content_sha256':digest}
    payload={'release_id':RELEASE,'sequence':12,'issued_at':now,'expires_at':expires,'channel':'TEST_ONLY','compatibility':compat,'provenance':{'source_sha256':digest,'deps_sha256':sha(ROOT/'apps/unity/DevGame/Packages/packages-lock.json'),'evidence_sha256':b['candidate']['manifest']['sha256']},'variants':[variant]}
    signed=d.sign(payload,KEY_ID,key);create(release/'manifest.json',signed)
    expected_descriptor={'release_id':RELEASE,'compatibility':compat,'variant_target':{'os':'macos','arch':'arm64','role':'client'}}
    for minimum in (11,12):need(d.verify_manifest(signed,{KEY_ID:public},now=now,minimum_sequence=minimum,expected=expected_descriptor,revoked=frozenset(trust['revoked']))==payload,'PUBLIC_SIGNATURE_MONOTONIC11_TO12')
    d.verify_artifact(archive,variant,time.monotonic()+120)
    descriptor={'release_id':RELEASE,'sequence':12,'payload_sha256':hashlib.sha256(d.canonical(payload)).hexdigest(),'compatibility':compat}
    config=work/'config';config.mkdir(mode=0o700);create(config/'selected-proposal.json',d.canonical(descriptor))
    create(config/'dev-trust.json',d.canonical({'channel':'TEST_ONLY','keys':{KEY_ID:public.decode()},'revoked':trust['revoked'],'trust_until':expires,'minimum_sequence':12}))
    create(config/'launcher-environment.json',{'DEVGAME_COMMON_URL':'http://127.0.0.1:5280','DEVGAME_RELEASE_TRUST':str(config/'dev-trust.json'),'DEVGAME_LAUNCHER_DATA_ROOT':str(FRESH),'DOTNET_ROOT':'/Users/vokinsilok/.dotnet'})
    create(work/'payload.json',d.canonical(payload));after=SIGNER.lstat()
    need(identity==(after.st_dev,after.st_ino,after.st_mode,after.st_uid,after.st_nlink,after.st_size,after.st_mtime_ns),'SIGNER_METADATA_UNCHANGED')
    candidate(b);preservation(b);need(not FRESH.exists() and not (QA/RELEASE).exists(),'NOT_PUBLISHED_NOT_INSTALLED')
    create(work/'package-summary.json',{'status':'OFFLINE_QA12_SIGNED_PUBLIC_VERIFIED_NOT_PUBLISHED','release_id':RELEASE,'sequence':12,'channel':'TEST_ONLY','candidate_manifest':b['candidate']['manifest'],'source':b['candidate']['source'],'witness':b['candidate']['witness'],'files':len(expected),'archive_sha256':sha(archive),'manifest_sha256':sha(release/'manifest.json'),'payload_sha256':descriptor['payload_sha256'],'selected_body_sha256':sha(config/'selected-proposal.json'),'trust_sha256':sha(config/'dev-trust.json'),'environment_sha256':sha(config/'launcher-environment.json'),'public_pem_sha256':PUBLIC_SHA,'issued_at':now,'expires_at':expires,'key_material_copied_or_printed':False,'shared_mutation':False,'GUI_or_child_started':False})


def package(b,d):
    summary=load(checked(b['package_summary']));work=HERE/'prepared';signed=(work/'release/manifest.json').read_bytes();trust=load(work/'config/dev-trust.json')
    need(summary['status']=='OFFLINE_QA12_SIGNED_PUBLIC_VERIFIED_NOT_PUBLISHED' and summary['release_id']==RELEASE and summary['sequence']==12 and summary['candidate_manifest']==b['candidate']['manifest'] and summary['source']==b['candidate']['source'] and summary['witness']==b['candidate']['witness'] and summary['channel']=='TEST_ONLY','EXACT_QA12_OFFLINE_SUMMARY')
    need(sha(work/'release/manifest.json')==summary['manifest_sha256'] and sha(work/'release/macos-universal2-client.tar')==summary['archive_sha256'] and sha(work/'config/selected-proposal.json')==summary['selected_body_sha256'] and sha(work/'config/dev-trust.json')==summary['trust_sha256'] and sha(work/'config/launcher-environment.json')==summary['environment_sha256'] and sha(work/'payload.json')==summary['payload_sha256'],'IMMUTABLE_QA12_RELEASE_BYTES')
    payload=d.verify_manifest(signed,{KEY_ID:trust['keys'][KEY_ID].encode()},now=int(time.time()),minimum_sequence=12,expected={'release_id':RELEASE,'compatibility':load(work/'payload.json')['compatibility'],'variant_target':{'os':'macos','arch':'arm64','role':'client'}},revoked=frozenset(trust['revoked']))
    need(payload['sequence']==12 and payload['channel']=='TEST_ONLY' and hashlib.sha256(d.canonical(payload)).hexdigest()==summary['payload_sha256'] and hashlib.sha256(trust['keys'][KEY_ID].encode()).hexdigest()==PUBLIC_SHA and trust['channel']=='TEST_ONLY' and trust['minimum_sequence']==12 and set(trust['keys'])=={KEY_ID},'PUBLIC_PAYLOAD_TEST_ONLY_TRUST_MATCH')
    return summary,payload


def promote(b,d):
    summary,_=package(b,d);candidate(b);preservation(b);dest=guard(QA/RELEASE);need(not dest.exists() and not FRESH.exists(),'NEW_RELEASE_AND_INSTALL_ROOT_ABSENT')
    evidence=HERE/'promotion-evidence';evidence.mkdir(mode=0o700);raw=(QA/'selected.json').read_bytes();create(evidence/'selected11-RAW-before.json',raw)
    need(sha(evidence/'selected11-RAW-before.json')==b['selected11_sha256'] and load(QA/'selected.json')['sequence']==11,'CREATE_NEW_PRIVATE_RAW_SELECTED11_BEFORE_COPY')
    incoming=QA/('.qa12-reviewed-'+uuid.uuid4().hex);incoming.mkdir(mode=0o700);info=incoming.stat();identity=(info.st_dev,info.st_ino)
    expected={'manifest.json':summary['manifest_sha256'],'macos-universal2-client.tar':summary['archive_sha256']}
    for name,h in expected.items():
        fd=os.open(incoming/name,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
        with (HERE/'prepared/release'/name).open('rb') as src,os.fdopen(fd,'wb') as target:shutil.copyfileobj(src,target,1048576);target.flush();os.fsync(target.fileno())
        need(sha(incoming/name)==h,'IMMUTABLE_RELEASE_COPY_EXACT')
    preservation(b);need(not dest.exists() and not dest.is_symlink(),'OWN_DEST_ABSENT_IMMEDIATELY_BEFORE_RENAME');os.rename(incoming,dest)
    def own_release():
        info=dest.lstat();need({p.name for p in dest.iterdir()}==set(expected),'OWN_RELEASE_EXACT_TWO_ENTRIES');need(stat.S_ISDIR(info.st_mode) and info.st_uid==os.getuid() and stat.S_IMODE(info.st_mode)==0o700 and (info.st_dev,info.st_ino)==identity and tree(dest)==expected,'ONLY_OWN_REAL_RENAMED_EXACT_TWO_FILE_RELEASE')
        for name in expected:
            info=(dest/name).lstat();need(stat.S_ISREG(info.st_mode) and info.st_uid==os.getuid() and stat.S_IMODE(info.st_mode)==0o600 and info.st_nlink==1,'OWN_RELEASE_PRIVATE_REGULAR_FILES')
    own_release();preservation(b)
    proposal=(HERE/'prepared/config/selected-proposal.json').read_bytes();temp=QA/('selected.json.'+uuid.uuid4().hex+'.pending');create(temp,proposal)
    preservation(b);own_release();need(sha(evidence/'selected11-RAW-before.json')==b['selected11_sha256'],'RAW11_COPY_PRESERVED')
    need(sha(temp)==summary['selected_body_sha256'],'TEMP_SELECTED12_SHA_IMMEDIATELY_BEFORE_REPLACE')
    os.replace(temp,QA/'selected.json')
    need(sha(QA/'selected.json')==summary['selected_body_sha256'],'SELECTED12_SHA_AFTER_REPLACE')
    own_release();preservation(b,summary['selected_body_sha256']);candidate(b)
    create(evidence/'receipt.json',{'status':'LOCAL_TEST_ONLY_QA12_SELECTED_INSTALL_PENDING','from_sequence':11,'to_sequence':12,'raw_selected11_sha256':sha(evidence/'selected11-RAW-before.json'),'selected12_sha256':sha(QA/'selected.json'),'HTTP_or_GUI_or_child':False})


def verify_installed(b,d):
    summary,payload=package(b,d);frozen,mac,_=candidate(b);preservation(b,summary['selected_body_sha256'])
    store=guard(FRESH/'installed-client');states=[load(store/p) for p in ('state.json','committed.json','ready.json')];state=states[0]
    need(states[0]==states[1]==states[2] and set(state)=={'ReleaseId','PayloadSha256','Sequence','Version','ArtifactSha256','ManifestSha256'} and state['ReleaseId']==RELEASE and state['Sequence']==12 and state['PayloadSha256']==summary['payload_sha256'] and state['ArtifactSha256']==summary['archive_sha256'] and state['ManifestSha256']==summary['manifest_sha256'],'NORMAL_COMMITTED_READY_INSTALL_STATE_EXACT')
    need(re.fullmatch('v-'+summary['payload_sha256']+'-[0-9a-f]{32}',state['Version']) and not (store/'pending.json').exists() and (store/'initialized').read_bytes()==b'\x01','NORMAL_FRESH_INSTALL_COMPLETE')
    version=guard(store/'versions'/state['Version']);need(sha(version/'manifest.json')==summary['manifest_sha256'],'INSTALLED_SIGNED_MANIFEST_EXACT')
    variant=d.select_variant(payload,{'os':'macos','arch':'arm64','role':'client'});expected={r['path']:r['sha256'] for r in variant['files']};installed=version/'tree'
    need(tree(installed)==expected and len(expected)==b['candidate']['counts']['app']+1,'FULL_INSTALLED_APP_PLUS_GENUINE_MARKER_EXACT')
    need(all((installed/r['path']).stat().st_size==r['size'] and stat.S_IMODE((installed/r['path']).stat().st_mode)==r['mode'] for r in variant['files']),'NORMAL_INSTALLED_SIZES_AND_MODES_EXACT')
    app=installed/'DevGameS1.app';need(tree(app)==mac['files'] and sha(installed/'s3-build.json')==mac['marker_sha256'] and sha(app/mac['executable'])==mac['executable_sha256'],'FULL_INSTALLED_CHILD_BYTES_MATCH_CANDIDATE')
    preservation(b,summary['selected_body_sha256']);candidate(b)
    create(HERE/'installed-proof.json',{'status':'NORMAL_UI_INSTALL_FULL_CANDIDATE_CHILD_HASH_VERIFIED','release_id':RELEASE,'sequence':12,'installed_app':str(app),'installed_executable':str(app/mac['executable']),'executable_sha256':mac['executable_sha256'],'marker_sha256':mac['marker_sha256'],'installed_tree_files':len(expected),'committed_ready_equal':True,'signature_public_verified':True,'full_files_modes_no_symlinks':True,'UI_login_required':False,'child_started_or_admission_replayed':False,'ordinary_GUI_carry_ref':b['ordinary_GUI_carry'],'art_or_T3_GO_claimed':False})


def main():
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('--phase',choices=['prepare','promote','verify-installed'],required=True);parser.add_argument('--execute-reviewed',action='store_true');parser.add_argument('--binding',type=Path,required=True);parser.add_argument('--binding-sha256',required=True);a=parser.parse_args()
    need(a.execute_reviewed and a.binding.absolute().parent==HERE and re.fullmatch(r'[0-9a-f]{64}',a.binding_sha256) and sha(a.binding)==a.binding_sha256,'EXPLICIT_REVIEWED_LOCAL_QA12_BINDING')
    b=load(a.binding);need(b['execution_ready'] is True and b['native_art_GO'] is True and b['phase_ready'][a.phase] is True and b['recipe_sha256']==sha(Path(__file__)),'ROOT_ART_CANDIDATE_PHASE_BINDING_PENDING')
    need(b['sequence']==12 and b['from_sequence']==11 and b['release_id']==RELEASE and b['common_url']=='http://127.0.0.1:5280' and b['fresh_data_root']==str(FRESH),'FIXED_LOCAL_TEST_ONLY_QA12_SCOPE')
    need(all(sha(p)==h for p,h in b['input_sha256'].items()),'REVIEWED_PRIMITIVES_AND_CARRY_INPUTS_EXACT')
    os.umask(0o077);os.nice(10);signal.signal(signal.SIGALRM,lambda *_:(_ for _ in ()).throw(TimeoutError('QA12_BOUNDED_PHASE')));signal.alarm(360 if a.phase=='prepare' else 180)
    sys.path.insert(0,str(ROOT/'tools/release-delivery'));import release_delivery as d
    b['_binding']=str(a.binding.absolute())
    if a.phase=='prepare':prepare(b,d,parser)
    elif a.phase=='promote':promote(b,d)
    else:verify_installed(b,d)
    need(all(sha(p)==h for p,h in b['input_sha256'].items()),'SOURCE_CARRY_INPUTS_EXACT_AFTER');signal.alarm(0)
    print(json.dumps({'status':'QA12_'+a.phase.upper().replace('-','_')+'_COMPLETE','child_started':False,'whole_GUI_or_T3_GO':False}))


if __name__=='__main__':
    try:main()
    except Exception as e:print('QA12_REFUSED_'+(str(e) if isinstance(e,ValueError) and re.fullmatch('[A-Z0-9_]+',str(e)) else type(e).__name__),file=sys.stderr);raise SystemExit(1)
