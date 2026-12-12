#!/usr/bin/env python3
"""Объединяет только замороженные предложения; active проект никогда не пишет."""
from pathlib import Path
import argparse
import hashlib
import importlib.util
import json
import re

ROOT = Path(__file__).resolve().parents[3]
STAGE = ROOT / 'work/s4-staged'
HERE = Path(__file__).resolve().parent
SUFFIXES = ('.cs', '.cs.meta', '.asmdef', '.asmdef.meta')
SHA = re.compile(r'^[0-9a-f]{64}$')
ORDER = ['PopulationInstall', 'WorldAuthoring', 'WorldHost', 'LiveProfiles',
         'VehicleClient', 'VehicleClientServer', 'ZoneUI', 'DurableWorldFrames',
         'WorldLifecycle', 'WorldBootstrap', 'ZoneClimateAdmin', 'PopulationHost',
         'CorpseSpace', 'PhysicsSpaces', 'PopulationClient', 'WorldProps',
         'ArtifactRestore', 'ArtifactCustody', 'FrameScheduling']


def sha(data):
    return hashlib.sha256(data).hexdigest()


def read_json(path):
    return json.loads(path.read_bytes())


def module(name, path):
    spec = importlib.util.spec_from_file_location(name, path)
    result = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(result)
    return result


def resolve(folder, value):
    p = Path(value)
    if p.is_absolute():
        return p
    return ROOT / p if value.startswith(('work/', 'apps/', 'packages/')) else folder / p


def target(value):
    p = Path(value)
    if p.is_absolute() or '..' in p.parts or not value.endswith(SUFFIXES):
        raise ValueError('Неверный target: ' + value)
    if value.startswith('Assets/'):
        value = 'apps/unity/DevGame/' + value
    if not value.startswith(('apps/unity/DevGame/Assets/', 'packages/')):
        raise ValueError('Target вне игрового source: ' + value)
    return value


def mapping(folder, document):
    value = document.get('copy_mapping')
    if isinstance(value, str):
        value = read_json(resolve(folder, value))
    if value is None:
        for name in ['copy_mapping.json', 'COPY_MAPPING.json']:
            if (folder / name).is_file():
                value = read_json(folder / name)
                break
    if isinstance(value, dict) and 'copy_mapping' in value:
        value = value['copy_mapping']
    if isinstance(value, dict):
        return [(resolve(folder, src), target(dst)) for src, dst in value.items()]
    if isinstance(value, list):
        return [(resolve(folder, row['source']), target(row.get('target', row.get('destination')))) for row in value]
    result = []
    for p in sorted((folder / 'source').rglob('*')):
        if p.is_file() and p.name.endswith(SUFFIXES):
            result.append((p, target(p.relative_to(folder / 'source').as_posix())))
    return result


