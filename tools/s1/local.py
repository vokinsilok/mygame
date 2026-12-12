#!/usr/bin/env python3
"""Изолированный S1 PostgreSQL. Секреты остаются в work/s1-local (0700/0600)."""
import argparse
import fcntl
import json
import os
from pathlib import Path
import secrets
import shlex
import socket
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
BASE = ROOT / 'work/s1-local'
DATA = BASE / 'postgres'
BIN = Path('/opt/homebrew/opt/postgresql@16/bin')
SERVER = '75e6925e-44e7-4786-9a25-6cb21ff6f904'
CONFIG = BASE / 'private.json'
MARKER = BASE / 's1-owned.json'


def private_write(path, text):
    fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_TRUNC | os.O_NOFOLLOW, 0o600)
    os.fchmod(fd, 0o600)
    with os.fdopen(fd, 'w') as stream:
        stream.write(text)


def execute(args, env=None, data=None):
    completed = subprocess.run([str(x) for x in args], env=env, input=data, text=True, capture_output=True)
    if completed.returncode:
        # Не печатаем SQL/строки подключения и вывод внешней программы с возможным секретом.
        raise RuntimeError('Не выполнено: ' + Path(args[0]).name + '; код ' + str(completed.returncode))
    return completed.stdout.strip()


def config(create=False):
    if BASE.is_symlink() or DATA.is_symlink() or CONFIG.is_symlink() or MARKER.is_symlink():
        raise RuntimeError('Symlink для приватного стенда запрещён')
    if not MARKER.exists():
        if any(BASE.iterdir()):
            # lock создаётся до этого вызова; он единственный допустимый ранний файл.
            if any(p.name != '.control.lock' for p in BASE.iterdir()):
                raise RuntimeError('Каталог уже содержит неизвестные данные; автоматически не принимается')
        if not create:
            raise RuntimeError('Стенд ещё не инициализирован')
        private_write(MARKER, json.dumps({'root': str(ROOT), 'purpose': 'devgame-s1-local-v1'}))
    identity = json.loads(MARKER.read_text())
    if identity != {'root': str(ROOT), 'purpose': 'devgame-s1-local-v1'}:
        raise RuntimeError('Идентификатор стенда не совпадает')
    if not CONFIG.exists():
        if DATA.exists():
            raise RuntimeError('Нет private.json; существующий data dir не изменяется')
        key = os.environ.get('DEVGAME_SERVER_KEY') or os.environ.get('DEVGAME_WORLD_KEY') or secrets.token_urlsafe(48)
        if len(key.encode()) < 32:
            raise RuntimeError('Server key должен содержать не менее 32 bytes')
        values = {'port': 55432, 'admin': secrets.token_urlsafe(36), 'common': secrets.token_urlsafe(36),
                  'world': secrets.token_urlsafe(36), 'key': key, 'server': SERVER}
        private_write(CONFIG, json.dumps(values))
    os.chmod(CONFIG, 0o600)
    return json.loads(CONFIG.read_text())


def pg_env(values, user='s1_admin', database='postgres', tcp=False):
    env = os.environ.copy()
    for key in list(env):
        if key.startswith('PG'):
            del env[key]
    env.update({'PGHOST': '127.0.0.1' if tcp else str(BASE / 'run'), 'PGPORT': str(values['port']),
                'PGUSER': user, 'PGDATABASE': database, 'PGPASSWORD': values[{'s1_admin':'admin','s1_common':'common','s1_world':'world'}[user]]})
    return env


def sql(values, text, user='s1_admin', database='postgres', tcp=False):
    return execute([BIN / 'psql', '-X', '-v', 'ON_ERROR_STOP=1', '-Atq'], pg_env(values, user, database, tcp), text)


def running():
    return DATA.exists() and subprocess.run([str(BIN / 'pg_ctl'), '-D', str(DATA), 'status'], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL).returncode == 0


def connection(values, which):
    return f"Host=127.0.0.1;Port={values['port']};Database=s1_{which};Username=s1_{which};Password={values[which]};Pooling=true;Timeout=5;Command Timeout=15"


def environment(values):
    return {'DEVGAME_PLATFORM_DB': connection(values, 'common'), 'DEVGAME_WORLD_DATABASE': connection(values, 'world'),
            'DEVGAME_WORLD_ID': values['server'], 'DEVGAME_SERVER_ID': values['server'],
            'DEVGAME_WORLD_KEY': values['key'], 'DEVGAME_SERVER_KEY': values['key'],
            'DEVGAME_WORLD_HOST': '127.0.0.1', 'DEVGAME_WORLD_PORT': '7777',
            'DEVGAME_COMMON_URL': 'http://127.0.0.1:5080', 'ASPNETCORE_URLS': 'http://127.0.0.1:5080',
            'DOTNET_ENVIRONMENT': 'Development'}


