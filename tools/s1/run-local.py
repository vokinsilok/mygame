#!/usr/bin/env python3
"""Явный локальный S3 маршрут: PostgreSQL → common → native dedicated → launcher."""
import argparse
import fcntl
import hashlib
import json
import os
from pathlib import Path
import signal
import socket
import subprocess
import sys
import time
import urllib.request
import local

VERSION = 's3.0.0-dev'
PROFILE_SHA256 = hashlib.sha256(VERSION.encode('utf-8')).hexdigest()
DOCKER = ['docker', '--context', 'desktop-linux']
ORIGIN = 'http://127.0.0.1:5080'


def public_json(path):
    if not path.is_file() or path.is_symlink() or path.stat().st_size > 65536:
        raise RuntimeError('Отсутствует либо некорректен публичный файл: ' + str(path))
    return json.loads(path.read_text())


def descriptor(origin=ORIGIN):
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    with opener.open(origin + '/s1/v1/releases/current', timeout=2) as response:
        data = response.read(65537)
        if len(data) > 65536:
            raise RuntimeError('Ответ common превышает допустимый размер')
        return json.loads(data)


def tcp_busy(port):
    with socket.socket() as probe:
        probe.settimeout(0.4)
        return probe.connect_ex(('127.0.0.1', port)) == 0


def container_ids():
    result = local.execute(DOCKER + ['ps', '-q', '--filter', 'label=devgame.s1.local=true'])
    return result.splitlines() if result else []


def reusable_dedicated(values,host_port=7777):
    ids = container_ids()
    if not ids:
        return False
    if len(ids) != 1:
        raise RuntimeError('Найдено несколько локальных dedicated; автоматически не выбираем и не останавливаем их')
    details = json.loads(local.execute(DOCKER + ['inspect', ids[0]]))[0]
    config = details['Config']
    environment = dict(value.split('=', 1) for value in config.get('Env', []) if '=' in value)
    locked = public_json(local.ROOT / 'tools/s1/runtime-image.arm64.lock.json')['image_id']
    ports = details.get('HostConfig', {}).get('PortBindings', {}).get('7777/udp', [])
    # Image id из Docker inspect OCI image может быть config digest; сверяем исходную locked ссылку Config.Image.
    compatible = config.get('Image') == locked and environment.get('DEVGAME_SERVER_ID') == values['server']
    compatible = compatible and environment.get('DEVGAME_COMMON_URL') == 'http://host.docker.internal:5080'
    compatible = compatible and any(p.get('HostIp') == '127.0.0.1' and p.get('HostPort') == str(host_port) for p in ports)
    logs = local.execute(DOCKER + ['logs', '--tail', '300', ids[0]])
    if not compatible or 'S1_SERVER_READY ' + VERSION not in logs or 'S1_SERVER_BOOT_FAILED' in logs:
        raise RuntimeError('Существующий локальный dedicated не соответствует маршруту/не готов; он сохранён')
    return True


def safe_launcher_environment(trust):
    keys = {'PATH', 'HOME', 'USER', 'LOGNAME', 'SHELL', 'TMPDIR', 'LANG', 'TERM', 'XDG_CACHE_HOME', 'XDG_CONFIG_HOME', 'XDG_DATA_HOME'}
    env = {key: value for key, value in os.environ.items() if key in keys or key.startswith('LC_')}
    env.update({'DOTNET_ROOT': os.environ.get('DOTNET_ROOT') or str(Path.home() / '.dotnet'),
                'DEVGAME_COMMON_URL': ORIGIN, 'DEVGAME_RELEASE_TRUST': str(trust)})
    return env


def spawn(command, env, path):
    fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_TRUNC | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'w') as log:
        return subprocess.Popen([str(p) for p in command], env=env, stdout=log, stderr=subprocess.STDOUT, start_new_session=True)


