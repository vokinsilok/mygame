#!/usr/bin/env python3
"""Однократный offline QA8: archive/sign/verify, без publish/selected/trust mutation."""
import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import signal
import stat
import struct
import sys
import time

sys.dont_write_bytecode = True
ROOT = Path('/Users/vokinsilok/DevGame')
HERE = ROOT/'work/s3-t3-launcher/qa8-counter-final'
CANONICAL = ROOT/'work/s3-t3-integration/candidate-32-counter-final/FROZEN_BUILD_HASHES.json'
CANONICAL_SHA = 'ed58519283d87988d19caebf9c20c549aaa69afe8625d359675695dea66faeae'
RELEASE = 's3.0.0-dev-qa-macos-r8'
EXECUTION_READY = False  # Only Root may rebind after same-review and explicit offline authorization.
KEY_ID = 's1-local-dev-01cf683821f6223e'
PUBLIC_SHA = '671177bdd8203ab81b94f128bda2a931995ba7815538417dd08b5d337b690040'


def need(value, code):
    if not value: raise ValueError(code)


def sha(path):
    with path.open('rb') as stream: return hashlib.file_digest(stream, 'sha256').hexdigest()


def save(path, value):
    raw = value if isinstance(value, bytes) else json.dumps(value, ensure_ascii=False, indent=2, allow_nan=False).encode()+b'\n'
    fd = os.open(path, os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'wb') as stream: stream.write(raw);stream.flush();os.fsync(stream.fileno())


def key_metadata(info):
    return (info.st_dev, info.st_ino, info.st_mode, info.st_uid, info.st_nlink, info.st_size, info.st_mtime_ns)


