"""Two admitted owners, existing helmet and four owned held items; never Use/Save/fire."""
import hashlib
import json
import math
from pathlib import Path
import time
import uuid

HELD=((9,'Food','Еда'),(10,'Water','Вода'),(11,'Bandage','Бинт'),(12,'Medkit','Малый меднабор'))


async def run_phase(e,route,base,checkpoints,reviewed,item_core):
    need=e.require;subject,observer=route.actors[47],route.actors[48]
    need(reviewed.get('execution_ready') is True and set(route.actors)=={47,48} and not route.args.headless,'ONLY_REVIEWED_TWO_RENDERED_OWNERS')
    state={'status':'IN_PROGRESS','proof':[],'frames':[],'PNG_bytes':0,'uncertain_stage':None,'restoration_pending':False,
           'new_purchases':0,'new_shots':0,'Use_or_Save':False,'all_five_held_verified':False,
           'RepairKit':{'status':'PENDING_SEPARATE_CONFIRMED_OWNER','owner_ref':None},'human_art_review_pending':True,'typed_Origin_XP_after':'ROOT_REQUIRED'}
    clients={};profiles={};original={i:item_core(e.inventory(a.view)) for i,a in route.actors.items()}
    wallet={i:e.money(a.view) for i,a in route.actors.items()};uids={}
    for template,name,label in (*HELD,(29,'Helmet','Шлем'),(1,'Rifle','Карабин К-1')):
        rows=[r for r in e.inventory(subject.view) if r['template']==template and r['parent']=='00000000-0000-0000-0000-000000000000']
        need(len(rows)==1 and rows[0]['quantity']>=1,'ONE_EXISTING_ROOT_ITEM_'+name.upper());uids[name]=rows[0]['id']
    need(wallet=={47:9720,48:9985} and len(original[47])==20 and len(original[48])==17,'SEALED_20_17_OWNED_BASELINE')
    need(original[47][uids['Rifle']][1]==9 and all(original[47][uids[n]][1]==0 for n in ('Helmet',*(n for _,n,_ in HELD))),'INITIAL_RIFLE_HANDS_OTHER_ITEMS_STORAGE')
    def live():route.live();need(time.monotonic()<=route.work_deadline,'HEAD_HANDS_WORK480')
    def persist():
        raw=json.dumps(state,ensure_ascii=False,allow_nan=False);need(len(raw.encode())<=65536,'PROGRESS64K')
        e.native.write_private(route.evidence/'head-hands-progress.json',state)
    async def snap(a,label):
        live();s=await a.command({'kind':'snapshot'},label);live();base.health(s)
        need(s['owner_public_id']==a.owner==checkpoints[a.ordinal]['public_id'] and s['shots']==0,'OWN_HEALTHY_NO_NEW_SHOT')
        cid=s.get('owner_client_id');need(type(cid) is int and cid>=0 and clients.get(a.ordinal,cid)==cid,'ACTUAL_OWNER_CLIENT_BINDING');clients[a.ordinal]=cid
        p=s.get('owner_profile',{});need(p.get('loaded') is True and p.get('publicId')==a.owner and p.get('scope') and isinstance(p.get('data'),dict),'VALIDATED_OWN_PROFILE_LOADED')
        need(profiles.get(a.ordinal,p['data'])==p['data'],'NO_PROFILE_SAVE_OR_CHANGE');profiles[a.ordinal]=p['data'];return s
    def exact(transient=True):
        for i,a in route.actors.items():
            current=item_core(e.inventory(a.view));need(set(current)==set(original[i]) and e.money(a.view)==wallet[i],'NO_UID_WALLET_CHANGE')
            for uid,row in current.items():
                old=original[i][uid];allowed={old[1]}
                if transient and i==47:
                    if uid==uids['Helmet']:allowed={0,11}
                    elif uid==uids['Rifle']:allowed={1,9}
                    elif uid in [uids[n] for _,n,_ in HELD]:allowed={0,9}
                need(row[1] in allowed and row[:1]+row[2:]==old[:1]+old[2:],'EXACT_FLOAT_BITS_ALL_FIELDS_ONLY_DECLARED_SLOT_TRANSITIONS')
    async def pair(expected,label):
        await subject.refresh(label+'-view');live();exact();need(base.flags(e,subject)==expected,'FLAGS_DERIVED_CURRENT_INVENTORY')
        until=min(time.monotonic()+5,route.work_deadline)
        while True:
            need(time.monotonic()<=until,'PUBLIC_PEER_FLAGS5S');own=await snap(subject,label+'-own');other=await snap(observer,label+'-peer')
            need(time.monotonic()<=until,'PUBLIC_PEER_FLAGS5S_AFTER_AWAIT')
            need(clients[47]!=clients[48],'TWO_DISTINCT_ACTUAL_CLIENTS')
            distance=math.dist([own['current_position'][k] for k in ('x','y','z')],[other['current_position'][k] for k in ('x','y','z')])
            need(1<=distance<=1.5,'ACTUAL_CLOSE_HEAD_DISTANCE_1_TO_1_POINT5')
            c=other.get('clothing_projection',{});peers=[p for p in c.get('remote_players',[]) if p.get('public_id')==subject.owner and p.get('owner_client_id')==clients[47]]
            if own['clothing_projection'].get('owner_equipment_flags')==expected and len(peers)==1 and peers[0].get('equipment_flags')==expected:
                need(not c.get('error') and not c.get('truncated') and not c.get('remote_players_truncated') and not peers[0].get('error') and peers[0].get('visual_created') is True,'CURRENT_PUBLIC_PEER_NOT_STALE')
                return own,other
            await subject.command({'kind':'wait','seconds':.1},label+'-bounded-flags-wait')
    async def walk(a,points,label):
        need(isinstance(points,list) and 1<=len(points)<=6 and all(isinstance(p,list) and len(p)==2 and all(type(v) in (int,float) and math.isfinite(v) and abs(v)<=50 for v in p) for p in points),'EXPLICIT_REVIEWED_BOUNDED_ORDINARY_ROUTE')
        for j,(x,z) in enumerate(points):live();await a.move(x,z,label+'-'+str(j),tolerance=.35);live();await snap(a,label+'-healthy-'+str(j))
        await a.command({'kind':'wait','seconds':1},label+'-neutral-settle');live()
    async def capture(a,label,expected,remote=False):
        seconds=reviewed['manual_focus_seconds'];need(type(seconds) in (int,float) and 0<=seconds<=10,'MANUAL_FOCUS_MAX10')
        if seconds:await a.command({'kind':'manual','seconds':seconds},label+'-optional-focus')
        own,other=await pair(expected,label+'-fresh-binding');framing=None
        if remote:
            c=other['owner_aim_projection'];head=own['owner_aim_projection']['server_eye_position'];v=[head[k]-c['camera_position'][k] for k in ('x','y','z')];length=math.sqrt(sum(x*x for x in v))
            dot=sum(v[j]*c['camera_forward'][k] for j,k in enumerate(('x','y','z')))/length
            yaw=math.radians(own['owner_aim_projection']['yaw_degrees']+reviewed['closeup_routes']['visual_front_offset_degrees']);dx=other['current_position']['x']-own['current_position']['x'];dz=other['current_position']['z']-own['current_position']['z'];facing=(dx*math.sin(yaw)+dz*math.cos(yaw))/math.hypot(dx,dz)
            need(math.isfinite(dot) and dot>=.85 and facing>=.65,'ACTUAL_CLOSE_HEAD_FRONT_GEOMETRY')
            framing={'client_derived_head_camera_dot':dot,'subject_front_dot':facing,'head_renderer_structured_observed':False,'readable_face_requires_human':True}
        s=await a.command({'kind':'capture'},label);live();base.health(s);c=s.get('capture',{});name=c.get('file','')
        need(s['status']=='capture_written' and c.get('actual_screen_readback') is True and c.get('owner_ready_at_capture') is True and c.get('avatar_camera_present') is True and c.get('focused_at_capture') is True and c.get('graphics_device')=='Metal' and Path(name).name==name and name.endswith('.png'),'ACTUAL_FOCUSED_OWNER_METAL_FRAME')
        p=a.directory/name;size=p.stat().st_size;state['PNG_bytes']+=size;need(len(state['frames'])<12 and 0<size<=32*1024*1024 and state['PNG_bytes']<=128*1024*1024,'PNG12_32M_EACH_128M_TOTAL')
        with p.open('rb') as f:need(hashlib.file_digest(f,'sha256').hexdigest()==c['sha256'],'ACTUAL_PNG_SHA')
        state['frames'].append({'actor':a.ordinal,'label':label,'capture':c,'file':str(p),'framing':framing,'human_review_pending':True});persist()
    async def ui(name,action,label):
        uid=uids[name];opened=await subject.command({'kind':'menu','menu':'inventory'},label+'-inventory');need(opened.get('status')=='presentation_hook_invoked','ACTUAL_INVENTORY_MENU')
        text=dict((n,t) for _,n,t in HELD)|{'Helmet':'Шлем','Rifle':'Карабин К-1'}
        selected=await subject.command({'kind':'ui-button','button_name':'item:'+uid,'label':text[name]},label+'-select-existing-UID');need(selected.get('status')=='ui_button_invoked','ACTUAL_EXACT_OWN_ITEM_CARD')
        before=await snap(subject,label+'-before');state['uncertain_stage']=label;persist()
        words={'Equip':'Надеть / закрепить','Unequip':'Снять','TakeInHands':'Взять в руки'}
        need(action in words,'ONLY_ORDINARY_EQUIP_OR_HANDS_NO_USE')
        s=await subject.command({'kind':'ui-button','button_name':'action:'+action,'label':words[action],'expect_ack':True},label+'-ordinary-ui');live()
        r=s.get('response',{});op=r.get('operation');need(s['status']=='ui_action_confirmed' and r.get('owner_action_ack') is True and op!=before['last_action_operation'] and str(uuid.UUID(op))==op and s['last_action_operation']==op and s['last_action_result']==1,'FRESH_ACTUAL_OWNER_ACTION_ACK')
        await subject.refresh(label+'-slot-readback');live();slot=11 if action=='Equip' else 0 if action=='Unequip' else 9
        need(next(x for x in e.inventory(subject.view) if x['id']==uid)['slot']==slot,'ACTUAL_SELECTED_OWN_UID_SLOT');exact()
        state['uncertain_stage']=None;state['proof'].append({'item':name,'selected_UID':uid,'action':action,'operation':op,'slot':slot});persist()
    persist()
    try:
        await snap(subject,'head-initial-subject');await snap(observer,'head-initial-observer');exact(False)
        routes=reviewed['closeup_routes'];await walk(subject,routes['subject'],'subject-ordinary-park')
        current=await snap(subject,'subject-actual-settled-pose');offset=routes['visual_front_offset_degrees'];need(type(offset) is int and offset in (0,180) and routes['observer_relative_offsets']==[3,1.5],'EXPLICIT_REVIEWED_VISUAL_FRONT_AND_RELATIVE_APPROACH')
        yaw=math.radians(current['owner_aim_projection']['yaw_degrees']+offset);p=current['current_position'];points=[[p['x']+d*math.sin(yaw),p['z']+d*math.cos(yaw)] for d in routes['observer_relative_offsets']]
        state['ordinary_observer_targets']={'points':points,'from_replicated_position_yaw':True,'visual_front_offset_degrees':offset,'camera_or_pose_set':False};persist();await walk(observer,points,'observer-ordinary-close')
        await pair(28,'head-bare');await capture(observer,'world-head-bare-front',28,True)
        await subject.command({'kind':'menu','menu':'inventory'},'head-inventory');await capture(subject,'owner-inventory-head-bare',28)
        await subject.command({'kind':'menu','menu':'profile'},'head-profile-no-save');await subject.command({'kind':'wait','seconds':.25},'profile-hydrate-natural-frame')
        p=await snap(subject,'profile-readonly');need(p.get('profile_editor',{}).get('loaded') is True and p['profile_editor'].get('confirm') is False,'READONLY_PROFILE_EDITOR_NOT_CONFIRMED');await capture(subject,'owner-profile-head-no-save',28)
        await ui('Helmet','Equip','helmet-equip');await subject.command({'kind':'menu','menu':'close'},'helmet-world');await capture(observer,'world-head-helmet-front',30,True)
        await subject.command({'kind':'menu','menu':'inventory'},'helmet-preview');await capture(subject,'owner-inventory-helmet',30)
        await ui('Helmet','Unequip','helmet-restore-storage');await subject.command({'kind':'menu','menu':'close'},'helmet-off-world');await capture(observer,'world-head-restored-bare',28,True)
        for _,name,_ in HELD:
            await ui(name,'TakeInHands','held-'+name);await subject.command({'kind':'menu','menu':'close'},'held-'+name+'-world-no-use');await capture(subject,'new-hands-'+name+'-idle-no-use',28)
        await ui('Rifle','TakeInHands','restore-original-Rifle');await subject.command({'kind':'menu','menu':'close'},'restored-original-world')
        await subject.refresh('subject-final');await observer.refresh('observer-final');await snap(subject,'subject-final-healthy');await snap(observer,'observer-final-healthy');exact(False)
        need(base.flags(e,subject)==base.flags(e,observer)==28 and len(state['frames'])==10,'RESTORED_FLAGS28_TEN_ACTUAL_FRAMES')
        state['status']='NATIVE_HEAD_FOUR_HELD_RESTORED_TYPED_HUMAN_AND_REPAIRKIT_PENDING';persist();return state
    except Exception as error:state['failure']=e.code(error);persist();raise
    finally:
        if state.get('failure') and state['uncertain_stage'] is None and route.remaining()>=30:
            try:
                s=e.native.read_private(subject.directory/'status.json');need(s.get('complete') is True and s.get('sequence')==subject.sequence and s.get('owner_public_id')==subject.owner,'NO_RESTORE_OVER_PENDING_COMMAND')
                await subject.refresh('cleanup-current-owned-slots')
                if next(r for r in e.inventory(subject.view) if r['id']==uids['Helmet'])['slot']==11:await ui('Helmet','Unequip','failure-helmet-restore')
                if next(r for r in e.inventory(subject.view) if r['id']==uids['Rifle'])['slot']!=9:await ui('Rifle','TakeInHands','failure-Rifle-restore')
                await subject.refresh('cleanup-final-owned-slots');exact(False)
            except Exception:state['restoration_pending']=True
        elif state.get('failure'):state['restoration_pending']=True
        persist()