def start(values):
    if not (DATA / 'PG_VERSION').exists():
        if DATA.exists() and any(DATA.iterdir()):
            raise RuntimeError('Незавершённый/чужой data dir сохранён; initdb не перезаписывает его')
        password = BASE / '.init-password'
        private_write(password, values['admin'] + '\n')
        try:
            execute([BIN / 'initdb', '-D', DATA, '-U', 's1_admin', '--encoding=UTF8', '--locale=C',
                     '--auth-local=trust', '--auth-host=scram-sha-256', '--pwfile=' + str(password)])
        finally:
            password.unlink(missing_ok=True)
        with (DATA / 'postgresql.conf').open('a') as stream:
            stream.write("\n# Изолированный S1 development\nlisten_addresses='127.0.0.1'\nport=55432\nfsync=on\nfull_page_writes=on\nsynchronous_commit=on\nlog_statement='none'\nlog_min_error_statement='panic'\n")
    if (DATA / 'PG_VERSION').read_text().strip() != '16':
        raise RuntimeError('Нужен PostgreSQL 16; data dir не конвертируется')
    (BASE / 'run').mkdir(mode=0o700, exist_ok=True)
    if not running():
        with socket.socket() as probe:
            try:
                probe.bind(('127.0.0.1', values['port']))
            except OSError:
                raise RuntimeError('Порт PostgreSQL занят; чужой процесс не останавливается')
        execute([BIN / 'pg_ctl', '-D', DATA, '-l', BASE / 'postgres.log', '-o', '-k ' + shlex.quote(str(BASE / 'run')), '-w', '-t', '30', 'start'])
    if sql(values, 'SHOW data_directory') != str(DATA):
        raise RuntimeError('Ответил другой кластер PostgreSQL')
    for which in ('common', 'world'):
        role = 's1_' + which
        if sql(values, "SELECT 1 FROM pg_roles WHERE rolname='" + role + "'") != '1':
            # Только случайный urlsafe пароль из собственного private.json; никакого внешнего SQL.
            password = values[which].replace("'", "''")
            sql(values, f"CREATE ROLE {role} LOGIN PASSWORD '{password}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION")
        if sql(values, "SELECT 1 FROM pg_database WHERE datname='" + role + "'") != '1':
            sql(values, f'CREATE DATABASE {role} OWNER {role}')
        sql(values, f'REVOKE ALL ON DATABASE {role} FROM PUBLIC; GRANT CONNECT ON DATABASE {role} TO {role}')
        if sql(values, 'SELECT 1', role, role, True) != '1':
            raise RuntimeError('Не подтверждено подключение роли к своей БД')
    sql(values, (ROOT / 'apps/common-server/schema.sql').read_text(), 's1_common', 's1_common', True)
    for migration in sorted((ROOT / 'packages/com.devgame.world/Schema').glob('[0-9][0-9][0-9]-*.sql')):
        sql(values, migration.read_text(), 's1_world', 's1_world', True)
    private_write(BASE / 'private.env', ''.join('export ' + key + '=' + shlex.quote(value) + '\n' for key,value in environment(values).items()))
    print('S1 PostgreSQL доступен: 127.0.0.1:' + str(values['port']) + '; БД s1_common / s1_world; PID ' + (DATA / 'postmaster.pid').read_text().splitlines()[0])
    print('Приватное окружение: work/s1-local/private.env; общий сервер: loopback5080; игровой порт:7777')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=['start', 'stop', 'status', 'run-common', 'exec'])
    parser.add_argument('command', nargs=argparse.REMAINDER)
    args = parser.parse_args()
    if BASE.is_symlink() or BASE.parent.is_symlink():
        raise RuntimeError('Symlink для каталога стенда запрещён')
    BASE.mkdir(parents=True, mode=0o700, exist_ok=True)
    os.chmod(BASE, 0o700)
    if (BASE / '.control.lock').is_symlink() or (BASE / 'run').is_symlink() or (BASE / 'postgres.log').is_symlink():
        raise RuntimeError('Symlink в управляющих файлах стенда запрещён')
    with (BASE / '.control.lock').open('a') as lock:
        os.chmod(BASE / '.control.lock', 0o600)
        fcntl.flock(lock, fcntl.LOCK_EX)
        values = config(create=args.action == 'start')
        if args.action == 'start':
            start(values)
        elif args.action == 'stop':
            if running():
                execute([BIN / 'pg_ctl', '-D', DATA, '-m', 'fast', '-w', '-t', '30', 'stop'])
            print('S1 PostgreSQL остановлен; данные и секреты сохранены')
        elif args.action == 'status':
            print('S1 PostgreSQL: ' + ('работает; PID ' + (DATA / 'postmaster.pid').read_text().splitlines()[0] if running() else 'остановлен'))
        else:
            if not running():
                raise RuntimeError('Сначала запустить start.sh')
            env = os.environ.copy(); env.update(environment(values))
            if args.action == 'run-common':
                execute(['dotnet', 'build', ROOT / 'apps/common-server/CommonServer.csproj', '-p:RestoreLockedMode=true', '--nologo', '-v', 'minimal'], env)
                command = ['dotnet', 'run', '--no-build', '--project', str(ROOT / 'apps/common-server/CommonServer.csproj')]
            else:
                command = args.command[1:] if args.command and args.command[0] == '--' else args.command
                if not command:
                    raise RuntimeError('После exec нужна команда')
            # Процесс не удерживает control lock; секреты передаются только через environment.
            fcntl.flock(lock, fcntl.LOCK_UN)
            os.execvpe(command[0], command, env)


if __name__ == '__main__':
    try:
        main()
    except (RuntimeError, OSError, ValueError, KeyError) as error:
        print('S1: ' + str(error) if isinstance(error, RuntimeError) else 'S1: ошибка локальной конфигурации/инструмента', file=sys.stderr)
        sys.exit(1)
