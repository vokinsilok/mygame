#!/usr/bin/env python3
"""STAGED S3 personal provenance chain; real native requests, no seed/reset/DB access."""
import argparse
import asyncio
from collections import Counter
import fcntl
import hashlib
import importlib.util
import json
import math
import os
from pathlib import Path
import re
import signal
import stat
import sys
import time
import uuid

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('provenance_economy', ROOT / 'tools/s3/economic-route.py')
economy = importlib.util.module_from_spec(spec)
spec.loader.exec_module(economy)
native, require, PURPOSE = economy.native, economy.require, economy.PURPOSE
NGO_PROTOCOL = 204
S2_ACTION_WIRE = {'Gather': 6, 'CraftBandage': 7}
SOURCES = {0: {'x': -8, 'y': .03, 'z': -12, 'template': 17, 'quantity': 2},
           1: {'x': 8, 'y': .03, 'z': -15, 'template': 19, 'quantity': 2}}
# Координаты/индексы серверных источников сохраняются; стойка Cloth отделена от fence.
GATHER_STANDS = {0: (-8, -10), 1: (8, -13.5)}
SOUTH_FRONT_CLOTH = ((.5, 3.25), (-8, -10))
SOUTH_FRONT_METAL = ((.5, 3.25), (8, -10), (8, -13.5))
SOUTH_CLOTH_METAL = ((-8, -10), (8, -10), (8, -13.5))


def core(view):
    fields = ('id', 'parent', 'template', 'slot', 'quantity', 'condition', 'maximum', 'charge',
              'waterMl', 'boltState', 'chamberState')
    return {'money': economy.money(view), 'items': sorted(({key: row.get(key) for key in fields}
            for row in economy.inventory(view)), key=lambda row: row['id'])}


def quantity(view, uid):
    return next((row['quantity'] for row in economy.inventory(view) if row['id'] == uid), 0)


