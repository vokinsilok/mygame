#!/usr/bin/env python3
"""Явный локальный показ S3 VIS; существующее имущество не пересоздаётся."""
from pathlib import Path
import argparse
import fcntl
import os
import select
import re
import socket
import subprocess
import sys
import time

ROOT = Path(__file__).resolve().parents[2]
PRIVATE = ROOT / 'work/s3-t3-stand/stands/t3-r1/private'


def main():
    parser = argparse.ArgumentParser(description='Показ сохранённого визуального участка')
    parser.add_argument('--delivery', default='S3-VIS-v1')
    args = parser.parse_args()
    if not re.fullmatch(r'S3-VIS-v[1-9][0-9]*', args.delivery):
        parser.error('Неизвестное имя визуальной поставки.')
    client = ROOT / 'deliverables' / args.delivery / 'Build/DevGameS1.app/Contents/MacOS/DevGameS3'
    if not client.is_file() or not (PRIVATE / 'approved-owner-preview.json').is_file():
        print('Файлы локального показа недоступны.')
        return 1
    lock = os.open(PRIVATE / 'approved-preview.lock', os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
    try:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
    except BlockingIOError:
        print('Участок уже открыт в игре.')
        os.close(lock)
        return 0
    controller = None
    try:
        with socket.socket() as check:
            online = check.connect_ex(('127.0.0.1', 5280)) == 0
        if not online:
            print('Запускаю сохранённый локальный мир…', flush=True)
            controller = subprocess.Popen([sys.executable, str(ROOT / 'tools/s3/run-isolated.py'), 'up', '--run', 't3-r1'],
                cwd=ROOT, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, bufsize=0)
            deadline = time.monotonic() + 90
            output = b''
            while time.monotonic() < deadline:
                if controller.poll() is not None:
                    raise RuntimeError('LOCAL_WORLD_UNAVAILABLE')
                ready, _, _ = select.select([controller.stdout], [], [], .2)
                if ready:
                    output = (output + os.read(controller.stdout.fileno(), 8192))[-32768:]
                    if b'S3_QA_ROUTE_READY' in output:
                        break
            else:
                raise RuntimeError('LOCAL_WORLD_TIMEOUT')
        print('Открываю участок. WASD — движение, I — снаряжение, E у торговца — торговля, J — затвор, R — патрон.', flush=True)
        print('Локальный показ длится до22минут; окно игры можно закрыть раньше.', flush=True)
        result = subprocess.run([sys.executable, str(ROOT / 'tools/s3/gameplay-probe.py'), '--run', 't3-r1', '--ordinal', '0',
            '--client', str(client), '--route', str(PRIVATE / 'approved-owner-preview.json'), '--seconds', '1450'], cwd=ROOT)
        return result.returncode
    except (RuntimeError, OSError):
        print('Локальный показ сейчас недоступен. Сохранённый мир и персонаж не изменены.')
        return 1
    finally:
        if controller is not None and controller.poll() is None:
            try:
                controller.stdin.write(b'quit\n')
                controller.stdin.flush()
                controller.wait(timeout=25)
            except (OSError, subprocess.TimeoutExpired):
                controller.terminate()
                controller.wait(timeout=15)
        os.close(lock)


if __name__ == '__main__':
    raise SystemExit(main())
