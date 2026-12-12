#!/usr/bin/env python3
"""Изготавливает только изолированный S4 rebase. Active никогда не пишет."""
from pathlib import Path
import collections
import hashlib
import importlib.util
import json
import re
import subprocess
import sys
sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
STAGE = ROOT/'work/s4-staged'
SEED = STAGE/'composed/source-03'
S4 = STAGE/'CompositionNext/source-21'
PINS = ROOT/'work/s3-t3-integration/candidate-65-ui-focus-reflow/source-pins.json'
EXPECTED65 = '672b501f32f6d147688a331c053a043b69f9ef6f8652e8f183598d0c29503322'
EXPECTED4 = '82b36e8b57640cd2c338a75db0e3d571e58fc3ef7a3b1b77f980a284df8b8fc7'

def sha(data): return hashlib.sha256(data).hexdigest()
def jread(p): return json.loads(p.read_bytes())
def relative(p): return str(p.relative_to(ROOT))
def save(path,data):
    p=HERE/path;p.parent.mkdir(parents=True,exist_ok=True);p.write_bytes(data)
def jwrite(path,value): save(path,(json.dumps(value,ensure_ascii=False,indent=2)+'\n').encode())
spec=importlib.util.spec_from_file_location('s4_legacy_exact_helpers',STAGE/'assemble_sources.py')
legacy=importlib.util.module_from_spec(spec);spec.loader.exec_module(legacy)

def invert(hunks):
    return [(b,bc,a,ac,[('+' if line[0]=='-' else '-' if line[0]=='+' else ' ')+line[1:] for line in body]) for a,ac,b,bc,body in hunks]

def inverse_context(data,hunks):
    """Exact full-context inverse; no ignored/changed context or whitespace.
    Used only to reconstruct a historical blob. Its whole-file SHA must equal
    the independently pinned Root41 SHA before it can become a merge base.
    """
    lines=data.decode().splitlines(keepends=True)
    for _,_,_,_,body in reversed(hunks):
        before=[x[1:] for x in body if x[0] in ' -']
        after=[x[1:] for x in body if x[0] in ' +']
        positions=[i for i in range(len(lines)-len(after)+1) if lines[i:i+len(after)]==after]
        if len(positions)==1:
            at=positions[0];lines[at:at+len(after)]=before
            continue
        # Sibling edits may split unchanged hunk context. Exact changed runs
        # remain individually recoverable; accept only unique byte-identical
        # sequences and require the final whole-file Root41 SHA independently.
        runs=[];run=[]
        for line in body+[' ']:
            if line[0] in '+-':run.append(line)
            elif run:runs.append(run);run=[]
        for run in reversed(runs):
            old=[x[1:] for x in run if x[0]=='-']
            new=[x[1:] for x in run if x[0]=='+']
            if not new:raise ValueError('Cannot locate a pure-deletion inverse without its full context')
            places=[i for i in range(len(lines)-len(new)+1) if lines[i:i+len(new)]==new]
            if len(places)!=1:raise ValueError('Exact inverse changed run is missing or ambiguous')
            at=places[0];lines[at:at+len(new)]=old
    return ''.join(lines).encode()

