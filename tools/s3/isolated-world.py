#!/usr/bin/env python3
"""Изолированный S3 QA namespace. Только новые БД; существующие миры не меняются."""
import argparse
import fcntl
import hashlib
import json
import math
import os
from pathlib import Path
import re
import secrets
import stat
import subprocess
import sys
import urllib.error
import urllib.request
import uuid

ROOT = Path(__file__).resolve().parents[2]
BASE = ROOT / 'work/s3-t3-stand/stands'
LOCAL = ROOT / 'work/s1-local'
PG_BIN = Path('/opt/homebrew/opt/postgresql@16/bin')
PURPOSE = 'devgame-s3-qa-v1'
PROFILE = 's3.0.0-dev'
DEFAULT_SERVER = '75e6925e-44e7-4786-9a25-6cb21ff6f904'
FIXTURE = ROOT / 'tests/s3/ScenarioFixture/bin/Release/net10.0/ScenarioFixture.dll'


def private_write(path, value):
    fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    os.fchmod(fd, 0o600)
    with os.fdopen(fd, 'w') as stream:
        stream.write(value)


def private_directory(path, create=False):
    if any(part.is_symlink() for part in (path, *path.parents)):
        raise RuntimeError('Symlink в QA namespace запрещён')
    if create:
        path.mkdir(mode=0o700, parents=True, exist_ok=True)
    if (not path.is_dir() or stat.S_IMODE(path.stat().st_mode) != 0o700
            or path.stat().st_uid != os.getuid()):
        raise RuntimeError('Требуется приватный QA каталог0700')


def read_json(path, private=False):
    if path.is_symlink() or not path.is_file() or path.stat().st_size > 1048576:
        raise RuntimeError('Неверный файл конфигурации')
    if private and (stat.S_IMODE(path.stat().st_mode) != 0o600
                    or path.stat().st_uid != os.getuid() or path.stat().st_nlink != 1):
        raise RuntimeError('Приватная конфигурация должна иметь права0600')
    return json.loads(path.read_text())


def replace_private(path, value):
    temporary = path.parent / ('.replace-' + secrets.token_hex(8))
    private_write(temporary, json.dumps(value, indent=2, ensure_ascii=False) + '\n')
    os.replace(temporary, path)


def run_path(name):
    if not re.fullmatch(r'[a-z0-9][a-z0-9-]{0,47}', name):
        raise RuntimeError('Имя прогона: 1..48 строчных букв/цифр/дефисов')
    return BASE / name


def config_path(name):
    return run_path(name) / 'private/config.json'


def pg_environment(port, user, database, password, socket=False):
    env = {k: v for k, v in os.environ.items() if not k.startswith('PG')}
    env.update(PGHOST=str(LOCAL / 'run') if socket else '127.0.0.1', PGPORT=str(port),
               PGUSER=user, PGDATABASE=database, PGPASSWORD=password,
               PGCONNECT_TIMEOUT='5', PGOPTIONS='-c statement_timeout=15000')
    return env


def sql(port, user, database, password, statement, socket=False):
    result = subprocess.run([str(PG_BIN / 'psql'), '-X', '-v', 'ON_ERROR_STOP=1', '-Atq'],
                            input=statement, text=True, capture_output=True, timeout=30,
                            env=pg_environment(port, user, database, password, socket))
    if result.returncode:
        raise RuntimeError('PostgreSQL не подтвердил QA операцию; данные сохранены')
    return result.stdout.strip()


def existing_cluster():
    # Только проверка готового локального PG. start/stop/initdb здесь отсутствуют.
    marker = read_json(LOCAL / 's1-owned.json')
    if marker != {'root': str(ROOT), 'purpose': 'devgame-s1-local-v1'}:
        raise RuntimeError('Не подтверждён существующий локальный PostgreSQL')
    values = read_json(LOCAL / 'private.json', private=True)
    if values.get('port') != 55432 or not isinstance(values.get('admin'), str):
        raise RuntimeError('Не подтверждён существующий локальный PostgreSQL')
    if sql(55432, 's1_admin', 'postgres', values['admin'], 'SHOW data_directory', True) != str(LOCAL / 'postgres'):
        raise RuntimeError('Ответил другой PostgreSQL; он не изменяется')
    return values


