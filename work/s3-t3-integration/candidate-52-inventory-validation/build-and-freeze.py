#!/usr/bin/env python3
"""Три согласованные S3 сборки после ускорения проверки инвентаря и возврата короткого бюджета очереди с проверкой всех входов."""
import hashlib
import os
import socket
import json
from pathlib import Path
import plistlib
import struct
import subprocess
import time

ROOT = Path(__file__).resolve().parents[3]
OUT = Path(__file__).resolve().parent
UNITY = Path('/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app/Contents/MacOS/Unity')
PROJECT = ROOT/'apps/unity/DevGame'
def sha(path):
    h = hashlib.sha256()
    with path.open('rb') as f:
        for b in iter(lambda:f.read(1048576),b''):h.update(b)
    return h.hexdigest()
def write(name,data):
    with (OUT/name).open('x') as f:json.dump(data,f,ensure_ascii=False,indent=2);f.write('\n')
def inventory(path):
    assert not any(p.is_symlink() for p in path.rglob('*')), 'BUNDLE_SYMLINK'
    return {str(p.relative_to(path)):sha(p) for p in sorted(path.rglob('*')) if p.is_file()}
dependency_pins={str(p.relative_to(ROOT)):sha(p) for p in (PROJECT/'Packages/manifest.json',PROJECT/'Packages/packages-lock.json')}
write('offline-dependency-pins-before.json',dependency_pins)
pins = json.loads((OUT/'source-pins.json').read_text())
applied = json.loads((OUT/'applied.json').read_text())
assert len(pins) == applied['source_files']
assert applied['status'] == 'WORKING_SET_INVENTORY_VALIDATION_AND_LANE_ROLLBACK_REVIEWED_APPLIED'
assert sha(ROOT/'work/s3-t3-load/inventory-validation-hotpath-staged/manifest-review-v1.json') == applied['promotion_sha256']
assert applied['independent_source_review_accepted'] is True
def verify():
    assert all(sha(ROOT/p)==h for p,h in dependency_pins.items()), 'PACKAGE_MANIFEST_OR_LOCK_DRIFT'
    drift = [p for p,h in pins.items() if not (ROOT/p).is_file() or sha(ROOT/p) != h]
    assert not drift, 'SOURCE_DRIFT '+repr(drift)
verify()
processes = subprocess.run(['ps','-axo','comm'],check=True,capture_output=True,text=True).stdout.splitlines()
assert not any(p.endswith('/Unity.app/Contents/MacOS/Unity') or p.endswith('/MacOS/DevGameS3') for p in processes), 'OTHER_UNITY_OR_NATIVE'
frozen = OUT/'FrozenBuilds';frozen.mkdir()
logs = OUT/'logs';logs.mkdir()
write('offline-network-mode.json',{'purpose':'CHILD_ONLY_FAST_NETWORK_REFUSAL_CACHED_DEPENDENCY_BUILD','registry_url_unchanged':True,'dependency_versions_unchanged':True,'global_network_or_proxy_settings_changed':False,'scope':'only owned Unity build child and its PackageManager','proxy_endpoint':'http://127.0.0.1:9','no_proxy':'127.0.0.1,localhost,::1'})
stages = []
builds = {}
targets = [
 ('Mac52','osxuniversal','BuildMacClient','macOS','DevGameS1.app','Contents/MacOS/DevGameS3','StandaloneOSX','client'),
 ('Windows30','win64','BuildWindowsClient','windows','','DevGameS1.exe','StandaloneWindows64','client'),
 ('LinuxARM64r37','Linux64','BuildLinuxArm64Server','linux-arm64','','DevGameS1Server','StandaloneLinux64','server')]
