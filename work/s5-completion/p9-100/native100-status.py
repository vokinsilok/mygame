from pathlib import Path
import argparse,hashlib,json
ap=argparse.ArgumentParser();ap.add_argument('record',nargs='?');ap.add_argument('--case',choices=['native100-p9-r1','native100-p9-r2','native100-p9-r3','native100-p9-r4','native100-p9-r5','native100-p9-r6','native100-p9-r7','native100-p9-r8','native100-p9-r9','native100-p9-r10','native100-p9-r11'],default='native100-p9-r9');a=ap.parse_args()
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion'/a.case;S=R/'work/s3-t3-stand/stands/t4-world-migration-r1/private'
lines=[l for l in(D/'native.log').read_text(errors='replace').splitlines()if l.startswith('S4 native evidence: ')];assert len(lines)==1;N=Path(lines[0].split(': ',1)[1]);assert N.parent==S and not N.is_symlink();p=N/'status.json'
if not p.exists():print('{"status":"WAITING_FOR_FIRST_GAME_FRAME"}');raise SystemExit(0)
raw=p.read_bytes();s=json.loads(raw);q={k:s.get(k)for k in ['sequence','status','complete','ready','application_focused','avatar_ready','arrival_selection_allowed','life','money','shots','last_weapon_operation','last_weapon_result','weapon_action','weapon_template','weapon_bolt','weapon_chamber','action_ends','p9_projection']};q['current_position']=s.get('current_position');q['p9Inventory']=[i for i in s.get('inventory',[])if i['template']in(33,34,35)];q['directory']=str(N);q['sourceSha256']=hashlib.sha256(raw).hexdigest()
if a.record:
 assert a.record.replace('-','').isalnum()and len(a.record)<48;out=D/('KEYBOARD-'+a.record+'.json');assert not out.exists();out.write_text(json.dumps(q,indent=2)+'\n')
print(json.dumps(q,ensure_ascii=False))