def rows(document):
    data = document if isinstance(document, list) else document.get('targets', document.get('files', []))
    if isinstance(data, dict):
        data = [dict(row, path=path) for path, row in data.items()]
    for row in data:
        path = row.get('path', row.get('target'))
        if not path:
            continue
        before = row.get('baseline_sha256', row.get('before_sha256', row.get('baselineSha256')))
        after = row.get('proposed_sha256', row.get('after_sha256', row.get('proposedSha256', row.get('proposed_after_sha256'))))
        if before is None:
            continue  # Новые файлы берутся только из copy_mapping/source.
        if not isinstance(before, str) or not SHA.fullmatch(before) or not isinstance(after, str) or not SHA.fullmatch(after):
            raise ValueError('Нет точных before/after: ' + path)
        yield target(path), before, after, row


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args()
    output = args.output.resolve()
    if output.parent != HERE or output.exists():
        raise SystemExit('Output — новая папка непосредственно в CompositionNext')
    output.mkdir()
    legacy = module('s4_source_merge_reference', STAGE / 'assemble_sources.py')
    pinning = module('s4_source_pin_reference', STAGE / 'prepare_composition.py')
    catalog = read_json(STAGE / 'PACKAGES.json')['entries']
    seed = STAGE / 'composed/source-03'
    report = read_json(seed / 'COMPOSITION.json')
    current = {}
    provenance = {}
    blobs = {}

    def blob(data, path):
        blobs.setdefault(sha(data), (data, str(path.relative_to(ROOT))))

    for row in report['sourceFiles']:
        p = seed / 'source-overlay' / row['path']
        data = p.read_bytes()
        if sha(data) != row['sha256']:
            raise ValueError('Изменён исторический seed: ' + row['path'])
        current[row['path']] = data
        provenance[row['path']] = ['source03']
        blob(data, p)
    if legacy.source_set_hash(current) != report['sourceSetSha256']:
        raise ValueError('Изменён sourceSet исторической основы')
    # Индекс только маленьких исходников staged. Не сканировать active/Library/cache.
    for folder in sorted(STAGE.iterdir()):
        if not folder.is_dir() or folder.name in ('composed', 'CompositionNext'):
            continue
        for p in folder.rglob('*'):
            if p.is_file() and p.name.endswith(SUFFIXES):
                blob(p.read_bytes(), p)
    packages = []
    changes = []
    conflicts = []
    failure = None
    packet_pins = {}

    def source_pins(folder, document):
        pins = pinning.artifact_pins(ROOT, folder, document)
        def visit(value):
            if isinstance(value, dict):
                if isinstance(value.get('source'), str) and isinstance(value.get('sha256'), str) and SHA.fullmatch(value['sha256']):
                    pins[resolve(folder, value['source']).resolve()] = value['sha256']
                for child in value.values():
                    visit(child)
            elif isinstance(value, list):
                for child in value:
                    visit(child)
        visit(document)
        return pins

    def exact_blob(digest, path, folder, row, proposed=False):
        if digest in blobs:
            return blobs[digest]
        candidates = []
        keys = ['proposed_file', 'proposed'] if proposed else ['baseline_file', 'baseline_copy', 'baseline_source', 'basePath', 'origin', 'source']
        for key in keys:
            if isinstance(row.get(key), str):
                candidates.append(resolve(folder, row[key]))
        candidates += [folder / ('proposed' if proposed else 'baselines') / path,
                       folder / ('proposed' if proposed else 'baselines') / path.removeprefix('apps/unity/DevGame/'), ROOT / path]
        for p in candidates:
            if p.is_file():
                data = p.read_bytes()
                if sha(data) == digest:
                    blob(data, p)
                    return data, str(p.relative_to(ROOT))
        # Часть пакетов передаёт diff без полной proposed-копии. Восстановление
        # допускается только из другой точной стороны и подтверждённого diff.
        opposite = row.get('baseline_sha256', row.get('before_sha256', row.get('baselineSha256'))) if proposed else row.get('proposed_sha256', row.get('after_sha256', row.get('proposedSha256')))
        if opposite in blobs:
            pins = packet_pins.setdefault(folder, source_pins(folder, read_json(folder / 'MANIFEST.json')))
            for patch in sorted(folder.glob('*.patch')):
                raw = patch.read_bytes()
                if pins.get(patch.resolve()) != sha(raw):
                    continue
                try:
                    sections = legacy.patch_sections(raw)
                    if path not in sections:
                        continue
                    hunks = sections[path]
                    if not proposed:
                        hunks = [(b, bc, a, ac, [('+' if line[0] == '-' else '-' if line[0] == '+' else ' ') + line[1:] for line in body])
                                 for a, ac, b, bc, body in hunks]
                    data = legacy.exact_proposal(blobs[opposite][0], hunks)
                    if sha(data) == digest:
                        p = output / 'derived' / (digest + Path(path).suffix)
                        p.parent.mkdir(exist_ok=True)
                        p.write_bytes(data)
                        blob(data, p)
                        return data, str(p.relative_to(ROOT))
                except ValueError:
                    continue
        raise ValueError('Нет точных bytes ' + digest + ' для ' + path)

    def apply(name, path, before, after, origin):
        base, before_path = exact_blob(before, path, STAGE / name, origin)
        proposed, after_path = exact_blob(after, path, STAGE / name, origin, True)
        ours = current.get(path, base)
        record = {'packet': name, 'target': path, 'before': before, 'after': after,
                  'beforeSource': before_path, 'afterSource': after_path, 'ours': sha(ours)}
        try:
            merged = legacy.merge(ours, base, proposed, output)
        except ValueError:
            key = sha((name + ':' + path).encode())[:16]
            resolution_path = HERE / 'resolutions' / (key + '.json')
            if resolution_path.is_file():
                resolution = read_json(resolution_path)
                if (resolution['packet'], resolution['target'], resolution['before'], resolution['ours'], resolution['after']) != (name, path, before, sha(ours), after):
                    raise ValueError('Устарело разрешение конфликта: ' + key)
                merged_path = HERE / resolution['file']
                merged = merged_path.read_bytes()
                if sha(merged) != resolution['sha256']:
                    raise ValueError('Изменён resolved source: ' + key)
                record['resolution'] = str(resolution_path.relative_to(ROOT))
            else:
                where = output / 'conflicts' / key
                where.mkdir(parents=True)
                for label, data in [('base', base), ('ours', ours), ('theirs', proposed)]:
                    (where / (label + Path(path).suffix)).write_bytes(data)
                record['key'] = key
                conflicts.append(record)
                raise ValueError('Конфликт ' + name + ':' + path + ' [' + key + ']')
        current[path] = merged
        provenance.setdefault(path, []).append(name)
        record['merged'] = sha(merged)
        changes.append(record)

    try:
        # Известная source03 -> latest scope поправка без изменения старого snapshot.
        for name in ['ZoneEvents', 'WorldStreaming']:
            folder = STAGE / name
            manifest_path = folder / 'MANIFEST.json'
            if catalog[name].get('sha256') != sha(manifest_path.read_bytes()):
                raise ValueError('Scope correction manifest не заморожен: ' + name)
            manifest = read_json(manifest_path)
            pins = source_pins(folder, manifest)
            for p, path in mapping(folder, manifest):
                data = p.read_bytes()
                if pins.get(p.resolve()) != sha(data):
                    raise ValueError('Scope correction source не подтверждён: ' + name)
                if path not in current:
                    raise ValueError('Неожиданный новый scope target: ' + path)
                if current[path] != data:
                    original = current[path]
                    blob(original, seed / 'source-overlay' / path)
                    apply(name, path, sha(original), sha(data), {})
        for name in ORDER:
            folder = STAGE / name
            m = folder / 'MANIFEST.json'
            if not m.is_file():
                packages.append({'name': name, 'status': 'not-frozen'})
                continue
            manifest_sha = sha(m.read_bytes())
            if name not in catalog or catalog[name].get('sha256') != manifest_sha:
                raise ValueError('PACKAGES не подтверждает frozen manifest: ' + name)
            document = read_json(m)
            pins = source_pins(folder, document)
            for p, path in mapping(folder, document):
                data = p.read_bytes()
                if p.resolve() not in pins or pins[p.resolve()] != sha(data):
                    raise ValueError('Новый source не подтверждён manifest: ' + str(p.relative_to(ROOT)))
                if path in current and current[path] != data:
                    raise ValueError('New source пытается переписать existing target: ' + path)
                current[path] = data
                provenance.setdefault(path, []).append(name)
            descriptor = folder / 'COMPOSE_BASELINES.json'
            if descriptor.is_file():
                if document.get('compose_sha256') and sha(descriptor.read_bytes()) != document['compose_sha256']:
                    raise ValueError('Изменён descriptor: ' + name)
                for path, before, after, row in rows(read_json(descriptor)):
                    apply(name, path, before, after, row)
            # Обязательный candidate-profile followup к новому quote helper.
            if name == 'VehicleClientServer':
                followup = folder / 'COMPOSE_LIVE_PROFILES_FOLLOWUP.json'
                for path, before, after, row in rows(read_json(followup)):
                    apply(name, path, before, after, row)
            packages.append({'name': name, 'manifestSha256': manifest_sha, 'status': 'source-composed'})
    except Exception as error:
        failure = str(error)

    guid_paths = {}
    if failure is None:
        try:
            for path, data in current.items():
                if path.endswith(('.cs', '.asmdef')):
                    meta = path + '.meta'
                    meta_data = current.get(meta)
                    if meta_data is None:
                        meta_data = (ROOT / meta).read_bytes()
                    match = re.search(rb'(?m)^guid: ([0-9a-f]{32})\s*$', meta_data)
                    if not match:
                        raise ValueError('Отсутствует стабильный GUID: ' + path)
                    guid = match[1].decode()
                    if guid in guid_paths and guid_paths[guid] != path:
                        raise ValueError('Повтор Unity GUID: ' + path)
                    guid_paths[guid] = path
                if path.endswith(('.cs', '.asmdef')) and re.search(rb'(?m)^(<<<<<<<|=======|>>>>>>>)', data):
                    raise ValueError('Остался marker конфликта: ' + path)
        except Exception as error:
            failure = str(error)

    overlay = output / 'source-overlay'
    files = []
    for path, data in sorted(current.items()):
        p = overlay / path
        p.parent.mkdir(parents=True, exist_ok=True)
        p.write_bytes(data)
        files.append({'path': path, 'sha256': sha(data), 'writers': provenance[path]})
    result = {'status': 'blocked-source-composition' if failure else 'source-composed-not-compiled-not-tested-not-promoted',
              'failure': failure, 'seed': report['sourceSetSha256'], 'sourceSetSha256': legacy.source_set_hash(current),
              'packages': packages, 'changes': changes, 'conflicts': conflicts, 'sourceFiles': files,
              'pendingPackets': [row['name'] for row in packages if row['status'] == 'not-frozen'],
              'toolSha256': sha(Path(__file__).read_bytes()), 'guidCount': len(guid_paths),
              'activeFilesWritten': False, 'unityOrCompilationOrTestsRun': False}
    (output / 'COMPOSITION.json').write_text(json.dumps(result, ensure_ascii=False, indent=2) + '\n')
    print(json.dumps({'status': result['status'], 'failure': failure, 'packets': len(packages), 'sources': len(files)}, ensure_ascii=False))


if __name__ == '__main__':
    main()
