#!/usr/bin/env python3
"""Pin completed S4 source packets; never edits active sources or executes their code."""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import re


SHA = re.compile(r'^[0-9a-f]{64}$')


def sha(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def artifact_pins(root: Path, packet: Path, manifest: dict) -> dict[Path, str]:
    pins = {}
    def add(path, digest):
        if not isinstance(path, str) or not isinstance(digest, str) or not SHA.fullmatch(digest): return
        p = Path(path)
        if not p.is_absolute(): p = root/p if path.startswith(('work/', 'apps/', 'packages/', 'docs/', 'agents/')) else packet/p
        p = p.resolve()
        if p in pins and pins[p] != digest: raise ValueError('Conflicting manifest pins: ' + str(p))
        pins[p] = digest
    def walk(value, hint=None):
        if isinstance(value, dict):
            if 'sha256' in value: add(value.get('path', hint), value['sha256'])
            for key, child in value.items():
                if isinstance(child, str) and ('/' in key or '.' in key): add(key, child)
                walk(child, key if '/' in key or '.' in key else None)
        elif isinstance(value, list):
            for child in value: walk(child)
    walk(manifest); return pins


def normalize_targets(value) -> list:
    if isinstance(value, dict): value = [dict(row, path=path) for path,row in value.items()]
    result = []
    for row in value:
        before = row.get('baseline_sha256', row.get('baselineSha256', row.get('sha256')))
        after = row.get('proposed_sha256', row.get('proposedSha256', row.get('proposed_after_sha256')))
        if not isinstance(before, str) or not SHA.fullmatch(before) or not isinstance(after, str) or not SHA.fullmatch(after):
            raise ValueError('Missing exact baseline/proposal SHA: ' + str(row.get('path')))
        result.append({'path':row['path'], 'baselineSha256':before, 'proposedSha256':after})
    return result


def packet(root: Path, name: str, metadata=None, parent='root', extra=()) -> dict:
    folder = root/'work/s4-staged'/name; manifest = folder/'MANIFEST.json'; document = json.loads(manifest.read_bytes())
    pins = artifact_pins(root, folder, document)
    def pinned(path: Path) -> str:
        actual = sha(path)
        if pins.get(path.resolve()) != actual: raise ValueError('Missing/changed declared artifact: ' + str(path.relative_to(root)))
        return actual
    item = {'name':name, 'manifestSha256':sha(manifest), 'parent':parent, 'sources':[], 'patches':[]}
    mapping = document.get('copy_mapping')
    sources = sorted(folder/path for path in mapping) if mapping is not None else sorted((folder/'source').rglob('*'))
    for source in sources:
        if not source.is_file() or not source.name.endswith(('.cs','.cs.meta','.asmdef','.asmdef.meta')): continue
        if source.is_symlink(): raise ValueError('New-source symlink is not accepted')
        rel = source.relative_to(folder/'source').as_posix()
        if mapping is not None: target = mapping[source.relative_to(folder).as_posix()]
        elif rel.startswith('Assets/'): target = 'apps/unity/DevGame/' + rel
        elif rel.startswith('packages/'): target = rel
        else: raise ValueError('Unknown new-source mapping: ' + name + ':' + rel)
        item['sources'].append({'path':source.relative_to(folder).as_posix(), 'target':target, 'sha256':pinned(source)})
    def add_patch(path, targets, patch_parent):
        p = folder/path
        headers = set(re.findall(r'^--- a/(.+)$', p.read_text(), flags=re.MULTILINE))
        if isinstance(targets, list): targets = [row for row in targets if row['path'] in headers]
        item['patches'].append({'path':path,'sha256':pinned(p),'parent':patch_parent,'targets':normalize_targets(targets)})
    if metadata == 'world':
        d=json.loads((folder/'PATCH_BASELINES.json').read_bytes()); add_patch('integration.patch',d['targets'],parent)
    elif metadata == 'population':
        d=json.loads((folder/'integration-targets.json').read_bytes()); add_patch('integration.patch',d['targets'],parent)
    elif metadata == 'seating':
        d=json.loads((folder/'BASELINES.json').read_bytes()); add_patch('integration.patch',d['files'],parent)
    elif metadata == 'zone':
        inputs={row['path']:row['sha256'] for row in document['input_sha256']}
        targets=[]
        for target in document['patch_targets']:
            suffix = target.split('apps/unity/DevGame/',1)[1]
            proposed=folder/'proposed'/suffix
            targets.append({'path':target,'baseline_sha256':inputs[target],'proposed_sha256':pinned(proposed)})
        add_patch('integration.patch',targets,parent)
    elif metadata == 'ui': add_patch('integration.patch',document['patch']['targets'],parent)
    elif metadata == 'compose':
        d=json.loads((folder/'COMPOSE_BASELINES.json').read_bytes())
        if d['parent'] != parent: raise ValueError('Unexpected parent: '+name)
        add_patch(d.get('patch','integration.patch'),d['targets'],parent)
    elif metadata is not None: raise ValueError('Unknown packet metadata scheme')
    for metadata_name in extra:
        d=json.loads((folder/metadata_name).read_bytes()); add_patch(d['patch'],d['targets'],d['parent'])
    return item


if __name__ == '__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--root',type=Path,default=Path.cwd());parser.add_argument('--output',type=Path,required=True)
    args=parser.parse_args();root=args.root.resolve();out=args.output.resolve();scope=(root/'work/s4-staged').resolve()
    if not (root/'CURRENT.md').is_file() or out.parent != scope or out.exists():
        raise SystemExit('Output must be a new plan JSON directly inside work/s4-staged')
    specs=[('Territories',None,'root',()),('Vehicles',None,'root',()),('WorldIntegration','world','root',()),
        ('VehiclePhysics',None,'root',()),('VehicleSeating','seating','root',()),('ZonePopulation','population','root',()),
        ('ZoneEvents',None,'root',()),('ZoneMechanics','zone','root',()),('WorldStreaming',None,'root',()),
        ('WorldClimate',None,'root',()),('WorldContent',None,'root',()),('TerritoryUI','ui','root',()),
        ('VehicleAuthority','compose','WorldIntegration',()),('TerritoryServerUI','compose','WorldIntegration',()),
        ('CatalogMerge','compose','ZonePopulation',('ZONE_FACTORY_BASELINES.json','ZONE_EQUIPMENT_BASELINES.json'))]
    packets=[packet(root,*spec) for spec in specs]
    plan={'format':'devgame-s4-source-composition-v1','mode':'source-proposals-only-no-promotion-no-build-no-tests','packages':packets}
    out.write_text(json.dumps(plan,ensure_ascii=False,indent=2)+'\n')
    print(json.dumps({'sourcePlan':str(out),'packages':len(packets),'activeFilesWritten':False}))