def stop_child(process, sig, single_pid=False):
    if process is None or process.poll() is not None:
        return
    try:
        if single_pid:
            os.kill(process.pid, sig)
        else:
            os.killpg(process.pid, sig)
    except ProcessLookupError:
        return
    try:
        process.wait(timeout=45 if single_pid else 30)
    except subprocess.TimeoutExpired:
        # Не эскалируем в уничтожение; сохраняем PID для ручной адресной диагностики.
        print('Процесс не завершился штатно; сохранён для диагностики, PID ' + str(process.pid), file=sys.stderr)


def wait_dedicated(process, path, timeout):
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        if path.exists():
            with path.open('rb') as log:
                log.seek(max(0, path.stat().st_size - 131072))
                text = log.read().decode('utf-8', errors='replace')
            if 'S1_SERVER_BOOT_FAILED' in text or '* Assertion at ' in text or 'Caught fatal signal' in text:
                raise RuntimeError('Dedicated не запустился; подробности в dedicated.log')
            if 'S1_SERVER_READY ' + VERSION in text and process.poll() is None:
                return
        if process.poll() is not None:
            raise RuntimeError('Dedicated завершился до готовности; подробности в dedicated.log')
        time.sleep(0.25)
    raise RuntimeError('Истекло ожидание S1_SERVER_READY; launcher не запущен, см. dedicated.log')


