#!/usr/bin/env python3
"""SOURCE-ONLY generator40: explicit actual artifacts -> eight NEW adapter siblings. No tool imports/runtime."""
import argparse
import ast
import difflib
import hashlib
import json
import os
from pathlib import Path
import re
import stat

ROOT = Path('/Users/vokinsilok/DevGame')
STAGE = ROOT / 'work/s3-t3-load/candidate40-load-adapters-staged'
CURRENT = ROOT / 'work/s3-t3-integration/candidate-40-arrival-restore'
PREVIOUS = ROOT / 'work/s3-t3-integration/candidate-39-working-set'
SOURCE40 = 'a51506b226db5f6546ef7837297974b7626331042ce0315634704621bf84dd1f'
SOURCE39 = '316ecbf6b0475f977cae111a5b210aae8ce5e054fd2837343c5029da7466b3b8'
CHANGED = 'apps/unity/DevGame/Assets/DevGame/S1/Server/S3WorldServer.cs'
BEFORE = '084309a94bd7bc5a62ddc2699b2068e9563493e719e30d753f25750885f0930f'
AFTER = '519ba61b7092045e15e503248aff866c53c6f0d76b7d1387fe46365f8450bb17'
DONORS = {
    "preflight": {
        "path": "work/s3-t3-load/worker-bounded-v9-root-adapters-staged/Root-preflight-current39-workers2-live-pid.py",
        "sha256": "df496503e7f8169f81eaa8816ef0d62db99defdca259c7f40901700a3e80d839"
    },
    "phase": {
        "path": "work/s3-t3-load/worker-bounded-v9-root-adapters-staged/Root-worker-bounded9-awake-phase.py",
        "sha256": "32a888f3a94099b0c4c5601c32f00488feda32b8bcef1c766b01729deb54830b"
    },
    "outer": {
        "path": "work/s3-t3-load/worker-bounded-v9-root-adapters-staged/load-material-r4-v9-worker-bounded-candidate39.py",
        "sha256": "1d5819c2139afeebf7532d6755a63aa087b280ad67f990b79cd71627d444d4e7"
    },
    "guard": {
        "path": "work/s3-t3-load/worker-bounded-v9-root-adapters-staged/guard-preliminary-v9-worker-bounded.py",
        "sha256": "b60284645d15b7a0fbac41c6f27e1e8ba879da5811090f36dd6b50da0917343e"
    },
    "template": {
        "path": "work/s3-t3-load/worker-bounded-v9-root-adapters-staged/Root-manifest-candidate39-v9-worker-bounded-static-pending.json",
        "sha256": "c2d45dd437f3be9c7b4090702db28a1b88d373b86ef727dd14c256091457525e"
    },
    "docker": {
        "path": "work/s3-t3-metrics-prep/dockerstats-observer-candidate39.py",
        "sha256": "992692960f5debef713f1311cfee5351b5266bfb68327a427d41a6d2a17c360b"
    },
    "host": {
        "path": "work/s3-t3-metrics-prep/canonical39-host-resource/Root-bound-host-resource-v2-interrupt.py",
        "sha256": "cfecac6216e08ff6cf7acf5366fe1000616fdc325bb90abf37a124965d8dcf52"
    },
    "observer": {
        "path": "work/s3-t3-metrics-prep/thread-cpu-observer-v1-staged/observe-thread-cpu.py",
        "sha256": "e29d4f6ce3069a152aad07493ee5ac3043220243e45bb299d61e9fe0d8b8b286"
    }
}
NAMES = {
    "preflight": "Root-preflight-current40-workers2-live-pid.py",
    "phase": "Root-worker-bounded9-candidate40-awake-phase.py",
    "docker": "dockerstats-observer-candidate40.py",
    "host": "Root-bound-host-resource-candidate40-v2-interrupt.py",
    "observer": "observe-thread-cpu-candidate40.py",
    "outer": "load-material-r4-v9-worker-bounded-candidate40.py",
    "guard": "guard-preliminary-v9-worker-bounded-candidate40.py",
    "template": "Root-manifest-candidate40-v9-worker-bounded-static-pending.json"
}
OLD = {
    "candidate_dir": "work/s3-t3-integration/candidate-39-working-set",
    "source_sha": "316ecbf6b0475f977cae111a5b210aae8ce5e054fd2837343c5029da7466b3b8",
    "build_sha": "6c9d9fbd69bd47a0f0f2b1fe56611086b4edabdfad98ac5ced0cc1a9dd6ae721",
    "witness_sha": "6df1f8240667a681a814da7d318236ec53a495d3dd87e7aadac3b9a320a581b7",
    "ga": "529f354e78abf9108100e6e984358947c3464edb8fda19c426a11661a5f79bb0",
    "mac": "Mac39",
    "linux": "LinuxARM64r24",
    "LINUX": "LINUX24",
    "SOURCE": "SOURCE39",
    "BUILD": "BUILD39",
    "GA": "GA39"
}
COUNTS = {
    "preflight": {
        "candidate_dir": 2,
        "source_sha": 1,
        "build_sha": 1,
        "mac": 1,
        "linux": 2,
        "LINUX": 1
    },
    "host": {
        "candidate_dir": 1,
        "source_sha": 1,
        "build_sha": 1,
        "ga": 1,
        "BUILD": 1
    },
    "observer": {
        "source_sha": 1,
        "build_sha": 1,
        "ga": 1,
        "linux": 1,
        "SOURCE": 2,
        "BUILD": 2,
        "GA": 2
    },
    "guard": {
        "candidate_dir": 4,
        "source_sha": 1,
        "build_sha": 2,
        "witness_sha": 1,
        "ga": 1,
        "mac": 2,
        "linux": 2
    }
}
APPROVED = {
    'work/s3-t3-load/worker-bounded-v9-staged/gameplay-probe-workers1.py': 'd1fc259cd91ee6b20e2c7c8556e9051e27010595c408d0c0353062e3553b4c6f',
    'work/s3-t3-load/worker-bounded-v9-staged/run-isolated-workers2.py': '515511f88042dc32f18a5e96f870254907a96455b9908d4e2f9b12c8fb5a55fb',
    'work/s3-t3-load/worker-bounded-v9-staged/load-clients-workers-v9.py': 'd481b8d3026ec51f724f45da503b98c44026d8d0ecc375d3a1eb3d902ba9cb73',
}