def prepare():
    assert HERE == ROOT/'work/s4-integration/rebase65'
    assert sha(PINS.read_bytes())==EXPECTED65
    pins=jread(PINS);assert len(pins)==621
    assert all((ROOT/p).is_file() and sha((ROOT/p).read_bytes())==h for p,h in pins.items()), 'CURRENT65_DRIFT'
    current=jread(S4/'COMPOSITION.json');historical=jread(SEED/'COMPOSITION.json');plan=jread(STAGE/'COMPOSITION_PLAN-04.json')
    sources={r['path']:(S4/'source-overlay'/r['path']).read_bytes() for r in current['sourceFiles']}
    assert len(sources)==248 and all(sha(sources[r['path']])==r['sha256'] for r in current['sourceFiles'])
    assert legacy.source_set_hash(sources)==EXPECTED4
    seed={r['path']:(SEED/'source-overlay'/r['path']).read_bytes() for r in historical['sourceFiles']}
    assert len(seed)==122 and all(sha(seed[r['path']])==r['sha256'] for r in historical['sourceFiles'])
    assert legacy.source_set_hash(seed)==historical['sourceSetSha256']
    existing={t for t in sources if (ROOT/t).is_file()}
    supplemental={t:sha((ROOT/t).read_bytes()) for t in sorted(existing) if t not in pins}
    if (HERE/'supplemental-current65-pins.json').exists():
        assert jread(HERE/'supplemental-current65-pins.json')==supplemental,'SUPPLEMENTAL_CURRENT_DRIFT'
    else:jwrite('supplemental-current65-pins.json',supplemental)
    bases={r['path']:{'sha256':r['sha256'],'pinSource':relative(SEED/'COMPOSITION.json')+'#baseFiles'} for r in historical['baseFiles']}
    for t in existing-bases.keys():
        first=next(r for r in current['changes'] if r['target']==t)
        bases[t]={'sha256':first['before'],'pinSource':relative(S4/'COMPOSITION.json')+'#changes:first:'+first['packet']}
    names={Path(t).name for t in existing};blobs={};patches=[]
    def blob(data,origin): blobs.setdefault(sha(data),(data,origin))
    for t,data in seed.items(): blob(data,{'file':relative(SEED/'source-overlay'/t)})
    for t in existing: blob((ROOT/t).read_bytes(),{'file':t,'matchedSource65':True})
    for directory in sorted(STAGE.iterdir()):
        if not directory.is_dir() or directory.name in ('CompositionNext','composed'):continue
        for name in sorted(names):
            for p in sorted(directory.rglob(name)):
                if p.is_file():blob(p.read_bytes(),{'file':relative(p)})
    # Only declared, hash-pinned historical patches and the two first-consumer
    # patch sets are used in historical recovery. No unrelated HANDOFF reads.
    for pack in plan['packages']:
        for record in pack['patches']:
            path=STAGE/pack['name']/record['path'];data=path.read_bytes();assert sha(data)==record['sha256']
            patches.append({'file':relative(path),'sha256':sha(data),'targets':record['targets'],'sections':legacy.patch_sections(data),'kind':'plan','packet':pack['name']})
    for record in plan['resolutions']:
        path=ROOT/record['patch'];data=path.read_bytes();assert sha(data)==record['patchSha256']
        patches.append({'file':relative(path),'sha256':sha(data),'targets':[{'path':record['target'],'baselineSha256':record['oursSha256'],'proposedSha256':record['resolvedSha256']}],'sections':legacy.patch_sections(data),'kind':'resolution','packet':record['packet']})
    for name in ('WorldHost','LiveProfiles'):
        meta=jread(STAGE/name/'COMPOSE_BASELINES.json')
        path=STAGE/name/meta.get('patch','integration.patch');data=path.read_bytes()
        # Patch bytes are pinned by the package manifest consumed by source21.
        manifest_path=STAGE/name/'MANIFEST.json';manifest_raw=manifest_path.read_bytes()
        declared=next(x['manifestSha256'] for x in current['packages'] if x['name']==name)
        assert sha(manifest_raw)==declared
        assert sha(data) in manifest_raw.decode(), 'PATCH_NOT_IN_IMMUTABLE_MANIFEST '+name
        rows=[{'path':r['path'],'baselineSha256':r['baseline_sha256'],'proposedSha256':r['proposed_sha256']} for r in meta['targets'] if r.get('baseline_sha256')]
        patches.append({'file':relative(path),'sha256':sha(data),'targets':rows,'sections':legacy.patch_sections(data),'kind':'first-consumer','packet':name})
    # Recover directly from exact proposed/parent edges first.
    changed=True
    while changed:
        changed=False
        for p in patches:
            for row in p['targets']:
                t=row['path'];before=row['baselineSha256'];after=row['proposedSha256']
                if t not in existing: continue
                for start,end,hunks,operation in ((after,before,invert(p['sections'][t]),'exact-inverse'),(before,after,p['sections'][t],'exact-forward')):
                    if end in blobs or start not in blobs:continue
                    try: result=legacy.exact_proposal(blobs[start][0],hunks)
                    except ValueError:continue
                    assert sha(result)==end, 'DECLARED_PATCH_SHA_DIFFERS '+t
                    blob(result,{'operation':operation,'inputSha256':start,'patch':p['file'],'patchSha256':p['sha256']});changed=True
    missing=[]
    for t in sorted(existing):
        wanted=bases[t]['sha256']
        if wanted not in blobs and t in seed:
            data=seed[t];steps=[]
            # Source03 may contain sibling changes, so undo the explicit final
            # resolution and reverse package edits preserving all exact context.
            for p in reversed([x for x in patches if x['kind'] in ('plan','resolution')]):
                targets=[r for r in p['targets'] if r['path']==t]
                if not targets:continue
                if p['packet']=='TerritoryServerUI' and p['kind']=='plan' and Path(t).name=='S1Dedicated.cs':continue
                before=sha(data)
                try: data=inverse_context(data,p['sections'][t])
                except ValueError as e:steps.append({'patch':p['file'],'unavailable':str(e)});break
                steps.append({'patch':p['file'],'patchSha256':p['sha256'],'inputSha256':before,'outputSha256':sha(data),'operation':'exact-context-or-unique-change-runs-inverse'})
            if sha(data)==wanted:blob(data,{'operation':'root41-reconstruction','seedFile':relative(SEED/'source-overlay'/t),'seedSha256':sha(seed[t]),'steps':steps,'mandatoryResultPin':wanted})
        if wanted not in blobs:missing.append({'target':t,**bases[t],'attemptedSHA':sha(data),'steps':steps})
    if missing:
        jwrite('MISSING_BASES.json',missing);raise SystemExit('MISSING_EXACT_BASE: '+', '.join(x['target'] for x in missing))
    records=[];conflicts=[]
    for t,theirs in sorted(sources.items()):
        record={'target':t,'before65SHA':pins.get(t,supplemental.get(t)),'s4Source21SHA':sha(theirs),'includedIn621Source65Pins':t in pins}
        if t not in existing:
            assert not (ROOT/t).exists();result=theirs;record.update(classification='NEW',baseSHA=None,basis='Отсутствует в active65; bytes и Unity metadata сохранены из source21.')
        else:
            ours=(ROOT/t).read_bytes();base,origin=blobs[bases[t]['sha256']]
            save(Path('preimages')/t,ours);save(Path('bases')/t,base)
            record.update(baseSHA=sha(base),basePinSource=bases[t]['pinSource'],baseRecovery=origin,classification='exact-base-change' if ours==base else '3way-change')
            if ours==base:result=theirs;record['basis']='before65 совпадает с точной до-S4 базой; применена только подтверждённая S4 дельта.'
            else:
                where=HERE/'merge-inputs'/t;where.mkdir(parents=True,exist_ok=True)
                for name,data in [('base',base),('ours',ours),('theirs',theirs)]: (where/name).write_bytes(data)
                command=['git','merge-file','--diff3','-p','-L','S3-Mac65','-L','Root41-exact-base','-L','S4-source21',str(where/'ours'),str(where/'base'),str(where/'theirs')]
                run=subprocess.run(command,capture_output=True);assert run.returncode>=0
                if run.returncode:
                    save(Path('conflicts')/(t+'.txt'),run.stdout);conflicts.append(t)
                    resolved=HERE/'resolutions'/t
                    if not resolved.is_file():result=None
                    else:
                        result=resolved.read_bytes();assert b'<<<<<<<' not in result and b'>>>>>>>' not in result
                        decision=jread(HERE/'resolutions'/(t+'.json'))
                        assert (decision['baseSHA'],decision['oursSHA'],decision['theirsSHA'],decision['resolvedSHA'])==(sha(base),sha(ours),sha(theirs),sha(result))
                        record['resolution']=decision
                    record['basis']='Содержательный конфликт: адресное разрешение с точными base/ours/theirs SHA.'
                else:result=run.stdout;record['basis']='Трёхстороннее объединение точной исторической базы/S3-Mac65/S4-source21; конфликтов текста нет.'
        record['afterSHA']=sha(result) if result is not None else None
        if result is not None:save(Path('source-overlay')/t,result)
        records.append(record)
    counts=dict(collections.Counter(x['classification'] for x in records))
    complete=all(x['afterSHA'] for x in records)
    report={'status':'source-rebased-not-compiled-not-tested-not-integrated' if complete else 'requires-explicit-conflict-resolutions','activeSource65PinFile':relative(PINS),'activeSource65PinFileSHA':EXPECTED65,'activeSource65Files':len(pins),'s4Source21SHA':EXPECTED4,'s4Files':len(sources),'classifications':counts,'conflictTargets':conflicts,'unresolvedTargets':[x['target'] for x in records if not x['afterSHA']],'targets':records,'activeFilesWritten':0,'unityOrCompilationOrTestsRun':False}
    if complete:report['sourceSetSHA']=legacy.source_set_hash({x['target']:(HERE/'source-overlay'/x['target']).read_bytes() for x in records})
    report['supplementalCurrent65Pins']={'file':'supplemental-current65-pins.json','sha256':sha((HERE/'supplemental-current65-pins.json').read_bytes()),'count':len(supplemental),'note':'Три current файла вне 621 build65 inputs; exact frozen-before подтверждён отдельно. Это не расширяет build65 compilation claims.'}
    report['compatibilityDeltas']=[{'target':'apps/unity/DevGame/Assets/DevGame/S1/Server/S3WorldServer.cs','kind':'new-explicit-compatibility-change-beyond-pure-three-way','method':'S3MainThreadLane.WaitAsync(TimeSpan,CancellationToken)','consumer':'S4DurableWorldFramesServer.RunS4DurableWorldFrame','contract':['Использует существующий FIFO ticket path Mac65; 8ms frame budget и publication fence неизменны.','Timeout отменяет тот же ticket через linked token; возвращает false без ownership. Нет Task.WhenAny и осиротевшего acquire.','Внешняя lifetime cancellation пробрасывает OperationCanceledException.','Grant и cancel линейризуются существующим TrySetResult/TrySetCanceled; grant победил — возвращает true, владелец обязан вызвать Release. Cancel победил — ticket не получает permit и отбрасывается очередью.','Infinite timeout поддержан; прочий отрицательный timeout отклоняется.'],'verification':'Только source inspection; timeout/cancel/Release race и компиляция требуют T4.'}]
    jwrite('REBASE.json',report)
    print(json.dumps({k:v for k,v in report.items() if k not in ('targets','conflictTargets')},ensure_ascii=False,indent=2))
    print('CONFLICTS',*[str(Path(t).name) for t in conflicts])

if __name__=='__main__':prepare()
