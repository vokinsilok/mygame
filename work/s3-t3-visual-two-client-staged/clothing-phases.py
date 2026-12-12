"""Bounded clothing phase helper for root-owned, already guarded/admitted 47/48; not a standalone launcher."""
import asyncio
import hashlib
import json
import math
from pathlib import Path
import time
import uuid

CLOTHES=((4,2,4,'Куртка','MeshyJacket','BaseTorso'),(5,3,8,'Брюки','MeshyTrousers','BasePants'),(6,4,16,'Ботинки','MeshyBoots','BaseBoots'))
FIELDS=('id','parent','template','slot','quantity','condition','maximum','charge','waterMl','contaminated','boltState','chamberState','weightGrams')


def need(ok, code):
    if not ok: raise ValueError(code)


def fields(e, actor):
    return {r['id']:{k:r[k] for k in FIELDS} for r in e.inventory(actor.view)}


def flags(e, actor):
    slots={4:(2,4),5:(3,8),6:(4,16),28:(10,1),29:(11,2)}
    return sum(bit for template,(slot,bit) in slots.items() if any(r['template']==template and r['slot']==slot for r in e.inventory(actor.view)))


def health(s):
    m=s.get('medical',{})
    need(s.get('life')==0 and s.get('sleeping') is False and s.get('blood',0)>=4999.9 and m.get('shock')==m.get('pain')==0
         and m.get('body_health')==[40,100,80,60,60,80,80] and m.get('body_bleeding')==[0]*7
         and m.get('fractures')==m.get('stabilized_fractures')==0,'INITIAL_OR_CURRENT_NO_INJURY')