def main():
    p = argparse.ArgumentParser(description=__doc__);p.add_argument('--execute-offline-prep', action='store_true');args = p.parse_args()
    need(args.execute_offline_prep, 'EXPLICIT_OFFLINE_FLAG_REQUIRED')
    need(EXECUTION_READY is True, 'ROOT_REVIEWED_OFFLINE_QA8_PREP_PENDING')
    os.umask(0o077);os.nice(10);start = time.monotonic()
    signal.signal(signal.SIGALRM, lambda *_: (_ for _ in ()).throw(TimeoutError('OFFLINE_360S')));signal.alarm(360)
    need(sha(ROOT/'tools/release-delivery/release_delivery.py') == 'a99e952bc8d7c2b097ce75f4956e3d9bc821e136928f0afdfe0c60d85c453dd1'
         and sha(ROOT/'apps/common-server/package-s1.py') == 'e4713b86d28ec6ea64f0780f9ca4b4f0078d2fbaab91db3c83caee485e792e25'
         and sha(ROOT/'work/s3-t3-launcher/meshy-prep/requirements.json') == '2535ef1ce002548878f694d9d021c80ff94cb9fe6a1a3a800b66b73f41635403', 'SAME_REVIEWED_OFFLINE_PRIMITIVES_AND_DEFAULTS')
    prep = json.loads((ROOT/'work/s3-t3-launcher/meshy-prep/requirements.json').read_text())
    need(sha(CANONICAL) == CANONICAL_SHA, 'EXACT_FROZEN_MAC32_MANIFEST')
    frozen = json.loads(CANONICAL.read_text());mac = frozen['builds']['Mac32'];app = Path(mac['path']);source = app.parent
    need(frozen['profile'] == 's3.0.0-dev' and frozen['ngo'] == 204 and frozen['character_format'] == 6 and frozen['corpse_format'] == 3, 'CANONICAL_PROFILE')
    source_pins = ROOT/'work/s3-t3-integration/candidate-32-counter-final/source-pins.json'
    need(sha(source_pins) == frozen['source_flat_pins_sha256'] == 'da4ba0f519c3b0dc7f3116de858b6f0ab6d0f4c0b38f4993ab2e538f47cce5a1' and len(json.loads(source_pins.read_text())) == 459, 'FROZEN_SOURCE459')
    source_map = json.loads(source_pins.read_text())
    need(all(sha(ROOT/n) == h for n,h in source_map.items()), 'FULL_SOURCE459_EXACT_BEFORE')
    witness = ROOT/'work/s3-t3-integration/candidate-32-counter-final/compile-witness.json'
    need(sha(witness) == '436be6a485fdc0541cb1b424dd25cb4320a6b1b0c9d6e277845ac728090bac33', 'ACTUAL_COMPILE_WITNESS_PIN')
    compiled = json.loads(witness.read_text())
    need(compiled['build_exit_code'] == compiled['windows_build_exit_code'] == compiled['linux_build_exit_code'] == 0 and compiled['sources_unchanged'] is True
         and compiled['source_files'] == 459 and compiled['full_bundle_files'] == 311 and compiled['mac_build'] == 'Mac32'
         and compiled['source_flat_pins_sha256'] == frozen['source_flat_pins_sha256'] and compiled['build_manifest_sha256'] == CANONICAL_SHA, 'COHERENT_COMPILE_BINDING')
    need({str(q.relative_to(app)) for q in app.rglob('*') if q.is_file()} == set(mac['files']), 'EXACT_FROZEN_APP_INVENTORY')
    need(all(sha(app/n) == h for n,h in mac['files'].items()), 'FULL_APP311_EXACT_BEFORE')
    need(mac['full_file_count'] == 311 and app.name == 'DevGameS1.app' and set(q.name for q in source.iterdir()) == {'DevGameS1.app','s3-build.json'}, 'GENUINE_PACKAGE_SOURCE')
    need(sha(source/'s3-build.json') == mac['marker_sha256'] and sha(app/mac['executable']) == mac['executable_sha256'], 'REAL_MARKER_ENTRYPOINT')
    with (app/mac['executable']).open('rb') as stream: header = stream.read(1024)
    magic, count = struct.unpack('>II', header[:8]);need(magic in (0xcafebabe,0xcafebabf) and count == 2, 'UNIVERSAL2_HEADER')
    stride = 20 if magic == 0xcafebabe else 32
    need({struct.unpack('>I',header[8+i*stride:12+i*stride])[0] for i in range(count)} == {0x01000007,0x0100000c}, 'UNIVERSAL2_ARCHES')
    qa = Path(prep['planned']['release_root']);shared = {Path(n): h for n,h in prep['qa_public_before'].items()}
    shared.update({Path(n): h for n,h in prep['normal_preservation'].items()})
    shared[qa/'s3.0.0-dev-qa-macos-r4/macos-universal2-client.tar'] = prep['current_qa']['immutable_artifact_sha256']
    for name,w in prep['normal_install_marker_witness'].items():
        q = Path(name);need(q.exists() == w['exists'] and not q.is_symlink(), 'NORMAL_INSTALL_MARKER_PRESERVED')
        if w['exists']: shared[q] = w['sha256']
    old5 = ROOT/'work/s3-t3-launcher/qa5-s3b/manifest.json'
    need(sha(old5) == '64598c33f261d31bd86cd746d5ec2698f2d83021b378accfd8a891780f9128eb', 'IMMUTABLE_HISTORICAL_QA5_MANIFEST')
    shared[old5] = sha(old5)
    prior = json.loads(old5.read_text())
    shared.update({ROOT/n:h for n,h in prior['input_and_deliverable_sha256'].items() if n.startswith('work/s3-t3-launcher/qa5-s3b/')})
    old6 = ROOT/'work/s3-t3-launcher/qa6-medical-preview/manifest.json'
    need(sha(old6) == '9f1ba4bb36a385eb55f60794cc4cf3e149643415c5e7768949ca595573fe711b', 'IMMUTABLE_HISTORICAL_QA6_MANIFEST')
    old7 = ROOT/'work/s3-t3-launcher/qa7-display-r2/manifest.json'
    need(sha(old7) == 'fc513ce895a18fd7a3948b1a0721b6a4faf617aef9f9d4f0ebbe7360286c3cac', 'IMMUTABLE_HISTORICAL_QA7_MANIFEST')
    for packet in (old5.parent, old6.parent, old7.parent):
        sealed = json.loads((packet/'manifest.json').read_text())
        expected = {ROOT/n:h for n,h in sealed['input_and_deliverable_sha256'].items() if n.startswith(str(packet.relative_to(ROOT))+'/')}
        expected[packet/'manifest.json'] = sha(packet/'manifest.json')
        need(set(expected) == {q for q in packet.rglob('*') if q.is_file()}, 'WHOLE_SEALED_QA5_QA6_QA7_INVENTORY')
        shared.update(expected)
    need(all(sha(q) == h for q,h in shared.items()), 'QA4_NORMAL29_WHOLE_QA5_QA6_QA7_EXACT_BEFORE')
    staging = HERE/'staging';staging.mkdir(mode=0o700)
    selected_raw = (qa/'selected.json').read_bytes();need(hashlib.sha256(selected_raw).hexdigest() == shared[qa/'selected.json'], 'EXACT_RAW_SELECTED4')
    save(staging/'selected-qa4-before-offline.json', selected_raw)
    need(json.loads((qa/'selected.json').read_text())['sequence'] == 4 and not (qa/RELEASE).exists(), 'CURRENT_QA4_NEW_QA8_ABSENT')
    trust = json.loads((qa/'dev-trust.json').read_text());need(trust['channel'] == 'TEST_ONLY' and trust['minimum_sequence'] == 4 and set(trust['keys']) == {KEY_ID}, 'EXISTING_TEST_ONLY_TRUST')
    signer = Path(prep['planned']['private_signer_path_metadata_only']);signer_stat = signer.lstat()
    need(not any(q.is_symlink() for q in (signer,*signer.parents)) and stat.S_ISREG(signer_stat.st_mode) and stat.S_IMODE(signer_stat.st_mode) == 0o600 and signer_stat.st_uid == os.getuid() and signer_stat.st_nlink == 1, 'EXISTING_READONLY_SIGNER_METADATA')
    from cryptography.hazmat.primitives import serialization
    import cryptography
    key = serialization.load_pem_private_key(signer.read_bytes(), password=None)
    public = key.public_key().public_bytes(serialization.Encoding.PEM, serialization.PublicFormat.SubjectPublicKeyInfo)
    derived = 's1-local-dev-'+hashlib.sha256(key.public_key().public_bytes(serialization.Encoding.DER,serialization.PublicFormat.SubjectPublicKeyInfo)).hexdigest()[:16]
    need(key.key_size == 3072 and derived == KEY_ID and hashlib.sha256(public).hexdigest() == PUBLIC_SHA and public.decode() == trust['keys'][KEY_ID], 'EXISTING_SIGNER_PUBLIC_MATCH')
    sys.path.insert(0, str(ROOT/'tools/release-delivery'));import release_delivery as d
    spec = importlib.util.spec_from_file_location('qa8_s3_build_contract', ROOT/'apps/common-server/package-s1.py')
    contract = importlib.util.module_from_spec(spec);spec.loader.exec_module(contract)
    contract.verify_s3_build(source, 'DevGameS1.app/Contents/MacOS/DevGameS3', 'macos', p)
    release = HERE/'release'/RELEASE;release.mkdir(parents=True, mode=0o700)
    config = HERE/'config';config.mkdir(mode=0o700)
    fresh = HERE/'fresh-launcher-data';need(not fresh.exists() and not fresh.is_symlink(), 'FRESH_LAUNCHER_DATA_ABSENT')
    inventory = sorted('DevGameS1.app/'+n for n in mac['files'])+['s3-build.json']
    archive = release/'macos-universal2-client.tar'
    variant = d.package_variant(source, inventory, {'os':'macos','arch':'universal2','role':'client'}, 'DevGameS1.app/Contents/MacOS/DevGameS3', archive)
    expected_files = {'DevGameS1.app/'+n: h for n,h in mac['files'].items()};expected_files['s3-build.json'] = mac['marker_sha256']
    need({row['path']:row['sha256'] for row in variant['files']} == expected_files and len(variant['files']) == 312, 'ALL_FROZEN_MAC311_PLUS_MARKER_IN_ARCHIVE')
    file_digest = hashlib.sha256(d.canonical(variant['files'])).hexdigest();now = int(time.time());expires = now+7*86400
    compat = {'protocol':'s1-v1','profile_id':'s3','profile_revision':'s3.0.0-dev','profile_sha256':hashlib.sha256(b's3.0.0-dev').hexdigest(),'content_sha256':file_digest}
    lock = ROOT/'apps/unity/DevGame/Packages/packages-lock.json'
    payload = {'release_id':RELEASE,'sequence':8,'issued_at':now,'expires_at':expires,'channel':'TEST_ONLY','compatibility':compat,
               'provenance':{'source_sha256':file_digest,'deps_sha256':sha(lock),'evidence_sha256':CANONICAL_SHA},'variants':[variant]}
    signed = d.sign(payload, KEY_ID, key);save(release/'manifest.json', signed)
    verified = d.verify_manifest(signed, {KEY_ID:public}, now=now, minimum_sequence=8, expected={'release_id':RELEASE,'compatibility':compat,'variant_target':{'os':'macos','arch':'arm64','role':'client'}}, revoked=frozenset(trust['revoked']))
    need(verified == payload and d.select_variant(verified, {'os':'macos','arch':'arm64','role':'client'}) == variant, 'PUBLIC_SIGNATURE_PAYLOAD_VARIANT_VERIFIED')
    need(d.verify_manifest(signed, {KEY_ID:public}, now=now, minimum_sequence=4, expected={'release_id':RELEASE,'compatibility':compat,'variant_target':{'os':'macos','arch':'arm64','role':'client'}}, revoked=frozenset(trust['revoked'])) == payload, 'SEQUENCE4_TO8_MONOTONIC_SKIP_PUBLIC_VERIFY')
    d.verify_artifact(archive, variant, time.monotonic()+120)
    descriptor = {'release_id':RELEASE,'sequence':8,'payload_sha256':hashlib.sha256(d.canonical(payload)).hexdigest(),'compatibility':compat}
    fresh_trust = {'channel':'TEST_ONLY','keys':{KEY_ID:public.decode()},'revoked':trust['revoked'],'trust_until':expires,'minimum_sequence':8}
    save(config/'selected-proposal.json', d.canonical(descriptor));save(config/'dev-trust.json', d.canonical(fresh_trust));save(HERE/'payload.json', d.canonical(payload))
    save(config/'launcher-environment.json', {'DEVGAME_COMMON_URL':'http://127.0.0.1:5280','DEVGAME_RELEASE_TRUST':str(config/'dev-trust.json'),'DEVGAME_LAUNCHER_DATA_ROOT':str(fresh),'DOTNET_ROOT':'/Users/vokinsilok/.dotnet'})
    need(all(sha(q) == h for q,h in shared.items()) and sha(CANONICAL) == CANONICAL_SHA and key_metadata(signer.lstat()) == key_metadata(signer_stat), 'QA4_NORMAL29_WHOLE_QA5_QA6_QA7_FROZEN_SIGNER_EXACT_AFTER')
    need(all(sha(ROOT/n) == h for n,h in source_map.items()) and sha(source_pins) == frozen['source_flat_pins_sha256'] and sha(witness) == '436be6a485fdc0541cb1b424dd25cb4320a6b1b0c9d6e277845ac728090bac33', 'FULL_SOURCE459_EXACT_AFTER')
    need({str(q.relative_to(app)) for q in app.rglob('*') if q.is_file()} == set(mac['files']) and all(sha(app/n) == h for n,h in mac['files'].items()) and sha(source/'s3-build.json') == mac['marker_sha256'], 'FULL_APP311_PLUS_REAL_MARKER_EXACT_AFTER')
    need(not (qa/RELEASE).exists() and not (qa/'s3.0.0-dev-qa-macos-r5').exists() and not (qa/'s3.0.0-dev-qa-macos-r6').exists() and not (qa/'s3.0.0-dev-qa-macos-r7').exists() and not fresh.exists(), 'NOT_PUBLISHED_NOT_INSTALLED')
    elapsed = time.monotonic()-start;need(elapsed < 360, 'TOTAL_OFFLINE_DEADLINE')
    save(HERE/'offline-summary.json', {'status':'OFFLINE_QA8_ARCHIVE_SIGNED_PUBLIC_VERIFIED_NOT_PUBLISHED','release_id':RELEASE,'sequence':8,'channel':'TEST_ONLY','files':312,
        'canonical_manifest_sha256':CANONICAL_SHA,'source459_sha256':frozen['source_flat_pins_sha256'],'compile_witness_sha256':sha(witness),'entrypoint_sha256':mac['executable_sha256'],'marker_sha256':mac['marker_sha256'],
        'manifest_sha256':sha(release/'manifest.json'),'payload_sha256':descriptor['payload_sha256'],'archive_sha256':variant['artifact']['sha256'],'archive_size':variant['artifact']['size'],
        'key_id':KEY_ID,'public_pem_sha256':PUBLIC_SHA,'signature_public_verified':True,'artifact_tar_inventory_verified':True,'QA4_normal29_QA5_QA6_QA7_installmarkers_preserved':True,'full_source459_before_after_exact':True,'full_app311_marker_before_after_exact':True,'sequence4_to8_supported_public_verified':True,'signer_readonly_metadata_unchanged':True,
        'private_key_material_written_or_printed':False,'shared_release_selected_trust_mutated':False,'HTTP_SQL_apps_GUI_services_called':False,'GUI_install_admission_pending':True,'fresh_data_root':str(fresh),
        'issued_at':now,'expires_at':expires,'elapsed_monotonic':elapsed,'python':sys.version.split()[0],'cryptography':cryptography.__version__,
        'preserved_public_inputs_sha256':{str(q):h for q,h in shared.items()}})
    signal.alarm(0)
    print(json.dumps({'status':'OFFLINE_QA8_READY_NOT_PUBLISHED','files':312,'archive_sha256':variant['artifact']['sha256'],'manifest_sha256':sha(release/'manifest.json'),'elapsed_seconds':round(elapsed,3)}))


if __name__ == '__main__':
    try: main()
    except Exception as error:
        print('OFFLINE_QA8_FAILED_'+type(error).__name__, file=sys.stderr)
        raise SystemExit(1)
