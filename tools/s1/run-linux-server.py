#!/usr/bin/env python3
"""Явный локальный Linux x64 dedicated helper; не запускает игровой QA."""
import argparse
import json
import hashlib
import os
from pathlib import Path
import secrets
import subprocess
import tempfile
import time
import signal
import local

IMAGE = 'devgame-s1-linux-runtime:ubuntu24-v1'
LOCK = local.ROOT / 'tools/s1/runtime-image.lock.json'
DOCKER = ['docker', '--context', 'desktop-linux']
BUILD = local.ROOT / 'apps/unity/DevGame/Builds/S1/linux'



def graceful_stop(name, owner, image_id):
    # Никогда не останавливаем произвольное имя/чужой контейнер, даже при коллизии имени.
    try:
        inspected = subprocess.run(DOCKER + ['inspect', name], capture_output=True, text=True, timeout=3)
        if inspected.returncode:
            return
        details = json.loads(inspected.stdout)[0]
        labels = details.get('Config', {}).get('Labels', {}) or {}
        if (details.get('Name') != '/' + name or labels.get('devgame.s1.local') != 'true'
                or labels.get('devgame.s1.owner') != owner or details.get('Config', {}).get('Image') != image_id):
            print('Остановка отклонена: контейнер не принадлежит этому helper.', flush=True)
            return
        target = details['Id']
        if not details.get('State', {}).get('Running'):
            return
        # Фиксированный путь внутри tmpfs; секретов в exec/выводе нет.
        try:
            request = subprocess.run(DOCKER + ['exec', target, '/bin/sh', '-c', 'touch /tmp/devgame-s1.stop'],
                                     stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=3)
        except subprocess.TimeoutExpired:
            request = None
        if request is not None and request.returncode == 0:
            deadline = time.monotonic() + 15
            while time.monotonic() < deadline:
                try:
                    state = subprocess.run(DOCKER + ['inspect', '--format', '{{.State.Running}}', target],
                                           capture_output=True, text=True, timeout=2)
                except subprocess.TimeoutExpired:
                    break
                if state.returncode or state.stdout.strip() == 'false':
                    print('Контейнер завершился/удалён после запроса остановки; ACK проверяется в runtime log.', flush=True)
                    return
                time.sleep(0.25)
        print('Runtime не завершился по stopfile; fallback docker stop (10сек).', flush=True)
        subprocess.run(DOCKER + ['stop', '--timeout', '10', target], stdout=subprocess.DEVNULL,
                       stderr=subprocess.DEVNULL, timeout=15)
    except (OSError, ValueError, KeyError, subprocess.TimeoutExpired):
        print('Не удалось подтвердить остановку своего контейнера; требуется адресная диагностика.', flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=['prepare-image', 'check', 'run'])
    parser.add_argument('--host-port',type=int,default=7777,help='Только loopback UDP порт для адресной QA проверки')
    parser.add_argument('--transport-dir',type=Path,help='Явный закрытый каталог TEST_ONLY DTLS fixtures; default вне repo')
    parser.add_argument('--architecture', choices=['amd64', 'arm64'], default='amd64', help='amd64 через эмуляцию либо native arm64 IL2CPP bundle')
    parser.add_argument('--interpreter', action='store_true', help='MONO_ENV_OPTIONS=--interpreter для адресной диагностики Mono')
    parser.add_argument('--startup-seconds', type=int, help='Ограниченный startup прогон, затем штатный stop своего контейнера')
    args = parser.parse_args()
    if not 1024<=args.host_port<=65535:parser.error('--host-port должен быть1024..65535')
    image = IMAGE if args.architecture == 'amd64' else 'devgame-s1-linux-runtime:ubuntu24-arm64-v1'
    lock = LOCK if args.architecture == 'amd64' else local.ROOT / 'tools/s1/runtime-image.arm64.lock.json'
    build = BUILD if args.architecture == 'amd64' else local.ROOT / 'apps/unity/DevGame/Builds/S1/linux-arm64'
    platform = 'linux/' + args.architecture
    if args.interpreter and args.architecture != 'amd64':
        raise RuntimeError('Interpreter option предназначен только для диагностики amd64 Mono')
    if args.startup_seconds is not None and not 1 <= args.startup_seconds <= 60:
        raise RuntimeError('startup-seconds должен быть от1 до60')
    if args.action == 'prepare-image':
        subprocess.run(DOCKER + ['build', '--platform', platform, '-t', image, '-f', str(local.ROOT / 'tools/s1/Dockerfile.linux-server'), str(local.ROOT / 'tools/s1')], check=True)
        image_id = local.execute(DOCKER + ['image', 'inspect', image, '--format', '{{.Id}}'])
        lock.write_text(json.dumps({'image': image, 'image_id': image_id, 'platform': platform,
            'base': 'ubuntu:24.04@sha256:24737cef17f4e22b1977df7d9a05e77c4e28b7da5b8911f8d8ccda136bf3573c',
            'dockerfile_sha256': hashlib.sha256((local.ROOT / 'tools/s1/Dockerfile.linux-server').read_bytes()).hexdigest()}, indent=2) + '\n')
        return
    binary = build / 'DevGameS1Server'
    if not binary.is_file() or binary.is_symlink():
        raise RuntimeError('Готовой Linux dedicated сборки нет: Builds/S1/linux[-arm64]/DevGameS1Server')
    with binary.open('rb') as binary_stream:
        header = binary_stream.read(20)
    if header[:5] != b'\x7fELF\x02' or int.from_bytes(header[18:20], 'little') != (62 if args.architecture == 'amd64' else 183):
        raise RuntimeError('Ожидался ELF заданной архитектуры, сборка не запускается')
    if not os.access(binary, os.X_OK) or not (build / 'UnityPlayer.so').is_file() or not (build / 'DevGameS1Server_Data').is_dir():
        raise RuntimeError('Неполный Linux player bundle либо отсутствует executable permission')
    image_id = local.execute(DOCKER + ['image', 'inspect', image, '--format', '{{.Id}}'])
    if not lock.exists() or json.loads(lock.read_text())['image_id'] != image_id:
        raise RuntimeError('Image не совпадает с локальным lock; выполнить prepare-image')
    if args.action == 'check':
        print('Linux bundle/image найдены; runtime ещё не проверен')
        return
    values = local.config()
    if not local.running():
        raise RuntimeError('Сначала start.sh: нужна приватная PostgreSQL БД')
    env = local.environment(values)
    env.update({'DEVGAME_GAME_BIND': '0.0.0.0', 'DEVGAME_LOCAL_CONTAINER': '1', 'DEVGAME_COMMON_URL': 'http://host.docker.internal:5080'})
    env['DEVGAME_WORLD_DATABASE'] = env['DEVGAME_WORLD_DATABASE'].replace('Host=127.0.0.1;', 'Host=host.docker.internal;', 1)
    # Только dedicated получает leaf certificate/private key. CA signing key сюда не передаётся.
    import base64, stat
    transport_dir = (args.transport_dir or (local.ROOT.parent / 'DevGame-local-s2/transport')).absolute()
    if transport_dir.is_symlink() or not transport_dir.is_dir() or stat.S_IMODE(transport_dir.stat().st_mode)&0o077 or transport_dir.resolve().is_relative_to((local.ROOT/'apps/unity/DevGame/Assets').resolve()):
        raise RuntimeError('DTLS directory должен быть закрытым и находиться вне Assets')
    for file_name, variable in [('server-cert.pem','DEVGAME_S2_TLS_CERTIFICATE_BASE64'),('server-key.pem','DEVGAME_S2_TLS_PRIVATE_KEY_BASE64')]:
        secret_file = transport_dir / file_name
        if secret_file.is_symlink() or not secret_file.is_file() or stat.S_IMODE(secret_file.stat().st_mode) & 0o077:
            raise RuntimeError('Нет закрытого комплекта DTLS с правами0600; сначала tools/s2/transport.py')
        env[variable] = base64.b64encode(secret_file.read_bytes()).decode('ascii')
    # Common DB credentials внутри dedicated не нужны.
    env.pop('DEVGAME_PLATFORM_DB', None)
    env.pop('ASPNETCORE_URLS', None)
    if args.interpreter:
        env['MONO_ENV_OPTIONS'] = '--interpreter'
    if any('\n' in value or '\r' in value for value in env.values()):
        raise RuntimeError('Многострочное значение environment запрещено')
    owner = secrets.token_hex(12)
    name = 'devgame-s1-server-' + secrets.token_hex(5)
    with tempfile.NamedTemporaryFile(mode='w', prefix='.docker-env-', dir=local.BASE, delete=False) as stream:
        private_env = Path(stream.name)
        os.chmod(private_env, 0o600)
        for key, value in env.items():
            stream.write(key + '=' + value + '\n')
    try:
        mode = 'amd64 эмуляция' if args.architecture == 'amd64' else 'native arm64 IL2CPP'
        print('Локальный Linux dedicated: ' + mode + '; UDP127.0.0.1:7777. Это не проверка производительности.', flush=True)
        if args.interpreter:
            print('Диагностика Mono: MONO_ENV_OPTIONS=--interpreter', flush=True)
        command = DOCKER + ['run', '--rm', '--init', '--sig-proxy=false', '--platform', platform, '--name', name,
                            '--label', 'devgame.s1.local=true', '--label', 'devgame.s1.owner=' + owner, '--cap-drop', 'ALL', '--security-opt', 'no-new-privileges',
                            '--read-only', '--tmpfs', '/tmp:rw,nosuid,size=256m',
                            '--publish', f'127.0.0.1:{args.host_port}:7777/udp', '--env-file', str(private_env),
                            '--mount', 'type=bind,src=' + str(build) + ',dst=/game,readonly', image_id, '--s1-server']
        # Дамп аргументов не содержит secret; сами значения только в файле0600/environment контейнера.
        try:
            completed = subprocess.run(command, timeout=args.startup_seconds)
        except subprocess.TimeoutExpired:
            graceful_stop(name, owner, image_id)
            print('Ограниченный startup завершён остановкой; это не подтверждение игрового маршрута.', flush=True)
            return
        if completed.returncode:
            raise RuntimeError('Linux dedicated завершился с кодом ' + str(completed.returncode))
    except KeyboardInterrupt:
        graceful_stop(name, owner, image_id)
    finally:
        private_env.unlink(missing_ok=True)


if __name__ == '__main__':
    def interrupted(signum, frame):
        raise KeyboardInterrupt
    signal.signal(signal.SIGTERM, interrupted)
    signal.signal(signal.SIGHUP, interrupted)
    try:
        main()
    except (RuntimeError, OSError, ValueError, subprocess.CalledProcessError) as error:
        print('S1: ' + str(error) if isinstance(error, RuntimeError) else 'S1: ошибка Docker/image/локальных файлов', file=__import__('sys').stderr)
        raise SystemExit(1)