async def clothing_phases(e, route, reviewed):
    need(reviewed.get('execution_ready') is True and reviewed.get('post_clinical48_reviewed') is True,'STAGED_NOT_EXECUTABLE_REVIEW_POST_CLINICAL_PENDING')
    need(set(route.actors)=={47,48} and route.args.run=='t3-r1' and route.args.headless is False
         and route.deadline<=route.started+600 and all(a.active for a in route.actors.values()),'ONLY_OWN_GUARDED_TWO_RENDERED_CLIENTS_600S')
    need(reviewed.get('new_purchases_allowed') is False,'CLOTHING_HELPER_NEVER_PURCHASES_ARMOR_PENDING_SEPARATE_APPROVAL')
    proof=[];initial={};owners={};clients={};wallet={};restoration_pending=[];png_bytes=0
    async def snap(a,label):
        route.live();s=await a.command({'kind':'snapshot'},label);route.live();health(s)
        need(s['owner_public_id']==reviewed['owner_public_ids'][str(a.ordinal)]==a.owner,'EXACT_ORDINARY_PUBLIC_OWNER')
        cid=s.get('owner_client_id');need(type(cid) is int and cid>=0 and clients.get(a.ordinal,cid)==cid,'CURRENT_OWNER_CLIENT_ID_STABLE')
        clients[a.ordinal]=cid;owners[a.ordinal]=s;return s
    async def ui(a,uid,name,equip,label):
        await a.command({'kind':'menu','menu':'inventory'},label+'-inventory')
        await a.command({'kind':'ui-button','button_name':'item:'+uid,'label':name},label+'-select-exact-uid')
        before=await snap(a,label+'-before');kind='Equip' if equip else 'Unequip'
        result=await a.command({'kind':'ui-button','button_name':'action:'+kind,'label':'Надеть / закрепить' if equip else 'Снять','expect_ack':True},label+'-ordinary-ui')
        r=result.get('response',{});op=r.get('operation');need(result['status']=='ui_action_confirmed' and r.get('owner_action_ack') is True
             and op!=before['last_action_operation'] and str(uuid.UUID(op))==op and result['last_action_operation']==op and result['last_action_result']==1,'FRESH_OWNER_UI_ACTION_ACK')
        await a.refresh(label+'-fresh-own-inventory')
        proof.append({'actor':a.ordinal,'selected_uid':uid,'ui_action':kind,'source_S2_target':1 if equip else 0,'actual_owner_ack_operation':op,'raw_payload_receipt':'ROOT_TYPED_REQUIRED'})
    async def pair(subject,observer,label):
        await subject.refresh(label+'-owner-read');expected=flags(e,subject);until=min(time.monotonic()+5,route.work_deadline)
        while True:
            need(time.monotonic()<=until,'CLOTHING_READBACK5S')
            own=await snap(subject,label+'-owner');other=await snap(observer,label+'-peer')
            need(time.monotonic()<=until,'CLOTHING_READBACK5S_AFTER_AWAIT')
            a,b=own.get('clothing_projection',{}),other.get('clothing_projection',{})
            pos=[own['current_position'],other['current_position']]
            need(2.5<=math.sqrt(sum((pos[0][k]-pos[1][k])**2 for k in ('x','y','z')))<=5,'ACTUAL_PEER_DISTANCE_STABLE')
            need(a.get('flags_source')==b.get('flags_source')=='existing_public_EquipmentFlags_NV','ACTUAL_PUBLIC_FLAG_SOURCE')
            peers=[p for p in b.get('remote_players',[]) if p.get('public_id')==subject.owner and p.get('owner_client_id')==clients[subject.ordinal]]
            if a.get('owner_equipment_flags')==expected and len(peers)==1 and peers[0].get('equipment_flags')==expected:
                p=peers[0];need(not b.get('error') and not b.get('truncated') and not b.get('remote_players_truncated') and not p.get('error')
                     and p.get('visual_created') is True and not p.get('renderers_truncated'),'ACTUAL_CURRENT_REMOTE_VISUAL_COMPLETE')
                for _,_,bit,_,meshy,base in CLOTHES:
                    for name,on in ((meshy,bool(expected&bit)),(base,not bool(expected&bit))):
                        rows=[r for r in p.get('renderers',[]) if r.get('name')==name]
                        need(rows and all(r.get('enabled') is on and r.get('local_model_derived') is True for r in rows)
                             and (not on or any(r.get('active_in_hierarchy') is True for r in rows)),'SIX_REAL_RENDERER_FLAGS_NO_BASE_MESHY_DOUBLE')
                proof.append({'case':label,'subject':subject.ordinal,'observer':observer.ordinal,'server_public_flags':expected,'actual_other_client_id':clients[subject.ordinal],'local_model_readback':p,'raw_ack_from_flags':False});return
            await asyncio.sleep(.1)
    async def capture(a,label):
        nonlocal png_bytes
        s=await a.command({'kind':'capture'},label);c=s.get('capture',{});name=c.get('file','')
        need(s['status']=='capture_written' and c.get('actual_screen_readback') is True and c.get('owner_ready_at_capture') is True
             and c.get('graphics_device') not in (None,'','Null') and Path(name).name==name and name.endswith('.png'),'ACTUAL_READPIXELS_RENDERED_OWNER_FRAME')
        path=a.directory/name;size=path.stat().st_size;png_bytes+=size
        need(0<size<=32*1024*1024 and png_bytes<=128*1024*1024,'BOUNDED_REAL_PNG_BYTES')
        with path.open('rb') as f:need(hashlib.file_digest(f,'sha256').hexdigest()==c['sha256'],'ACTUAL_PNG_SHA')
        proof.append({'actor':a.ordinal,'capture':c,'file':str(path),'human_camera_framing_and_art_review_pending':True})
    for a in route.actors.values():
        await snap(a,'initial-healthy');await a.refresh('initial-exact-visual-inventory')
        initial[a.ordinal]=fields(e,a);wallet[a.ordinal]=e.money(a.view)
        need(a.row['world_owner'] is False and e.ids(a.view)==set(reviewed['expected_uids'][str(a.ordinal)]),'EXACT_ORDINARY_EXISTING_UID_BASELINE')
        for template,slot,*_ in CLOTHES:need(len([r for r in e.inventory(a.view) if r['template']==template and r['slot']==slot and r['quantity']==1])==1,'ORIGINAL_THREE_CLOTHES_EQUIPPED')
        await a.command({'kind':'menu','menu':'close'},'initial-world-view')
    need(clients[47]!=clients[48],'TWO_DISTINCT_REAL_CLIENTS')
    pos=[owners[i]['current_position'] for i in (47,48)];distance=math.sqrt(sum((pos[0][k]-pos[1][k])**2 for k in ('x','y','z')))
    need(2.5<=distance<=5,'ROOT_ORDINARY_PARKING_DISTINCT_STANCES_REQUIRED')
    for subject in (route.actors[47],route.actors[48]):
        observer=route.actors[48 if subject.ordinal==47 else 47]
        for template,slot,bit,name,*_ in CLOTHES:
            uid=next(r['id'] for r in e.inventory(subject.view) if r['template']==template and r['slot']==slot)
            label=str(subject.ordinal)+'-'+str(template);off_done=False;restore_attempted=False
            try:
                await ui(subject,uid,name,False,label+'-off');off_done=True
                need(next(r for r in e.inventory(subject.view) if r['id']==uid)['slot']==0,'ACTUAL_SELECTED_CLOTHING_UNEQUIPPED')
                await pair(subject,observer,label+'-off');await capture(subject,label+'-off-preview');await capture(observer,label+'-off-peer')
                restore_attempted=True;await ui(subject,uid,name,True,label+'-restore');off_done=False
                await pair(subject,observer,label+'-on');await capture(subject,label+'-on-preview');await capture(observer,label+'-on-peer')
            finally:
                if off_done and not restore_attempted and route.remaining()>=30:
                    try:
                        state=e.native.read_private(subject.directory/'status.json')
                        need(state.get('complete') is True and state.get('sequence')==subject.sequence and state.get('owner_public_id')==subject.owner,'NO_RESTORE_OVER_PENDING_NATIVE_COMMAND')
                        await ui(subject,uid,name,True,label+'-failure-restore');off_done=False
                    except Exception:restoration_pending.append({'actor':subject.ordinal,'uid':uid})
                elif off_done:restoration_pending.append({'actor':subject.ordinal,'uid':uid})
            await subject.command({'kind':'menu','menu':'close'},label+'-world-restored')
        await subject.refresh('all-original-equipment-restored')
        need(fields(e,subject)==initial[subject.ordinal] and e.money(subject.view)==wallet[subject.ordinal],'ALL_VISIBLE_UID_FIELDS_SLOTS_AND_WALLET_RESTORED')
    for a in route.actors.values():await snap(a,'final-no-injury')
    result={'status':'CLOTHING_STRUCTURED_AND_FRAME_EVIDENCE_TYPED_ART_REVIEW_PENDING','proof':proof,'restoration_pending':restoration_pending,'PNG_bytes':png_bytes,
            'armor_helmet':'PENDING_ORDINARY_QUOTE_BUDGET_AND_FRAME_REVIEW','corpse':'PENDING_NO_PUBLIC_FEED_IN_CURRENT_SNAPSHOT','owner_FP':'MAIN47_SCOPE_NOT_REPEATED','typed_full_fields':'ROOT_REQUIRED','T3_PASS':False}
    need(not restoration_pending and len(json.dumps(result,ensure_ascii=False).encode())<=65536,'NO_PENDING_RESTORATION_AND_SUMMARY64K')
    return result