class ProvenanceRoute(economy.Route):
    def __init__(self, args, values, evidence, row, credential, started):
        super().__init__(args, values, evidence, started)
        self.actor = economy.Actor(self, args.ordinal, row, credential)
        self.actors = {args.ordinal: self.actor}
        self.events, self.requests, self.replays = [], [], []
        self.initial_core = None
        self.craft_replay_gap = False
        self.sale_total = 0
        self.interrupted_craft = None
        self._south_source = None

    def operation(self, ordinal, label):
        return str(uuid.uuid5(uuid.UUID(self.values['run_id']),
                   f'personal-provenance:{self.args.route_id}:{ordinal}:{label}'))

    async def intent(self, action, label, *, source=None, uid=None, operation=None, replay=False, result=1):
        payload = {'kind': 'item-action', 'action': action,
                   'operation': operation or self.operation(self.actor.ordinal, label)}
        if source is not None:
            payload['source_index'] = source
        if uid is not None:
            payload['item'] = uid
        if replay:
            payload['saved_replay'] = True
        sample = await self.actor.command(payload, label)
        response = sample.get('response', {})
        if action == 'CraftBandage' and replay and result == 1 and sample.get('status') == 'production_replay_ack_unavailable':
            # Current StartSurvivalCraft prior-receipt branch has no ACK. This is an explicit gap,
            # not proof that an unchanged previous NV acknowledged this command.
            self.check(response.get('timer_cycle_observed') is False
                       and response.get('owner_nv_before') == response.get('owner_nv_after')
                       and response.get('owner_nv_before', {}).get('operation') != payload['operation'],
                       'CRAFT_REPLAY_GAP_HAS_NO_OLD_ACK_OR_NEW_TIMER')
            self.craft_replay_gap = True
            self.replays.append({'kind': action, 'operation': payload['operation'],
                                 'status': 'unsupported_fresh_ack', 'native_status': 'production_replay_ack_unavailable'})
            return sample
        self.check(sample.get('status') == ('item_action_confirmed' if result == 1 else 'item_action_rejected')
                   and response.get('operation') == payload['operation'] and response.get('result') == result,
                   'REAL_PRODUCTION_EXACT_OPERATION_RESULT')
        if action in S2_ACTION_WIRE:
            self.check(response.get('owner_nv_matches') is True, 'PRODUCTION_OWNER_NV_MATCHES')
            changed = not (action == 'Gather' and replay)
            self.check(response.get('owner_nv_changed') is changed
                       and response.get('transport_transition_observed') is changed, 'PRODUCTION_OWNER_TRANSITION_PRECISION')
            if action == 'Gather' or not replay:
                self.check(response.get('timer_cycle_observed') is True
                           and 0 < response.get('maximum_action_duration', 0) <= 20,
                           'REAL_NONZERO_PRODUCTION_TIMER')
            else:
                self.check(response.get('timer_cycle_observed') is False, 'CRAFT_REPLAY_NO_NEW_TIMER')
        return sample

    async def sell_crafted_result(self, uid):
        a = self.actor
        await a.walk(economy.SURFACE_TRADER_BENCH[::-1], 'crafted-bandage-trader')
        await a.refresh('crafted-bandage-sale-before')
        trader = economy.find(a.view.get('traders', []), lambda row: row.get('near')
                              and row.get('name') == 'Торговец заставы', 'CRAFT_RESULT_TRADER_NOT_NEAR')['id']
        quote = await a.request('shop-sale-quote', {'trader': trader, 'item': uid}, 'crafted-bandage-sale-quote')
        price = quote.get('detail', {}).get('trade', {})
        require(type(price.get('Total')) is int and price['Total'] > 0 and price.get('Token'), 'ACTUAL_CRAFT_SALE_QUOTE')
        before = economy.money(a.view)
        args = {'trader': trader, 'item': uid, 'token': price['Token']}
        op = self.operation(a.ordinal, 'crafted-bandage-sale')
        await a.request('shop-sell', args, 'crafted-bandage-sale', operation=op)
        self.check(uid not in economy.ids(a.view) and economy.money(a.view) == before + price['Total'], 'CRAFT_RESULT_ACTUALLY_SOLD_EXACT_UID_PRICE')
        after = core(a.view)
        reply = await a.request('shop-sell', args, 'crafted-bandage-sale-replay', operation=op)
        self.check(reply.get('replayed') is True and core(a.view) == after, 'CRAFT_SALE_REPLAY_NO_SECOND_PAYMENT')
        self.sale_total = price['Total']
        self.requests.append({'action': 'shop-sell', 'operation': op, 'item': uid, 'actual_total': self.sale_total,
                              'event_id_rule': 'operation', 'earned_general_xp': 5, 'earned_trading_xp': 5,
                              'provenance_retirement': 's3-history-provenance npc-sale; preserve Craft ProofBefore'})

    async def interrupt_new_craft(self, active_run):
        a = self.actor
        cloth = await self.gather(0, 'gather-interrupted-craft-cloth', active_run)
        await self.services('interrupted-craft-return')
        await a.walk(economy.SURFACE_TRADER_BENCH, 'C2-workbench-position')
        await a.refresh('C2-before-reservation')
        before = core(a.view); owner = a.owner
        C2 = self.operation(a.ordinal, 'C2-interrupted-bandage')
        pending = await a.command({'kind': 'item-action', 'action': 'CraftBandage', 'item': cloth,
            'operation': C2, 'stop_after_pending': True}, 'C2-reservation-pending-observed')
        response = pending.get('response', {})
        self.check(pending.get('status') == 'production_pending_observed' and response.get('operation') == C2
                   and response.get('terminal') is False and response.get('pending_timer_observed') is True
                   and response.get('terminal_success_ack_observed') is False and response.get('remaining_seconds', 0) >= 8,
                   'C2_REAL_PENDING_IS_NOT_TERMINAL_SUCCESS')
        await a.stop()
        self.check(a.transports[-1]['metrics'].get('lease_cleanup_confirmed') is True, 'C2_OWN_FIRST_NATIVE_LEASE_CLEANED')
        await a.boot(reconnect=True)
        self.check(a.owner == owner, 'C2_RECONNECTED_SAME_PUBLIC_ID')
        await a.refresh('C2-after-reconnect-prepared')
        self.check(core(a.view) == before and quantity(a.view, cloth) == 2, 'C2_CANCELLED_RESERVATION_PRESERVED_EXACT_CLOTH_AND_UIDS')
        await self.outside('C2-replay-away-from-workbench', from_workbench=True)
        rejected = await self.intent('CraftBandage', 'C2-reservation-only-replay-reject', uid=cloth,
                                     operation=C2, replay=True, result=2)
        await a.refresh('C2-after-rejected-replay')
        self.check(core(a.view) == before and quantity(a.view, cloth) == 2
                   and rejected['response'].get('timer_cycle_observed') is False, 'C2_REJECT_NO_TIMER_RESULT_CONSUMPTION')
        self.interrupted_craft = {'request_operation': C2, 'ingredient_uid': cloth, 'ingredient_quantity': 2,
            'result_uid_rule': 'DeterministicId(request_operation,"result")',
            'completion_operation_rule': 'DeterministicId(request_operation,"complete")',
            'completion_must_be_absent': True, 'reservation_count': 1, 'terminal_replay_result': 2,
            'same_public_id_observed': True, 'pending_response': response}
        native.write_private(self.evidence / 'private-C2-interrupted.json',
                             {'before': before, 'after': core(a.view), 'contract': self.interrupted_craft})

    async def outside(self, label, *, from_workbench=False):
        points = economy.SURFACE_BENCH_FRONT if from_workbench else economy.SURFACE_FRONT_TRADER[::-1]
        await self.actor.walk(points, label + '-garage-front')
        await self.actor.move(0, 2.4, label + '-outer-door')

    async def services(self, label):
        if self._south_source is not None:
            points = SOUTH_FRONT_CLOTH if self._south_source == 0 else SOUTH_FRONT_METAL
            await self.actor.walk(points[::-1], label + '-south-return-to-garage-front')
            self._south_source = None
        await self.actor.move(0, 2.4, label + '-outer-door')
        await self.actor.move(0, 5.2, label + '-inner-door')
        await self.actor.move(-1.5, 6, label + '-trader')
        await self.actor.refresh(label + '-view')

    async def gather(self, source, label, run):
        point = SOURCES[source]
        if self._south_source is None:
            points = SOUTH_FRONT_CLOTH if source == 0 else SOUTH_FRONT_METAL
        elif self._south_source == source:
            points = (GATHER_STANDS[source],)
        else:
            points = SOUTH_CLOTH_METAL if source == 1 else SOUTH_CLOTH_METAL[::-1]
        await self.actor.walk(points, label + '-source-approach')
        self._south_source = source
        arrival = await self.actor.command({'kind': 'snapshot'}, label + '-source-stance-readback')
        position = arrival.get('current_position', {})
        require(arrival.get('status') == 'snapshot_ready' and all(type(position.get(axis)) in (int, float)
                and math.isfinite(position[axis]) for axis in ('x', 'y', 'z')), 'GATHER_STAND_READBACK_SCHEMA')
        stand = GATHER_STANDS[source]
        self.check(math.hypot(position['x'] - stand[0], position['z'] - stand[1]) <= .8, 'GATHER_LEGAL_STAND_PRECISION')
        self.check(math.dist((position['x'], position['y'], position['z']), (point['x'], point['y'], point['z'])) <= 2.5,
                   'GATHER_ACTUAL_NODE_IN_PRODUCTION_RANGE')
        await self.actor.refresh(label + '-before')
        before = core(self.actor.view)
        op = self.operation(self.actor.ordinal, label)
        sample = await self.intent('Gather', label, source=source, operation=op)
        await self.actor.refresh(label + '-after')
        added = economy.ids(self.actor.view) - {row['id'] for row in before['items']}
        self.check(len(added) == 1, 'GATHER_ONE_NEW_UID')
        uid = next(iter(added))
        item = economy.find(economy.inventory(self.actor.view), lambda row: row['id'] == uid, 'GATHER_RESULT_MISSING')
        self.check(item['template'] == point['template'] and item['quantity'] == point['quantity']
                   and item['parent'] == str(uuid.UUID(int=0)) and economy.money(self.actor.view) == before['money'],
                   'GATHER_ACTUAL_ROOT_RESULT')
        after = core(self.actor.view)
        replay = await self.intent('Gather', label + '-saved-replay', source=source, operation=op, replay=True)
        await self.actor.refresh(label + '-after-replay')
        self.check(core(self.actor.view) == after, 'GATHER_REPLAY_NO_EXTRA_ITEM_QUANTITY_OR_MONEY')
        self.events.append({'action': 'Gather', 'request_operation': op, 'commit_operation': op,
            'result_uid': uid, 'source_index': source, 'source_namespace': 's2-source-' + str(source),
            'template': point['template'], 'quantity': 2, 'active_run': run,
            'event_id_rule': 'DeterministicId(commit_operation,"s3-result")',
            'result_uid_rule': 'DeterministicId(request_operation,"result")'})
        self.replays.append({'kind': 'Gather', 'operation': op, 'status': 'timer_cycle_and_unchanged_core',
                             'fresh_owner_nv_transition': replay['response']['transport_transition_observed']})
        native.write_private(self.evidence / ('private-' + label + '.json'),
                             {'before': before, 'after': after, 'first': sample['response'], 'replay': replay['response'],
                              'navigation': {'source_index': source, 'server_node': {axis: point[axis] for axis in ('x', 'y', 'z')},
                                             'legal_stand': {'x': stand[0], 'z': stand[1]}, 'actual_position': position}})
        return uid

    async def accept(self, quest, title, label):
        before = {row['id'] for row in self.actor.view.get('runs', [])}
        require(any(row['id'] == quest for row in self.actor.view.get('questDefinitions', [])), 'PREPARED_CHAIN_NOT_AVAILABLE')
        op = self.operation(self.actor.ordinal, label)
        await self.actor.request('quest-accept', {'quest': quest, 'group': False}, label, operation=op)
        run_row = economy.find(self.actor.view.get('runs', []), lambda row: row['id'] not in before
                           and row['status'] == 0 and row['group'] is False and row['title'] == title,
                           'EXACT_PERSONAL_RUN_NOT_OBSERVED')
        objective, count, template = ('cloth', 2, 'Cloth') if quest == 'zastava-supply' else ('metal', 3, 'Metal')
        self.check(len(run_row['objectives']) == 1 and run_row['objectives'][0]['id'] == objective
                   and run_row['objectives'][0]['required'] == count and run_row['objectives'][0]['template'] == template,
                   'PREPARED_CHAIN_OBJECTIVE_CONTRACT')
        run = run_row['id']
        self.requests.append({'action': 'quest-accept', 'operation': op, 'run': run, 'quest': quest})
        return run

    async def submit(self, run, objective, uid, count, label):
        await self.actor.refresh(label + '-before')
        before = quantity(self.actor.view, uid)
        params = {'run': run, 'objective': objective, 'item': uid, 'quantity': count}
        op = self.operation(self.actor.ordinal, label)
        await self.actor.request('quest-submit', params, label, operation=op)
        self.check(quantity(self.actor.view, uid) == before - count, 'QUEST_SUBMIT_EXACT_OWN_GATHERED_UID')
        after = core(self.actor.view)
        progress = next(row for row in self.actor.view['runs'] if row['id'] == run)
        reply = await self.actor.request('quest-submit', params, label + '-saved-replay', operation=op)
        self.check(reply.get('replayed') is True and core(self.actor.view) == after
                   and next(row for row in self.actor.view['runs'] if row['id'] == run) == progress,
                   'QUEST_SUBMIT_REPLAY_NO_SECOND_DESTRUCTION')
        self.requests.append({'action': 'quest-submit', 'operation': op, **params})

    async def complete(self, run, reward, label):
        before = economy.money(self.actor.view)
        op = self.operation(self.actor.ordinal, label)
        await self.actor.request('quest-complete', {'run': run}, label, operation=op)
        self.check(economy.money(self.actor.view) == before + reward
                   and next(row for row in self.actor.view['runs'] if row['id'] == run)['status'] == 1,
                   'QUEST_COMPLETED_MONEY_FIXED_ONCE')
        after = core(self.actor.view)
        reply = await self.actor.request('quest-complete', {'run': run}, label + '-saved-replay', operation=op)
        self.check(reply.get('replayed') is True and core(self.actor.view) == after, 'QUEST_COMPLETE_REPLAY_NO_SECOND_REWARD')
        self.requests.append({'action': 'quest-complete', 'operation': op, 'run': run})

    async def execute(self):
        a = self.actor
        await a.refresh('unused-ordinary')
        require(economy.money(a.view) == 10000 and a.view.get('group') is None and not a.view.get('runs')
                and not a.view.get('rewards') and any(q['id'] == 'zastava-supply' for q in a.view.get('questDefinitions', []))
                and not any(q['id'] == 'zastava-workshop' for q in a.view.get('questDefinitions', [])),
                'ORDINARY_ACTOR_ALREADY_USED_NO_RESET')
        self.initial_core = core(a.view)
        initial_metal = economy.item(a.view, 19, 6)['id']
        await self.services('supply-start')
        supply = await self.accept('zastava-supply', 'Запас торговой заставы', 'accept-supply')
        await self.outside('supply-exit')
        cloth = await self.gather(0, 'gather-supply-cloth', supply)
        await self.services('supply-return')
        await self.submit(supply, 'cloth', cloth, 2, 'submit-supply-cloth')
        await self.complete(supply, 150, 'complete-supply')
        await self.claim_supply()
        workshop = await self.accept('zastava-workshop', 'Металл с дороги', 'accept-workshop')
        baseline = core(a.view)
        negative_op = self.operation(a.ordinal, 'reject-synthetic-metal')
        await a.request('quest-submit', {'run': workshop, 'objective': 'metal', 'item': initial_metal, 'quantity': 1},
                        'reject-synthetic-metal', expect_error=('доказанной', 'происхожд', 'добычи'), operation=negative_op)
        await a.refresh('after-synthetic-metal-rejection')
        self.check(core(a.view) == baseline, 'SYNTHETIC_METAL_NOT_PERSONAL_PROVENANCE')
        self.requests.append({'action': 'quest-submit-rejected', 'operation': negative_op, 'run': workshop})
        await self.outside('workshop-exit')
        metal_a = await self.gather(1, 'gather-workshop-metal-a', workshop)
        metal_b = await self.gather(1, 'gather-workshop-metal-b', workshop)
        craft_cloth = await self.gather(0, 'gather-craft-cloth', workshop)
        await self.services('workshop-return')
        await a.walk(economy.SURFACE_TRADER_BENCH, 'workbench-position')
        await a.refresh('craft-before')
        before_craft = core(a.view)
        craft_op = self.operation(a.ordinal, 'craft-bandage')
        await self.intent('CraftBandage', 'craft-bandage', uid=craft_cloth, operation=craft_op)
        await a.refresh('craft-after')
        new_ids = economy.ids(a.view) - {row['id'] for row in before_craft['items']}
        self.check(len(new_ids) == 1 and quantity(a.view, craft_cloth) == 0, 'CRAFT_CONSUMED_EXACT_NEW_CLOTH')
        bandage = next(iter(new_ids))
        self.check(economy.find(economy.inventory(a.view), lambda row: row['id'] == bandage, 'CRAFT_BANDAGE_MISSING')['template'] == 11
                   and quantity(a.view, bandage) == 1, 'CRAFT_REAL_BANDAGE_RESULT')
        self.events.append({'action': 'CraftBandage', 'request_operation': craft_op,
            'commit_operation_rule': 'DeterministicId(request_operation,"complete")', 'result_uid': bandage,
            'result_uid_rule': 'DeterministicId(request_operation,"result")', 'ingredient_uid': craft_cloth,
            'template': 11, 'quantity': 1, 'active_run': workshop,
            'event_id_rule': 'DeterministicId(commit_operation,"s3-result")'})
        craft_after = core(a.view)
        await self.sell_crafted_result(bandage)
        await self.outside('C1-completed-replay-away-from-workbench')
        # A new real Hands request makes the old Craft NV insufficient as a replay proof.
        food = economy.item(a.view, 9)['id']
        await self.intent('Hands', 'craft-replay-ack-challenge', uid=food)
        await a.refresh('craft-replay-changed-ACK-baseline')
        replay_baseline = core(a.view)
        replay = await self.intent('CraftBandage', 'craft-saved-replay-after-hands', uid=craft_cloth,
                                   operation=craft_op, replay=True)
        await a.refresh('craft-after-replay-attempt')
        self.check(core(a.view) == replay_baseline and bandage not in economy.ids(a.view),
                   'C1_SOLD_RESULT_REPLAY_NO_NEW_ITEM_TIMER_OR_MONEY')
        native.write_private(self.evidence / 'private-craft.json', {'before': before_craft, 'after': craft_after,
            'replay_baseline_after_hands': replay_baseline,
            'replay_status': replay.get('status'), 'fresh_ack_gap': self.craft_replay_gap})
        await self.interrupt_new_craft(workshop)
        await self.services('workshop-final-submit')
        await a.refresh('before-metal-submit')
        await self.submit(workshop, 'metal', metal_a, 2, 'submit-workshop-metal-a')
        await self.submit(workshop, 'metal', metal_b, 1, 'submit-workshop-metal-b')
        self.check(quantity(a.view, metal_b) == 1 and quantity(a.view, initial_metal) == 6, 'REAL_METAL_REMAINDER_SYNTHETIC_UNTOUCHED')
        await self.complete(workshop, 250, 'complete-workshop')
        self.check(economy.money(a.view) == 10400 + self.sale_total and not a.view.get('rewards')
                   and any(q['id'] == 'zastava-supply-repeat' for q in a.view.get('questDefinitions', [])),
                   'PERSONAL_CHAIN_MONEY_ITEMS_ACCESS')
        final = await a.command({'kind': 'snapshot'}, 'final-progression-NV')
        native.write_private(self.evidence / 'native-final.json', {'core': core(a.view), 'owner_snapshot': final})
        native.write_private(self.evidence / 'root-typed-readback-required.json', {'purpose': PURPOSE,
            'run_id': self.values['run_id'], 'server_id': self.values['server'], 'actor_ordinal': a.ordinal,
            'actor_id': a.row['account_id'], 'initial_core': self.initial_core, 'expected_final_core': core(a.view),
            'events': self.events, 'quest_requests': self.requests, 'replay_evidence': self.replays,
            'C1_crafted_result_sold_uid': bandage, 'C1_sale_actual_total': self.sale_total,
            'C2_interrupted_craft': self.interrupted_craft,
            'craft_replay_fresh_ack_gap': self.craft_replay_gap,
            'expected_earned_delta': {'GeneralXp': 335, 'GatheringXp': 75, 'CraftingXp': 5, 'TradingXp': 5,
                                     'Money': 400 + self.sale_total,
                                     'NpcReputation': {'zastava-trader': 10 + self.sale_total // 1000, 'zastava-registrar': 10}},
            'checks': ['Format6 decode after own native+lease cleanup; compare every UID/template/parent/H/M/quantity and money',
                       'Every Gather request has exactly one ledger/world receipt, event s3-result and harvest entity write; no replay XP/stock/item duplicate',
                       'Metal provenance eligible for workshop only when personally gathered after accept; submit2+1 consumes3 and leaves1 tied to own Gather event',
                       'Synthetic baseline metal6 unchanged; rejected synthetic submit receipt absent',
                       'Supply gathered cloth2 consumed once; supply Bandage2 claimed once; immutable rights retained',
                       'C1 start and deterministic complete receipts once each; one Craft event. Crafted Bandage sold: s3-history-provenance npc-sale retirement must preserve ProofBefore/RetiredQuantity; active proof may be pruned',
                       'C1 replay succeeds after actual result UID sale, HandsFood, outside workbench; no extra result/XP/timer',
                       'C2 reservation exactly once, deterministic complete absent, no C2 Craft event/result UID; same publicID reconnect preserves new Cloth2/UID and sameC2 rejects without timer',
                       'General335/Gathering75/Crafting5/Trading5 and money400+actualsale are earned deltas; interrupted C2 gives zero Craft XP',
                       'No target damage/combat/recovery/soak claim; any missing fresh native ACK remains a gap']})

    async def claim_supply(self):
        a = self.actor
        reward = economy.find(a.view.get('rewards', []), lambda row: row['title'] == 'Запас торговой заставы', 'SUPPLY_REWARD_MISSING')
        bandage = economy.find(reward['items'], lambda row: row['id'] == 'bandage' and row['remaining'] == 2, 'SUPPLY_BANDAGE_REWARD')
        params = {'reward': reward['id'], 'item': bandage['id'], 'quantity': 1}
        op = self.operation(a.ordinal, 'claim-supply-first')
        await a.request('quest-claim', params, 'claim-supply-first', operation=op)
        after = core(a.view)
        reply = await a.request('quest-claim', params, 'claim-supply-first-replay', operation=op)
        self.check(reply.get('replayed') is True and core(a.view) == after, 'CLAIM_REPLAY_NO_EXTRA_REWARD_UID')
        await a.request('quest-claim', params, 'claim-supply-second')
        self.check(not a.view.get('rewards'), 'SUPPLY_ITEMS_FULLY_CLAIMED')
        self.requests.append({'action': 'quest-claim-first', 'operation': op, **params})
        self.requests.append({'action': 'quest-claim-second',
                              'operation': self.operation(a.ordinal, 'claim-supply-second'), **params})


async def run(args):
    started = time.monotonic(); values = native.isolated.load(args.run)
    ack_path = ROOT / 'apps/unity/DevGame/Assets/DevGame/S1/Server/S3ActionAckServer.cs'
    require(economy.digest(ack_path) == args.ack_source_sha256, 'REVIEWED_ACK_SOURCE_SHA_MISMATCH')
    ack_source = ack_path.read_text()
    ack_filter = re.search(r'bool\s+S3UiItemAction\([^)]*\)\s*=>\s*([^;]+);', ack_source)
    require(ack_filter is not None and all('S2Action.' + action in ack_filter[1] for action in S2_ACTION_WIRE),
            'PRODUCTION_GATHER_CRAFT_ACK_CONTRACT_NOT_READY')
    executable = args.client.absolute()
    require(executable.is_file() and not executable.is_symlink() and executable.name in ('DevGameS3', 'DevGameS3.exe')
            and os.access(executable, os.X_OK) and economy.digest(executable) == args.client_sha256, 'NATIVE_BINARY_SHA')
    args.client = executable
    population = native.read_private(native.isolated.run_path(args.run) / 'private/population.json')
    require(population.get('purpose') == PURPOSE and population.get('run_id') == values['run_id']
            and population.get('server_id') == values['server'] and population.get('seeded') is True, 'OWNED_POPULATION')
    row = economy.find(population['accounts'], lambda row: row['ordinal'] == args.ordinal, 'ORDINARY_ORDINAL_MISSING')
    require(row.get('kind') == 'economy-basic' and row.get('world_owner') is False, 'ORDINARY_PROFILE_ONLY')
    lock = os.open(native.isolated.run_path(args.run) / 'private/.provenance-route.lock', os.O_RDWR | os.O_CREAT | os.O_NOFOLLOW, 0o600)
    try:
        info = os.fstat(lock)
        require(stat.S_ISREG(info.st_mode) and info.st_uid == os.getuid() and info.st_nlink == 1
                and stat.S_IMODE(info.st_mode) == 0o600, 'PRIVATE_ROUTE_LOCK')
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        await asyncio.to_thread(native.owned_common_preflight, values)
        credential = native.read_private(native.isolated.run_path(args.run) / f'private/client-{args.ordinal:02}.json', 2048)
        output = ROOT / 'work/s3-t3-economy/provenance-native'
        native.isolated.private_directory(output, create=True)
        evidence = output / (args.run + '-' + args.route_id + '-' + uuid.uuid4().hex[:12])
        native.isolated.private_directory(evidence, create=True)
        route = ProvenanceRoute(args, values, evidence, row, credential, started)
        sources = economy.source_hashes()
        for path in ('tools/s3/provenance-route.py', 'apps/unity/DevGame/Assets/DevGame/S1/Server/S2SurvivalServer.cs',
                     'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S2Rules.cs',
                     'apps/unity/DevGame/Assets/DevGame/S1/Server/S3ActionAckServer.cs'):
            sources[path] = economy.digest(ROOT / path)
        native.write_private(evidence / 'sources-before.json', sources)
        for sig in (signal.SIGINT, signal.SIGTERM):
            asyncio.get_running_loop().add_signal_handler(sig, route.interrupted.set)
        heartbeat = asyncio.create_task(route.heartbeat()); failure = cleanup = None
        try:
            await route.actor.boot()
            await route.execute()
        except Exception as error:
            failure = economy.code(error)
        finally:
            route.interrupted.set(); heartbeat.cancel(); await asyncio.gather(heartbeat, return_exceptions=True)
            try:
                await route.actor.stop()
            except Exception as error:
                cleanup = economy.code(error)
        after_sources = {name: economy.digest(ROOT / name) for name in sources}
        native.write_private(evidence / 'sources-after.json', after_sources)
        if sources != after_sources:
            failure = failure or 'SOURCE_CHANGED_DURING_ROUTE'
        summary = {'purpose': PURPOSE, 'profile': native.PROFILE, 'protocol': NGO_PROTOCOL,
            'actor_ordinal': args.ordinal, 'native_chain_complete': failure is None, 'failure': failure,
            'failure_step': route.step if failure else None, 'cleanup_error': cleanup,
            'lease_cleanup_confirmed': route.actor.client.metrics.get('lease_cleanup_confirmed') if route.actor.client else None,
            'checks': dict(route.checks), 'operations': len(route.requests), 'produced_events': len(route.events),
            'C1_sale_actual_total': route.sale_total, 'C2_interruption_observed': route.interrupted_craft is not None,
            'native_sessions': len(route.actor.transports),
            'all_own_leases_cleaned': all(row['metrics'].get('lease_cleanup_confirmed') is True for row in route.actor.transports),
            'money': economy.money(route.actor.view) if route.actor.view else None,
            'uid_hash': economy.uid_hash(economy.inventory(route.actor.view)) if route.actor.view else None,
            'elapsed_seconds': round(time.monotonic() - started, 3), 'deadline_seconds': args.seconds,
            'craft_replay_fresh_ack_gap': route.craft_replay_gap, 'durable_typed_readback_pending': True,
            'xp_exact_not_in_owner_projection': True, 'runtime_fragment_pass': False, 't3_go': False,
            'not_verified': ['Post-cleanup typed PG provenance/receipts/XP', 'AI threat and stock availability until run',
                             'Recovery/load/soak/Windows', 'Craft saved replay fresh ACK if reported gap']}
        native.write_private(evidence / 'summary.json', summary)
        native.write_private(evidence / 'private-transports.json', route.actor.transports)
        print('Personal provenance: ' + (failure or ('chain complete; Craft replay ACK gap' if route.craft_replay_gap else 'native chain complete; typed readback pending'))
              + '; ' + str(evidence / 'summary.json'))
        return 1 if failure or cleanup or summary['lease_cleanup_confirmed'] is not True else 2 if route.craft_replay_gap else 0
    finally:
        os.close(lock)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--run', required=True)
    parser.add_argument('--route-id', required=True)
    parser.add_argument('--ordinal', type=int, choices=(8, 9), default=8)
    parser.add_argument('--client', type=Path, required=True)
    parser.add_argument('--client-sha256', required=True)
    parser.add_argument('--ack-source-sha256', required=True, help='Reviewed production ACK source from the coherent build; no native starts if Gather/Craft are filtered')
    parser.add_argument('--seconds', type=int, default=900)
    args = parser.parse_args()
    if not re.fullmatch(r'[a-zA-Z0-9_-]{1,48}', args.route_id) or not all(re.fullmatch(r'[0-9a-f]{64}', value) for value in (args.client_sha256, args.ack_source_sha256)) or not 120 <= args.seconds <= 900:
        parser.error('route-id1..48 ASCII, client/ack-source SHA64hex, deadline120..900 seconds')
    args.headless = True; args.probe_command_limit = 360; args.probe_status_interval = .2; args.probe_metrics_only = False
    try:
        return asyncio.run(run(args))
    except Exception as error:
        print('Personal provenance setup rejected: ' + economy.code(error), file=sys.stderr)
        return 1


if __name__ == '__main__':
    raise SystemExit(main())
