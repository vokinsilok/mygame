#!/usr/bin/env python3
"""Root-only future TEST_ONLY QA4→QA9 exact-byte promotion; not executed by offline preparation."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import signal
import stat
import sys
import time
import uuid

HERE = Path('/Users/vokinsilok/DevGame/work/s3-t3-launcher/qa9-remote-equipment')
QA = Path('/Users/vokinsilok/DevGame-local-s3-qa/releases')
RELEASE = 's3.0.0-dev-qa-macos-r9'


def need(ok, code):
    if not ok: raise ValueError(code)


def sha(path):
    path = Path(path)
    need(not any(q.is_symlink() for q in (path,*path.parents)), 'SYMLINK_REJECTED')
    with path.open('rb') as f: return hashlib.file_digest(f,'sha256').hexdigest()


def create(path, raw):
    fd = os.open(path,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
    with os.fdopen(fd,'wb') as f: f.write(raw);f.flush();os.fsync(f.fileno())


def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--execute-local-qa9',action='store_true');p.add_argument('--packet-manifest-sha256',required=True);a=p.parse_args()
    need(a.execute_local_qa9,'EXPLICIT_ROOT_LOCAL_QA9_FLAG_REQUIRED')
    os.umask(0o077);signal.signal(signal.SIGALRM,lambda *_: (_ for _ in ()).throw(TimeoutError('PROMOTION180')));signal.alarm(180)
    need(len(a.packet_manifest_sha256)==64 and sha(HERE/'manifest-promotion-ready.json')==a.packet_manifest_sha256,'EXPLICIT_REVIEWED_PACKET_SHA')
    m=json.loads((HERE/'manifest-promotion-ready.json').read_text());need(sha(Path(__file__))==m['input_and_deliverable_sha256'][str(Path(__file__).resolve().relative_to(HERE.parents[2]))],'REVIEWED_PROMOTION_SOURCE_SHA')
    need(m.get('execution_ready') is True and m.get('offline_artifacts_ready') is True and m.get('promotion_ready') is True,'QA9_ARTIFACTS_AND_ROOT_FINAL_REVIEW_PENDING')
    need(sha(HERE/'promotion-plan.json')==m['promotion_plan_sha256'],'EXACT_REVIEWED_PLAN')
    plan=json.loads((HERE/'promotion-plan.json').read_text());need(plan['destination_root']==str(QA) and plan['release_id']==RELEASE and plan['sequence']==9 and plan['from_sequence']==4,'FIXED_QA4_TO8_ONLY')
    need(plan['shared_trust_will_change'] is False and plan['mutation_executed'] is False and plan['promotion_ready'] is True and plan['boundary_review_pending'] is False,'OFFLINE_PLAN_ONLY')
    need(plan['issued_at']<=time.time()<plan['expires_at'],'SIGNED_RELEASE_NOT_EXPIRED')
    dest=QA/RELEASE;need(not dest.exists() and not dest.is_symlink(),'IMMUTABLE_QA9_DESTINATION_MUST_BE_ABSENT')
    guards=plan['guard_before_sha256'];created_release=False;created_identity=None
    def absence_guard():
        if created_release:
            info=dest.lstat();need(not dest.is_symlink() and stat.S_ISDIR(info.st_mode) and info.st_uid==os.getuid() and stat.S_IMODE(info.st_mode)==0o700 and (info.st_dev,info.st_ino)==created_identity,'ONLY_OWN_RENAMED_QA9_DIRECTORY')
            need({q.name for q in dest.iterdir()}=={'manifest.json','macos-universal2-client.tar'},'OWN_QA9_EXACT_TWO_RELEASE_FILES')
            for name,h in plan['release_files'].items():
                q=dest/name;info=q.lstat();need(stat.S_ISREG(info.st_mode) and not q.is_symlink() and info.st_uid==os.getuid() and info.st_nlink==1 and stat.S_IMODE(info.st_mode)==0o600 and sha(q)==h,'OWN_QA9_TWO_COPIED_FILES_OWNERSHIP_SHA_EXACT')
        for q in plan['must_remain_absent']:
            if q==str(dest) and created_release:continue
            need(not Path(q).exists() and not Path(q).is_symlink(),'ABSENT_WITNESSES_CHANGED')
    def unchanged():
        need(all(sha(q)==h for q,h in guards.items()),'OLD_QA4_QA5_QA6_QA7_NORMAL29_INSTALL_WITNESSES_UNCHANGED')
        absence_guard()
    unchanged();raw_before=(QA/'selected.json').read_bytes()
    need(hashlib.sha256(raw_before).hexdigest()==guards[str(QA/'selected.json')] and json.loads(raw_before)['sequence']==4,'EXACT_RAW_SELECTED4')
    selected=Path(plan['selected_body_path']);need(selected==HERE/'config/selected-proposal.json' and sha(selected)==plan['selected_body_sha256'],'EXACT_SELECTED8_PROPOSAL')
    raw_selected=selected.read_bytes();need(hashlib.sha256(raw_selected).hexdigest()==plan['selected_body_sha256'],'SELECTED_PROPOSAL_STABLE_BYTES')
    evidence=HERE/'promotion-evidence';evidence.mkdir(mode=0o700)
    raw_copy=evidence/'selected-qa4-before-atomic-replace.json';create(raw_copy,raw_before)
    need(sha(raw_copy)==guards[str(QA/'selected.json')],'CREATE_NEW_PRIVATE_RAW_QA4_COPY_VERIFIED')
    incoming=QA/('.qa9-reviewed-'+uuid.uuid4().hex);incoming.mkdir(mode=0o700)
    incoming_info=incoming.lstat();created_identity=(incoming_info.st_dev,incoming_info.st_ino)
    stage=Path(plan['stage_release']);need(stage==HERE/'release'/RELEASE and set(plan['release_files'])=={'manifest.json','macos-universal2-client.tar'},'FIXED_TWO_IMMUTABLE_RELEASE_FILES')
    for name,h in plan['release_files'].items():
        source=stage/name;need(sha(source)==h,'SIGNED_SOURCE_BYTES_UNCHANGED')
        fd=os.open(incoming/name,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
        with source.open('rb') as src,os.fdopen(fd,'wb') as out: shutil.copyfileobj(src,out,1048576);out.flush();os.fsync(out.fileno())
        need(sha(incoming/name)==h,'COPIED_IMMUTABLE_RELEASE_BYTES_EXACT')
    unchanged();need(not dest.exists() and not dest.is_symlink(),'DESTINATION_STILL_ABSENT');os.rename(incoming,dest)
    created_release=True;unchanged()
    temporary=QA/('selected.json.'+uuid.uuid4().hex+'.pending');create(temporary,raw_selected)
    unchanged();need(sha(raw_copy)==guards[str(QA/'selected.json')],'RAW_QA4_COPY_STILL_EXACT')
    need(sha(temporary)==plan['selected_body_sha256'],'TEMPORARY_SELECTED8_SHA_BEFORE_REPLACE')
    os.replace(temporary,QA/'selected.json')
    need(sha(QA/'selected.json')==plan['selected_body_sha256'],'SELECTED8_SHA_AFTER_REPLACE')
    need(all(sha(q)==h for q,h in guards.items() if q!=str(QA/'selected.json')),'QA4_QA5_QA6_QA7_SHAREDTRUST_NORMAL29_PRESERVED_AFTER')
    absence_guard()
    create(evidence/'receipt.json',json.dumps({'status':'LOCAL_QA9_SELECTED_GUI_PENDING','from_sequence':4,'to_sequence':9,'packet_manifest_sha256':a.packet_manifest_sha256,'raw_selected4_sha256':sha(raw_copy),'selected9_sha256':sha(QA/'selected.json'),'no_HTTP_or_GUI':True},sort_keys=True).encode())
    signal.alarm(0);print('LOCAL_QA9_SELECTED_EXACT_BYTES_RAW_QA4_TRUST_NORMAL29_PRESERVED_GUI_PENDING')


if __name__=='__main__':
    try: main()
    except Exception as e: print('QA9_PROMOTION_REFUSED_'+(str(e) if isinstance(e,ValueError) else type(e).__name__),file=sys.stderr);raise SystemExit(1)
