"""One personal NPC quote/buy and one idle RepairKit FP frame; no Use/sale/rebuy."""
import hashlib
import json
import math
from pathlib import Path
import time
import uuid


async def run_phase(e,route,base,checkpoint,reviewed,item_core):
    need=e.require;a=route.actors[46];old=item_core(e.inventory(a.view));before_money=e.money(a.view);postbuy=None;uid=None;client_id=None
    state={'status':'IN_PROGRESS','quote_commands':0,'buy_commands':0,'buy_confirmed':False,'uncertain_stage':None,'new_UID':None,'spent':0,'UI':[],'frames':[],
           'restoration_pending':False,'new_shots':0,'Use_or_sale_or_refund':False,'typed_Origin_body_XP_after':'ROOT_REQUIRED','human_FP_review_pending':True}
    need(set(route.actors)=={46} and len(old)==18 and before_money==10000 and not any(r['template']==18 for r in e.inventory(a.view)),'ONE_UNTOUCHED_ORDINARY46_NO_REPAIRKIT')
    rifle=e.find(e.inventory(a.view),lambda r:r['template']==1 and r['slot']==9 and r['parent']==str(uuid.UUID(int=0)),'ORIGINAL_RIFLE_HANDS')['id']
    def live():route.live();need(time.monotonic()<=route.work_deadline,'REPAIRKIT_WORK480')
    def persist():
        raw=json.dumps(state,ensure_ascii=False,allow_nan=False);need(len(raw.encode())<=65536,'PROGRESS64K');e.native.write_private(route.evidence/'repairkit-progress.json',state)
    async def snap(label):
        nonlocal client_id
        live();s=await a.command({'kind':'snapshot'},label);live();base.health(s)
        need(s['owner_public_id']==a.owner==checkpoint['public_id'] and s['shots']==0 and s.get('action_ends',0)<=0,'ACTUAL_OWN_HEALTHY_NO_FIRE_NO_USE_PENDING')
        cid=s.get('owner_client_id');need(type(cid) is int and cid>=0 and client_id in (None,cid),'CURRENT_OWN_CLIENT_ID');client_id=cid;return s
    async def one_request(action,args,label):
        op=route.operation(46,label);state[action+'_operation']=op;state['uncertain_stage']=action;persist()
        s=await a.command({'kind':'request','action':action,'args':args,'operation':op},label);live();r=s.get('response')
        need(isinstance(r,dict) and r.get('server')==route.values['server'] and r.get('operation')==op and r.get('self',{}).get('publicId')==a.owner,'ACTUAL_OPERATION_SERVER_OWNER_ACK')
        need(s.get('status')=='response_received' and not r.get('error'),'ONE_REQUEST_REJECTED_NO_RETRY')
        a.view=r;e.inventory(r);return r
    def exact(transient=False):
        current=item_core(e.inventory(a.view));expected=postbuy if postbuy is not None else old
        need(set(current)==set(expected) and e.money(a.view)==before_money-state['spent'],'EXACT_UID_SET_AND_PERSONAL_DEBIT')
        for key,row in current.items():
            original=expected[key];slots={original[1]}
            if transient and key==rifle:slots={1,9}
            if transient and key==uid:slots={0,9}
            need(row[1] in slots and row[:1]+row[2:]==original[:1]+original[2:],'EXACT_SINGLE_BITS_FIELDS_ONLY_REPAIRKIT_RIFLE_SLOT_TRANSITIONS')
    async def take(item,label,text):
        opened=await a.command({'kind':'menu','menu':'inventory'},label+'-inventory');need(opened.get('status')=='presentation_hook_invoked','ACTUAL_INVENTORY_OPEN')
        selected=await a.command({'kind':'ui-button','button_name':'item:'+item,'label':text},label+'-select-own-UID');need(selected.get('status')=='ui_button_invoked','ACTUAL_EXACT_ITEM_CARD')
        prior=await snap(label+'-before');state['uncertain_stage']=label;persist()
        s=await a.command({'kind':'ui-button','button_name':'action:TakeInHands','label':'Взять в руки','expect_ack':True},label+'-ordinary-ui');live();r=s.get('response',{});op=r.get('operation')
        need(s['status']=='ui_action_confirmed' and r.get('owner_action_ack') is True and op!=prior['last_action_operation'] and str(uuid.UUID(op))==op and s['last_action_operation']==op and s['last_action_result']==1,'FRESH_UI_OWNER_HANDS_ACK')
        await a.refresh(label+'-readback');live();need(next(x for x in e.inventory(a.view) if x['id']==item)['slot']==9,'ACTUAL_SELECTED_UID_HANDS');exact(True)
        state['uncertain_stage']=None;state['UI'].append({'selected_UID':item,'operation':op,'action':'TakeInHands'});persist()
    persist()
    try:
        await snap('initial46');exact();points=reviewed['approach_route']
        need(isinstance(points,list) and 1<=len(points)<=8 and all(isinstance(p,list) and len(p)==2 and all(type(v) in (int,float) and math.isfinite(v) and abs(v)<=50 for v in p) for p in points),'EXPLICIT_BOUNDED_ORDINARY_EXIT_FRONT_ROUTE')
        for j,(x,z) in enumerate(points):await a.move(x,z,'ordinary-exit-front-'+str(j),tolerance=.35);live();await snap('route-healthy-'+str(j))
        await a.command({'kind':'wait','seconds':1},'trader-neutral-settle');s=await snap('actual-trader-point')
        need(math.dist([s['current_position'][k] for k in ('x','y','z')],[0,0,6])<=2.5 and s.get('action_ends',0)<=0,'ACTUAL_TRADER_3D25_NO_PENDING_ACTION')
        await a.refresh('fresh-repairkit-offer');live();exact()
        trader=e.find(a.view.get('traders',[]),lambda t:t.get('near') is True and t.get('name')=='Торговец заставы','ACTUAL_MAIN_TRADER_NEAR')
        row=e.find(trader.get('rows',[]),lambda r:r.get('id')=='RepairKit' and r.get('template')==18,'ACTUAL_REPAIRKIT_PUBLIC_OFFER')
        low,high=row.get('catalogSellMin'),row.get('catalogSellMax')
        need(row.get('name')=='Ремонтный набор' and row.get('sell') is True and type(row.get('stock')) is int and row['stock']>=1 and type(low) in (int,float) and type(high) in (int,float) and math.isfinite(low) and math.isfinite(high) and 0<low<=high,'OFFER_AVAILABLE_REAL_CATALOG_MINMAX')
        roots=sum(r['weightGrams'] for r in e.inventory(a.view) if r['parent']==str(uuid.UUID(int=0)))
        need(checkpoint['carry_limit_grams']-roots>=500,'CURRENT_CARRY_FOR_EXISTING_CATALOG_500G')
        params={'trader':trader['id'],'catalog':'RepairKit','quantity':1};state['quote_commands']=1
        reply=await one_request('shop-quote',params,'repairkit-one-quote');q=reply.get('detail',{}).get('trade',{});lines=q.get('Lines',[])
        need('ActorId' not in q and q.get('TraderId')==trader['id'] and len(lines)==1 and lines[0].get('CatalogId')=='RepairKit' and lines[0].get('Template')==18 and lines[0].get('Quantity')==1 and lines[0].get('Sold') is True and type(q.get('Total')) is int and 0<q['Total']<=min(high,before_money) and lines[0].get('Total')==q['Total'] and q.get('UsesTreasury') is False and isinstance(q.get('Token'),str) and q['Token'],'ONE_PERSONAL_OWNER_BOUND_REAL_QUOTE')
        exact();state['uncertain_stage']=None;state['quoted_total']=q['Total'];state['catalog_price_range']=[low,high];state['quote_token_sha256']=hashlib.sha256(q['Token'].encode()).hexdigest();persist()
        state['buy_commands']=1;reply=await one_request('shop-buy',dict(params,token=q['Token']),'repairkit-one-buy');state['buy_response_observed']=True;persist()
        await a.refresh('confirmed-buy-new-UID');live();actual=item_core(e.inventory(a.view));new=set(actual)-set(old)
        need(len(new)==1 and set(old)<=set(actual) and {k:actual[k] for k in old}==old and e.money(a.view)==before_money-q['Total'],'ONE_NEW_UID_EXACT_REAL_DEBIT_OLD18_UNCHANGED')
        uid=next(iter(new));r=next(x for x in e.inventory(a.view) if x['id']==uid)
        need(r['template']==18 and r['slot']==0 and r['parent']==str(uuid.UUID(int=0)) and r['quantity']==1 and r['condition']==r['maximum']==100 and r['weightGrams']==500 and r['charge']==r['waterMl']==r['boltState']==r['chamberState']==0 and r['contaminated'] is False,'ACTUAL_NEW_REPAIRKIT_FIELDS')
        state.update(new_UID=uid,spent=q['Total'],buy_confirmed=True,uncertain_stage=None);postbuy=actual;exact()
        e.native.isolated.private_write(route.evidence/'postbuy-baseline.json',json.dumps({'buy_operation':state['shop-buy_operation'],'owner_public_id':a.owner,'money':e.money(a.view),'items_single_bits':postbuy,'Origin_body_XP':'ROOT_TYPED_REQUIRED'},allow_nan=False));persist()
        await take(uid,'repairkit-in-hands','Ремонтный набор');await a.command({'kind':'menu','menu':'close'},'repairkit-world-no-use')
        hold=reviewed['render_profile_hold_seconds'];need(type(hold) is int and hold in (0,36),'RENDER_PROFILE_HOLD_ONLY0_OR36')
        state['render_profile']={'stage':'repairkit-held-ready-before-hold','hold_seconds':hold,'held_ready_monotonic':time.monotonic(),'held_ready_unix':time.time(),'native_pid':a.client.proc.pid,'native_directory':str(a.directory),'owner_public_id':a.owner,'held_RepairKit_UID':uid,'actual_Hands_ACK_and_slot9':True,'Hands_operation':state['UI'][-1]['operation'],'native_sequence':a.sequence,'NoUse':True};persist()
        if hold:
            await a.command({'kind':'wait','seconds':18},'render-profile-hold-first18');live();await snap('render-profile-midpoint-readonly')
            await a.command({'kind':'wait','seconds':18},'render-profile-hold-second18');live()
        state['render_profile']['stage']='repairkit-held-after-hold-before-PNG';persist()
        delay=reviewed['manual_focus_seconds'];need(type(delay) in (int,float) and 0<=delay<=10,'MANUAL_FOCUS_MAX10')
        if delay:await a.command({'kind':'manual','seconds':delay},'repairkit-focus-window')
        await a.refresh('posthold-before-FP-owned-items');live();exact(True);need(next(r for r in e.inventory(a.view) if r['id']==uid)['slot']==9,'ACTUAL_REPAIRKIT_STILL_HANDS_BEFORE_FRAME')
        await snap('before-FP-frame');s=await a.command({'kind':'capture'},'new-RepairKit18-FP-idle-no-use');live();base.health(s);c=s.get('capture',{});name=c.get('file','')
        need(s['status']=='capture_written' and c.get('actual_screen_readback') is True and c.get('owner_ready_at_capture') is True and c.get('avatar_camera_present') is True and c.get('focused_at_capture') is True and c.get('graphics_device')=='Metal' and Path(name).name==name and name.endswith('.png'),'ACTUAL_FOCUSED_OWNER_METAL_READPIXELS')
        p=a.directory/name;need(0<p.stat().st_size<=32*1024*1024,'ONE_PNG32M')
        with p.open('rb') as f:need(hashlib.file_digest(f,'sha256').hexdigest()==c['sha256'],'ACTUAL_PNG_SHA')
        state['render_profile']['stage']='repairkit-held-posthold-Metal-PNG';state['render_profile']['capture_sha256']=c['sha256'];state['frames'].append({'capture':c,'file':str(p),'human_RepairKit_and_hands_review_pending':True});persist()
        await take(rifle,'restore-original-Rifle','Карабин К-1');await a.command({'kind':'menu','menu':'close'},'restored-world')
        await a.refresh('final-postbuy-baseline');await snap('final46-healthy');exact()
        need(state['quote_commands']==state['buy_commands']==len(state['frames'])==1 and len(state['UI'])==2 and len(postbuy)==19,'ONE_PURCHASE_ONE_FRAME_TWO_HANDS_ACKS_RESTORED')
        state['status']='NATIVE_REPAIRKIT46_BOUGHT_RESTORED_TYPED_HUMAN_REVIEW_PENDING';persist();return state
    except Exception as error:state['failure']=e.code(error);persist();raise
    finally:
        if state.get('failure') and postbuy is not None and state['uncertain_stage'] is None and route.remaining()>=30:
            try:
                s=e.native.read_private(a.directory/'status.json');need(s.get('complete') is True and s.get('sequence')==a.sequence and s.get('owner_public_id')==a.owner,'NO_RESTORE_OVER_PENDING_COMMAND')
                await a.refresh('failure-owned-readback')
                if next(r for r in e.inventory(a.view) if r['id']==rifle)['slot']!=9:await take(rifle,'failure-original-Rifle-restore','Карабин К-1')
                await a.refresh('failure-postbuy-restored');exact()
            except Exception:state['restoration_pending']=True
        elif state.get('failure') and state['uncertain_stage'] is not None:state['restoration_pending']=True
        persist()