def need(ok, code):
    if not ok:
        raise ValueError(code)

def safe(path, exists=True):
    p = Path(path)
    need(p.is_absolute() and '..' not in p.parts and not any(q.is_symlink() for q in (p, *p.parents)), 'ABSOLUTE_NO_SYMLINK')
    if exists:
        need(stat.S_ISREG(p.stat().st_mode), 'REGULAR_FILE_REQUIRED')
    return p

def sha(path):
    with safe(path).open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()

def digest(raw):
    return hashlib.sha256(raw).hexdigest()

def pairs(values):
    result = {}
    for key, value in values:
        need(key not in result, 'DUPLICATE_JSON_KEY')
        result[key] = value
    return result

def read_json(path):
    p = safe(path)
    need(p.stat().st_size <= 8388608, 'JSON8M_BOUND')
    return json.loads(p.read_bytes(), object_pairs_hook=pairs, parse_constant=lambda _: need(False, 'NONFINITE_JSON'))

def raw_json(value):
    return (json.dumps(value, ensure_ascii=False, allow_nan=False, indent=2) + '\n').encode()

def ref(path):
    return {'path': str(path), 'sha256': sha(path)}

def validated40(args):
    sp, bp, wp = safe(args.source40), safe(args.build40), safe(args.witness40)
    need((sp, bp, wp) == (CURRENT / 'source-pins.json', CURRENT / 'FROZEN_BUILD_HASHES.json', CURRENT / 'compile-witness.json'), 'EXPLICIT_ACTUAL40_FILES_ONLY')
    need(sha(sp) == SOURCE40 and sha(PREVIOUS / 'source-pins.json') == SOURCE39, 'CANONICAL_SOURCE40_39_PINS')
    sources, previous = read_json(sp), read_json(PREVIOUS / 'source-pins.json')
    need(type(sources) is dict and type(previous) is dict and len(sources) == len(previous) == 587 and set(sources) == set(previous), 'SOURCE587_SAME_KEYS')
    need(previous[CHANGED] == BEFORE and sources[CHANGED] == AFTER and [k for k in sources if sources[k] != previous[k]] == [CHANGED], 'ONE_ALLOWED_SOURCE_DELTA_OTHER586_EXACT')
    for name, pin in sources.items():
        need(type(name) is str and not Path(name).is_absolute() and '..' not in Path(name).parts and re.fullmatch('[0-9a-f]{64}', pin) is not None, 'SOURCE_MAP_SCHEMA')
        need(sha(ROOT / name) == pin, 'ACTIVE_SOURCE40_DRIFT')
    build, witness = read_json(bp), read_json(wp)
    need(build['profile'] == 's3.0.0-dev' and build['ngo'] == 204 and build['character_format'] == 6 and build['corpse_format'] == 3, 'PROFILE204_FORMAT6_3')
    need(build['source_flat_pins_sha256'] == SOURCE40 and witness['source_flat_pins_sha256'] == SOURCE40 and witness['build_manifest_sha256'] == sha(bp), 'COHERENT40_BUILD_WITNESS')
    need(witness['build_exit_code'] == witness['windows_build_exit_code'] == witness['linux_build_exit_code'] == 0 and witness['sources_unchanged'] is True and witness['source_files'] == 587, 'THREE_ACTUAL_BUILD_EXIT0_SOURCE587')
    need(witness['mac_build'] == 'Mac40' and witness['server_build'] == 'LinuxARM64r25' and witness['full_bundle_files'] == 311 and witness['universal2'] is True, 'BUILD40_25_WITNESS')
    need(set(build['builds']) == {'Mac40', 'Windows18', 'LinuxARM64r25'}, 'EXACT_THREE_BUILD_KEYS')
    expected = {'Mac40': (311, CURRENT / 'FrozenBuilds/Mac40/DevGameS1.app'), 'Windows18': (318, CURRENT / 'FrozenBuilds/Windows18'), 'LinuxARM64r25': (956, CURRENT / 'FrozenBuilds/LinuxARM64r25')}
    for key, (count, path) in expected.items():
        item = build['builds'][key]
        need(Path(item['path']) == path and item['full_file_count'] == len(item['files']) == count, 'FULL_BUNDLE_COUNTS_AND_EXPLICIT40_PATHS')
        need(all(type(name) is str and not Path(name).is_absolute() and '..' not in Path(name).parts and re.fullmatch('[0-9a-f]{64}', pin) is not None for name, pin in item['files'].items()), 'BUNDLE_FILE_MAP_SCHEMA')
        marker = path.parent / 's3-build.json' if key == 'Mac40' else path / 's3-build.json'
        need(sha(path / item['executable']) == item['executable_sha256'] and sha(marker) == item['marker_sha256'], 'ACTUAL40_EXECUTABLE_AND_MARKER')
    server = build['builds']['LinuxARM64r25']
    need(server['game_assembly'] == 'GameAssembly.so', 'ACTUAL_GAME_ASSEMBLY_PATH')
    ga = sha(Path(server['path']) / server['game_assembly'])
    need(ga == server['game_assembly_sha256'] == server['files'][server['game_assembly']], 'ACTUAL40_GAME_ASSEMBLY_EXACT')
    return {'source': ref(sp), 'build': ref(bp), 'witness': ref(wp), 'GA': ga}, sources

