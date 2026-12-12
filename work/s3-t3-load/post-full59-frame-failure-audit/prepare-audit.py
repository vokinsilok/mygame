from pathlib import Path
import json,hashlib,re
r=Path('/Users/vokinsilok/DevGame');p=r/'work/s3-t3-stand/stands/t3-load-meshy-r1/private';b=p/'retake-capture-5e0e357a4f52473f8e0593b3092dd77c';a=p/'retake-capture-166e441d230e4f9fba5af70d7d7ea50f';s=r/'work/s3-t3-load/t3-load-meshy-r1-20261110-005700-0d61469b/summary.json';j=json.loads(s.read_text());d=Path(__file__).resolve().parent;sha=lambda x:hashlib.sha256(x.read_bytes()).hexdigest()
cs=[]
for c in j['clients']:
 q=c['cancelled_terminal']
 if not q:continue
 src=Path(c['native_directory'])/'control.json';v=json.loads(src.read_text());assert v['sequence']==q['sequence'] and v.get('operation')==q.get('operation');dest=d/('control-%02d.json'%c['ordinal']);dest.write_bytes(src.read_bytes());cs.append({'ordinal':c['ordinal'],'path':str(dest),'sha256':sha(dest)})
(d/'cancelled-control-manifest.json').write_text(json.dumps(cs,indent=2)+'\n')
food=sum(v['confirmedUseCount'] for c in j['clients'] for v in c['supply_use_acks'].values() if v['Template']==9);water=sum(v['confirmedUseCount']*250 for c in j['clients'] for v in c['supply_use_acks'].values() if v['Template']==10);depl=sum(v['first_preWaterMl']==250 for c in j['clients'] for v in c['supply_use_acks'].values() if v['Template']==10);uids=json.loads((a/'decoded-current-baseline.json').read_text())['scoped_unique_item_uids'];print('totals',food,water,depl,uids,'cancelled',len(cs))
src=r/'work/s3-t3-load/post-full54-network-failure-audit/Program.cs';code=src.read_text().replace('retake-capture-0f54780257e240ec8f15ff5bf468e055',b.name).replace('retake-capture-587b1ec094d842d983e2b8e075f91fac',a.name)
code=re.sub(r'(var b=Read\(B\+"decoder-input.json",\")[a-f0-9]{64}',lambda m:m[1]+sha(b/'decoder-input.json'),code)
code=re.sub(r'(var a=Read\(A\+"decoder-input.json",\")[a-f0-9]{64}',lambda m:m[1]+sha(a/'decoder-input.json'),code)
code=re.sub(r'var summary=Read\(R\+"/work/s3-t3-load/[^\"]+/summary.json","[a-f0-9]{64}"\);',lambda m:'var summary=Read("'+str(s)+'","'+sha(s)+'");',code)
code=code.replace('t3-load-meshy-r1-20261109-211529-fa502904',s.parent.name)
x=code.index('  // R5 current50 cancelled terminal');y=code.index('  Need(JToken.DeepEquals(Items(expected)',x)
code=code[:x]+'''  // Cancelled terminal effects do not receive capacity credit. No cancelled item actions in this run.
  var proof=client["cancelled_terminal"] as JObject;
  if(proof!=null){
   var raw=Read((string)proof["path"],(string)proof["sha256"]);Need((bool)proof["caller_cancelled"]&&(int)raw["sequence"]==(int)proof["sequence"]&&(bool)raw["complete"]&&string.IsNullOrEmpty((string)raw["failure"]),"EXACT_CANCELLED_TERMINAL");
   Need((string)raw["purpose"]=="devgame-s3-qa-v1"&&(int)raw["protocol"]==204&&(string)raw["run_id"]==(string)a["run_id"]&&(string)raw["server_id"]==(string)a["server_id"]&&(string)raw["owner_public_id"]==original.PublicCharacterId,"CANCELLED_IDENTITY");
   var manifest=JArray.Parse(File.ReadAllText(R+"/work/s3-t3-load/post-full59-frame-failure-audit/cancelled-control-manifest.json"));var row=manifest.Single(x=>(int)x["ordinal"]==o);var control=Read((string)row["path"],(string)row["sha256"]);
   Need((int)control["sequence"]==(int)proof["sequence"]&&(string)control["expected_owner"]==(string)client["owner_public_id"],"EXACT_CONTROL_OWNER_SEQUENCE");
   if((string)proof["kind"]=="wait")Need((string)raw["status"]=="wait_complete"&&(string)control["kind"]=="wait","CANCELLED_WAIT");
   else if((string)proof["kind"]=="snapshot")Need(o>=45&&o<=49&&string.IsNullOrEmpty((string)client["owner_public_id"])&&(int)proof["sequence"]==0&&(string)control["kind"]=="snapshot"&&(string)raw["status"]=="snapshot_ready","ONLY_CANCELLED_INITIAL_SNAPSHOT_45_49");
   else {Need((string)proof["kind"]=="request"&&(string)control["kind"]=="request"&&new[]{"view","spawn-select"}.Contains((string)control["action"]),"ONLY_CANCELLED_READ_OR_OWN_ARRIVAL");Need((string)control["operation"]==(string)proof["operation"]&&(string)raw["server_packet"]["operation"]==(string)proof["operation"]&&new[]{"response_received","response_error"}.Contains((string)raw["status"]),"MATCHED_CANCELLED_REQUEST");}
  }
'''+code[y:]
code=code.replace('food==6&&water==2750&&uses==17&&handsOnly==0&&depletedWater==3',f'food=={food}&&water=={water}&&uses=={food+water//250}&&handsOnly==0&&depletedWater=={depl}').replace('2112',str(uids)).replace('ROOT54_NETWORK_RATE_FAIL','ROOT59_FRAME_FAIL').replace('food6 water2750ml uses17',f'food{food} water{water}ml uses{food+water//250}')
(d/'Program.cs').write_text(code);(d/'ConsumptionAudit.csproj').write_bytes((r/'work/s3-t3-load/post-full56-ramp-action-failure-audit/ConsumptionAudit.csproj').read_bytes());(d/'source-inputs.json').write_text(json.dumps({'donor':{'path':str(src),'sha256':sha(src)},'before':sha(b/'decoder-input.json'),'after':sha(a/'decoder-input.json'),'summary':sha(s),'program':sha(d/'Program.cs'),'cancelled_manifest':sha(d/'cancelled-control-manifest.json')},indent=2)+'\n')
