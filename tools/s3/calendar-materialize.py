#!/usr/bin/env python3
"""Локально материализует календарный native-маршрут из private fixture evidence; сервисов не запускает."""
import argparse
import json
import os
from pathlib import Path
import stat
import uuid

ROOT = Path(__file__).resolve().parents[2]
PURPOSE = 'devgame-s3-qa-v1'


def require(value, code):
    if not value:
        raise ValueError(code)


def read(path):
    path = path.absolute()
    require(not any(p.is_symlink() for p in (path, *path.parents)), 'PRIVATE_SYMLINK')
    descriptor = os.open(path, os.O_RDONLY | os.O_NOFOLLOW)
    with os.fdopen(descriptor, 'rb') as stream:
        info = os.fstat(stream.fileno())
        require(stat.S_ISREG(info.st_mode) and stat.S_IMODE(info.st_mode) == 0o600
                and info.st_uid == os.getuid() and info.st_nlink == 1 and info.st_size < 1048576, 'PRIVATE_FILE')
        return json.load(stream)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--run', choices=['t3-calendar-r1', 't3-calendar-r2'], required=True)
    parser.add_argument('--phase', choices=['live', 'collect', 'rent-recovery', 'withdraw'], required=True)
    parser.add_argument('--world', type=Path, help='Существующий private inspect-world; обязательно после live')
    parser.add_argument('--label', required=True, help='Новое evidence имя без перезаписи')
    args = parser.parse_args()
    require(args.label.isascii() and 1 <= len(args.label) <= 48 and all(c.isalnum() or c == '-' for c in args.label), 'LABEL')
    stand = ROOT / 'work/s3-t3-stand/stands' / args.run
    for directory in (stand, stand / 'private', stand / 'evidence'):
        info = directory.lstat()
        require(stat.S_ISDIR(info.st_mode) and stat.S_IMODE(info.st_mode) == 0o700
                and info.st_uid == os.getuid(), 'PRIVATE_DIRECTORY')
    config = read(stand / 'private/config.json')
    seed = read(stand / 'evidence/population-seed.json')
    require(config.get('purpose') == PURPOSE and config.get('initial_profile') == 'calendar-offline-v1'
            and config.get('run') == args.run and seed.get('run_id') == config['run_id']
            and seed.get('server_id') == config['server'], 'CALENDAR_IDENTITY')
    result = seed['result']; calendar = result['calendar']
    require(result['initial_profile'] == 'calendar-offline-v1' and calendar['synthetic_prehistory'] is True, 'CALENDAR_SEED')
    states = {row['ordinal']: row['snapshot'] for row in result['declarations']}
    world = None
    if args.phase != 'live':
        require(args.world is not None, 'DURABLE_WORLD_REQUIRED')
        world = read(args.world)
        require(world.get('run_id') == config['run_id'] and world.get('server_id') == config['server']
                and world['result']['readonly_inspection'] is True, 'DURABLE_WORLD_IDENTITY')
    destination = stand / 'private' / ('calendar-' + args.label)
    require(not destination.exists() and not destination.is_symlink(), 'OUTPUT_EXISTS_RETAINED')
    destination.mkdir(mode=0o700)
    emitted = []

    def write(name, value):
        fd = os.open(destination / name, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
        with os.fdopen(fd, 'w') as stream:
            json.dump(value, stream, ensure_ascii=False, indent=2); stream.write('\n')

    def operation(ordinal, label):
        return str(uuid.uuid5(uuid.UUID(config['run_id']), f'calendar-r1:{args.phase}:{ordinal}:{label}'))

    def request(ordinal, label, action, parameters, **extra):
        return dict(id=label, kind='request', action=action, args=parameters,
                    operation=operation(ordinal, label), timeout=25, **extra)

    def route(ordinal, suffix, steps, rendered=False):
        prefix = [{'id': 'arrival', 'kind': 'arrival', 'choice': 0, 'timeout': 25},
                  {'id': 'close', 'kind': 'menu', 'menu': 'close'},
                  request(ordinal, 'before', 'view', {})]
        name = f'{ordinal:02}-{suffix}.json'
        write(name, {'purpose': PURPOSE, 'run_id': config['run_id'],
                     'route_id': f'calendar-r1-{args.phase}-{ordinal}-{suffix}', 'steps': prefix + steps})
        emitted.append({'ordinal': ordinal, 'file': name, 'rendered_required': rendered,
                        'expected_owner': states[ordinal]['public_id']})

    def paid(ordinal, label, parameters):
        quote = request(ordinal, label + '-quote', 'service-quote', {'action': 'storage', 'params': parameters})
        confirm = request(ordinal, label, 'storage', dict(parameters,
            token={'$ref': label + '-quote.response.detail.service.Token'}))
        return [quote, confirm]

    if args.phase == 'live':
        steps = [{'id': 'pre-room-frame', 'kind': 'capture', 'timeout': 10}]
        # Root начинает ровно в D-60. 10x10с покрывают реальную границу, grace30 и eviction;
        # helper не умеет absolute UTC wait, поздний запуск помечается непроверенным.
        for i in range(10):
            steps += [{'id': f'wait-{i}', 'kind': 'wait', 'seconds': 10, 'timeout': 15},
                      {'id': f'state-{i}', 'kind': 'snapshot'},
                      {'id': f'frame-{i}', 'kind': 'capture', 'timeout': 10}]
        route(5, 'room-live', steps, True)
        write('timing.json', {'primary_deadline_unix_seconds': calendar['deadline_unix_seconds'],
                              'room_route_launch_unix_seconds': calendar['deadline_unix_seconds'] - 60,
                              'world_stop_not_before': calendar['deadline_unix_seconds'] + 45,
                              'world_stop_before': calendar['outage_lot_deadline_unix_seconds'] - 10,
                              'world_start_not_before': calendar['outage_lot_deadline_unix_seconds'] + 10,
                              'maximum_runtime_seconds': 900, 'per_command_maximum_seconds': 30,
                              'mandatory_warning_renderer_ordinal': 7, 'actualRepaint_supported': False})
    elif args.phase == 'collect':
        auction = next(d['typed_state'] for d in world['result']['documents'] if d['name'] == 'auction')
        for ordinal, key in [(3, 'active_lot'), (1, 'unsold_lot')]:
            lot = next(l for l in auction['Lots'] if l['Id'] == calendar[key])
            require(lot['Status'] == 2 and lot['EscrowsReleased'] is True, 'LOT_NOT_PENDING')
            params = {'lot': lot['Id'], 'version': lot['Version']}
            collect = request(ordinal, 'collect', 'auction-collect', params)
            replay = dict(collect, id='collect-replay', expect={'response.replayed': True})
            route(ordinal, key, [
                {'id': 'auction-close', 'kind': 'menu', 'menu': 'close'},
                *[{'id': f'auction-walk-{i}', 'kind': 'move', 'x': x,
                   'z': {'$ref': 'before.current_position.z'} if z is None else z,
                   'tolerance': .15, 'sprint': False, 'timeout': 25}
                  for i, (x, z) in enumerate(((.625, None), (.625, 5.2), (.5, 3.25),
                      (7.75, 3.25), (7.75, 4), (9.5, 5.75), (9.5, 7.75), (8.5, 8.75), (8.5, 9)))],
                collect, replay,
                request(ordinal, 'collect-new-operation', 'auction-collect', params, allow_error=True, expect={'status': 'response_error'}),
                request(ordinal, 'after', 'view', {})])
        route(2, 'refund-wallet', [request(2, 'refund-readback', 'view', {})])
    elif args.phase == 'rent-recovery':
        for ordinal, room in [(4, calendar['faction_room']), (6, calendar['personal_room'])]:
            route(ordinal, 'insufficient-rent', [request(ordinal, 'insufficient-renew', 'service-quote',
                {'action': 'storage', 'params': {'command': 'RenewRent', 'bunker': room}}, allow_error=True, expect={'status': 'response_error'})])
        funding = []
        for ordinal, amount in [(4, 4000), (6, 1000)]:
            params = {'recipient': states[ordinal]['public_id'], 'amount': amount}
            label = f'fund-{ordinal}'
            funding += [request(0, label + '-quote', 'bank-quote', params),
                        request(0, label, 'bank-transfer', dict(params, token={'$ref': label + '-quote.response.detail.transfer.Token'}))]
        route(0, 'fund-rents', funding)
        route(4, 'renew-faction', [request(4, 'treasury-deposit', 'society',
            {'command': 'Deposit', 'group': calendar['faction'], 'amount': 4000})] + paid(4, 'rent',
            {'command': 'RenewRent', 'bunker': calendar['faction_room']}))
        route(6, 'renew-personal', paid(6, 'rent', {'command': 'RenewRent', 'bunker': calendar['personal_room']}))
    else:
        for cupboard in calendar['cupboards']:
            ordinal = cupboard['owner_ordinal']; point = 'faction' if ordinal == 4 else 'shared'
            position = cupboard['position']; room = cupboard['room']
            route(ordinal, 'expired-cupboard-withdraw', [
                {'id': 'entrance-walk', 'kind': 'move', 'x': -10 if ordinal == 4 else -6, 'z': 6, 'tolerance': .6, 'timeout': 25},
                request(ordinal, 'enter', 'storage', {'command': 'EnterBunker', 'bunker': room, 'point': point}),
                {'id': 'cupboard-walk', 'kind': 'move', 'x': position['X'], 'z': position['Z'], 'tolerance': .6, 'timeout': 25},
                request(ordinal, 'expired-deposit', 'storage', {'command': 'DepositCupboard', 'equipment': cupboard['cupboard'],
                        'item': next(i['uid'] for i in states[ordinal]['items'] if i['template'] == 'Metal')}, allow_error=True, expect={'status': 'response_error'}),
                request(ordinal, 'withdraw-exact-uid', 'storage', {'command': 'WithdrawCupboard', 'equipment': cupboard['cupboard'],
                        'item': cupboard['item']}), request(ordinal, 'after', 'view', {})])
    write('index.json', {'purpose': PURPOSE, 'run_id': config['run_id'], 'phase': args.phase,
                        'routes': emitted, 'runtime_pass': False, 'synthetic_prehistory': True})
    print('Private calendar routes: ' + str(destination / 'index.json'))


if __name__ == '__main__':
    try:
        main()
    except (ValueError, KeyError, OSError, StopIteration, TypeError):
        raise SystemExit('Calendar materialize rejected; исходные evidence сохранены')
