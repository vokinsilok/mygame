#!/usr/bin/env python3
"""Compose pinned source proposals inside work only. No promotion, Unity, compilation or tests."""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path, PurePosixPath
import re
import subprocess
import tempfile


def digest(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def source_set_hash(sources: dict[str, bytes]) -> str:
    return digest('\n'.join(path + ' ' + digest(data) for path,data in sorted(sources.items())).encode('utf-8'))


def relative(value: str) -> str:
    p = PurePosixPath(value)
    if p.is_absolute() or '..' in p.parts or not p.parts:
        raise ValueError('Unsafe source path')
    return p.as_posix()


def source_target(value: str) -> str:
    value = relative(value)
    if not (value.startswith('packages/') or value.startswith('apps/unity/DevGame/Assets/')):
        raise ValueError('Target outside game source scope: ' + value)
    if not value.endswith(('.cs','.cs.meta','.asmdef','.asmdef.meta')):
        raise ValueError('Only C#, assembly definitions and their metadata are accepted: ' + value)
    return value


def patch_sections(data: bytes) -> dict[str, list[tuple[int, int, int, int, list[str]]]]:
    lines = data.decode('utf-8').splitlines(keepends=True)
    result = {}; i = 0
    while i < len(lines):
        if not lines[i].startswith('--- a/'):
            i += 1; continue
        old = lines[i][6:].rstrip('\r\n'); i += 1
        if i >= len(lines) or not lines[i].startswith('+++ b/'):
            raise ValueError('Patch needs explicit same-path file headers')
        new = lines[i][6:].rstrip('\r\n'); i += 1
        if old != new:
            raise ValueError('Rename/delete/new-file patches must be authored as explicit new sources')
        target = source_target(old)
        if target in result:
            raise ValueError('Repeated target in one patch: ' + target)
        hunks = []
        while i < len(lines) and not lines[i].startswith('--- a/'):
            match = re.match(r'^@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@', lines[i])
            if not match:
                i += 1; continue
            a, ac, b, bc = match.groups(); i += 1; body = []
            while i < len(lines) and not lines[i].startswith(('@@ ', '--- a/', 'diff --git ')):
                line = lines[i]
                if line.startswith('\\ No newline at end of file'):
                    if not body: raise ValueError('Invalid end-of-file marker')
                    body[-1] = body[-1].rstrip('\r\n')
                elif line[:1] in (' ', '+', '-'):
                    body.append(line)
                else:
                    break
                i += 1
            hunks.append((int(a), int(ac) if ac is not None else 1, int(b), int(bc) if bc is not None else 1, body))
        if not hunks: raise ValueError('No hunks for ' + target)
        result[target] = hunks
    if not result: raise ValueError('No source file sections in patch')
    return result


def exact_proposal(base: bytes, hunks: list) -> bytes:
    lines = base.decode('utf-8').splitlines(keepends=True); out = []; cursor = 0
    for start, old_count, new_start, new_count, body in hunks:
        at = start - 1 if old_count else start
        before = [line[1:] for line in body if line[0] in ' -']
        after = [line[1:] for line in body if line[0] in ' +']
        if len(before) != old_count or len(after) != new_count or at < cursor or lines[at:at+old_count] != before:
            raise ValueError('Patch does not match the pinned parent exactly')
        out.extend(lines[cursor:at])
        # The new-range position also belongs to the declared exact proposal, not a fuzzy offset.
        wanted = new_start - 1 if new_count else new_start
        if len(out) != wanted:
            raise ValueError('New hunk range differs from exact proposal')
        out.extend(after); cursor = at + old_count
    out.extend(lines[cursor:]); return ''.join(out).encode('utf-8')


def merge(ours: bytes, base: bytes, theirs: bytes, temporary_root: Path) -> bytes:
    if ours == base or ours == theirs: return theirs
    if theirs == base: return ours
    with tempfile.TemporaryDirectory(prefix='merge-', dir=temporary_root) as directory:
        directory = Path(directory)
        for name, data in [('ours', ours), ('base', base), ('theirs', theirs)]: (directory/name).write_bytes(data)
        run = subprocess.run(['git', 'merge-file', '-p', '-L', 'composed', '-L', 'pinned-parent', '-L', 'packet',
                              str(directory/'ours'), str(directory/'base'), str(directory/'theirs')], capture_output=True)
        if run.returncode != 0: raise ValueError('Three-way source conflict; requires one writer to resolve explicitly')
        return run.stdout


def compose(root: Path, plan_path: Path, output: Path) -> None:
    plan_raw = plan_path.read_bytes(); plan = json.loads(plan_raw)
    histories = {'root': {}}; current = {}; writers = {}; packages = []; input_sources = {}
    def original(path: str) -> bytes:
        if path not in input_sources: input_sources[path] = (root/path).read_bytes()
        return input_sources[path]
    def parent_value(parent: dict, path: str) -> bytes:
        return parent[path] if path in parent else original(path)
    for packet in plan['packages']:
        name = packet['name']; directory = root/'work/s4-staged'/relative(name)
        if '/' in name or name in histories: raise ValueError('Packet name is not unique')
        manifest = directory/'MANIFEST.json'
        if digest(manifest.read_bytes()) != packet['manifestSha256']: raise ValueError('Changed manifest: ' + name)
        parent_name = packet.get('parent', 'root')
        if parent_name not in histories: raise ValueError('Parent must precede packet: ' + name)
        parent = histories[parent_name]; proposal = dict(parent); changes = {}
        for row in packet.get('sources', []):
            source = directory/relative(row['path']); target = source_target(row['target']); data = source.read_bytes()
            if digest(data) != row['sha256']: raise ValueError('Changed source: ' + name + '/' + row['path'])
            if (root/target).exists() or target in parent:
                raise ValueError('A new-source copy cannot overwrite an existing source: ' + target)
            if target in changes: raise ValueError('Repeated new source: ' + target)
            changes[target] = (b'', data)
        for patch in packet.get('patches', []):
            raw = (directory/relative(patch['path'])).read_bytes()
            if digest(raw) != patch['sha256']: raise ValueError('Changed patch: ' + name)
            patch_parent_name = patch.get('parent', parent_name)
            if patch_parent_name not in histories: raise ValueError('Unknown patch parent: ' + patch_parent_name)
            patch_parent = histories[patch_parent_name]; sections = patch_sections(raw)
            targets = {source_target(row['path']): row for row in patch['targets']}
            if len(targets) != len(patch['targets']) or set(targets) != set(sections):
                raise ValueError('Patch targets do not equal declared pinned targets: ' + name)
            for target, hunks in sections.items():
                if target in changes: raise ValueError('Split repeated target into explicit sequential packets: ' + target)
                base = parent_value(patch_parent, target); row = targets[target]
                if digest(base) != row['baselineSha256']: raise ValueError('Changed parent baseline: ' + name + ':' + target)
                data = exact_proposal(base, hunks)
                if digest(data) != row['proposedSha256']: raise ValueError('Proposed hash differs: ' + name + ':' + target)
                changes[target] = (base, data)
        for target, (base, data) in changes.items():
            proposal[target] = data
            if not base and target in current and current[target] != data:
                raise ValueError('Two writers created different new sources: ' + target)
            ours = current.get(target, base)
            try: current[target] = merge(ours, base, data, output)
            except ValueError as error:
                candidates = [row for row in plan.get('resolutions', []) if row['packet'] == name and row['target'] == target]
                if len(candidates) != 1: raise ValueError(name + ':' + target + ': ' + str(error)) from None
                resolution = candidates[0]
                if (digest(base), digest(ours), digest(data)) != (resolution['baseSha256'], resolution['oursSha256'], resolution['theirsSha256']):
                    raise ValueError('Changed conflict inputs: ' + target)
                patch_path = relative(resolution['patch'])
                if not patch_path.startswith('work/s4-staged/source-resolutions/') or not patch_path.endswith('.patch'):
                    raise ValueError('Resolution must be an explicit staged source patch')
                raw = (root/patch_path).read_bytes(); sections = patch_sections(raw)
                if digest(raw) != resolution['patchSha256'] or set(sections) != {target}:
                    raise ValueError('Changed resolution patch: ' + target)
                resolved = exact_proposal(ours, sections[target])
                if digest(resolved) != resolution['resolvedSha256']: raise ValueError('Changed resolved source: ' + target)
                current[target] = resolved
            writers.setdefault(target, []).append(name)
        histories[name] = proposal
        packages.append({'name': name, 'manifestSha256': packet['manifestSha256'], 'parent': parent_name, 'changedSources': len(changes)})
        for checkpoint in plan.get('checkpoints', []):
            if checkpoint['after'] != name: continue
            if checkpoint['name'] in histories or source_set_hash(current) != checkpoint['sourceSetSha256']:
                raise ValueError('Changed composed checkpoint: ' + checkpoint['name'])
            histories[checkpoint['name']] = dict(current)
    # Every script/assembly definition is paired with preserved/new Unity metadata.
    for path in current:
        if path.endswith(('.cs','.asmdef')) and path+'.meta' not in current and not (root/(path+'.meta')).is_file():
            raise ValueError('Missing script metadata: ' + path)
    guid_paths = {}
    for path, data in current.items():
        if not path.endswith(('.cs.meta','.asmdef.meta')): continue
        match = re.search(rb'(?m)^guid: ([0-9a-f]{32})\s*$', data)
        if not match: raise ValueError('Invalid Unity GUID metadata: ' + path)
        guid = match[1].decode()
        if guid in guid_paths and guid_paths[guid] != path: raise ValueError('Duplicate GUID in source overlay')
        guid_paths[guid] = path
    overlay = output/'source-overlay'; records = []
    for path, data in sorted(current.items()):
        target = overlay/path; target.parent.mkdir(parents=True, exist_ok=True); target.write_bytes(data)
        records.append({'path': path, 'sha256': digest(data), 'bytes': len(data), 'writers': writers[path]})
    report = {'status': 'source-proposals-composed-not-promoted-not-compiled-not-tested', 'planSha256': digest(plan_raw),
              'sourceSetSha256':source_set_hash(current),
              'packages': packages, 'sourceFiles': records, 'baseFiles': [{'path': path, 'sha256': digest(data)} for path,data in sorted(input_sources.items())],
              'overlappingTargets': {path:names for path,names in writers.items() if len(names)>1},
              'resolutions': plan.get('resolutions', []),
              'guidCheck': 'overlay-only; no active project GUID scan', 'activeFilesWritten': False,
              'unityOrCompilationOrTestsRun': False}
    (output/'COMPOSITION.json').write_text(json.dumps(report, ensure_ascii=False, indent=2)+'\n')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--root', type=Path, default=Path.cwd()); parser.add_argument('--plan', type=Path, required=True)
    parser.add_argument('--output', type=Path, required=True); args = parser.parse_args()
    root = args.root.resolve(); allowed = (root/'work/s4-staged/composed').resolve(); output = args.output.resolve()
    if not (root/'CURRENT.md').is_file() or not output.is_relative_to(allowed) or output == allowed:
        raise SystemExit('Output must be a new child of work/s4-staged/composed')
    output.mkdir(parents=True, exist_ok=False)
    try: compose(root, args.plan.resolve(), output)
    except Exception as error:
        (output/'COMPOSITION_FAILED.json').write_text(json.dumps({'status':'source-compose-failed','reason':str(error),
            'activeFilesWritten':False,'compilationOrTestsRun':False},ensure_ascii=False,indent=2)+'\n')
        raise SystemExit('Source composition stopped: ' + str(error))
    print(json.dumps({'sourceComposition':str(output/'COMPOSITION.json'),'activeFilesWritten':False,'compiledOrTested':False}))