for key,target,method,folder,app,entry,marker_target,role in targets:
    verify();log=logs/(key+'-Editor.log');assert not log.exists()
    args=[str(UNITY),'-batchmode','-nographics','-quit','-job-worker-count','2','-projectPath',str(PROJECT),'-buildTarget',target]
    if role=='server':args += ['-standaloneBuildSubtarget','Server']
    args += ['-executeMethod','DevGame.S1.Editor.S3Builder.'+method,'-logFile',str(log)]
    began=time.monotonic()
    probe=socket.socket();probe.settimeout(1)
    try:
        assert probe.connect_ex(('127.0.0.1',9))==61, 'EXPECTED_LOCAL_CONNECTION_REFUSED'
    finally:probe.close()
    build_env=os.environ.copy()
    for build_env_key in ('HTTP_PROXY','HTTPS_PROXY','http_proxy','https_proxy'):build_env[build_env_key]='http://127.0.0.1:9'
    for build_env_key in ('NO_PROXY','no_proxy'):build_env[build_env_key]='127.0.0.1,localhost,::1'
    result=subprocess.run(args,timeout=900,capture_output=True,text=True,env=build_env)
    verify()
    summary={'build':key,'exit_code':result.returncode,'elapsed_seconds':time.monotonic()-began,'source_files':len(pins),'source_unchanged':True,'source_drift_paths':[],'log_sha256':sha(log)}
    write('build-'+key+'.json',summary);stages.append(summary)
    print(json.dumps(summary),flush=True)
    assert result.returncode==0, 'BUILD_FAILED '+key
    src=PROJECT/'Builds/S1'/folder
    marker_path=src/'s3-build.json';marker=json.loads(marker_path.read_text())
    exe=src/app/entry if app else src/entry
    assert marker['profile_revision']=='s3.0.0-dev' and marker['network_protocol']==204 and marker['target']==marker_target and marker['role']==role and marker['entrypoint_sha256']==sha(exe)
    source_inv=inventory(src/app if app else src)
    dest=frozen/key
    if app:
        dest.mkdir();subprocess.run(['/bin/cp','-cR',str(src/app),str(dest/app)],check=True)
        subprocess.run(['/bin/cp','-c',str(marker_path),str(dest/'s3-build.json')],check=True)
        bundle=dest/app
    else:
        subprocess.run(['/bin/cp','-cR',str(src),str(dest)],check=True);bundle=dest
    files=inventory(bundle);assert files==source_inv
    assert sha(dest/'s3-build.json')==sha(marker_path)
    row={'path':str(bundle),'files':files,'executable':entry,'executable_sha256':sha(bundle/entry),'marker_sha256':sha(dest/'s3-build.json'),'marker':marker,'full_file_count':len(files)}
    if key=='Mac52':
        with (bundle/'Contents/Info.plist').open('rb') as f:info=plistlib.load(f)
        assert info['CFBundleIdentifier']=='com.devgame.s3' and info['CFBundleShortVersionString']=='3.0.0'
        header=(bundle/entry).read_bytes()[:4096];assert header[:4]==bytes.fromhex('cafebabe')
        count=struct.unpack_from('>I',header,4)[0];cpus=[struct.unpack_from('>I',header,8+i*20)[0] for i in range(count)]
        assert set(cpus)=={0x01000007,0x0100000c};row['architectures']=['x86_64','arm64']
    if role=='server':
        header=(bundle/entry).read_bytes()[:20];assert header[:4]==b'\x7fELF' and header[18:20]==bytes([183,0])
        row['game_assembly']='GameAssembly.so';row['game_assembly_sha256']=sha(bundle/'GameAssembly.so')
    builds[key]=row
    print(json.dumps({'frozen':key,'files':len(files),'marker_exact':True}),flush=True)
verify()
write('source-after-build.json',pins)
write('offline-dependency-pins-after.json',dependency_pins)
write('build-sequence-complete.json',{'status':'ALL_THREE_BUILDS_EXIT0_SOURCES_EXACT','stages':stages,'source_pins_sha256':sha(OUT/'source-pins.json'),'driver_sha256':sha(Path(__file__))})
write('FROZEN_BUILD_HASHES.json',{'profile':'s3.0.0-dev','ngo':204,'character_format':6,'corpse_format':3,'source_flat_pins_sha256':sha(OUT/'source-pins.json'),'builds':builds})
write('compile-witness.json',{'build_exit_code':0,'source_files':len(pins),'sources_unchanged':True,'full_bundle_files':len(builds['Mac52']['files']),'mac_build':'Mac52','windows_build_exit_code':0,'linux_build_exit_code':0,'server_build':'LinuxARM64r37','source_flat_pins_sha256':sha(OUT/'source-pins.json'),'build_manifest_sha256':sha(OUT/'FROZEN_BUILD_HASHES.json'),'universal2':True,'native_runtime_verified':False,'windows_runtime_owner_excluded':True})
print(json.dumps({'complete':True,'source_sha256':sha(OUT/'source-pins.json'),'build_manifest_sha256':sha(OUT/'FROZEN_BUILD_HASHES.json'),'compile_witness_sha256':sha(OUT/'compile-witness.json')}),flush=True)
