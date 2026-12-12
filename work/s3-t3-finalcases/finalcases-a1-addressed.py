#!/usr/bin/env python3
"""Два explicit T3 случая existing t3-r1. Только root opt-in после review/Linux13."""
import argparse
import asyncio
import fcntl
import hashlib
import importlib.util
import json
import math
import os
from pathlib import Path
import re
import stat
import subprocess
import sys
import time
import uuid

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
spec = importlib.util.spec_from_file_location('finalcases_economy', ROOT / 'tools/s3/economic-route.py')
e = importlib.util.module_from_spec(spec)
spec.loader.exec_module(e)
n = e.native
need = e.require
digest = e.digest
ZERO = str(uuid.UUID(int=0))


def load(path, expected):
    need(digest(path) == expected, 'EXPLICIT_INPUT_SHA')
    return n.read_private(path)


def pid_identity(pid):
    need(type(pid) is int and pid > 1, 'OWNED_WORLD_PID')
    raw = subprocess.check_output(['/bin/ps', '-p', str(pid), '-o', 'uid=,lstart='], text=True, timeout=3, env={'LC_ALL':'C'}).strip()
    need(raw.split(maxsplit=1)[0] == str(os.getuid()), 'WORLD_PROCESS_OWNER')
    return raw


class Actor(e.Actor):
    async def command(self, *args, **kwargs):
        until = time.monotonic() + min(self.route.args.command_seconds, self.route.remaining())
        result = await asyncio.wait_for(super().command(*args, **kwargs), max(.01, until-time.monotonic()))
        need(time.monotonic() <= until, 'COMMAND_DEADLINE_AFTER_AWAIT')
        need(not self.owner or result.get('owner_public_id') == self.owner, 'EXACT_OWNER_ACK_SAMPLE')
        return result


