#!/usr/bin/env python3
"""Явный S2 QA namespace: две новые БД; существующие миры и процессы не меняются."""
import argparse
import fcntl
import hashlib
import json
import os
from pathlib import Path
import re
import secrets
import stat
import subprocess
import sys
import uuid

ROOT = Path(__file__).resolve().parents[2]
BASE = ROOT / 'work/s2-isolated'
LOCAL = ROOT / 'work/s1-local'
PG_BIN = Path('/opt/homebrew/opt/postgresql@16/bin')
PURPOSE = 'devgame-s2-isolated-synthetic-v1'
DEFAULT_SERVER = '75e6925e-44e7-4786-9a25-6cb21ff6f904'
KINDS = ('fresh', 'thirst-zero', 'hunger-thirst-zero', 'hunger-thirst-zero-craft', 'craft', 'aid-patient', 'workshop-skilled', 'workshop-unskilled')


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
    if path.is_symlink() or not path.is_file() or path.stat().st_size > 65536:
        raise RuntimeError('Неверный файл конфигурации')
    if private and (stat.S_IMODE(path.stat().st_mode) != 0o600
                    or path.stat().st_uid != os.getuid() or path.stat().st_nlink != 1):
        raise RuntimeError('Приватная конфигурация должна иметь права0600')
    return json.loads(path.read_text())


def run_path(name):
    if not re.fullmatch(r'[a-z0-9][a-z0-9-]{0,47}', name):
        raise RuntimeError('Имя прогона: 1..48 строчных букв/цифр/дефисов')
    return BASE / name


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
        # SQL/строки подключения и сообщения внешнего процесса могут содержать секрет.
        raise RuntimeError('PostgreSQL не подтвердил QA операцию; существующие данные сохранены')
    return result.stdout.strip()


def existing_cluster():
    # Только чтение; local.config/start/stop намеренно не вызываются.
    marker = read_json(LOCAL / 's1-owned.json')
    if marker != {'root': str(ROOT), 'purpose': 'devgame-s1-local-v1'}:
        raise RuntimeError('Не подтверждён существующий локальный PostgreSQL')
    values = read_json(LOCAL / 'private.json', private=True)
    if values.get('port') != 55432 or not isinstance(values.get('admin'), str):
        raise RuntimeError('Не подтверждён существующий локальный PostgreSQL')
    if sql(values['port'], 's1_admin', 'postgres', values['admin'], 'SHOW data_directory', True) != str(LOCAL / 'postgres'):
        raise RuntimeError('Ответил другой PostgreSQL; он не изменяется')
    return values


def load(name):
    directory = run_path(name)
    private_directory(BASE)
    private_directory(directory)
    values = read_json(directory / 'private.json', private=True)
    run_id = values.get('run_id', '')
    if (values.get('purpose') != PURPOSE or values.get('root') != str(ROOT)
            or values.get('run') != name or not re.fullmatch(r'[0-9a-f]{32}', run_id)
            or values.get('common_database') != 's2qa_' + run_id + '_common'
            or values.get('world_database') != 's2qa_' + run_id + '_world'
            or values.get('common_port') != 5180 or values.get('world_port') != 7877
            or values.get('port') != 55432 or not values.get('ready')):
        raise RuntimeError('QA namespace не подтверждён либо создание не закончено')
    server = str(uuid.UUID(values['server']))
    if server != values['server'] or server == DEFAULT_SERVER or uuid.UUID(server).int == 0:
        raise RuntimeError('QA serverId недопустим')
    return values


def connection(values, which, container=False):
    database = values[which + '_database']
    host = 'host.docker.internal' if container else '127.0.0.1'
    return (f"Host={host};Port={values['port']};Database={database};Username={database};"
            f"Password={values[which]};Pooling=true;Timeout=5;Command Timeout=15")