def main():
    default_root = local.ROOT.parent / 'DevGame-local-s1/releases'
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--dedicated-host-port',type=int,default=7777,help='Loopback backend порт для bounded QA proxy')
    parser.add_argument('--transport-dir',type=Path,help='Закрытый TEST_ONLY комплект DTLS для адресной проверки')
    parser.add_argument('--release-root', type=Path, default=default_root)
    parser.add_argument('--trust-public', type=Path)
    parser.add_argument('--launcher', type=Path, default=local.ROOT / 'apps/launcher/Builds/S3/DevGameLauncher.app/Contents/MacOS/DevGame.Launcher')
    parser.add_argument('--timeout', type=int, default=90)
    args = parser.parse_args()
    if not 1024<=args.dedicated_host_port<=65535:parser.error('--dedicated-host-port должен быть1024..65535')
    if not 5 <= args.timeout <= 300:
        raise RuntimeError('timeout должен быть от5 до300 секунд')
    release_root = args.release_root.absolute()
    trust = (args.trust_public or release_root / 'dev-trust.json').absolute()
    selection = public_json(release_root / 'selected.json')
    compatibility = selection.get('compatibility', {})
    expected = {'protocol': 's1-v1', 'profile_id': 's3', 'profile_revision': VERSION, 'profile_sha256': PROFILE_SHA256}
    if any(compatibility.get(key) != value for key, value in expected.items()):
        raise RuntimeError('Выбранный релиз несовместим с S3; нужен подписанный пакет ' + VERSION)
    public_trust = public_json(trust)
    if public_trust.get('channel') != 'TEST_ONLY' or not public_trust.get('keys'):
        raise RuntimeError('Нужен публичный TEST_ONLY trust с ключами; signing.pem не используется')
    common = local.ROOT / 'apps/common-server/bin/Release/net10.0/CommonServer.dll'
    if not common.is_file():
        raise RuntimeError('Нет сборки common-server; сначала выполнить locked build')
    if not args.launcher.is_file() or not os.access(args.launcher, os.X_OK):
        raise RuntimeError('Нет готового DevGameLauncher.app; сначала собрать launcher bundle')
    # Только проверка bundle/image; запуск Dedicated произойдёт ниже после common readiness.
    local.execute([local.ROOT / 'tools/s1/run-linux-server.sh', 'check', '--architecture', 'arm64'])
    common_child = dedicated_child = launcher_child = None
    route_lock = None
    pg_started = False
    reused_common = False
    try:
        pg_started = not local.running()
        local.execute([local.ROOT / 'tools/s1/start.sh'])
        values = local.config()
        route_lock = os.open(local.BASE / '.route.lock', os.O_RDWR | os.O_CREAT | os.O_NOFOLLOW, 0o600)
        try:
            fcntl.flock(route_lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            pg_started = False
            raise RuntimeError("Другой локальный маршрут уже работает; существующие процессы сохранены")
        routes = local.BASE / 'routes'; routes.mkdir(mode=0o700, exist_ok=True)
        run_dir = routes / (time.strftime('%Y%m%d-%H%M%S') + '-' + str(os.getpid()))
        run_dir.mkdir(mode=0o700)
        print('Журналы: ' + str(run_dir.relative_to(local.ROOT)), flush=True)
        if tcp_busy(5080):
            try:
                actual = descriptor()
            except Exception:
                raise RuntimeError('Порт5080 занят без совместимого release/current; чужой процесс сохранён')
            if actual != selection:
                raise RuntimeError('Common на5080 раздаёт другой release/current; процесс сохранён')
            reused_common = True
        else:
            env = os.environ.copy(); env.update(local.environment(values)); env['DEVGAME_RELEASE_ROOT'] = str(release_root)
            common_child = spawn(['dotnet', str(common)], env, run_dir / 'common.log')
            deadline = time.monotonic() + args.timeout
            while time.monotonic() < deadline:
                if common_child.poll() is not None:
                    raise RuntimeError('Common завершился; см. common.log')
                try:
                    if descriptor() == selection:
                        break
                except Exception:
                    pass
                time.sleep(0.25)
            else:
                raise RuntimeError('Common не подтвердил release/current; см. common.log')
        if not reusable_dedicated(values,args.dedicated_host_port):
            with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as probe:
                try:
                    probe.bind(('127.0.0.1', args.dedicated_host_port))
                except OSError:
                    raise RuntimeError('UDP7777 занят; чужой процесс не останавливается')
            log = run_dir / 'dedicated.log'
            dedicated_command=[local.ROOT / 'tools/s1/run-linux-server.sh', 'run', '--architecture', 'arm64','--host-port',str(args.dedicated_host_port)]
            if args.transport_dir is not None: dedicated_command+=['--transport-dir',args.transport_dir]
            dedicated_child = spawn(dedicated_command, safe_launcher_environment(trust), log)
            wait_dedicated(dedicated_child, log, args.timeout)
        print('S3 ' + VERSION + ': сервер готов. Открывается лаунчер; журналы в work/s1-local.', flush=True)
        launcher_child = spawn([args.launcher], safe_launcher_environment(trust), run_dir / 'launcher.log')
        while launcher_child.poll() is None:
            if common_child is not None and common_child.poll() is not None or dedicated_child is not None and dedicated_child.poll() is not None:
                raise RuntimeError('Сервер завершился во время работы launcher; см. приватные журналы')
            time.sleep(0.5)
    finally:
        stop_child(launcher_child, signal.SIGTERM)
        stop_child(dedicated_child, signal.SIGINT, single_pid=True)
        stop_child(common_child, signal.SIGTERM)
        children_alive = any(p is not None and p.poll() is None for p in (launcher_child, dedicated_child, common_child))
        if pg_started and not reused_common and not children_alive:
            local.execute([local.ROOT / 'tools/s1/stop.sh'])
        if route_lock is not None:
            os.close(route_lock)
        print('Локальный маршрут завершён. Сохранения и существующие процессы сохранены.', flush=True)


if __name__ == '__main__':
    def interrupted(signum, frame):
        raise KeyboardInterrupt
    signal.signal(signal.SIGTERM, interrupted)
    signal.signal(signal.SIGHUP, interrupted)
    try:
        main()
    except KeyboardInterrupt:
        print('Маршрут остановлен пользователем')
    except (RuntimeError, OSError, ValueError, KeyError) as error:
        print('S3: ' + str(error) if isinstance(error, RuntimeError) else 'S3: ошибка конфигурации/локального инструмента; подробности в приватных журналах', file=sys.stderr)
        raise SystemExit(1)