class Cases(e.Route):
    def __init__(self, args, values, evidence, bindings, runtime):
        super().__init__(args, values, evidence, time.monotonic())
        self.work_deadline = self.deadline - 120
        self.bindings, self.runtime = bindings, runtime
        self.log = Path(runtime['world_log'])
        self.log_identity = (self.log.stat().st_dev, self.log.stat().st_ino)
        self.pid = pid_identity(runtime['world_pid'])
        start = e.datetime.strptime(self.pid.split(maxsplit=1)[1],'%a %b %d %H:%M:%S %Y').timestamp()
        need(-2 <= args.runtime.stat().st_mtime-start <= 90,'WORLD_START_BINDS_RUNTIME_CREATION')
        self.results = {}

    def operation(self, ordinal, label):
        return str(uuid.uuid5(uuid.UUID(self.values['run_id']), f'finalcases:auction-r1:{ordinal}:{label}'))

    def live(self):
        super().live()
        need(digest(self.args.runtime) == self.args.runtime_sha256
             and (self.log.stat().st_dev, self.log.stat().st_ino) == self.log_identity
             and max(self.args.runtime.parent.glob('runtime-*.json'),key=lambda p:p.stat().st_mtime_ns) == self.args.runtime, 'SAME_RUNTIME_LOG_NO_RESTART')

    def core(self, actor):
        old = self.bindings['actors'][str(actor.ordinal)]
        rows = e.inventory(actor.view)
        need(e.money(actor.view) == old['money'] and actor.owner == old['public_id'], 'BEFORE_WALLET_PUBLIC_ID')
        need({r['id']:r['quantity'] for r in rows} == {r['uid']:r['quantity'] for r in old['items']}, 'BEFORE_ALL_OWN_UID_QUANTITIES')
        return e.money(actor.view), e.uid_hash(rows)

    async def approach(self, actor, target):
        p = (await actor.command({'kind':'snapshot'}, 'surface-anchor'))['current_position']
        x, z = p['x'], p['z']
        saved = self.bindings['actors'][str(actor.ordinal)]['position']
        if math.sqrt((x-10)**2+p['y']**2+(z-10)**2) <= 3.5:
            pass  # Actual legal auction pose; ordinary distinct move/readback still follows.
        elif -8.5 <= x <= 2.31 and 9 <= z <= 13 and abs(x-saved['x']) <= 1.3 and abs(z-saved['z']) <= 1:
            await actor.walk(((.625,z),(.625,6.4),(.625,3.25)), 'inside-real-door')
            points = e.SURFACE_FRONT_AUCTION[:5] if target == (9.5,7.75) else e.SURFACE_FRONT_AUCTION
            await actor.walk(points, 'auction-known-front')
        elif 3.3 <= x <= 4.1 and 9.8 <= z <= 12.75:
            await actor.walk(((3.75,z),(3.75,9),(8.5,9)), 'outside-no-wall-crossing')
        elif -2.4 <= x <= -1.6 and -.4 <= z <= .4 and -.1 <= p['y'] <= .6:
            await actor.move(.5,0,'public-fallback-to-front')
            await actor.walk(e.SURFACE_FRONT_AUCTION[:5] if target == (9.5,7.75) else e.SURFACE_FRONT_AUCTION,'public-fallback-auction-front')
        else:
            raise e.RouteError('UNREVIEWED_ARRIVAL_ANCHOR')
        await actor.move(*target, 'distinct-stance')
        p = (await actor.command({'kind':'snapshot'}, 'stance-actual'))['current_position']
        need(math.sqrt((p['x']-10)**2+p['y']**2+(p['z']-10)**2) <= 3.5, 'ACTUAL_3D_AUCTION_PROXIMITY')

    async def dissolve(self):
        a = self.actors[1]
        await a.boot()
        baseline = self.core(a)
        b = self.bindings; g, room = b['group_before'], b['group_room_before']
        need(room['OwnerId'] == g['Id'] and room['Kind'] == 2 and not room['Closed'], 'EXACT_SQUAD_ROOM_RELATION')
        need(a.view['group']['id'] == g['Id'] and a.view['group']['leaderSelf'] is True
             and a.view['group']['treasury'] == 125 and len(a.view['group']['members']) == 2, 'ACTUAL_EXISTING_LEADER_SQUAD_125')
        need(any(r['id'] == room['Id'] and r['title'].startswith('Бункер отряда') for r in a.view['bunkers']), 'ACTUAL_GROUP_BUNKER_NOT_PERSONAL')
        await a.walk(e.SURFACE_STORAGE_FRONT + e.SURFACE_BENCH_FRONT[::-1][1:] + e.SURFACE_SHARED_BENCH[::-1][1:], 'leader-shared-entrance')
        origin = await self.enter(a, room['Id'], 'dissolve-group-room')
        eq = next(r for r in b['equipment_before'] if r['Kind'] == 0)
        uid = b['cloth_before']['uid']
        await a.move(eq['Position']['X']+.8, eq['Position']['Z']-.8, 'cupboard-physical', tolerance=.15)
        await a.refresh('cupboard-before-deposit')
        container = e.find(a.view['containers'],lambda c:c['id'] == eq['Id'] and c['bunker'] == room['Id'],'FRESH_GROUP_CUPBOARD_RELATION')
        need(not container['items'] and any(r['id'] == uid and r['template'] == 17 and r['slot'] == 0 for r in e.inventory(a.view)), 'FRESH_EMPTY_CUPBOARD_EXISTING_STORAGE_CLOTH')
        await a.request('storage', {'command':'DepositCupboard','equipment':eq['Id'],'item':uid}, 'deposit-obligation')
        container = e.find(a.view['containers'], lambda c:c['id'] == eq['Id'] and c['bunker'] == room['Id'], 'ACTUAL_GROUP_CUPBOARD')
        need(uid not in e.ids(a.view) and any(i['id'] == uid for i in container['items']), 'REAL_NONEMPTY_GROUP_CUPBOARD')
        state = (e.money(a.view), e.uid_hash(e.inventory(a.view)), a.view['group'], a.view['equipment'], a.view['bunkers'], container)
        await a.request('society', {'command':'Dissolve','group':g['Id']}, 'reject-nonempty', expect_error=('все шкафы должны быть пусты',))
        await a.refresh('negative-readback')
        container = e.find(a.view['containers'], lambda c:c['id'] == eq['Id'], 'CUPBOARD_AFTER_REJECT')
        need(state == (e.money(a.view),e.uid_hash(e.inventory(a.view)),a.view['group'],a.view['equipment'],a.view['bunkers'],container), 'NONEMPTY_REJECT_EXACT_NATIVE_INVARIANTS')
        await a.request('storage', {'command':'WithdrawCupboard','equipment':eq['Id'],'item':uid}, 'withdraw-obligation')
        need((e.money(a.view),e.uid_hash(e.inventory(a.view))) == baseline, 'WITHDRAW_ORIGINAL_UID_TREE_WALLET')
        await self.exit_room(a, origin, 'dissolve-exit-before-close')
        request = {'command':'Dissolve','group':g['Id']}
        result = await a.request('society', request, 'dissolve-125')
        need(result.get('group') is None and e.money(a.view) == baseline[0], 'DISSOLVED_NO_TREASURY_PERSONAL_REFUND')
        for old in b['equipment_before']:
            new = e.find(result['equipment'], lambda r:r['id'] == old['Id'], 'OWN_EQUIPMENT_RETAINED')
            need(new['owned'] is True and new['bunker'] == '' and new['slot'] == -1
                 and new['paid'] == old['PaidUntilUnixSeconds'] and new['permanent'] == old['Permanent'], 'EQUIPMENT_UNPLACED_SAME_OWNER_LEASE')
        need(not any(r['id'] == room['Id'] for r in result['bunkers']), 'CLOSED_ROOM_NOT_OFFERED')
        need(any(r['id'] == b['personal_room_before']['Id'] for r in result['bunkers']), 'PERSONAL_ROOM_REMAINS_OFFERED')
        await a.request('storage', {'command':'EnterBunker','point':'shared','bunker':room['Id']}, 'closed-room-reject', expect_error=('закрыт',))
        replay = await a.request('society', request, 'dissolve-replay', operation=self.operation(1,'dissolve-125'))
        need(replay['replayed'] is True and (e.money(a.view),e.uid_hash(e.inventory(a.view))) == baseline, 'DISSOLVE_SAVED_REPLAY_EXACT_CORE')
        self.results['dissolve'] = {'native':'passed','durable_typed_after':'pending','forfeit':125}
        await a.stop()

    async def collect_trace(self, offset, lot, version, started, ended, first_sequence=1, overlap=True):
        marker = 'S3_QA_AUCTION_RACE_TRACE '
        until = time.monotonic()+2
        while True:
            self.live(); need(self.log.stat().st_size-offset <= 524288, 'BOUNDED_CURRENT_WORLD_LOG')
            with self.log.open('rb') as f:
                f.seek(offset); chunk = f.read(524288)
            lines = chunk.decode(errors='replace').splitlines()
            if not chunk.endswith(b'\n'): lines = lines[:-1]
            rows = [json.loads(line.split(marker,1)[1]) for line in lines if marker in line]
            if len(rows) >= 6 or time.monotonic() >= until: break
            await asyncio.sleep(.05)
        n.write_private(self.evidence/('server-race-trace.json' if overlap else 'server-buy-replay-trace.json'), rows)
        need(time.monotonic() <= until, 'TRACE_OBSERVATION_AFTER_AWAIT_DEADLINE')
        plan = self.bindings['race_plan']; selected = {}
        fields = {'purpose','run_id','profile','protocol','sequence','unix_ms','server_monotonic','operation','actor_hash','lot_hash','version','payload_sha256','phase','queue_depth_before'}
        need(len(rows) == 6 and all(set(r) == fields for r in rows)
             and [r['sequence'] for r in rows] == list(range(first_sequence,first_sequence+6)), 'FRESH_SIX_SERVER_PHASE_ROWS')
        for ordinal in (11,12):
            op = plan['operations'][str(ordinal)]; pair = [r for r in rows if r['operation'] == op]
            wire = {'server':self.values['server'],'operation':op,'action':'auction-buy','args':{'lot':lot,'version':version}}
            payload = hashlib.sha256(json.dumps(wire,ensure_ascii=False,separators=(',',':')).encode()).hexdigest()
            actor_hash = hashlib.sha256(f"s3-qa-auction-race-actor-v1:{self.values['run_id']}:{self.values['server']}:{plan['actors'][str(ordinal)]}".encode()).hexdigest()
            lot_hash = hashlib.sha256(f"s3-qa-auction-race-lot-v1:{self.values['run_id']}:{self.values['server']}:{lot}".encode()).hexdigest()
            need([r['phase'] for r in pair] == ['enqueue','lane_start','terminal'], 'ACTUAL_THREE_PHASES_PER_BUYER')
            need([r['server_monotonic'] for r in pair] == sorted(r['server_monotonic'] for r in pair), 'SERVER_MONOTONIC_PHASE_ORDER')
            need(all(r['purpose'] == e.PURPOSE and r['run_id'] == self.values['run_id'] and r['profile'] == n.PROFILE
                     and r['protocol'] == 204 and r['actor_hash'] == actor_hash and r['lot_hash'] == lot_hash
                     and r['payload_sha256'] == payload and r['version'] == version and started-1000 <= r['unix_ms'] <= ended+1000
                     and math.isfinite(r['server_monotonic']) for r in pair), 'SERVER_TRACE_EXACT_ACTOR_PAYLOAD_FRESHNESS')
            selected[ordinal] = pair
        enqueues = [v[0] for v in selected.values()]; terminals = [v[2] for v in selected.values()]
        if overlap:
            need(max(r['sequence'] for r in enqueues) < min(r['sequence'] for r in terminals)
                 and max(enqueues,key=lambda r:r['sequence'])['queue_depth_before'] >= 1, 'SERVER_OBSERVED_ACCEPTED_REQUEST_OVERLAP')

    async def race(self):
        seller, first, second = (self.actors[i] for i in (10,11,12))
        stances = []
        for actor, stance in ((seller,(11.5,9)),(first,(8.5,9)),(second,(9.5,7.75))):
            await actor.boot(); self.core(actor); await self.approach(actor,stance)
            stances.append((await actor.command({'kind':'snapshot'},'distinct-body-readback'))['current_position'])
        need(min(math.hypot(a['x']-b['x'],a['z']-b['z']) for i,a in enumerate(stances) for b in stances[i+1:]) >= 1, 'THREE_DISTINCT_LEGAL_BODY_STANCES')
        before = {a.ordinal:(e.money(a.view),e.ids(a.view)) for a in (seller,first,second)}
        root = next(i['uid'] for i in self.bindings['rifle_tree_before'] if i['template'] == 'Rifle')
        tree = e.subtree(seller.view,root); tree_ids = {r['id'] for r in tree}
        need(tree_ids == {r['uid'] for r in self.bindings['rifle_tree_before']}, 'EXISTING_SELLER_OWNED_THREE_UID_TREE')
        terms = seller.view['auctionTerms']; need(terms['listingFeePercent'] == 1 and terms['saleFeePercent'] == 5, 'ACTUAL_1_5_PERCENT_TERMS')
        reply, quote = await seller.paid('auction-list', {'item':root,'kind':0,'initial':1000,'buyout':0,'duration':min(terms['durations'])}, 'list')
        need(quote['Personal'] == 10 and e.money(reply) == 9990 and e.ids(reply) == before[10][1]-tree_ids, 'REAL_LISTING_QUOTE_FEE_ESCROW')
        lot = e.find(reply['lots'],lambda r:r['own'] and r['status'] == 0 and r['initial'] == 1000,'ACTUAL_PUBLISHED_LOT')
        lot_id, version = lot['id'],lot['version']
        for a in (first,second):
            await a.refresh('race-public-lot')
            r = e.find(a.view['lots'],lambda r:r['id'] == lot_id,'BUYER_PUBLIC_LOT')
            need(r['version'] == version and r['status'] == 0 and r['buyout'] == 1000, 'BOTH_REAL_SAME_VERSION_PRICE')
            a.idle_ready = False
            if a.idle_task: await a.idle_task
        await asyncio.sleep(.35)
        offset = self.log.stat().st_size; started = int(time.time()*1000); dispatch = []
        payloads = {}; until = time.monotonic()+min(self.args.command_seconds,self.remaining())
        for a in (first,second): await a.command_lock.acquire()
        try:
            for a in (first,second):
                need(time.monotonic() < until-.1,'BARRIER_DEADLINE_BEFORE_DISPATCH')
                a.sequence += 1
                payloads[a.ordinal] = {'kind':'request','action':'auction-buy','args':{'lot':lot_id,'version':version},'operation':self.operation(a.ordinal,'buy')}
                n.write_private(a.directory/'control.json', a.envelope(a.sequence,payloads[a.ordinal],until-time.monotonic()))
                dispatch.append({'ordinal':a.ordinal,'sequence':a.sequence,'operation':self.operation(a.ordinal,'buy'),'monotonic':time.monotonic()})
            poll_started = time.monotonic(); acknowledgements = []
            async def poll(a):
                result = await a._command(payloads[a.ordinal],'barrier-buy',a.sequence,True)
                acknowledgements.append({'ordinal':a.ordinal,'monotonic':time.monotonic(),'received_unix':result['response_received_unix_seconds']})
                return result
            results = await asyncio.wait_for(asyncio.gather(*(poll(a) for a in (first,second))),max(.01,until-time.monotonic()))
            need(time.monotonic() <= until, 'BARRIER_AFTER_AWAIT_DEADLINE')
        finally:
            for a in (first,second): a.command_lock.release(); a.idle_ready = True
        ended = int(time.time()*1000)
        n.write_private(self.evidence/'barrier.json',{'dispatch':dispatch,'first_poll_monotonic':poll_started,'both_writes_before_poll':max(r['monotonic'] for r in dispatch)<poll_started,'acknowledgements':acknowledgements,'results':results})
        await self.collect_trace(offset,lot_id,version,started,ended)
        winners, losers = [],[]
        for a,sample in zip((first,second),results):
            need(sample.get('owner_public_id') == a.owner,'EXACT_BARRIER_OWNER_ACK_SAMPLE')
            reply = sample['response']; need(reply['server'] == self.values['server'] and reply['operation'] == self.operation(a.ordinal,'buy'), 'FRESH_BUY_RESPONSE_OPERATION')
            if sample['status'] == 'response_received' and not reply.get('error'):
                a.view = reply; winners.append(a)
            else:
                need(sample['status'] == 'response_error' and any(t in reply.get('error','').lower() for t in ('версия','заверш')), 'TERMINAL_LOSER_NOT_BUSY_TIMEOUT')
                losers.append(a)
        need(len(winners) == len(losers) == 1, 'ONE_WINNER_ONE_TERMINAL_LOSER')
        winner,loser = winners[0],losers[0]
        for a in (seller,first,second): await a.refresh('post-race')
        need(e.money(seller.view) == 10940 and e.money(winner.view) == 9000 and e.money(loser.view) == 10000
             and all(a.view['self']['reserved'] == a.view['self']['pendingAuctionCredit'] == 0 for a in (seller,first,second)), 'EXACT_WALLETS_FEES_60_ESCROW_RELEASED')
        params = {'lot':lot_id,'version':version}
        replay_offset = self.log.stat().st_size; replay_started = int(time.time()*1000)
        replay = await winner.request('auction-buy',params,'winner-replay',operation=self.operation(winner.ordinal,'buy'))
        need(replay['replayed'] is True,'WINNER_SAVED_BUY_REPLAY')
        await loser.request('auction-buy',params,'loser-repeat',operation=self.operation(loser.ordinal,'buy'),expect_error=('версия','заверш'))
        await self.collect_trace(replay_offset,lot_id,version,replay_started,int(time.time()*1000),first_sequence=7,overlap=False)
        pending = e.find(winner.view['lots'],lambda r:r['id'] == lot_id and r['recipient'] and r['status'] == 1,'SINGLE_WINNER_PENDING')
        collect = {'lot':lot_id,'version':pending['version']}
        await winner.request('auction-collect',collect,'collect')
        need(e.ids(winner.view) == before[winner.ordinal][1]|tree_ids and e.uid_hash([r for r in e.inventory(winner.view) if r['id'] in tree_ids]) == e.uid_hash(tree), 'EXACT_ORIGINAL_TREE_ISSUED_ONCE')
        replay = await winner.request('auction-collect',collect,'collect-replay',operation=self.operation(winner.ordinal,'collect'))
        need(replay['replayed'] is True and e.money(winner.view) == 9000 and e.ids(winner.view) == before[winner.ordinal][1]|tree_ids, 'COLLECT_REPLAY_NO_DUPLICATE_OR_PAYMENT')
        for a in (seller,loser): await a.refresh('after-all-replays')
        need(e.money(seller.view) == 10940 and e.ids(seller.view) == before[10][1]-tree_ids
             and e.money(loser.view) == 10000 and e.ids(loser.view) == before[loser.ordinal][1], 'FRESH_SELLER_LOSER_CORE_AFTER_REPLAYS')
        self.results['race'] = {'native':'passed','server_overlap':True,'winner_ordinal':winner.ordinal,'durable_typed_after':'pending','fee_sink':60}