def load(name):
    directory = run_path(name)
    for path in (BASE, directory, directory / 'private'):
        private_directory(path)
    values = read_json(config_path(name), private=True)
    run_id = values.get('run_id', '')
    if (values.get('purpose') != PURPOSE or values.get('root') != str(ROOT)
            or values.get('run') != name or not re.fullmatch(r'[0-9a-f]{32}', run_id)
            or values.get('common_database') != 's3qa_' + run_id + '_common'
            or values.get('world_database') != 's3qa_' + run_id + '_world'
            or values.get('common_port') != 5280 or values.get('world_port') != 7977
            or values.get('port') != 55432 or not values.get('ready')):
        raise RuntimeError('QA namespace не подтверждён либо создание не закончено')
    for key in ('server', 'foreign_server'):
        value = str(uuid.UUID(values[key]))
        if value != values[key] or value == DEFAULT_SERVER or uuid.UUID(value).int == 0:
            raise RuntimeError('QA serverId недопустим')
    if values['server'] == values['foreign_server']:
        raise RuntimeError('Foreign serverId должен отличаться')
    for key in ('common', 'world', 'key'):
        if not isinstance(values.get(key), str) or not re.fullmatch(r'[A-Za-z0-9_-]{40,80}', values[key]):
            raise RuntimeError('Неверный приватный QA secret')
    if values.get('owner_account') and str(uuid.UUID(values['owner_account'])) != values['owner_account']:
        raise RuntimeError('Неверный QA owner bootstrap')
    if type(values.get('sustain_supplies', False)) is not bool:
        raise RuntimeError('Неверный QA профиль запасов')
    if values.get('initial_profile', 'baseline') not in ('baseline', 'calendar-offline-v1'):
        raise RuntimeError('S3_QA_INITIAL_PROFILE_REJECTED')
    if values.get('initial_profile') == 'calendar-offline-v1' and (name not in ('t3-calendar-r1', 't3-calendar-r2') or values.get('sustain_supplies')):
        raise RuntimeError('S3_QA_CALENDAR_NEW_RUN_ONLY')
    return values


def connection(values, which, container=False):
    database = values[which + '_database']
    host = 'host.docker.internal' if container else '127.0.0.1'
    return (f"Host={host};Port=55432;Database={database};Username={database};"
            f"Password={values[which]};Pooling=true;Timeout=5;Command Timeout=15")


def environment(values, container=False):
    env = {'DEVGAME_PLATFORM_DB': connection(values, 'common'),
           'DEVGAME_WORLD_DATABASE': connection(values, 'world', container),
           'DEVGAME_WORLD_ID': values['server'], 'DEVGAME_SERVER_ID': values['server'],
           'DEVGAME_WORLD_KEY': values['key'], 'DEVGAME_SERVER_KEY': values['key'],
           'DEVGAME_WORLD_HOST': '127.0.0.1', 'DEVGAME_WORLD_PORT': '7977',
           'DEVGAME_COMMON_URL': 'http://host.docker.internal:5280' if container else 'http://127.0.0.1:5280',
           'ASPNETCORE_URLS': 'http://127.0.0.1:5280', 'DOTNET_ENVIRONMENT': 'Development',
           'DEVGAME_S3_QA_INITIAL_PROFILE': values.get('initial_profile', 'baseline'),
           'DEVGAME_S3_QA_RUN_NAME': values['run'],
           'DEVGAME_S3_QA_PURPOSE': PURPOSE, 'DEVGAME_S3_QA_RUN_ID': values['run_id'],
           'DEVGAME_S3_QA_SERVER_ID': values['server'],
           'DEVGAME_S3_QA_FOREIGN_SERVER_ID': values['foreign_server']}
    if values.get('owner_account'):
        env['DEVGAME_WORLD_OWNER_CHARACTER_ID'] = values['owner_account']
    if values.get('sustain_supplies'):
        env['DEVGAME_S3_QA_SUSTAIN_SUPPLIES'] = '1'
        env['DEVGAME_S3_QA_LOAD_SITES_SHA256'] = values.get('load_sites_sha256', '')
        env['DEVGAME_S3_QA_LOAD_SCENE_SHA256'] = values.get('load_sites_scene_sha256', '')
    return env