def environment(values, container=False):
    return {'DEVGAME_PLATFORM_DB': connection(values, 'common'),
            'DEVGAME_WORLD_DATABASE': connection(values, 'world', container),
            'DEVGAME_WORLD_ID': values['server'], 'DEVGAME_SERVER_ID': values['server'],
            'DEVGAME_WORLD_KEY': values['key'], 'DEVGAME_SERVER_KEY': values['key'],
            'DEVGAME_WORLD_HOST': '127.0.0.1', 'DEVGAME_WORLD_PORT': '7877',
            'DEVGAME_COMMON_URL': 'http://host.docker.internal:5180' if container else 'http://127.0.0.1:5180',
            'ASPNETCORE_URLS': 'http://127.0.0.1:5180', 'DOTNET_ENVIRONMENT': 'Development',
            'DEVGAME_S2_QA_PURPOSE': PURPOSE, 'DEVGAME_S2_QA_RUN_ID': values['run_id'],
            'DEVGAME_S2_QA_SERVER_ID': values['server']}


def child_environment(values):
    env = {k: v for k, v in os.environ.items() if not k.startswith(('DEVGAME_', 'PG', 'ASPNETCORE_'))}
    env.update(environment(values))
    return env


def create(name):
    private_directory(BASE, True)
    directory = run_path(name)
    if directory.exists() or directory.is_symlink():
        raise RuntimeError('Прогон уже существует; повторное создание/сброс запрещены')
    cluster = existing_cluster()
    directory.mkdir(mode=0o700)
    run_id = uuid.uuid4().hex
    values = {'purpose': PURPOSE, 'root': str(ROOT), 'run': name, 'run_id': run_id,
              'server': str(uuid.uuid4()), 'port': cluster['port'], 'common_port': 5180,
              'world_port': 7877, 'common_database': 's2qa_' + run_id + '_common',
              'world_database': 's2qa_' + run_id + '_world', 'common': secrets.token_urlsafe(36),
              'world': secrets.token_urlsafe(36), 'key': secrets.token_urlsafe(48), 'ready': False}
    private_write(directory / 'private.json', json.dumps(values, indent=2) + '\n')
    admin = lambda text: sql(cluster['port'], 's1_admin', 'postgres', cluster['admin'], text, True)
    # Все SQL identifiers и literals здесь сгенерированы этим helper; внешнего SQL нет.
    for which in ('common', 'world'):
        database = values[which + '_database']
        if admin(f"SELECT EXISTS(SELECT 1 FROM pg_roles WHERE rolname='{database}') OR EXISTS(SELECT 1 FROM pg_database WHERE datname='{database}')") != 'f':
            raise RuntimeError('Коллизия нового QA имени; существующий объект сохранён')
        admin(f"CREATE ROLE {database} LOGIN PASSWORD '{values[which]}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION")
        admin(f'CREATE DATABASE {database} OWNER {database}')
        admin(f'REVOKE ALL ON DATABASE {database} FROM PUBLIC; GRANT CONNECT ON DATABASE {database} TO {database}')
        own = lambda text: sql(values['port'], database, database, values[which], text)
        own(f'REVOKE ALL ON SCHEMA public FROM PUBLIC; GRANT ALL ON SCHEMA public TO {database}')
        own("CREATE SCHEMA devgame_s2_qa; CREATE TABLE devgame_s2_qa.isolation (singleton boolean PRIMARY KEY CHECK(singleton), purpose text NOT NULL, run_id uuid NOT NULL, server_id uuid NOT NULL, database_kind text NOT NULL);"
            f"INSERT INTO devgame_s2_qa.isolation VALUES(true,'{PURPOSE}','{uuid.UUID(run_id)}','{values['server']}','{which}');")
        migrations = [ROOT / 'apps/common-server/schema.sql'] if which == 'common' else sorted((ROOT / 'packages/com.devgame.world/Schema').glob('[0-9][0-9][0-9]-*.sql'))
        if not migrations:
            raise RuntimeError('Не найдены миграции нового QA мира')
        for migration in migrations:
            own(migration.read_text())
    values['ready'] = True
    # Конфигурация принадлежит только новому прогону; atomic replace не трогает старые стенды.
    temporary = directory / '.private-ready.json'
    private_write(temporary, json.dumps(values, indent=2) + '\n')
    os.replace(temporary, directory / 'private.json')
    public = {k: values[k] for k in ('purpose', 'run', 'run_id', 'server', 'port', 'common_port', 'world_port', 'common_database', 'world_database')}
    public.update(synthetic_initial_state=True, gameplay_progress=False,
                  runtime_image_lock_sha256=hashlib.sha256((ROOT / 'tools/s1/runtime-image.arm64.lock.json').read_bytes()).hexdigest())
    private_write(directory / 'manifest.json', json.dumps(public, indent=2) + '\n')
    print('Созданы только две новые QA БД; PG/defaultworld сохранены. Manifest: ' + str(directory / 'manifest.json'))


