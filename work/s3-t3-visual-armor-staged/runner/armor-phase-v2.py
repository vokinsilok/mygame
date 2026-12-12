"""Ordinary bounded ArmorVest/Helmet intents and actual rendered evidence; no session/admission policy."""
import asyncio
import hashlib
import json
import math
from pathlib import Path
import time
import uuid

ITEMS=(('ArmorVest',28,10,1,'Бронежилет',6000,150,250),('Helmet',29,11,2,'Шлем',1200,60,100))


async def run_phase(e,route,base,checkpoints,reviewed):
    need=e.require;buyer,observer=route.actors[47],route.actors[48];until=min(time.monotonic()+180,route.work_deadline)
    state={'status':'IN_PROGRESS','proof':[],'purchases':[],'new_UIDs':{},'spent':0,'frames':[],'PNG_bytes':0,'pending_views':[],
           'uncertain_stage':None,'restoration_pending':False,'profile_is_appearance_context_not_armor_proof':True,'typed_XP_delta':None,'source_expected_trade_XP':{'General':10,'Trading':10}}
    original={i:base.fields(e,a) for i,a in route.actors.items()};wallet={i:e.money(a.view) for i,a in route.actors.items()};clients={};equipped=[]
    need(wallet[47]==10000 and not any(r['template'] in (28,29) for r in e.inventory(buyer.view)),'INITIAL_NO_ARMOR_NO_REPEAT_PURCHASE')
    need(checkpoints[47]['carry_limit_grams']-checkpoints[47]['weight_grams']>=7200,'SEALED_AVAILABLE_CARRY7200')
    def live():route.live();need(time.monotonic()<=until,'ARMOR_PHASE180')
    def persist():
        raw=json.dumps(state,ensure_ascii=False,allow_nan=False);need(len(raw.encode())<=65536,'ARMOR_PROGRESS64K');e.native.write_private(route.evidence/'armor-progress.json',state)
    async def snap(a,label):
        live();s=await a.command({'kind':'snapshot'},label);live();base.health(s)
        need(s['owner_public_id']==checkpoints[a.ordinal]['public_id']==a.owner and type(s.get('owner_client_id')) is int
             and s['owner_client_id']>=0 and clients.get(a.ordinal,s['owner_client_id'])==s['owner_client_id'],'ACTUAL_OWN_PUBLIC_CLIENT_BINDING')
        clients[a.ordinal]=s['owner_client_id'];return s
    async def walk(a,points,label):
        for j,(x,z) in enumerate(points):live();await a.move(x,z,label+'-'+str(j));live()
    def root_weight():return sum(r['weightGrams'] for r in e.inventory(buyer.view) if r['parent']==str(uuid.UUID(int=0)))
    def old_exact():
        actual=base.fields(e,buyer);need(set(original[47])<=set(actual),'NO_ORIGINAL_BUYER_UID_LOST');need({u:actual[u] for u in original[47]}==original[47],'ALL_ORIGINAL18_NATIVE_FIELDS_HANDS_UNCHANGED')
        need(base.fields(e,observer)==original[48] and e.money(observer.view)==wallet[48],'OBSERVER_ALL17_FIELDS_WALLET_UNCHANGED')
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
        catalog,template,slot,bit,name,*_=item;uid=state['new_UIDs'][catalog]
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
        before=await snap(buyer,'armor-before');await snap(observer,'armor-observer-before');need(clients[47]!=clients[48],'TWO_DISTINCT_REAL_CLIENTS')
        state['native_level_before']=before.get('owner_view',{}).get('self',{}).get('level');need(root_weight()==checkpoints[47]['weight_grams'],'FRESH_ROOT_WEIGHT_EQUALS_SEALED_TYPED')
        await walk(buyer,((8,2.5),(1,2.5),(1,5.8)),'ordinary-frontdoor-trader')
        for item in ITEMS:
            catalog,template,slot,bit,name,grams,minimum,maximum=item
            s=await snap(buyer,'at-trader-'+catalog);need(math.dist([s['current_position'][k] for k in ('x','y','z')],[0,0,6])<=2.5 and s.get('action_ends',0)<=0,'REAL_TRADER_3D25_NO_PENDING')
            await buyer.refresh('fresh-catalog-'+catalog);trader=e.find(buyer.view.get('traders',[]),lambda x:x.get('near') is True and x.get('name')=='Торговец заставы','FRESH_MAIN_TRADER')
            row=e.find(trader.get('rows',[]),lambda x:x.get('id')==catalog and x.get('template')==template,'EXACT_PUBLIC_CATALOG')
            need(row.get('name')==name and row.get('sell') is True and row.get('stock',0)>=1 and row.get('catalogSellMin')==minimum and row.get('catalogSellMax')==maximum,'EXACT_SOURCE_CATALOG_MINMAX_STOCK')
            need(checkpoints[47]['carry_limit_grams']-root_weight()>=grams,'AVAILABLE_CURRENT_CARRY_FOR_ITEM')
            parameters={'trader':trader['id'],'catalog':catalog,'quantity':1};qop=route.operation(47,'armor-quote-'+catalog)
            reply=await buyer.request('shop-quote',parameters,'ordinary-quote-'+catalog,operation=qop);q=reply.get('detail',{}).get('trade',{});lines=q.get('Lines',[])
            need('ActorId' not in q and reply.get('self',{}).get('publicId')==buyer.owner and q.get('TraderId')==trader['id'] and len(lines)==1 and lines[0].get('CatalogId')==catalog and lines[0].get('Template')==template and lines[0].get('Quantity')==1 and lines[0].get('Sold') is True
                 and type(q.get('Total')) is int and 0<q['Total']<=maximum and lines[0].get('Total')==q['Total'] and q.get('UsesTreasury') is False
                 and isinstance(q.get('Token'),str) and q['Token'] and state['spent']+q['Total']<=350 and e.money(buyer.view)>=q['Total'],'EXACT_PERSONAL_FRESH_QUOTE_CAP350')
            previous=e.ids(buyer.view);money=e.money(buyer.view);op=route.operation(47,'armor-buy-'+catalog)
            receipt={'catalog':catalog,'template':template,'quote_operation':qop,'buy_operation':op,'quoted_Total':q['Total'],'Token_sha256':hashlib.sha256(q['Token'].encode()).hexdigest(),'buy_response_observed':False}
            state['purchases'].append(receipt);state['uncertain_stage']='buy-'+catalog;persist()
            await buyer.request('shop-buy',dict(parameters,token=q['Token']),'ordinary-buy-'+catalog,operation=op);receipt['buy_response_observed']=True;persist()
            await buyer.refresh('issued-new-UID-'+catalog);new=e.ids(buyer.view)-previous;need(len(new)==1 and e.money(buyer.view)==money-q['Total'],'ONE_NEW_UID_EXACT_WALLET_DEBIT')
            uid=next(iter(new));r=next(x for x in e.inventory(buyer.view) if x['id']==uid)
            need(r['template']==template and r['slot']==0 and r['parent']==str(uuid.UUID(int=0)) and r['quantity']==1 and r['condition']==r['maximum']==100
                 and r['weightGrams']==grams and r['charge']==r['waterMl']==r['boltState']==r['chamberState']==0 and r['contaminated'] is False,'EXACT_NEW_NPC_ITEM_NATIVE_FIELDS')
            state['new_UIDs'][catalog]=uid;state['spent']+=q['Total'];state['uncertain_stage']=None;receipt['issued_UID']=uid;old_exact();persist()
        new_before=base.fields(e,buyer);state['new_items_storage_baseline']={u:new_before[u] for u in state['new_UIDs'].values()}
        await walk(buyer,((1,2.5),(8,2.5),(9,-1),(9,.2)),'ordinary-return-clear-camera')
        await asyncio.sleep(.75);live();await capture(observer,'remote-front-before-equip',28,'front')
        await equip(ITEMS[0],True,'armor-equip');await capture(observer,'remote-front-armor-only',29,'front')
        await equip(ITEMS[1],True,'helmet-equip');await buyer.command({'kind':'menu','menu':'inventory'},'both-inventory')
        await capture(buyer,'owner-inventory-armor-helmet',31)
        await buyer.command({'kind':'menu','menu':'profile'},'appearance-context-profile')
        await capture(buyer,'owner-bare-profile-appearance-context-not-armor-proof',31)
        await buyer.command({'kind':'menu','menu':'close'},'owner-world-FP');await capture(buyer,'owner-FP-original-hands-no-armor-intrusion',31)
        await capture(observer,'remote-front-both-equipped',31,'front')
        routes=reviewed.get('optional_observer_routes',{})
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
        actual=base.fields(e,buyer);need(set(actual)==set(original[47])|set(state['new_UIDs'].values()) and {u:actual[u] for u in state['new_UIDs'].values()}==state['new_items_storage_baseline']
             and e.money(buyer.view)==wallet[47]-state['spent'] and 8<=len(state['frames'])<=10,'FINAL_NEW_STORAGE_OLD_FIELDS_WALLET_FRAME_COUNT')
        state['native_level_after']=after.get('owner_view',{}).get('self',{}).get('level');state['native_level_delta']=state['native_level_after']-state['native_level_before'] if type(state['native_level_after']) is type(state['native_level_before']) is int else None;state['status']='NATIVE_ARMOR_FRAMES_TYPED_HUMAN_REVIEW_PENDING';persist();return state
    except Exception as error:state['failure']=e.code(error);persist();raise
    finally:
        if equipped and state['uncertain_stage'] is None and route.remaining()>=30 and time.monotonic()<until:
            try:
                s=e.native.read_private(buyer.directory/'status.json');need(s.get('complete') is True and s.get('sequence')==buyer.sequence and s.get('owner_public_id')==buyer.owner,'NO_RESTORE_OVER_PENDING_COMMAND')
                for item in list(reversed(equipped)):await equip(item,False,'failure-restore-'+item[0])
            except Exception:state['restoration_pending']=True
        if equipped or state['uncertain_stage'] is not None:state['restoration_pending']=True
        persist()
