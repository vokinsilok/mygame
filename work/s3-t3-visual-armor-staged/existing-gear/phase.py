"""Only existing owned gear equip/restore and frames; no item acquisition or session policy."""
import asyncio
import hashlib
import json
import math
from pathlib import Path
import time
import uuid

ITEMS=(('ArmorVest',28,10,1,'Бронежилет'),('Helmet',29,11,2,'Шлем'))
GEAR={'ArmorVest': 'a6126a88-f1e7-aa89-b173-d45e8e95cd26', 'Helmet': '80c9fea6-7a55-26cb-9558-9600924b66af'}
ROUTES={'side': [[12, 3.655], [14, 0.71], [13, 0.71]], 'rear': [[12, -3.55], [11.4, -3.55], [10.7, -2.3]]}


async def run_phase(e,route,base,checkpoints,reviewed):
    need=e.require;buyer,observer=route.actors[47],route.actors[48];until=min(time.monotonic()+180,route.work_deadline)
    state={'status':'IN_PROGRESS','proof':[],'existing_UIDs':dict(GEAR),'new_purchases':0,'spent':0,'frames':[],'PNG_bytes':0,'pending_views':[],
           'uncertain_stage':None,'restoration_pending':False,'profile_is_appearance_context_not_armor_proof':True,'typed_XP_delta':None,'source_expected_XP_delta':0}
    original={i:base.fields(e,a) for i,a in route.actors.items()};wallet={i:e.money(a.view) for i,a in route.actors.items()};clients={};equipped=[]
    need(wallet=={47:9720,48:9985} and len(original[47])==20 and len(original[48])==17 and reviewed['owned_gear_UIDs']==GEAR,'EXACT_POST_PURCHASE_OWNED_BASELINE')
    for catalog,template,slot,*_ in ITEMS:
        rows=[r for r in e.inventory(buyer.view) if r['template']==template];need(len(rows)==1 and rows[0]['id']==GEAR[catalog] and rows[0]['slot']==0 and rows[0]['quantity']==1,'ONE_ALREADY_OWNED_STORAGE_GEAR')
    def live():route.live();need(time.monotonic()<=until,'ARMOR_PHASE180')
    def persist():
        raw=json.dumps(state,ensure_ascii=False,allow_nan=False);need(len(raw.encode())<=65536,'ARMOR_PROGRESS64K');e.native.write_private(route.evidence/'gear-progress.json',state)
    async def snap(a,label):
        live();s=await a.command({'kind':'snapshot'},label);live();base.health(s)
        need(s['owner_public_id']==checkpoints[a.ordinal]['public_id']==a.owner and type(s.get('owner_client_id')) is int
             and s['owner_client_id']>=0 and clients.get(a.ordinal,s['owner_client_id'])==s['owner_client_id'],'ACTUAL_OWN_PUBLIC_CLIENT_BINDING')
        clients[a.ordinal]=s['owner_client_id'];return s
    async def walk(a,points,label):
        for j,(x,z) in enumerate(points):live();await a.move(x,z,label+'-'+str(j));live()
    def old_exact():
        actual=base.fields(e,buyer);need(set(actual)==set(original[47]),'ALL20_UIDS_NO_ADDITIONS_LOSS')
        need({u:r for u,r in actual.items() if u not in GEAR.values()}=={u:r for u,r in original[47].items() if u not in GEAR.values()},'ORIGINAL18_FULL_NATIVE_FIELDS_HANDS_EXACT')
        for catalog,_,slot,*_ in ITEMS:
            uid=GEAR[catalog];need({k:v for k,v in actual[uid].items() if k!='slot'}=={k:v for k,v in original[47][uid].items() if k!='slot'} and actual[uid]['slot'] in (0,slot),'OWNED_GEAR_ONLY_EXPECTED_TRANSIENT_SLOT')
        need(base.fields(e,observer)==original[48] and e.money(buyer.view)==wallet[47] and e.money(observer.view)==wallet[48],'BOTH_WALLETS_OBSERVER17_UNCHANGED')
    async def pair(expected,label):
        await buyer.refresh(label+'-fresh-owner');live();need(base.flags(e,buyer)==expected,'FLAGS_DERIVED_ACTUAL_OWNED_SLOTS')
        end=min(time.monotonic()+5,until)
        while True:
            need(time.monotonic()<=end,'ARMOR_PUBLIC_FLAGS5S');own=await snap(buyer,label+'-owner');other=await snap(observer,label+'-observer')
            need(time.monotonic()<=end,'ARMOR_PUBLIC_FLAGS5S_AFTER_AWAIT')
            need(2.5<=math.dist([own['current_position'][k] for k in ('x','y','z')],[other['current_position'][k] for k in ('x','y','z')])<=5,'ACTUAL_DISTINCT_PEER_DISTANCE')
            c=other.get('clothing_projection',{});peers=[p for p in c.get('remote_players',[]) if p.get('public_id')==buyer.owner and p.get('owner_client_id')==clients[47]]
            if own['clothing_projection'].get('owner_equipment_flags')==expected and len(peers)==1 and peers[0].get('equipment_flags')==expected:
                p=peers[0];need(not c.get('error') and not c.get('truncated') and not c.get('remote_players_truncated') and not p.get('error') and p.get('visual_created') is True and not p.get('renderers_truncated'),'ACTUAL_REMOTE_PUBLIC_PROJECTION_COMPLETE')
                for _,_,bit,_,mesh,bare in base.CLOTHES:
                    for name,on in ((mesh,True),(bare,False)):
                        rows=[r for r in p['renderers'] if r['name']==name];need(rows and all(r['enabled'] is on for r in rows),'ORIGINAL_CLOTHING_NO_BASE_DUPLICATE')
                state['proof'].append({'state':label,'flags':expected,'owner_client_id':clients[47],'observer_client_id':clients[48],'armor_mesh_structured_observed':False});persist();return own,other
            await asyncio.sleep(.1)
    async def capture(a,label,expected,remote_view=None):
        own,obs=await pair(expected,label+'-binding')
        framing=None
        if remote_view:
            c=obs['owner_aim_projection'];p=own['current_position'];delta=[p[k]+(1.2 if k=='y' else 0)-c['camera_position'][k] for k in ('x','y','z')]
            length=math.sqrt(sum(x*x for x in delta));dot=sum(delta[j]*c['camera_forward'][k] for j,k in enumerate(('x','y','z')))/length
            yaw=math.radians(own['owner_aim_projection']['yaw_degrees']);v=[obs['current_position']['x']-p['x'],obs['current_position']['z']-p['z']];n=math.hypot(*v)
            facing=(v[0]*math.sin(yaw)+v[1]*math.cos(yaw))/n
            classification={'front':facing>=.65,'side':abs(facing)<=.35,'rear':facing<=-.65}[remote_view]
            framing={'camera_peer_dot':dot,'subject_facing_observer_dot':facing,'requested_view':remote_view,'geometric_framing_met':math.isfinite(dot) and dot>=.85 and classification}
            if not framing['geometric_framing_met']:state['pending_views'].append(label)
        s=await a.command({'kind':'capture'},label);live();c=s.get('capture',{});name=c.get('file','');need(s['status']=='capture_written' and c.get('actual_screen_readback') is True
             and c.get('owner_ready_at_capture') is True and c.get('avatar_camera_present') is True and c.get('graphics_device')=='Metal' and Path(name).name==name and name.endswith('.png'),'ACTUAL_OWNER_METAL_READPIXELS')
        p=a.directory/name;size=p.stat().st_size;state['PNG_bytes']+=size;need(0<size<=32*1024*1024 and state['PNG_bytes']<=128*1024*1024,'PNG128M_CAP')
        with p.open('rb') as f:need(hashlib.file_digest(f,'sha256').hexdigest()==c['sha256'],'PNG_ACTUAL_SHA')
        state['frames'].append({'actor':a.ordinal,'label':label,'expected_flags':expected,'capture':c,'file':str(p),'framing':framing,'human_review_pending':True});persist()
    async def equip(item,on,label):
        catalog,template,slot,bit,name,*_=item;uid=state['existing_UIDs'][catalog]
        await buyer.command({'kind':'menu','menu':'inventory'},label+'-inventory')
        await buyer.command({'kind':'ui-button','button_name':'item:'+uid,'label':name},label+'-select-actual-UID')
        before=await snap(buyer,label+'-before');kind='Equip' if on else 'Unequip';state['uncertain_stage']=label;persist()
        s=await buyer.command({'kind':'ui-button','button_name':'action:'+kind,'label':'Надеть / закрепить' if on else 'Снять','expect_ack':True},label+'-ordinary-ui')
        r=s.get('response',{});op=r.get('operation');need(s['status']=='ui_action_confirmed' and r.get('owner_action_ack') is True and op!=before['last_action_operation']
             and str(uuid.UUID(op))==op and s['last_action_operation']==op and s['last_action_result']==1,'FRESH_OWNER_EQUIP_UI_ACK')
        await buyer.refresh(label+'-slot-readback');need(next(x for x in e.inventory(buyer.view) if x['id']==uid)['slot']==(slot if on else 0),'ACTUAL_NEW_UID_EQUIP_SLOT')
        state['uncertain_stage']=None
        if on:equipped.append(item)
        else:equipped.remove(item)
        old_exact();state['proof'].append({'catalog':catalog,'UID':uid,'ui_action':kind,'target':1 if on else 0,'actual_owner_ACK_operation':op});persist()
    persist()
    try:
        before=await snap(buyer,'existing-gear-before');await snap(observer,'existing-gear-observer-before');need(clients[47]!=clients[48],'TWO_DISTINCT_REAL_CLIENTS');old_exact()
        await walk(observer,((9,5.5),(9,4)),'ordinary-front-orientation')
        await asyncio.sleep(.75);live();await capture(observer,'remote-front-before-equip',28,'front')
        await equip(ITEMS[0],True,'armor-equip');await capture(observer,'remote-front-armor-only',29,'front')
        await equip(ITEMS[1],True,'helmet-equip');await buyer.command({'kind':'menu','menu':'inventory'},'both-inventory')
        await capture(buyer,'owner-inventory-armor-helmet',31)
        await buyer.command({'kind':'menu','menu':'profile'},'appearance-context-profile')
        await capture(buyer,'owner-bare-profile-appearance-context-not-armor-proof',31)
        await buyer.command({'kind':'menu','menu':'close'},'owner-world-FP');await capture(buyer,'owner-FP-original-hands-no-armor-intrusion',31)
        await capture(observer,'remote-front-both-equipped',31,'front')
        routes=reviewed['observer_routes'];need(routes==ROUTES,'EXACT_ACCEPTED_FBA4_ROUTES')
        for view in ('side','rear'):
            points=routes.get(view)
            if points:
                need(type(points) is list and 1<=len(points)<=6 and all(type(p) is list and len(p)==2 and all(type(x) in (int,float) and math.isfinite(x) for x in p) for p in points),'EXPLICIT_BOUNDED_REVIEWED_OBSERVER_ROUTE')
                await walk(observer,points,'ordinary-observer-'+view);await asyncio.sleep(.75);await capture(observer,'remote-'+view+'-both-equipped',31,view)
            else:state['pending_views'].append('remote-'+view+'-not-attempted-no-reviewed-clear-route')
        if any(routes.get(v) for v in ('side','rear')):await walk(observer,((9,5.5),(9,4)),'ordinary-restored-front');await asyncio.sleep(.75)
        await equip(ITEMS[1],False,'helmet-restore-storage');await pair(29,'helmet-off-armor-remains')
        await equip(ITEMS[0],False,'armor-restore-storage');await buyer.command({'kind':'menu','menu':'inventory'},'restored-inventory')
        await capture(buyer,'owner-inventory-restored-new-items-storage',28);await buyer.command({'kind':'menu','menu':'close'},'owner-restored-world')
        await capture(observer,'remote-front-restored-original-clothes',28,'front')
        await buyer.refresh('armor-final');await observer.refresh('observer-final');after=await snap(buyer,'armor-final-healthy');await snap(observer,'observer-final-healthy');old_exact()
        actual=base.fields(e,buyer);need(actual==original[47] and base.fields(e,observer)==original[48] and e.money(buyer.view)==wallet[47] and len(state['frames'])==10,'ALL20_AND17_FULL_FIELDS_WALLETS_TEN_FRAMES')
        need(not state['pending_views'],'ACTUAL_FRAME_GEOMETRY_PENDING_FAIL')
        state['status']='NATIVE_EXISTING_GEAR_FRAMES_TYPED_HUMAN_REVIEW_PENDING';persist();return state
    except Exception as error:state['failure']=e.code(error);persist();raise
    finally:
        if equipped and state['uncertain_stage'] is None and route.remaining()>=30 and time.monotonic()<until:
            try:
                s=e.native.read_private(buyer.directory/'status.json');need(s.get('complete') is True and s.get('sequence')==buyer.sequence and s.get('owner_public_id')==buyer.owner,'NO_RESTORE_OVER_PENDING_COMMAND')
                for item in list(reversed(equipped)):await equip(item,False,'failure-restore-'+item[0])
            except Exception:state['restoration_pending']=True
        if equipped or state['uncertain_stage'] is not None:state['restoration_pending']=True
        persist()