def fixture(args, values):
    dll = args.fixture_dll or ROOT / 'tests/s2/ScenarioFixture/bin/Release/net10.0/ScenarioFixture.dll'
    if dll.is_symlink() or not dll.is_file():
        raise RuntimeError('Нет готового ScenarioFixture.dll; сборку выполняет координатор')
    account = str(uuid.UUID(args.account_id))
    if uuid.UUID(account).int == 0:
        raise RuntimeError('Нужен новый QA accountId после штатного CREATE')
    directory = run_path(args.run) / 'evidence'
    private_directory(directory, True)
    label = args.kind if args.action == 'seed' else args.label
    if not re.fullmatch(r'[a-z0-9][a-z0-9-]{0,47}', label):
        raise RuntimeError('Неверная evidence label')
    evidence = directory / (account + '-' + args.action + '-' + label + '.json')
    if evidence.exists() or evidence.is_symlink():
        raise RuntimeError('Evidence уже существует; исходный результат не перезаписывается')
    command = ['dotnet', str(dll), args.action, '--account-id', account]
    if args.action == 'seed':
        command += ['--kind', args.kind, '--x', str(args.x), '--y', str(args.y), '--z', str(args.z)]
    result = subprocess.run(command, env=child_environment(values), text=True, capture_output=True, timeout=60)
    if result.returncode:
        # Fixture печатает только короткий безопасный код, никакие Npgsql exceptions.
        code = result.stderr.strip()
        if not re.fullmatch(r'S2_QA_[A-Z_]+', code):
            code = 'S2_QA_FIXTURE_FAILED'
        raise RuntimeError(code)
    report = json.loads(result.stdout)
    if report.get('server_id') != values['server'] or report.get('account_id') != account:
        raise RuntimeError('Fixture вернул другую QA identity')
    private_write(evidence, json.dumps(report, indent=2, ensure_ascii=False) + '\n')
    print('QA evidence: ' + str(evidence))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest='action', required=True)
    for action in ('create', 'exec', 'seed', 'inspect'):
        command = commands.add_parser(action)
        command.add_argument('--run', required=True)
        if action == 'exec':
            command.add_argument('command', nargs=argparse.REMAINDER)
        elif action in ('seed', 'inspect'):
            command.add_argument('--account-id', required=True)
            command.add_argument('--fixture-dll', type=Path)
            if action == 'seed':
                command.add_argument('--kind', required=True, choices=KINDS)
                command.add_argument('--x', type=float, default=-4)
                command.add_argument('--y', type=float, default=.03)
                command.add_argument('--z', type=float, default=6.1)
            else:
                command.add_argument('--label', required=True)
    args = parser.parse_args()
    if args.action == 'create':
        create(args.run)
        return
    values = load(args.run)
    # Раздельная блокировка только helper этого QA прогона; runtime lifecycle у root.
    lock_fd = os.open(run_path(args.run) / '.fixture.lock', os.O_RDWR | os.O_CREAT | os.O_NOFOLLOW, 0o600)
    with os.fdopen(lock_fd, 'a') as lock:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        if args.action == 'exec':
            command = args.command[1:] if args.command and args.command[0] == '--' else args.command
            if not command:
                raise RuntimeError('После exec -- нужна команда')
            fcntl.flock(lock, fcntl.LOCK_UN)
            os.execvpe(command[0], command, child_environment(values))
        else:
            fixture(args, values)


if __name__ == '__main__':
    try:
        main()
    except (RuntimeError, OSError, ValueError, KeyError, subprocess.TimeoutExpired) as error:
        print('S2 isolated: ' + str(error) if isinstance(error, RuntimeError) else 'S2 isolated: ошибка приватной конфигурации/инструмента', file=sys.stderr)
        raise SystemExit(1)
