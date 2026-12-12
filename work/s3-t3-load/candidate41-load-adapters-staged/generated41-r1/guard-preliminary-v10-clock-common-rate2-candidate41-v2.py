#!/usr/bin/env python3
"""Read-only artifact gate. Prints client path, or world-log path with --runtime. Never starts services."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import stat
import sys
import uuid

ROOT = Path('/Users/vokinsilok/DevGame')
PHASES = {'t3-load-meshy-smoke1', 't3-load-meshy-r1', 't3-soak-meshy-r1'}
PINS = {'tools/s3/load-clients.py': 'f6a03daa52da51a26531c1fab09a60049712e22595b94424c83888c6f1f9c15c', 'tools/s3/isolated-world.py': '308902ce4496fd36ff955df24ac73fc33551a5ed6a2a7f6a8110eb26f3a959c3', 'tools/s3/run-isolated.py': 'e1842fac5c35bab34439642e16c885adedc6d6b6137fa74ad0cfa37b76508b8b', 'tools/s3/load-metrics.py': '8183b81d9d292894eeead9702c1dbc00eca2c15e1c556119580b3c2701ed8271', 'apps/unity/DevGame/Assets/DevGame/S1/Server/S2RuntimeMetricsServer.cs': '56c6f82271b15398b01c910cb43abcdad3de12b94d3a98929c59b6c96f48ae5d', 'work/s3-t3-navigation/scene-colliders-south.json': 'ee664241e5bd225bbfcf7e3c01de3409dbcb2356f428758326d428371f7feed9', 'work/s3-t3-load/load-sites-s3b-r4.json': '674c4bd6b3919e27e9314c17e84c5f21f5bb1bd3e4a1ea021d694da18f9230d9', 'work/s3-t3-load/load-clients-activity-storage-v2.py': '7498d5732f7b81b19aae1e8c9c9787d58e6e2b460b5f2e97ee52f9495cb2ca68', 'apps/unity/DevGame/Assets/DevGame/S3/Verification/S3GameplayProbe.cs': '27c87a74760f29606ff5e329632bf0bdc6e3d967fd9e5027b870a7602d2914a2', 'work/s3-t3-load/storage-headwake-v3-staged/load-clients-storage-headwake-v3.py': '77dbf10da374cc8503fa17ab51949e920c338fe72f0327281484c6069223e178', 'work/s3-t3-load/storage-wait-refresh-v4-staged/load-clients-storage-wait-refresh-v4.py': '4bb4991a2158da614ee38d0eafb541f8ee01b66910e78aeddddab0104735ddbc', 'work/s3-t3-metrics-prep/dockerstats-observer-candidate39.py': '992692960f5debef713f1311cfee5351b5266bfb68327a427d41a6d2a17c360b', 'work/s3-t3-load/storage-cleanup-parking-v5-staged/load-clients-storage-cleanup-parking-v5.py': '096ee91abfeca6ab19f229602f13e405a0f52b815bf65bdc533fe69683d007a0', 'work/s3-t3-load/storage-resource-audit-v6-staged/load-clients-storage-resource-audit-v6.py': 'ccd0e12bca7b4d9407fc460855d2c47cfafbc7a1eb9026ce402a3dbba432f82b', 'work/s3-t3-load/storage-busy-retry-v7-staged/load-clients-storage-busy-retry-v7.py': '9a825c5e3f97607685ea00ec0f00d1fdc163cb29613490c05700ce9e984f7276', 'work/s3-t3-load/material-final-load-staged/load-material-r4-v8-start-heartbeat-candidate39.py': 'efb0e72fa4fe3f25a029e0d3e1542c4f35507529d41a5b4fc3976f9a840a0c25', 'work/s3-t3-load/storage-start-heartbeat-v8-staged/load-clients-storage-start-heartbeat-v8.py': 'db3277362a33aeda9d47b677e9f747cab7c5c3695a30282e59fc7863b3ee0ea0', 'work/s3-t3-load/worker-bounded-v9-staged/gameplay-probe-workers1.py': 'd1fc259cd91ee6b20e2c7c8556e9051e27010595c408d0c0353062e3553b4c6f', 'work/s3-t3-load/worker-bounded-v9-staged/run-isolated-workers2.py': '515511f88042dc32f18a5e96f870254907a96455b9908d4e2f9b12c8fb5a55fb', 'work/s3-t3-load/worker-bounded-v9-staged/load-clients-workers-v9.py': 'd481b8d3026ec51f724f45da503b98c44026d8d0ecc375d3a1eb3d902ba9cb73', 'work/s3-t3-load/worker-bounded-v9-root-adapters-staged/load-material-r4-v9-worker-bounded-candidate39.py': '1d5819c2139afeebf7532d6755a63aa087b280ad67f990b79cd71627d444d4e7', 'work/s3-t3-load/worker-bounded-v9-root-adapters-staged/Root-preflight-current39-workers2-live-pid.py': 'df496503e7f8169f81eaa8816ef0d62db99defdca259c7f40901700a3e80d839', 'work/s3-t3-load/worker-bounded-v9-root-adapters-staged/Root-worker-bounded9-awake-phase.py': '32a888f3a94099b0c4c5601c32f00488feda32b8bcef1c766b01729deb54830b', 'work/s3-t3-load/candidate40-load-adapters-staged/generated40-r1/Root-preflight-current40-workers2-live-pid.py': '9e56bc0d3ed42b8814cedade266b2252c8b3c11ae2db2093c59cedd3620c85bf', 'work/s3-t3-load/candidate40-load-adapters-staged/generated40-r1/Root-worker-bounded9-candidate40-awake-phase.py': 'e6177105c1bb44362394b7f77aefd04b32889275615b682802febe3e541e6402', 'work/s3-t3-load/candidate40-load-adapters-staged/generated40-r1/dockerstats-observer-candidate40.py': '70b4e6d36876391ded2e832174605bd05939665587866fa1f47b55552d9933ae', 'work/s3-t3-load/candidate40-load-adapters-staged/generated40-r1/Root-bound-host-resource-candidate40-v2-interrupt.py': '462d409ddb045cecea55a4067fdf2c580d5ebcd5e83712ff526eb0614a8bd06b', 'work/s3-t3-load/candidate40-load-adapters-staged/generated40-r1/observe-thread-cpu-candidate40.py': 'cd2debb15f0d707047dc10509ace027ab7d2b311e2f9c17f98a71d95ae87198a', 'work/s3-t3-load/candidate40-load-adapters-staged/generated40-r1/load-material-r4-v9-worker-bounded-candidate40.py': '0c911737e25529477342c54622167d97c4c6d8a0bfc21c19dc0b3604c0422d94', 'work/s3-t3-integration/candidate-40-arrival-restore/source-pins.json': 'a51506b226db5f6546ef7837297974b7626331042ce0315634704621bf84dd1f', 'work/s3-t3-integration/candidate-40-arrival-restore/FROZEN_BUILD_HASHES.json': '522c500813a9bc5808e5bfe5336e1d1a33a31c54415dbc38667d18542168cfd0', 'work/s3-t3-integration/candidate-40-arrival-restore/compile-witness.json': 'a69aff470b81db39c6fc9d09a9747d1e6b42850e19e840fc8aea2ef20f05ab1e', 'apps/unity/DevGame/Assets/DevGame/S1/Server/S3WorldServer.cs': '519ba61b7092045e15e503248aff866c53c6f0d76b7d1387fe46365f8450bb17', 'apps/common-server/Program.cs': '772e5d75ec1561dafe017f7c54be9905114de956ba2a872f919b0386b3781643', 'apps/common-server/CommonRequestRateLimits.cs': '32a4dfbd36516737ead26438debd4be79b5a636784760c1b0e198a45d6cc77ce', 'apps/common-server/S1ReleaseEndpoints.cs': '97dcd640b03c4d781a749101ad62181e8ad77ab1129e3dd74447ef413704d783', 'apps/common-server/CommonServer.csproj': 'bed601734706a0a20498cfbf708d21209165ecf88c6e320fa6629b8c93e7b2fa', 'apps/common-server/schema.sql': '446dde69f1b4bffb22401f31cc60aa75b391aa7625230e6c9890c88c317ca4b9', 'apps/common-server/packages.lock.json': 'ef0b1094a4ffbf71f97742bf7e8ffc6a232e1a11aefd31161fb469345ed67d86', 'apps/common-server/bin/Release/net10.0/CommonServer.staticwebassets.endpoints.json': 'eb6525c892afda953a2560f151f9c5e5bc6e79ef6741d886488ac450262c91e3', 'work/s3-t3-common-rate-staged/Root-common-build-r2/FrozenBundle/CommonServer.staticwebassets.endpoints.json': 'eb6525c892afda953a2560f151f9c5e5bc6e79ef6741d886488ac450262c91e3', 'apps/common-server/bin/Release/net10.0/CommonServer.deps.json': '8e401c8feeb665aa8018bb5dc8450f53f50ba8bab52e5047d9f55f8705564d40', 'work/s3-t3-common-rate-staged/Root-common-build-r2/FrozenBundle/CommonServer.deps.json': '8e401c8feeb665aa8018bb5dc8450f53f50ba8bab52e5047d9f55f8705564d40', 'apps/common-server/bin/Release/net10.0/schema.sql': '446dde69f1b4bffb22401f31cc60aa75b391aa7625230e6c9890c88c317ca4b9', 'work/s3-t3-common-rate-staged/Root-common-build-r2/FrozenBundle/schema.sql': '446dde69f1b4bffb22401f31cc60aa75b391aa7625230e6c9890c88c317ca4b9', 'apps/common-server/bin/Release/net10.0/Npgsql.dll': 'e2bcafe1660fe4543fe9dfcabed972ec8d32259e5ea8009462ce1de23c7034c2', 'work/s3-t3-common-rate-staged/Root-common-build-r2/FrozenBundle/Npgsql.dll': 'e2bcafe1660fe4543fe9dfcabed972ec8d32259e5ea8009462ce1de23c7034c2', 'apps/common-server/bin/Release/net10.0/CommonServer': 'e4ae5d733f8819013329900e2d76ccec83c8628c59a4caf9c4c4df0a9f351cb8', 'work/s3-t3-common-rate-staged/Root-common-build-r2/FrozenBundle/CommonServer': 'e4ae5d733f8819013329900e2d76ccec83c8628c59a4caf9c4c4df0a9f351cb8', 'apps/common-server/bin/Release/net10.0/CommonServer.pdb': '291ae788346be2f7b356f74f8d6fce377e906badb107bd19220d58f82976fb82', 'work/s3-t3-common-rate-staged/Root-common-build-r2/FrozenBundle/CommonServer.pdb': '291ae788346be2f7b356f74f8d6fce377e906badb107bd19220d58f82976fb82', 'apps/common-server/bin/Release/net10.0/CommonServer.runtimeconfig.json': 'f71b4c67b5233a19be9131b5fe4b45fe7829997cf2b42e762d6baa037da93863', 'work/s3-t3-common-rate-staged/Root-common-build-r2/FrozenBundle/CommonServer.runtimeconfig.json': 'f71b4c67b5233a19be9131b5fe4b45fe7829997cf2b42e762d6baa037da93863', 'apps/common-server/bin/Release/net10.0/global.json': '9b9825e14735c9623a531d5235f714c1011e9ca1d87578a0879e534a12e8facf', 'work/s3-t3-common-rate-staged/Root-common-build-r2/FrozenBundle/global.json': '9b9825e14735c9623a531d5235f714c1011e9ca1d87578a0879e534a12e8facf', 'apps/common-server/bin/Release/net10.0/CommonServer.dll': '45592a1cd3b35238fcfb430f6fe5607a56c7980b127d4405596e14ebb3381e76', 'work/s3-t3-common-rate-staged/Root-common-build-r2/FrozenBundle/CommonServer.dll': '45592a1cd3b35238fcfb430f6fe5607a56c7980b127d4405596e14ebb3381e76', 'work/s3-t3-common-rate-staged/Root-common-build-r2/FROZEN_COMMON_HASHES.json': '236ee90eecb56e6131146da70ad7b103f2c0f117ea3a50de300fad9eca0c4014', 'work/s3-t3-common-rate-staged/Root-common-build-r2/source-pins.json': '649c8aa07cdee416650f463d2dbdd7ce3fc19e369c39f621eb6a3332c3ff80d9', 'work/s3-t3-load/common-rate2-retake-staged/Root-live-common-rate2-proof.py': 'a98fc663620ca7d8c370533ceb9c64ce9374c819cf4c13c84e0c125a25cba192', 'work/s3-t3-load/common-rate2-retake-staged/load-material-r4-v9-common-rate2-candidate40.py': '3d09396aea5bf9153026eb74a8452f2b715c90ad90d67707cf2ea7f145f662ef', 'work/s3-t3-load/common-rate2-retake-staged/Root-common-rate2-candidate40-awake-phase.py': 'fd6d57c512f7c077b1d384afaf1f60521ce381788536bf6d8b18f41898f8059c', 'work/s3-t3-load/capture-clock-v10-staged/load-clients-capture-clock-v10.py': '017c524be71d50f038144868e1480bb0e5f2557cf7986dc0514ab7f70a8880db', 'work/s3-t3-load/capture-clock-v10-staged/manifest.json': '4ffc63b29131c0dae256e615a0bd289a56f6bdcf0adbb96af04cb266adfee5aa', 'work/s3-t3-load/capture-clock-v10-staged/offline-result-r1.json': '891e95773af60dd40d1e7d5eff29af5e454d587cec59597764c6eaa81371169b', 'work/s3-t3-load/capture-clock-v10-staged/offline-capture-clock-regression.py': 'bc6aa13c09a0282aeaea68b73dd750e83714f9ef587462fd76f6e8cb08934104', 'work/s3-t3-load/capture-clock-v10-retake-staged/load-material-r4-v10-clock-common-rate2-candidate40.py': '478f658b2ac7b3206b0ead11b3a30903136c9fd67b1a6d2efab13fd5cbf7f14f', 'work/s3-t3-load/candidate41-load-adapters-staged/generated41-r1/Root-preflight-current41-workers2-live-pid.py': 'caaa3300fb777f4bc744bf6789039db8bb4d05bc6450ac18d45656d75f71d2e8', 'work/s3-t3-load/candidate41-load-adapters-staged/generated41-r1/dockerstats-observer-candidate41.py': '1f2073723eeede8c8cb7854b87c0278759f46c0ca50353c4410e7d69cf4dd4fb', 'work/s3-t3-load/candidate41-load-adapters-staged/generated41-r1/Root-bound-host-resource-candidate41-v2-interrupt.py': 'f307491f8c482dbb758bf464409c71701a783b248eb54a4c053b2addee7d4c5f', 'work/s3-t3-load/candidate41-load-adapters-staged/generated41-r1/observe-thread-cpu-candidate41.py': '7202b8109a1ec8f878202498057c117f11093106d0519f89338345f1bb1815f2', 'work/s3-t3-load/candidate41-load-adapters-staged/generated41-r1/Root-live-common-rate2-candidate41-proof.py': 'dd3e4d3467bfa72840a7fece99f02ef14bfab1ca2674362e31ec84c046def21c', 'work/s3-t3-load/candidate41-load-adapters-staged/generated41-r1/load-material-r4-v10-clock-common-rate2-candidate41.py': '20e280ca44d57121bc0ce83c2a046e805608bead7f4d7dc818eddb4ec9408f13', 'work/s3-t3-load/candidate41-load-adapters-staged/generated41-r1/run_atomic_awake_phase_candidate41.py': '265edb7548e4e477cefaf0b0006af055a8d743fdf35ace18efe431472535d09e', 'work/s3-t3-integration/candidate-41-diagnostic-approach/source-pins.json': 'b60d97ff8e8a5105bbc2cf2a2edb4c4eef5eb4fa3a138f78db16c0fd5b5c53c6', 'work/s3-t3-integration/candidate-41-diagnostic-approach/FROZEN_BUILD_HASHES.json': '013601ba3588be8d19f6e80c3a01c5872b1dc9c1a9789826d0d74d936489f499', 'work/s3-t3-integration/candidate-41-diagnostic-approach/compile-witness.json': 'f538f11b09de5b6adfb277c4af083c3999ec1eb1c9ccedd16782a98f36af5301', 'work/s3-t3-load/proportional-approach-staged/manifest-v2.json': '24aec7fae6081037aaab6dd2f53270a6c0c2f5e9be5733cb37f0caf337511bf7'}

EXPECTED_REFS = {'source_manifest': {'path': '/Users/vokinsilok/DevGame/work/s3-t3-integration/candidate-41-diagnostic-approach/source-pins.json', 'sha256': 'b60d97ff8e8a5105bbc2cf2a2edb4c4eef5eb4fa3a138f78db16c0fd5b5c53c6'}, 'client_manifest': {'path': '/Users/vokinsilok/DevGame/work/s3-t3-integration/candidate-41-diagnostic-approach/FROZEN_BUILD_HASHES.json', 'sha256': '013601ba3588be8d19f6e80c3a01c5872b1dc9c1a9789826d0d74d936489f499'}, 'server_manifest': {'path': '/Users/vokinsilok/DevGame/work/s3-t3-integration/candidate-41-diagnostic-approach/FROZEN_BUILD_HASHES.json', 'sha256': '013601ba3588be8d19f6e80c3a01c5872b1dc9c1a9789826d0d74d936489f499'}, 'compile_witness': {'path': '/Users/vokinsilok/DevGame/work/s3-t3-integration/candidate-41-diagnostic-approach/compile-witness.json', 'sha256': 'f538f11b09de5b6adfb277c4af083c3999ec1eb1c9ccedd16782a98f36af5301'}}
COUNTS = {'source_files': 587, 'client_full_bundle_files': 311, 'server_full_bundle_files': 956}
GAME_ASSEMBLY_SHA = 'a469f3f2994fa50cda068c7deda6cd57d7a01338ab3dafa1da6e5c6eadd42e44'

PENDING_FINAL_GATES = ['corpse_visual_runtime', 'ordinary_launcher_install_login_installed_child_cleanup', 'installed_child_metal20s']
ACCEPTED_SCOPED_PROOFS = {'main_Mac32_scoped_carry33': {'path': '/Users/vokinsilok/DevGame/work/meshy-integration/evidence/Mac32-S3B-final/RESULT.json', 'sha256': '1964eedf54155758f76191dc335301648abb5177ebf66351b2d33192d1082303'}, 'clothing_Mac31_scoped_carry33': {'path': '/Users/vokinsilok/DevGame/work/s3-t3-visual-two-client-staged/runner/v2-typed-and-receipts-link.json', 'sha256': '80e52e8b29d89496a40622b27789dd83f5dd84954353e5bc93048e28750fe3ec'}, 'gear_Mac33_actual_angle_classification': {'path': '/Users/vokinsilok/DevGame/work/s3-t3-visual-armor-staged/evidence/Mac33-existing-gear-v2/CLASSIFICATION.json', 'sha256': 'c464c07ede05b8ad98f00340a9a42191fc163abf1bf7d5c07cd3e3bcbc378017'}, 'gear_Mac33_actual_durable': {'path': '/Users/vokinsilok/DevGame/work/s3-t3-stand/stands/t3-r1/private/gear-durable-d981abfdf86749f6ab35c9d6df5a283e/summary.json', 'sha256': '3ef369647369f8aa87f974779e0a08e6abda9753db8a5c9d55de33aaf98c1a12'}, 'head_hands37_scoped_art_custody': {'path': '/Users/vokinsilok/DevGame/work/s3-t3-head-hands-staged/neck-v4-taper/core37-durable-guard.json', 'sha256': '78de820cc07d029b83a0d1ba4e4e62959fddc3977047c1ecf08e8047c373378c'}, 'ordinary_GUI9_bridge_scoped_carry37': {'path': '/Users/vokinsilok/DevGame/work/s3-t3-launcher/qa9-remote-equipment/ordinary-GUI-r2-bootstrap30/summary-scoped.json', 'sha256': '5c24fa3894d2c32867ea96bb3fc4ed475ffd5ff9c46e21f4fc510a92ceececec'}, 'normal_QA10_install_full37_files': {'path': '/Users/vokinsilok/DevGame/work/s3-t3-launcher/qa10-head-final-staged/installed-proof.json', 'sha256': '35e109ec4ddc9db0ca15ba0511d7988fc58ae9bafea025265a7874e9048a614f'}}


def need(ok, code):
    if not ok: raise ValueError(code)


def digest(path):
    path = Path(path).absolute()
    need(not any(p.is_symlink() for p in (path, *path.parents)), 'SYMLINK')
    with path.open('rb') as stream: return hashlib.file_digest(stream, 'sha256').hexdigest()


def read_ref(ref):
    path = Path(ref['path'])
    need(path.is_absolute() and re.fullmatch(r'[0-9a-f]{64}', ref['sha256']) and digest(path) == ref['sha256'], 'EXPLICIT_ARTIFACT_PIN')
    return json.loads(path.read_text())


def inventory(build, path=None):
    tree = Path(build['path']) if path is None else path
    need(tree.is_absolute() and type(build['files']) is dict and len(build['files']) == build['full_file_count'], 'FULL_BUILD_SCHEMA')
    actual = {str(p.relative_to(tree)): digest(p) for p in tree.rglob('*') if p.is_file()}
    need(actual == build['files'], 'FULL_INVENTORY_DRIFT')


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('binding', type=Path); p.add_argument('sha256'); p.add_argument('phase', choices=sorted(PHASES))
    p.add_argument('--runtime', type=Path); p.add_argument('--runtime-sha256')
    a = p.parse_args(); b = read_ref({'path': str(a.binding.absolute()), 'sha256': a.sha256})
    need(b.get('root_reviewed_preliminary_measurement') is True and b.get('measurement_mode') == 'headless-measurement-only-not-final-candidate-acceptance'
         and b.get('execution_ready') is False and b.get('final_candidate_accepted') is False and b.get('client_server_pair_reviewed') is False
         and b.get('pending_final_gates') == PENDING_FINAL_GATES and b.get('guard_sha256') == digest(__file__), 'PRELIMINARY_MEASUREMENT_AUTHORIZATION_PENDING')
    need(b.get('accepted_scoped_visual_proofs') == ACCEPTED_SCOPED_PROOFS, 'EXACT_ROOT_ACCEPTED_MAIN_CLOTHING_GEAR_SCOPE_REFERENCES')
    for ref in ACCEPTED_SCOPED_PROOFS.values():read_ref(ref)
    need(all(digest(ROOT / name) == sha for name, sha in PINS.items()), 'TOOL_LAYOUT_OBSERVER_DRIFT')
    need(all(b.get(name) == ref for name,ref in EXPECTED_REFS.items()) and b.get('expected_counts') == COUNTS and b.get('game_assembly_sha256') == GAME_ASSEMBLY_SHA, 'EXACT_ROOT_CANONICAL33_REFS_COUNTS_NEW_GAMEASSEMBLY')
    sources = read_ref(b['source_manifest'])
    need(type(sources) is dict and len(sources) == 587 and all(not Path(k).is_absolute() and '..' not in Path(k).parts for k in sources), 'FLAT_SOURCE_MAP')
    need(all(digest(ROOT / name) == sha for name, sha in sources.items()), 'FULL_SOURCE_DRIFT')
    cm, sm = read_ref(b['client_manifest']), read_ref(b['server_manifest'])
    need(all(m['profile'] == 's3.0.0-dev' and m['ngo'] == 204 and m['character_format'] == 6 and m['corpse_format'] == 3 for m in (cm, sm)), 'PROFILE')
    need(cm['source_flat_pins_sha256'] == sm['source_flat_pins_sha256'] == b['source_manifest']['sha256'] and b['client_build_key'] == 'Mac41'
         and b['server_build_key'] == 'LinuxARM64r26', 'EXPLICIT_FINAL_BUILD_SELECTION')
    compiled = read_ref(b['compile_witness'])
    need(compiled['build_exit_code'] == compiled['windows_build_exit_code'] == compiled['linux_build_exit_code'] == 0
         and compiled['sources_unchanged'] is True and compiled['source_files'] == 587 and compiled['full_bundle_files'] == 311
         and compiled['mac_build'] == 'Mac41' and compiled['server_build'] == 'LinuxARM64r26'
         and compiled['source_flat_pins_sha256'] == b['source_manifest']['sha256'] and compiled['build_manifest_sha256'] == b['client_manifest']['sha256'], 'ACTUAL_COHERENT33_COMPILE_WITNESS')
    layout = json.loads((ROOT / 'work/s3-t3-load/load-sites-s3b-r4.json').read_text())
    scene = 'Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity'
    names = ('Assets/DevGame/S2/Scenes/ZastavaSurvival.unity', 'Assets/DevGame/S3/Scenes/ZastavaRoleplay.unity',
             'Assets/DevGame/S3/Scenes/ZastavaRoleplay_VIS_v1.unity', scene)
    current = {name: digest(ROOT / 'apps/unity/DevGame' / name) for name in names}
    need(layout['scene'] == scene and layout['runtime_verified'] is False
         and layout['author_sha_before'] == layout['author_sha_after'] == current
         and sources['apps/unity/DevGame/' + scene] == current[scene], 'CURRENT_S3B_EDITOR_LAYOUT_REQUIRED')
    client, server = cm['builds'][b['client_build_key']], sm['builds'][b['server_build_key']]
    need(client['full_file_count'] == len(client['files']) == 311 and server['full_file_count'] == len(server['files']) == 956, 'EXACT_ACTUAL33_FULL_CLIENT_SERVER_COUNTS')
    inventory(client); inventory(server); inventory(server, ROOT / 'apps/unity/DevGame/Builds/S1/linux-arm64')
    exe = Path(client['path']) / client['executable']
    need(digest(exe) == client['executable_sha256'] and client['marker']['role'] == 'client'
         and client['marker']['target'] == 'StandaloneOSX' and digest(Path(client['path']).parent / 's3-build.json') == client['marker_sha256'], 'CLIENT_MARKER_EXE')
    need(server['game_assembly_sha256'] == b['game_assembly_sha256']
         and digest(ROOT / 'apps/unity/DevGame/Builds/S1/linux-arm64' / server['game_assembly']) == b['game_assembly_sha256'], 'SERVER_ASSEMBLY')
    if a.runtime is None:
        print(exe); return
    need(a.runtime_sha256 is not None, 'EXPLICIT_RUNTIME_SHA')
    need(b['phase_load_runtimes'][a.phase] == {'path':str(a.runtime.absolute()),'sha256':a.runtime_sha256}, 'EXPLICIT_NEW_PHASE_RUNTIME_BINDING_NO_GEAR_RUNTIME')
    r = read_ref({'path': str(a.runtime.absolute()), 'sha256': a.runtime_sha256})
    info = a.runtime.stat()
    need(stat.S_IMODE(info.st_mode) == 0o600 and info.st_uid == os.getuid() and info.st_nlink == 1, 'PRIVATE_RUNTIME')
    need(a.runtime.absolute().parent == ROOT / 'work/s3-t3-stand/stands' / a.phase and r['run'] == a.phase
         and re.fullmatch(r'[0-9a-f]{32}', r['run_id']) and str(uuid.UUID(r['server_id'])) == r['server_id'], 'EXACT_PHASE_RUNTIME_NOT_CLINICAL')
    need(r['profile'] == 's3.0.0-dev' and r['protocol_revision'] == 204 and not any(k.startswith('qa_') and v for k, v in r.items()), 'DEFAULT_RUNTIME_ONLY')
    log = Path(r['world_log']); need(log.parent == ROOT / 'work/s3-t3-stand/stands' / a.phase / 'logs' and log.is_file(), 'OWNED_PHASE_WORLD_LOG')
    need(not any(p.is_symlink() for p in (log, *log.parents)) and stat.S_IMODE(log.stat().st_mode) == 0o600
         and log.stat().st_uid == os.getuid() and log.stat().st_nlink == 1, 'PRIVATE_WORLD_LOG')
    print(log)


if __name__ == '__main__':
    try: main()
    except Exception as error:
        print('LOAD_HANDOFF_REFUSED_' + (str(error) if isinstance(error, ValueError) else type(error).__name__), file=sys.stderr)
        raise SystemExit(1)