def child_environment(values):
    env = {k: v for k, v in os.environ.items() if not k.startswith(('DEVGAME_', 'PG', 'ASPNETCORE_'))}
    env.update(environment(values))
    return env


def public_manifest(values):
    public = {k: values[k] for k in ('purpose', 'run', 'run_id', 'server', 'foreign_server', 'port',
                                   'common_port', 'world_port', 'common_database', 'world_database')}
    public.update(profile=PROFILE, network_protocol_revision=204, character_format=6,
                  state='prepared-namespace', runtime_verified=False,
                  synthetic_initial_state=True, gameplay_progress_claimed=False,
                  sustain_supplies=values.get('sustain_supplies', False),
                  initial_profile=values.get('initial_profile', 'baseline'),
                  synthetic_calendar_prehistory=values.get('initial_profile') == 'calendar-offline-v1',
                  owner_account_id=values.get('owner_account'),
                  runtime_image_lock_sha256=hashlib.sha256((ROOT / 'tools/s1/runtime-image.arm64.lock.json').read_bytes()).hexdigest())
    return public


def create(name, initial_profile='baseline'):
    if initial_profile not in ('baseline', 'calendar-offline-v1'):
        raise RuntimeError('S3_QA_INITIAL_PROFILE_REJECTED')
    if initial_profile == 'calendar-offline-v1' and name not in ('t3-calendar-r1', 't3-calendar-r2'):
        raise RuntimeError('S3_QA_CALENDAR_NEW_RUN_ONLY')
    private_directory(BASE, True)
    directory = run_path(name)
    if directory.exists() or directory.is_symlink():
        raise RuntimeError('Прогон уже существует; повторное создание/сброс запрещены')
    cluster = existing_cluster()
    directory.mkdir(mode=0o700)
    for subdir in ('private', 'evidence', 'logs'):
        private_directory(directory / subdir, True)
    run_id = uuid.uuid4().hex
    values = {'purpose': PURPOSE, 'root': str(ROOT), 'run': name, 'run_id': run_id,
              'initial_profile': initial_profile,
              'server': str(uuid.uuid4()), 'foreign_server': str(uuid.uuid4()),
              'port': 55432, 'common_port': 5280, 'world_port': 7977,
              'common_database': 's3qa_' + run_id + '_common',
              'world_database': 's3qa_' + run_id + '_world',
              'common': secrets.token_urlsafe(36), 'world': secrets.token_urlsafe(36),
              'key': secrets.token_urlsafe(48), 'ready': False}
    private_write(config_path(name), json.dumps(values, indent=2) + '\n')
    admin = lambda text: sql(55432, 's1_admin', 'postgres', cluster['admin'], text, True)
    for which in ('common', 'world'):
        database = values[which + '_database']
        if admin(f"SELECT EXISTS(SELECT 1 FROM pg_roles WHERE rolname='{database}') OR EXISTS(SELECT 1 FROM pg_database WHERE datname='{database}')") != 'f':
            raise RuntimeError('Коллизия QA имени; существующий объект сохранён')
        admin(f"CREATE ROLE {database} LOGIN PASSWORD '{values[which]}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION")
        admin(f'CREATE DATABASE {database} OWNER {database}')
        admin(f'REVOKE ALL ON DATABASE {database} FROM PUBLIC; GRANT CONNECT ON DATABASE {database} TO {database}')
        own = lambda text: sql(55432, database, database, values[which], text)
        own(f'REVOKE ALL ON SCHEMA public FROM PUBLIC; GRANT ALL ON SCHEMA public TO {database}')
        own("CREATE SCHEMA devgame_s3_qa; CREATE TABLE devgame_s3_qa.isolation (singleton boolean PRIMARY KEY CHECK(singleton), purpose text NOT NULL, run_id uuid NOT NULL, server_id uuid NOT NULL, database_kind text NOT NULL);"
            f"INSERT INTO devgame_s3_qa.isolation VALUES(true,'{PURPOSE}','{uuid.UUID(run_id)}','{values['server']}','{which}');")
        migrations = [ROOT / 'apps/common-server/schema.sql'] if which == 'common' else sorted((ROOT / 'packages/com.devgame.world/Schema').glob('[0-9][0-9][0-9]-*.sql'))
        if not migrations:
            raise RuntimeError('Не найдены миграции нового QA мира')
        for migration in migrations:
            own(migration.read_text())
    values['ready'] = True
    replace_private(config_path(name), values)
    private_write(directory / 'manifest.json', json.dumps(public_manifest(values), indent=2) + '\n')
    print('Созданы только две новые S3 QA БД. Manifest: ' + str(directory / 'manifest.json'))


