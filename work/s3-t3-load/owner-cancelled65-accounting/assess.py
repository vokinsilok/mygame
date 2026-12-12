"""Адресная сверка уже остановленного прогона; только чтение сохранённых JSON."""
from pathlib import Path
import copy
import hashlib
import json
import math
import os

ROOT = Path('/Users/vokinsilok/DevGame')
P = ROOT / 'work/s3-t3-stand/stands/t3-load-meshy-r1/private'
B = P / 'retake-capture-5a582c71cff549368f7a036ba7493122'
A = P / 'retake-capture-2cc8168b2df54785bdd5e9635151b1c5'
S = ROOT / 'work/s3-t3-load/t3-load-meshy-r1-20261121-145303-f07e7257/summary.json'
def load(p):
    return json.loads(p.read_text())
def ref(p):
    return {'path': str(p), 'sha256': hashlib.sha256(p.read_bytes()).hexdigest()}
b = load(B / 'decoded-current-baseline.json')
a = load(A / 'decoded-current-baseline.json')
s = load(S)
assert s['failure'] == 'INTERRUPTED' and s['measured_seconds'] == 0
assert a['run_id'] == b['run_id'] == s['run_id']
assert a['server_id'] == b['server_id'] == s['server_id']
assert len(a['characters']) == len(b['characters']) == len(s['clients']) == 50
active = {c['ordinal'] for c in s['clients'] if c['cleanup']['native_exit_code'] is not None}
assert active == set(range(40))
assert all(c['cleanup']['native_exit_code'] == 0 and c['cleanup']['lease_cleanup_confirmed'] is True for c in s['clients'][:40])
assert all(c['fees'] == c['purchases'] == c['storage_cycles'] == c['storage_deposits'] == c['storage_withdrawals'] == c['actions'].get('bank-transfer', 0) == 0 for c in s['clients'])
protected_exceptions = {'row_version', 'state_sha256', 'position', 'position_single_bits', 'vitals', 'played_seconds', 'items', 'item_single_bits', 'weight_grams'}
uses = food = water = removed = 0
uids = set()
for old, new, client in zip(b['characters'], a['characters'], s['clients']):
    i = old['ordinal']
    assert i == new['ordinal'] == client['ordinal']
    assert {k:v for k,v in old.items() if k not in protected_exceptions} == {k:v for k,v in new.items() if k not in protected_exceptions}, ('PROTECTED', i)
    assert new['row_version'] >= old['row_version'] and new['played_seconds'] >= old['played_seconds']
    assert all(math.isfinite(v) for v in new['position'].values())
    assert i in active or old == new
    expected = {v['Id']: copy.deepcopy(v) for v in old['items']}
    expected_bits = {v['id']: v for v in old['item_single_bits']}
    weight = old['weight_grams']
    for uid, ack in client['supply_use_acks'].items():
        item = expected[uid]
        assert ack['confirmedUseCount'] == 1 and ack['first_preQuantity'] == item['Quantity'] == 1
        assert ack['Template'] == item['Template'] and item['Template'] in (9, 10)
        uses += 1
        if item['Template'] == 9:
            assert ack['expected_food_units'] == 1 and ack['expected_water_ml'] == 0
            food += 1
            weight -= 400
            del expected[uid]
        else:
            assert ack['expected_food_units'] == 0 and ack['expected_water_ml'] == 250
            assert ack['first_preWaterMl'] == item['WaterMl'] >= 250
            water += 250
            weight -= 250
            item['WaterMl'] -= 250
            item['Quantity'] = (item['WaterMl'] + 999) // 1000
            if not item['Quantity']:
                weight -= 100
                del expected[uid]
        if uid not in expected:
            del expected_bits[uid]
            removed += 1
    # Единственная порция Food из ранее удерживаемой Water штатно убирает
    # эту Water в Storage: ProposeHands, S2Rules.cs:35–40.
    if client['supply_use_acks'] and all(v['Template'] == 9 for v in client['supply_use_acks'].values()):
        assert client['actions'].get('Hands') == 1
        for item in expected.values():
            if item['Slot'] == 9:
                assert item['Template'] == 10
                item['Slot'] = 0
    assert expected == {v['Id']:v for v in new['items']}, ('ALL_13_ITEM_FIELDS', i)
    assert expected_bits == {v['id']:v for v in new['item_single_bits']}, ('ITEM_SINGLE_BITS', i)
    assert weight == new['weight_grams'], ('WEIGHT', i)
    assert not (uids & set(expected))
    uids.update(expected)
    for k, v in old['vitals'].items():
        nv = new['vitals'][k]
        if nv != v:
            assert i in active and k in {'Hunger', 'Thirst', 'Fatigue'}
            assert math.isfinite(nv) and 0 <= nv <= 100
            if k == 'Fatigue':
                assert nv >= v
assert (uses, food, water, removed, len(uids)) == (9, 3, 1500, 8, 2068)
p0, p1 = copy.deepcopy(b['whole_typed_progress']), copy.deepcopy(a['whole_typed_progress'])
o0, o1 = p0.pop('ProcessedOperations'), p1.pop('ProcessedOperations')
assert len(o0) == len(set(o0)) and len(o1) == len(set(o1)) and set(o0) <= set(o1)
for key in p0['Characters']:
    t0 = p0['Characters'][key].pop('PlayedSeconds')
    t1 = p1['Characters'][key].pop('PlayedSeconds')
    assert t1 >= t0
assert p0 == p1
c0, c1 = load(B/'current-common-readonly.json'), load(A/'current-common-readonly.json')
assert c1['transaction_read_only'] == 'on' and c1['isolation'] == 'repeatable read'
assert all(c0[k] == c1[k] for k in ('marker','database','role'))
assert {x['id'] for x in c0['accounts']} == {x['id'] for x in c1['accounts']}
assert len(c1['leases']) == 50 and all(x['state'] == 'stopped' for x in c1['leases'])
capture = load(A/'capture-proof.json')
assert capture['actual_both_startup_and_transaction_RO_RR'] is True and capture['mutations_or_reseed'] is False
out = {'status':'STOPPED65_ORDINARY_CONSUMPTION_ACCOUNTED_PROTECTED_STATE_EXACT',
       'before':ref(B/'decoded-current-baseline.json'), 'after':ref(A/'decoded-current-baseline.json'),
       'summary':ref(S), 'capture':ref(A/'capture-proof.json'), 'common':ref(A/'current-common-readonly.json'),
       'assessor':ref(Path(__file__)), 'started_native0_lease_ack':40, 'unstarted_payloads_exact':10,
       'use_acks':uses, 'food_units':food, 'water_ml':water, 'consumed_uids':removed,
       'remaining_unique_uids':len(uids), 'all_remaining_item_fields_bits_weight_exact':True,
       'all_wallets_ammunition_health_body_identity_skills_xp_exact':True,
       'whole_other_progress_exact_except_monotonic_played_and_added_operations':True,
       'operation_counts':[len(o0),len(o1)], 'all50_latest_leases_stopped':True,
       'reset_refund_reseed_or_state_write':False, 'capacity_or_soak_pass':False,
       'owner_deferred_large_tests_to_T5':True}
with (A/'baseline-assessment.json').open('x') as f:
    json.dump(out,f,ensure_ascii=False,indent=2)
    f.write('\n')
print(json.dumps({'status':out['status'], 'assessment':ref(A/'baseline-assessment.json')}))
