const fs = await import('node:fs/promises');
const base='/Users/vokinsilok/DevGame/work/s5-completion/native100-p9-r7';
const lines=(await fs.readFile(base+'/native.log','utf8')).split('\n');
const marker=lines.find(x=>x.startsWith('S4 native evidence: '));
if(!marker)throw new Error('NATIVE_DIRECTORY_NOT_READY');
const native=marker.slice('S4 native evidence: '.length);
if(!/^\/Users\/vokinsilok\/DevGame\/work\/s3-t3-stand\/stands\/t4-world-migration-r1\/private\/native-[a-f0-9]{32}$/.test(native))throw new Error('OWNED_NATIVE_PATH_REQUIRED');
const install=JSON.parse(await fs.readFile('/Users/vokinsilok/DevGame/work/s5-completion/launcher-install100/INSTALL.json','utf8'));
const app=install.tree+'/DevGameS4.app';
const pause=ms=>new Promise(r=>setTimeout(r,ms));
async function read(){
 const raw=await fs.readFile(native+'/status.json','utf8');const s=JSON.parse(raw);
 if(Date.now()/1000-s.unix_seconds>2||s.life!==0||s.weapon_template!==33||!s.p9_projection?.owner_ready||s.failure)throw new Error('CURRENT_LIVE_P9_OWNER_REQUIRED');
 return {s,raw};
}
async function phase(sequence,seconds){
 const deadline=Date.now()+seconds*1000;
 while(Date.now()<deadline){const v=await read();if(v.s.sequence===sequence&&!v.s.complete)return v;if(v.s.sequence>sequence)throw new Error('MANUAL_PHASE_PASSED');await pause(100);}
 throw new Error('MANUAL_PHASE_NOT_REACHED');
}
async function record(name,s,raw){
 const crypto=await import('node:crypto');
 const data={kind:'actual_Sky_keyboard_and_native_owner_ack',name,sequence:s.sequence,frame:s.frame,unix:s.unix_seconds,last_weapon_operation:s.last_weapon_operation,last_weapon_result:s.last_weapon_result,weapon_template:s.weapon_template,weapon_bolt:s.weapon_bolt,weapon_chamber:s.weapon_chamber,action_ends:s.action_ends,p9:s.p9_projection,inventory:s.inventory.filter(i=>[33,34,35].includes(i.template)),statusSha256:crypto.createHash('sha256').update(raw).digest('hex')};
 await fs.writeFile(base+'/KEYBOARD-'+name+'.json',JSON.stringify(data,null,2)+'\n',{flag:'wx',mode:0o600});nodeRepl.write('KEYBOARD_ACK '+name+' '+s.last_weapon_operation);
}
async function key(name,key,sequence){
 const before=(await phase(sequence,3)).s.last_weapon_operation;
 await sky.press_key({app,key,duration:.25});await sky.get_app_state({app});
 const deadline=Date.now()+9000;
 while(Date.now()<deadline){const v=await read();if(v.s.sequence!==sequence)throw new Error('KEY_ACTION_LEFT_MANUAL_WINDOW');
  if(v.s.last_weapon_operation&&v.s.last_weapon_operation!==before){if(v.s.last_weapon_result===2)throw new Error('GAME_REJECTED_'+name);if(v.s.last_weapon_result===1){await record(name,v.s,v.raw);return;}}
  await pause(100);
 }
 throw new Error('FRESH_KEY_ACK_TIMEOUT_'+name);
}
await phase(29,8);
// Arm the existing focus/release guard, then use the real configured default keys.
await sky.press_key({app,key:'Return',duration:.25});await sky.get_app_state({app});await pause(200);
await key('load1','t',29);await key('load2','t',29);await key('reload1','r',29);
await phase(33,24);
await sky.press_key({app,key:'Return',duration:.25});await sky.get_app_state({app});await pause(200);
await sky.click({app,x:800,y:500,mouse_button:'right',duration:8});await sky.get_app_state({app});
nodeRepl.write('AIM_HOLD_RELEASED; the actual engine capture between the two manual windows must prove ADS separately.');
await phase(42,16);
await sky.press_key({app,key:'Return',duration:.25});await sky.get_app_state({app});await pause(200);
await key('load3','t',42);await key('load4','t',42);await key('reload2','r',42);
nodeRepl.write('SIX_ACTUAL_KEYBOARD_ACTIONS_HAVE_FRESH_OWNER_ACKS; durable audit and native frames remain required.');