def api(values, path, body=None):
    request = urllib.request.Request('http://127.0.0.1:5280/s1/v1/' + path,
                                    data=None if body is None else json.dumps(body).encode(),
                                    headers={'Content-Type': 'application/json'})
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    try:
        with opener.open(request, timeout=15) as response:
            return json.loads(response.read(1048576))
    except Exception:
        raise RuntimeError('S3_QA_ACCOUNT_API_FAILED') from None


def prove_common(values):
    # Авторизация выполняется ДО валидации capacity. Ожидаемый400 доказывает,
    # что5280 принадлежит именно common с новым QA key; запись heartbeat не происходит.
    body = {'server_id': values['server'], 'online': 0, 'capacity': 0,
            'profile_version': PROFILE, 'protocol_version': 's1-v1'}
    request = urllib.request.Request('http://127.0.0.1:5280/s1/v1/server/heartbeat',
                                    data=json.dumps(body).encode(),
                                    headers={'Content-Type': 'application/json', 'X-Server-Key': values['key']})
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    try:
        opener.open(request, timeout=10).close()
    except urllib.error.HTTPError as error:
        if error.code == 400 and json.loads(error.read(4096)).get('error') == 'HEARTBEAT_INVALID':
            return
    except Exception:
        pass
    raise RuntimeError('S3_QA_COMMON_OWNERSHIP_UNCONFIRMED')


def invoke_fixture(values, arguments):
    if FIXTURE.is_symlink() or not FIXTURE.is_file():
        raise RuntimeError('Сначала собрать tests/s3/ScenarioFixture')
    result = subprocess.run(['dotnet', str(FIXTURE)] + arguments, env=child_environment(values),
                            text=True, capture_output=True, timeout=120)
    if result.returncode:
        code = result.stderr.strip()
        raise RuntimeError(code if re.fullmatch(r'S3_QA_[A-Z_]+', code) else 'S3_QA_FIXTURE_FAILED')
    report = json.loads(result.stdout)
    if report.get('server_id') != values['server'] or report.get('run_id') != values['run_id']:
        raise RuntimeError('Fixture вернул другую QA identity')
    return report


