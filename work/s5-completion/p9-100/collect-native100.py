from pathlib import Path
import argparse,hashlib,json
R=Path('/Users/vokinsilok/DevGame');S=R/'work/s3-t3-stand/stands/t4-world-migration-r1/private'
a=argparse.ArgumentParser();a.add_argument('case',choices=['native100-p9-r1','native100-p9-r2','native100-p9-r3','native100-p9-r4','native100-p9-r5','native100-p9-r6','native100-p9-r7','native100-p9-r8','native100-p9-r9','native100-p9-r10','native100-p9-r11','native100-p9-r12','native100-p9-observer-r1','native100-p9-restore-r1','native100-p9-restore-r2','native100-p9-restore-r3']);o=a.parse_args();D=R/'work/s5-completion'/o.case
H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
lines=[l for l in(D/'native.log').read_text(errors='replace').splitlines()if l.startswith('S4 native evidence: ')];assert len(lines)==1;N=Path(lines[0].split(': ',1)[1]);assert N.parent==S and not N.is_symlink();summary=json.loads((N/'summary.json').read_text());frames=[]
for step in summary['steps']:
 if not step['passed'] and 'observed_sha256'not in step:continue
 p=N/step['evidence'];assert H(p)==step['observed_sha256'];x=json.loads(p.read_text())
 if step['kind']=='capture'and step['passed']:
  c=x['capture'];q=N/c['file'];assert c['actual_screen_readback']and H(q)==c['sha256'];frames.append({'step':step['id'],'path':str(q),'sha256':H(q)})
client=summary['client'];stopped=client['native_exit_code']==0 or (client.get('launch_wrapper_exit_code')==0 and client.get('registered_game_pid')and client.get('registered_game_process_gone')and not client.get('registered_game_forced_stop'))
complete=summary['route_complete']and all(x['passed']for x in summary['steps'])and client['lease_cleanup_confirmed']and stopped
proof={'status':'BOUNDED_NATIVE100_ROUTE_COMPLETE_REQUIRES_IMAGE_AND_DURABLE_AUDIT'if complete else 'FAILED_PARTIAL_NATIVE100_RETAINED','directory':str(N),'summarySha256':H(N/'summary.json'),'finished':complete,'steps':len(summary['steps']),'failure':summary.get('failure'),'frames':frames,'nativeExitStatusKnown':client['native_exit_code']is not None,'fullS5Acceptance':False};out=D/'RESULT.json';assert not out.exists();out.write_text(json.dumps(proof,indent=2)+'\n');print(json.dumps(proof),flush=True);raise SystemExit(0 if complete else 1)