async def run(args):
    need(args.execute_owned_qa and args.run == 't3-r1', 'EXPLICIT_OWNED_QA_REQUIRED')
    manifest = n.read_private(HERE/'manifest-a1-addressed.json'); b = n.read_private(HERE/'private/bindings.json')
    for path,h in manifest['active_source_after_apply_sha256'].items(): need(digest(ROOT/path) == h,'REVIEWED_SOURCE_PIN')
    for path,h in manifest['immutable_input_sha256'].items(): need(digest(ROOT/path) == h,'FROZEN_CASE_INPUT_PIN')
    need(args.client == ROOT/'apps/unity/DevGame/Builds/S1/macOS/DevGameS1.app/Contents/MacOS/DevGameS3' and not args.client.is_symlink()
         and digest(args.client) == manifest['client_sha256'] and digest(ROOT/'apps/unity/DevGame/Builds/S1/linux-arm64/DevGameS1Server') == args.server_sha256, 'MAC25_AND_EXPLICIT_NEW_LINUX13_SHA')
    runtime = load(args.runtime,args.runtime_sha256); values = n.isolated.load('t3-r1')
    need((ROOT/'apps/unity/DevGame/Builds/S1/linux-arm64/DevGameS1Server').stat().st_mtime_ns <= args.runtime.stat().st_mtime_ns, 'SERVER_BINARY_PRECEDES_CURRENT_STARTUP')
    need(runtime['run_id'] == values['run_id'] == b['run_id'] and runtime['server_id'] == values['server'] == b['server_id']
         and runtime['profile'] == n.PROFILE and runtime['protocol_revision'] == 204
         and runtime.get('qa_auction_race_trace') == {'purpose':'devgame-s3-finalcases-race-v1','plan_sha256':digest(HERE/'private/race-plan.json')}, 'EXACT_TRACE_OPTED_OWNED_RUNTIME')
    need(args.runtime.parent == n.isolated.run_path('t3-r1') and args.runtime.name.startswith('runtime-'), 'OWN_RUNTIME_ARTIFACT_PATH')
    log = Path(runtime['world_log']); need(log.parent == n.isolated.run_path('t3-r1')/'logs' and not log.is_symlink()
         and log.name == args.runtime.name.removeprefix('runtime-').removesuffix('.json')+'-world.log', 'OWN_CURRENT_WORLD_LOG')
    member = load(args.member_before,args.member_before_sha256)['result']['snapshot']
    need(str(args.member_before.relative_to(ROOT)) == manifest['member_before']['path']
         and args.member_before_sha256 == manifest['member_before']['sha256'],'FROZEN_ACTOR2_BEFORE_SHA_BINDING')
    others = {m['CharacterId'] for m in b['group_before']['Members']}-{b['actors']['1']['character_id']}
    need(others == {member['character_id']},'ACTOR2_BEFORE_TYPED_MEMBERSHIP_BINDING')
    await asyncio.to_thread(n.owned_common_preflight,values)
    population = n.read_private(n.isolated.run_path('t3-r1')/'private/population.json')
    need(population['run_id'] == values['run_id'] and population['seeded'] is True,'OWN_EXISTING_POPULATION_NO_SEED')
    evidence = HERE/'runs'/('native-'+uuid.uuid4().hex); n.isolated.private_directory(evidence.parent,create=True); evidence.mkdir(mode=0o700)
    route = Cases(args,values,evidence,b,runtime); failure = None; cleanup = []
    for ordinal in (10,11,12):
        row = e.find(population['accounts'],lambda r:r['ordinal'] == ordinal,'FIXED_ROLE')
        need(row['account_id'] == b['actors'][str(ordinal)]['character_id'] and row['world_owner'] is False,'FIXED_ORDINARY_OWNER')
        credential = n.read_private(n.isolated.run_path('t3-r1')/'private'/f'client-{ordinal:02}.json',2048)
        route.actors[ordinal] = Actor(route,ordinal,row,credential)
    task = asyncio.create_task(route.heartbeat())
    try:
        await route.race()
        need(pid_identity(runtime['world_pid']) == route.pid,'SAME_WORLD_PROCESS_START')
    except BaseException as error:
        failure = str(error) if re.fullmatch(r'[A-Z0-9_]{1,120}',str(error)) else type(error).__name__
    finally:
        route.interrupted.set(); task.cancel(); await asyncio.gather(task,return_exceptions=True)
        active = [a for a in route.actors.values() if a.active]
        stopped = await asyncio.gather(*(a.stop() for a in active),return_exceptions=True)
        cleanup.extend(a.ordinal for a,result in zip(active,stopped) if isinstance(result,BaseException))
        for a in route.actors.values():
            if a.client and (not a.client.metrics.get('lease_cleanup_confirmed') or a.client.metrics.get('native_exit_code') != 0): cleanup.append(a.ordinal)
    unchanged = all(digest(ROOT/p) == h for p,h in {**manifest['immutable_input_sha256'],**manifest['active_source_after_apply_sha256']}.items())
    if not unchanged: failure = 'SOURCES_OR_INPUTS_CHANGED'
    actors = [{'ordinal':a.ordinal,'sessions':len(a.transports),'metrics':dict(a.client.metrics) if a.client else None} for a in route.actors.values()]
    summary = {'purpose':'devgame-s3-finalcases-v1','status':'NATIVE_A1_ONLY_TYPED_PENDING' if not failure and not cleanup else 'FAILED','failure':failure,'cleanup_errors':cleanup,'cases':route.results,'actors':actors,'sources_inputs_unchanged':unchanged,'elapsed_seconds':round(time.monotonic()-route.started,3),'runtime_sha256':args.runtime_sha256,'linux13_sha256':args.server_sha256,'typed_after':'pending','t3_go':False}
    summary['mode']='linked-native-continuation-a1-only'; summary['linked_d1_partial']=manifest['linked_d1_partial']; summary['pre_race_native']=manifest['pre_race_native']
    n.write_private(evidence/'summary.json',summary)
    print(json.dumps({'status':summary['status'],'failure':failure,'cleanup_count':len(cleanup),'summary':str(evidence/'summary.json'),'sha256':digest(evidence/'summary.json')}))
    return 0 if not failure and not cleanup else 1


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--execute-owned-qa',action='store_true'); p.add_argument('--run',choices=['t3-r1'],default='t3-r1')
    for field in ('runtime','member-before'): p.add_argument('--'+field,type=Path,required=True); p.add_argument('--'+field+'-sha256',required=True)
    p.add_argument('--server-sha256',required=True)
    p.add_argument('--client',type=Path,default=ROOT/'apps/unity/DevGame/Builds/S1/macOS/DevGameS1.app/Contents/MacOS/DevGameS3')
    args = p.parse_args(); need(args.execute_owned_qa,'EXPLICIT_OWNED_QA_REQUIRED')
    args.runtime=args.runtime.absolute(); args.member_before=args.member_before.absolute(); args.client=args.client.absolute()
    need(all(re.fullmatch('[0-9a-f]{64}',h) for h in (args.runtime_sha256,args.member_before_sha256,args.server_sha256)),'EXPLICIT_CANONICAL_SHA256')
    args.route_id='finalcases-r1'; args.seconds=600; args.command_seconds=25; args.headless=False
    args.probe_command_limit=180; args.probe_status_interval=.2
    fd = os.open(HERE/'private/finalcases.lock',os.O_RDWR|os.O_CREAT|os.O_NOFOLLOW,0o600)
    try:
        info = os.fstat(fd)
        need(stat.S_IMODE(info.st_mode) == 0o600 and info.st_uid == os.getuid() and info.st_nlink == 1,'PRIVATE_OWN_RUN_LOCK')
        fcntl.flock(fd,fcntl.LOCK_EX|fcntl.LOCK_NB)
        raise SystemExit(asyncio.run(run(args)))
    except Exception as error:
        print('FINALCASES_REFUSED_'+type(error).__name__,file=sys.stderr); raise SystemExit(1)
    finally: os.close(fd)


if __name__ == '__main__':
    try: main()
    except Exception as error:
        print('FINALCASES_REFUSED_'+type(error).__name__,file=sys.stderr); raise SystemExit(1)