def load_sites_report(path, expected_sha256=None):
    path = Path(path).absolute()
    if (not (path.is_relative_to(ROOT / 'work/s3-t3-load') or path.is_relative_to(BASE))
            or any(part.is_symlink() for part in (path, *path.parents))):
        raise RuntimeError('S3_QA_LOAD_SITES_SCOPE')
    with os.fdopen(os.open(path, os.O_RDONLY | os.O_NOFOLLOW), 'rb') as stream:
        info = os.fstat(stream.fileno())
        if (not stat.S_ISREG(info.st_mode) or info.st_uid != os.getuid() or info.st_nlink != 1 or info.st_size > 1048576
                or path.is_relative_to(BASE) and stat.S_IMODE(info.st_mode) != 0o600):
            raise RuntimeError('S3_QA_LOAD_SITES_FILE')
        raw = stream.read(1048577)
    if len(raw) > 1048576:
        raise RuntimeError('S3_QA_LOAD_SITES_FILE')
    sha256 = hashlib.sha256(raw).hexdigest()
    if expected_sha256 is not None and sha256 != expected_sha256:
        raise RuntimeError('S3_QA_LOAD_SITES_SHA')
    report = json.loads(raw)
    scene = 'Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity'
    scenes = ('Assets/DevGame/S2/Scenes/ZastavaSurvival.unity', 'Assets/DevGame/S3/Scenes/ZastavaRoleplay.unity',
              'Assets/DevGame/S3/Scenes/ZastavaRoleplay_VIS_v1.unity', scene)
    current = {name: hashlib.sha256((ROOT / 'apps/unity/DevGame' / name).read_bytes()).hexdigest() for name in scenes}
    if (not isinstance(report, dict) or report.get('purpose') != PURPOSE or report.get('kind') != 'editor-load-sites-v1' or report.get('scene') != scene
            or report.get('status') != 'supported50' or report.get('editor_physics_checked') is not True or report.get('corridor_checked_bidirectional') is not True
            or report.get('runtime_verified') is not False or report.get('candidate_count') != 55
            or report.get('author_sha_before') != current or report.get('author_sha_after') != current):
        raise RuntimeError('S3_QA_LOAD_SITES_EDITOR_SCENE_PROOF')
    def finite(value):
        return type(value) in (int, float) and math.isfinite(value)
    expected = dict(height=1.8, radius=.35, skin=.03, amplitude=.3, tolerance=.08, center_spacing=1.5,
                    ground_min=-.1, ground_max=.4, maximum_slope=45, maximum_step=.35, trader_radius=12,
                    cluster_x=0, cluster_z=0, cluster_radius=10)
    contract = report.get('contract', {})
    if set(contract) != set(expected) or any(not finite(contract[k]) or abs(contract[k] - v) > .000001 for k, v in expected.items()):
        raise RuntimeError('S3_QA_LOAD_SITES_CONTRACT')
    poses, passed, failed = report.get('poses'), report.get('passed_candidates'), report.get('failed_candidates')
    if (not all(isinstance(rows, list) for rows in (poses, passed, failed)) or len(poses) != 50
            or not 50 <= len(passed) <= 55 or len(passed) + len(failed) != 55 or poses != passed[:50]
            or any(not isinstance(row, dict) or type(row.get('candidate')) is not int for row in passed + failed)
            or [row['candidate'] for row in passed] != sorted(row['candidate'] for row in passed)
            or sorted(row.get('candidate', -1) for row in passed + failed) != list(range(55))):
        raise RuntimeError('S3_QA_LOAD_SITES_COUNT')
    for row in passed:
        candidate = row['candidate']
        x, z = -7.5 + 1.5 * (candidate % 11), -3 + 1.5 * (candidate // 11)
        if row.get('reason') != '' or row.get('corridor_blocker') != '':
            raise RuntimeError('S3_QA_LOAD_SITES_REJECTED')
        for key, dx in (('center', 0), ('minus', -.3), ('plus', .3)):
            p = row.get(key, {})
            if (not isinstance(p, dict) or p.get('supported') is not True or p.get('reason') != '' or p.get('blockers') != []
                    or not isinstance(p.get('support'), str) or not p['support'] or len(p['support']) > 2048 or p.get('support_type') not in ('MeshCollider', 'TerrainCollider')
                    or not all(finite(p.get(k)) for k in ('x', 'y', 'z', 'ground_y', 'slope'))
                    or abs(p['x'] - (x + dx)) > .00001 or abs(p['z'] - z) > .00001
                    or not -.100001 <= p['ground_y'] <= .400001 or not 0 <= p['slope'] <= 45
                    or abs(p['y'] - p['ground_y'] - .04) > .00001
                    or math.sqrt(p['x'] ** 2 + p['y'] ** 2 + (p['z'] - 6) ** 2) > 12.00001
                    or math.hypot(p['x'], p['z']) > 10):
                raise RuntimeError('S3_QA_LOAD_SITES_POINT')
        if max(row[k]['y'] for k in ('center', 'minus', 'plus')) - min(row[k]['y'] for k in ('center', 'minus', 'plus')) > .350001:
            raise RuntimeError('S3_QA_LOAD_SITES_STEP')
    centers = [row['center'] for row in poses]
    if any(math.hypot(a['x'] - b['x'], a['z'] - b['z']) < 1.49999
           for i, a in enumerate(centers) for b in centers[i + 1:]):
        raise RuntimeError('S3_QA_LOAD_SITES_SPACING')
    return report, sha256


def initial_position(index, sustain_supplies=False, load_sites=None):
    if sustain_supplies:
        if load_sites is None or type(index) is not int or not 0 <= index < 50:
            raise RuntimeError('S3_QA_SUSTAIN_LOAD_SITES_REQUIRED')
        p = load_sites['poses'][index]['center']
        return p['x'], p['y'], p['z'], 'cluster-30' if index < 30 else 'load-local'
    if index < 30:
        x, z, placement = -3.125 + 1.25 * (index % 6), 10 + 1.25 * (index // 6), 'cluster-30'
    else:
        points = [(4, 6), (8, 6), (-6, 6), (-10, 6)]
        x, z = points[(index - 30) % 4]
        z += 1.25 * ((index - 30) // 4)
        placement = 'service-nearby'
    return x, .09, z, placement


def population(values, sustain_supplies=False, prepare_population=False, initial_profile='baseline', load_sites=None):
    if sustain_supplies and not prepare_population:
        raise RuntimeError('S3_QA_SUSTAIN_REQUIRES_PREPARE_POPULATION')
    if sustain_supplies and not re.fullmatch(r't3-(load|soak)-[a-z0-9][a-z0-9-]{0,35}', values['run']):
        raise RuntimeError('S3_QA_SUSTAIN_LOAD_NEW_STAND_ONLY')
    if load_sites is not None and not sustain_supplies:
        raise RuntimeError('S3_QA_LOAD_SITES_SUSTAIN_ONLY')
    calendar = initial_profile == 'calendar-offline-v1'
    if initial_profile not in ('baseline', 'calendar-offline-v1') or values.get('initial_profile', 'baseline') != initial_profile:
        raise RuntimeError('S3_QA_INITIAL_PROFILE_MISMATCH')
    if calendar and (values['run'] not in ('t3-calendar-r1', 't3-calendar-r2') or not prepare_population or sustain_supplies
                     or values.get('owner_account') or values.get('sustain_supplies')):
        raise RuntimeError('S3_QA_CALENDAR_FIRST_PREPARE_ONLY')
    directory = run_path(values['run'])
    private = directory / 'private'
    path = private / 'population.json'
    if path.exists():
        if calendar:
            raise RuntimeError('S3_QA_CALENDAR_FIRST_PREPARE_ONLY')
        if sustain_supplies:
            raise RuntimeError('S3_QA_SUSTAIN_REQUIRES_NEW_STAND; существующие данные сохранены')
        saved = read_json(path, private=True)
        if (saved.get('purpose') != PURPOSE or saved.get('run_id') != values['run_id']
                or saved.get('server_id') != values['server'] or len(saved.get('accounts', [])) != 50
                or not saved.get('seeded')):
            raise RuntimeError('S3_QA_PARTIAL_POPULATION_RETAINED; повторный seed не выполняется')
        return load(values['run'])
    layout = None
    if sustain_supplies:
        if values.get('owner_account') or values.get('sustain_supplies') or load_sites is None:
            raise RuntimeError('S3_QA_SUSTAIN_NEW_STAND_REPORT_REQUIRED')
        layout, layout_sha = load_sites_report(load_sites)
    prove_common(values)
    if sustain_supplies:
        if values.get('owner_account') or values.get('sustain_supplies'):
            raise RuntimeError('S3_QA_SUSTAIN_REQUIRES_NEW_STAND')
        with os.fdopen(os.open(private / 'load-sites.json', os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600), 'wb') as stream:
            stream.write(Path(load_sites).read_bytes())
        if hashlib.sha256((private / 'load-sites.json').read_bytes()).hexdigest() != layout_sha:
            raise RuntimeError('S3_QA_LOAD_SITES_CHANGED_DURING_PREPARE')
        values['sustain_supplies'] = True
        values['load_sites_sha256'] = layout_sha
        values['load_sites_scene_sha256'] = layout['author_sha_before'][layout['scene']]
        replace_private(config_path(values['run']), values)
        replace_private(directory / 'manifest.json', public_manifest(values))
    # 50x CREATE, без LOGIN/issue. Частичный сбой сохраняется для адресной диагностики.
    plan = {'purpose': PURPOSE, 'run_id': values['run_id'], 'server_id': values['server'],
            'synthetic_initial_state': True, 'gameplay_progress_claimed': False,
            'sustain_supplies': sustain_supplies, 'initial_profile': initial_profile, 'run': values['run'],
            'seeded': False, 'accounts': []}
    if sustain_supplies:
        plan.update(load_sites_sha256=layout_sha, load_sites_scene_sha256=values['load_sites_scene_sha256'])
    private_write(path, json.dumps(plan, indent=2) + '\n')
    for index in range(50):
        login = 's3_' + secrets.token_hex(10)
        credentials = {'login': login, 'email': login + '@invalid', 'password': secrets.token_urlsafe(32)}
        private_write(private / f'client-{index:02}.json', json.dumps(credentials) + '\n')
        account = str(uuid.UUID(api(values, 'accounts', credentials)['account_id']))
        x, y, z, placement = initial_position(index, sustain_supplies, layout)
        plan['accounts'].append({'ordinal': index, 'account_id': account,
                                 'kind': 'society-ready' if index < 8 else 'economy-basic',
                                 'world_owner': index == 0, 'placement': placement,
                                 'x': x, 'y': y, 'z': z})
        replace_private(path, plan)
    values['owner_account'] = plan['accounts'][0]['account_id']
    replace_private(config_path(values['run']), values)
    arguments = ['seed-population', '--population', str(path)]
    if sustain_supplies:
        arguments += ['--sustain-supplies', '--load-sites', str(private / 'load-sites.json')]
    if calendar:
        arguments += ['--initial-profile', initial_profile]
    report = invoke_fixture(values, arguments)
    private_write(directory / 'evidence/population-seed.json', json.dumps(report, indent=2, ensure_ascii=False) + '\n')
    plan['seeded'] = True
    replace_private(path, plan)
    replace_private(directory / 'manifest.json', public_manifest(values))
    print('S3_QA_POPULATION_READY accounts=50 cluster=30 owner=1 ordinary=49; synthetic, not earned', flush=True)
    return values


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest='action', required=True)
    for action in ('create', 'exec', 'population', 'inspect', 'inspect-world', 'profile'):
        command = commands.add_parser(action)
        command.add_argument('--run', required=True)
        if action == 'create':
            command.add_argument('--initial-profile', choices=('baseline', 'calendar-offline-v1'), default='baseline')
        elif action == 'exec':
            command.add_argument('command', nargs=argparse.REMAINDER)
        elif action == 'population':
            command.add_argument('--prepare-population', action='store_true')
            command.add_argument('--sustain-supplies', action='store_true')
            command.add_argument('--load-sites', type=Path, help='Actual Editor DumpLoadSites report; only new sustain load/soak stand')
            command.add_argument('--initial-profile', choices=('baseline', 'calendar-offline-v1'), default='baseline')
        elif action in ('inspect', 'inspect-world'):
            if action == 'inspect':
                command.add_argument('--account-id', required=True)
            command.add_argument('--label', required=True)
    args = parser.parse_args()
    if args.action == 'create':
        create(args.run, args.initial_profile)
        return
    values = load(args.run)
    if args.action == 'profile':
        print(json.dumps(public_manifest(values), indent=2))
        return
    lock_fd = os.open(run_path(args.run) / '.fixture.lock', os.O_RDWR | os.O_CREAT | os.O_NOFOLLOW, 0o600)
    with os.fdopen(lock_fd, 'a') as lock:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        if args.action == 'exec':
            command = args.command[1:] if args.command and args.command[0] == '--' else args.command
            if not command:
                raise RuntimeError('После exec -- нужна команда')
            fcntl.flock(lock, fcntl.LOCK_UN)
            os.execvpe(command[0], command, child_environment(values))
        elif args.action == 'population':
            population(values, args.sustain_supplies, args.prepare_population, args.initial_profile, args.load_sites)
        else:
            if not re.fullmatch(r'[a-z0-9][a-z0-9-]{0,47}', args.label):
                raise RuntimeError('Неверная evidence label')
            arguments = [args.action]
            account = None
            if args.action == 'inspect':
                account = str(uuid.UUID(args.account_id))
                arguments += ['--account-id', account]
            path = run_path(args.run) / 'evidence' / ((account + '-' if account else '') + args.action + '-' + args.label + '.json')
            if path.exists() or path.is_symlink():
                raise RuntimeError('Evidence уже существует; исходный результат не перезаписывается')
            report = invoke_fixture(values, arguments)
            private_write(path, json.dumps(report, indent=2, ensure_ascii=False) + '\n')
            print('QA evidence: ' + str(path))


if __name__ == '__main__':
    try:
        main()
    except (RuntimeError, OSError, ValueError, KeyError, subprocess.TimeoutExpired) as error:
        print('S3 isolated: ' + str(error) if isinstance(error, RuntimeError) else 'S3 isolated: ошибка приватной конфигурации/инструмента', file=sys.stderr)
        raise SystemExit(1)
