"""One real society-ready ordinary shot; wallet fee derives sealed before, never a fixed basic wallet."""
import asyncio
import hashlib
import json
import math
import os
import stat
from pathlib import Path
import struct
import time
import uuid


def health(s):
    m=s.get('medical',{})
    if not(s.get('life')==0 and s.get('sleeping') is False and s.get('blood')==5000 and m.get('shock')==m.get('pain')==0
           and m.get('body_health')==[40,100,80,60,60,80,80] and m.get('body_bleeding')==[0]*7 and m.get('fractures')==m.get('stabilized_fractures')==0):
        raise ValueError('HEALTHY_ORDINARY_BEFORE_SHOT_OR_OBSERVER')


async def run_phase(e,route,proposal,checkpoints,reviewed,geometry,core):
    need=e.require;shooter,victim=route.actors[2],route.actors[3];clients={}
    state={'status':'IN_PROGRESS','fire_attempts':0,'shot_commit_observed':False,'victim_dead_observed':False,'proof':[],'frames':[],
           'accepted_shots_prior':1,'new_script_intents_max':1,'global_accepted_cap':2,'diagnostic_not_default_or_perf':True,'PNG_bytes':0,'corpse_DTO_or_Count_observed':False,'corpse_rendererlist_observed':False,'root_unique_corpse_UID_fee_receipts_required':True,'human_frame_review_pending':True}
    def live():route.live()
    def persist():
        raw=json.dumps(state,ensure_ascii=False,allow_nan=False);need(len(raw.encode())<=65536,'CORPSE_PROGRESS64K');e.native.write_private(route.evidence/'corpse-progress.json',state)
    async def snap(a,label,alive=True):
        live();s=await a.command({'kind':'snapshot'},label);live()
        need(s['owner_public_id']==checkpoints[a.ordinal]['public_id']==a.owner and type(s.get('owner_client_id')) is int and s['owner_client_id']>=0
             and clients.get(a.ordinal,s['owner_client_id'])==s['owner_client_id'],'EXACT_CURRENT_ORDINARY_OWNER')
        clients[a.ordinal]=s['owner_client_id']
        if alive:health(s)
        return s
    async def pair(label):
        result=await asyncio.gather(snap(shooter,label+'-2'),snap(victim,label+'-3'),return_exceptions=True)
        for x in result:
            if isinstance(x,BaseException):raise x
        need(clients[2]!=clients[3],'DISTINCT_ACTUAL_CLIENTS');return result
    async def walk(a,points,label):
        for n,(x,z) in enumerate(points):live();await a.move(x,z,label+'-'+str(n),tolerance=.35);live()
    async def ui(action,label,uid):
        await shooter.command({'kind':'menu','menu':'inventory'},label+'-menu')
        await shooter.command({'kind':'ui-button','button_name':'item:'+uid,'label':'Карабин'},label+'-actual-card')
        before=await snap(shooter,label+'-before')
        s=await shooter.command({'kind':'ui-button','button_name':'action:'+action,'label':'Взять в руки' if action=='TakeInHands' else 'Убрать из рук','expect_ack':True},label+'-ordinary-UI')
        op=s.get('response',{}).get('operation');need(s['status']=='ui_action_confirmed' and s['response'].get('owner_action_ack') is True and op!=before['last_action_operation']
             and str(uuid.UUID(op))==op and s['last_action_operation']==op and s['last_action_result']==1,'FRESH_REAL_HANDS_UI_ACK')
        state['proof'].append({'UI_action':action,'item':uid,'actual_owner_ACK_operation':op});persist();await shooter.refresh(label+'-own-readback')
    def inside(v,box):return all(box['min'][k]<=v[k]<=box['max'][k] for k in ('x','y','z'))
    async def physics_trace(offset,identity,deadline,operation):
        path=route.physics_log;marker=b'S3_QA_PHYSICS_TRACE '
        hashes={key:hashlib.sha256(('s3-qa-physics-v1:'+route.values['run_id']+':'+key+':'+value).encode()).hexdigest()
                for key,value in (('world',route.values['server']),('actor',checkpoints[2]['character_id']),('target',checkpoints[3]['character_id']),('operation',operation))}
        while time.monotonic()<=deadline:
            live();fd=os.open(path,os.O_RDONLY|os.O_NOFOLLOW)
            with os.fdopen(fd,'rb') as stream:
                info=os.fstat(stream.fileno());need(stat.S_ISREG(info.st_mode) and stat.S_IMODE(info.st_mode)==0o600 and info.st_uid==os.getuid() and info.st_nlink==1
                     and (info.st_dev,info.st_ino)==identity and offset<=info.st_size<=offset+256*1024,'CURRENT_OWN_PHYSICS_LOG_WINDOW256K');stream.seek(offset);raw=stream.read(256*1024+1)
            lines=[line for line in raw[:raw.rfind(b'\n')+1].splitlines() if marker in line]
            if lines:
                need(len(lines)==1 and len(lines[0])<=16384,'EXACTLY_ONE_ACTUAL_PHYSICS_TRACE16K');line=lines[0];row=json.loads(line.split(marker,1)[1])
                state['physics_trace']={'source_log':str(path),'offset_before_fire':offset,'raw_log_line':line.decode('utf-8'),'raw_log_line_sha256':hashlib.sha256(line).hexdigest(),
                    'bound_operation':operation,'production_operation_hash_matches':row.get('operation_hash')==hashes['operation'],'row':row,'straight_ray_is_not_actual_hit_or_wire_ACK':True};persist()
                e.native.write_private(route.evidence/'physics-trace.json',state['physics_trace'])
                need(not row.get('diagnostic_error') and row.get('purpose')=='devgame-s3-qa-v1' and row.get('kind')=='launch_first_collider_readonly_v1' and row.get('protocol')==204
                     and row.get('read_only') is True and row.get('runtime_ballistics_proof') is False and row.get('run_hash')==hashlib.sha256(('s3-qa-physics-run-v1:'+route.values['run_id']).encode()).hexdigest()
                     and all(row.get(key+'_hash')==value for key,value in hashes.items()) and row.get('shooter',{}).get('authoritative_server_component') is True
                     and row.get('target',{}).get('authoritative_server_component') is True,'UNKNOWN_OR_WRONG_OPERATION_PHYSICS_DIAGNOSTIC_STOP_NO_MORE_FIRE')
                need(time.monotonic()<=deadline,'PHYSICS_TRACE_INSIDE_SAME_DEATH10S');return row
            await asyncio.sleep(.05)
        raise ValueError('PHYSICS_TRACE_NOT_OBSERVED_SAME_DEATH10S')
    persist()
    try:
        for i in (2,3):
            await route.actors[i].refresh('fresh-pristine-before');need(core(e.inventory(route.actors[i].view))==core(checkpoints[i]['items'],True),'FULL_BASELINE_NATIVE_VISIBLE_ITEMS')
        need(not any(x['template'] in (28,29) for x in e.inventory(victim.view)),'TARGET_NO_ARMOR_HELMET')
        rifles=[x for x in e.inventory(shooter.view) if x['template']==1 and x['parent']==str(uuid.UUID(int=0))]
        need(len(rifles)==1 and rifles[0]['slot'] in (0,1,9) and not any(x['slot']==1 and x['id']!=rifles[0]['id'] for x in e.inventory(shooter.view)),'ONE_EXISTING_ORDINARY_RIFLE')
        rifle_uid=rifles[0]['id']
        if rifles[0]['slot']!=9:await ui('TakeInHands','normal-owned-rifle-hands',rifle_uid)
        for i in (3,2):await walk(route.actors[i],reviewed['normal_walk_routes'][str(i)],'ordinary-shot-parking-'+str(i))
        await asyncio.sleep(.75);first=await pair('stationary-before');await asyncio.sleep(.25);shots=await pair('fresh-final-pair')
        for i,a,b in zip((2,3),first,shots):
            need(math.dist([a['current_position'][k] for k in ('x','y','z')],[b['current_position'][k] for k in ('x','y','z')])<=.05,'BOTH_ACTUALLY_STATIONARY')
            need(inside(b['current_position'],geometry['foot_bounds'][str(i)]),'ACTUAL_FEET_IN_ROOT_STATIC_APPROVED_ENVELOPE')
        identity={'run_name':route.args.run,'run_id':route.values['run_id'],'server_id':route.values['server'],'public_ids':{str(i):checkpoints[i]['public_id'] for i in (2,3)}}
        aim=proposal.propose(*shots,identity)
        eye=shots[0]['owner_aim_projection']['server_eye_position'];shoulder={k:eye[k]-(.205 if k=='y' else 0) for k in ('x','y','z')}
        need(all(inside(v,geometry['clear_ray_envelope']) for v in (shoulder,aim['base_muzzle'],aim['nominal_origin'],aim['head_target'])),'ACTUAL_SHOULDER_MUZZLE_HEAD_INSIDE_STATIC_QUERY_ENVELOPE')
        need(shots[0]['shots']==0 and shots[1]['shots']==0,'NEW_SESSION_NO_NEW_DIAGNOSTIC_SHOTS')
        await shooter.refresh('fresh-loaded-rifle')
        rows=e.inventory(shooter.view);rifle=e.find(rows,lambda x:x['id']==rifle_uid and x['slot']==9,'REAL_EXISTING_RIFLE_HANDS')
        mag=e.find(rows,lambda x:x['template']==2 and x['parent']==rifle_uid,'REAL_OWNED_ATTACHED_MAGAZINE')
        ammo=e.find(rows,lambda x:x['template']==3 and x['parent']==mag['id'] and x['quantity']>=2,'LOADED_AMMO_AT_LEAST_TWO')
        before=core(rows);count=sum(x['quantity'] for x in rows if x['template'] in (3,32));op=reviewed['diagnostic_operation'];need(op=='4d19bd7c-42a6-4d12-a769-80fb73709a84','FIXED_REVIEWED_ADDITIONAL_DIAGNOSTIC_OPERATION')
        need(shots[0]['last_weapon_operation']!=op,'FRESH_NOT_OLD_OWNER_WEAPON_OPERATION')
        # Refresh actual own snapshots again after the read-only inventory request; never reuse an old aim packet.
        final=await pair('immediately-before-one-fire');aim=proposal.propose(*final,identity)
        for i,s,previous in zip((2,3),final,shots):
            need(s['shots']==0 and inside(s['current_position'],geometry['foot_bounds'][str(i)]) and math.dist([s['current_position'][k] for k in ('x','y','z')],[previous['current_position'][k] for k in ('x','y','z')])<=.05,'FINAL_NO_PRIOR_SHOT_STILL_STATIONARY_INSIDE_STATIC_PROOF')
        need(final[0]['last_weapon_operation']!=op,'FINAL_OWNER_WEAPON_OPERATION_FRESH')
        eye=final[0]['owner_aim_projection']['server_eye_position'];shoulder={k:eye[k]-(.205 if k=='y' else 0) for k in ('x','y','z')}
        need(all(inside(v,geometry['clear_ray_envelope']) for v in (shoulder,aim['base_muzzle'],aim['nominal_origin'],aim['head_target'])),'FINAL_ACTUAL_RAY_WITHIN_ROOT_STATIC_ENVELOPE')
        yaw=final[0]['owner_aim_projection']['yaw_degrees'];v=aim['normalized_aim'];horizontal=math.hypot(v['x'],v['z'])
        need(type(yaw) in (int,float) and math.isfinite(yaw) and math.isfinite(horizontal) and horizontal>0,'FINITE_FRESH_OWNER_YAW_AND_HORIZONTAL_AIM')
        need((math.sin(math.radians(yaw))*v['x']+math.cos(math.radians(yaw))*v['z'])/horizontal>=.5,'FRESH_OWNER_YAW_DOT_MATCHES_EXISTING_SERVER_FIRE_CONDITION')
        info=route.physics_log.stat();trace_offset=info.st_size;trace_identity=(info.st_dev,info.st_ino)
        e.native.isolated.private_write(e.native.isolated.run_path(route.args.run)/'private/corpse-postmiss-fire-4d19bd7c.once.json',json.dumps({'operation':op,'output':str(route.evidence)}))
        state.update(fire_attempts=1,fire_operation=op,aim_proposal=aim,fire_outcome_uncertain=True);persist()
        s=await shooter.command({'kind':'fire','operation':op,'owner_nv_commit':True,'aim':aim['normalized_aim']},'ONE-real-ordinary-fire')
        state['native_fire_result']={key:s.get(key) for key in ('sequence','unix_seconds','status','shots','last_weapon_operation','last_weapon_result','response')};persist()
        r=s.get('response',{});need(s['status']=='fire_commit_observed' and r.get('operation')==op and r.get('owner_NV_observed') is True and r.get('owner_NV_result')==1
             and r.get('shot_commit_observed') is True and r.get('ack_observed') is False and s['shots']==1 and s['last_weapon_operation']==op and s['last_weapon_result']==1,'ACTUAL_OWNER_NV_ONE_SHOT_COMMIT_NOT_WIRE_HIT_ACK')
        state.update(shot_commit_observed=True,fire_outcome_uncertain=False);persist()
        deadline=min(time.monotonic()+10,route.work_deadline);dead=None
        await physics_trace(trace_offset,trace_identity,deadline,op)
        await shooter.refresh('actual-shot-items')
        after=core(e.inventory(shooter.view));expected=dict(before)
        expected[rifle_uid]=list(expected[rifle_uid]);expected[mag['id']]=list(expected[mag['id']]);expected[ammo['id']]=list(expected[ammo['id']])
        for uid,amount in ((rifle_uid,.05),(mag['id'],.02)):
            current=struct.unpack('<f',bytes.fromhex(expected[uid][5]))[0];expected[uid][5]=struct.pack('<f',max(0,current-struct.unpack('<f',struct.pack('<f',amount))[0])).hex()
        expected[ammo['id']][3]-=1
        need(after==expected and sum(x['quantity'] for x in e.inventory(shooter.view) if x['template'] in (3,32))==count-1 and e.money(shooter.view)==checkpoints[2]['money'],'ONE_AMMO_WEAR_OLD_UIDS_PERSONAL_WALLET_EXACT')
        state['new_ammo_wear_observed']=True;state['ammo_before']=count;state['ammo_after']=count-1;persist()
        while True:
            need(time.monotonic()<=deadline,'TARGET_DEATH10S_NO_SECOND_SHOT');v=await snap(victim,'fresh-own-target-death',False)
            need(time.monotonic()<=deadline,'TARGET_DEATH10S_AFTER_AWAIT')
            state['last_target']={k:v.get(k) for k in ('sequence','unix_seconds','life','money','inventory_count','current_position','medical')};persist()
            if v['life']==2 and v['medical']['body_health'][0]==0 and v['money']==checkpoints[3]['money']-checkpoints[3]['money']//20 and v.get('inventory_count')==0 and v.get('inventory')==[]:dead=v;break
            await asyncio.sleep(.1)
        state.update(victim_dead_observed=True,dead_position=dead['current_position'],target_wallet_after=dead['money'],expected_fee=checkpoints[3]['money']//20);persist()
        await ui('StowHands','normal-stow-for-corpse-view',rifle_uid)
        current=core(e.inventory(shooter.view));expected[rifle_uid][1]=1;need(current==expected and not any(x['slot']==9 for x in e.inventory(shooter.view)),'ORDINARY_STOW_ONLY_LEGITIMATE_SLOT_CHANGE')
        await shooter.command({'kind':'menu','menu':'close'},'world-corpse-view')
        for view in ('front','side','back'):
            await walk(shooter,reviewed['corpse_walk_routes'][view],'ordinary-corpse-'+view)
            manual=reviewed['manual_camera_seconds'];need(type(manual) is int and 1<=manual<=29,'BOUNDED_ORDINARY_CAMERA_WINDOW')
            e.native.write_private(route.evidence/'camera-window.json',{'view':view,'seconds':manual,'instruction':'Root camera mouse/titlebar focus only; no draw/fire/respawn/loot','target_dead_position':dead['current_position']})
            before_manual=await snap(shooter,'before-camera-window-'+view)
            w=await shooter.command({'kind':'manual','seconds':manual},'ROOT-camera-only-'+view);need(w['status']=='manual_window_complete','MANUAL_WINDOW_COMPLETED_NO_HIGHER_SEQUENCE')
            own=await snap(shooter,'camera-position-'+view);need(own['shots']==1 and own['weapon_template']==0,'ONE_SHOT_EMPTY_HANDS_DURING_MANUAL_CAMERA')
            need(math.dist([own['current_position'][k] for k in ('x','y','z')],[before_manual['current_position'][k] for k in ('x','y','z')])<=.25,'CAMERA_ONLY_MANUAL_WINDOW_NO_BODY_WALK')
            camera=own['owner_aim_projection'];delta=[dead['current_position'][k]+(.35 if k=='y' else 0)-camera['camera_position'][k] for k in ('x','y','z')];length=math.sqrt(sum(x*x for x in delta))
            dot=sum(delta[n]*camera['camera_forward'][k] for n,k in enumerate(('x','y','z')))/length;need(math.isfinite(dot) and dot>=.85,'ACTUAL_OWN_CAMERA_FACES_GROUND_BODY_POINT')
            c=await shooter.command({'kind':'capture'},'actual-corpse-'+view);meta=c.get('capture',{});name=meta.get('file','')
            need(c['status']=='capture_written' and meta.get('actual_screen_readback') is True and meta.get('owner_ready_at_capture') is True and meta.get('avatar_camera_present') is True
                 and meta.get('graphics_device')=='Metal' and meta.get('focused_at_capture') is True and Path(name).name==name and name.endswith('.png'),'ACTUAL_FOCUSED_OWNER_METAL_CORPSE_FRAME')
            path=shooter.directory/name;size=path.stat().st_size;state['PNG_bytes']+=size;need(0<size<=32*1024*1024 and state['PNG_bytes']<=128*1024*1024,'REAL_PNG_CAP128M')
            with path.open('rb') as f:need(hashlib.file_digest(f,'sha256').hexdigest()==meta['sha256'],'ACTUAL_PNG_SHA')
            state['frames'].append({'view':view,'capture':meta,'file':str(path),'camera_ground_target_dot':dot,'actual_owner_camera':camera,'corpse_source_link_inference_only':True,'human_Base_fallback_no_doublemesh_review_pending':True});persist()
        await shooter.refresh('final-shot-UIDs');need(core(e.inventory(shooter.view))==expected,'FINAL_SHOOTER_WEAR_AMMO_AND_STOW_EXACT')
        final=await snap(shooter,'final-shooter');v=await snap(victim,'final-target-dead',False)
        need(final['shots']==1 and v['shots']==0 and v['life']==2 and v['inventory']==[] and v['money']==dead['money'],'FINAL_NEW_INTENT_CAP1_PRIOR_ACCEPTED1_NO_RESPAWN_NO_LOOT')
        state['status']='NATIVE_POSTMISS_ONE_DIAGNOSTIC_DEAD_FRAMES_ROOT_TYPED_ART_PENDING';persist();return state
    except Exception as error:state['failure']=e.code(error);persist();raise