def main():
    p = argparse.ArgumentParser(description=__doc__)
    for name in ('source40', 'build40', 'witness40', 'output'):
        p.add_argument('--' + name, required=True)
    args = p.parse_args()
    out = safe(args.output, exists=False)
    need(out.parent == STAGE and re.fullmatch('generated40-[a-z0-9-]{1,48}', out.name) is not None and not out.exists(), 'NEW_DIRECT_CHILD_OUTPUT_ONLY')
    actual, sources = validated40(args)  # Fail before mkdir if any actual artifact is absent/incoherent.
    originals = {}
    for key, spec in DONORS.items():
        path = ROOT / spec['path']
        need(sha(path) == spec['sha256'], 'IMMUTABLE_DONOR_PIN')
        originals[key] = path.read_text()
    for path, pin in APPROVED.items():
        need(sha(ROOT / path) == pin, 'APPROVED_V9_SDK_ROUTE_DRIVER_UNCHANGED')
    outputs, changes = {}, {}
    def edit(role, text, old, new, count):
        need(old != new and text.count(old) == count, 'LITERAL_OCCURRENCE_' + role)
        result = text.replace(old, new)
        changes.setdefault(role, []).append({'before': old, 'after': new, 'count': count})
        return result
    new = {'candidate_dir': str(CURRENT.relative_to(ROOT)), 'source_sha': actual['source']['sha256'], 'build_sha': actual['build']['sha256'], 'witness_sha': actual['witness']['sha256'], 'ga': actual['GA'], 'mac': 'Mac40', 'linux': 'LinuxARM64r25', 'LINUX': 'LINUX25', 'SOURCE': 'SOURCE40', 'BUILD': 'BUILD40', 'GA': 'GA40'}
    def common(role):
        text = originals[role]
        for token, count in COUNTS.get(role, {}).items():
            text = edit(role, text, OLD[token], new[token], count)
        return text
    def add_pins(role, text, extra):
        tree = ast.parse(text)
        assignments = [n for n in tree.body if isinstance(n, ast.Assign) and any(isinstance(t, ast.Name) and t.id == 'PINS' for t in n.targets)]
        need(len(assignments) == 1, 'ONE_LITERAL_PINS_MAPPING')
        node = assignments[0]; pins = ast.literal_eval(node.value)
        need(type(pins) is dict and all(pins[name] == extra[name] for name in set(pins).intersection(extra)), 'NO_EXISTING_PIN_OVERWRITE')
        extra = {name: pin for name, pin in extra.items() if name not in pins}
        need(bool(extra), 'NEW_PINS_REQUIRED')
        old = '\n'.join(text.splitlines()[node.lineno - 1:node.end_lineno])
        return edit(role, text, old, 'PINS = ' + repr(dict(pins, **extra)), 1)
    def finish(role, text):
        ast.parse(text)  # Syntax only; never imports/executes the donor or generated tools.
        restored = text
        for change in reversed(changes[role]):
            need(restored.count(change['after']) == change['count'], 'INVERSE_OCCURRENCE_' + role)
            restored = restored.replace(change['after'], change['before'])
        need(restored == originals[role] and digest(restored.encode()) == DONORS[role]['sha256'], 'INVERSE_BYTE_EXACT_' + role)
        outputs[role] = text.encode()
    def made_ref(role):
        return {'path': str(out / NAMES[role]), 'sha256': digest(outputs[role])}
    # Cross-pins intentionally follow this order.
    text = common('preflight')
    text = edit('preflight', text, 'Path(__file__).resolve().parents[3]', 'Path(__file__).resolve().parents[4]', 1)
    text = edit('preflight', text, 'Linux24', 'Linux25', 1)
    finish('preflight', text)
    text = originals['phase']
    text = edit('phase', text, 'на39', 'на40', 1)
    text = edit('phase', text, 'ROOT39_ONE_WORKER_BOUNDED_AWAKE_AND_RESOURCE_FINALS', 'ROOT40_ONE_WORKER_BOUNDED_AWAKE_AND_RESOURCE_FINALS', 1)
    text = edit('phase', text, 'Root39-worker-bounded9-awake-', 'Root40-worker-bounded9-awake-', 3)
    finish('phase', text)
    extra = {str(CURRENT.relative_to(ROOT) / 'source-pins.json'): actual['source']['sha256'], str(CURRENT.relative_to(ROOT) / 'FROZEN_BUILD_HASHES.json'): actual['build']['sha256'], str(CURRENT.relative_to(ROOT) / 'compile-witness.json'): actual['witness']['sha256'], CHANGED: AFTER, 'work/s3-t3-load/worker-bounded-v9-staged/run-isolated-workers2.py': APPROVED['work/s3-t3-load/worker-bounded-v9-staged/run-isolated-workers2.py']}
    text = edit('docker', originals['docker'], 'Path(__file__).resolve().parents[2]', 'Path(__file__).resolve().parents[4]', 1)
    finish('docker', add_pins('docker', text, extra))
    text = common('host')
    text = edit('host', text, 'devgame-s3-canonical39-host-resource-v1', 'devgame-s3-canonical40-host-resource-v1', 1)
    finish('host', text)
    text = common('observer')
    text = edit('observer', text, 'Path(__file__).absolute().parents[3]', 'Path(__file__).absolute().parents[4]', 1)
    text = edit('observer', text, 'devgame-s3-thread-cpu-observer-binding-v1', 'devgame-s3-thread-cpu-observer-binding-candidate40-v1', 1)
    text = edit('observer', text, 'df496503e7f8169f81eaa8816ef0d62db99defdca259c7f40901700a3e80d839', made_ref('preflight')['sha256'], 1)
    text = edit('observer', text, 'PREFLIGHT_CANDIDATE39_BEFORE_LOAD', 'PREFLIGHT_CANDIDATE40_BEFORE_LOAD', 1)
    finish('observer', text)
    text = edit('outer', originals['outer'], "'Mac39'", "'Mac40'", 1)
    text = edit('outer', text, 'External V9 JobQueue workers experiment', 'External V9 candidate40 JobQueue workers experiment', 1)
    text = edit('outer', text, 'material_worker_bounded_v9', 'material_worker_bounded_v9_candidate40', 1)
    once = 'load-material-r4-v9-worker-bounded-candidate40-started.once.json'
    text = edit('outer', text, 'load-material-r4-v9-worker-bounded-started.once.json', once, 1)
    finish('outer', text)
    text = common('guard')
    pins = {str((out / NAMES[k]).relative_to(ROOT)): digest(outputs[k]) for k in outputs}
    pins.update(extra)
    # Original V9 triples already exist in old PINS: keep them immutable rather than overwrite.
    finish('guard', add_pins('guard', text, pins))
    template = json.loads(originals['template'], object_pairs_hook=pairs)
    template['state'] = 'GENERATED_CANDIDATE40_SOURCE_REVIEW_REQUIRED_RUNTIME_UNBOUND'
    template['purpose'] = 'devgame-s3-material-final-R4-candidate40-V9-worker-bounded-source-template'
    template['execution_ready'] = False
    template['wrapper_sha256'] = made_ref('outer')['sha256']
    template['current_source'], template['current_build'], template['current_compile_witness'] = actual['source'], actual['build'], actual['witness']
    template['build_keys'] = {'client': 'Mac40', 'server': 'LinuxARM64r25'}
    template['files_sha256'] = {NAMES[k]: digest(raw) for k, raw in outputs.items()}
    template['source_inputs'].update({str(out / NAMES[k]): digest(raw) for k, raw in outputs.items()})
    template['source_inputs'].update({str(ROOT / path): pin for path, pin in extra.items()})
    worker = template['worker_experiment']
    worker.update({'preflight': made_ref('preflight'), 'guard': made_ref('guard'), 'phase_driver': made_ref('phase'), 'once_filename': once,
                   'phase_config_purpose': 'ROOT40_ONE_WORKER_BOUNDED_AWAKE_AND_RESOURCE_FINALS', 'phase_process_filename': 'Root40-worker-bounded9-awake-owned-process.json', 'phase_complete_filename': 'Root40-worker-bounded9-awake-phase-complete.json',
                   'docker_observer': made_ref('docker'), 'host_collector': made_ref('host'), 'thread_observer': made_ref('observer'),
                   'host_binding_purpose': 'devgame-s3-canonical40-host-resource-v1', 'thread_binding_purpose': 'devgame-s3-thread-cpu-observer-binding-candidate40-v1'})
    template['candidate40_artifact_verification'] = dict(actual, three_build_exit0=True, source_files=587, other586_exact=True, full_counts={'Mac40':311, 'Windows18':318, 'LinuxARM64r25':956}, runtime_executed=False)
    outputs['template'] = raw_json(template)
    for role, spec in DONORS.items():
        need(sha(ROOT / spec['path']) == spec['sha256'], 'DONOR_CHANGED_DURING_GENERATION')
    for value in (actual['source'], actual['build'], actual['witness']):
        need(sha(value['path']) == value['sha256'], 'ACTUAL40_CHANGED_DURING_GENERATION')
    need(not out.exists(), 'OUTPUT_BECAME_OCCUPIED')
    out.mkdir(mode=0o700)
    for role, raw in outputs.items():
        path = out / NAMES[role]
        with path.open('xb') as stream:
            os.chmod(path, 0o700 if path.suffix == '.py' else 0o600)
            stream.write(raw)
        need(path.read_bytes() == raw, 'GENERATED_READBACK')
    delta = {'source_only': True, 'inverse_byte_exact_python_siblings': True, 'literal_replacements': changes,
             'json_template_before_sha256': DONORS['template']['sha256'], 'json_template_after_sha256': digest(outputs['template']),
             'json_template_changes': 'current source/build/witness/build keys, newly generated references, unique40 purpose/filenames; historical refs and V9 triple retained'}
    with (out / 'literal-deltas.json').open('xb') as stream:
        os.chmod(out / 'literal-deltas.json', 0o600); stream.write(raw_json(delta))
    diff = ''.join(''.join(difflib.unified_diff(originals[k].splitlines(keepends=True), outputs[k].decode().splitlines(keepends=True), fromfile=DONORS[k]['path'], tofile=str((out / NAMES[k]).relative_to(ROOT)))) for k in outputs)
    with (out / 'generated.patch').open('xb') as stream:
        os.chmod(out / 'generated.patch', 0o600); stream.write(diff.encode())
    packet = {'status': 'GENERATED_SOURCE_REVIEW_REQUIRED', 'execution_ready': False, 'runtime_or_load_executed': False,
              'actual40': actual, 'donors': DONORS, 'approved_V9_triple_unchanged': APPROVED,
              'source40_one_allowed_delta': {'path':CHANGED,'before':BEFORE,'after':AFTER,'remaining586_exact':True},
              'files': {NAMES[k]:digest(raw) for k,raw in outputs.items()},
              'literal_deltas_sha256':sha(out/'literal-deltas.json'), 'generated_patch_sha256':sha(out/'generated.patch'),
              'private_bindings':None, 'runtime':None, 'pid':None, 'once_actual':None, 'actual50_pass':False,
              'post_generation_source_review_required':True, 'full_bundle_bytes_not_rehashed_here':True}
    for value in (actual['source'],actual['build'],actual['witness']):
        need(sha(value['path']) == value['sha256'], 'FINAL_ACTUAL40_DRIFT')
    for role,spec in DONORS.items():
        need(sha(ROOT/spec['path']) == spec['sha256'], 'FINAL_DONOR_DRIFT')
    target = out / 'generation-manifest.json'
    with target.open('xb') as stream:
        os.chmod(target,0o600);stream.write(raw_json(packet))
    print(json.dumps({'status':packet['status'],'manifest':str(target),'sha256':sha(target),'adapter_files':len(outputs),'runtime_started':False}))

if __name__ == '__main__':
    main()
