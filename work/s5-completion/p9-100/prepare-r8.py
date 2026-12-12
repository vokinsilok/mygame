from pathlib import Path
import hashlib,json
R=Path('/Users/vokinsilok/DevGame/work/s5-completion');old=R/'gameplay-probe100.py';s=old.read_text();a="{'bank-quote', 'bank-transfer', 'spawn-select', 'service-quote', 'storage'}";assert s.count(a)==1;s=s.replace(a,"{'bank-quote', 'bank-transfer', 'spawn-select', 'service-quote', 'storage', 'shop-quote', 'shop-buy'}")
a="            sample = await command(wire_sequence, payload, step_until - time.monotonic())";assert a in s;s=s.replace(a,"            print('S4 native begin: ' + step['id'] + ' ' + str(wire_sequence), flush=True)\n"+a,1)
p=R/'gameplay-probe100-shop-busy.py';assert not p.exists();p.write_text(s)
oldcase=R/'native100-p9-r7';D=R/'native100-p9-r8';assert not D.exists();D.mkdir(mode=0o700);q=json.loads((oldcase/'route.json').read_text());q['route_id']='s5_v100_p9_purchase_load_fire_r8';steps=[];replay=None
skip={'outsideEastFence','southOfFence','gateApproach','enterSouthGate','approachTrader'}
for x in q['steps']:
 if x['id']in skip:continue
 if x.get('action')in ['shop-quote','shop-buy']:x['retry_busy']=True
 if x['id']=='replayShot1':
  replay=x;replay['aim']={'$ref':'shot1.response.sent_aim'};replay['expect'].update({'shots':2,'weapon_bolt':2,'weapon_chamber':1});continue
 if x.get('action')=='Fire':x.pop('aim',None)
 if x['id']=='ownerP9Ads':x['expect']={'p9_projection.aiming':True,'owner_aim_projection.camera_forward.y':{'$gte':.4}}
 steps.append(x)
 if x['id']=='shot2':steps.append(replay)
q['steps']=steps;p=D/'route.json';p.write_text(json.dumps(q,ensure_ascii=False,indent=2)+'\n');p.chmod(0o600);plan=json.loads((oldcase/'PLAN.json').read_text());plan['steps']=len(steps);plan['cause']='R7 reached trader and quote11335; explicit world-busy refused purchase with no cost/item. Retry only exact busy8x/same op. ReplayShot1 after Shot2 so real owner ack transition is fresh; same sent_aim. Physical Up-arrow before ADS, shots use actual current camera forward.';(D/'PLAN.json').write_text(json.dumps(plan,indent=2)+'\n');(D/'run.py').write_text((oldcase/'run.py').read_text().replace('native100-p9-r7','native100-p9-r8').replace('gameplay-probe100.py','gameplay-probe100-shop-busy.py'))
for name in ['collect-native100.py','native100-status.py']:
 p=R/'p9-100'/name;s=p.read_text().replace("'native100-p9-r7'","'native100-p9-r7','native100-p9-r8'",1)
 if name=='native100-status.py':s=s.replace("default='native100-p9-r7'","default='native100-p9-r8'")
 p.write_text(s)
s=(R/'p9-100/keyboard-driver100.js').read_text().replace('native100-p9-r7','native100-p9-r8')
a="""async function phase(sequence,seconds){
 const deadline=Date.now()+seconds*1000;
 while(Date.now()<deadline){const v=await read();if(v.s.sequence===sequence&&!v.s.complete)return v;if(v.s.sequence>sequence)throw new Error('MANUAL_PHASE_PASSED');await pause(100);}
 throw new Error('MANUAL_PHASE_NOT_REACHED');
}"""
b="""async function phase(name,seconds){
 const deadline=Date.now()+seconds*1000;
 while(Date.now()<deadline){const log=(await fs.readFile(base+'/native.log','utf8')).split('\\n');const prefix='S4 native begin: '+name+' ';const line=log.findLast(x=>x.startsWith(prefix));const sequence=line?Number(line.slice(prefix.length)):null;const v=await read();if(sequence!==null&&v.s.sequence===sequence&&!v.s.complete)return v;if(sequence!==null&&v.s.sequence>sequence)throw new Error('MANUAL_PHASE_PASSED_'+name);await pause(100);}
 throw new Error('MANUAL_PHASE_NOT_REACHED_'+name);
}""";assert a in s;s=s.replace(a,b)
s=s.replace("if(v.s.sequence!==sequence)throw new Error('KEY_ACTION_LEFT_MANUAL_WINDOW');","if(v.s.sequence!==(await phase(sequence,1)).s.sequence)throw new Error('KEY_ACTION_LEFT_MANUAL_WINDOW');")
s=s.replace('phase(29,',"phase('keyboardLoadAndReload1',").replace(",'t',29)",",'t','keyboardLoadAndReload1')").replace(",'r',29)",",'r','keyboardLoadAndReload1')").replace('phase(33,',"phase('keyboardAim',").replace('phase(42,',"phase('keyboardLoadAndReload2',").replace(",'t',42)",",'t','keyboardLoadAndReload2')").replace(",'r',42)",",'r','keyboardLoadAndReload2')")
s=s.replace("await sky.click({app,x:800,y:500,mouse_button:'right',duration:8});", "await sky.press_key({app,key:'Up',duration:.6});await sky.get_app_state({app});\nif((await read()).s.owner_aim_projection?.camera_forward?.y<.4)throw new Error('PHYSICAL_UPWARD_AIM_NOT_REACHED');\nawait sky.click({app,x:800,y:500,mouse_button:'right',duration:8});")
(R/'p9-100/keyboard-driver100-r8.js').write_text(s)
s=(R/'p9-100/weather-native100.py').read_text().replace('native100-p9-r7','native100-p9-r8');a=s.index(" print('WORLD100_READY_NO_PLAYERS;");b=s.index(" with (D/'parent.log').open",a)
s=s[:a]+""" rec.marker(v,'world')
 z=json.loads(rec.pg(v,'world',"SELECT convert_from(payload,'UTF8') FROM devgame_world.entities WHERE server_id='"+v['server']+"' AND kind='s3-zone' AND NOT tombstone"));assert z['ServerId']==v['server']and z.get('Active')is None,'WEATHER_NOT_CLEAR'
 result['weatherClearBeforeAdmission']=True;result['priorNaturalEmissionSamplesSha256']=H(R/'work/s5-completion/native100-p9-r7/WEATHER-SAMPLES.json');print('WORLD100_CLEAR_READY; START_ONE_NATIVE_OWNER_R8',flush=True)
"""+s[b:];s=s.replace('NATIVE100_R7_PID','NATIVE100_R8_PID');(R/'p9-100/native100-r8-coordinator.py').write_text(s)
print('R8 prepared steps',len(steps))
