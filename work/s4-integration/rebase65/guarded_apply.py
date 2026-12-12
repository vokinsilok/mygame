#!/usr/bin/env python3
"""Root: guarded source apply; default only reads and validates. No Unity/build/tests."""
from pathlib import Path
import argparse,hashlib,json,os,re,subprocess,sys
D=Path(__file__).resolve().parent
R=D.parents[2]
def sha(data):return hashlib.sha256(data).hexdigest()
def read(p):return json.loads(p.read_bytes())
def assert_equal(value,expected,message):
    if value!=expected:raise SystemExit(message)
def inspect():
    report=read(D/'REBASE.json')
    assert_equal(report['unresolvedTargets'],[],'UNRESOLVED_CONFLICTS')
    assert_equal(report['status'],'source-rebased-not-compiled-not-tested-not-integrated','REPORT_NOT_READY')
    pinned=R/report['activeSource65PinFile'];assert_equal(sha(pinned.read_bytes()),report['activeSource65PinFileSHA'],'PINFILE_DRIFT')
    pins=read(pinned);assert_equal(len(pins),621,'EXPECTED_621_INPUTS')
    supplemental=D/report['supplementalCurrent65Pins']['file'];assert_equal(sha(supplemental.read_bytes()),report['supplementalCurrent65Pins']['sha256'],'SUPPLEMENTAL_PINFILE_DRIFT');pins.update(read(supplemental))
    drift=[p for p,h in pins.items() if not (R/p).is_file() or (R/p).is_symlink() or sha((R/p).read_bytes())!=h]
    if drift:raise SystemExit('ACTIVE_BEFORE_DRIFT: '+', '.join(drift))
    overlay=D/'source-overlay';actual={str(p.relative_to(overlay)) for p in overlay.rglob('*') if p.is_file()}
    rows=report['targets'];assert_equal(len(rows),248,'EXPECTED_248_TARGETS');assert_equal(actual,{x['target'] for x in rows},'OVERLAY_TARGET_SET_DIFFERS')
    data={}
    for row in rows:
        target=row['target'];path=Path(target)
        assert not path.is_absolute() and '..' not in path.parts
        assert target.startswith(('apps/unity/DevGame/Assets/','packages/com.devgame.')) and target.endswith(('.cs','.asmdef','.cs.meta','.asmdef.meta'))
        data[target]=(overlay/target).read_bytes();assert_equal(sha(data[target]),row['afterSHA'],'AFTER_DRIFT '+target)
        if row['classification']=='NEW':
            if (R/target).exists():raise SystemExit('NEW_ALREADY_EXISTS '+target)
            assert_equal(row['s4Source21SHA'],row['afterSHA'],'NEW_CHANGED_FROM_SOURCE21 '+target)
        else:
            assert_equal(sha((R/target).read_bytes()),row['before65SHA'],'TARGET_BEFORE_DRIFT '+target)
            assert_equal(sha((D/'preimages'/target).read_bytes()),row['before65SHA'],'PREIMAGE_DRIFT '+target)
            assert_equal(sha((D/'bases'/target).read_bytes()),row['baseSHA'],'BASE_DRIFT '+target)
        if re.search(rb'(?m)^(<<<<<<<|\|\|\|\|\|\|\||=======|>>>>>>>)',data[target]):raise SystemExit('CONFLICT_MARKERS '+target)
        if target.endswith(('.cs','.asmdef')) and target+'.meta' not in actual and not (R/(target+'.meta')).is_file():raise SystemExit('MISSING_META '+target)
    source_set=sha('\n'.join(t+' '+sha(b) for t,b in sorted(data.items())).encode())
    assert_equal(source_set,report['sourceSetSHA'],'SOURCESET_DRIFT')
    # Inspect only authored source trees; no Library/cache/bin/obj/vendor scan.
    paths=['apps/unity/DevGame/Assets']+[str(p.relative_to(R)) for p in (R/'packages').iterdir() if p.is_dir() and p.name.startswith('com.devgame.')]
    files=subprocess.run(['rg','--files',*paths,'-g','*.meta'],cwd=R,capture_output=True,text=True,check=True).stdout.splitlines()
    guids={}
    for t in files:
        if t in data:continue
        m=re.search(rb'(?m)^guid: ([0-9a-f]{32})\s*$',(R/t).read_bytes())
        if m:guids.setdefault(m[1].decode(),[]).append(t)
    overlay_guids=[]
    for t,b in data.items():
        if not t.endswith('.meta'):continue
        m=re.search(rb'(?m)^guid: ([0-9a-f]{32})\s*$',b)
        if not m:raise SystemExit('INVALID_META '+t)
        guid=m[1].decode()
        if guid in guids:raise SystemExit('GUID_COLLISION '+t+' '+', '.join(guids[guid]))
        guids[guid]=[t];overlay_guids.append(guid)
    return report,data,{'sourceSetSHA':source_set,'targets':248,'activePinsExact':len(pins),'existingPreimagesExact':sum(x['classification']!='NEW' for x in rows),'newSource21BytesExact':sum(x['classification']=='NEW' for x in rows),'preservedNewGuids':len(overlay_guids),'conflictMarkers':0,'activeWrites':0,'compileOrGameOrTests':False}

def main():
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('--execute',action='store_true');parser.add_argument('--expected-report-sha');args=parser.parse_args()
    report,data,summary=inspect()
    if not args.execute:print(json.dumps(summary,ensure_ascii=False,indent=2));return
    # Only gameplay Root executes this after reviewing the exact concrete report.
    if not args.expected_report_sha:raise SystemExit('Root must pin --expected-report-sha for execution')
    assert_equal(sha((D/'REBASE.json').read_bytes()),args.expected_report_sha,'REPORT_SHA_NOT_APPROVED_BY_INTEGRATOR')
    changes=[]
    for target,content in sorted(data.items()):
        destination=R/target;destination.parent.mkdir(parents=True,exist_ok=True)
        temporary=destination.with_name(destination.name+'.s4-rebase-pending')
        if temporary.exists():raise SystemExit('UNEXPECTED_TEMPFILE '+str(temporary))
        with temporary.open('xb') as stream:stream.write(content);stream.flush();os.fsync(stream.fileno())
        os.replace(temporary,destination)
        changes.append({'target':target,'afterSHA':sha(content)})
    receipt={'status':'source-applied-not-compiled-not-tested','reportSHA':args.expected_report_sha,'sourceSetSHA':report['sourceSetSHA'],'applied':changes,'activeWrites':len(changes)}
    (D/'APPLY_RECEIPT.json').write_text(json.dumps(receipt,ensure_ascii=False,indent=2)+'\n')
    print(json.dumps({'status':receipt['status'],'activeWrites':len(changes),'sourceSetSHA':report['sourceSetSHA']},ensure_ascii=False,indent=2))
if __name__=='__main__':main()
